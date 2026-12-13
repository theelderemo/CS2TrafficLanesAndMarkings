using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.Topology;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// Moving what was drawn on one road (lines, their parts, fills, dot offsets) onto another:
    /// the pieces of a road the game split, and the roads of a stretch for Shift+click. A dot of
    /// one road is mapped to a dot of the other (<see cref="MapForPiece"/>,
    /// <see cref="MapForStretch"/>); a line or fill with a dot that has no counterpart is left
    /// out. Main thread.
    /// </summary>
    public static class MarkingRoadDrawing
    {
        // A dot maps to the other road's nearest row if that row is at most this far off along
        // the road: half the 8 m row step plus a margin, so a row in between always finds one.
        private const float kRowSnapM = 4.5f;
        // Lateral fractions this close are the same boundary (about 0.3 m on a 15 m road).
        private const float kFractionMatch = 0.02f;
        // A dot this far behind one of a road's end caps, in metres, is not on that road.
        private const float kOffRoadM = 0.5f;

        private static readonly List<(int gap, float f)> s_FromGaps = new List<(int, float)>(16);
        private static readonly List<(int gap, float f)> s_ToGaps = new List<(int, float)>(16);
        private static readonly List<MarkingEndpoint> s_FromDots = new List<MarkingEndpoint>(64);
        private static readonly List<MarkingEndpoint> s_ToDots = new List<MarkingEndpoint>(64);
        private static readonly List<int> s_FromRows = new List<int>(32);
        private static readonly List<int> s_ToRows = new List<int>(32);

        private static int Base(int gapIndex) => gapIndex % MarkingEndpointExtractor.kRowStride;

        /// <summary>The gap of <paramref name="to"/> on the boundary of <paramref name="baseGap"/>
        /// of <paramref name="from"/>, mirrored across the road when the two run opposite ways;
        /// -1 when it has none.</summary>
        private static int MapGap(int baseGap, bool sameWay)
        {
            float f = -1f;
            for (int i = 0; i < s_FromGaps.Count; i++)
                if (s_FromGaps[i].gap == baseGap) { f = s_FromGaps[i].f; break; }
            if (f < 0f) return -1;
            if (!sameWay) f = 1f - f;
            for (int i = 0; i < s_ToGaps.Count; i++)
                if (math.abs(s_ToGaps[i].f - f) < kFractionMatch) return s_ToGaps[i].gap;
            return -1;
        }

        /// <summary>Dots of a road the game split, mapped onto one of its pieces by where they
        /// are: each dot that lies on the piece goes to the piece's nearest row on the same
        /// boundary. The piece's rows start again at the cut, so a dot moves along the road by up
        /// to half a row step.</summary>
        public static void MapForPiece(EntityManager em, Entity from, Entity piece, bool sameWay, Dictionary<int, int> map)
        {
            map.Clear();
            if (!MarkingEndpointExtractor.TryGetRoadLayout(em, from, s_FromGaps, out _)
                || !MarkingEndpointExtractor.TryGetRoadLayout(em, piece, s_ToGaps, out _)) return;
            MarkingEndpointExtractor.ExtractRoadDots(em, from, s_FromDots);
            MarkingEndpointExtractor.ExtractRoadDots(em, piece, s_ToDots);
            var geometry = em.GetComponentData<EdgeGeometry>(piece);
            for (int i = 0; i < s_FromDots.Count; i++)
            {
                var dot = s_FromDots[i];
                if (!IsOnRoad(geometry, dot.position)) continue;
                int toBase = MapGap(Base(dot.gapIndex), sameWay);
                if (toBase < 0) continue;
                int best = -1;
                float bestSq = kRowSnapM * kRowSnapM;
                for (int j = 0; j < s_ToDots.Count; j++)
                {
                    if (Base(s_ToDots[j].gapIndex) != toBase) continue;
                    float sq = math.distancesq(s_ToDots[j].position.xz, dot.position.xz);
                    if (sq < bestSq) { bestSq = sq; best = j; }
                }
                if (best >= 0) map[dot.gapIndex] = s_ToDots[best].gapIndex;
            }
        }

        /// <summary>Dots of one road mapped onto another of its stretch by row: the end rows to
        /// the end rows (swapped when the roads run opposite ways), a row in between to the
        /// other road's row at the same distance from the same end. A row beyond the other
        /// road's length has no counterpart.</summary>
        public static void MapForStretch(EntityManager em, Entity from, Entity to, bool sameWay, Dictionary<int, int> map)
        {
            map.Clear();
            if (!MarkingEndpointExtractor.TryGetRoadLayout(em, from, s_FromGaps, out float fromLength)
                || !MarkingEndpointExtractor.TryGetRoadLayout(em, to, s_ToGaps, out float toLength)) return;
            MarkingEndpointExtractor.CollectRows(fromLength, s_FromRows);
            MarkingEndpointExtractor.CollectRows(toLength, s_ToRows);
            int end = MarkingEndpointExtractor.kEndRow;
            for (int r = 0; r < s_FromRows.Count; r++)
            {
                int row = s_FromRows[r];
                int toRow;
                if (row == 0) toRow = sameWay ? 0 : end;
                else if (row == end) toRow = sameWay ? end : 0;
                else
                {
                    float d = MarkingEndpointExtractor.RowDistance(row, fromLength);
                    float target = sameWay ? d : toLength - d;
                    toRow = -1;
                    float best = kRowSnapM;
                    for (int t = 0; t < s_ToRows.Count; t++)
                    {
                        float diff = math.abs(MarkingEndpointExtractor.RowDistance(s_ToRows[t], toLength) - target);
                        if (diff < best) { best = diff; toRow = s_ToRows[t]; }
                    }
                    if (toRow < 0) continue;
                }
                for (int g = 0; g < s_FromGaps.Count; g++)
                {
                    int toBase = MapGap(s_FromGaps[g].gap, sameWay);
                    if (toBase < 0) continue;
                    map[row * MarkingEndpointExtractor.kRowStride + s_FromGaps[g].gap] = toRow * MarkingEndpointExtractor.kRowStride + toBase;
                }
            }
        }

        /// <summary>Not behind either end cap of the road's centre line.</summary>
        private static bool IsOnRoad(in EdgeGeometry geometry, float3 point)
        {
            var start = MathUtils.Lerp(geometry.m_Start.m_Left, geometry.m_Start.m_Right, 0.5f);
            var end = MathUtils.Lerp(geometry.m_End.m_Left, geometry.m_End.m_Right, 0.5f);
            float2 into = math.normalizesafe(MathUtils.Tangent(start, 0f).xz);
            float2 back = -math.normalizesafe(MathUtils.Tangent(end, 1f).xz);
            return math.dot(point.xz - start.a.xz, into) >= -kOffRoadM
                   && math.dot(point.xz - end.d.xz, back) >= -kOffRoadM;
        }

        /// <summary>Index of the line between the two dots of <paramref name="edge"/>, either way
        /// round, or -1.</summary>
        public static int FindLine(DynamicBuffer<MarkingLine> lines, Entity edge, int gapA, int gapB)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.sourceEdge != edge || l.targetEdge != edge) continue;
                if ((l.sourceGapIndex == gapA && l.targetGapIndex == gapB) || (l.sourceGapIndex == gapB && l.targetGapIndex == gapA)) return i;
            }
            return -1;
        }

        /// <summary>Adds <paramref name="line"/> of road <paramref name="from"/> to road
        /// <paramref name="to"/> through the dot map. Returns its index there (also when it was
        /// there already), or -1 when a dot has no counterpart.</summary>
        public static int AddLine(EntityManager em, Entity from, MarkingLine line, Entity to, Dictionary<int, int> map)
        {
            if (line.sourceEdge != from || line.targetEdge != from) return -1;
            if (!map.TryGetValue(line.sourceGapIndex, out int a) || !map.TryGetValue(line.targetGapIndex, out int b) || a == b) return -1;
            if (!em.HasBuffer<MarkingLine>(to)) em.AddBuffer<MarkingLine>(to);
            var lines = em.GetBuffer<MarkingLine>(to);
            int found = FindLine(lines, to, a, b);
            if (found >= 0) return found;
            line.sourceEdge = to;
            line.targetEdge = to;
            line.sourceGapIndex = a;
            line.targetGapIndex = b;
            lines.Add(line);
            Touch(em, to);
            return lines.Length - 1;
        }

        /// <summary>Removes the counterpart of <paramref name="line"/> from road
        /// <paramref name="to"/>; false when it has none.</summary>
        public static bool RemoveLine(EntityManager em, Entity from, MarkingLine line, Entity to, Dictionary<int, int> map)
        {
            if (!em.HasBuffer<MarkingLine>(to)) return false;
            if (!map.TryGetValue(line.sourceGapIndex, out int a) || !map.TryGetValue(line.targetGapIndex, out int b)) return false;
            var lines = em.GetBuffer<MarkingLine>(to);
            int found = FindLine(lines, to, a, b);
            if (found < 0) return false;
            lines.RemoveAt(found);
            MarkingTopologySystem.OnLineRemoved(em, to, found);
            em.MarkUpdated(to);
            return true;
        }

        private static readonly List<MarkingAreaVertex> s_Vertices = new List<MarkingAreaVertex>(16);

        /// <summary>Adds area <paramref name="areaIndex"/> of road <paramref name="from"/> to
        /// road <paramref name="to"/>. Its vertices go through the dot map, and a vertex on a
        /// crossing of two lines needs both lines on <paramref name="to"/>
        /// (<paramref name="lineMap"/>: line index on from → on to). False when a vertex has no
        /// counterpart.</summary>
        public static bool AddArea(EntityManager em, Entity from, int areaIndex, Entity to, Dictionary<int, int> map, Dictionary<int, int> lineMap)
        {
            if (!em.HasBuffer<MarkingArea>(from) || !em.HasBuffer<MarkingAreaVertex>(from)) return false;
            var areas = em.GetBuffer<MarkingArea>(from, isReadOnly: true);
            if (areaIndex < 0 || areaIndex >= areas.Length) return false;
            var area = areas[areaIndex];
            var sourceVerts = em.GetBuffer<MarkingAreaVertex>(from, isReadOnly: true);
            if (area.firstVertex < 0 || area.firstVertex + area.vertexCount > sourceVerts.Length) return false;

            s_Vertices.Clear();
            for (int v = 0; v < area.vertexCount; v++)
            {
                var vertex = sourceVerts[area.firstVertex + v];
                if (vertex.IsLegacyIndexRef) return false;
                switch (vertex.kind)
                {
                    case AreaAnchorKind.LaneEndpoint:
                        if (vertex.refEdgeA != from || !map.TryGetValue(vertex.refGap, out int gap)) return false;
                        vertex.refEdgeA = to;
                        vertex.refGap = gap;
                        break;
                    case AreaAnchorKind.LineIntersection:
                        MarkingIntersectionExtractor.Unpack(vertex.refIndex, out int lineA, out int lineB, out int hit);
                        if (!lineMap.TryGetValue(lineA, out int toA) || !lineMap.TryGetValue(lineB, out int toB)) return false;
                        // Packed with the lower index first; a crossing's hit order follows line A.
                        if (toA > toB) return false;
                        vertex.refIndex = MarkingIntersectionExtractor.Pack(toA, toB, hit);
                        break;
                    default:
                        return false;
                }
                s_Vertices.Add(vertex);
            }
            ResolvePositions(em, to);

            if (!em.HasBuffer<MarkingArea>(to)) em.AddBuffer<MarkingArea>(to);
            if (!em.HasBuffer<MarkingAreaVertex>(to)) em.AddBuffer<MarkingAreaVertex>(to);
            var toVerts = em.GetBuffer<MarkingAreaVertex>(to);
            area.firstVertex = toVerts.Length;
            for (int v = 0; v < s_Vertices.Count; v++) toVerts.Add(s_Vertices[v]);
            em.GetBuffer<MarkingArea>(to).Add(area);
            Touch(em, to);
            return true;
        }

        /// <summary>Vertices keep the world position of their dot as a fallback
        /// (MarkingAreaVertex.refPos); the copies get the position of their new dot.</summary>
        private static void ResolvePositions(EntityManager em, Entity to)
        {
            var dots = MarkingEndpointExtractor.Extract(em, to);
            for (int v = 0; v < s_Vertices.Count; v++)
            {
                var vertex = s_Vertices[v];
                if (vertex.kind != AreaAnchorKind.LaneEndpoint) continue;
                for (int d = 0; d < dots.Count; d++)
                {
                    if (dots[d].gapIndex != vertex.refGap) continue;
                    vertex.refPos = dots[d].position;
                    break;
                }
                s_Vertices[v] = vertex;
            }
        }

        private static readonly Dictionary<int, int> s_Map = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> s_LineMap = new Dictionary<int, int>();

        /// <summary>Carries what was drawn on a road the game split to one of its pieces: the
        /// lines with both dots on the piece (with their parts' styles and visibility), the fills
        /// with every vertex there, and the dot offsets. A line across the cut is dropped, and so
        /// is a fill across it. Called from SegmentRuleSystem through
        /// <see cref="MarkingEdgeLines.CarryOver"/>.</summary>
        public static void CarryOver(EntityManager em, Entity from, Entity piece, bool sameWay)
        {
            if (!em.HasBuffer<MarkingLine>(from) && !em.HasBuffer<MarkingArea>(from) && !em.HasBuffer<MarkingPointOffset>(from)) return;
            if (em.HasBuffer<MarkingLine>(piece) || em.HasBuffer<MarkingArea>(piece)) return;
            MapForPiece(em, from, piece, sameWay, s_Map);
            if (s_Map.Count == 0) return;

            int lines = 0, dropped = 0;
            s_LineMap.Clear();
            if (em.HasBuffer<MarkingLine>(from))
            {
                int count = em.GetBuffer<MarkingLine>(from, isReadOnly: true).Length;
                for (int i = 0; i < count; i++)
                {
                    var line = em.GetBuffer<MarkingLine>(from, isReadOnly: true)[i];
                    int added = AddLine(em, from, line, piece, s_Map);
                    if (added < 0) { dropped++; continue; }
                    s_LineMap[i] = added;
                    lines++;
                    CopySegments(em, from, i, piece, added);
                }
            }

            int areas = 0, areasDropped = 0;
            if (em.HasBuffer<MarkingArea>(from))
            {
                int count = em.GetBuffer<MarkingArea>(from, isReadOnly: true).Length;
                for (int a = 0; a < count; a++)
                {
                    if (AddArea(em, from, a, piece, s_Map, s_LineMap)) areas++;
                    else areasDropped++;
                }
            }

            if (em.HasBuffer<MarkingPointOffset>(from))
            {
                var source = em.GetBuffer<MarkingPointOffset>(from, isReadOnly: true);
                var moved = new List<MarkingPointOffset>(source.Length);
                for (int i = 0; i < source.Length; i++)
                {
                    if (source[i].edge != from || !s_Map.TryGetValue(source[i].gapIndex, out int gap)) continue;
                    // Positive offsets point to the road's right, which is the other side on a
                    // piece that runs the other way.
                    moved.Add(new MarkingPointOffset { edge = piece, gapIndex = gap, offsetM = sameWay ? source[i].offsetM : -source[i].offsetM });
                }
                if (moved.Count > 0)
                {
                    var target = em.HasBuffer<MarkingPointOffset>(piece) ? em.GetBuffer<MarkingPointOffset>(piece) : em.AddBuffer<MarkingPointOffset>(piece);
                    for (int i = 0; i < moved.Count; i++) target.Add(moved[i]);
                    Touch(em, piece);
                }
            }

            if (lines + areas > 0 || dropped + areasDropped > 0)
                Mod.log.Debug($"road markings: edge {from.Index} → piece {piece.Index}: {lines} line(s) and {areas} fill(s) carried, {dropped} line(s) and {areasDropped} fill(s) not on this piece");
        }

        /// <summary>The parts of a line, so the piece's topology inherits their styles and
        /// visibility when it splits the line again.</summary>
        private static void CopySegments(EntityManager em, Entity from, int lineIndex, Entity to, int toLine)
        {
            if (!em.HasBuffer<MarkingSegment>(from)) return;
            var source = em.GetBuffer<MarkingSegment>(from, isReadOnly: true);
            var copies = new List<MarkingSegment>(4);
            for (int s = 0; s < source.Length; s++)
            {
                if (source[s].lineIndex != lineIndex) continue;
                var seg = source[s];
                seg.lineIndex = toLine;
                copies.Add(seg);
            }
            if (copies.Count == 0) return;
            var target = em.HasBuffer<MarkingSegment>(to) ? em.GetBuffer<MarkingSegment>(to) : em.AddBuffer<MarkingSegment>(to);
            for (int s = 0; s < copies.Count; s++) target.Add(copies[s]);
        }

        /// <summary>Records the layout, has both topology systems work the road out again and
        /// the road rebuilt.</summary>
        private static void Touch(EntityManager em, Entity to)
        {
            MarkingEdgeLines.EnsureLayout(em, to);
            if (em.HasComponent<MarkingTopologyState>(to)) em.SetComponentData(to, new MarkingTopologyState { linesHash = 0 });
            if (em.HasComponent<MarkingAreaTopologyState>(to)) em.SetComponentData(to, new MarkingAreaTopologyState { combinedHash = 0 });
            em.MarkUpdated(to);
        }
    }
}
