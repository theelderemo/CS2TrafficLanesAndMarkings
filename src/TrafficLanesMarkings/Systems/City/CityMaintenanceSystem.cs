using System;
using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Tools;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Systems.UI;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.City
{
    public enum MaintenanceAction
    {
        None = 0,
        ClearTraffic = 1,
        RemoveParked = 2,
        ResetRules = 3,
        ResetMarkings = 4,
        Export = 5,
        Import = 6,
        ExportMarkings = 7,
        ImportMarkings = 8,
    }

    /// <summary>What the last maintenance action did. <c>a</c> and <c>b</c> are its two
    /// counts (see each action), <c>detail</c> a file path or the system's error text, and
    /// <c>error</c> says what went wrong when <c>ok</c> is false: "noFile", "io", "format"
    /// or, for a markings file, "markingsFormat" (the UI has the words for each).</summary>
    public struct MaintenanceResult
    {
        public MaintenanceAction action;
        public bool ok;
        public int a;
        public int b;
        public string detail;
        public string error;
    }

    /// <summary>
    /// The actions of the Maintenance tab. A request is queued and carried out on this
    /// system's next update, in Modification1, so what it tags is rebuilt or removed by the
    /// game in the same frame; a UI trigger runs outside the phases where that is allowed.
    ///
    /// Clear traffic and Remove parked vehicles tag vehicles Deleted, which is what the
    /// game's own debug tool does (DebugSystem.RemoveResidentsAndVehicles); the game's
    /// Vehicles.ReferencesSystem then takes each one out of its owner's, keeper's, route's
    /// and lane's lists, and ResidentAISystem removes the passengers of a vehicle that is
    /// gone, whose citizens carry on from where they were. Vehicles of several parts go as a
    /// whole, through the game's VehicleUtils.DeleteVehicle.
    ///   - Clear traffic: every vehicle that is not parked. That includes trains, trams,
    ///     metros, ships, aircraft and vehicles waiting inside a building to leave.
    ///   - Remove parked vehicles: parked cars and bicycles of citizens. Service and
    ///     transport vehicles standing in their own building are left alone.
    ///
    /// The resets and the imports touch a limited number of junctions and roads per frame,
    /// so a large city is not rebuilt in one frame.
    ///
    /// Reset all markings resets every junction and road that has anything Copy takes
    /// (MarkingClipboardUtils.CanCopy), as the panel's own reset button does for one.
    ///
    /// Export markings and Import markings are the same pair for what the marking editor
    /// stores (<see cref="CityMarkings"/>), in a file of their own.
    /// </summary>
    public partial class CityMaintenanceSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        // Junctions, roads or rules changed per frame by the batched actions.
        private const int kBatch = 100;
        // Candidates looked at per frame at most. Most roads that carry a road upgrade of the
        // game's (the reset has to look at all of them for crossing flags) need no change.
        private const int kExamineBatch = 5000;

        private static CityMaintenanceSystem s_Instance;
        private static MaintenanceResult s_Last;
        private static int s_Serial;

        private CityConfigurationSystem _cityConfigurationSystem;
        private PrefabSystem _prefabSystem;
        // Told when a reset or an import replaces the markings of what it has selected.
        private MarkingNodeToolSystem _markingTool;
        private EntityQuery _movingQuery;
        private EntityQuery _parkedQuery;
        private EntityQuery _ruleNodeQuery;
        private EntityQuery _ruleEdgeQuery;
        private EntityQuery _markedQuery;
        private EntityQuery _nodeQuery;

        private MaintenanceAction _requested;
        private MaintenanceAction _running;
        private readonly List<Entity> _work = new List<Entity>();
        private readonly List<Approach> _approaches = new List<Approach>();
        private int _cursor;
        private int _nodeCount;
        private int _a;
        private int _b;
        private TrafficRules _importData;
        private TrafficRulesImporter _importer;
        private CityMarkings _markingsData;
        private CityMarkingsImporter _markingsImporter;
        private string _importPath;

        /// <summary>True from a request until its action has finished.</summary>
        public static bool Busy => s_Instance != null && (s_Instance._requested != MaintenanceAction.None || s_Instance._running != MaintenanceAction.None);

        public static MaintenanceResult Last => s_Last;

        /// <summary>Goes up when an action starts or finishes; the UI watches it.</summary>
        public static int Serial => s_Serial;

        /// <summary>Where Export writes and Import reads for the loaded city.</summary>
        public static string FilePath => s_Instance == null ? "" : TrafficRules.PathFor(s_Instance._cityConfigurationSystem.cityName);

        /// <summary>Where Export markings writes and Import markings reads for the loaded city.</summary>
        public static string MarkingsFilePath => s_Instance == null ? "" : CityMarkings.PathFor(s_Instance._cityConfigurationSystem.cityName);

        /// <summary>Queues an action. False while another is running or no city is loaded.</summary>
        public static bool Request(MaintenanceAction action)
        {
            CityMaintenanceSystem system = s_Instance;
            if (system == null || action == MaintenanceAction.None || Busy || !CitySettingsSystem.HasCity
                || !GameManager.instance.gameMode.IsGame()) return false;
            system._requested = action;
            s_Serial++;
            return true;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            s_Instance = this;
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            _markingTool = World.GetOrCreateSystemManaged<MarkingNodeToolSystem>();
            _movingQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Vehicle>() },
                None = new[] { ComponentType.ReadOnly<ParkedCar>(), ComponentType.ReadOnly<ParkedTrain>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _parkedQuery = GetEntityQuery(new EntityQueryDesc
            {
                // Spelled out: Game.Prefabs has a PersonalCar too.
                All = new[] { ComponentType.ReadOnly<Vehicle>(), ComponentType.ReadOnly<ParkedCar>(), ComponentType.ReadOnly<Game.Vehicles.PersonalCar>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            // Upgraded is the game's own component for road upgrades; crossings and traffic
            // lights changed with the tools live there.
            _ruleNodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>() },
                Any = new[]
                {
                    ComponentType.ReadOnly<LaneConnector>(), ComponentType.ReadOnly<LaneArrow>(), ComponentType.ReadOnly<PrioritySign>(),
                    ComponentType.ReadOnly<JunctionRule>(), ComponentType.ReadOnly<Upgraded>(),
                },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _ruleEdgeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>() },
                Any = new[]
                {
                    ComponentType.ReadOnly<SpeedLimit>(), ComponentType.ReadOnly<ParkingBan>(), ComponentType.ReadOnly<VehicleRestriction>(),
                    ComponentType.ReadOnly<Upgraded>(),
                },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            // Everything Copy takes from a junction or a road (MarkingClipboardUtils.CanCopy),
            // for the markings export and for Reset all markings.
            _markedQuery = GetEntityQuery(new EntityQueryDesc
            {
                Any = new[]
                {
                    ComponentType.ReadOnly<MarkingLine>(), ComponentType.ReadOnly<MarkingArea>(), ComponentType.ReadOnly<MarkingPointOffset>(),
                    ComponentType.ReadOnly<MarkingOverride>(), ComponentType.ReadOnly<MarkingApproach>(), ComponentType.ReadOnly<MarkingEdgeLine>(),
                },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _nodeQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<ConnectedEdge>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
        }

        protected override void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
            base.OnDestroy();
        }

        // Entities of the city being left mean nothing in the next one.
        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            if (Busy) log.Info($"maintenance: {(_running != MaintenanceAction.None ? _running : _requested)} dropped, another city is loading");
            _requested = MaintenanceAction.None;
            Stop();
            s_Last = default;
            s_Serial++;
        }

        private void Stop()
        {
            _running = MaintenanceAction.None;
            _work.Clear();
            _cursor = 0;
            _importData = null;
            _importer = null;
            _markingsData = null;
            _markingsImporter = null;
        }

        protected override void OnUpdate()
        {
            if (_running == MaintenanceAction.None)
            {
                if (_requested == MaintenanceAction.None) return;
                MaintenanceAction action = _requested;
                _requested = MaintenanceAction.None;
                Start(action);
                // A batched action starts working in the next frame.
                return;
            }
            Step();
        }

        private void Start(MaintenanceAction action)
        {
            _a = 0;
            _b = 0;
            _cursor = 0;
            _work.Clear();
            switch (action)
            {
                case MaintenanceAction.ClearTraffic:
                    _a = DeleteVehicles(_movingQuery);
                    Finish(action, true, "");
                    return;
                case MaintenanceAction.RemoveParked:
                    _a = DeleteVehicles(_parkedQuery);
                    Finish(action, true, "");
                    return;
                case MaintenanceAction.Export:
                    Export();
                    return;
                case MaintenanceAction.Import:
                    if (!BeginImport()) return;
                    break;
                case MaintenanceAction.ExportMarkings:
                    ExportMarkings();
                    return;
                case MaintenanceAction.ImportMarkings:
                    if (!BeginImportMarkings()) return;
                    break;
                case MaintenanceAction.ResetRules:
                    AddWork(_ruleNodeQuery);
                    _nodeCount = _work.Count;
                    AddWork(_ruleEdgeQuery);
                    break;
                case MaintenanceAction.ResetMarkings:
                    AddWork(_markedQuery);
                    break;
                default:
                    return;
            }
            _running = action;
        }

        private void AddWork(EntityQuery query)
        {
            using var entities = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++) _work.Add(entities[i]);
        }

        private void Step()
        {
            bool leftHandTraffic = _cityConfigurationSystem.leftHandTraffic;
            if (_running == MaintenanceAction.Import)
            {
                _importer.BeginBatch();
                int end = Math.Min(_cursor + kBatch, _importData.rules.Count);
                for (; _cursor < end; _cursor++)
                {
                    if (_importer.Apply(_cursor)) _a++;
                    else _b++;
                }
                if (_cursor >= _importData.rules.Count) Finish(_running, true, _importPath);
                return;
            }
            if (_running == MaintenanceAction.ImportMarkings)
            {
                int end = Math.Min(_cursor + kBatch, _markingsData.places.Count);
                for (; _cursor < end; _cursor++)
                {
                    if (_markingsImporter.Apply(_cursor, out Entity pasted))
                    {
                        _a++;
                        // The marking tool may have this junction or road selected.
                        _markingTool.RefreshSelection(pasted);
                    }
                    else
                    {
                        _b++;
                    }
                }
                if (_cursor >= _markingsData.places.Count)
                {
                    log.Info($"maintenance: import markings: skipped {_markingsImporter.NotFound} not found here, {_markingsImporter.RoadsChanged} junctions with another number of roads now, {_markingsImporter.Occupied} that already have markings and {_markingsImporter.NoFit} where nothing of the file fits; on those pasted, {_markingsImporter.PartsSkipped} lines, fills, moved dots and line choices had no place");
                    Finish(_running, true, _importPath);
                }
                return;
            }

            int changed = 0;
            int examined = 0;
            while (_cursor < _work.Count && changed < kBatch && examined < kExamineBatch)
            {
                bool isNode = _cursor < _nodeCount;
                Entity entity = _work[_cursor++];
                examined++;
                if (!EntityManager.Exists(entity) || EntityManager.HasComponent<Deleted>(entity)) continue;
                if (_running == MaintenanceAction.ResetMarkings)
                {
                    // A component can be there with nothing in it.
                    if (!MarkingClipboardUtils.CanCopy(EntityManager, entity)) continue;
                    bool isRoad = MarkingClipboardUtils.IsRoad(EntityManager, entity);
                    // As the panel's reset button (TLMUISystem.OnResetNode).
                    TLMUISystem.ResetMarkings(EntityManager, entity);
                    if (isRoad)
                    {
                        MarkingEdgeLines.Reset(EntityManager, entity);
                        _b++;
                    }
                    else
                    {
                        _a++;
                    }
                    // The marking tool may have this junction or road selected.
                    _markingTool.RefreshSelection(entity);
                    changed++;
                }
                else if (isNode)
                {
                    if (!ResetNodeRules(entity)) continue;
                    _a++;
                    changed++;
                }
                else if (ResetEdgeRules(entity, leftHandTraffic))
                {
                    _b++;
                    changed++;
                }
            }
            if (_cursor >= _work.Count) Finish(_running, true, "");
        }

        private void Finish(MaintenanceAction action, bool ok, string detail, string error = "")
        {
            s_Last = new MaintenanceResult { action = action, ok = ok, a = _a, b = _b, detail = detail ?? "", error = error };
            s_Serial++;
            Stop();
            if (!ok)
            {
                log.Warn($"maintenance: {action} failed ({error}): {detail}");
                return;
            }
            switch (action)
            {
                case MaintenanceAction.ClearTraffic: log.Info($"maintenance: clear traffic: {_a} vehicles removed"); break;
                case MaintenanceAction.RemoveParked: log.Info($"maintenance: remove parked vehicles: {_a} vehicles removed"); break;
                case MaintenanceAction.ResetRules: log.Info($"maintenance: reset all traffic rules: {_a} junctions and {_b} roads reset"); break;
                case MaintenanceAction.ResetMarkings: log.Info($"maintenance: reset all markings: {_a} junctions and {_b} roads reset"); break;
                case MaintenanceAction.Export: log.Info($"maintenance: export: {_a} rules on {_b} junctions and roads written to {detail}"); break;
                case MaintenanceAction.Import: log.Info($"maintenance: import: {_a} rules applied, {_b} skipped, from {detail}"); break;
                case MaintenanceAction.ExportMarkings: log.Info($"maintenance: export markings: the markings of {_a} junctions and {_b} roads written to {detail}"); break;
                case MaintenanceAction.ImportMarkings: log.Info($"maintenance: import markings: {_a} junctions and roads pasted, {_b} skipped, from {detail}"); break;
            }
        }

        /// <summary>Tags the query's vehicles Deleted, each whole vehicle once. Returns how
        /// many vehicles that was.</summary>
        private int DeleteVehicles(EntityQuery query)
        {
            using var vehicles = query.ToEntityArray(Allocator.Temp);
            var commands = new EntityCommandBuffer(Allocator.Temp);
            int count = 0;
            for (int i = 0; i < vehicles.Length; i++)
            {
                Entity vehicle = vehicles[i];
                // A trailer or carriage goes with the part that leads it.
                if (EntityManager.HasComponent<Controller>(vehicle))
                {
                    Entity controller = EntityManager.GetComponentData<Controller>(vehicle).m_Controller;
                    if (controller != Entity.Null && controller != vehicle) continue;
                }
                DynamicBuffer<LayoutElement> layout = EntityManager.HasBuffer<LayoutElement>(vehicle)
                    ? EntityManager.GetBuffer<LayoutElement>(vehicle, isReadOnly: true)
                    : default;
                VehicleUtils.DeleteVehicle(commands, vehicle, layout);
                count++;
            }
            commands.Playback(EntityManager);
            commands.Dispose();
            return count;
        }

        private bool ResetNodeRules(Entity node)
        {
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return false;
            int removed = LaneConnectorUtils.Reset(EntityManager, node);
            removed += LaneArrowUtils.Reset(EntityManager, node);
            removed += PrioritySignUtils.Reset(EntityManager, node);
            removed += JunctionRuleUtils.Reset(EntityManager, node);
            if (TrafficLightUtils.ResetToDefault(EntityManager, node)) removed++;
            return removed > 0;
        }

        private bool ResetEdgeRules(Entity edge, bool leftHandTraffic)
        {
            if (!EntityManager.HasComponent<Edge>(edge)) return false;
            bool changed = false;
            if (EntityManager.HasBuffer<SpeedLimit>(edge))
            {
                // SetEdge refuses an edge it would not let the tool work on; the limit goes anyway.
                if (!SpeedLimitUtils.SetEdge(EntityManager, edge, null) && EntityManager.HasBuffer<SpeedLimit>(edge))
                    EntityManager.RemoveComponent<SpeedLimit>(edge);
                changed = true;
            }
            changed |= ParkingRestrictionUtils.Clear(EntityManager, edge);
            changed |= VehicleRestrictionUtils.Clear(EntityManager, edge) > 0;

            _approaches.Clear();
            CrosswalkUtils.CollectOverrides(EntityManager, edge, leftHandTraffic, _approaches);
            for (int i = 0; i < _approaches.Count; i++)
                changed |= CrosswalkUtils.Reset(EntityManager, _approaches[i].node, leftHandTraffic) > 0;
            return changed;
        }

        private void Export()
        {
            string path = TrafficRules.PathFor(_cityConfigurationSystem.cityName);
            try
            {
                using var nodes = _ruleNodeQuery.ToEntityArray(Allocator.Temp);
                using var edges = _ruleEdgeQuery.ToEntityArray(Allocator.Temp);
                TrafficRules data = TrafficRules.Collect(EntityManager, _prefabSystem, _cityConfigurationSystem.leftHandTraffic,
                    _cityConfigurationSystem.cityName, nodes, edges);
                data.Write(path);
                _a = data.rules.Count;
                _b = data.nodes.Count + data.edges.Count;
                Finish(MaintenanceAction.Export, true, path);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Finish(MaintenanceAction.Export, false, e.Message, "io");
            }
        }

        /// <summary>Reads the city's file and looks its junctions and roads up. False, with
        /// the failure as the result, when there is nothing to import.</summary>
        private bool BeginImport()
        {
            _importPath = TrafficRules.PathFor(_cityConfigurationSystem.cityName);
            try
            {
                if (!System.IO.File.Exists(_importPath))
                {
                    Finish(MaintenanceAction.Import, false, _importPath, "noFile");
                    return false;
                }
                _importData = TrafficRules.Read(_importPath);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                Finish(MaintenanceAction.Import, false, e.Message, e is FormatException ? "format" : "io");
                return false;
            }

            using var nodes = _nodeQuery.ToEntityArray(Allocator.Temp);
            _importer = new TrafficRulesImporter(EntityManager, _prefabSystem, _cityConfigurationSystem.leftHandTraffic, _importData, nodes);
            _b = _importData.unknownLines;
            log.Info($"maintenance: import: {_importData.rules.Count} rules in the file; {_importer.MatchedNodes} of {_importData.nodes.Count} junctions and {_importer.MatchedEdges} of {_importData.edges.Count} roads found in this city");
            return true;
        }

        private void ExportMarkings()
        {
            string path = CityMarkings.PathFor(_cityConfigurationSystem.cityName);
            try
            {
                using var owners = _markedQuery.ToEntityArray(Allocator.Temp);
                CityMarkings data = CityMarkings.Collect(EntityManager, _prefabSystem, _cityConfigurationSystem.cityName, owners);
                data.Write(path);
                _a = data.junctions;
                _b = data.roads;
                if (data.unnamed > 0) log.Warn($"maintenance: export markings: {data.unnamed} roads with markings could not be named and were left out");
                Finish(MaintenanceAction.ExportMarkings, true, path);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Finish(MaintenanceAction.ExportMarkings, false, e.Message, "io");
            }
        }

        /// <summary>Reads the city's markings file and looks its junctions and roads up.
        /// False, with the failure as the result, when there is nothing to import.</summary>
        private bool BeginImportMarkings()
        {
            _importPath = CityMarkings.PathFor(_cityConfigurationSystem.cityName);
            try
            {
                if (!System.IO.File.Exists(_importPath))
                {
                    Finish(MaintenanceAction.ImportMarkings, false, _importPath, "noFile");
                    return false;
                }
                _markingsData = CityMarkings.Read(_importPath);
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                Finish(MaintenanceAction.ImportMarkings, false, e.Message, e is FormatException ? "markingsFormat" : "io");
                return false;
            }

            using var nodes = _nodeQuery.ToEntityArray(Allocator.Temp);
            _markingsImporter = new CityMarkingsImporter(EntityManager, _prefabSystem, _cityConfigurationSystem.leftHandTraffic, _markingsData, nodes);
            log.Info($"maintenance: import markings: {_markingsImporter.MatchedNodes} of {_markingsData.junctions} junctions and {_markingsImporter.MatchedEdges} of {_markingsData.roads} roads of the file found in this city");
            return true;
        }
    }
}
