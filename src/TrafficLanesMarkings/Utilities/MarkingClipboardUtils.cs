using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Emission;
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
    /// the edge's gap index would not do.
    /// In a road's copy <c>road</c> is a row of dots along the road, counted from its start
    /// (an index into <see cref="MarkingClipboard.rows"/>), and the dot's place is counted
    /// from the road's left kerb.</summary>
    public struct MarkingDotKey
    {
        public int road;
        public MarkingDotRow row;
        public int ordinal;

        public static readonly MarkingDotKey None = new MarkingDotKey { road = -1 };
    }

    /// <summary>A junction's copied markings, by road order and dot order, or a road's, by row
    /// order and dot order, for Paste. Kept by the marking tool for the session; not saved
    /// with the city. A named preset is one of these in a file (<see cref="MarkingPresetFile"/>),
    /// so nothing in it may belong to one city: no entity, no position.</summary>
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

        /// <summary>The player's choice for one of the game's lines along a road: hidden, or
        /// painted in <c>style</c>. <c>lateralM</c> names the line as
        /// <see cref="MarkingEdgeLine"/> does, seen along the copied road.</summary>
        public struct EdgeLine
        {
            public float lateralM;
            public MarkingEdgeLineMode mode;
            public int style;
        }

        /// <summary>Copied from a road, not from a junction; the one cannot be pasted on the
        /// other.</summary>
        public bool isRoad;
        /// <summary>A row of dots along a copied road, named by its nearer end: how far it is
        /// from the road's start, or with <c>fromEnd</c> from its end, along the centre line.
        /// The first row is 0 m from the start, the last row 0 m from the end.</summary>
        public struct Row
        {
            public bool fromEnd;
            public float distanceM;
        }

        /// <summary>A road's copy: its rows of dots, start to end.
        /// <see cref="MarkingDotKey.road"/> is an index into it.</summary>
        public readonly List<Row> rows = new List<Row>();
        /// <summary>A road's copy: the direction the road runs on the map, from its start to
        /// its end (unit length).</summary>
        public float2 heading;
        /// <summary>A road's copy: the game's lines that are not left as the game paints them.</summary>
        public readonly List<EdgeLine> edgeLines = new List<EdgeLine>();

        /// <summary>The "hide the game's markings" switch; on a road, the whole-road switch.</summary>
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

        public bool IsEmpty => !HasDrawings && approaches.Count == 0 && edgeLines.Count == 0 && !hideGameMarkings;
    }

    /// <summary>
    /// Copying what was drawn on one junction (lines, their parts, fills, dot offsets, the
    /// "hide the game's markings" switch, each road's "hide crosswalk paint" switch) and
    /// pasting it on another, road by road clockwise
    /// and dot by dot across each road: the junction counterpart of
    /// <see cref="Systems.Emission.MarkingRoadDrawing"/>, with the road order of
    /// <see cref="TrafficLightProgramUtils.Paste"/>. A line or fill with a dot that has no
    /// counterpart is left out. Main thread.
    ///
    /// The same for a road (lines, parts, fills, dot offsets, the whole-road switch and the
    /// choice for each of the game's lines), pasted on another road. A road's rows of dots
    /// take the place of a junction's roads (<see cref="CollectRows"/>), and it goes on two
    /// ways round, as copied or end for end, where a junction has one per road. Along the
    /// road a row keeps its distance from its nearer end (<see cref="AnchoredRow"/>); this is
    /// not the row rule of Shift along a stretch (MarkingRoadDrawing.MapForStretch).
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
            /// <summary>For a row of a road's own dots (<see cref="CollectRows"/>): its number
            /// along the road. 0 for a road of a junction.</summary>
            public int row;
        }

        private static MarkingDotRow RowOf(int gapIndex)
        {
            // A road's own dots carry their row along the road above kRowStride.
            int gap = gapIndex % MarkingEndpointExtractor.kRowStride;
            return gap >= MarkingEndpointExtractor.kSetbackGapBase ? MarkingDotRow.Setback
                : gap >= MarkingEndpointExtractor.kExtendedGapBase ? MarkingDotRow.Parking
                : MarkingDotRow.Main;
        }

        /// <summary>A junction node, not a road that carries its own markings.</summary>
        public static bool IsJunction(EntityManager em, Entity node)
            => node != Entity.Null && em.Exists(node) && em.HasComponent<Node>(node) && em.HasBuffer<ConnectedEdge>(node);

        /// <summary>A road that carries its own markings, not a junction.</summary>
        public static bool IsRoad(EntityManager em, Entity owner)
            => owner != Entity.Null && em.Exists(owner) && MarkingEndpointExtractor.IsEdgeOwner(em, owner);

        public static bool IsGameMarkingsHidden(EntityManager em, Entity node)
            => em.HasComponent<MarkingOverride>(node) && em.GetComponentData<MarkingOverride>(node).HideAll;

        /// <summary>Whether anything is drawn on the junction or road: a line, a fill or a moved dot.</summary>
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

        /// <summary>Whether the player chose how one of the game's lines along the road is drawn.</summary>
        private static bool HasEdgeLines(EntityManager em, Entity edge)
            => em.HasBuffer<MarkingEdgeLine>(edge) && em.GetBuffer<MarkingEdgeLine>(edge, isReadOnly: true).Length > 0;

        /// <summary>A junction with something drawn, or with only a switch set: the game's
        /// markings hidden, or a road's crosswalk paint. A road with something drawn, with the
        /// game's markings hidden, or with a choice for one of the game's lines.</summary>
        public static bool CanCopy(EntityManager em, Entity node)
            => IsJunction(em, node)
                ? HasDrawn(em, node) || IsGameMarkingsHidden(em, node) || HasRoadSwitch(em, node)
                : IsRoad(em, node) && (HasDrawn(em, node) || IsGameMarkingsHidden(em, node) || HasEdgeLines(em, node));

        /// <summary>A junction's copy goes on a junction, a road's copy on a road.</summary>
        public static bool CanPaste(EntityManager em, Entity node, MarkingClipboard clipboard)
            => clipboard != null && (clipboard.isRoad ? IsRoad(em, node) : IsJunction(em, node));

        /// <summary>Whether a paste would replace something the player made here, so that it
        /// asks for a second press: anything drawn; on a road also a choice for one of the
        /// game's lines.</summary>
        public static bool HasMarkings(EntityManager em, Entity node)
            => HasDrawn(em, node) || (IsRoad(em, node) && HasEdgeLines(em, node));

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

        /// <summary>How many roads a junction has as Copy and Paste count them: those with
        /// dots (<see cref="CollectRoads"/>). A junction's copy names every dot by its road's
        /// place in that list, so it only goes back the same way while this number holds.</summary>
        public static int RoadCount(EntityManager em, Entity node)
        {
            var roads = new List<Road>();
            CollectRoads(em, node, MarkingEndpointExtractor.Extract(em, node), roads);
            return roads.Count;
        }

        /// <summary>A road's own rows of dots, from its start to its end, each listed as a
        /// junction lists one of its roads: the row's dots (main, parking) from the road's left
        /// kerb to its right. With <paramref name="fromStart"/> false they are listed as seen
        /// from the road's end, where the left kerb is on the right: what a copy lands on when
        /// it is pasted end for end.</summary>
        private static void CollectRows(Entity edge, List<MarkingEndpoint> endpoints, bool fromStart, List<Road> rows)
        {
            rows.Clear();
            var byNumber = new Dictionary<int, Road>();
            for (int d = 0; d < endpoints.Count; d++)
            {
                if (endpoints[d].edge != edge) continue;
                int number = MarkingEndpointExtractor.RowOf(endpoints[d].gapIndex);
                if (!byNumber.TryGetValue(number, out var row))
                {
                    row = new Road { edge = edge, nodeIsStart = fromStart, row = number };
                    byNumber[number] = row;
                    rows.Add(row);
                }
                row.rows[(int)RowOf(endpoints[d].gapIndex)].Add(endpoints[d].gapIndex);
            }
            for (int r = 0; r < rows.Count; r++)
                for (int k = 0; k < rows[r].rows.Length; k++) rows[r].rows[k].Sort();
            // The end row has the highest number (MarkingEndpointExtractor.kEndRow).
            rows.Sort((a, b) => a.row.CompareTo(b.row));
        }

        // A copied row lands on the road's nearest row if that row is at most this far from
        // where the copied one was, in metres: half the 8 m row step plus a margin, the value
        // MarkingRoadDrawing uses along a stretch.
        private const float kRowSnapM = 4.5f;
        // A row this close to the middle of a road counts as being in either half, in metres,
        // so that a row in the middle of one road finds the row in the middle of another of
        // the same length.
        private const float kMiddleSlackM = 0.1f;

        /// <summary>Names a row of a road of <paramref name="length"/> by its nearer end: a
        /// row in the first half by its distance from the start, one in the second half by its
        /// distance from the end.</summary>
        private static MarkingClipboard.Row AnchorOf(int row, float length)
        {
            float fromStart = MarkingEndpointExtractor.RowDistance(row, length);
            return row != MarkingEndpointExtractor.kEndRow && fromStart <= length * 0.5f
                ? new MarkingClipboard.Row { fromEnd = false, distanceM = fromStart }
                : new MarkingClipboard.Row { fromEnd = true, distanceM = math.max(0f, length - fromStart) };
        }

        /// <summary>The row of a road (its <paramref name="length"/> and its
        /// <paramref name="rows"/>, start to end) that a copied row lands on: the row at the
        /// same distance from the same end, the nearest within <see cref="kRowSnapM"/>; end
        /// for end (<paramref name="asCopied"/> false) the copy's start is this road's end.
        /// The first and last rows stay first and last, and only they land there: a row from
        /// in between has no counterpart rather than the road's first or last row. A row copied
        /// from the first half must
        /// land in the first half here and one from the second half in the second half, so on
        /// a shorter road the two never cross: the copied road's middle is left out. -1 for a
        /// row with no counterpart.</summary>
        private static int AnchoredRow(MarkingClipboard.Row row, bool asCopied, float length, List<int> rows)
        {
            bool fromEnd = row.fromEnd == asCopied;
            if (row.distanceM <= 0f) return fromEnd ? MarkingEndpointExtractor.kEndRow : 0;
            float at = fromEnd ? length - row.distanceM : row.distanceM;
            float middle = length * 0.5f;
            if (fromEnd ? at < middle - kMiddleSlackM : at > middle + kMiddleSlackM) return -1;
            int found = -1;
            float foundAt = 0f;
            float best = kRowSnapM;
            for (int i = 0; i < rows.Count; i++)
            {
                // The first and last rows take the copy's own first and last row only.
                if (rows[i] == 0 || rows[i] == MarkingEndpointExtractor.kEndRow) continue;
                float d = MarkingEndpointExtractor.RowDistance(rows[i], length);
                float diff = math.abs(d - at);
                // Exactly between two rows: the one further from the anchoring end.
                if (fromEnd ? diff >= best : diff > best) continue;
                best = diff;
                found = rows[i];
                foundAt = d;
            }
            // The nearest row is across the middle: no counterpart, rather than the next row
            // on this side, where the copied row before this one already goes.
            if (found >= 0 && (fromEnd ? foundAt < middle - kMiddleSlackM : foundAt > middle + kMiddleSlackM)) return -1;
            return found;
        }

        /// <summary>The direction a road runs on the map, from its start to its end.</summary>
        private static float2 Heading(EntityManager em, Entity edge)
        {
            if (!em.HasComponent<Curve>(edge)) return default;
            var curve = em.GetComponentData<Curve>(edge).m_Bezier;
            return math.normalizesafe(curve.d.xz - curve.a.xz);
        }

        /// <summary>The way round at which a road's copy keeps its compass direction on
        /// <paramref name="edge"/>: 0 (as copied) when this road runs more the way the copied
        /// one did than against it, else 1 (end for end).</summary>
        private static int CompassRotation(EntityManager em, Entity edge, MarkingClipboard clipboard)
            => math.dot(clipboard.heading, Heading(em, edge)) >= 0f ? 0 : 1;

        /// <summary>The rotation at which a copy goes back the way round it was taken, for a
        /// copy that returns to the place it came from (the import of a city's markings):
        /// a junction's at 0, its roads being in the same clockwise order as when it was
        /// copied; a road's the way round that keeps the heading stored with the copy
        /// (<see cref="CompassRotation"/>).</summary>
        public static int HomeRotation(EntityManager em, Entity owner, MarkingClipboard clipboard)
            => clipboard.isRoad ? CompassRotation(em, owner, clipboard) : 0;

        private static int Rotated(int road, int rotation, int count) => ((road + rotation) % count + count) % count;

        /// <summary>Names a dot of the junction; <see cref="MarkingDotKey.None"/> when the dot
        /// is not there (its road is gone, or the road's lanes changed). For a road's own dots
        /// <paramref name="roads"/> are its rows (<see cref="CollectRows"/>).</summary>
        private static MarkingDotKey KeyOf(List<Road> roads, Entity edge, int gapIndex)
        {
            // 0 for a junction's dot, as for each of a junction's roads.
            int alongRow = MarkingEndpointExtractor.RowOf(gapIndex);
            for (int r = 0; r < roads.Count; r++)
            {
                if (roads[r].edge != edge || roads[r].row != alongRow) continue;
                var row = RowOf(gapIndex);
                var gaps = roads[r].rows[(int)row];
                int index = gaps.IndexOf(gapIndex);
                if (index < 0) return MarkingDotKey.None;
                // Seen from the junction, a road that ends here has its left kerb on the right.
                return new MarkingDotKey { road = r, row = row, ordinal = roads[r].nodeIsStart ? index : gaps.Count - 1 - index };
            }
            return MarkingDotKey.None;
        }

        /// <summary>Where a copied road lands at <paramref name="rotation"/>. On a junction:
        /// the road that many further round. On a road: the row of dots for the copied row
        /// (<see cref="AnchoredRow"/>), at rotation 0 as copied, start to start,
        /// at rotation 1 end for end, the row then as seen from the road's end. False when
        /// there is no such road or row.</summary>
        private static bool TryPlace(MarkingClipboard clipboard, Target target, int road, int rotation, out Road place)
        {
            place = null;
            if (road < 0) return false;
            if (!target.isRoad)
            {
                if (road >= target.roads.Count) return false;
                place = target.roads[Rotated(road, rotation, target.roads.Count)];
                return true;
            }
            if (road >= clipboard.rows.Count) return false;
            bool asCopied = Rotated(rotation, 0, 2) == 0;
            int toRow = AnchoredRow(clipboard.rows[road], asCopied, target.length, target.rowNumbers);
            if (toRow < 0) return false;
            var rows = asCopied ? target.roads : target.turned;
            for (int r = 0; r < rows.Count; r++)
            {
                if (rows[r].row != toRow) continue;
                place = rows[r];
                return true;
            }
            return false;
        }

        /// <summary>The junction's dot for a copied one, <paramref name="rotation"/> roads
        /// further round (a road's: see <see cref="TryPlace"/>). False when the junction has no
        /// such road, or the road no such dot.</summary>
        private static bool TryResolve(MarkingClipboard clipboard, Target target, MarkingDotKey key, int rotation, out Road road, out int gapIndex)
        {
            gapIndex = 0;
            if (!TryPlace(clipboard, target, key.road, rotation, out road)) return false;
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

        /// <summary>The junction's or the road's markings and switches, or null when it has
        /// neither.</summary>
        public static MarkingClipboard Copy(EntityManager em, Entity node)
        {
            if (!CanCopy(em, node)) return null;
            bool isRoad = IsRoad(em, node);
            var endpoints = MarkingEndpointExtractor.Extract(em, node);
            var roads = new List<Road>();
            if (isRoad) CollectRows(node, endpoints, fromStart: true, roads);
            else CollectRoads(em, node, endpoints, roads);
            var clipboard = new MarkingClipboard { isRoad = isRoad, hideGameMarkings = IsGameMarkingsHidden(em, node) };
            if (isRoad)
            {
                MarkingEndpointExtractor.TryGetRoadLayout(em, node, s_Gaps, out float length);
                for (int r = 0; r < roads.Count; r++) clipboard.rows.Add(AnchorOf(roads[r].row, length));
                clipboard.heading = Heading(em, node);
            }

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
                // A road has no kerb corners, and no centre to tell their sides by.
                float3 centre = isRoad ? default : em.GetComponentData<Node>(node).m_Position;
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

            if (isRoad && em.HasBuffer<MarkingEdgeLine>(node))
            {
                var edgeLines = em.GetBuffer<MarkingEdgeLine>(node, isReadOnly: true);
                for (int i = 0; i < edgeLines.Length; i++)
                    clipboard.edgeLines.Add(new MarkingClipboard.EdgeLine { lateralM = edgeLines[i].lateralM, mode = edgeLines[i].mode, style = edgeLines[i].style });
            }

            Mod.log.Debug($"marking clipboard: copied {(isRoad ? "road" : "node")} {node.Index}: {roads.Count} {(isRoad ? "row(s)" : "road(s)")}, {clipboard.lines.Count} line(s), {clipboard.areas.Count} fill(s), {clipboard.offsets.Count} dot offset(s), {clipboard.approaches.Count} road setting(s), {clipboard.edgeLines.Count} game line choice(s), game markings hidden={clipboard.hideGameMarkings}");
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

        /// <summary>What Paste needs to know about the junction or road it writes to.</summary>
        private sealed class Target
        {
            public readonly List<Road> roads = new List<Road>();
            public List<MarkingEndpoint> endpoints;
            public List<MarkingCornerAnchor> corners;
            public readonly Dictionary<(int road, bool right), int> cornerByKey = new Dictionary<(int road, bool right), int>();

            /// <summary>A road: <see cref="roads"/> are then its rows of dots, start to end.</summary>
            public bool isRoad;
            /// <summary>The same rows as seen from the road's end, for a paste end for end.</summary>
            public readonly List<Road> turned = new List<Road>();
            /// <summary>The rows' numbers, start to end, and the road's length
            /// (<see cref="AnchoredRow"/>).</summary>
            public readonly List<int> rowNumbers = new List<int>();
            public float length;
            /// <summary>Where the game's lines run across the road
            /// (MarkingEdgeLineExtractor.CollectBoundaries), and its lane layout.</summary>
            public readonly List<float> boundaries = new List<float>();
            public uint signature;

            /// <summary>How many ways round a copy goes on: one per road of a junction; on a
            /// road two, as copied and end for end.</summary>
            public int Rotations => isRoad ? 2 : roads.Count;
        }

        private static readonly List<(int gap, float f)> s_Gaps = new List<(int, float)>(16);

        private static Target ReadTarget(EntityManager em, Entity node)
        {
            var target = new Target
            {
                endpoints = MarkingEndpointExtractor.Extract(em, node),
                corners = MarkingEndpointExtractor.ExtractCornerAnchors(em, node),
            };
            if (IsRoad(em, node))
            {
                target.isRoad = true;
                CollectRows(node, target.endpoints, fromStart: true, target.roads);
                CollectRows(node, target.endpoints, fromStart: false, target.turned);
                for (int r = 0; r < target.roads.Count; r++) target.rowNumbers.Add(target.roads[r].row);
                MarkingEndpointExtractor.TryGetRoadLayout(em, node, s_Gaps, out target.length);
                MarkingEdgeLineExtractor.CollectBoundaries(em, node, target.boundaries);
                target.signature = LaneConnectorUtils.Signature(em, node);
                return target;
            }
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
            /// <summary>A road: the choices for the game's lines that it has.</summary>
            public readonly List<MarkingEdgeLine> edgeLines = new List<MarkingEdgeLine>();
            /// <summary>Lines and fills with a dot that has no counterpart.</summary>
            public int skipped;
            /// <summary>Moved dots that have no counterpart.</summary>
            public int skippedDots;
            /// <summary>A road: choices for a line of the game's that it does not have.</summary>
            public int skippedChoices;

            public int Pasted => lines.Count + areas.Count;
        }

        /// <summary>What a paste wrote and what it left out, for the panel's result line.</summary>
        public struct PasteResult
        {
            /// <summary>Lines and fills.</summary>
            public int drawn;
            public int movedDots;
            /// <summary>A road: the game's lines a choice was set for.</summary>
            public int lineChoices;
            /// <summary>Lines and fills with a dot that has no counterpart, moved dots without
            /// one, and choices for a line the road does not have.</summary>
            public int skipped;
        }

        /// <summary>Works out what a paste at <paramref name="rotation"/> writes: copied road i
        /// goes to the junction's road i + rotation in the same clockwise order, each dot to
        /// the dot at the same place across that road. On a road: each copied row of dots goes
        /// to the row <see cref="TryPlace"/> gives, each dot to the dot at the same place
        /// across the road, and each choice for one of the game's lines to the line at the
        /// same place across it. Writes nothing.</summary>
        private static Mapped Map(MarkingClipboard clipboard, Target target, int rotation)
        {
            var mapped = new Mapped();
            var roads = target.roads;

            for (int i = 0; i < clipboard.offsets.Count; i++)
            {
                var offset = clipboard.offsets[i];
                if (!TryResolve(clipboard, target, offset.dot, rotation, out var road, out int gap))
                {
                    mapped.skippedDots++;
                    continue;
                }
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
                if (!TryResolve(clipboard, target, line.a, rotation, out var roadA, out int gapA)
                    || !TryResolve(clipboard, target, line.b, rotation, out var roadB, out int gapB)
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
                    matched = TryMapVertex(clipboard, target, clipboard.vertices[area.firstVertex + v], rotation, lineMap, out var vertex);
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

            // A road's choices for the game's lines, by where each line runs across the road:
            // seen from the other end when the copy goes on end for end (as
            // MarkingEdgeLines.CarryOver). A choice for a line this road does not have is left
            // out and counted.
            if (target.isRoad)
            {
                bool asCopied = Rotated(rotation, 0, 2) == 0;
                for (int i = 0; i < clipboard.edgeLines.Count; i++)
                {
                    var choice = clipboard.edgeLines[i];
                    float lateral = asCopied ? choice.lateralM : -choice.lateralM;
                    bool found = false;
                    for (int b = 0; b < target.boundaries.Count && !found; b++)
                        found = math.abs(target.boundaries[b] - lateral) < MarkingEdgeLine.kMatchM;
                    if (!found)
                    {
                        mapped.skippedChoices++;
                        continue;
                    }
                    mapped.edgeLines.Add(new MarkingEdgeLine { lateralM = lateral, mode = choice.mode, style = choice.style, signature = target.signature });
                }
            }
            return mapped;
        }

        /// <summary>Dry run of <see cref="Paste"/> at one rotation, writing nothing: how many
        /// lines and fills it would paste and skip, how many dots it would move, and on how
        /// many roads it would set the crosswalk paint switch (on a road: for how many of the
        /// game's lines it would set a choice).</summary>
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
            roadSwitches = mapped.approaches.Count + mapped.edgeLines.Count;
        }

        /// <summary>Whether a paste at a rotation gives the junction anything of the copy that
        /// depends on the rotation, from the counts of the dry run: a line, a fill or a moved
        /// dot; for a copy of switches only, a road's crosswalk paint switch or a choice for
        /// one of the game's lines. (The "hide the game's markings" switch is the same at
        /// every rotation.) So a road's copy of choices for the game's lines with nothing
        /// drawn writes only the way round at which one of them has its line on the road:
        /// <see cref="TryBestRotation"/> pastes it at no other, and
        /// <see cref="TryNextRotation"/> flips it to no other.</summary>
        private static bool Writes(MarkingClipboard clipboard, int pasted, int movedDots, int roadSwitches)
            => clipboard.HasDrawings ? pasted + movedDots > 0 : roadSwitches > 0;

        /// <summary>The rotation a first paste uses: the one that pastes the most lines and
        /// fills, the smaller one when two paste as many. A rotation that would leave the
        /// junction with no line, fill or moved dot is never chosen; false when every rotation
        /// is like that, and the junction should then be left as it is. A copy of switches
        /// only goes on at rotation 0: the paste sets the switches and draws nothing.
        /// On a road, where a junction takes the smaller rotation or rotation 0, the way round
        /// is taken that keeps the copy's compass direction (<see cref="CompassRotation"/>):
        /// when both ways paste as many lines and fills, and for a copy of the "hide the
        /// game's markings" switch alone.
        /// A road's copy without a line, fill or moved dot that holds choices for the game's
        /// lines is judged by those choices, as another copy by its lines and fills: it goes
        /// on the way round that sets the most of them, the compass direction when both ways
        /// set as many. False when neither way sets one, and the road should then be left as
        /// it is: a paste would clear what is drawn on it and remove its own choices for
        /// nothing of the copy.</summary>
        public static bool TryBestRotation(EntityManager em, Entity node, MarkingClipboard clipboard, out int rotation)
        {
            rotation = 0;
            if (!CanPaste(em, node, clipboard)) return false;
            // The rotation tried first, which is kept when a later one pastes as many.
            int first = clipboard.isRoad ? CompassRotation(em, node, clipboard) : 0;
            rotation = first;
            bool drawings = clipboard.HasDrawings;
            // A copy of switches only goes on as it is. Not a road's copy of choices for the
            // game's lines: at least one of them has to have its line here.
            if (!drawings && !(clipboard.isRoad && clipboard.edgeLines.Count > 0)) return true;
            var target = ReadTarget(em, node);
            int best = -1;
            int count = target.Rotations;
            for (int i = 0; i < count; i++)
            {
                int r = Rotated(first, i, count);
                Preview(clipboard, target, r, out int pasted, out _, out int movedDots, out int roadSwitches);
                // What the rotations are compared by: lines and fills, or the choices set.
                int fits = drawings ? pasted : roadSwitches;
                if (!Writes(clipboard, pasted, movedDots, roadSwitches) || fits <= best) continue;
                best = fits;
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
            int count = target.Rotations;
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
        /// <paramref name="result"/> counts what was written and what was skipped: a line or
        /// fill is skipped when a dot of it has no counterpart here, a moved dot when it has
        /// none, a choice for one of the game's lines when the road has no such line. Writes
        /// whatever the rotation gives, also nothing: callers check with
        /// <see cref="TryBestRotation"/> or the dry run (Preview) first.</summary>
        public static bool Paste(EntityManager em, Entity node, MarkingClipboard clipboard, int rotation, out PasteResult result)
        {
            result = default;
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
            if (clipboard.isRoad)
            {
                // As the road panel leaves it (MarkingEdgeLines.Set): no buffer when every line
                // is the game's own.
                if (mapped.edgeLines.Count > 0) Write(em, node, mapped.edgeLines);
                else if (em.HasBuffer<MarkingEdgeLine>(node)) em.RemoveComponent<MarkingEdgeLine>(node);
                // The lane layout the drawing belongs to, as when it is drawn by hand.
                if (mapped.Pasted + mapped.offsets.Count > 0) MarkingEdgeLines.EnsureLayout(em, node);
                em.MarkUpdated(node);
            }

            result = new PasteResult
            {
                drawn = mapped.Pasted,
                movedDots = mapped.offsets.Count,
                lineChoices = mapped.edgeLines.Count,
                skipped = mapped.skipped + mapped.skippedDots + mapped.skippedChoices,
            };
            Mod.log.Debug($"marking clipboard: pasted to {(clipboard.isRoad ? "road" : "node")} {node.Index}, rotation {rotation}: {mapped.lines.Count} line(s), {mapped.areas.Count} fill(s), {mapped.offsets.Count} dot offset(s), {mapped.approaches.Count} road setting(s), {mapped.edgeLines.Count} game line choice(s); skipped {mapped.skipped} line(s) and fill(s), {mapped.skippedDots} dot offset(s), {mapped.skippedChoices} game line choice(s)");
            return true;
        }

        /// <summary>A copied fill vertex as this junction saves it; false when its dot, corner
        /// or one of its two lines has no counterpart here.</summary>
        private static bool TryMapVertex(MarkingClipboard clipboard, Target target, in MarkingClipboard.Vertex source, int rotation,
            Dictionary<int, int> lineMap, out MarkingAreaVertex vertex)
        {
            var roads = target.roads;
            var endpoints = target.endpoints;
            var corners = target.corners;
            var cornerByKey = target.cornerByKey;
            vertex = new MarkingAreaVertex { kind = source.kind, edgeToNext = source.edgeToNext };
            switch (source.kind)
            {
                case AreaAnchorKind.LaneEndpoint:
                    if (!TryResolve(clipboard, target, source.dot, rotation, out var road, out int gap)) return false;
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
        /// and the roads' crosswalk paint switches; on a road also the choices for the game's
        /// lines. The lines' parts are in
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
            if (em.HasBuffer<MarkingEdgeLine>(node))
            {
                var edgeLines = em.GetBuffer<MarkingEdgeLine>(node, isReadOnly: true);
                h.Add(edgeLines.Length);
                for (int i = 0; i < edgeLines.Length; i++)
                {
                    h.Add(edgeLines[i].lateralM);
                    h.Add((uint)edgeLines[i].mode);
                    h.Add(edgeLines[i].style);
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
