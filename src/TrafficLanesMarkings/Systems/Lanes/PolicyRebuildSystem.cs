using System.Collections.Generic;
using Colossal.Logging;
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
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Makes a change to a junction policy take effect. The policies store nothing on the
    /// junctions: the lane system reads them while it builds (CustomLaneSystem.Connectors.cs),
    /// so a changed policy only needs the junctions it can affect to be built once more.
    ///
    ///   - Dedicated turning lanes, U-turns, lane changing: every junction (what the game
    ///     calls an intersection; JunctionRuleUtils.IsJunction). The last two also when the
    ///     Junction Restrictions feature is switched while one of them is set, because the
    ///     feature switch itself only rebuilds junctions that carry rules.
    ///   - Priority signs at traffic lights: junctions that have both.
    ///   - Automatically add traffic lights, switched off: junctions whose lights nobody
    ///     chose (TrafficLightChoiceSystem takes them away during the rebuild). Switched on:
    ///     the junctions that system marked give their flag back.
    ///   - Turn on red: nothing to rebuild, TurnOnRedSystem reads the policy every step.
    ///
    /// Modification1, so what is tagged is rebuilt in the same frame; a limited number of
    /// junctions per frame. Watches CitySettingsSystem.Version; values that come with a load
    /// are taken over without rebuilding, because a saved city's lanes already match them.
    /// </summary>
    public partial class PolicyRebuildSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        // Junctions rebuilt per frame, and candidates looked at per frame at most.
        private const int kBatch = 100;
        private const int kExamineBatch = 4000;

        private enum Work : byte
        {
            /// <summary>Rebuild if the node is a junction.</summary>
            Junction,
            /// <summary>Rebuild: priority signs and traffic lights together.</summary>
            SignedLights,
            /// <summary>Rebuild if the lights are there by the game's default.</summary>
            DefaultLights,
            /// <summary>Undo the automatic-lights policy's flag.</summary>
            PolicyOffMark,
        }

        private struct Item
        {
            public Entity node;
            public Work work;
        }

        private static readonly PolicyId[] kWatched =
        {
            PolicyId.DedicatedTurningLanes, PolicyId.PrioritySignsAtLights, PolicyId.UTurns, PolicyId.LaneChange,
            PolicyId.TurnOnRedNear, PolicyId.TurnOnRedFar, PolicyId.AutoTrafficLights,
        };

        private EntityQuery _nodeQuery;
        private EntityQuery _signedLightsQuery;
        private EntityQuery _lightsQuery;
        private EntityQuery _choiceQuery;

        private int _seenVersion;
        private int _seenGeneration;
        private readonly int[] _seenValues = new int[kWatched.Length];
        private bool _seenRestrictionsOn = true;

        private readonly List<Item> _work = new List<Item>();
        private int _cursor;
        private int _rebuilt;
        // What the running pass covers, so a change that arrives meanwhile can start it over.
        private bool _junctions, _signedLights, _defaultLights, _policyOffMarks;

        protected override void OnCreate()
        {
            base.OnCreate();
            _nodeQuery = NodeQuery(ComponentType.ReadOnly<SubLane>());
            _signedLightsQuery = NodeQuery(ComponentType.ReadOnly<PrioritySign>(), ComponentType.ReadOnly<TrafficLights>());
            _lightsQuery = NodeQuery(ComponentType.ReadOnly<TrafficLights>());
            _choiceQuery = NodeQuery(ComponentType.ReadOnly<TrafficLightChoice>());
        }

        private EntityQuery NodeQuery(params ComponentType[] with)
        {
            var all = new List<ComponentType> { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<ConnectedEdge>() };
            all.AddRange(with);
            return GetEntityQuery(new EntityQueryDesc
            {
                All = all.ToArray(),
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        // Entities of the city being left mean nothing in the next one.
        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            Stop();
        }

        private void Stop()
        {
            _work.Clear();
            _cursor = 0;
            _rebuilt = 0;
            _junctions = _signedLights = _defaultLights = _policyOffMarks = false;
        }

        protected override void OnUpdate()
        {
            int version = CitySettingsSystem.Version;
            if (version != _seenVersion)
            {
                _seenVersion = version;
                Compare();
            }
            if (_cursor < _work.Count) Step();
        }

        private void Compare()
        {
            CitySettings settings = CitySettingsSystem.Current;
            bool restrictionsOn = settings.IsOn(Feature.JunctionRestrictions);
            bool loaded = CitySettingsSystem.Generation != _seenGeneration;
            _seenGeneration = CitySettingsSystem.Generation;

            bool junctions = false, signedLights = false, defaultLights = false, policyOffMarks = false;
            for (int i = 0; i < kWatched.Length; i++)
            {
                int value = settings.Get(kWatched[i]);
                bool changed = value != _seenValues[i];
                _seenValues[i] = value;
                if (!changed) continue;
                switch (kWatched[i])
                {
                    case PolicyId.DedicatedTurningLanes: junctions = true; break;
                    case PolicyId.UTurns:
                    case PolicyId.LaneChange: junctions |= restrictionsOn; break;
                    case PolicyId.PrioritySignsAtLights: signedLights = true; break;
                    case PolicyId.AutoTrafficLights:
                        if (value != 0) policyOffMarks = true;
                        else defaultLights = true;
                        break;
                }
            }
            if (restrictionsOn != _seenRestrictionsOn)
            {
                _seenRestrictionsOn = restrictionsOn;
                junctions |= settings.Get(PolicyId.UTurns) != 0 || settings.IsSet(PolicyId.LaneChange);
            }
            if (loaded)
            {
                Stop();
                return;
            }
            if (!junctions && !signedLights && !defaultLights && !policyOffMarks) return;

            // One pass for everything asked for so far. Lights by default and the marks of
            // the policy are two sides of one switch: the latest position counts.
            junctions |= _junctions;
            signedLights |= _signedLights;
            if (!defaultLights && !policyOffMarks)
            {
                defaultLights = _defaultLights;
                policyOffMarks = _policyOffMarks;
            }
            Stop();
            _junctions = junctions;
            _signedLights = signedLights;
            _defaultLights = defaultLights;
            _policyOffMarks = policyOffMarks;
            if (junctions) Collect(_nodeQuery, Work.Junction);
            if (signedLights) Collect(_signedLightsQuery, Work.SignedLights);
            if (defaultLights) Collect(_lightsQuery, Work.DefaultLights);
            if (policyOffMarks) Collect(_choiceQuery, Work.PolicyOffMark);
            log.Info($"policy change: {_work.Count} junctions to look at (lanes {junctions}, signs at lights {signedLights}, lights off {defaultLights}, lights back {policyOffMarks})");
        }

        private void Collect(EntityQuery query, Work work)
        {
            using var nodes = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++) _work.Add(new Item { node = nodes[i], work = work });
        }

        private void Step()
        {
            int examined = 0, changed = 0;
            while (_cursor < _work.Count && examined < kExamineBatch && changed < kBatch)
            {
                Item item = _work[_cursor++];
                examined++;
                if (Rebuild(item)) changed++;
            }
            _rebuilt += changed;
            if (_cursor >= _work.Count)
            {
                log.Info($"policy change: done, {_rebuilt} junctions rebuilt");
                Stop();
            }
        }

        private bool Rebuild(in Item item)
        {
            Entity node = item.node;
            if (!EntityManager.Exists(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return false;
            if (EntityManager.HasComponent<Deleted>(node) || EntityManager.HasComponent<Temp>(node)) return false;
            switch (item.work)
            {
                case Work.Junction:
                    if (!JunctionRuleUtils.IsJunction(EntityManager, node)) return false;
                    break;
                case Work.SignedLights:
                    if (!EntityManager.HasComponent<TrafficLights>(node) || !EntityManager.HasBuffer<PrioritySign>(node)) return false;
                    break;
                case Work.DefaultLights:
                    // Lights somebody chose stay: a record of the player's, or the game's own
                    // "traffic lights" road-upgrade flag.
                    if (TrafficLightUtils.GetState(EntityManager, node) != JunctionLightState.On) return false;
                    if (TrafficLightUtils.GetChoice(EntityManager, node) != TrafficLightChoiceKind.None) return false;
                    if (EntityManager.HasComponent<Upgraded>(node)
                        && (EntityManager.GetComponentData<Upgraded>(node).m_Flags.m_General & CompositionFlags.General.TrafficLights) != 0)
                        return false;
                    break;
                case Work.PolicyOffMark:
                    return TrafficLightUtils.ClearPolicyOff(EntityManager, node);
            }
            TrafficLightUtils.MarkJunctionUpdated(EntityManager, node);
            return true;
        }
    }
}
