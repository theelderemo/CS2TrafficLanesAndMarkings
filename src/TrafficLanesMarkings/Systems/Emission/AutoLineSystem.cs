using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.Lanes;
using TrafficLanesMarkings.Systems.Prefabs;
using TrafficLanesMarkings.Utilities;
using OutsideConnection = Game.Net.OutsideConnection;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// Makes a change of the options for the automatic lines (<see cref="AutoLineOptions"/>) take
    /// effect in the running city. The secondary lane pass reads the options each time it paints a
    /// road (TlmAutoLines), so a change only needs the roads it can affect to be painted once more:
    /// the roads and junctions with a lane that the changed line belongs to, a batch per frame.
    ///
    /// The city keeps what its roads are painted with (<see cref="AutoLinePaint"/>), which covers
    /// options changed in the main menu as well. A city without that has its roads painted once after
    /// it has loaded; that also gives the lanes of earlier versions, which all had one prefab
    /// whatever the style, the clone of their style. While another mod paints the markings
    /// (AutoLineListSystem), what the roads are painted with is not known, and nothing is done until
    /// TLM's pass paints again.
    ///
    /// In a city whose roads are still to be repaired (RoadJointRepairSystem) the pass takes every
    /// road instead and does that as well, so the city is gone over once.
    ///
    /// Modification1, so what is tagged is painted in the same frame.
    /// </summary>
    public partial class AutoLineSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        // Roads and junctions painted again per frame, and looked at per frame at most.
        private const int kBatch = 100;
        private const int kExamineBatch = 1000;

        private CitySystem _citySystem;
        private CityConfigurationSystem _cityConfigurationSystem;
        private PrefabSystem _prefabSystem;
        private EdgeLineCloneSystem _edgeLines;
        private ParkingLineCloneSystem _parkingLines;
        private RoadJointRepairSystem _roadRepair;
        private EntityQuery _roadQuery;

        // The city has finished loading: its roads may be painted again.
        private bool _ready;

        // The running pass: what it paints, the lanes that line belongs to, and the roads.
        private bool _running;
        private AutoLinePaint _target;
        private readonly HashSet<Entity> _lanes = new HashSet<Entity>();
        private readonly List<Entity> _roads = new List<Entity>();
        private int _cursor;
        private int _painted;
        // The pass does the roads for RoadJointRepairSystem: all of them.
        private bool _repairs;

        protected override void OnCreate()
        {
            base.OnCreate();
            _citySystem = World.GetOrCreateSystemManaged<CitySystem>();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            _edgeLines = World.GetOrCreateSystemManaged<EdgeLineCloneSystem>();
            _parkingLines = World.GetOrCreateSystemManaged<ParkingLineCloneSystem>();
            _roadRepair = World.GetOrCreateSystemManaged<RoadJointRepairSystem>();
            _roadQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<SubLane>() },
                Any = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Node>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<OutsideConnection>() },
            });
        }

        // Entities of the city being left mean nothing in the next one.
        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            _ready = false;
            Stop();
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            _ready = true;
        }

        private void Stop(bool done = false)
        {
            _running = false;
            _roads.Clear();
            if (_repairs) _roadRepair.GiveBack(done);
            _repairs = false;
        }

        protected override void OnUpdate()
        {
            if (!_ready) return;
            Entity city = _citySystem.City;
            if (city == Entity.Null || !EntityManager.Exists(city)) return;
            AutoLinePaint painted = EntityManager.HasComponent<AutoLinePaint>(city) ? EntityManager.GetComponentData<AutoLinePaint>(city) : AutoLinePaint.Unknown;
            if (!ModConflicts.TlmPaintsMarkings)
            {
                Stop();
                if (!painted.Equals(AutoLinePaint.Unknown)) SetPainted(city, AutoLinePaint.Unknown);
                return;
            }

            AutoLinePaint now = AutoLineOptions.Current.PaintOf(MarkingSublanes.IsNATheme(_prefabSystem, _cityConfigurationSystem));
            // Changed again before every road was done. What the pass changes is mixed in the
            // record, so the next one covers it.
            if (_running && !now.Equals(_target)) Stop();
            if (!_running)
            {
                if (painted.Equals(now)) return;
                Start(city, painted, now);
            }
            Step(city);
        }

        private void Start(Entity city, AutoLinePaint painted, AutoLinePaint now)
        {
            _lanes.Clear();
            if (painted.edge != now.edge)
            {
                _edgeLines.AddLanes(_lanes, highways: false);
                painted.edge = AutoLinePaint.kMixed;
            }
            if (painted.yellowLeft != now.yellowLeft)
            {
                _edgeLines.AddLanes(_lanes, highways: false);
                _edgeLines.AddLanes(_lanes, highways: true);
                painted.yellowLeft = AutoLinePaint.kMixed;
            }
            if (painted.parking != now.parking)
            {
                _parkingLines.AddLanes(_lanes);
                painted.parking = AutoLinePaint.kMixed;
            }
            SetPainted(city, painted);

            _target = now;
            _roads.Clear();
            _repairs = _roadRepair.TakeOver(city, _roads);
            if (!_repairs)
            {
                using var roads = _roadQuery.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < roads.Length; i++) _roads.Add(roads[i]);
            }
            _cursor = 0;
            _painted = 0;
            _running = true;
            log.Info($"automatic lines: options changed, looking at {_roads.Count} roads and junctions");
        }

        /// <summary>Paints the next batch of roads again. The record changes with the last one, so a
        /// save made before that is put right after its next load.</summary>
        private void Step(Entity city)
        {
            int left = kBatch;
            int end = System.Math.Min(_cursor + kExamineBatch, _roads.Count);
            while (_cursor < end && left > 0)
            {
                Entity road = _roads[_cursor++];
                if (!EntityManager.Exists(road) || EntityManager.HasComponent<Deleted>(road) || (!_repairs && !HasLane(road))) continue;
                EntityManager.MarkUpdated(road);
                _painted++;
                left--;
            }
            if (_cursor < _roads.Count) return;
            SetPainted(city, _target);
            log.Info($"automatic lines: {_painted} roads and junctions painted again");
            Stop(done: true);
        }

        private bool HasLane(Entity road)
        {
            if (!EntityManager.HasBuffer<SubLane>(road)) return false;
            var lanes = EntityManager.GetBuffer<SubLane>(road, isReadOnly: true);
            for (int i = 0; i < lanes.Length; i++)
            {
                Entity lane = lanes[i].m_SubLane;
                if (EntityManager.HasComponent<PrefabRef>(lane) && _lanes.Contains(EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab)) return true;
            }
            return false;
        }

        private void SetPainted(Entity city, AutoLinePaint painted)
        {
            if (EntityManager.HasComponent<AutoLinePaint>(city)) EntityManager.SetComponentData(city, painted);
            else EntityManager.AddComponentData(city, painted);
        }
    }
}
