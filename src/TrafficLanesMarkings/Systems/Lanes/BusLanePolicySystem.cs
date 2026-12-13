using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using CarLane = Game.Net.CarLane;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Makes the bus-lane policy (PolicyId.BusLanes) take effect. The policy stores nothing
    /// on the lanes: CustomLanesModifiedSystem.Restrictions.cs reads it while it builds a path
    /// edge, so a change only needs every bus lane (CarLaneFlags.PublicOnly, edge and junction
    /// lanes alike) sent to path-finding again, which the PathfindUpdated tag does without
    /// rebuilding anything. Also when the Vehicle Restrictions feature is switched while the
    /// policy is set, because the feature switch itself only refreshes roads that carry
    /// restrictions.
    ///
    /// Modification1, a batch per frame. Watches CitySettingsSystem.Version; a value that
    /// arrives with a load is taken over without work, because the saved path edges already
    /// match it.
    /// </summary>
    public partial class BusLanePolicySystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private const int kBatch = 2000;

        private EntityQuery _laneQuery;
        private int _seenVersion;
        private int _seenGeneration;
        private int _seenPolicy;
        private bool _seenFeatureOn = true;
        private readonly List<Entity> _work = new List<Entity>();
        private int _cursor;

        protected override void OnCreate()
        {
            base.OnCreate();
            _laneQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CarLane>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            _work.Clear();
            _cursor = 0;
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
            int policy = settings.Get(PolicyId.BusLanes);
            bool featureOn = settings.IsOn(Feature.VehicleRestrictions);
            bool loaded = CitySettingsSystem.Generation != _seenGeneration;
            _seenGeneration = CitySettingsSystem.Generation;
            bool changed = policy != _seenPolicy || (featureOn != _seenFeatureOn && (policy != 0 || _seenPolicy != 0));
            _seenPolicy = policy;
            _seenFeatureOn = featureOn;
            if (loaded)
            {
                _work.Clear();
                _cursor = 0;
                return;
            }
            if (!changed) return;

            _work.Clear();
            _cursor = 0;
            using var lanes = _laneQuery.ToEntityArray(Allocator.Temp);
            using var data = _laneQuery.ToComponentDataArray<CarLane>(Allocator.Temp);
            for (int i = 0; i < lanes.Length; i++)
            {
                if ((data[i].m_Flags & CarLaneFlags.PublicOnly) != 0) _work.Add(lanes[i]);
            }
            log.Info($"bus lane policy: {(policy != 0 ? "on" : "off")}, {_work.Count} bus lanes to send to path-finding");
        }

        private void Step()
        {
            int end = System.Math.Min(_work.Count, _cursor + kBatch);
            for (; _cursor < end; _cursor++)
            {
                Entity lane = _work[_cursor];
                if (!EntityManager.Exists(lane) || EntityManager.HasComponent<Deleted>(lane)) continue;
                if (!EntityManager.HasComponent<PathfindUpdated>(lane)) EntityManager.AddComponent<PathfindUpdated>(lane);
            }
            if (_cursor >= _work.Count)
            {
                _work.Clear();
                _cursor = 0;
            }
        }
    }
}
