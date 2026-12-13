using System.Collections.Generic;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>What Junction Restrictions can offer on one approach besides the crossing, and
    /// what the game does there by itself.</summary>
    public struct ApproachRules
    {
        public JunctionRuleFlags flags;
        /// <summary>The road is two-way here, so a U-turn has somewhere to go.</summary>
        public bool uTurnApplies;
        /// <summary>A U-turn connection exists now.</summary>
        public bool uTurnExists;
        public bool laneChangeApplies;
        public bool turnOnRedNearApplies;
        public bool turnOnRedFarApplies;
    }

    /// <summary>Reading and writing <see cref="JunctionRule"/>. Main thread only.</summary>
    public static class JunctionRuleUtils
    {
        public static JunctionRuleFlags Get(EntityManager em, Entity node, Entity edge)
        {
            if (!em.HasBuffer<JunctionRule>(node)) return JunctionRuleFlags.None;
            var rules = em.GetBuffer<JunctionRule>(node, isReadOnly: true);
            for (int i = 0; i < rules.Length; i++)
            {
                if (rules[i].edge == edge) return rules[i].flags;
            }
            return JunctionRuleFlags.None;
        }

        /// <summary>Whether the city's junction policies (U-turns, lane changing) apply at the
        /// node: the game calls it an intersection and it is neither a roundabout nor a level
        /// crossing. The same test, on the same flags, as TlmIsJunction in
        /// CustomLaneSystem.Connectors.cs: the node compositions of the roads meeting here.</summary>
        public static bool IsJunction(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<ConnectedEdge>(node)) return false;
            CompositionFlags.General general = 0;
            var edges = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || !em.HasComponent<Composition>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start != node && ends.m_End != node) continue;
                var composition = em.GetComponentData<Composition>(edge);
                Entity nodeComposition = ends.m_Start == node ? composition.m_StartNode : composition.m_EndNode;
                if (nodeComposition != Entity.Null && em.HasComponent<NetCompositionData>(nodeComposition))
                    general |= em.GetComponentData<NetCompositionData>(nodeComposition).m_Flags.m_General;
            }
            return (general & (CompositionFlags.General.Intersection | CompositionFlags.General.Roundabout | CompositionFlags.General.LevelCrossing))
                == CompositionFlags.General.Intersection;
        }

        /// <summary>Stores the approach's rules and asks the game to rebuild the junction.</summary>
        public static void Set(EntityManager em, Entity node, Entity edge, JunctionRuleFlags flags)
        {
            if (!em.HasBuffer<JunctionRule>(node))
            {
                if (flags == JunctionRuleFlags.None) return;
                em.AddBuffer<JunctionRule>(node);
            }
            var rules = em.GetBuffer<JunctionRule>(node);
            for (int i = rules.Length - 1; i >= 0; i--)
            {
                if (rules[i].edge == edge) rules.RemoveAt(i);
            }
            if (flags != JunctionRuleFlags.None) rules.Add(new JunctionRule { edge = edge, flags = flags });
            if (rules.Length == 0) em.RemoveComponent<JunctionRule>(node);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
        }

        public static int Reset(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<JunctionRule>(node)) return 0;
            int count = em.GetBuffer<JunctionRule>(node, isReadOnly: true).Length;
            em.RemoveComponent<JunctionRule>(node);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
            return count;
        }

        /// <summary>
        /// Works out what applies to the approach of <paramref name="edge"/>, from the
        /// junction's lane ends and existing connections (LaneConnectorUtils). U-turn: the road
        /// has lanes leaving here too. Lane change: a road straight ahead, and two lanes on
        /// either side of the junction. Turn on red: the junction has ordinary traffic lights
        /// and a road on that side; the far side only from a one-way road into a one-way road,
        /// as in TM:PE.
        /// </summary>
        public static ApproachRules Describe(EntityManager em, Entity node, Entity edge, bool edgeEnd,
            List<LaneEnd> ends, List<LaneLink> links, bool leftHandTraffic)
        {
            var result = new ApproachRules { flags = Get(em, node, edge) };
            int source = -1, sourceLanes = 0;
            for (int i = 0; i < ends.Count; i++)
            {
                if (!ends[i].isSource || ends[i].edge != edge || ends[i].edgeEnd != edgeEnd) continue;
                if (source < 0) source = i;
                sourceLanes++;
            }
            if (source < 0) return result;

            bool lights = em.HasComponent<TrafficLights>(node)
                && (em.GetComponentData<TrafficLights>(node).m_Flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge)) == 0;
            ArrowDirection nearSide = leftHandTraffic ? ArrowDirection.Left : ArrowDirection.Right;
            bool oneWayIn = true;

            for (int t = 0; t < ends.Count; t++)
            {
                if (ends[t].isSource) continue;
                // Once per target carriageway.
                bool first = true;
                for (int k = 0; k < t && first; k++) first = !LaneArrowUtils.SameGroup(ends[k], ends[t]);
                if (!first) continue;

                if (ends[t].edge == edge && ends[t].edgeEnd == edgeEnd) oneWayIn = false;
                var direction = LaneArrowUtils.Direction(ends, source, t, out bool uturn);
                if (uturn)
                {
                    result.uTurnApplies = true;
                    for (int l = 0; l < links.Count; l++)
                    {
                        var link = links[l];
                        if (!link.forbidden && ends[link.source].edge == edge && ends[link.source].edgeEnd == edgeEnd
                            && LaneArrowUtils.SameGroup(ends[link.target], ends[t]))
                            result.uTurnExists = true;
                    }
                    continue;
                }

                int targetLanes = 0;
                bool oneWayOut = true;
                for (int k = 0; k < ends.Count; k++)
                {
                    if (!ends[k].isSource && LaneArrowUtils.SameGroup(ends[k], ends[t])) targetLanes++;
                    if (ends[k].isSource && ends[k].edge == ends[t].edge && ends[k].edgeEnd == ends[t].edgeEnd) oneWayOut = false;
                }
                if (direction == ArrowDirection.Forward)
                    result.laneChangeApplies |= sourceLanes >= 2 || targetLanes >= 2;
                else if (lights && direction == nearSide)
                    result.turnOnRedNearApplies = true;
                else if (lights && oneWayOut)
                    result.turnOnRedFarApplies = true;
            }
            result.turnOnRedFarApplies &= oneWayIn;
            return result;
        }
    }
}
