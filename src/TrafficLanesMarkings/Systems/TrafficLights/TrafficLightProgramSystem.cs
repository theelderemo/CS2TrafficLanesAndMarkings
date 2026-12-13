using Colossal.Mathematics;
using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.City;
using CarLane = Game.Net.CarLane;
using PedestrianLane = Game.Net.PedestrianLane;
using SubLane = Game.Net.SubLane;
using SubObject = Game.Objects.SubObject;
using Transform = Game.Objects.Transform;
using TrafficLight = Game.Objects.TrafficLight;
using GameTrafficLights = Game.Net.TrafficLights;
using NetTrafficLightState = Game.Net.TrafficLightState;

namespace TrafficLanesMarkings.Systems.Signals
{
    /// <summary>
    /// Sets the signals of every junction whose <see cref="TrafficLightProgram"/> is in
    /// charge (a manual setting, or a timed program that is running, being tested or held by
    /// the timed tool), in place of what the game's TrafficLightSystem decided. No game
    /// system is replaced:
    ///
    ///   - Registered with UpdateAfter&lt;this, TrafficLightSystem&gt; in GameSimulation and
    ///     with the same update interval (4), so it inherits the game system's frame offset
    ///     and runs on exactly the frames it runs, right after it (UpdateSystem.cs:404-420,
    ///     440-487). Every reader of a signal comes earlier in the phase: CarNavigationSystem,
    ///     TrainNavigationSystem, HumanNavigationSystem, ResidentAISystem
    ///     (SystemOrder.cs:321-363, TrafficLightSystem at 544). They read in the next frame and
    ///     only ever see what this system wrote. The job writes LaneSignal and TrafficLight, so
    ///     the job system orders it after the game's job and before any later reader.
    ///   - The game's TrafficLights component (its own cycle state) is not touched, so the
    ///     game's cycle carries on underneath and takes the junction back on its next step
    ///     (at most 64 frames later) when the program stops or goes.
    ///   - The change from one step to the next is the game's own: Ending (amber), Changing
    ///     (all red), Beginning (Yield before green), computed by the game's static
    ///     TrafficLightSystem.UpdateLaneSignal and UpdateTrafficLightState with two virtual
    ///     signal groups: 1 = green in the step being left, 2 = green in the step coming.
    ///     Those functions look at the previous signal, which the game's own update may
    ///     just have changed, so the signal is worked out from the start of the step each
    ///     time (Ongoing, then each change-over state up to the current one) and never read.
    ///     Durations are the game's, in frames: a junction is stepped every 64 frames and
    ///     holds Ending for 2 steps, Changing and Beginning for 1 (TrafficLightSystem.cs:268-333).
    ///   - Traffic light props: each vehicle lane and crossing is given to the prop the game
    ///     gave it (SecondaryObjectSystem.cs:2075-2120 and 2318-2367: the nearest prop facing
    ///     the lane's traffic, kept to props whose game group mask contains the lane's), and
    ///     the prop's state is computed from the program the same way.
    ///   - TurnOnRedSystem runs later in the frame (end of the phase) and still turns this
    ///     system's Stop into Yield where turn on red applies.
    ///
    /// Adaptive timing: after its minimum time a running step ends when more vehicles wait on
    /// red than flow on green. Counted from the game's LaneObject buffers (the vehicles on a
    /// lane): on each road lane leading into the junction, the vehicles within
    /// <see cref="kQueueDistanceM"/> of it, as waiting when none of the junction lanes it
    /// feeds shows Go or Yield and as flowing otherwise, plus the vehicles inside the
    /// junction on lanes that show Go. A group adds up its junctions.
    ///
    /// Simulation time: frames counted by this system, which only runs while the simulation
    /// runs (SimulationSystem.cs:221-286: 60 frames a second at normal speed, none paused).
    /// Idle in a city without programs (RequireForUpdate) and while the Timed Traffic Lights
    /// feature is switched off.
    /// </summary>
    public partial class TrafficLightProgramSystem : GameSystemBase
    {
        public const int kFramesPerUpdate = 4;
        public const int kFramesPerSecond = 60;
        public const int kAmberFrames = 128;
        public const int kAllRedFrames = 64;
        public const int kStartingFrames = 64;
        public const int kMeasureFrames = 16;
        public const float kQueueDistanceM = 60f;

        private EntityQuery _query;
        private CityConfigurationSystem _cityConfigurationSystem;
        private ComponentLookup<TrafficLightProgram> _programs;
        private BufferLookup<TrafficLightStep> _steps;
        private BufferLookup<TrafficLightStepLight> _lights;
        private ComponentLookup<GameTrafficLights> _trafficLights;
        private ComponentLookup<Node> _nodeData;
        private ComponentLookup<Edge> _edgeData;
        private ComponentLookup<Curve> _curveData;
        private ComponentLookup<Lane> _laneData;
        private ComponentLookup<CarLane> _carLaneData;
        private ComponentLookup<MasterLane> _masterLaneData;
        private ComponentLookup<PedestrianLane> _pedestrianLaneData;
        private ComponentLookup<EdgeLane> _edgeLaneData;
        private ComponentLookup<Transform> _transformData;
        private BufferLookup<SubLane> _subLanes;
        private BufferLookup<SubObject> _subObjects;
        private BufferLookup<ConnectedEdge> _connectedEdges;
        private BufferLookup<LaneObject> _laneObjects;
        private ComponentLookup<LaneSignal> _laneSignals;
        private ComponentLookup<TrafficLight> _trafficLightObjects;

        public override int GetUpdateInterval(SystemUpdatePhase phase) => kFramesPerUpdate;

        protected override void OnCreate()
        {
            base.OnCreate();
            _cityConfigurationSystem = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _query = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<TrafficLightProgram>(),
                    ComponentType.ReadOnly<GameTrafficLights>(),
                    ComponentType.ReadOnly<SubLane>(),
                },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Destroyed>() },
            });
            // Created here, not in OnUpdate: the job dependencies are worked out from the
            // types asked for before the update starts.
            _programs = GetComponentLookup<TrafficLightProgram>(isReadOnly: false);
            _steps = GetBufferLookup<TrafficLightStep>(isReadOnly: true);
            _lights = GetBufferLookup<TrafficLightStepLight>(isReadOnly: true);
            _trafficLights = GetComponentLookup<GameTrafficLights>(isReadOnly: true);
            _nodeData = GetComponentLookup<Node>(isReadOnly: true);
            _edgeData = GetComponentLookup<Edge>(isReadOnly: true);
            _curveData = GetComponentLookup<Curve>(isReadOnly: true);
            _laneData = GetComponentLookup<Lane>(isReadOnly: true);
            _carLaneData = GetComponentLookup<CarLane>(isReadOnly: true);
            _masterLaneData = GetComponentLookup<MasterLane>(isReadOnly: true);
            _pedestrianLaneData = GetComponentLookup<PedestrianLane>(isReadOnly: true);
            _edgeLaneData = GetComponentLookup<EdgeLane>(isReadOnly: true);
            _transformData = GetComponentLookup<Transform>(isReadOnly: true);
            _subLanes = GetBufferLookup<SubLane>(isReadOnly: true);
            _subObjects = GetBufferLookup<SubObject>(isReadOnly: true);
            _connectedEdges = GetBufferLookup<ConnectedEdge>(isReadOnly: true);
            _laneObjects = GetBufferLookup<LaneObject>(isReadOnly: true);
            _laneSignals = GetComponentLookup<LaneSignal>(isReadOnly: false);
            _trafficLightObjects = GetComponentLookup<TrafficLight>(isReadOnly: false);
            RequireForUpdate(_query);
        }

        protected override void OnUpdate()
        {
            if (!CitySettingsSystem.IsOn(Feature.TimedTrafficLights)) return;
            _programs.Update(this);
            _steps.Update(this);
            _lights.Update(this);
            _trafficLights.Update(this);
            _nodeData.Update(this);
            _edgeData.Update(this);
            _curveData.Update(this);
            _laneData.Update(this);
            _carLaneData.Update(this);
            _masterLaneData.Update(this);
            _pedestrianLaneData.Update(this);
            _edgeLaneData.Update(this);
            _transformData.Update(this);
            _subLanes.Update(this);
            _subObjects.Update(this);
            _connectedEdges.Update(this);
            _laneObjects.Update(this);
            _laneSignals.Update(this);
            _trafficLightObjects.Update(this);

            NativeList<Entity> nodes = _query.ToEntityListAsync(Allocator.TempJob, out JobHandle listJob);
            var job = new ProgramJob
            {
                m_Nodes = nodes,
                m_Programs = _programs,
                m_Steps = _steps,
                m_Lights = _lights,
                m_TrafficLights = _trafficLights,
                m_NodeData = _nodeData,
                m_EdgeData = _edgeData,
                m_CurveData = _curveData,
                m_LaneData = _laneData,
                m_CarLaneData = _carLaneData,
                m_MasterLaneData = _masterLaneData,
                m_PedestrianLaneData = _pedestrianLaneData,
                m_EdgeLaneData = _edgeLaneData,
                m_TransformData = _transformData,
                m_SubLanes = _subLanes,
                m_SubObjects = _subObjects,
                m_ConnectedEdges = _connectedEdges,
                m_LaneObjects = _laneObjects,
                m_LaneSignals = _laneSignals,
                m_TrafficLightObjects = _trafficLightObjects,
                m_LeftHandTraffic = _cityConfigurationSystem.leftHandTraffic,
            };
            Dependency = job.Schedule(JobHandle.CombineDependencies(Dependency, listJob));
            nodes.Dispose(Dependency);
        }

        private struct Prop
        {
            public Entity entity;
            public float3 position;
            public float2 forward;
            public ushort gameVehicleMask;
            public ushort gamePedestrianMask;
            public int vehicleMask;
            public int pedestrianMask;
        }

        [BurstCompile]
        private struct ProgramJob : IJob
        {
            [ReadOnly] public NativeList<Entity> m_Nodes;
            public ComponentLookup<TrafficLightProgram> m_Programs;
            [ReadOnly] public BufferLookup<TrafficLightStep> m_Steps;
            [ReadOnly] public BufferLookup<TrafficLightStepLight> m_Lights;
            [ReadOnly] public ComponentLookup<GameTrafficLights> m_TrafficLights;
            [ReadOnly] public ComponentLookup<Node> m_NodeData;
            [ReadOnly] public ComponentLookup<Edge> m_EdgeData;
            [ReadOnly] public ComponentLookup<Curve> m_CurveData;
            [ReadOnly] public ComponentLookup<Lane> m_LaneData;
            [ReadOnly] public ComponentLookup<CarLane> m_CarLaneData;
            [ReadOnly] public ComponentLookup<MasterLane> m_MasterLaneData;
            [ReadOnly] public ComponentLookup<PedestrianLane> m_PedestrianLaneData;
            [ReadOnly] public ComponentLookup<EdgeLane> m_EdgeLaneData;
            [ReadOnly] public ComponentLookup<Transform> m_TransformData;
            [ReadOnly] public BufferLookup<SubLane> m_SubLanes;
            [ReadOnly] public BufferLookup<SubObject> m_SubObjects;
            [ReadOnly] public BufferLookup<ConnectedEdge> m_ConnectedEdges;
            [ReadOnly] public BufferLookup<LaneObject> m_LaneObjects;
            public ComponentLookup<LaneSignal> m_LaneSignals;
            public ComponentLookup<TrafficLight> m_TrafficLightObjects;
            public bool m_LeftHandTraffic;

            public void Execute()
            {
                // 1. Measure the junctions of running timelines (every kMeasureFrames), then
                // move each timeline on once, at its leader.
                var totals = new NativeHashMap<Entity, float2>(m_Nodes.Length, Allocator.Temp);
                for (int i = 0; i < m_Nodes.Length; i++)
                {
                    Entity node = m_Nodes[i];
                    if (!Usable(node)) continue;
                    Entity leader = LeaderOf(node);
                    if (!WantsMeasure(leader)) continue;
                    float2 measure = Measure(node);
                    totals.TryGetValue(leader, out float2 sum);
                    totals[leader] = sum + measure;
                }
                var advanced = new NativeHashSet<Entity>(m_Nodes.Length, Allocator.Temp);
                for (int i = 0; i < m_Nodes.Length; i++)
                {
                    Entity node = m_Nodes[i];
                    if (!Usable(node)) continue;
                    Entity leader = LeaderOf(node);
                    if (advanced.Add(leader)) Advance(leader, ref totals);
                }
                // 2. Set the signals.
                for (int i = 0; i < m_Nodes.Length; i++)
                {
                    Entity node = m_Nodes[i];
                    if (Usable(node)) Apply(node);
                }
                totals.Dispose();
                advanced.Dispose();
            }

            // Level crossings and bridges keep the game's signals whatever is stored.
            private bool Usable(Entity node)
            {
                if (!m_TrafficLights.TryGetComponent(node, out GameTrafficLights lights)) return false;
                return (lights.m_Flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge | TrafficLightFlags.IsSubNode)) == 0;
            }

            private Entity LeaderOf(Entity node)
            {
                Entity leader = m_Programs[node].leader;
                if (leader == Entity.Null || leader == node || !m_Programs.TryGetComponent(leader, out TrafficLightProgram program)) return node;
                return program.leader == Entity.Null && program.kind == TrafficLightProgramKind.Timed ? leader : node;
            }

            private static bool IsActive(in TrafficLightProgram program)
                => program.kind == TrafficLightProgramKind.Manual
                   || (program.flags & (TrafficLightProgramFlags.Running | TrafficLightProgramFlags.Test | TrafficLightProgramFlags.Hold)) != 0;

            private static bool Runs(in TrafficLightProgram program)
                => program.kind == TrafficLightProgramKind.Timed
                   && (program.flags & TrafficLightProgramFlags.Hold) == 0
                   && (program.flags & (TrafficLightProgramFlags.Running | TrafficLightProgramFlags.Test)) != 0;

            // Through the whole green, for the panel; only past the minimum does it decide.
            private bool WantsMeasure(Entity leader)
            {
                var program = m_Programs[leader];
                if (!Runs(program) || program.phase != TrafficLightPhase.Green) return false;
                return (program.frames + kFramesPerUpdate) % kMeasureFrames == 0;
            }

            private void Advance(Entity leader, ref NativeHashMap<Entity, float2> totals)
            {
                var program = m_Programs[leader];
                if (!IsActive(program)) return;
                int count = m_Steps.TryGetBuffer(leader, out var steps) ? steps.Length : 0;
                if (program.frames < (1 << 30)) program.frames += kFramesPerUpdate;
                switch (program.phase)
                {
                    case TrafficLightPhase.Green:
                    {
                        bool skip = (program.flags & TrafficLightProgramFlags.Skip) != 0;
                        program.flags &= ~TrafficLightProgramFlags.Skip;
                        if (!Runs(program) || count < 1) break;
                        if (program.step >= count)
                        {
                            Change(ref program, 0);
                            break;
                        }
                        if (count < 2) break;
                        var step = steps[program.step];
                        int min = step.minSeconds * kFramesPerSecond;
                        int max = math.max(min, step.maxSeconds * kFramesPerSecond);
                        bool end = skip || program.frames >= max;
                        if (totals.TryGetValue(leader, out float2 measure))
                        {
                            program.wait = measure.x;
                            program.flow = measure.y;
                            end |= program.frames >= min && measure.x > measure.y;
                        }
                        if (end) Change(ref program, (byte)((program.step + 1) % count));
                        break;
                    }
                    case TrafficLightPhase.Amber:
                        if (program.frames >= kAmberFrames) Next(ref program, TrafficLightPhase.AllRed);
                        break;
                    case TrafficLightPhase.AllRed:
                        if (program.frames >= kAllRedFrames) Next(ref program, TrafficLightPhase.Starting);
                        break;
                    case TrafficLightPhase.Starting:
                        if (program.frames >= kStartingFrames)
                        {
                            Next(ref program, TrafficLightPhase.Green);
                            program.step = program.nextStep;
                            program.wait = 0f;
                            program.flow = 0f;
                        }
                        break;
                }
                m_Programs[leader] = program;
            }

            private static void Change(ref TrafficLightProgram program, byte next)
            {
                program.nextStep = next;
                Next(ref program, TrafficLightPhase.Amber);
            }

            private static void Next(ref TrafficLightProgram program, TrafficLightPhase phase)
            {
                program.phase = phase;
                program.frames = 0;
            }

            /// <summary>x: vehicles waiting on red, y: vehicles flowing on green.</summary>
            private float2 Measure(Entity node)
            {
                float wait = 0f, flow = 0f;
                var nodeLanes = m_SubLanes[node];
                for (int i = 0; i < nodeLanes.Length; i++)
                {
                    Entity lane = nodeLanes[i].m_SubLane;
                    if (!m_CarLaneData.HasComponent(lane) || m_MasterLaneData.HasComponent(lane)) continue;
                    if (!m_LaneSignals.TryGetComponent(lane, out LaneSignal signal) || signal.m_Signal != LaneSignalType.Go) continue;
                    if (m_LaneObjects.TryGetBuffer(lane, out var inside)) flow += inside.Length;
                }
                if (!m_ConnectedEdges.TryGetBuffer(node, out var edges)) return new float2(wait, flow);
                for (int e = 0; e < edges.Length; e++)
                {
                    Entity edge = edges[e].m_Edge;
                    if (!m_EdgeData.TryGetComponent(edge, out Edge ends) || (ends.m_Start != node && ends.m_End != node)) continue;
                    if (!m_SubLanes.TryGetBuffer(edge, out var edgeLanes)) continue;
                    // A lane flows into the junction where its own end touches the node
                    // (LaneConnectorUtils.AddEdgeLaneEnds reads EdgeLane the same way).
                    float delta = ends.m_End == node ? 1f : 0f;
                    for (int l = 0; l < edgeLanes.Length; l++)
                    {
                        Entity lane = edgeLanes[l].m_SubLane;
                        if (!m_CarLaneData.HasComponent(lane) || m_MasterLaneData.HasComponent(lane)) continue;
                        if (!m_EdgeLaneData.TryGetComponent(lane, out EdgeLane edgeLane) || edgeLane.m_EdgeDelta.y != delta) continue;
                        if (!m_LaneObjects.TryGetBuffer(lane, out var objects) || objects.Length == 0) continue;
                        float length = m_CurveData[lane].m_Length;
                        int count = 0;
                        for (int o = 0; o < objects.Length; o++)
                        {
                            if ((1f - objects[o].m_CurvePosition.x) * length <= kQueueDistanceM) count++;
                        }
                        if (count == 0) continue;
                        if (FeedsGreen(nodeLanes, m_LaneData[lane].m_EndNode)) flow += count;
                        else wait += count;
                    }
                }
                return new float2(wait, flow);
            }

            private bool FeedsGreen(DynamicBuffer<SubLane> nodeLanes, Game.Pathfind.PathNode roadEnd)
            {
                for (int i = 0; i < nodeLanes.Length; i++)
                {
                    Entity lane = nodeLanes[i].m_SubLane;
                    if (!m_LaneSignals.TryGetComponent(lane, out LaneSignal signal)) continue;
                    if (signal.m_Signal != LaneSignalType.Go && signal.m_Signal != LaneSignalType.Yield) continue;
                    if (m_LaneData.TryGetComponent(lane, out Lane path) && path.m_StartNode.EqualsIgnoreCurvePos(roadEnd)) return true;
                }
                return false;
            }

            private void Apply(Entity node)
            {
                var program = m_Programs[node];
                Entity leader = LeaderOf(node);
                var timeline = leader == node ? program : m_Programs[leader];
                if (leader != node && (program.step != timeline.step || program.nextStep != timeline.nextStep
                    || program.phase != timeline.phase || program.frames != timeline.frames
                    || ((program.flags ^ timeline.flags) & TrafficLightProgramFlags.Running) != 0))
                {
                    // A member keeps a copy of the timeline, so that whichever member takes
                    // over a group whose leader went carries on where it stood.
                    program.flags = (program.flags & ~TrafficLightProgramFlags.Running) | (timeline.flags & TrafficLightProgramFlags.Running);
                    program.step = timeline.step;
                    program.nextStep = timeline.nextStep;
                    program.phase = timeline.phase;
                    program.frames = timeline.frames;
                    program.wait = timeline.wait;
                    program.flow = timeline.flow;
                    m_Programs[node] = program;
                }
                if (!IsActive(timeline)) return;
                byte current = timeline.step;
                byte next = timeline.phase == TrafficLightPhase.Green ? timeline.step : timeline.nextStep;

                // The junction's roads and what is green for each in the two steps.
                float3 nodePosition = m_NodeData[node].m_Position;
                var edgeIndex = new FixedList128Bytes<int>();
                var outward = new FixedList128Bytes<float2>();
                if (m_ConnectedEdges.TryGetBuffer(node, out var edges))
                {
                    for (int e = 0; e < edges.Length && outward.Length < outward.Capacity; e++)
                    {
                        Entity edge = edges[e].m_Edge;
                        if (!m_EdgeData.TryGetComponent(edge, out Edge ends) || (ends.m_Start != node && ends.m_End != node)) continue;
                        if (!m_CurveData.TryGetComponent(edge, out Curve curve)) continue;
                        edgeIndex.Add(edge.Index);
                        outward.Add(SignalGeometry.Outward(curve.m_Bezier, ends.m_Start == node));
                    }
                }
                var greenNow = new FixedList64Bytes<byte>();
                var greenNext = new FixedList64Bytes<byte>();
                for (int a = 0; a < outward.Length; a++)
                {
                    greenNow.Add(0);
                    greenNext.Add(0);
                }
                if (m_Lights.TryGetBuffer(node, out var lights))
                {
                    for (int i = 0; i < lights.Length; i++)
                    {
                        int a = IndexOf(edgeIndex, lights[i].edge.Index);
                        if (a < 0) continue;
                        if (lights[i].step == current) greenNow[a] |= (byte)lights[i].green;
                        if (lights[i].step == next) greenNext[a] |= (byte)lights[i].green;
                    }
                }

                var props = new NativeList<Prop>(8, Allocator.Temp);
                CollectProps(node, props);

                var subLanes = m_SubLanes[node];
                for (int i = 0; i < subLanes.Length; i++)
                {
                    Entity lane = subLanes[i].m_SubLane;
                    if (!m_LaneSignals.TryGetComponent(lane, out LaneSignal signal) || !m_CurveData.TryGetComponent(lane, out Curve curve)) continue;
                    int a;
                    SignalMovements movement;
                    bool crossing = m_PedestrianLaneData.TryGetComponent(lane, out PedestrianLane pedestrian);
                    bool car = m_CarLaneData.TryGetComponent(lane, out CarLane carLane);
                    if (crossing)
                    {
                        a = SignalGeometry.CrossingRoad(nodePosition, curve.m_Bezier, outward);
                        movement = SignalMovements.Pedestrian;
                    }
                    else
                    {
                        a = m_LaneData.TryGetComponent(lane, out Lane path) ? IndexOf(edgeIndex, path.m_StartNode.GetOwnerIndex()) : -1;
                        movement = car ? SignalGeometry.MovementOf(carLane.m_Flags) : SignalGeometry.MovementOf(curve.m_Bezier);
                    }
                    bool now = a >= 0 && (greenNow[a] & (byte)movement) != 0;
                    bool coming = a >= 0 && (greenNext[a] & (byte)movement) != 0;
                    int mask = (now ? 1 : 0) | (coming ? 2 : 0);

                    LaneSignal computed = signal;
                    computed.m_GroupMask = (ushort)mask;
                    Chain(ref computed, timeline.phase);
                    if (computed.m_Signal != signal.m_Signal || signal.m_Blocker != Entity.Null)
                    {
                        signal.m_Signal = computed.m_Signal;
                        // The game names the vehicle holding the green here; with a program
                        // there is none.
                        signal.m_Blocker = Entity.Null;
                        m_LaneSignals[lane] = signal;
                    }

                    if (props.Length == 0 || mask == 0) continue;
                    if (car && !m_MasterLaneData.HasComponent(lane)) GiveVehicleLane(props, curve.m_Bezier, signal.m_GroupMask, mask);
                    else if (crossing && (pedestrian.m_Flags & PedestrianLaneFlags.Crosswalk) != 0) GiveCrossing(props, curve.m_Bezier, signal.m_GroupMask, mask);
                }

                for (int p = 0; p < props.Length; p++)
                {
                    var prop = props[p];
                    TrafficLight light = m_TrafficLightObjects[prop.entity];
                    TrafficLight computed = light;
                    computed.m_GroupMask0 = (ushort)prop.vehicleMask;
                    computed.m_GroupMask1 = (ushort)prop.pedestrianMask;
                    ChainProp(ref computed, timeline.phase);
                    if (computed.m_State != light.m_State)
                    {
                        light.m_State = computed.m_State;
                        m_TrafficLightObjects[prop.entity] = light;
                    }
                }
                props.Dispose();
            }

            private static int IndexOf(in FixedList128Bytes<int> list, int value)
            {
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i] == value) return i;
                }
                return -1;
            }

            private static GameTrafficLights Virtual(NetTrafficLightState state)
                => new GameTrafficLights { m_State = state, m_CurrentSignalGroup = 1, m_NextSignalGroup = 2 };

            /// <summary>The signal at this point of the step, from the start of it.</summary>
            private static void Chain(ref LaneSignal signal, TrafficLightPhase phase)
            {
                TrafficLightSystem.UpdateLaneSignal(Virtual(NetTrafficLightState.Ongoing), ref signal);
                if (phase == TrafficLightPhase.Green) return;
                TrafficLightSystem.UpdateLaneSignal(Virtual(NetTrafficLightState.Ending), ref signal);
                if (phase == TrafficLightPhase.Amber) return;
                TrafficLightSystem.UpdateLaneSignal(Virtual(NetTrafficLightState.Changing), ref signal);
                if (phase == TrafficLightPhase.AllRed) return;
                TrafficLightSystem.UpdateLaneSignal(Virtual(NetTrafficLightState.Beginning), ref signal);
            }

            private static void ChainProp(ref TrafficLight light, TrafficLightPhase phase)
            {
                TrafficLightSystem.UpdateTrafficLightState(Virtual(NetTrafficLightState.Ongoing), ref light);
                if (phase == TrafficLightPhase.Green) return;
                TrafficLightSystem.UpdateTrafficLightState(Virtual(NetTrafficLightState.Ending), ref light);
                if (phase == TrafficLightPhase.Amber) return;
                TrafficLightSystem.UpdateTrafficLightState(Virtual(NetTrafficLightState.Changing), ref light);
                if (phase == TrafficLightPhase.AllRed) return;
                TrafficLightSystem.UpdateTrafficLightState(Virtual(NetTrafficLightState.Beginning), ref light);
            }

            private void CollectProps(Entity node, NativeList<Prop> props)
            {
                if (!m_SubObjects.TryGetBuffer(node, out var objects)) return;
                for (int i = 0; i < objects.Length; i++)
                {
                    Entity entity = objects[i].m_SubObject;
                    if (!m_TrafficLightObjects.TryGetComponent(entity, out TrafficLight light)) continue;
                    if (!m_TransformData.TryGetComponent(entity, out Transform transform)) continue;
                    props.Add(new Prop
                    {
                        entity = entity,
                        position = transform.m_Position,
                        forward = math.normalizesafe(math.forward(transform.m_Rotation).xz),
                        gameVehicleMask = light.m_GroupMask0,
                        gamePedestrianMask = light.m_GroupMask1,
                    });
                }
            }

            // SecondaryObjectSystem.cs:2075-2120: the nearest sign facing the lane's
            // traffic, measured from 1.25 m to the driving side of the lane's start.
            private void GiveVehicleLane(NativeList<Prop> props, Bezier4x3 curve, ushort gameMask, int mask)
            {
                float2 direction = math.normalizesafe(MathUtils.StartTangent(curve).xz);
                float3 from = curve.a;
                from.xz += MathUtils.Right(direction) * math.select(1.25f, -1.25f, m_LeftHandTraffic);
                int best = -1;
                float bestDistance = float.MaxValue;
                for (int p = 0; p < props.Length; p++)
                {
                    if ((props[p].gameVehicleMask & gameMask) == 0) continue;
                    if (math.dot(direction, props[p].forward) >= -0.70710677f) continue;
                    float distance = math.distance(from, props[p].position);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = p;
                    }
                }
                if (best < 0) return;
                var prop = props[best];
                prop.vehicleMask |= mask;
                props[best] = prop;
            }

            // SecondaryObjectSystem.cs:2318-2367: each end of a crossing goes to the sign
            // nearest to it, weighted by how much the sign faces along the crossing.
            private void GiveCrossing(NativeList<Prop> props, Bezier4x3 curve, ushort gameMask, int mask)
            {
                float2 startDirection = math.normalizesafe(MathUtils.StartTangent(curve).xz);
                float2 endDirection = math.normalizesafe(MathUtils.EndTangent(curve).xz);
                int bestStart = -1, bestEnd = -1;
                float startScore = float.MaxValue, endScore = float.MaxValue;
                for (int p = 0; p < props.Length; p++)
                {
                    if ((props[p].gamePedestrianMask & gameMask) == 0) continue;
                    float scoreA = (1f + math.distance(curve.a, props[p].position)) * (1f + math.abs(math.dot(startDirection, props[p].forward)));
                    float scoreD = (1f + math.distance(curve.d, props[p].position)) * (1f + math.abs(math.dot(endDirection, props[p].forward)));
                    if (scoreA < startScore)
                    {
                        startScore = scoreA;
                        bestStart = p;
                    }
                    if (scoreD < endScore)
                    {
                        endScore = scoreD;
                        bestEnd = p;
                    }
                }
                if (bestStart >= 0)
                {
                    var prop = props[bestStart];
                    prop.pedestrianMask |= mask;
                    props[bestStart] = prop;
                }
                if (bestEnd >= 0)
                {
                    var prop = props[bestEnd];
                    prop.pedestrianMask |= mask;
                    props[bestEnd] = prop;
                }
            }
        }
    }
}
