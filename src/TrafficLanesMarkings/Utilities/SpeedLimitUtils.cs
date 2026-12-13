using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Lanes;
using CarLane = Game.Net.CarLane;
using TrackLane = Game.Net.TrackLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>One driving or track lane of an edge, as Speed Limits shows it.</summary>
    public struct SpeedLane
    {
        /// <summary>NetCompositionLane.m_Index; names the lane in <see cref="SpeedLimit"/>.</summary>
        public int index;
        /// <summary>A point on the lane near the middle of the edge.</summary>
        public float3 position;
        /// <summary>Sideways place across the road, for ordering.</summary>
        public float order;
        /// <summary>The speed the lane has now, in m/s, before district modifiers.</summary>
        public float speed;
        /// <summary>The player set this lane's limit, directly or for the whole road.</summary>
        public bool overridden;
        /// <summary>No limit of its own; the speed is the city's default for the road type.</summary>
        public bool fromType;
    }

    /// <summary>An edge of a route and whether it runs against the edge the route was started
    /// from.</summary>
    public struct RouteEdge
    {
        public Entity edge;
        public bool flipped;
    }

    /// <summary>Speeds as the player reads them. The game drives at twice the number on its
    /// signs: the sign prefab that shows 40 stands for 80 km/h in the simulation (logged from
    /// TrafficSignData, 2026-12-11). So a displayed km/h is metres per second times 1.8, and
    /// mph is that converted.
    ///
    /// North American sign posts are not conversions of the European ones: the 25 sign stands
    /// for the same internal speed as the European 30, and so on down the table below
    /// (todo.md 3.9). With <c>naSigns</c> a speed that has such a sign is shown and picked as
    /// the number on that sign; speeds between them stay plain conversions.</summary>
    public static class SpeedUnits
    {
        private const float kKmh = 1.8f;
        private const float kMph = 1.8f * 0.621371f;
        // How close (m/s) a speed must be to a sign's speed to be shown as that sign.
        private const float kSignTolerance = 0.3f;

        /// <summary>The numbers on the North American speed signs, and the European sign that
        /// stands for the same internal speed, pair by pair.</summary>
        public static readonly int[] kNaSignsMph = { 25, 30, 35, 45, 55, 65, 70 };
        private static readonly int[] kNaSignsKmh = { 30, 40, 50, 60, 80, 100, 120 };

        public static int ToDisplay(float metresPerSecond, bool mph) => ToDisplay(metresPerSecond, mph, naSigns: false);

        public static int ToDisplay(float metresPerSecond, bool mph, bool naSigns)
        {
            if (mph && naSigns)
            {
                for (int i = 0; i < kNaSignsKmh.Length; i++)
                {
                    if (math.abs(kNaSignsKmh[i] / kKmh - metresPerSecond) < kSignTolerance) return kNaSignsMph[i];
                }
            }
            return (int)math.round(metresPerSecond * (mph ? kMph : kKmh));
        }

        // The speeds the Speed Limits window offers. The same lists as kKmh, kMph and kMphNa in
        // SpeedLimitToolSystem, which keeps its own; keep the two in step.
        private static readonly int[] kOfferedKmh = { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140 };
        private static readonly int[] kOfferedMph = { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90 };
        private static readonly int[] kOfferedMphNa = { 25, 30, 35, 40, 45, 50, 55, 60, 65, 70 };

        /// <summary>The highest speed the Speed Limits window offers in this unit whose
        /// speed in the game is not above <paramref name="metresPerSecond"/>; the lowest it
        /// offers when every one is above.</summary>
        public static int RoundDownOffered(float metresPerSecond, bool mph, bool naSigns)
        {
            int[] offered = mph ? (naSigns ? kOfferedMphNa : kOfferedMph) : kOfferedKmh;
            // By the game's speed, not the number: with North American signs a plain mph
            // value can stand for more than the next sign number up (40 mph > the 45 sign).
            int best = -1, lowest = offered[0];
            float bestSpeed = float.MinValue, lowestSpeed = float.MaxValue;
            for (int i = 0; i < offered.Length; i++)
            {
                float speed = FromDisplay(offered[i], mph, naSigns);
                if (speed < lowestSpeed) { lowestSpeed = speed; lowest = offered[i]; }
                if (speed <= metresPerSecond + 0.01f && speed > bestSpeed) { bestSpeed = speed; best = offered[i]; }
            }
            return best >= 0 ? best : lowest;
        }

        public static float FromDisplay(int value, bool mph) => FromDisplay(value, mph, naSigns: false);

        public static float FromDisplay(int value, bool mph, bool naSigns)
        {
            if (mph && naSigns)
            {
                int i = System.Array.IndexOf(kNaSignsMph, value);
                if (i >= 0) return kNaSignsKmh[i] / kKmh;
            }
            return value / (mph ? kMph : kKmh);
        }
    }

    /// <summary>Reading and writing <see cref="SpeedLimit"/>. Main thread only.</summary>
    public static class SpeedLimitUtils
    {
        private const int kRouteMaxEdges = 400;
        private const float kSameSpeed = 0.3f;
        private const float kLanePositionTolerance = 0.1f;

        public static bool IsUnlimited(float speed) => speed >= SpeedLimit.kUnlimited - 1f;

        /// <summary>A road or a track that is neither a tool preview nor being removed.</summary>
        public static bool IsEligible(EntityManager em, Entity edge)
        {
            if (edge == Entity.Null || !em.HasComponent<Edge>(edge) || !em.HasBuffer<SubLane>(edge)) return false;
            if (em.HasComponent<Temp>(edge) || em.HasComponent<Deleted>(edge)) return false;
            return em.HasComponent<Road>(edge) || em.HasComponent<TrainTrack>(edge)
                || em.HasComponent<TramTrack>(edge) || em.HasComponent<SubwayTrack>(edge);
        }

        public static float3 Midpoint(EntityManager em, Entity edge)
            => MathUtils.Position(em.GetComponentData<Curve>(edge).m_Bezier, 0.5f);

        /// <summary>Lists the edge's car and track lanes, left to right as seen along the
        /// edge. Path-finding-only lanes (masters), bicycle-only lanes and the short lanes of
        /// side connections are left out. Returns false when there are none.</summary>
        public static bool CollectLanes(EntityManager em, Entity edge, List<SpeedLane> lanes)
        {
            lanes.Clear();
            if (!IsEligible(em, edge)) return false;

            var bezier = em.GetComponentData<Curve>(edge).m_Bezier;
            float3 middle = MathUtils.Position(bezier, 0.5f);
            float3 tangent = MathUtils.Tangent(bezier, 0.5f);
            float2 right = math.normalizesafe(new float2(tangent.z, -tangent.x));
            bool wholeRoad = false;
            ulong laneMask = 0;
            if (em.HasBuffer<SpeedLimit>(edge))
            {
                var limits = em.GetBuffer<SpeedLimit>(edge, isReadOnly: true);
                for (int i = 0; i < limits.Length; i++)
                {
                    if (limits[i].lane == SpeedLimit.kWholeRoad) wholeRoad = true;
                    else if (limits[i].lane < 64) laneMask |= 1ul << limits[i].lane;
                }
            }

            bool typeDefault = HasTypeDefault(em, edge);

            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!em.HasComponent<EdgeLane>(lane) || em.HasComponent<MasterLane>(lane) || em.HasComponent<Deleted>(lane)) continue;

                bool isCar = em.HasComponent<CarLane>(lane);
                bool isTrack = em.HasComponent<TrackLane>(lane);
                if (!isCar && !isTrack) continue;
                if (isCar && !isTrack)
                {
                    Entity prefab = em.GetComponentData<PrefabRef>(lane).m_Prefab;
                    if (!em.HasComponent<CarLaneData>(prefab)
                        || (em.GetComponentData<CarLaneData>(prefab).m_RoadTypes & RoadTypes.Car) == 0) continue;
                }

                // A long edge has two lane entities per lane, one for each half; the one that
                // comes nearest the middle of the edge is used, at that point.
                var curve = em.GetComponentData<Curve>(lane).m_Bezier;
                MathUtils.Distance(curve.xz, middle.xz, out float t);
                float3 position = MathUtils.Position(curve, t);
                int index = em.GetComponentData<Lane>(lane).m_MiddleNode.GetLaneIndex() & 0xFF;
                float distanceSq = math.distancesq(position, middle);

                int existing = -1;
                for (int k = 0; k < lanes.Count; k++)
                {
                    if (lanes[k].index == index) { existing = k; break; }
                }
                if (existing >= 0 && math.distancesq(lanes[existing].position, middle) <= distanceSq) continue;

                var item = new SpeedLane
                {
                    index = index,
                    position = position,
                    order = math.dot(position.xz - middle.xz, right),
                    speed = isCar ? em.GetComponentData<CarLane>(lane).m_DefaultSpeedLimit
                                  : em.GetComponentData<TrackLane>(lane).m_SpeedLimit,
                    overridden = wholeRoad || (index < 64 && (laneMask & (1ul << index)) != 0),
                };
                item.fromType = !item.overridden && typeDefault;
                if (existing >= 0) lanes[existing] = item; else lanes.Add(item);
            }
            lanes.Sort((a, b) => a.order.CompareTo(b.order));
            return lanes.Count > 0;
        }

        /// <summary>Whether the city has a default speed for the edge's road type
        /// (RoadTypeSpeedSystem); it counts for the lanes without a limit of their own.</summary>
        public static bool HasTypeDefault(EntityManager em, Entity edge)
            => em.HasComponent<PrefabRef>(edge) && RoadTypeSpeedSystem.TryGet(em.GetComponentData<PrefabRef>(edge).m_Prefab, out _);

        /// <summary>The highest speed among the edge's lanes, which is the road's speed
        /// unless single lanes were given their own.</summary>
        public static bool TryGetEdgeSpeed(EntityManager em, Entity edge, List<SpeedLane> scratch, out float speed, out bool overridden)
            => TryGetEdgeSpeed(em, edge, scratch, out speed, out overridden, out _);

        /// <summary>The same; <paramref name="fromType"/> says the road has no limit of its own
        /// and takes the city's default for its type.</summary>
        public static bool TryGetEdgeSpeed(EntityManager em, Entity edge, List<SpeedLane> scratch, out float speed, out bool overridden, out bool fromType)
        {
            speed = 0f;
            overridden = false;
            fromType = false;
            if (!CollectLanes(em, edge, scratch)) return false;
            for (int i = 0; i < scratch.Count; i++) speed = math.max(speed, scratch[i].speed);
            overridden = em.HasBuffer<SpeedLimit>(edge);
            fromType = !overridden && HasTypeDefault(em, edge);
            return true;
        }

        /// <summary>Where the edge lies for the raycast, as NetUtils.GetCollisionMask reads
        /// the composition: a tunnel is underground only, a lowered road is both, everything
        /// else is above ground.</summary>
        public static void GetLayer(EntityManager em, Entity edge, out bool underground, out bool overground)
        {
            underground = false;
            overground = true;
            if (!em.HasComponent<Composition>(edge)) return;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasComponent<NetCompositionData>(composition)) return;
            CompositionFlags flags = em.GetComponentData<NetCompositionData>(composition).m_Flags;
            if ((flags.m_General & CompositionFlags.General.Tunnel) != 0)
            {
                underground = true;
                overground = false;
            }
            if (((flags.m_Left | flags.m_Right) & CompositionFlags.Side.Lowered) != 0) underground = true;
        }

        /// <summary>Sets one limit for every lane of the edge and drops single-lane limits;
        /// <paramref name="speed"/> null gives the edge back to the road's own speed. Returns
        /// false when nothing changed.</summary>
        public static bool SetEdge(EntityManager em, Entity edge, float? speed)
        {
            if (!IsEligible(em, edge)) return false;
            bool has = em.HasBuffer<SpeedLimit>(edge);
            if (speed == null)
            {
                if (!has) return false;
                em.RemoveComponent<SpeedLimit>(edge);
            }
            else
            {
                if (has)
                {
                    var current = em.GetBuffer<SpeedLimit>(edge, isReadOnly: true);
                    if (current.Length == 1 && current[0].lane == SpeedLimit.kWholeRoad
                        && math.abs(current[0].speed - speed.Value) < kSameSpeed) return false;
                }
                var limits = has ? em.GetBuffer<SpeedLimit>(edge) : em.AddBuffer<SpeedLimit>(edge);
                limits.Clear();
                limits.Add(new SpeedLimit { lane = SpeedLimit.kWholeRoad, speed = speed.Value });
            }
            MarkEdgeUpdated(em, edge, replan: true);
            return true;
        }

        /// <summary>Sets the limit of one lane; <paramref name="speed"/> null removes it, so
        /// the lane follows the whole-road limit or the road's own speed again.</summary>
        public static bool SetLane(EntityManager em, Entity edge, int lane, float? speed)
        {
            if (!IsEligible(em, edge) || lane < 0) return false;
            bool has = em.HasBuffer<SpeedLimit>(edge);
            if (!has && speed == null) return false;

            var limits = has ? em.GetBuffer<SpeedLimit>(edge) : em.AddBuffer<SpeedLimit>(edge);
            bool changed = false;
            bool found = false;
            for (int i = limits.Length - 1; i >= 0; i--)
            {
                if (limits[i].lane != lane) continue;
                if (speed == null)
                {
                    limits.RemoveAt(i);
                    changed = true;
                }
                else
                {
                    found = true;
                    if (math.abs(limits[i].speed - speed.Value) < kSameSpeed) continue;
                    var entry = limits[i];
                    entry.speed = speed.Value;
                    limits[i] = entry;
                    changed = true;
                }
            }
            if (speed != null && !found)
            {
                limits.Add(new SpeedLimit { lane = lane, speed = speed.Value, signature = LaneConnectorUtils.Signature(em, edge) });
                changed = true;
            }
            if (limits.Length == 0) em.RemoveComponent<SpeedLimit>(edge);
            if (changed) MarkEdgeUpdated(em, edge, replan: true);
            return changed;
        }

        /// <summary>Has the game build the edge's lanes again from its limits as they stand,
        /// for callers that changed whether limits count (the Speed Limits feature switch, a
        /// changed default for the road type), not the limits.</summary>
        public static void Refresh(EntityManager em, Entity edge)
        {
            if (em.HasComponent<Edge>(edge)) MarkEdgeUpdated(em, edge, replan: false);
        }

        /// <summary>The edge, the junctions at both ends and the roads meeting there are
        /// rebuilt: junction lanes take the mean speed of the lanes they join, and the game
        /// puts a speed sign where the speed changes from one road to the next. With
        /// <paramref name="replan"/>, vehicles already routed over the edge's lanes are sent
        /// for a new route (RouteReplan).</summary>
        private static void MarkEdgeUpdated(EntityManager em, Entity edge, bool replan)
        {
            var ends = em.GetComponentData<Edge>(edge);
            if (replan) RouteReplan.RequestEdgeLanes(em, edge);
            em.MarkUpdated(edge);
            if (em.Exists(ends.m_Start) && em.HasBuffer<ConnectedEdge>(ends.m_Start)) TrafficLightUtils.MarkJunctionUpdated(em, ends.m_Start);
            if (em.Exists(ends.m_End) && em.HasBuffer<ConnectedEdge>(ends.m_End)) TrafficLightUtils.MarkJunctionUpdated(em, ends.m_End);
        }

        /// <summary>The stretch the edge belongs to: from the edge both ways through every
        /// point where the same road simply continues, up to the first junction, dead end or
        /// change of road type. The edge itself comes first.</summary>
        public static void CollectRoute(EntityManager em, Entity edge, List<RouteEdge> route)
        {
            route.Clear();
            if (!IsEligible(em, edge)) return;
            route.Add(new RouteEdge { edge = edge });
            var ends = em.GetComponentData<Edge>(edge);
            Walk(em, edge, ends.m_End, route);
            Walk(em, edge, ends.m_Start, route);
        }

        private static void Walk(EntityManager em, Entity edge, Entity node, List<RouteEdge> route)
        {
            bool flipped = false;
            Entity prefab = em.GetComponentData<PrefabRef>(edge).m_Prefab;
            while (route.Count < kRouteMaxEdges)
            {
                if (!em.HasBuffer<ConnectedEdge>(node)) return;
                var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
                Entity next = Entity.Null;
                int others = 0;
                for (int i = 0; i < connected.Length; i++)
                {
                    Entity other = connected[i].m_Edge;
                    if (other == edge || !IsEligible(em, other)) continue;
                    var otherEnds = em.GetComponentData<Edge>(other);
                    if (otherEnds.m_Start != node && otherEnds.m_End != node) continue;
                    others++;
                    next = other;
                }
                if (others != 1 || em.GetComponentData<PrefabRef>(next).m_Prefab != prefab) return;
                for (int i = 0; i < route.Count; i++)
                {
                    if (route[i].edge == next) return;
                }

                var from = em.GetComponentData<Edge>(edge);
                var to = em.GetComponentData<Edge>(next);
                bool sameWay = (from.m_End == node) == (to.m_Start == node);
                flipped ^= !sameWay;
                route.Add(new RouteEdge { edge = next, flipped = flipped });
                node = to.m_Start == node ? to.m_End : to.m_Start;
                edge = next;
            }
        }

        /// <summary>The whole named street the edge belongs to, as the game joins roads of
        /// one type into an aggregate (Aggregated / AggregateElement, built by AggregateSystem
        /// by walking from road to road through the nodes). The edge itself comes first; the
        /// others follow in the order they are reached by the same walk, each with whether it
        /// runs against the first. An edge without an aggregate gives itself alone.</summary>
        public static void CollectNamedRoad(EntityManager em, Entity edge, List<RouteEdge> route)
        {
            route.Clear();
            if (!IsEligible(em, edge)) return;
            route.Add(new RouteEdge { edge = edge });
            if (!em.HasComponent<Aggregated>(edge)) return;
            Entity aggregate = em.GetComponentData<Aggregated>(edge).m_Aggregate;
            if (aggregate == Entity.Null || !em.HasBuffer<AggregateElement>(aggregate)) return;

            var members = new HashSet<Entity>();
            var elements = em.GetBuffer<AggregateElement>(aggregate, isReadOnly: true);
            for (int i = 0; i < elements.Length && members.Count < kRouteMaxEdges; i++)
            {
                Entity other = elements[i].m_Edge;
                if (other != edge && IsEligible(em, other)) members.Add(other);
            }

            var queue = new Queue<RouteEdge>();
            queue.Enqueue(route[0]);
            while (queue.Count > 0 && members.Count > 0)
            {
                RouteEdge from = queue.Dequeue();
                var ends = em.GetComponentData<Edge>(from.edge);
                for (int side = 0; side < 2; side++)
                {
                    Entity node = side == 0 ? ends.m_Start : ends.m_End;
                    if (!em.HasBuffer<ConnectedEdge>(node)) continue;
                    var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
                    for (int i = 0; i < connected.Length; i++)
                    {
                        Entity other = connected[i].m_Edge;
                        if (!members.Contains(other)) continue;
                        var to = em.GetComponentData<Edge>(other);
                        if (to.m_Start != node && to.m_End != node) continue;
                        members.Remove(other);
                        bool sameWay = (ends.m_End == node) == (to.m_Start == node);
                        var next = new RouteEdge { edge = other, flipped = from.flipped ^ !sameWay };
                        route.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }
            // Members the walk did not reach are still part of the street; their direction
            // is unknown, so a lane mapped onto them may be the wrong one.
            foreach (Entity other in members) route.Add(new RouteEdge { edge = other });
        }

        /// <summary>The lane of <paramref name="toEdge"/> that continues lane
        /// <paramref name="lane"/> of <paramref name="fromEdge"/>: the one at the same place
        /// across the road, mirrored when the two edges run against each other. -1 when the
        /// lane layouts do not match there.</summary>
        public static int MapLane(EntityManager em, Entity fromEdge, int lane, Entity toEdge, bool flipped)
        {
            if (fromEdge == toEdge) return lane;
            if (!TryGetCompositionLanes(em, fromEdge, out var fromLanes) || !TryGetCompositionLanes(em, toEdge, out var toLanes)) return -1;

            float x = float.NaN;
            for (int i = 0; i < fromLanes.Length; i++)
            {
                if (fromLanes[i].m_Index == lane && (fromLanes[i].m_Flags & LaneFlags.Master) == 0) { x = fromLanes[i].m_Position.x; break; }
            }
            if (float.IsNaN(x)) return -1;
            if (flipped) x = -x;

            for (int i = 0; i < toLanes.Length; i++)
            {
                var candidate = toLanes[i];
                if ((candidate.m_Flags & LaneFlags.Master) != 0 || (candidate.m_Flags & (LaneFlags.Road | LaneFlags.Track)) == 0) continue;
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

        /// <summary>Width of the edge's surface, for the hover ring.</summary>
        public static float Width(EntityManager em, Entity edge)
        {
            if (!em.HasComponent<Composition>(edge)) return 8f;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            return em.HasComponent<NetCompositionData>(composition) ? em.GetComponentData<NetCompositionData>(composition).m_Width : 8f;
        }

        /// <summary>Drops single-lane limits set for a lane layout the edge no longer has
        /// (the road was upgraded to another type). A whole-road limit stays. Returns how
        /// many were dropped.</summary>
        public static int RemoveStale(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<SpeedLimit>(edge)) return 0;
            uint signature = LaneConnectorUtils.Signature(em, edge);
            if (signature == 0) return 0;

            var limits = em.GetBuffer<SpeedLimit>(edge);
            int removed = 0;
            for (int i = limits.Length - 1; i >= 0; i--)
            {
                if (limits[i].lane == SpeedLimit.kWholeRoad || limits[i].signature == signature) continue;
                limits.RemoveAt(i);
                removed++;
            }
            if (limits.Length == 0) em.RemoveComponent<SpeedLimit>(edge);
            return removed;
        }
    }
}
