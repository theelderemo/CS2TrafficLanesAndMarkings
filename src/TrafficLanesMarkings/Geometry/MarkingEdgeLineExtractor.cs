using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using SecondaryLane = Game.Net.SecondaryLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Geometry
{
    /// <summary>One of the game's lines along a road, as the road panel lists it.</summary>
    public struct MarkingRoadLine
    {
        /// <summary>Lateral position of the lane boundary, see <see cref="MarkingEdgeLine"/>.</summary>
        public float lateralM;
        /// <summary>Something is painted along it right now: the game's marking or its
        /// restyled replacement.</summary>
        public bool painted;
        /// <summary>Index of the player's setting in the edge's MarkingEdgeLine buffer, or -1.</summary>
        public int saved;
    }

    /// <summary>
    /// The game's lines along an edge, for the road panel and its overlay. A line is a boundary
    /// of a lane whose prefab hosts markings (SecondaryNetLane entries), named by its lateral
    /// position in the edge's composition: the same rule the secondary lane pass applies when
    /// it looks up the player's setting (CustomSecondaryLaneSystem.Tlm.cs), so the two agree.
    /// Main thread; reads only.
    /// </summary>
    public static class MarkingEdgeLineExtractor
    {
        // A painted piece shorter than this is a tick or a dash cap, not a line along the road.
        private const float kMinPaintedLengthM = 1f;
        // A painted piece whose direction is further than this from the road's (cos 45°) runs
        // across it: a stop line or a parking tick.
        private const float kAlongCos = 0.7f;
        // A painted piece further than this from every boundary belongs to none (a marking the
        // game offsets into a lane).
        private const float kPaintedMatchM = 1f;

        /// <summary>Composition width the game places lanes by (LaneSystem.CreateEdgeLane:
        /// t = x / max(1, width) + 0.5), or false when the edge has no composition yet.</summary>
        public static bool TryGetWidth(EntityManager em, Entity edge, out float width)
        {
            width = 0f;
            if (!em.HasComponent<Composition>(edge)) return false;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasComponent<NetCompositionData>(composition)) return false;
            width = math.max(1f, em.GetComponentData<NetCompositionData>(composition).m_Width);
            return true;
        }

        /// <summary>Lateral positions of the boundaries of every marking-hosting lane, sorted
        /// left to right, touching boundaries merged.</summary>
        public static void CollectBoundaries(EntityManager em, Entity edge, List<float> into)
        {
            into.Clear();
            if (!em.HasComponent<Composition>(edge)) return;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasBuffer<NetCompositionLane>(composition)) return;
            var lanes = em.GetBuffer<NetCompositionLane>(composition, isReadOnly: true);
            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                if ((lane.m_Flags & (LaneFlags.Secondary | LaneFlags.Utility | LaneFlags.Master)) != 0) continue;
                if (!em.HasBuffer<SecondaryNetLane>(lane.m_Lane) || em.GetBuffer<SecondaryNetLane>(lane.m_Lane, isReadOnly: true).Length == 0) continue;
                if (!em.HasComponent<NetLaneData>(lane.m_Lane)) continue;
                float half = em.GetComponentData<NetLaneData>(lane.m_Lane).m_Width * 0.5f;
                AddUnique(into, lane.m_Position.x - half);
                AddUnique(into, lane.m_Position.x + half);
            }
            into.Sort();
        }

        private static void AddUnique(List<float> list, float x)
        {
            for (int i = 0; i < list.Count; i++)
                if (math.abs(list[i] - x) < MarkingEdgeLine.kMatchM) return;
            list.Add(x);
        }

        /// <summary>The lines the road panel lists, left to right: every boundary something is
        /// painted along, and every one the player has a setting for.</summary>
        public static void CollectRows(EntityManager em, Entity edge, List<MarkingRoadLine> into, List<float> scratch)
        {
            into.Clear();
            CollectBoundaries(em, edge, scratch);
            for (int i = 0; i < scratch.Count; i++)
                into.Add(new MarkingRoadLine { lateralM = scratch[i], saved = -1 });

            MarkPainted(em, edge, into);

            if (em.HasBuffer<MarkingEdgeLine>(edge))
            {
                var saved = em.GetBuffer<MarkingEdgeLine>(edge, isReadOnly: true);
                for (int s = 0; s < saved.Length; s++)
                {
                    int row = FindRow(into, saved[s].lateralM);
                    if (row < 0)
                    {
                        into.Add(new MarkingRoadLine { lateralM = saved[s].lateralM, saved = s });
                        continue;
                    }
                    var r = into[row];
                    r.saved = s;
                    into[row] = r;
                }
            }

            for (int i = into.Count - 1; i >= 0; i--)
                if (!into[i].painted && into[i].saved < 0) into.RemoveAt(i);
            into.Sort((a, b) => a.lateralM.CompareTo(b.lateralM));
        }

        public static int FindRow(List<MarkingRoadLine> rows, float lateralM)
        {
            for (int i = 0; i < rows.Count; i++)
                if (math.abs(rows[i].lateralM - lateralM) < MarkingEdgeLine.kMatchM) return i;
            return -1;
        }

        /// <summary>Marks the boundaries the edge's secondary lanes run along. Pieces across the
        /// road and the editor's own lanes are left out.</summary>
        private static void MarkPainted(EntityManager em, Entity edge, List<MarkingRoadLine> rows)
        {
            if (rows.Count == 0 || !em.HasBuffer<SubLane>(edge) || !em.HasComponent<EdgeGeometry>(edge)) return;
            if (!TryGetWidth(em, edge, out float width)) return;
            var geometry = em.GetComponentData<EdgeGeometry>(edge);
            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!em.HasComponent<SecondaryLane>(lane) || !em.HasComponent<Curve>(lane)) continue;
                if (em.HasComponent<TLMSegmentLink>(lane) || em.HasComponent<TLMFillLink>(lane) || em.HasComponent<TLMAutoLink>(lane)) continue;
                var curve = em.GetComponentData<Curve>(lane);
                if (curve.m_Length < kMinPaintedLengthM) continue;
                float3 middle = MathUtils.Position(curve.m_Bezier, 0.5f);
                if (!TryGetLateral(geometry, width, middle, out float x, out float2 along)) continue;
                float2 direction = math.normalizesafe(MathUtils.Tangent(curve.m_Bezier, 0.5f).xz);
                if (math.abs(math.dot(direction, along)) < kAlongCos) continue;

                int best = -1;
                float bestDistance = kPaintedMatchM;
                for (int r = 0; r < rows.Count; r++)
                {
                    float d = math.abs(rows[r].lateralM - x);
                    if (d < bestDistance) { bestDistance = d; best = r; }
                }
                if (best < 0) continue;
                var row = rows[best];
                row.painted = true;
                rows[best] = row;
            }
        }

        /// <summary>Lateral position of <paramref name="point"/> on the edge (composition
        /// metres, positive to the right) and the road's direction there, from the nearer of
        /// the two geometry halves.</summary>
        public static bool TryGetLateral(in EdgeGeometry geometry, float width, float3 point, out float lateralM, out float2 along)
        {
            lateralM = 0f;
            along = default;
            float best = float.MaxValue;
            bool found = false;
            for (int h = 0; h < 2; h++)
            {
                var half = h == 0 ? geometry.m_Start : geometry.m_End;
                var centre = MathUtils.Lerp(half.m_Left, half.m_Right, 0.5f);
                float distance = MathUtils.Distance(centre.xz, point.xz, out float t);
                if (distance >= best) continue;
                float2 left = MathUtils.Position(half.m_Left, t).xz;
                float2 across = MathUtils.Position(half.m_Right, t).xz - left;
                float lengthSq = math.lengthsq(across);
                if (lengthSq < 1e-6f) continue;
                best = distance;
                found = true;
                float f = math.dot(point.xz - left, across) / lengthSq;
                lateralM = (f - 0.5f) * width;
                along = math.normalizesafe(MathUtils.Tangent(centre, t).xz);
            }
            return found;
        }

        /// <summary>The boundary at <paramref name="lateralM"/> as two curves, one per geometry
        /// half, placed the way the game places lanes. For the overlay.</summary>
        public static bool TryGetBoundaryCurves(EntityManager em, Entity edge, float lateralM, out Bezier4x3 start, out Bezier4x3 end)
        {
            start = default;
            end = default;
            if (!em.HasComponent<EdgeGeometry>(edge) || !TryGetWidth(em, edge, out float width)) return false;
            var geometry = em.GetComponentData<EdgeGeometry>(edge);
            float t = math.saturate(lateralM / width + 0.5f);
            start = MathUtils.Lerp(geometry.m_Start.m_Left, geometry.m_Start.m_Right, t);
            end = MathUtils.Lerp(geometry.m_End.m_Left, geometry.m_End.m_Right, t);
            return true;
        }
    }
}
