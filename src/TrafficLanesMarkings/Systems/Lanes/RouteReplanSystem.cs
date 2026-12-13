using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Pathfind;
using Game.Tools;
using Game.Vehicles;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Re-plans vehicles already on their way when a speed limit or a vehicle restriction
    /// changes under their route. Once per change, a job looks at every car and train with a
    /// route and marks the route obsolete (PathFlags.Obsolete) when one of the changed lanes
    /// (RouteReplan, filled by the tools' utilities) is still ahead of the vehicle. That is
    /// the flag the game itself sets when a lane under a route is gone
    /// (CarNavigationSystem.cs:704); the vehicle's AI then asks for a new route from where
    /// it is (VehicleUtils.RequireNewPath, VehicleUtils.cs:199). Routes that are already
    /// pending, scheduled or obsolete are left alone. Only the flag is set: the path elements
    /// stay until the game clears them, so nothing here touches the hole described in
    /// todo.md 8.1.
    ///
    /// GameSimulation; idle unless a request is pending or last step's job is to be
    /// collected. One job per batch of changes, however many lanes it holds.
    /// </summary>
    public partial class RouteReplanSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private EntityQuery _query;
        private ComponentTypeHandle<PathOwner> _pathOwnerType;
        private BufferTypeHandle<PathElement> _pathElementType;
        private NativeParallelHashSet<Entity> _lanes;
        private NativeReference<int> _marked;
        private JobHandle _job;
        private bool _jobOut;

        protected override void OnCreate()
        {
            base.OnCreate();
            // Created here, not in OnUpdate: the system's job dependencies are worked out from
            // the types it has asked for before the update starts.
            _query = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadWrite<PathOwner>(), ComponentType.ReadOnly<PathElement>() },
                Any = new[] { ComponentType.ReadOnly<CarCurrentLane>(), ComponentType.ReadOnly<TrainCurrentLane>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _pathOwnerType = GetComponentTypeHandle<PathOwner>(isReadOnly: false);
            _pathElementType = GetBufferTypeHandle<PathElement>(isReadOnly: true);
            _marked = new NativeReference<int>(Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            Finish();
            _marked.Dispose();
            base.OnDestroy();
        }

        // The lanes of the city being left mean nothing in the next one.
        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            Finish();
            RouteReplan.Clear();
        }

        private void Finish()
        {
            if (!_jobOut) return;
            _job.Complete();
            _jobOut = false;
            log.Info($"re-plan: {_marked.Value} vehicles sent for a new route over {_lanes.Count()} changed lanes");
            _lanes.Dispose();
        }

        protected override void OnUpdate()
        {
            Finish();
            int count = RouteReplan.PendingCount;
            if (count == 0) return;

            _lanes = new NativeParallelHashSet<Entity>(count * 2, Allocator.Persistent);
            RouteReplan.Drain(_lanes);
            _marked.Value = 0;

            _pathOwnerType.Update(this);
            _pathElementType.Update(this);
            var job = new MarkObsoleteJob
            {
                m_PathOwnerType = _pathOwnerType,
                m_PathElementType = _pathElementType,
                m_Lanes = _lanes,
                m_Marked = _marked,
            };
            _job = JobChunkExtensions.Schedule(job, _query, Dependency);
            Dependency = _job;
            _jobOut = true;
        }

        [BurstCompile]
        private struct MarkObsoleteJob : IJobChunk
        {
            public ComponentTypeHandle<PathOwner> m_PathOwnerType;
            [ReadOnly] public BufferTypeHandle<PathElement> m_PathElementType;
            [ReadOnly] public NativeParallelHashSet<Entity> m_Lanes;
            public NativeReference<int> m_Marked;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                NativeArray<PathOwner> owners = chunk.GetNativeArray(ref m_PathOwnerType);
                BufferAccessor<PathElement> paths = chunk.GetBufferAccessor(ref m_PathElementType);
                for (int i = 0; i < owners.Length; i++)
                {
                    PathOwner owner = owners[i];
                    if ((owner.m_State & (PathFlags.Pending | PathFlags.Scheduled | PathFlags.Obsolete)) != 0) continue;
                    DynamicBuffer<PathElement> path = paths[i];
                    for (int k = math.max(0, owner.m_ElementIndex); k < path.Length; k++)
                    {
                        if (!m_Lanes.Contains(path[k].m_Target)) continue;
                        owner.m_State |= PathFlags.Obsolete;
                        owners[i] = owner;
                        m_Marked.Value++;
                        break;
                    }
                }
            }
        }
    }
}
