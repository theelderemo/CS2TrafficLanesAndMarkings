using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using CarLane = Game.Net.CarLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>One lane group of an edge: the unit Vehicle Restrictions works on.</summary>
    public struct LaneGroup
    {
        /// <summary>NetCompositionLane.m_Index of the group's path-finding lane.</summary>
        public int index;
        /// <summary>A point on that lane near the middle of the edge.</summary>
        public float3 position;
        /// <summary>Sideways place across the road, for ordering.</summary>
        public float order;
        public VehicleKinds banned;
    }

    /// <summary>Reading and writing <see cref="VehicleRestriction"/>. Main thread only.</summary>
    public static class VehicleRestrictionUtils
    {
        public static readonly VehicleKinds[] Kinds =
        {
            VehicleKinds.Cars, VehicleKinds.Taxis, VehicleKinds.Buses,
            VehicleKinds.Trucks, VehicleKinds.Services, VehicleKinds.Emergency,
        };

        private const float kLanePositionTolerance = 0.1f;

        public static bool HasRestrictions(EntityManager em, Entity edge) => em.HasBuffer<VehicleRestriction>(edge);

        public static VehicleKinds Get(EntityManager em, Entity edge, int lane)
        {
            if (!em.HasBuffer<VehicleRestriction>(edge)) return VehicleKinds.None;
            var buffer = em.GetBuffer<VehicleRestriction>(edge, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].lane == lane) return buffer[i].banned;
            }
            return VehicleKinds.None;
        }

        /// <summary>A lane the game plans car routes on: a car lane along a road that is not
        /// one of several driving lanes under a shared path-finding lane (those have
        /// SlaveLane), and that ordinary cars may use at all.</summary>
        private static bool IsGroupLane(EntityManager em, Entity lane)
        {
            if (!em.HasComponent<EdgeLane>(lane) || !em.HasComponent<CarLane>(lane) || em.HasComponent<SlaveLane>(lane) || em.HasComponent<Deleted>(lane)) return false;
            Entity prefab = em.GetComponentData<PrefabRef>(lane).m_Prefab;
            return em.HasComponent<CarLaneData>(prefab) && (em.GetComponentData<CarLaneData>(prefab).m_RoadTypes & RoadTypes.Car) != 0;
        }

        /// <summary>Lists the edge's lane groups, left to right as seen along the edge.
        /// Returns false when the edge is not a road or has none.</summary>
        public static bool CollectGroups(EntityManager em, Entity edge, List<LaneGroup> groups)
        {
            groups.Clear();
            if (!SpeedLimitUtils.IsEligible(em, edge) || !em.HasComponent<Road>(edge)) return false;

            var bezier = em.GetComponentData<Curve>(edge).m_Bezier;
            float3 middle = MathUtils.Position(bezier, 0.5f);
            float3 tangent = MathUtils.Tangent(bezier, 0.5f);
            float2 right = math.normalizesafe(new float2(tangent.z, -tangent.x));

            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!IsGroupLane(em, lane)) continue;

                var curve = em.GetComponentData<Curve>(lane).m_Bezier;
                MathUtils.Distance(curve.xz, middle.xz, out float t);
                float3 position = MathUtils.Position(curve, t);
                int index = em.GetComponentData<Lane>(lane).m_MiddleNode.GetLaneIndex() & 0xFF;

                int existing = -1;
                for (int k = 0; k < groups.Count; k++)
                {
                    if (groups[k].index == index) { existing = k; break; }
                }
                if (existing >= 0 && math.distancesq(groups[existing].position, middle) <= math.distancesq(position, middle)) continue;

                var item = new LaneGroup
                {
                    index = index,
                    position = position,
                    order = math.dot(position.xz - middle.xz, right),
                    banned = Get(em, edge, index),
                };
                if (existing >= 0) groups[existing] = item; else groups.Add(item);
            }
            groups.Sort((a, b) => a.order.CompareTo(b.order));
            return groups.Count > 0;
        }

        /// <summary>Bans or allows one vehicle group on one lane group. Returns false when
        /// that was already so.</summary>
        public static bool Set(EntityManager em, Entity edge, int lane, VehicleKinds kind, bool banned)
        {
            if (!SpeedLimitUtils.IsEligible(em, edge) || lane < 0) return false;
            VehicleKinds before = Get(em, edge, lane);
            VehicleKinds after = banned ? before | kind : before & ~kind;
            if (after == before) return false;

            var buffer = em.HasBuffer<VehicleRestriction>(edge) ? em.GetBuffer<VehicleRestriction>(edge) : em.AddBuffer<VehicleRestriction>(edge);
            for (int i = buffer.Length - 1; i >= 0; i--)
            {
                if (buffer[i].lane == lane) buffer.RemoveAt(i);
            }
            if (after != VehicleKinds.None)
                buffer.Add(new VehicleRestriction { lane = lane, banned = after, signature = LaneConnectorUtils.Signature(em, edge) });
            if (buffer.Length == 0) em.RemoveComponent<VehicleRestriction>(edge);

            MarkLanes(em, edge, lane, replan: true);
            return true;
        }

        /// <summary>Has the game send every restricted lane group of the edge to path-finding
        /// again, for callers that changed whether restrictions count (the Vehicle
        /// Restrictions feature switch), not the restrictions.</summary>
        public static void Refresh(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<VehicleRestriction>(edge) || !em.HasBuffer<SubLane>(edge)) return;
            // Copied first: tagging lanes is a structural change and ends the buffer handle.
            var groups = new List<int>();
            var buffer = em.GetBuffer<VehicleRestriction>(edge, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++) groups.Add(buffer[i].lane);
            for (int i = 0; i < groups.Count; i++) MarkLanes(em, edge, groups[i], replan: false);
        }

        /// <summary>Removes every restriction of the edge. Returns how many lane groups had
        /// one.</summary>
        public static int Clear(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<VehicleRestriction>(edge)) return 0;
            var groups = new List<int>();
            var buffer = em.GetBuffer<VehicleRestriction>(edge, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++) groups.Add(buffer[i].lane);
            em.RemoveComponent<VehicleRestriction>(edge);
            if (em.HasBuffer<SubLane>(edge))
            {
                for (int i = 0; i < groups.Count; i++) MarkLanes(em, edge, groups[i], replan: false);
            }
            return groups.Count;
        }

        /// <summary>Has the game send the group's lanes to path-finding again; the lanes
        /// themselves do not change, so nothing is rebuilt. With <paramref name="replan"/>,
        /// vehicles already routed over them are sent for a new route (RouteReplan): the
        /// group's path-finding lane is what a route names.</summary>
        private static void MarkLanes(EntityManager em, Entity edge, int lane, bool replan)
        {
            var lanes = new List<Entity>();
            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity subLane = subLanes[i].m_SubLane;
                if (IsGroupLane(em, subLane) && (em.GetComponentData<Lane>(subLane).m_MiddleNode.GetLaneIndex() & 0xFF) == lane) lanes.Add(subLane);
            }
            for (int i = 0; i < lanes.Count; i++)
            {
                if (replan) RouteReplan.Request(lanes[i]);
                if (!em.HasComponent<PathfindUpdated>(lanes[i])) em.AddComponent<PathfindUpdated>(lanes[i]);
            }
        }

        /// <summary>The lane group of <paramref name="toEdge"/> that continues group
        /// <paramref name="lane"/> of <paramref name="fromEdge"/>: the one at the same place
        /// across the road, mirrored when the edges run against each other. -1 for none.</summary>
        public static int MapGroup(EntityManager em, Entity fromEdge, int lane, Entity toEdge, bool flipped)
        {
            if (fromEdge == toEdge) return lane;
            if (!TryGetCompositionLanes(em, fromEdge, out var fromLanes) || !TryGetCompositionLanes(em, toEdge, out var toLanes)) return -1;

            float x = float.NaN;
            for (int i = 0; i < fromLanes.Length; i++)
            {
                if (fromLanes[i].m_Index == lane && (fromLanes[i].m_Flags & LaneFlags.Slave) == 0) { x = fromLanes[i].m_Position.x; break; }
            }
            if (float.IsNaN(x)) return -1;
            if (flipped) x = -x;

            for (int i = 0; i < toLanes.Length; i++)
            {
                var candidate = toLanes[i];
                if ((candidate.m_Flags & LaneFlags.Slave) != 0 || (candidate.m_Flags & LaneFlags.Road) == 0) continue;
                if (math.abs(candidate.m_Position.x - x) < kLanePositionTolerance) return candidate.m_Index;
            }
            return -1;
        }

        private static bool TryGetCompositionLanes(EntityManager em, Entity edge, out DynamicBuffer<NetCompositionLane> lanes)
        {
            lanes = default;
            if (!em.HasComponent<Composition>(edge)) return false;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasBuffer<NetCompositionLane>(composition)) return false;
            lanes = em.GetBuffer<NetCompositionLane>(composition, isReadOnly: true);
            return true;
        }

        /// <summary>Drops restrictions set for a lane layout the edge no longer has. Returns
        /// how many were dropped.</summary>
        public static int RemoveStale(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<VehicleRestriction>(edge)) return 0;
            uint signature = LaneConnectorUtils.Signature(em, edge);
            if (signature == 0) return 0;

            var buffer = em.GetBuffer<VehicleRestriction>(edge);
            int removed = 0;
            for (int i = buffer.Length - 1; i >= 0; i--)
            {
                if (buffer[i].signature == signature) continue;
                buffer.RemoveAt(i);
                removed++;
            }
            if (buffer.Length == 0) em.RemoveComponent<VehicleRestriction>(edge);
            return removed;
        }
    }
}
