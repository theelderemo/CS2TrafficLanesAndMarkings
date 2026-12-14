using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Signals;
using TrafficLanesMarkings.Systems.Topology;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>The rows of dots a road has where it enters a junction
    /// (<see cref="MarkingEndpointExtractor"/>).</summary>
    public enum MarkingDotRow : byte
    {
        /// <summary>Lane boundaries and the two kerbs of the carriageway, on the junction's edge.</summary>
        Main = 0,
        /// <summary>Edges of parking bays.</summary>
        Parking = 1,
        /// <summary>The main row again, set back along the road.</summary>
        Setback = 2,
    }

    /// <summary>A dot of a junction, named so that another junction can find its counterpart:
    /// the road (clockwise from north, as Timed Traffic Lights lists them), the row, and the
    /// dot's place in that row counted from the left as seen from the junction looking out
    /// along the road. A road edge's own left and right depend on which way it was drawn, so
    /// the edge's gap index would not do.</summary>
    public struct MarkingDotKey
    {
        public int road;
        public MarkingDotRow row;
        public int ordinal;

        public static readonly MarkingDotKey None = new MarkingDotKey { road = -1 };
    }

    /// <summary>A junction's copied markings, by road order and dot order, for Paste. Kept by
    /// the marking tool for the session; not saved.</summary>
    public sealed class MarkingClipboard
    {
        public struct Line
        {
            public MarkingDotKey a;
            public MarkingDotKey b;
            public int style;
            public float curvature;
        }

        /// <summary>One fill vertex. <c>dot</c> for a vertex on a dot; <c>cornerRoad</c> and
        /// <c>cornerRight</c> for one on a kerb corner (the road it belongs to and the side of
        /// that road, looking out of the junction; road -1 when it could not be named);
        /// <c>crossing</c> for one on a crossing of two lines, packed with the indices of
        /// <see cref="lines"/> (MarkingIntersectionExtractor.Pack).</summary>
        public struct Vertex
        {
            public AreaAnchorKind kind;
            public AreaEdgeKind edgeToNext;
            public MarkingDotKey dot;
            public int cornerRoad;
            public bool cornerRight;
            public int crossing;
        }

        /// <summary>Positive <c>offsetM</c> is towards the right as seen from the junction.</summary>
        public struct DotOffset
        {
            public MarkingDotKey dot;
            public float offsetM;
        }

        /// <summary>The settings of one road where it enters the junction (the "hide crosswalk
        /// paint" switch).</summary>
        public struct Approach
        {
            public int road;
            public MarkingApproachFlags flags;
        }

        /// <summary>The "hide the game's markings" switch.</summary>
        public bool hideGameMarkings;
        public readonly List<Line> lines = new List<Line>();
        /// <summary>The lines' parts with their styles and visibility; lineIndex is an index
        /// into <see cref="lines"/>.</summary>
        public readonly List<MarkingSegment> segments = new List<MarkingSegment>();
        /// <summary>firstVertex and vertexCount are a slice of <see cref="vertices"/>.</summary>
        public readonly List<MarkingArea> areas = new List<MarkingArea>();
        public readonly List<Vertex> vertices = new List<Vertex>();
        public readonly List<DotOffset> offsets = new List<DotOffset>();
        public readonly List<Approach> approaches = new List<Approach>();

        /// <summary>Whether the copy holds anything drawn: a line, a fill or a moved dot. One
        /// without holds switches only.</summary>
        public bool HasDrawings => lines.Count + areas.Count + offsets.Count > 0;

        public bool IsEmpty => !HasDrawings && approaches.Count == 0 && !hideGameMarkings;
    }

    /// <summary>
    /// Copying what was drawn on one junction (lines, their parts, fills, dot offsets, the
    /// "hide the game's markings" switch, each road's "hide crosswalk paint" switch) and
    /// pasting it on another, road by road clockwise
    /// and dot by dot across each road: the junction counterpart of
    /// <see cref="Systems.Emission.MarkingRoadDrawing"/>, with the road order of
    /// <see cref="TrafficLightProgramUtils.Paste"/>. A line or fill with a dot that has no
    /// counterpart is left out. Main thread.
    /// </summary>
    public static class MarkingClipboardUtils
    {
        /// <summary>One road of a junction that has dots there.</summary>
        private sealed class Road
        {
            public Entity edge;
            public bool nodeIsStart;
            /// <summary>Unit direction in which the road leaves the junction.</summary>
            public float2 outward;
            /// <summary>Clockwise from north; roads are listed in this order.</summary>
            public float angle;
            /// <summary>Gap indices per <see cref="MarkingDotRow"/>, from the edge's left kerb
            /// to its right.</summary>
            public readonly List<int>[] rows = { new List<int>(8), new List<int>(4), new List<int>(8) };
        }

        private static MarkingDotRow RowOf(int gapIndex)
            => gapIndex >= MarkingEndpointExtractor.kSetbackGapBase ? MarkingDotRow.Setback
                : gapIndex >= MarkingEndpointExtractor.kExtendedGapBase ? MarkingDotRow.Parking
                : MarkingDotRow.Main;

        /// <summary>A junction node, not a road that carries its own markings.</summary>
        public static bool IsJunction(EntityManager em, Entity node)
            => node != Entity.Null && em.Exists(node) && em.HasComponent<Node>(node) && em.HasBuffer<ConnectedEdge>(node);

        public static bool IsGameMarkingsHidden(EntityManager em, Entity node)
            => em.HasComponent<MarkingOverride>(node) && em.GetComponentData<MarkingOverride>(node).HideAll;

        /// <summary>Whether anything is drawn on the junction: a line, a fill or a moved dot.</summary>
        public static bool HasDrawn(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node)) return false;
            return (em.HasBuffer<MarkingLine>(node) && em.GetBuffer<MarkingLine>(node, isReadOnly: true).Length > 0)
                || (em.HasBuffer<MarkingArea>(node) && em.GetBuffer<MarkingArea>(node, isReadOnly: true).Length > 0)
                || (em.HasBuffer<MarkingPointOffset>(node) && em.GetBuffer<MarkingPointOffset>(node, isReadOnly: true).Length > 0);
        }

        /// <summary>Whether the game's crosswalk paint is hidden across a road of the junction.</summary>
        private static bool HasRoadSwitch(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<MarkingApproach>(node)) return false;
            var approaches = em.GetBuffer<MarkingApproach>(node, isReadOnly: true);
            for (int i = 0; i < approaches.Length; i++)
            {
                // An entry can outlive its road (TLMUISystem.OnToggleApproachCrosswalk drops those).
                if (approaches[i].flags != MarkingApproachFlags.None && RouteUtils.Touches(em, approaches[i].edge, node)) return true;
            }
            return false;
        }

        /// <summary>A junction with something drawn, or with only a switch set: the game's
        /// markings hidden, or a road's crosswalk paint.</summary>
        public static bool CanCopy(EntityManager em, Entity node)
            => IsJunction(em, node) && (HasDrawn(em, node) || IsGameMarkingsHidden(em, node) || HasRoadSwitch(em, node));

        public static bool CanPaste(EntityManager em, Entity node, MarkingClipboard clipboard)
            => clipboard != null && IsJunction(em, node);

        /// <summary>The junction's roads that have dots, clockwise from north, each with its
        /// dots by row. Paths and tracks without road lanes are left out, so one of them
        /// joining a junction does not shift the roads after it.</summary>
        private static void CollectRoads(EntityManager em, Entity node, List<MarkingEndpoint> endpoints, List<Road> roads)
        {
            roads.Clear();
            if (!em.HasBuffer<ConnectedEdge>(node)) return;
            var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || !em.HasComponent<Curve>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start != node && ends.m_End != node) continue;
                var road = new Road { edge = edge, nodeIsStart = ends.m_Start == node };
                for (int d = 0; d < endpoints.Count; d++)
                {
                    if (endpoints[d].edge == edge) road.rows[(int)RowOf(endpoints[d].gapIndex)].Add(endpoints[d].gapIndex);
                }
                if (road.rows[(int)MarkingDotRow.Main].Count == 0) continue;
                // Every row is numbered from the edge's left kerb to its right.
                for (int r = 0; r < road.rows.Length; r++) road.rows[r].Sort();
                road.outward = SignalGeometry.Outward(em.GetComponentData<Curve>(edge).m_Bezier, road.nodeIsStart);
                road.angle = math.atan2(road.outward.x, road.outward.y);
                if (road.angle < 0f) road.angle += 2f * math.PI;
                roads.Add(road);
            }
            roads.Sort((a, b) => a.angle != b.angle ? a.angle.CompareTo(b.angle) : a.edge.Index.CompareTo(b.edge.Index));
        }

        private static int Rotated(int road, int rotation, int count) => ((road + rotation) % count + count) % count;

        /// <summary>Names a dot of the junction; <see cref="MarkingDotKey.None"/> when the dot
        /// is not there (its road is gone, or the road's lanes changed).</summary>
        private static MarkingDotKey KeyOf(List<Road> roads, Entity edge, int gapIndex)
        {
            for (int r = 0; r < roads.Count; r++)
            {
                if (roads[r].edge != edge) continue;
                var row = RowOf(gapIndex);
                var gaps = roads[r].rows[(int)row];
                int index = gaps.IndexOf(gapIndex);
                if (index < 0) return MarkingDotKey.None;
                // Seen from the junction, a road that ends here has its left kerb on the right.
                return new MarkingDotKey { road = r, row = row, ordinal = roads[r].nodeIsStart ? index : gaps.Count - 1 - index };
            }
            return MarkingDotKey.None;
        }

        /// <summary>The junction's dot for a copied one, <paramref name="rotation"/> roads
        /// further round. False when the junction has no such road, or the road no such dot.</summary>
        private static bool TryResolve(List<Road> roads, MarkingDotKey key, int rotation, out Road road, out int gapIndex)
        {
            road = null;
            gapIndex = 0;
            if (key.road < 0 || key.road >= roads.Count) return false;
            road = roads[Rotated(key.road, rotation, roads.Count)];
            var gaps = road.rows[(int)key.row];
            if (key.ordinal < 0 || key.ordinal >= gaps.Count) return false;
            gapIndex = gaps[road.nodeIsStart ? key.ordinal : gaps.Count - 1 - key.ordinal];
            return true;
        }

        /// <summary>Names a kerb corner by one of its roads and the side of that road it is on,
        /// looking out of the junction. A corner between two roads is on the right of one and
        /// on the left of the next one clockwise; it is named after the first, so both
        /// junctions name it the same way.</summary>
        private static bool TryCornerKey(List<Road> roads, float3 centre, in MarkingCornerAnchor corner, out int road, out bool right)
        {
            road = -1;
            right = false;
            float2 offset = corner.position.xz - centre.xz;
            for (int r = 0; r < roads.Count; r++)
            {
                if (roads[r].edge != corner.edgeA && roads[r].edge != corner.edgeB) continue;
                bool onRight = roads[r].outward.x * offset.y - roads[r].outward.y * offset.x < 0f;
                if (road >= 0 && (right || !onRight)) continue;
                road = r;
                right = onRight;
            }
            return road >= 0;
        }

        // ---- Copy ----

        /// <summary>The junction's markings and switches, or null when it has neither.</summary>
        public static MarkingClipboard Copy(EntityManager em, Entity node)
        {
            if (!CanCopy(em, node)) return null;
            var endpoints = MarkingEndpointExtractor.Extract(em, node);
            var roads = new List<Road>();
            CollectRoads(em, node, endpoints, roads);
            var clipboard = new MarkingClipboard { hideGameMarkings = IsGameMarkingsHidden(em, node) };

            if (em.HasBuffer<MarkingLine>(node))
            {
                var lines = em.GetBuffer<MarkingLine>(node, isReadOnly: true);
                for (int i = 0; i < lines.Length; i++)
                {
                    clipboard.lines.Add(new MarkingClipboard.Line
                    {
                        a = KeyOf(roads, lines[i].sourceEdge, lines[i].sourceGapIndex),
                        b = KeyOf(roads, lines[i].targetEdge, lines[i].targetGapIndex),
                        style = lines[i].style,
                        curvature = lines[i].curvature,
                    });
                }
                if (em.HasBuffer<MarkingSegment>(node))
                {
                    var segments = em.GetBuffer<MarkingSegment>(node, isReadOnly: true);
                    for (int i = 0; i < segments.Length; i++)
                    {
                        if (segments[i].lineIndex >= 0 && segments[i].lineIndex < lines.Length) clipboard.segments.Add(segments[i]);
                    }
                }
            }

            if (em.HasBuffer<MarkingArea>(node) && em.HasBuffer<MarkingAreaVertex>(node))
            {
                var areas = em.GetBuffer<MarkingArea>(node, isReadOnly: true);
                var vertices = em.GetBuffer<MarkingAreaVertex>(node, isReadOnly: true);
                var corners = MarkingEndpointExtractor.ExtractCornerAnchors(em, node);
                float3 centre = em.GetComponentData<Node>(node).m_Position;
                for (int a = 0; a < areas.Length; a++)
                {
                    var area = areas[a];
                    bool inRange = area.firstVertex >= 0 && area.vertexCount >= 0 && area.firstVertex + area.vertexCount <= vertices.Length;
                    int first = area.firstVertex;
                    area.firstVertex = clipboard.vertices.Count;
                    // A fill whose vertices are missing is copied empty: Paste counts it as skipped.
                    if (!inRange) area.vertexCount = 0;
                    for (int v = 0; v < area.vertexCount; v++)
                        clipboard.vertices.Add(ToClipboard(vertices[first + v], roads, endpoints, corners, centre));
                    clipboard.areas.Add(area);
                }
            }

            if (em.HasBuffer<MarkingPointOffset>(node))
            {
                var offsets = em.GetBuffer<MarkingPointOffset>(node, isReadOnly: true);
                for (int i = 0; i < offsets.Length; i++)
                {
                    var key = KeyOf(roads, offsets[i].edge, offsets[i].gapIndex);
                    if (key.road < 0 || offsets[i].offsetM == 0f) continue;
                    // Stored positive towards the edge's right kerb, which is the left as seen
                    // from the junction when the road ends here.
                    clipboard.offsets.Add(new MarkingClipboard.DotOffset
                    {
                        dot = key,
                        offsetM = roads[key.road].nodeIsStart ? offsets[i].offsetM : -offsets[i].offsetM,
                    });
                }
            }

            if (em.HasBuffer<MarkingApproach>(node))
            {
                var approaches = em.GetBuffer<MarkingApproach>(node, isReadOnly: true);
                for (int i = 0; i < approaches.Length; i++)
                {
                    if (approaches[i].flags == MarkingApproachFlags.None) continue;
                    for (int r = 0; r < roads.Count; r++)
                    {
                        if (roads[r].edge != approaches[i].edge) continue;
                        clipboard.approaches.Add(new MarkingClipboard.Approach { road = r, flags = approaches[i].flags });
                        break;
                    }
                }
            }

            Mod.log.Debug($"marking clipboard: copied node {node.Index}: {roads.Count} road(s), {clipboard.lines.Count} line(s), {clipboard.areas.Count} fill(s), {clipboard.offsets.Count} dot offset(s), {clipboard.approaches.Count} road setting(s), game markings hidden={clipboard.hideGameMarkings}");
            return clipboard.IsEmpty ? null : clipboard;
        }

        /// <summary>A saved fill vertex as the clipboard names it. A vertex that no longer
        /// resolves gets a name nothing matches, so its fill is skipped on paste.</summary>
        private static MarkingClipboard.Vertex ToClipboard(in MarkingAreaVertex vertex, List<Road> roads, List<MarkingEndpoint> endpoints,
            List<MarkingCornerAnchor> corners, float3 centre)
        {
            var result = new MarkingClipboard.Vertex { kind = vertex.kind, edgeToNext = vertex.edgeToNext, dot = MarkingDotKey.None, cornerRoad = -1 };
            switch (vertex.kind)
            {
                case AreaAnchorKind.LaneEndpoint:
                    int dot = MarkingEndpointExtractor.ResolveEndpointIndex(endpoints, vertex);
                    if (dot >= 0) result.dot = KeyOf(roads, endpoints[dot].edge, endpoints[dot].gapIndex);
                    break;
                case AreaAnchorKind.NodeCorner:
                    int corner = MarkingEndpointExtractor.ResolveCornerIndex(corners, vertex);
                    if (corner >= 0 && TryCornerKey(roads, centre, corners[corner], out int road, out bool right))
                    {
                        result.cornerRoad = road;
                        result.cornerRight = right;
                    }
                    break;
                case AreaAnchorKind.LineIntersection:
                    // Lines are copied in buffer order, so the packed line indices stay valid.
                    result.crossing = vertex.refIndex;
                    break;
            }
            return result;
        }

        // ---- Paste ----

        /// <summary>What Paste needs to know about the junction it writes to.</summary>
        private sealed class Target
        {
            public readonly List<Road> roads = new List<Road>();
            public List<MarkingEndpoint> endpoints;
            public List<MarkingCornerAnchor> corners;
            public readonly Dictionary<(int road, bool right), int> cornerByKey = new Dictionary<(int road, bool right), int>();
        }

        private static Target ReadTarget(EntityManager em, Entity node)
        {
            var target = new Target
            {
                endpoints = MarkingEndpointExtractor.Extract(em, node),
                corners = MarkingEndpointExtractor.ExtractCornerAnchors(em, node),
            };
            CollectRoads(em, node, target.endpoints, target.roads);
            float3 centre = em.GetComponentData<Node>(node).m_Position;
            for (int c = 0; c < target.corners.Count; c++)
            {
                if (TryCornerKey(target.roads, centre, target.corners[c], out int road, out bool right) && !target.cornerByKey.ContainsKey((road, right)))
                    target.cornerByKey[(road, right)] = c;
            }
            return target;
        }

        /// <summary>The copied markings as one junction would save them at one rotation.</summary>
        private sealed class Mapped
        {
            public readonly List<MarkingPointOffset> offsets = new List<MarkingPointOffset>();
            public readonly List<MarkingApproach> approaches = new List<MarkingApproach>();
            public readonly List<MarkingLine> lines = new List<MarkingLine>();
            public readonly List<MarkingSegment> segments = new List<MarkingSegment>();
            public readonly List<MarkingArea> areas = new List<MarkingArea>();
            public readonly List<MarkingAreaVertex> vertices = new List<MarkingAreaVertex>();
            /// <summary>Lines and fills with a dot that has no counterpart.</summary>
            public int skipped;

            public int Pasted => lines.Count + areas.Count;
        }

        /// <summary>Works out what a paste at <paramref name="rotation"/> writes: copied road i
        /// goes to the junction's road i + rotation in the same clockwise order, each dot to
        /// the dot at the same place across that road. Writes nothing.</summary>
        private static Mapped Map(MarkingClipboard clipboard, Target target, int rotation)
        {
            var mapped = new Mapped();
            var roads = target.roads;

            for (int i = 0; i < clipboard.offsets.Count; i++)
            {
                var offset = clipboard.offsets[i];
                if (!TryResolve(roads, offset.dot, rotation, out var road, out int gap)) continue;
                mapped.offsets.Add(new MarkingPointOffset { edge = road.edge, gapIndex = gap, offsetM = road.nodeIsStart ? offset.offsetM : -offset.offsetM });
            }

            for (int i = 0; i < clipboard.approaches.Count; i++)
            {
                var approach = clipboard.approaches[i];
                if (approach.road < 0 || approach.road >= roads.Count) continue;
                mapped.approaches.Add(new MarkingApproach { edge = roads[Rotated(approach.road, rotation, roads.Count)].edge, flags = approach.flags });
            }

            // Copied line index → line index here, for the lines' parts and for fill vertices
            // on a crossing of two lines.
            var lineMap = new Dictionary<int, int>();
            for (int i = 0; i < clipboard.lines.Count; i++)
            {
                var line = clipboard.lines[i];
                if (!TryResolve(roads, line.a, rotation, out var roadA, out int gapA)
                    || !TryResolve(roads, line.b, rotation, out var roadB, out int gapB)
                    || (roadA == roadB && gapA == gapB))
                {
                    mapped.skipped++;
                    continue;
                }
                lineMap[i] = mapped.lines.Count;
                mapped.lines.Add(new MarkingLine
                {
                    sourceEdge = roadA.edge,
                    sourceGapIndex = gapA,
                    targetEdge = roadB.edge,
                    targetGapIndex = gapB,
                    style = line.style,
                    curvature = line.curvature,
                });
            }

            // The parts of the pasted lines: the topology inherits their styles and visibility
            // when it splits the lines again (as MarkingRoadDrawing.CopySegments).
            for (int i = 0; i < clipboard.segments.Count; i++)
            {
                var segment = clipboard.segments[i];
                if (!lineMap.TryGetValue(segment.lineIndex, out int toLine)) continue;
                segment.lineIndex = toLine;
                mapped.segments.Add(segment);
            }

            var scratch = new List<MarkingAreaVertex>(16);
            for (int a = 0; a < clipboard.areas.Count; a++)
            {
                var area = clipboard.areas[a];
                scratch.Clear();
                bool matched = area.vertexCount >= 3;
                for (int v = 0; v < area.vertexCount && matched; v++)
                {
                    matched = TryMapVertex(clipboard.vertices[area.firstVertex + v], roads, rotation, target.endpoints, target.corners, target.cornerByKey, lineMap, out var vertex);
                    if (matched) scratch.Add(vertex);
                }
                if (!matched)
                {
                    mapped.skipped++;
                    continue;
                }
                area.firstVertex = mapped.vertices.Count;
                mapped.vertices.AddRange(scratch);
                mapped.areas.Add(area);
            }
            return mapped;
        }

        /// <summary>Dry run of <see cref="Paste"/> at one rotation, writing nothing: how many
        /// lines and fills it would paste and skip, how many dots it would move, and on how
        /// many roads it would set the crosswalk paint switch.</summary>
        public static bool Preview(EntityManager em, Entity node, MarkingClipboard clipboard, int rotation,
            out int pasted, out int skipped, out int movedDots, out int roadSwitches)
        {
            pasted = 0;
            skipped = 0;
            movedDots = 0;
            roadSwitches = 0;
            if (!CanPaste(em, node, clipboard)) return false;
            Preview(clipboard, ReadTarget(em, node), rotation, out pasted, out skipped, out movedDots, out roadSwitches);
            return true;
        }

        private static void Preview(MarkingClipboard clipboard, Target target, int rotation,
            out int pasted, out int skipped, out int movedDots, out int roadSwitches)
        {
            var mapped = Map(clipboard, target, rotation);
            pasted = mapped.Pasted;
            skipped = mapped.skipped;
            movedDots = mapped.offsets.Count;
            roadSwitches = mapped.approaches.Count;
        }

        /// <summary>Whether a paste at a rotation gives the junction anything of the copy that
        /// depends on the rotation, from the counts of the dry run: a line, a fill or a moved
        /// dot; for a copy of switches only, a road's crosswalk paint switch. (The "hide the
        /// game's markings" switch is the same at every rotation.)</summary>
        private static bool Writes(MarkingClipboard clipboard, int pasted, int movedDots, int roadSwitches)
            => clipboard.HasDrawings ? pasted + movedDots > 0 : roadSwitches > 0;

        /// <summary>The rotation a first paste uses: the one that pastes the most lines and
        /// fills, the smaller one when two paste as many. A rotation that would leave the
        /// junction with no line, fill or moved dot is never chosen; false when every rotation
        /// is like that, and the junction should then be left as it is. A copy of switches
        /// only goes on at rotation 0: the paste sets the switches and draws nothing.</summary>
        public static bool TryBestRotation(EntityManager em, Entity node, MarkingClipboard clipboard, out int rotation)
        {
            rotation = 0;
            if (!CanPaste(em, node, clipboard)) return false;
            if (!clipboard.HasDrawings) return true;
            var target = ReadTarget(em, node);
            int best = -1;
            for (int r = 0; r < target.roads.Count; r++)
            {
                Preview(clipboard, target, r, out int pasted, out _, out int movedDots, out _);
                if (pasted + movedDots == 0 || pasted <= best) continue;
                best = pasted;
                rotation = r;
            }
            return best >= 0;
        }

        /// <summary>The rotation a rotate button goes to from <paramref name="from"/>: the next
        /// one round the junction (<paramref name="direction"/> +1 clockwise, -1 the other way)
        /// at which a paste writes something (<see cref="Writes"/>), stepping over those at
        /// which it would not. False when there is no other such rotation.</summary>
        public static bool TryNextRotation(EntityManager em, Entity node, MarkingClipboard clipboard, int from, int direction, out int rotation)
        {
            rotation = from;
            if (!CanPaste(em, node, clipboard)) return false;
            var target = ReadTarget(em, node);
            int count = target.roads.Count;
            for (int step = 1; step < count; step++)
            {
                int candidate = Rotated(from, step * direction, count);
                Preview(clipboard, target, candidate, out int pasted, out _, out int movedDots, out int roadSwitches);
                if (!Writes(clipboard, pasted, movedDots, roadSwitches)) continue;
                rotation = candidate;
                return true;
            }
            return false;
        }

        /// <summary>Replaces what is drawn on the junction with the copied markings at
        /// <paramref name="rotation"/> (see <see cref="Map"/>), and sets its "hide the game's
        /// markings" switch and its roads' crosswalk paint switches to the copied ones.
        /// <paramref name="pasted"/> and <paramref name="skipped"/> count lines and fills; one
        /// is skipped when a dot of it has no counterpart here. Writes whatever the rotation
        /// gives, also nothing: callers check with <see cref="TryBestRotation"/> or the dry
        /// run (Preview) first.</summary>
        public static bool Paste(EntityManager em, Entity node, MarkingClipboard clipboard, int rotation, out int pasted, out int skipped)
        {
            pasted = 0;
            skipped = 0;
            if (!CanPaste(em, node, clipboard)) return false;

            // Also resets both topology hashes and has the junction rebuilt.
            MarkingTopologySystem.ClearDrawn(em, node);
            SetGameMarkingsHidden(em, node, clipboard.hideGameMarkings);

            var mapped = Map(clipboard, ReadTarget(em, node), rotation);
            Write(em, node, mapped.offsets);
            // Fill vertices record where their dot is: map again with the dots moved.
            if (mapped.offsets.Count > 0) mapped = Map(clipboard, ReadTarget(em, node), rotation);

            Write(em, node, mapped.lines);
            Write(em, node, mapped.segments);
            Write(em, node, mapped.areas);
            Write(em, node, mapped.vertices);
            // As the panel's switch leaves it: no buffer when no road has a setting.
            if (mapped.approaches.Count > 0) Write(em, node, mapped.approaches);
            else if (em.HasBuffer<MarkingApproach>(node)) em.RemoveComponent<MarkingApproach>(node);

            pasted = mapped.Pasted;
            skipped = mapped.skipped;
            Mod.log.Debug($"marking clipboard: pasted to node {node.Index}, rotation {rotation}: {mapped.lines.Count} line(s), {mapped.areas.Count} fill(s), {mapped.offsets.Count} dot offset(s), {mapped.approaches.Count} road setting(s); {skipped} line(s) and fill(s) skipped");
            return true;
        }

        /// <summary>A copied fill vertex as this junction saves it; false when its dot, corner
        /// or one of its two lines has no counterpart here.</summary>
        private static bool TryMapVertex(in MarkingClipboard.Vertex source, List<Road> roads, int rotation, List<MarkingEndpoint> endpoints,
            List<MarkingCornerAnchor> corners, Dictionary<(int road, bool right), int> cornerByKey, Dictionary<int, int> lineMap, out MarkingAreaVertex vertex)
        {
            vertex = new MarkingAreaVertex { kind = source.kind, edgeToNext = source.edgeToNext };
            switch (source.kind)
            {
                case AreaAnchorKind.LaneEndpoint:
                    if (!TryResolve(roads, source.dot, rotation, out var road, out int gap)) return false;
                    for (int i = 0; i < endpoints.Count; i++)
                    {
                        if (endpoints[i].edge != road.edge || endpoints[i].gapIndex != gap) continue;
                        vertex.refIndex = i;
                        vertex.refEdgeA = road.edge;
                        vertex.refGap = gap;
                        vertex.refPos = endpoints[i].position;
                        return true;
                    }
                    return false;
                case AreaAnchorKind.NodeCorner:
                    if (source.cornerRoad < 0 || source.cornerRoad >= roads.Count) return false;
                    if (!cornerByKey.TryGetValue((Rotated(source.cornerRoad, rotation, roads.Count), source.cornerRight), out int corner)) return false;
                    vertex.refIndex = corner;
                    vertex.refEdgeA = corners[corner].edgeA;
                    vertex.refEdgeB = corners[corner].edgeB;
                    vertex.refPos = corners[corner].position;
                    return true;
                case AreaAnchorKind.LineIntersection:
                    MarkingIntersectionExtractor.Unpack(source.crossing, out int lineA, out int lineB, out int hit);
                    if (!lineMap.TryGetValue(lineA, out int toA) || !lineMap.TryGetValue(lineB, out int toB)) return false;
                    // Packed with the lower index first; a crossing's hit order follows line A.
                    if (toA > toB) return false;
                    vertex.refIndex = MarkingIntersectionExtractor.Pack(toA, toB, hit);
                    return true;
                default:
                    return false;
            }
        }

        // ---- What the player changed since a paste ----

        /// <summary>Fingerprint of what Paste writes and only the player changes afterwards:
        /// lines, fills and their vertices, dot offsets, the "hide the game's markings" switch
        /// and the roads' crosswalk paint switches. The lines' parts are in
        /// <see cref="SegmentsHash"/>, because the topology rewrites those once after a paste.</summary>
        public static ulong DrawnHash(EntityManager em, Entity node)
        {
            var h = Fnv1a.Create();
            h.Add(IsGameMarkingsHidden(em, node));
            if (em.HasBuffer<MarkingLine>(node))
            {
                var lines = em.GetBuffer<MarkingLine>(node, isReadOnly: true);
                h.Add(lines.Length);
                for (int i = 0; i < lines.Length; i++)
                {
                    h.Add(lines[i].sourceEdge);
                    h.Add(lines[i].sourceGapIndex);
                    h.Add(lines[i].targetEdge);
                    h.Add(lines[i].targetGapIndex);
                    h.Add(lines[i].style);
                    h.Add(lines[i].curvature);
                }
            }
            else h.Add(0);
            if (em.HasBuffer<MarkingArea>(node))
            {
                var areas = em.GetBuffer<MarkingArea>(node, isReadOnly: true);
                h.Add(areas.Length);
                for (int i = 0; i < areas.Length; i++)
                {
                    h.Add(areas[i].styleId);
                    h.Add(areas[i].visible);
                    h.Add(areas[i].firstVertex);
                    h.Add(areas[i].vertexCount);
                    h.Add((uint)areas[i].fillKind);
                    h.Add(areas[i].fillAngleDeg);
                    h.Add(areas[i].fillSpacingM);
                    h.Add(areas[i].fillLineStyle);
                }
            }
            else h.Add(0);
            if (em.HasBuffer<MarkingAreaVertex>(node))
            {
                var vertices = em.GetBuffer<MarkingAreaVertex>(node, isReadOnly: true);
                h.Add(vertices.Length);
                for (int i = 0; i < vertices.Length; i++)
                {
                    h.Add((uint)vertices[i].kind);
                    h.Add(vertices[i].refIndex);
                    h.Add((uint)vertices[i].edgeToNext);
                    h.Add(vertices[i].refEdgeA);
                    h.Add(vertices[i].refEdgeB);
                    h.Add(vertices[i].refGap);
                }
            }
            else h.Add(0);
            if (em.HasBuffer<MarkingPointOffset>(node))
            {
                var offsets = em.GetBuffer<MarkingPointOffset>(node, isReadOnly: true);
                h.Add(offsets.Length);
                for (int i = 0; i < offsets.Length; i++)
                {
                    h.Add(offsets[i].edge);
                    h.Add(offsets[i].gapIndex);
                    h.Add(offsets[i].offsetM);
                }
            }
            else h.Add(0);
            if (em.HasBuffer<MarkingApproach>(node))
            {
                var approaches = em.GetBuffer<MarkingApproach>(node, isReadOnly: true);
                h.Add(approaches.Length);
                for (int i = 0; i < approaches.Length; i++)
                {
                    h.Add(approaches[i].edge);
                    h.Add((uint)approaches[i].flags);
                }
            }
            else h.Add(0);
            return h.Value;
        }

        /// <summary>Fingerprint of the lines' parts: where each begins and ends, its style and
        /// whether it is hidden.</summary>
        public static ulong SegmentsHash(EntityManager em, Entity node)
        {
            var h = Fnv1a.Create();
            if (!em.HasBuffer<MarkingSegment>(node)) return h.Value;
            var segments = em.GetBuffer<MarkingSegment>(node, isReadOnly: true);
            for (int i = 0; i < segments.Length; i++)
            {
                h.Add(segments[i].lineIndex);
                h.Add(segments[i].tStart);
                h.Add(segments[i].tEnd);
                h.Add(segments[i].visible);
                h.Add(segments[i].style);
            }
            return h.Value;
        }

        /// <summary>Whether MarkingTopologySystem has split the junction's lines into parts
        /// since they were last written (ClearDrawn zeroes its hash; the rebuild sets it).
        /// Until then <see cref="SegmentsHash"/> is about to change without the player.</summary>
        public static bool SegmentsSettled(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<MarkingLine>(node) || em.GetBuffer<MarkingLine>(node, isReadOnly: true).Length == 0) return true;
            return em.HasComponent<MarkingTopologyState>(node) && em.GetComponentData<MarkingTopologyState>(node).linesHash != 0;
        }

        /// <summary>Puts <paramref name="items"/> in the junction's buffer in place of what is
        /// there. With nothing to write, a missing buffer is not added.</summary>
        private static void Write<T>(EntityManager em, Entity node, List<T> items) where T : unmanaged, IBufferElementData
        {
            if (items.Count == 0 && !em.HasBuffer<T>(node)) return;
            var buffer = em.HasBuffer<T>(node) ? em.GetBuffer<T>(node) : em.AddBuffer<T>(node);
            buffer.Clear();
            for (int i = 0; i < items.Count; i++) buffer.Add(items[i]);
        }

        /// <summary>The "hide the game's markings" switch, as the panel's button sets it
        /// (TLMUISystem.OnToggleVanillaMarkings).</summary>
        private static void SetGameMarkingsHidden(EntityManager em, Entity node, bool hide)
        {
            bool has = em.HasComponent<MarkingOverride>(node);
            if (!hide)
            {
                if (has && em.GetComponentData<MarkingOverride>(node).HideAll) em.RemoveComponent<MarkingOverride>(node);
            }
            else if (has)
            {
                em.SetComponentData(node, new MarkingOverride { hide = MarkingCategory.All });
            }
            else
            {
                em.AddComponentData(node, new MarkingOverride { hide = MarkingCategory.All });
            }
            em.MarkUpdated(node);
        }
    }
}
