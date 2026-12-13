using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Keeps a "no traffic lights" where the game would forget it.
    ///
    /// The game decides about a junction's lights in CompositionSelectSystem.GetNodeFlags
    /// (Modification3): lights are on by default when a road there prefers them and the
    /// junction is large enough, and the node's RemoveTrafficLights road-upgrade flag
    /// switches them off. It also deletes that flag wherever it changes nothing at that
    /// moment. This system runs right before it, on the nodes of the edges that are being
    /// rebuilt, and writes the flag again:
    ///   - where the player removed the lights with the tool (TrafficLightChoice PlayerOff),
    ///     so they stay away when a road there is upgraded later;
    ///   - where the "automatically add traffic lights" policy is off and nobody has chosen:
    ///     no road-upgrade flag about lights on the node and no record of the player's.
    ///     Such a node is marked PolicyOff, so that switching the policy on again can give
    ///     exactly these junctions back to the game.
    /// Whether the junction would have had lights is still the game's decision: it deletes
    /// the flag again where it would not, and the PolicyOff mark is then taken off on this
    /// system's next update. Level crossings and moveable bridges are not touched; the game
    /// ignores the flag there anyway.
    ///
    /// Tool previews (Temp) are left alone, so a preview can show lights that the built
    /// junction will not have. With the policy on and no record anywhere, nothing runs.
    /// </summary>
    public partial class TrafficLightChoiceSystem : GameSystemBase
    {
        private EntityQuery _updatedEdgeQuery;
        private EntityQuery _choiceQuery;
        // Nodes given the flag for the policy in the last update that did anything.
        private readonly List<Entity> _written = new List<Entity>();
        private readonly HashSet<Entity> _seen = new HashSet<Entity>();

        protected override void OnCreate()
        {
            base.OnCreate();
            _updatedEdgeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Updated>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _choiceQuery = GetEntityQuery(ComponentType.ReadOnly<TrafficLightChoice>());
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            _written.Clear();
        }

        protected override void OnUpdate()
        {
            if (_written.Count != 0) Verify();

            bool autoLights = CitySettingsSystem.IsSet(PolicyId.AutoTrafficLights);
            if (autoLights && _choiceQuery.IsEmptyIgnoreFilter) return;
            if (_updatedEdgeQuery.IsEmptyIgnoreFilter) return;

            _seen.Clear();
            // Writing a flag can add a component, so the query result is copied first.
            using var edges = _updatedEdgeQuery.ToComponentDataArray<Edge>(Allocator.Temp);
            for (int i = 0; i < edges.Length; i++)
            {
                if (_seen.Add(edges[i].m_Start)) Apply(edges[i].m_Start, autoLights);
                if (_seen.Add(edges[i].m_End)) Apply(edges[i].m_End, autoLights);
            }
        }

        private void Apply(Entity node, bool autoLights)
        {
            if (!EntityManager.Exists(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return;
            if (EntityManager.HasComponent<Temp>(node) || EntityManager.HasComponent<Deleted>(node)) return;

            var kind = TrafficLightUtils.GetChoice(EntityManager, node);
            if (kind == TrafficLightChoiceKind.PlayerOn || (kind == TrafficLightChoiceKind.None && autoLights)) return;

            CompositionFlags.General general = EntityManager.HasComponent<Upgraded>(node)
                ? EntityManager.GetComponentData<Upgraded>(node).m_Flags.m_General : 0;

            if (kind != TrafficLightChoiceKind.None)
            {
                // Lights asked for since, with the game's own road tool: that is the newer choice.
                if ((general & CompositionFlags.General.TrafficLights) != 0)
                {
                    TrafficLightUtils.SetChoice(EntityManager, node, TrafficLightChoiceKind.None);
                    return;
                }
                // Marks of a policy that is on again are cleared by PolicyRebuildSystem.
                if (kind == TrafficLightChoiceKind.PolicyOff && autoLights) return;
                if ((general & CompositionFlags.General.RemoveTrafficLights) == 0) TrafficLightUtils.WriteRemoveFlag(EntityManager, node);
                if (kind == TrafficLightChoiceKind.PolicyOff) _written.Add(node);
                return;
            }

            // The policy is off and nobody has chosen here. A flag about lights or an all-way
            // stop is a choice made with the game's road tools, or with this mod's before it
            // kept records.
            const CompositionFlags.General kChosen = CompositionFlags.General.TrafficLights
                | CompositionFlags.General.RemoveTrafficLights | CompositionFlags.General.AllWayStop;
            if ((general & kChosen) != 0 || !TrafficLightUtils.PrefersLights(EntityManager, node)) return;
            if (EntityManager.HasComponent<TrafficLights>(node)
                && (EntityManager.GetComponentData<TrafficLights>(node).m_Flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge)) != 0)
                return;

            TrafficLightUtils.WriteRemoveFlag(EntityManager, node);
            TrafficLightUtils.SetChoice(EntityManager, node, TrafficLightChoiceKind.PolicyOff);
            _written.Add(node);
        }

        /// <summary>The game has had its turn: where it deleted the flag, the junction gets
        /// no lights by itself and the policy's mark has nothing to undo.</summary>
        private void Verify()
        {
            for (int i = 0; i < _written.Count; i++)
            {
                Entity node = _written[i];
                if (!EntityManager.Exists(node) || TrafficLightUtils.GetChoice(EntityManager, node) != TrafficLightChoiceKind.PolicyOff) continue;
                bool kept = EntityManager.HasComponent<Upgraded>(node)
                    && (EntityManager.GetComponentData<Upgraded>(node).m_Flags.m_General & CompositionFlags.General.RemoveTrafficLights) != 0;
                if (!kept) TrafficLightUtils.SetChoice(EntityManager, node, TrafficLightChoiceKind.None);
            }
            _written.Clear();
        }
    }
}
