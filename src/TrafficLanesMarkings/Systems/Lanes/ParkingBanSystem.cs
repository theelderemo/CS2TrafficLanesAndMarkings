using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Parking Restrictions (<see cref="ParkingBan"/>). The game's ParkingLaneDataSystem works
    /// out every changed parking lane's free space, fee and flags, and clears and re-decides
    /// <see cref="ParkingLaneFlags.ParkingDisabled"/> as it goes (it sets it for the spaces of
    /// a switched-off parking building). This system runs right after it and sets the flag on
    /// the lanes of a banned road side, before LanesModifiedSystem hands the lanes to
    /// path-finding. With the flag set the game plans no parking there, and a driver already
    /// heading for such a space looks for another (VehicleUtils.ValidateParkingSpace).
    ///
    /// Stands aside while the Parking Restrictions feature is switched off for the city:
    /// the game's own flag then stands, and the bans stay stored.
    ///
    /// Mod.cs registers it with UpdateAfter&lt;ParkingBanSystem, ParkingLaneDataSystem&gt;.
    /// </summary>
    public partial class ParkingBanSystem : GameSystemBase
    {
        private EntityQuery _laneQuery;
        private EntityQuery _banQuery;
        private ComponentTypeHandle<ParkingLane> _parkingLaneType;
        private ComponentTypeHandle<Owner> _ownerType;
        private ComponentLookup<ParkingBan> _bans;

        protected override void OnCreate()
        {
            base.OnCreate();
            // The same lanes ParkingLaneDataSystem has just recalculated.
            _laneQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadWrite<ParkingLane>(), ComponentType.ReadOnly<Owner>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            }, new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<PathfindUpdated>(), ComponentType.ReadWrite<ParkingLane>(), ComponentType.ReadOnly<Owner>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _banQuery = GetEntityQuery(ComponentType.ReadOnly<ParkingBan>());
            _parkingLaneType = GetComponentTypeHandle<ParkingLane>();
            _ownerType = GetComponentTypeHandle<Owner>(isReadOnly: true);
            _bans = GetComponentLookup<ParkingBan>(isReadOnly: true);
            RequireForUpdate(_laneQuery);
            RequireForUpdate(_banQuery);
        }

        protected override void OnUpdate()
        {
            if (!CitySettingsSystem.IsOn(Feature.ParkingRestrictions)) return;
            _parkingLaneType.Update(this);
            _ownerType.Update(this);
            _bans.Update(this);
            Dependency = new ApplyJob
            {
                m_ParkingLaneType = _parkingLaneType,
                m_OwnerType = _ownerType,
                m_Bans = _bans,
            }.Schedule(_laneQuery, Dependency);
        }

        /// <summary>The side of its edge a parking lane lies on.</summary>
        public static RoadSides SideOf(ParkingLaneFlags flags)
            => (flags & ParkingLaneFlags.RightSide) != 0 ? RoadSides.Right : RoadSides.Left;

        [BurstCompile]
        private struct ApplyJob : IJobChunk
        {
            public ComponentTypeHandle<ParkingLane> m_ParkingLaneType;
            [ReadOnly] public ComponentTypeHandle<Owner> m_OwnerType;
            [ReadOnly] public ComponentLookup<ParkingBan> m_Bans;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var lanes = chunk.GetNativeArray(ref m_ParkingLaneType);
                var owners = chunk.GetNativeArray(ref m_OwnerType);
                for (int i = 0; i < lanes.Length; i++)
                {
                    if (!m_Bans.TryGetComponent(owners[i].m_Owner, out var ban)) continue;
                    var lane = lanes[i];
                    if ((ban.sides & SideOf(lane.m_Flags)) == 0) continue;
                    lane.m_Flags |= ParkingLaneFlags.ParkingDisabled;
                    lanes[i] = lane;
                }
            }
        }
    }
}
