using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Systems.Lanes;
using CarLane = Game.Net.CarLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>
    /// A chain of road edges in driving order along the route. Open: nodes[0], edges[0],
    /// nodes[1], ..., edges[n-1], nodes[n]. Closed (a ring): edges[n-1] leads back to
    /// nodes[0], so there are as many nodes as edges.
    /// </summary>
    public class Route
    {
        public readonly List<Entity> edges = new List<Entity>();
        public readonly List<Entity> nodes = new List<Entity>();
        public readonly HashSet<Entity> edgeSet = new HashSet<Entity>();
        public bool closed;
        /// <summary>Metres along the road centre lines.</summary>
        public float length;

        public bool IsEmpty => edges.Count == 0;
        public Entity First => nodes.Count > 0 ? nodes[0] : Entity.Null;
        public Entity Last => nodes.Count > 0 ? nodes[nodes.Count - 1] : Entity.Null;

        public void Clear()
        {
            edges.Clear();
            nodes.Clear();
            edgeSet.Clear();
            closed = false;
            length = 0f;
        }

        public void CopyFrom(Route other)
        {
            Clear();
            edges.AddRange(other.edges);
            nodes.AddRange(other.nodes);
            edgeSet.UnionWith(other.edgeSet);
            closed = other.closed;
            length = other.length;
        }

        /// <summary>The nodes the route passes through: every node of a ring, every node but
        /// the two ends of an open route.</summary>
        public void InteriorNodes(List<Entity> result)
        {
            result.Clear();
            int from = closed ? 0 : 1;
            int to = closed ? nodes.Count : nodes.Count - 1;
            for (int i = from; i < to; i++) result.Add(nodes[i]);
        }
    }

    /// <summary>Finding and ordering routes for Adjust Roads. Main thread only.</summary>
    public static class RouteUtils
    {
        /// <summary>A road the route can run over: a road edge (tracks are left out) that is
        /// neither a tool preview nor being removed.</summary>
        public static bool IsRoad(EntityManager em, Entity edge)
            => SpeedLimitUtils.IsEligible(em, edge) && em.HasComponent<Road>(edge);

        /// <summary>The stretch the road belongs to, between the two nearest junctions: the
        /// walk Speed Limits uses for Shift+click (SpeedLimitUtils.CollectRoute), which also
        /// ends where the road type changes. Roads only.</summary>
        public static void CollectStretch(EntityManager em, Entity edge, List<Entity> result, List<RouteEdge> scratch)
        {
            result.Clear();
            if (!IsRoad(em, edge)) return;
            SpeedLimitUtils.CollectRoute(em, edge, scratch);
            for (int i = 0; i < scratch.Count; i++)
            {
                if (IsRoad(em, scratch[i].edge)) result.Add(scratch[i].edge);
            }
        }

        /// <summary>The whole named street the road belongs to (SpeedLimitUtils.CollectNamedRoad,
        /// the game's own aggregate). Roads only.</summary>
        public static void CollectStreet(EntityManager em, Entity edge, List<Entity> result, List<RouteEdge> scratch)
        {
            result.Clear();
            if (!IsRoad(em, edge)) return;
            SpeedLimitUtils.CollectNamedRoad(em, edge, scratch);
            for (int i = 0; i < scratch.Count; i++)
            {
                if (IsRoad(em, scratch[i].edge)) result.Add(scratch[i].edge);
            }
        }

        /// <summary>
        /// Orders <paramref name="edges"/> into one chain: every node is met by at most two of
        /// them and they hang together, either as a line with two ends or as a closed ring.
        /// Returns false (and leaves <paramref name="route"/> empty) for anything else: a
        /// branch, a gap, or a road that is not a road.
        /// </summary>
        public static bool Build(EntityManager em, IEnumerable<Entity> edges, Route route)
        {
            route.Clear();
            var byNode = new Dictionary<Entity, List<Entity>>();
            var set = new HashSet<Entity>();
            foreach (Entity edge in edges)
            {
                if (!set.Add(edge)) continue;
                if (!IsRoad(em, edge)) return false;
                var ends = em.GetComponentData<Edge>(edge);
                Attach(byNode, ends.m_Start, edge);
                Attach(byNode, ends.m_End, edge);
            }
            if (set.Count == 0) return false;

            Entity start = Entity.Null;
            int lineEnds = 0;
            foreach (var pair in byNode)
            {
                if (pair.Value.Count > 2) return false;
                if (pair.Value.Count == 1)
                {
                    lineEnds++;
                    if (start == Entity.Null) start = pair.Key;
                }
            }
            if (lineEnds != 0 && lineEnds != 2) return false;
            bool closed = lineEnds == 0;
            if (closed)
            {
                foreach (Entity edge in set)
                {
                    start = em.GetComponentData<Edge>(edge).m_Start;
                    break;
                }
            }

            var used = new HashSet<Entity>();
            Entity node = start;
            Entity previous = Entity.Null;
            route.nodes.Add(node);
            while (true)
            {
                Entity next = Entity.Null;
                var candidates = byNode[node];
                for (int i = 0; i < candidates.Count && next == Entity.Null; i++)
                {
                    if (candidates[i] != previous && !used.Contains(candidates[i])) next = candidates[i];
                }
                // A road that starts and ends at one node is listed there twice.
                if (next == Entity.Null && candidates.Count == 2 && candidates[0] == candidates[1] && !used.Contains(candidates[0])) next = candidates[0];
                if (next == Entity.Null) break;
                used.Add(next);
                route.edges.Add(next);
                var ends = em.GetComponentData<Edge>(next);
                node = ends.m_Start == node ? ends.m_End : ends.m_Start;
                previous = next;
                if (closed && node == start) break;
                route.nodes.Add(node);
            }
            if (used.Count != set.Count)
            {
                route.Clear();
                return false;
            }
            route.closed = closed;
            route.edgeSet.UnionWith(set);
            for (int i = 0; i < route.edges.Count; i++)
                route.length += em.HasComponent<Curve>(route.edges[i]) ? em.GetComponentData<Curve>(route.edges[i]).m_Length : 0f;
            return true;
        }

        private static void Attach(Dictionary<Entity, List<Entity>> byNode, Entity node, Entity edge)
        {
            if (!byNode.TryGetValue(node, out var list))
            {
                list = new List<Entity>(2);
                byNode[node] = list;
            }
            list.Add(edge);
        }

        /// <summary>Turns the route round: the last node becomes the first.</summary>
        public static void Reverse(Route route)
        {
            route.edges.Reverse();
            // A ring keeps its first node; the old last edge now leaves it.
            if (!route.closed) route.nodes.Reverse();
            else if (route.nodes.Count > 1) route.nodes.Reverse(1, route.nodes.Count - 1);
        }

        /// <summary>Whether the edge meets the node at one of its ends.</summary>
        public static bool Touches(EntityManager em, Entity edge, Entity node)
        {
            if (!em.HasComponent<Edge>(edge)) return false;
            var ends = em.GetComponentData<Edge>(edge);
            return ends.m_Start == node || ends.m_End == node;
        }

        /// <summary>Whether a road that is not part of the route meets the node.</summary>
        public static bool HasSideRoad(EntityManager em, Entity node, HashSet<Entity> routeEdges)
        {
            if (!em.HasBuffer<ConnectedEdge>(node)) return false;
            var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (routeEdges.Contains(edge) || !em.HasComponent<Road>(edge)) continue;
                if (Touches(em, edge, node)) return true;
            }
            return false;
        }

        /// <summary>The junctions along the route: the nodes it passes through where a road
        /// outside the route meets it. Bends and points where the road only changes are left
        /// out, and so are the two ends of an open route (it does not pass through them).</summary>
        public static void CollectJunctions(EntityManager em, Route route, List<Entity> result)
        {
            route.InteriorNodes(result);
            for (int i = result.Count - 1; i >= 0; i--)
            {
                if (!HasSideRoad(em, result[i], route.edgeSet)) result.RemoveAt(i);
            }
        }

        /// <summary>The route's two edges at a node it passes through: the one before and the
        /// one after in route order. False for a node not passed through.</summary>
        public static bool EdgesAt(Route route, Entity node, out Entity before, out Entity after)
        {
            before = after = Entity.Null;
            int index = route.nodes.IndexOf(node);
            if (index < 0) return false;
            if (route.closed)
            {
                before = route.edges[(index - 1 + route.edges.Count) % route.edges.Count];
                after = route.edges[index];
                return true;
            }
            if (index == 0 || index == route.nodes.Count - 1) return false;
            before = route.edges[index - 1];
            after = route.edges[index];
            return true;
        }

        /// <summary>
        /// Which way the edge's car lanes carry traffic: +1 all from its start node to its
        /// end node, -1 all the other way, 0 both ways (or no car lanes). Read from the lanes
        /// themselves: a lane runs from EdgeLane.m_EdgeDelta.x to .y along the edge, the same
        /// reading LaneConnectorUtils.CollectLaneEnds makes of which end a lane flows into.
        /// </summary>
        public static int OneWayDirection(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<SubLane>(edge)) return 0;
            bool forward = false, backward = false;
            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!em.HasComponent<EdgeLane>(lane) || !em.HasComponent<CarLane>(lane)) continue;
                if (em.HasComponent<Game.Common.Deleted>(lane)) continue;
                Entity prefab = em.GetComponentData<PrefabRef>(lane).m_Prefab;
                if (!em.HasComponent<CarLaneData>(prefab) || (em.GetComponentData<CarLaneData>(prefab).m_RoadTypes & RoadTypes.Car) == 0) continue;
                if ((em.GetComponentData<CarLane>(lane).m_Flags & CarLaneFlags.Twoway) != 0) return 0;
                float2 delta = em.GetComponentData<EdgeLane>(lane).m_EdgeDelta;
                if (delta.y > delta.x) forward = true;
                else if (delta.y < delta.x) backward = true;
            }
            if (forward == backward) return 0;
            return forward ? 1 : -1;
        }

        /// <summary>
        /// The roundabout test: the route is closed, every road of it is one-way, and every one
        /// of them carries traffic the same way round the ring (each leads from the node before
        /// it in route order to the node after, or every one the other way). A ring the game
        /// built as a roundabout node is not a ring of roads and never passes.
        /// </summary>
        public static bool IsOneWayRing(EntityManager em, Route route)
        {
            if (!route.closed || route.edges.Count < 2) return false;
            int sense = 0;
            for (int i = 0; i < route.edges.Count; i++)
            {
                Entity edge = route.edges[i];
                int direction = OneWayDirection(em, edge);
                if (direction == 0) return false;
                bool startsHere = em.GetComponentData<Edge>(edge).m_Start == route.nodes[i];
                int along = (direction > 0) == startsHere ? 1 : -1;
                if (sense == 0) sense = along;
                else if (sense != along) return false;
            }
            for (int i = 0; i < route.nodes.Count; i++)
            {
                if (em.HasComponent<Roundabout>(route.nodes[i])) return false;
            }
            return true;
        }

        /// <summary>A two-way road whose two directions are kept apart: the composition has
        /// driving lanes both ways (CompositionState.HasForwardRoadLanes / HasBackwardRoadLanes)
        /// and every carriageway between traffic-blocking pieces carries one direction only
        /// (CompositionState.SeparatedCarriageways, NetCompositionHelpers.AddCompositionLanes).</summary>
        public static bool IsDivided(EntityManager em, Entity edge)
        {
            if (!TryGetComposition(em, edge, out var data)) return false;
            const CompositionState kBothWays = CompositionState.HasForwardRoadLanes | CompositionState.HasBackwardRoadLanes;
            return (data.m_State & kBothWays) == kBothWays && (data.m_State & CompositionState.SeparatedCarriageways) != 0;
        }

        public static bool IsOneWay(EntityManager em, Entity edge)
        {
            if (!TryGetComposition(em, edge, out var data)) return false;
            const CompositionState kBothWays = CompositionState.HasForwardRoadLanes | CompositionState.HasBackwardRoadLanes;
            var state = data.m_State & kBothWays;
            return state != 0 && state != kBothWays;
        }

        private static bool TryGetComposition(EntityManager em, Entity edge, out NetCompositionData data)
        {
            data = default;
            if (!em.HasComponent<Composition>(edge)) return false;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasComponent<NetCompositionData>(composition)) return false;
            data = em.GetComponentData<NetCompositionData>(composition);
            return true;
        }

        /// <summary>The road type's own speed (RoadComposition.m_SpeedLimit, m/s), or the
        /// city's default for that type where one is set (RoadTypeSpeedSystem).</summary>
        public static bool TryGetOwnSpeed(EntityManager em, Entity edge, out float speed)
        {
            speed = 0f;
            if (em.HasComponent<PrefabRef>(edge)
                && RoadTypeSpeedSystem.TryGet(em.GetComponentData<PrefabRef>(edge).m_Prefab, out speed))
                return true;
            if (!em.HasComponent<Composition>(edge)) return false;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasComponent<RoadComposition>(composition)) return false;
            speed = em.GetComponentData<RoadComposition>(composition).m_SpeedLimit;
            return speed > 0f;
        }

        /// <summary>Radius of the ring, in metres: the mean distance of points along its roads'
        /// centre lines from the middle of those points.</summary>
        public static float RingRadius(EntityManager em, Route route)
        {
            const int kSamples = 8;
            var points = new List<float2>();
            for (int i = 0; i < route.edges.Count; i++)
            {
                if (!em.HasComponent<Curve>(route.edges[i])) continue;
                var bezier = em.GetComponentData<Curve>(route.edges[i]).m_Bezier;
                for (int s = 0; s < kSamples; s++) points.Add(MathUtils.Position(bezier, (s + 0.5f) / kSamples).xz);
            }
            if (points.Count == 0) return 0f;
            float2 centre = float2.zero;
            for (int i = 0; i < points.Count; i++) centre += points[i];
            centre /= points.Count;
            float sum = 0f;
            for (int i = 0; i < points.Count; i++) sum += math.distance(points[i], centre);
            return sum / points.Count;
        }

        /// <summary>The streets (the game's aggregates) the route runs along, in route order,
        /// each once. The game shows a street's name per aggregate.</summary>
        public static void CollectStreets(EntityManager em, Route route, List<Entity> result)
        {
            result.Clear();
            for (int i = 0; i < route.edges.Count; i++)
            {
                if (!em.HasComponent<Aggregated>(route.edges[i])) continue;
                Entity aggregate = em.GetComponentData<Aggregated>(route.edges[i]).m_Aggregate;
                if (aggregate != Entity.Null && !result.Contains(aggregate)) result.Add(aggregate);
            }
        }

        /// <summary>Whether every edge and node of the route still exists as it was; false
        /// after a road of it was bulldozed or split.</summary>
        public static bool IsIntact(EntityManager em, Route route)
        {
            for (int i = 0; i < route.edges.Count; i++)
            {
                if (!em.Exists(route.edges[i]) || !IsRoad(em, route.edges[i])) return false;
            }
            for (int i = 0; i < route.edges.Count; i++)
            {
                Entity from = route.nodes[i];
                Entity to = route.closed ? route.nodes[(i + 1) % route.nodes.Count] : route.nodes[i + 1];
                var ends = em.GetComponentData<Edge>(route.edges[i]);
                if (!(ends.m_Start == from && ends.m_End == to) && !(ends.m_Start == to && ends.m_End == from)) return false;
            }
            return true;
        }
    }
}
