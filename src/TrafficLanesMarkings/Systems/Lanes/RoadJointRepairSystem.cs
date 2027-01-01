using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Utilities;
using Edge = Game.Net.Edge;
using Segment = Game.Routes.Segment;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Once per city: puts right what TLM up to 2.0.0 broke by having roads built again without the
    /// junctions at their ends (<see cref="EntityManagerExtensions.MarkUpdated"/>). Where a road just
    /// ran on into the next one, the two were no longer joined for path-finding; and roads lost the
    /// arrows painted on their lanes. The game saves both.
    ///
    /// Every road is built again together with the junctions at both its ends, a batch per frame.
    /// The game then joins the roads (LaneReferencesSystem) and sends their lanes, which it tags
    /// Updated, to path-finding. Where AutoLineSystem has the city's roads to paint anyway, its pass
    /// goes over every road instead and counts for this one (<see cref="TakeOver"/>).
    ///
    /// The game plans the way of a line between two stops again when a road is changed by a tool, a
    /// lane of it goes or a stop moves, never just because it failed. So at the end those that failed
    /// are planned once more. The vehicles need nothing: a line that lacks some asks its depots for
    /// them (TransportLineSystem).
    ///
    /// <see cref="RoadJointRepair"/> on the city says that all this is done. Runs whoever builds the
    /// lanes or paints the markings. Modification1, so what is tagged is built in the same frame.
    /// </summary>
    public partial class RoadJointRepairSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private enum Stage
        {
            /// <summary>Nothing to do in this city, or it is still loading.</summary>
            None,
            /// <summary>The roads are built again.</summary>
            Roads,
            /// <summary>Waits for the lines that were on their way through path-finding when the last
            /// roads were built, then has those that failed planned again.</summary>
            Lines,
            /// <summary>Waits for the ones planned again.</summary>
            Answers,
        }

        // Roads built again per frame, each with the junctions at its ends.
        private const int kBatch = 100;

        private CitySystem _citySystem;
        private PathfindQueueSystem _pathfindQueueSystem;
        private EntityQuery _roadQuery;
        private EntityQuery _lineQuery;

        private Stage _stage;
        // AutoLineSystem's pass does the roads.
        private bool _takenOver;
        private bool _running;
        private readonly List<Entity> _roads = new List<Entity>();
        private int _cursor;
        // Lines whose answer from path-finding is waited for.
        private readonly HashSet<Entity> _awaited = new HashSet<Entity>();

        protected override void OnCreate()
        {
            base.OnCreate();
            _citySystem = World.GetOrCreateSystemManaged<CitySystem>();
            _pathfindQueueSystem = World.GetOrCreateSystemManaged<PathfindQueueSystem>();
            _roadQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<SubLane>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            // The way from one stop to the next. Only lines of vehicles have PathTargets.
            _lineQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Segment>(), ComponentType.ReadOnly<PathTargets>(), ComponentType.ReadOnly<PathInformation>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        // Entities of the city being left mean nothing in the next one.
        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            _stage = Stage.None;
            _takenOver = false;
            _awaited.Clear();
            StopRoads();
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            _stage = Stage.Roads;
        }

        /// <summary>For <see cref="AutoLineSystem"/>, before it goes over the city: when the roads
        /// are to be repaired, fills <paramref name="roads"/> with all of them, leaves them to the
        /// caller and returns true. The caller has each built again and then calls
        /// <see cref="GiveBack"/>.</summary>
        public bool TakeOver(Entity city, List<Entity> roads)
        {
            if (_stage != Stage.Roads || IsRepaired(city)) return false;
            StopRoads();
            Collect(roads);
            _takenOver = true;
            return true;
        }

        /// <summary>Ends <see cref="TakeOver"/>. Without <paramref name="done"/> the roads are still
        /// to be repaired.</summary>
        public void GiveBack(bool done)
        {
            _takenOver = false;
            if (done && _stage == Stage.Roads) StartLines();
        }

        protected override void OnUpdate()
        {
            if (_stage == Stage.None || _takenOver) return;
            Entity city = _citySystem.City;
            if (city == Entity.Null || !EntityManager.Exists(city)) return;
            switch (_stage)
            {
                case Stage.Roads:
                    if (IsRepaired(city)) _stage = Stage.None;
                    else if (BuildRoads()) StartLines();
                    break;
                case Stage.Lines:
                    if (!IsAnswered()) break;
                    PlanFailedLines();
                    _stage = Stage.Answers;
                    break;
                case Stage.Answers:
                    // Path-finding is not saved: a city saved before its answers are in has to go
                    // through this again.
                    if (!IsAnswered()) break;
                    if (EntityManager.HasComponent<RoadJointRepair>(city)) EntityManager.SetComponentData(city, new RoadJointRepair { done = RoadJointRepair.kCurrent });
                    else EntityManager.AddComponentData(city, new RoadJointRepair { done = RoadJointRepair.kCurrent });
                    _stage = Stage.None;
                    log.Info("road repair: done");
                    break;
            }
        }

        private bool IsRepaired(Entity city)
            => EntityManager.HasComponent<RoadJointRepair>(city) && EntityManager.GetComponentData<RoadJointRepair>(city).done >= RoadJointRepair.kCurrent;

        // ---- Roads ----

        private void StopRoads()
        {
            _running = false;
            _roads.Clear();
        }

        private void Collect(List<Entity> roads)
        {
            roads.Clear();
            using var all = _roadQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < all.Length; i++) roads.Add(all[i]);
            log.Info($"road repair: {roads.Count} roads are built again with the junctions at their ends");
        }

        /// <summary>Has the next batch built again. True after the last one.</summary>
        private bool BuildRoads()
        {
            if (!_running)
            {
                Collect(_roads);
                _cursor = 0;
                _running = true;
            }
            int left = kBatch;
            while (_cursor < _roads.Count && left > 0)
            {
                Entity road = _roads[_cursor++];
                if (!EntityManager.Exists(road) || EntityManager.HasComponent<Deleted>(road)) continue;
                EntityManager.MarkUpdated(road);
                left--;
            }
            if (_cursor < _roads.Count) return false;
            StopRoads();
            return true;
        }

        // ---- Lines ----

        /// <summary>After the last roads: a line that path-finding took on before them can fail yet, so
        /// those are waited for. One it takes on from now on finds the roads joined, because changes
        /// of the roads are worked off first (PathfindQueueSystem).</summary>
        private void StartLines()
        {
            _stage = Stage.Lines;
            _awaited.Clear();
            foreach (Entity owner in RequestOwners())
            {
                if (EntityManager.Exists(owner) && _lineQuery.Matches(owner)) _awaited.Add(owner);
            }
        }

        /// <summary>Whether all lines waited for have their answer. A request leaves the queue once its
        /// answer is written (PathfindResultSystem), so a line seen without one is done. The game asks
        /// for every line again when the player builds a road; those requests are not waited
        /// for.</summary>
        private bool IsAnswered()
        {
            if (_awaited.Count > 0) _awaited.IntersectWith(RequestOwners());
            return _awaited.Count == 0;
        }

        private IEnumerable<Entity> RequestOwners()
        {
            var requests = _pathfindQueueSystem.GetPathfindActions().m_Items;
            for (int i = 0; i < requests.Count; i++) yield return requests[i].m_Owner;
        }

        /// <summary>The game's own way (WaypointConnectionSystem, for a stop that moved): the lane
        /// the way starts from is taken out of its targets, because RoutePathSystem leaves an Updated
        /// one alone while its stops have the lanes it was planned for.</summary>
        private void PlanFailedLines()
        {
            int failed = 0;
            using var ways = _lineQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < ways.Length; i++)
            {
                if (EntityManager.GetComponentData<PathInformation>(ways[i]).m_Distance >= 0f) continue;
                var targets = EntityManager.GetComponentData<PathTargets>(ways[i]);
                targets.m_StartLane = Entity.Null;
                targets.m_CurvePositions.x = 0f;
                EntityManager.SetComponentData(ways[i], targets);
                EntityManager.MarkUpdated(ways[i]);
                _awaited.Add(ways[i]);
                failed++;
            }
            log.Info($"road repair: {failed} of {ways.Length} ways between two stops had failed and are planned again");
        }
    }
}
