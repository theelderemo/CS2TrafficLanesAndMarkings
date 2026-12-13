using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>What the Priority Signs tool can do with a node.</summary>
    public enum SignNodeState
    {
        NotEligible,
        Usable,
        /// <summary>Traffic lights or a level crossing: signals decide, signs are ignored.</summary>
        Signals,
        Roundabout,
    }

    /// <summary>One road entering a junction, with its sign.</summary>
    public struct SignApproach
    {
        public Entity node;
        public Entity edge;
        public bool edgeEnd;
        /// <summary>On the incoming lanes, a few metres before the junction.</summary>
        public float3 iconPosition;
        /// <summary>The player's sign, or None.</summary>
        public PrioritySignType sign;
        /// <summary>What the game does here without a sign: None, Yield or Stop, read from the
        /// junction's existing lanes.</summary>
        public PrioritySignType builtIn;

        public int IconId => edge.Index * 2 + (edgeEnd ? 1 : 0);
    }

    /// <summary>Reading and writing priority signs (<see cref="PrioritySign"/>). Main thread only.</summary>
    public static class PrioritySignUtils
    {
        private const float kIconSetbackM = 6f;
        // A street is followed over this many junctions at most.
        private const int kStreetMaxJunctions = 150;

        /// <summary><paramref name="signsAtLights"/>: the city's policy lets signs count at
        /// junctions with ordinary traffic lights, so those are usable too. Level crossings
        /// and moveable bridges never are.</summary>
        public static SignNodeState GetState(EntityManager em, Entity node, bool signsAtLights = false)
        {
            switch (LaneConnectorUtils.GetState(em, node))
            {
                case ConnectorNodeState.NotEligible: return SignNodeState.NotEligible;
                case ConnectorNodeState.Roundabout: return SignNodeState.Roundabout;
            }
            if (!em.HasComponent<TrafficLights>(node)) return SignNodeState.Usable;
            bool plain = (em.GetComponentData<TrafficLights>(node).m_Flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge)) == 0;
            return signsAtLights && plain ? SignNodeState.Usable : SignNodeState.Signals;
        }

        public static PrioritySignType GetSign(EntityManager em, Entity node, Entity edge)
        {
            if (!em.HasBuffer<PrioritySign>(node)) return PrioritySignType.None;
            var signs = em.GetBuffer<PrioritySign>(node, isReadOnly: true);
            for (int i = 0; i < signs.Length; i++)
            {
                if (signs[i].edge == edge) return signs[i].sign;
            }
            return PrioritySignType.None;
        }

        /// <summary>Lists the roads that bring traffic into the junction, from its lane ends
        /// and existing connections (LaneConnectorUtils.CollectLaneEnds / CollectLinks; pass
        /// null links to skip the built-in state).</summary>
        public static void CollectApproaches(EntityManager em, Entity node, List<LaneEnd> ends, List<LaneLink> links, List<SignApproach> approaches)
        {
            approaches.Clear();
            for (int i = 0; i < ends.Count; i++)
            {
                if (!ends[i].isSource) continue;
                bool known = false;
                for (int a = 0; a < approaches.Count && !known; a++)
                    known = approaches[a].edge == ends[i].edge && approaches[a].edgeEnd == ends[i].edgeEnd;
                if (known) continue;

                float3 position = float3.zero, direction = float3.zero;
                int lanes = 0;
                var builtIn = PrioritySignType.None;
                for (int j = 0; j < ends.Count; j++)
                {
                    if (!ends[j].isSource || ends[j].edge != ends[i].edge || ends[j].edgeEnd != ends[i].edgeEnd) continue;
                    position += ends[j].position;
                    direction += ends[j].direction;
                    lanes++;
                    for (int k = 0; links != null && k < links.Count; k++)
                    {
                        if (links[k].source != j) continue;
                        if ((links[k].flags & CarLaneFlags.Stop) != 0) builtIn = PrioritySignType.Stop;
                        else if ((links[k].flags & CarLaneFlags.Yield) != 0 && builtIn == PrioritySignType.None) builtIn = PrioritySignType.Yield;
                    }
                }
                approaches.Add(new SignApproach
                {
                    node = node,
                    edge = ends[i].edge,
                    edgeEnd = ends[i].edgeEnd,
                    iconPosition = position / lanes - math.normalizesafe(direction) * kIconSetbackM,
                    sign = GetSign(em, node, ends[i].edge),
                    builtIn = builtIn,
                });
            }
        }

        /// <summary>Puts the next sign on the approach: none, priority, yield, stop, none. As in
        /// TM:PE, a yield or stop sign gives every approach still without a sign the priority
        /// sign. Asks the game to rebuild the junction.</summary>
        public static PrioritySignType Cycle(EntityManager em, Entity node, in SignApproach approach, List<SignApproach> all)
        {
            PrioritySignType next = approach.sign == PrioritySignType.Stop ? PrioritySignType.None : approach.sign + 1;
            Write(em, node, approach.edge, next);
            if (next == PrioritySignType.Yield || next == PrioritySignType.Stop)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].edge != approach.edge && all[i].sign == PrioritySignType.None)
                        Write(em, node, all[i].edge, PrioritySignType.Priority);
                }
            }
            TrafficLightUtils.MarkJunctionUpdated(em, node);
            return next;
        }

        /// <summary>Puts one sign on one approach, without the fill-in <see cref="Cycle"/>
        /// does, and asks the game to rebuild the junction. For callers that restore signs
        /// one by one (import).</summary>
        public static void Set(EntityManager em, Entity node, Entity edge, PrioritySignType sign)
        {
            Write(em, node, edge, sign);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
        }

        private static void Write(EntityManager em, Entity node, Entity edge, PrioritySignType sign)
        {
            if (!em.HasBuffer<PrioritySign>(node))
            {
                if (sign == PrioritySignType.None) return;
                em.AddBuffer<PrioritySign>(node);
            }
            var signs = em.GetBuffer<PrioritySign>(node);
            for (int i = signs.Length - 1; i >= 0; i--)
            {
                if (signs[i].edge == edge) signs.RemoveAt(i);
            }
            if (sign != PrioritySignType.None) signs.Add(new PrioritySign { edge = edge, sign = sign });
            if (signs.Length == 0) em.RemoveComponent<PrioritySign>(node);
        }

        /// <summary>
        /// The street <paramref name="edge"/> belongs to, by the game's own grouping: every
        /// road edge carries <see cref="Aggregated"/>, which names an aggregate entity whose
        /// <see cref="AggregateElement"/> buffer lists the edges of one street in order
        /// (AggregateSystem joins an edge to the edge that continues it best at each node,
        /// and the street name is shown per aggregate). Fills <paramref name="street"/> with
        /// those edges and <paramref name="junctions"/> with the nodes where the street
        /// passes through (two of its edges meet) and a side road brings traffic in, and
        /// where signs can be put: junctions with traffic lights are left out.
        /// </summary>
        public static void CollectStreetJunctions(EntityManager em, Entity edge, HashSet<Entity> street, List<Entity> junctions)
        {
            street.Clear();
            junctions.Clear();
            if (!em.HasComponent<Aggregated>(edge)) return;
            Entity aggregate = em.GetComponentData<Aggregated>(edge).m_Aggregate;
            if (aggregate == Entity.Null || !em.HasBuffer<AggregateElement>(aggregate)) return;

            var elements = em.GetBuffer<AggregateElement>(aggregate, isReadOnly: true);
            for (int i = 0; i < elements.Length; i++)
            {
                if (em.HasComponent<Edge>(elements[i].m_Edge)) street.Add(elements[i].m_Edge);
            }
            if (!street.Contains(edge)) return;

            var seen = new HashSet<Entity>();
            var ends = new List<LaneEnd>();
            var approaches = new List<SignApproach>();
            foreach (Entity streetEdge in street)
            {
                var edgeEnds = em.GetComponentData<Edge>(streetEdge);
                for (int e = 0; e < 2 && junctions.Count < kStreetMaxJunctions; e++)
                {
                    Entity node = e == 0 ? edgeEnds.m_Start : edgeEnds.m_End;
                    if (!seen.Add(node) || GetState(em, node) != SignNodeState.Usable) continue;

                    int through = 0;
                    var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
                    for (int c = 0; c < connected.Length; c++)
                    {
                        if (street.Contains(connected[c].m_Edge)) through++;
                    }
                    if (through < 2 || !LaneConnectorUtils.CollectLaneEnds(em, node, ends)) continue;

                    CollectApproaches(em, node, ends, null, approaches);
                    bool sideRoad = false;
                    for (int a = 0; a < approaches.Count && !sideRoad; a++) sideRoad = !street.Contains(approaches[a].edge);
                    if (sideRoad) junctions.Add(node);
                }
            }
        }

        /// <summary>Puts the priority sign on the street's own approaches and
        /// <paramref name="sideSign"/> (yield or stop) on every other approach, at each of the
        /// junctions <see cref="CollectStreetJunctions"/> found, and asks the game to rebuild
        /// them. Returns how many junctions were signed.</summary>
        public static int ApplyAlongStreet(EntityManager em, HashSet<Entity> street, List<Entity> junctions, PrioritySignType sideSign)
        {
            var ends = new List<LaneEnd>();
            var approaches = new List<SignApproach>();
            int count = 0;
            for (int i = 0; i < junctions.Count; i++)
            {
                Entity node = junctions[i];
                if (GetState(em, node) != SignNodeState.Usable || !LaneConnectorUtils.CollectLaneEnds(em, node, ends)) continue;
                CollectApproaches(em, node, ends, null, approaches);
                for (int a = 0; a < approaches.Count; a++)
                    Write(em, node, approaches[a].edge, street.Contains(approaches[a].edge) ? PrioritySignType.Priority : sideSign);
                TrafficLightUtils.MarkJunctionUpdated(em, node);
                count++;
            }
            return count;
        }

        /// <summary>Removes the junction's signs without asking for a rebuild; for callers that
        /// rebuild the junction anyway. Returns how many there were.</summary>
        public static int Clear(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<PrioritySign>(node)) return 0;
            int count = em.GetBuffer<PrioritySign>(node, isReadOnly: true).Length;
            em.RemoveComponent<PrioritySign>(node);
            return count;
        }

        public static int Reset(EntityManager em, Entity node)
        {
            int count = Clear(em, node);
            if (count > 0) TrafficLightUtils.MarkJunctionUpdated(em, node);
            return count;
        }
    }
}
