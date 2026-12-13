using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using CarLane = Game.Net.CarLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Turn on red (<see cref="JunctionRuleFlags.TurnOnRed"/>). The game's TrafficLightSystem
    /// gives every junction lane outside the running phase the signal Stop. For the turning
    /// lanes of an approach with the rule, this system turns that Stop into Yield, the signal
    /// the game itself shows for a moment before a phase starts: vehicles then go when the
    /// lanes they cross or join are free (CarLaneSpeedIterator treats Yield as "give way").
    ///
    /// Runs after TrafficLightSystem in the same phase, so vehicles, which read the signal in
    /// the next frame, never see the Stop. Idle unless a junction with lights has the rule,
    /// and while the Junction Restrictions feature is switched off for the city.
    ///
    /// The two turn-on-red policies make the rule the default: every junction with lights is
    /// then walked, and an approach follows the policy unless the player said otherwise there
    /// (TurnOnRedNear / TurnOnRedFar allow, NoTurnOnRedNear / NoTurnOnRedFar ban). The far
    /// side by policy only from a one-way road into a one-way road, which is what the tool
    /// offers the rule for.
    /// </summary>
    public partial class TurnOnRedSystem : GameSystemBase
    {
        private CityConfigurationSystem _cityConfigurationSystem;
        private EntityQuery _query;
        private EntityQuery _lightsQuery;
        private BufferTypeHandle<JunctionRule> _ruleType;
        private BufferTypeHandle<SubLane> _subLaneType;
        private ComponentTypeHandle<TrafficLights> _trafficLightsType;
        private ComponentLookup<Lane> _laneData;
        private ComponentLookup<CarLane> _carLaneData;
        private ComponentLookup<LaneSignal> _laneSignalData;

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _query = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<JunctionRule>(),
                    ComponentType.ReadOnly<TrafficLights>(),
                    ComponentType.ReadOnly<SubLane>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _lightsQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TrafficLights>(), ComponentType.ReadOnly<SubLane>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            // Created here, not in OnUpdate: the system's job dependencies are worked out from
            // the types it has asked for before the update starts, and this job writes
            // LaneSignal, which the game's own jobs read and write.
            _ruleType = GetBufferTypeHandle<JunctionRule>(isReadOnly: true);
            _subLaneType = GetBufferTypeHandle<SubLane>(isReadOnly: true);
            _trafficLightsType = GetComponentTypeHandle<TrafficLights>(isReadOnly: true);
            _laneData = GetComponentLookup<Lane>(isReadOnly: true);
            _carLaneData = GetComponentLookup<CarLane>(isReadOnly: true);
            _laneSignalData = GetComponentLookup<LaneSignal>(isReadOnly: false);
            RequireForUpdate(_lightsQuery);
        }

        protected override void OnUpdate()
        {
            if (!CitySettingsSystem.IsOn(Feature.JunctionRestrictions)) return;
            bool policyNear = CitySettingsSystem.IsSet(PolicyId.TurnOnRedNear);
            bool policyFar = CitySettingsSystem.IsSet(PolicyId.TurnOnRedFar);
            // Without a policy only the junctions that carry a rule are walked, as before.
            EntityQuery query = policyNear || policyFar ? _lightsQuery : _query;
            if (query.IsEmptyIgnoreFilter) return;
            _ruleType.Update(this);
            _subLaneType.Update(this);
            _trafficLightsType.Update(this);
            _laneData.Update(this);
            _carLaneData.Update(this);
            _laneSignalData.Update(this);
            var job = new TurnOnRedJob
            {
                m_RuleType = _ruleType,
                m_SubLaneType = _subLaneType,
                m_TrafficLightsType = _trafficLightsType,
                m_LaneData = _laneData,
                m_CarLaneData = _carLaneData,
                m_LaneSignalData = _laneSignalData,
                m_LeftHandTraffic = _cityConfigurationSystem.leftHandTraffic,
                m_PolicyNear = policyNear,
                m_PolicyFar = policyFar,
            };
            Dependency = JobChunkExtensions.Schedule(job, query, Dependency);
        }

        [BurstCompile]
        private struct TurnOnRedJob : IJobChunk
        {
            [ReadOnly] public BufferTypeHandle<JunctionRule> m_RuleType;
            [ReadOnly] public BufferTypeHandle<SubLane> m_SubLaneType;
            [ReadOnly] public ComponentTypeHandle<TrafficLights> m_TrafficLightsType;
            [ReadOnly] public ComponentLookup<Lane> m_LaneData;
            [ReadOnly] public ComponentLookup<CarLane> m_CarLaneData;
            public ComponentLookup<LaneSignal> m_LaneSignalData;
            public bool m_LeftHandTraffic;
            public bool m_PolicyNear;
            public bool m_PolicyFar;

            // A plain loop: the generic Contains of the collections is not safe in Burst here.
            private static bool Has(ref FixedList128Bytes<int> list, int value)
            {
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i] == value) return true;
                }
                return false;
            }

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                BufferAccessor<JunctionRule> ruleAccessor = chunk.GetBufferAccessor(ref m_RuleType);
                BufferAccessor<SubLane> laneAccessor = chunk.GetBufferAccessor(ref m_SubLaneType);
                NativeArray<TrafficLights> lights = chunk.GetNativeArray(ref m_TrafficLightsType);
                CarLaneFlags rightTurn = CarLaneFlags.TurnRight | CarLaneFlags.GentleTurnRight;
                CarLaneFlags leftTurn = CarLaneFlags.TurnLeft | CarLaneFlags.GentleTurnLeft;
                CarLaneFlags nearTurn = m_LeftHandTraffic ? leftTurn : rightTurn;
                CarLaneFlags farTurn = m_LeftHandTraffic ? rightTurn : leftTurn;

                for (int i = 0; i < chunk.Count; i++)
                {
                    // Barriers and bridges: the signal there is a physical stop.
                    if ((lights[i].m_Flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge)) != 0) continue;

                    // Nodes without the buffer are only here while a policy is on.
                    bool hasRules = ruleAccessor.Length != 0;
                    DynamicBuffer<JunctionRule> rules = hasRules ? ruleAccessor[i] : default;
                    bool any = m_PolicyNear || m_PolicyFar;
                    for (int r = 0; hasRules && r < rules.Length; r++) any |= (rules[r].flags & JunctionRuleFlags.TurnOnRed) != 0;
                    if (!any) continue;

                    DynamicBuffer<SubLane> lanes = laneAccessor[i];
                    // For the far-side policy: the roads that bring car traffic into the
                    // junction and the roads that take it out, by edge index. A road in only
                    // one of the two lists is one-way here.
                    FixedList128Bytes<int> roadsIn = default;
                    FixedList128Bytes<int> roadsOut = default;
                    if (m_PolicyFar)
                    {
                        for (int l = 0; l < lanes.Length; l++)
                        {
                            Entity lane = lanes[l].m_SubLane;
                            if (!m_CarLaneData.HasComponent(lane)) continue;
                            Lane laneData = m_LaneData[lane];
                            int from = laneData.m_StartNode.GetOwnerIndex();
                            int to = laneData.m_EndNode.GetOwnerIndex();
                            if (!Has(ref roadsIn, from) && roadsIn.Length < roadsIn.Capacity) roadsIn.Add(from);
                            if (!Has(ref roadsOut, to) && roadsOut.Length < roadsOut.Capacity) roadsOut.Add(to);
                        }
                    }
                    for (int l = 0; l < lanes.Length; l++)
                    {
                        Entity lane = lanes[l].m_SubLane;
                        if (!m_LaneSignalData.TryGetComponent(lane, out LaneSignal signal) || signal.m_Signal != LaneSignalType.Stop) continue;
                        if (!m_CarLaneData.TryGetComponent(lane, out CarLane carLane)) continue;
                        bool near = (carLane.m_Flags & nearTurn) != 0;
                        bool far = (carLane.m_Flags & farTurn) != 0;
                        if (!near && !far) continue;

                        // A junction lane starts at a path node owned by the road it comes from
                        // and ends at one owned by the road it leads to.
                        Lane path = m_LaneData[lane];
                        int sourceEdge = path.m_StartNode.GetOwnerIndex();
                        JunctionRuleFlags flags = JunctionRuleFlags.None;
                        for (int r = 0; hasRules && r < rules.Length; r++)
                        {
                            if (rules[r].edge.Index != sourceEdge) continue;
                            flags = rules[r].flags;
                            break;
                        }
                        bool allowed = false;
                        if (near)
                        {
                            allowed = (flags & JunctionRuleFlags.TurnOnRedNear) != 0
                                || (m_PolicyNear && (flags & JunctionRuleFlags.NoTurnOnRedNear) == 0);
                        }
                        else if ((flags & JunctionRuleFlags.TurnOnRedFar) != 0)
                        {
                            allowed = true;
                        }
                        else if (m_PolicyFar && (flags & JunctionRuleFlags.NoTurnOnRedFar) == 0)
                        {
                            allowed = !Has(ref roadsOut, sourceEdge) && !Has(ref roadsIn, path.m_EndNode.GetOwnerIndex());
                        }
                        if (allowed)
                        {
                            signal.m_Signal = LaneSignalType.Yield;
                            m_LaneSignalData[lane] = signal;
                        }
                    }
                }
            }
        }
    }
}
