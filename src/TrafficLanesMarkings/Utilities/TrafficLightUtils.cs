using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>What the traffic light tool can do with a node.</summary>
    public enum JunctionLightState
    {
        /// <summary>Not a road junction or crossing; the tool ignores it.</summary>
        NotEligible,
        /// <summary>Eligible, no traffic lights.</summary>
        Off,
        /// <summary>Eligible, has traffic lights.</summary>
        On,
        /// <summary>Road meets track or water: the game forces signals here.</summary>
        LevelCrossing,
        /// <summary>The game never puts traffic lights on a roundabout.</summary>
        Roundabout,
    }

    /// <summary>
    /// Reads and writes traffic lights through the game's own road-upgrade flags, so the mod
    /// stores nothing: <see cref="Upgraded"/> on the node carries
    /// <c>CompositionFlags.General.TrafficLights</c> / <c>RemoveTrafficLights</c>, and vanilla
    /// rebuilds the junction from them.
    ///
    /// Rules read from the 1.7.0f1 decompile (CompositionSelectSystem.GetNodeFlags):
    ///   - lights are only possible where the node is an intersection or has a crosswalk, and
    ///     is neither a roundabout nor a level crossing;
    ///   - some junctions have lights by default (a connected road prefers them and there are
    ///     enough approaches). There RemoveTrafficLights or AllWayStop switches them off;
    ///     elsewhere TrafficLights switches them on;
    ///   - the game deletes whichever flag only repeats the default, so writing both the wanted
    ///     flag and clearing its opposite is always safe.
    ///
    /// Because of that last rule a choice can vanish from the flags. What the tool decided
    /// is therefore also kept as <see cref="TrafficLightChoice"/> on the node, from which
    /// TrafficLightChoiceSystem writes the flag again when the junction is rebuilt.
    ///
    /// Tracks: the game's own road tool accepts the traffic-light upgrade on a net whose
    /// prefab has the flag in NetData.m_GeneralFlagMask, which NetInitializeSystem gives to
    /// roads, public transport roads and tram tracks, not to train or metro tracks. The tool
    /// follows that: a junction of tram tracks alone is eligible, one of train tracks is not.
    /// </summary>
    public static class TrafficLightUtils
    {
        public static JunctionLightState GetState(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node)) return JunctionLightState.NotEligible;
            if (!em.HasComponent<Node>(node) || !em.HasBuffer<ConnectedEdge>(node)) return JunctionLightState.NotEligible;
            if (em.HasComponent<Temp>(node) || em.HasComponent<Deleted>(node)) return JunctionLightState.NotEligible;

            bool hasRoad = false;
            CompositionFlags.General general = 0;
            var edges = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!em.HasComponent<Edge>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                bool isStart = ends.m_Start == node;
                bool isEnd = ends.m_End == node;
                // An edge that only passes the node mid-way (a path joining a road's side)
                // says nothing about this node's own composition.
                if (!isStart && !isEnd) continue;

                hasRoad |= em.HasComponent<Road>(edge) || AcceptsLights(em, edge);
                if (!em.HasComponent<Composition>(edge)) continue;
                var composition = em.GetComponentData<Composition>(edge);
                Entity nodeComposition = isStart ? composition.m_StartNode : composition.m_EndNode;
                if (nodeComposition != Entity.Null && em.HasComponent<NetCompositionData>(nodeComposition))
                    general |= em.GetComponentData<NetCompositionData>(nodeComposition).m_Flags.m_General;
            }
            if (!hasRoad) return JunctionLightState.NotEligible;

            bool hasLights = em.HasComponent<TrafficLights>(node);
            TrafficLightFlags lightFlags = hasLights ? em.GetComponentData<TrafficLights>(node).m_Flags : 0;

            if ((general & CompositionFlags.General.LevelCrossing) != 0
                || (lightFlags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge)) != 0)
                return JunctionLightState.LevelCrossing;
            if ((general & CompositionFlags.General.Roundabout) != 0)
                return JunctionLightState.Roundabout;
            // A node that already has plain lights is eligible whatever the flags say: the
            // player must always be able to switch existing lights off.
            if (hasLights) return JunctionLightState.On;
            if ((general & (CompositionFlags.General.Intersection | CompositionFlags.General.Crosswalk)) == 0)
                return JunctionLightState.NotEligible;
            return JunctionLightState.Off;
        }

        // The game's rule for where its traffic-light road upgrade may be placed
        // (NetToolSystem reads the same mask).
        private static bool AcceptsLights(EntityManager em, Entity edge)
        {
            if (!em.HasComponent<PrefabRef>(edge)) return false;
            Entity prefab = em.GetComponentData<PrefabRef>(edge).m_Prefab;
            return em.HasComponent<NetData>(prefab)
                && (em.GetComponentData<NetData>(prefab).m_GeneralFlagMask & CompositionFlags.General.TrafficLights) != 0;
        }

        public static TrafficLightChoiceKind GetChoice(EntityManager em, Entity node)
            => em.HasComponent<TrafficLightChoice>(node) ? em.GetComponentData<TrafficLightChoice>(node).kind : TrafficLightChoiceKind.None;

        /// <summary>Records who decided about the junction's lights; None removes the record.</summary>
        public static void SetChoice(EntityManager em, Entity node, TrafficLightChoiceKind kind)
        {
            bool has = em.HasComponent<TrafficLightChoice>(node);
            if (kind == TrafficLightChoiceKind.None)
            {
                if (has) em.RemoveComponent<TrafficLightChoice>(node);
            }
            else if (has) em.SetComponentData(node, new TrafficLightChoice { kind = kind });
            else em.AddComponentData(node, new TrafficLightChoice { kind = kind });
        }

        /// <summary>Writes the "no lights" road-upgrade flag on the node, without a rebuild:
        /// for TrafficLightChoiceSystem, which runs on junctions that are being rebuilt.</summary>
        public static void WriteRemoveFlag(EntityManager em, Entity node)
        {
            bool hadUpgrade = em.HasComponent<Upgraded>(node);
            Upgraded upgraded = hadUpgrade ? em.GetComponentData<Upgraded>(node) : default;
            upgraded.m_Flags.m_General |= CompositionFlags.General.RemoveTrafficLights;
            if (hadUpgrade) em.SetComponentData(node, upgraded);
            else em.AddComponentData(node, upgraded);
        }

        /// <summary>Whether a road meeting the node asks for traffic lights
        /// (RoadFlags.PreferTrafficLights): without one the game never gives a junction
        /// lights by itself (CompositionSelectSystem.GetNodeFlags).</summary>
        public static bool PrefersLights(EntityManager em, Entity node)
        {
            var edges = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || !em.HasComponent<PrefabRef>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start != node && ends.m_End != node) continue;
                Entity prefab = em.GetComponentData<PrefabRef>(edge).m_Prefab;
                if (em.HasComponent<RoadData>(prefab) && (em.GetComponentData<RoadData>(prefab).m_Flags & Game.Prefabs.RoadFlags.PreferTrafficLights) != 0)
                    return true;
            }
            return false;
        }

        /// <summary>Gives a junction whose lights the "automatically add traffic lights"
        /// policy took away back to the game: flag and record go, the junction is rebuilt.
        /// Returns false for a node the policy did not touch.</summary>
        public static bool ClearPolicyOff(EntityManager em, Entity node)
        {
            if (!em.Exists(node) || GetChoice(em, node) != TrafficLightChoiceKind.PolicyOff) return false;
            em.RemoveComponent<TrafficLightChoice>(node);
            if (em.HasComponent<Upgraded>(node))
            {
                Upgraded upgraded = em.GetComponentData<Upgraded>(node);
                upgraded.m_Flags.m_General &= ~CompositionFlags.General.RemoveTrafficLights;
                em.SetComponentData(node, upgraded);
            }
            if (em.HasBuffer<ConnectedEdge>(node) && !em.HasComponent<Deleted>(node)) MarkJunctionUpdated(em, node);
            return true;
        }

        /// <summary>Switches the junction's traffic lights on or off and asks the game to
        /// rebuild it. Adding lights also drops an all-way stop, which the game treats as
        /// "no lights". Does nothing for nodes that cannot be toggled; returns whether it
        /// wrote anything.
        /// <paramref name="keepSigns"/>: the city lets priority signs count at lights, so
        /// adding lights leaves them. <paramref name="remember"/>: record the choice on the
        /// node (the tool); false removes any record and leaves only the game's flags (the
        /// city-wide removal).</summary>
        public static bool SetLights(EntityManager em, Entity node, bool on, bool keepSigns = false, bool remember = true)
        {
            var state = GetState(em, node);
            if (state != JunctionLightState.On && state != JunctionLightState.Off) return false;

            bool hadUpgrade = em.HasComponent<Upgraded>(node);
            Upgraded upgraded = hadUpgrade ? em.GetComponentData<Upgraded>(node) : default;
            var general = upgraded.m_Flags.m_General;
            if (on)
            {
                general |= CompositionFlags.General.TrafficLights;
                general &= ~(CompositionFlags.General.RemoveTrafficLights | CompositionFlags.General.AllWayStop);
            }
            else
            {
                general |= CompositionFlags.General.RemoveTrafficLights;
                general &= ~CompositionFlags.General.TrafficLights;
            }
            upgraded.m_Flags.m_General = general;

            if (hadUpgrade) em.SetComponentData(node, upgraded);
            else em.AddComponentData(node, upgraded);
            // Signals decide at a junction with lights; as in TM:PE, its priority signs go.
            if (on && !keepSigns) PrioritySignUtils.Clear(em, node);
            // A manual setting or timed program goes with the lights it controlled.
            if (!on) TrafficLightProgramUtils.Remove(em, node, "its traffic lights were removed");
            SetChoice(em, node, !remember ? TrafficLightChoiceKind.None
                : (on ? TrafficLightChoiceKind.PlayerOn : TrafficLightChoiceKind.PlayerOff));
            MarkJunctionUpdated(em, node);
            return true;
        }

        /// <summary>Takes back the choice stored for the junction's lights: both road-upgrade
        /// flags go and the game decides again. The game stores a choice made with its own
        /// road tools in the same flags, so that goes too. Returns false when there was
        /// none.</summary>
        public static bool ResetToDefault(EntityManager em, Entity node)
        {
            const CompositionFlags.General kLightFlags = CompositionFlags.General.TrafficLights | CompositionFlags.General.RemoveTrafficLights;
            if (!em.Exists(node) || !em.HasBuffer<ConnectedEdge>(node)) return false;
            if (em.HasComponent<Temp>(node) || em.HasComponent<Deleted>(node)) return false;
            bool changed = em.HasComponent<TrafficLightChoice>(node);
            if (changed) em.RemoveComponent<TrafficLightChoice>(node);
            if (em.HasComponent<Upgraded>(node))
            {
                Upgraded upgraded = em.GetComponentData<Upgraded>(node);
                if ((upgraded.m_Flags.m_General & kLightFlags) != 0)
                {
                    upgraded.m_Flags.m_General &= ~kLightFlags;
                    em.SetComponentData(node, upgraded);
                    changed = true;
                }
            }
            if (changed) MarkJunctionUpdated(em, node);
            return changed;
        }

        /// <summary>Tags the node, the edges that start or end at it, and those edges' far
        /// nodes as Updated. The node's composition lives on its edges
        /// (<see cref="Composition"/>), so they have to be re-selected too; the far nodes are
        /// included so that no edge is rebuilt with one stale end.</summary>
        public static void MarkJunctionUpdated(EntityManager em, Entity node)
        {
            // Adding a component moves entities between chunks and invalidates the buffer
            // handle, so collect first.
            var toMark = new List<Entity> { node };
            var edges = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!em.HasComponent<Edge>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start != node && ends.m_End != node) continue;
                toMark.Add(edge);
                toMark.Add(ends.m_Start == node ? ends.m_End : ends.m_Start);
            }
            for (int i = 0; i < toMark.Count; i++)
            {
                if (em.Exists(toMark[i])) em.MarkUpdated(toMark[i]);
            }
        }
    }
}
