using Colossal.Logging;
using Game;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.City
{
    /// <summary>Which tool belongs to which feature switch, and whether a tool may be used
    /// right now.</summary>
    public static class CityFeatures
    {
        public static readonly Feature[] All =
        {
            Feature.JunctionRestrictions, Feature.LaneConnectors, Feature.PrioritySigns,
            Feature.SpeedLimits, Feature.ParkingRestrictions, Feature.VehicleRestrictions,
            Feature.TimedTrafficLights,
        };

        /// <summary>The ToolKey of the feature's tool; the UI names the switch by it too.</summary>
        public static string ToolKey(Feature feature)
        {
            switch (feature)
            {
                case Feature.JunctionRestrictions: return JunctionRestrictionToolSystem.kToolKey;
                case Feature.LaneConnectors: return LaneConnectorToolSystem.kToolKey;
                case Feature.PrioritySigns: return PrioritySignToolSystem.kToolKey;
                case Feature.SpeedLimits: return SpeedLimitToolSystem.kToolKey;
                case Feature.ParkingRestrictions: return ParkingRestrictionToolSystem.kToolKey;
                case Feature.VehicleRestrictions: return VehicleRestrictionToolSystem.kToolKey;
                case Feature.TimedTrafficLights: return TimedTrafficLightToolSystem.kToolKey;
            }
            return "";
        }

        /// <summary>False for a tool without a switch (Toggle Traffic Lights, Lane Arrows,
        /// Road markings).</summary>
        public static bool TryGetFeature(string toolKey, out Feature feature)
        {
            // Manual Traffic Lights is a one-step program: it goes with the timed switch.
            if (toolKey == ManualTrafficLightToolSystem.kToolKey)
            {
                feature = Feature.TimedTrafficLights;
                return true;
            }
            for (int i = 0; i < All.Length; i++)
            {
                if (ToolKey(All[i]) == toolKey)
                {
                    feature = All[i];
                    return true;
                }
            }
            feature = default;
            return false;
        }

        /// <summary>Whether the tool has a button and a working hotkey: its feature is on in
        /// this city, and the session has not lost the system it depends on to another mod.</summary>
        public static bool IsToolAvailable(string toolKey)
        {
            if (ModConflicts.IsToolBlocked(toolKey)) return false;
            return !TryGetFeature(toolKey, out Feature feature) || CitySettingsSystem.IsOn(feature);
        }
    }

    /// <summary>
    /// Makes a feature switch take effect at once. The data of a switched-off feature stays
    /// where it is; the systems that apply it stand aside (the early-outs in
    /// CustomLaneSystem.Connectors.cs and .Speed.cs, CustomLanesModifiedSystem.Restrictions.cs,
    /// ParkingBanSystem and TurnOnRedSystem). So flipping a switch only needs the lanes that
    /// carry that feature's data to be built, or sent to path-finding, once more:
    ///
    ///   - Lane Connectors, Priority Signs, Junction Restrictions (U-turn and lane-change
    ///     rules): the junctions that have them are rebuilt;
    ///   - Speed Limits: the edges that have them, with the junctions at their ends;
    ///   - Parking Restrictions: the banned sides' parking lanes are recalculated;
    ///   - Vehicle Restrictions: the restricted lane groups go to path-finding again.
    /// Turn on red needs nothing: TurnOnRedSystem runs, or does not, on the next step.
    ///
    /// Modification1, so what is tagged here is rebuilt in the same frame. Watches
    /// CitySettingsSystem.Version; a change that comes with a load (Generation) is taken
    /// over without rebuilding, because a saved city's lanes already match its switches.
    /// </summary>
    public partial class CityFeatureSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private EntityQuery _connectorQuery;
        private EntityQuery _signQuery;
        private EntityQuery _ruleQuery;
        private EntityQuery _speedQuery;
        private EntityQuery _parkingQuery;
        private EntityQuery _vehicleQuery;
        private int _seenVersion;
        private int _seenGeneration;
        private uint _seenOff;

        protected override void OnCreate()
        {
            base.OnCreate();
            _connectorQuery = Carriers<Node, LaneConnector>();
            _signQuery = Carriers<Node, PrioritySign>();
            _ruleQuery = Carriers<Node, JunctionRule>();
            _speedQuery = Carriers<Edge, SpeedLimit>();
            _parkingQuery = Carriers<Edge, ParkingBan>();
            _vehicleQuery = Carriers<Edge, VehicleRestriction>();
        }

        private EntityQuery Carriers<TNet, TData>()
        {
            return GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TNet>(), ComponentType.ReadOnly<TData>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnUpdate()
        {
            int version = CitySettingsSystem.Version;
            if (version == _seenVersion) return;
            _seenVersion = version;

            uint off = CitySettingsSystem.Current.featuresOff;
            int generation = CitySettingsSystem.Generation;
            if (generation != _seenGeneration)
            {
                _seenGeneration = generation;
                _seenOff = off;
                return;
            }
            uint changed = off ^ _seenOff;
            _seenOff = off;
            if (changed == 0) return;

            for (int i = 0; i < CityFeatures.All.Length; i++)
            {
                Feature feature = CityFeatures.All[i];
                uint bit = 1u << (int)feature;
                if ((changed & bit) == 0) continue;
                int count = Refresh(feature, (off & bit) == 0);
                log.Info($"feature switch: {feature} now {((off & bit) == 0 ? "on" : "off")}, {count} junctions or roads refreshed");
            }
        }

        private int Refresh(Feature feature, bool on)
        {
            switch (feature)
            {
                case Feature.LaneConnectors: return RebuildJunctions(_connectorQuery, lanesOnly: false);
                case Feature.PrioritySigns: return RebuildJunctions(_signQuery, lanesOnly: false);
                case Feature.JunctionRestrictions: return RebuildJunctions(_ruleQuery, lanesOnly: true);
                case Feature.SpeedLimits:
                {
                    using var edges = _speedQuery.ToEntityArray(Allocator.Temp);
                    for (int i = 0; i < edges.Length; i++) SpeedLimitUtils.Refresh(EntityManager, edges[i]);
                    return edges.Length;
                }
                case Feature.ParkingRestrictions:
                {
                    using var edges = _parkingQuery.ToEntityArray(Allocator.Temp);
                    for (int i = 0; i < edges.Length; i++) ParkingRestrictionUtils.Refresh(EntityManager, edges[i], enforce: on);
                    return edges.Length;
                }
                case Feature.VehicleRestrictions:
                {
                    using var edges = _vehicleQuery.ToEntityArray(Allocator.Temp);
                    for (int i = 0; i < edges.Length; i++) VehicleRestrictionUtils.Refresh(EntityManager, edges[i]);
                    return edges.Length;
                }
            }
            return 0;
        }

        /// <summary><paramref name="lanesOnly"/>: only junctions whose rules change the lanes
        /// (a junction with nothing but turn on red is not rebuilt).</summary>
        private int RebuildJunctions(EntityQuery query, bool lanesOnly)
        {
            int count = 0;
            using var nodes = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                Entity node = nodes[i];
                if (!EntityManager.HasBuffer<ConnectedEdge>(node)) continue;
                if (lanesOnly && !HasLaneRules(node)) continue;
                TrafficLightUtils.MarkJunctionUpdated(EntityManager, node);
                count++;
            }
            return count;
        }

        private bool HasLaneRules(Entity node)
        {
            var rules = EntityManager.GetBuffer<JunctionRule>(node, isReadOnly: true);
            for (int i = 0; i < rules.Length; i++)
            {
                if ((rules[i].flags & JunctionRuleFlags.Lanes) != 0) return true;
            }
            return false;
        }
    }
}
