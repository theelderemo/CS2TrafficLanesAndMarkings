using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Signals;
using CarLane = Game.Net.CarLane;
using PedestrianLane = Game.Net.PedestrianLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>One road at a junction with lights, as Manual and Timed Traffic Lights see it.</summary>
    public struct SignalApproach
    {
        public Entity edge;
        /// <summary>Unit direction in which the road leaves the junction.</summary>
        public float2 outward;
        /// <summary>Clockwise from north; approaches are listed in this order.</summary>
        public float angle;
        /// <summary>The ways through the junction from this road that have lanes with
        /// signals, and Pedestrian when a signalled crossing lies over it.</summary>
        public SignalMovements movements;
        /// <summary>Where this road's lanes enter the junction, and the middle of its
        /// crossing; zero when there is none.</summary>
        public float3 vehicleAnchor;
        public float3 crossingAnchor;
        /// <summary>Approach indices each movement leads to, as bits (Left, Ahead, Right, UTurn).</summary>
        public int targetsLeft, targetsAhead, targetsRight, targetsUTurn;

        public int TargetsOf(SignalMovements movement)
        {
            switch (movement)
            {
                case SignalMovements.Left: return targetsLeft;
                case SignalMovements.Ahead: return targetsAhead;
                case SignalMovements.Right: return targetsRight;
                case SignalMovements.UTurn: return targetsUTurn;
            }
            return 0;
        }
    }

    public enum TrafficLightPreset
    {
        /// <summary>Two steps, every light red.</summary>
        Empty,
        /// <summary>One step per road, all its directions at once.</summary>
        Split,
        /// <summary>Opposite roads together going ahead and turning to the kerb side, then
        /// their turns across the road as a protected step.</summary>
        Opposite,
    }

    public enum GroupResult
    {
        Ok,
        NotEligible,
        /// <summary>The junction already has a group of its own, or is in another one.</summary>
        OtherGroup,
        StepCount,
        Manual,
    }

    /// <summary>A copied program, by approach order, for Paste.</summary>
    public sealed class TrafficLightClipboard
    {
        public int approaches;
        public readonly List<TrafficLightStep> steps = new List<TrafficLightStep>();
        public readonly List<(byte step, int approach, SignalMovements green)> lights = new List<(byte, int, SignalMovements)>();
    }

    /// <summary>
    /// Reading and writing <see cref="TrafficLightProgram"/> and its buffers, on the main
    /// thread: for the two tools, the panel, the validation system and the toggle tool. The
    /// signals themselves are set by TrafficLightProgramSystem.
    ///
    /// Steps are the same at every junction of a group (count, order, names, times); an edit
    /// to them is made at every member. Lights are per junction. The timeline (step, phase,
    /// run flags) is the leader's.
    /// </summary>
    public static class TrafficLightProgramUtils
    {
        private static readonly ILog log = Mod.log;

        public const ushort kDefaultMin = 10;
        public const ushort kDefaultMax = 30;
        public const ushort kMaxSeconds = 600;

        // ---- Where programs can be ----

        /// <summary>A junction with the game's traffic lights that are not a level crossing
        /// or a moveable bridge: those keep the game's signals.</summary>
        public static bool CanHaveProgram(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node)) return false;
            if (em.HasComponent<Temp>(node) || em.HasComponent<Deleted>(node)) return false;
            if (!em.HasComponent<Game.Net.TrafficLights>(node) || !em.HasBuffer<SubLane>(node) || !em.HasBuffer<ConnectedEdge>(node)) return false;
            var flags = em.GetComponentData<Game.Net.TrafficLights>(node).m_Flags;
            return (flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge | TrafficLightFlags.IsSubNode)) == 0;
        }

        public static bool HasProgram(EntityManager em, Entity node)
            => node != Entity.Null && em.Exists(node) && em.HasComponent<TrafficLightProgram>(node);

        public static TrafficLightProgram Get(EntityManager em, Entity node) => em.GetComponentData<TrafficLightProgram>(node);

        /// <summary>The node whose timeline this one follows: itself unless it is a member of
        /// a group with a valid leader.</summary>
        public static Entity LeaderOf(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node)) return node;
            Entity leader = em.GetComponentData<TrafficLightProgram>(node).leader;
            if (leader == Entity.Null || leader == node || !HasProgram(em, leader)) return node;
            return em.GetComponentData<TrafficLightProgram>(leader).leader == Entity.Null ? leader : node;
        }

        /// <summary>Whether the program decides the junction's signals right now.</summary>
        public static bool IsActive(in TrafficLightProgram program)
            => program.kind == TrafficLightProgramKind.Manual
               || (program.flags & (TrafficLightProgramFlags.Running | TrafficLightProgramFlags.Test | TrafficLightProgramFlags.Hold)) != 0;

        // Created once per world: every EntityManager.CreateEntityQuery call makes a new query
        // that lives as long as the world.
        private static World s_queryWorld;
        private static EntityQuery s_query;

        private static EntityQuery ProgramQuery(EntityManager em)
        {
            if (s_queryWorld != em.World)
            {
                s_query = em.CreateEntityQuery(ComponentType.ReadOnly<TrafficLightProgram>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
                s_queryWorld = em.World;
            }
            return s_query;
        }

        /// <summary>Every junction that follows <paramref name="leader"/>'s timeline, the
        /// leader first.</summary>
        public static void CollectGroup(EntityManager em, Entity leader, List<Entity> members)
        {
            members.Clear();
            if (!HasProgram(em, leader)) return;
            members.Add(leader);
            using var nodes = ProgramQuery(em).ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] != leader && em.GetComponentData<TrafficLightProgram>(nodes[i]).leader == leader)
                    members.Add(nodes[i]);
            }
        }

        // ---- The junction's roads and lanes ----

        /// <summary>Lists the roads of a junction with lights, clockwise from north, with the
        /// ways through it that have signals. False when there is nothing to show.</summary>
        public static bool CollectApproaches(EntityManager em, Entity node, List<SignalApproach> approaches)
        {
            approaches.Clear();
            if (!CanHaveProgram(em, node)) return false;
            float3 nodePosition = em.GetComponentData<Node>(node).m_Position;
            var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || !em.HasComponent<Curve>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start != node && ends.m_End != node) continue;
                float2 outward = SignalGeometry.Outward(em.GetComponentData<Curve>(edge).m_Bezier, ends.m_Start == node);
                float angle = math.atan2(outward.x, outward.y);
                if (angle < 0f) angle += 2f * math.PI;
                approaches.Add(new SignalApproach { edge = edge, outward = outward, angle = angle });
            }
            approaches.Sort((a, b) => a.angle.CompareTo(b.angle));
            if (approaches.Count == 0) return false;

            var outwards = Outwards(approaches);
            var vehicleSum = new float3[approaches.Count];
            var vehicleCount = new int[approaches.Count];
            var crossingSum = new float3[approaches.Count];
            var crossingCount = new int[approaches.Count];
            var subLanes = em.GetBuffer<SubLane>(node, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!Classify(em, approaches, outwards, nodePosition, lane, out int a, out SignalMovements movement, out int target)) continue;
                var approach = approaches[a];
                approach.movements |= movement;
                Bezier4x3 curve = em.GetComponentData<Curve>(lane).m_Bezier;
                if (movement == SignalMovements.Pedestrian)
                {
                    crossingSum[a] += MathUtils.Position(curve, 0.5f);
                    crossingCount[a]++;
                }
                else
                {
                    vehicleSum[a] += curve.a;
                    vehicleCount[a]++;
                    if (target >= 0)
                    {
                        int bit = 1 << target;
                        switch (movement)
                        {
                            case SignalMovements.Left: approach.targetsLeft |= bit; break;
                            case SignalMovements.Ahead: approach.targetsAhead |= bit; break;
                            case SignalMovements.Right: approach.targetsRight |= bit; break;
                            case SignalMovements.UTurn: approach.targetsUTurn |= bit; break;
                        }
                    }
                }
                approaches[a] = approach;
            }
            bool any = false;
            for (int a = 0; a < approaches.Count; a++)
            {
                var approach = approaches[a];
                if (vehicleCount[a] > 0) approach.vehicleAnchor = vehicleSum[a] / vehicleCount[a];
                if (crossingCount[a] > 0) approach.crossingAnchor = crossingSum[a] / crossingCount[a];
                approaches[a] = approach;
                any |= approach.movements != SignalMovements.None;
            }
            return any;
        }

        private static FixedList128Bytes<float2> Outwards(List<SignalApproach> approaches)
        {
            var outwards = new FixedList128Bytes<float2>();
            for (int i = 0; i < approaches.Count && outwards.Length < outwards.Capacity; i++) outwards.Add(approaches[i].outward);
            return outwards;
        }

        private static int IndexOf(List<SignalApproach> approaches, int edgeIndex)
        {
            for (int i = 0; i < approaches.Count; i++)
            {
                if (approaches[i].edge.Index == edgeIndex) return i;
            }
            return -1;
        }

        /// <summary>The road and way through the junction a signalled lane belongs to, the
        /// same matching TrafficLightProgramSystem uses (SignalGeometry).</summary>
        private static bool Classify(EntityManager em, List<SignalApproach> approaches, in FixedList128Bytes<float2> outwards, float3 nodePosition,
            Entity lane, out int approach, out SignalMovements movement, out int target)
        {
            approach = -1;
            movement = SignalMovements.None;
            target = -1;
            if (!em.HasComponent<LaneSignal>(lane) || em.HasComponent<Deleted>(lane) || !em.HasComponent<Curve>(lane)) return false;
            Bezier4x3 curve = em.GetComponentData<Curve>(lane).m_Bezier;
            if (em.HasComponent<PedestrianLane>(lane))
            {
                approach = SignalGeometry.CrossingRoad(nodePosition, curve, outwards);
                movement = SignalMovements.Pedestrian;
                return approach >= 0;
            }
            if (!em.HasComponent<Lane>(lane)) return false;
            var path = em.GetComponentData<Lane>(lane);
            approach = IndexOf(approaches, path.m_StartNode.GetOwnerIndex());
            if (approach < 0) return false;
            target = IndexOf(approaches, path.m_EndNode.GetOwnerIndex());
            movement = em.HasComponent<CarLane>(lane)
                ? SignalGeometry.MovementOf(em.GetComponentData<CarLane>(lane).m_Flags)
                : SignalGeometry.MovementOf(curve);
            return true;
        }

        // ---- Lights ----

        public static SignalMovements GetGreen(EntityManager em, Entity node, byte step, Entity edge)
        {
            if (!em.HasBuffer<TrafficLightStepLight>(node)) return SignalMovements.None;
            var lights = em.GetBuffer<TrafficLightStepLight>(node, isReadOnly: true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].step == step && lights[i].edge == edge) return lights[i].green;
            }
            return SignalMovements.None;
        }

        private static void SetGreen(EntityManager em, Entity node, byte step, Entity edge, SignalMovements green)
        {
            var lights = em.GetBuffer<TrafficLightStepLight>(node);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].step != step || lights[i].edge != edge) continue;
                if (green == SignalMovements.None) lights.RemoveAt(i);
                else lights[i] = new TrafficLightStepLight { edge = edge, step = step, green = green };
                return;
            }
            if (green != SignalMovements.None) lights.Add(new TrafficLightStepLight { edge = edge, step = step, green = green });
        }

        /// <summary>Switches one light of one step. When that step is the one on show, the
        /// change goes through the game's amber and all-red like a step change.</summary>
        public static void ToggleLight(EntityManager em, Entity node, byte step, Entity edge, SignalMovements movement)
        {
            if (!HasProgram(em, node)) return;
            Entity leader = LeaderOf(em, node);
            var program = Get(em, leader);
            if (IsActive(program) && program.phase == TrafficLightPhase.Green && program.step == step)
            {
                SnapshotStep(em, leader, step);
                program.step = TrafficLightProgram.kSnapshotStep;
                program.nextStep = step;
                program.phase = TrafficLightPhase.Amber;
                program.frames = 0;
                em.SetComponentData(leader, program);
            }
            SignalMovements green = GetGreen(em, node, step, edge) ^ movement;
            SetGreen(em, node, step, edge, green);
            log.Debug($"traffic light program: node {node.Index} step {step} edge {edge.Index} now {green}");
        }

        /// <summary>Copies a step's lights to the snapshot step at every junction of the group.</summary>
        private static void SnapshotStep(EntityManager em, Entity leader, byte step)
        {
            var members = new List<Entity>();
            CollectGroup(em, leader, members);
            for (int m = 0; m < members.Count; m++)
            {
                var lights = em.GetBuffer<TrafficLightStepLight>(members[m]);
                for (int i = lights.Length - 1; i >= 0; i--)
                {
                    if (lights[i].step == TrafficLightProgram.kSnapshotStep) lights.RemoveAt(i);
                }
                int count = lights.Length;
                for (int i = 0; i < count; i++)
                {
                    var light = lights[i];
                    if (light.step != step) continue;
                    light.step = TrafficLightProgram.kSnapshotStep;
                    lights.Add(light);
                }
            }
        }

        /// <summary>Records what the junction's signals show now as the snapshot step, so a
        /// program that takes over leaves the game's green through amber.</summary>
        private static void SnapshotSignals(EntityManager em, Entity node)
        {
            var approaches = new List<SignalApproach>();
            if (!CollectApproaches(em, node, approaches)) return;
            var lights = em.GetBuffer<TrafficLightStepLight>(node);
            for (int i = lights.Length - 1; i >= 0; i--)
            {
                if (lights[i].step == TrafficLightProgram.kSnapshotStep) lights.RemoveAt(i);
            }
            var shown = ReadSignals(em, node, approaches);
            lights = em.GetBuffer<TrafficLightStepLight>(node);
            for (int a = 0; a < approaches.Count; a++)
            {
                if (shown[a] != SignalMovements.None)
                    lights.Add(new TrafficLightStepLight { edge = approaches[a].edge, step = TrafficLightProgram.kSnapshotStep, green = shown[a] });
            }
        }

        /// <summary>Per approach, the ways that have a green signal now.</summary>
        private static SignalMovements[] ReadSignals(EntityManager em, Entity node, List<SignalApproach> approaches)
        {
            var shown = new SignalMovements[approaches.Count];
            var outwards = Outwards(approaches);
            float3 nodePosition = em.GetComponentData<Node>(node).m_Position;
            var subLanes = em.GetBuffer<SubLane>(node, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!Classify(em, approaches, outwards, nodePosition, lane, out int a, out SignalMovements movement, out _)) continue;
                if (em.GetComponentData<LaneSignal>(lane).m_Signal == LaneSignalType.Go) shown[a] |= movement;
            }
            return shown;
        }

        /// <summary>Starts the change-over from what the junctions show now to
        /// <paramref name="target"/>, for a timeline that was not deciding the signals.</summary>
        private static void TakeOver(EntityManager em, Entity leader, ref TrafficLightProgram program, byte target)
        {
            var members = new List<Entity>();
            CollectGroup(em, leader, members);
            for (int i = 0; i < members.Count; i++) SnapshotSignals(em, members[i]);
            program.step = TrafficLightProgram.kSnapshotStep;
            program.nextStep = target;
            program.phase = TrafficLightPhase.Amber;
            program.frames = 0;
        }

        // ---- Creating and removing ----

        private static void AddProgram(EntityManager em, Entity node, TrafficLightProgram program, List<TrafficLightStep> steps, List<TrafficLightStepLight> lights)
        {
            var approaches = new List<SignalApproach>();
            CollectApproaches(em, node, approaches);
            program.approachCount = (byte)math.min(255, approaches.Count);
            if (em.HasComponent<TrafficLightProgram>(node)) em.SetComponentData(node, program);
            else em.AddComponentData(node, program);
            var stepBuffer = em.HasBuffer<TrafficLightStep>(node) ? em.GetBuffer<TrafficLightStep>(node) : em.AddBuffer<TrafficLightStep>(node);
            stepBuffer.Clear();
            for (int i = 0; i < steps.Count; i++) stepBuffer.Add(steps[i]);
            var lightBuffer = em.HasBuffer<TrafficLightStepLight>(node) ? em.GetBuffer<TrafficLightStepLight>(node) : em.AddBuffer<TrafficLightStepLight>(node);
            lightBuffer.Clear();
            for (int i = 0; i < lights.Count; i++) lightBuffer.Add(lights[i]);
        }

        /// <summary>Manual Traffic Lights: one step, starting from what the junction shows
        /// now, so taking control changes nothing until a light is clicked.</summary>
        public static bool CreateManual(EntityManager em, Entity node)
        {
            if (!CanHaveProgram(em, node) || HasProgram(em, node)) return false;
            var approaches = new List<SignalApproach>();
            if (!CollectApproaches(em, node, approaches)) return false;
            var shown = ReadSignals(em, node, approaches);
            var lights = new List<TrafficLightStepLight>();
            for (int a = 0; a < approaches.Count; a++)
            {
                if (shown[a] != SignalMovements.None)
                    lights.Add(new TrafficLightStepLight { edge = approaches[a].edge, step = 0, green = shown[a] });
            }
            var steps = new List<TrafficLightStep> { new TrafficLightStep { minSeconds = kDefaultMin, maxSeconds = kDefaultMax } };
            AddProgram(em, node, new TrafficLightProgram { kind = TrafficLightProgramKind.Manual }, steps, lights);
            log.Debug($"traffic light program: node {node.Index} manual control");
            return true;
        }

        /// <summary>Turns a manual setting into a timed program with that one step, stopped.</summary>
        public static bool ConvertToTimed(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node)) return false;
            var program = Get(em, node);
            if (program.kind != TrafficLightProgramKind.Manual) return false;
            program.kind = TrafficLightProgramKind.Timed;
            program.flags = TrafficLightProgramFlags.Hold;
            em.SetComponentData(node, program);
            return true;
        }

        /// <summary>Gives the junction a new timed program from a preset, stopped. Refused for
        /// a junction in a group.</summary>
        public static bool CreateTimed(EntityManager em, Entity node, TrafficLightPreset preset, bool leftHandTraffic)
        {
            if (!CanHaveProgram(em, node) || InGroup(em, node)) return false;
            var approaches = new List<SignalApproach>();
            if (!CollectApproaches(em, node, approaches)) return false;
            var steps = new List<TrafficLightStep>();
            var lights = new List<TrafficLightStepLight>();
            switch (preset)
            {
                case TrafficLightPreset.Split: BuildSplit(approaches, steps, lights); break;
                case TrafficLightPreset.Opposite: BuildOpposite(approaches, leftHandTraffic, steps, lights); break;
            }
            while (steps.Count < 2) steps.Add(new TrafficLightStep { minSeconds = kDefaultMin, maxSeconds = kDefaultMax });
            // Held on its first step while the timed tool has it; what was on show before,
            // the game's cycle or a manual setting, is left through amber.
            AddProgram(em, node, new TrafficLightProgram { kind = TrafficLightProgramKind.Timed, flags = TrafficLightProgramFlags.Hold }, steps, lights);
            var program = Get(em, node);
            TakeOver(em, node, ref program, 0);
            em.SetComponentData(node, program);
            log.Debug($"traffic light program: node {node.Index} timed from {preset}, {steps.Count} steps");
            return true;
        }

        /// <summary>Takes the junction's program away and gives it back to the game's cycle.
        /// A leader hands its group to the next member.</summary>
        public static bool Remove(EntityManager em, Entity node, string reason = null)
        {
            if (!HasProgram(em, node)) return false;
            LeaveGroup(em, node);
            em.RemoveComponent<TrafficLightProgram>(node);
            if (em.HasBuffer<TrafficLightStep>(node)) em.RemoveComponent<TrafficLightStep>(node);
            if (em.HasBuffer<TrafficLightStepLight>(node)) em.RemoveComponent<TrafficLightStepLight>(node);
            if (reason != null) log.Info($"traffic light program removed from node {node.Index}: {reason}");
            else log.Debug($"traffic light program: node {node.Index} back to the game's cycle");
            return true;
        }

        // ---- Run controls ----

        /// <summary>Running (saved) and Test (while the panel is open) let the timeline
        /// advance; Hold shows <paramref name="holdStep"/> and stands still.</summary>
        public static void SetRun(EntityManager em, Entity node, TrafficLightProgramFlags flag, bool on, byte holdStep = 0)
        {
            if (!HasProgram(em, node)) return;
            Entity leader = LeaderOf(em, node);
            var program = Get(em, leader);
            if (program.kind != TrafficLightProgramKind.Timed) return;
            bool wasActive = IsActive(program);
            program.flags = on ? program.flags | flag : program.flags & ~flag;
            if (flag == TrafficLightProgramFlags.Running && on) program.flags &= ~TrafficLightProgramFlags.Test;
            // A running timeline is not held on one step.
            if (flag != TrafficLightProgramFlags.Hold && on) program.flags &= ~TrafficLightProgramFlags.Hold;
            if (!wasActive && IsActive(program))
            {
                byte target = flag == TrafficLightProgramFlags.Hold ? holdStep : (program.step < StepCount(em, leader) ? program.step : (byte)0);
                TakeOver(em, leader, ref program, target);
            }
            em.SetComponentData(leader, program);
        }

        /// <summary>While the timed tool holds the junction, shows another step.</summary>
        public static void ShowStep(EntityManager em, Entity node, byte step)
        {
            if (!HasProgram(em, node)) return;
            Entity leader = LeaderOf(em, node);
            var program = Get(em, leader);
            if (program.kind != TrafficLightProgramKind.Timed) return;
            if ((program.flags & (TrafficLightProgramFlags.Running | TrafficLightProgramFlags.Test)) != 0) return;
            if ((program.flags & TrafficLightProgramFlags.Hold) == 0)
            {
                SetRun(em, node, TrafficLightProgramFlags.Hold, true, step);
                return;
            }
            if (program.phase == TrafficLightPhase.Green)
            {
                if (program.step == step) return;
                program.nextStep = step;
                program.phase = TrafficLightPhase.Amber;
                program.frames = 0;
            }
            else program.nextStep = step;
            em.SetComponentData(leader, program);
        }

        public static void Skip(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node)) return;
            Entity leader = LeaderOf(em, node);
            var program = Get(em, leader);
            if ((program.flags & (TrafficLightProgramFlags.Running | TrafficLightProgramFlags.Test)) == 0) return;
            program.flags |= TrafficLightProgramFlags.Skip;
            em.SetComponentData(leader, program);
        }

        /// <summary>Ends Test and Hold, which last only while the timed tool has the junction.</summary>
        public static void Release(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node)) return;
            Entity leader = LeaderOf(em, node);
            var program = Get(em, leader);
            program.flags &= ~(TrafficLightProgramFlags.Test | TrafficLightProgramFlags.Hold | TrafficLightProgramFlags.Skip);
            em.SetComponentData(leader, program);
        }

        // ---- Steps ----

        public static int StepCount(EntityManager em, Entity node)
            => em.HasBuffer<TrafficLightStep>(node) ? em.GetBuffer<TrafficLightStep>(node, isReadOnly: true).Length : 0;

        /// <summary>Inserts an all-red step after <paramref name="after"/> (-1: at the start),
        /// at every junction of the group. Returns the new step's index, or -1.</summary>
        public static int AddStep(EntityManager em, Entity node, int after, bool scramble = false)
        {
            if (!HasProgram(em, node)) return -1;
            Entity leader = LeaderOf(em, node);
            int count = StepCount(em, leader);
            if (count >= TrafficLightProgram.kMaxSteps) return -1;
            int index = math.clamp(after + 1, 0, count);
            var members = new List<Entity>();
            CollectGroup(em, leader, members);
            var approaches = new List<SignalApproach>();
            for (int m = 0; m < members.Count; m++)
            {
                Entity member = members[m];
                var steps = em.GetBuffer<TrafficLightStep>(member);
                steps.Insert(math.min(index, steps.Length), new TrafficLightStep
                {
                    minSeconds = scramble ? (ushort)10 : kDefaultMin,
                    maxSeconds = scramble ? (ushort)15 : kDefaultMax,
                });
                Renumber(em, member, s => s >= index ? s + 1 : s);
                if (!scramble || !CollectApproaches(em, member, approaches)) continue;
                for (int a = 0; a < approaches.Count; a++)
                {
                    if ((approaches[a].movements & SignalMovements.Pedestrian) != 0)
                        SetGreen(em, member, (byte)index, approaches[a].edge, SignalMovements.Pedestrian);
                }
            }
            ShiftTimeline(em, leader, s => s >= index ? s + 1 : s);
            return index;
        }

        /// <summary>Removes a step at every junction of the group; the last one stays. A
        /// timeline that decides the signals and stood on that step, or was changing to it,
        /// changes over to the next step.</summary>
        public static bool RemoveStep(EntityManager em, Entity node, int index)
        {
            if (!HasProgram(em, node)) return false;
            Entity leader = LeaderOf(em, node);
            int count = StepCount(em, leader);
            if (count <= 1 || index < 0 || index >= count) return false;
            var members = new List<Entity>();
            CollectGroup(em, leader, members);
            for (int m = 0; m < members.Count; m++)
            {
                var steps = em.GetBuffer<TrafficLightStep>(members[m]);
                if (index < steps.Length) steps.RemoveAt(index);
                var lights = em.GetBuffer<TrafficLightStepLight>(members[m]);
                for (int i = lights.Length - 1; i >= 0; i--)
                {
                    if (lights[i].step == index) lights.RemoveAt(i);
                }
                Renumber(em, members[m], s => s > index ? s - 1 : s);
            }
            var program = Get(em, leader);
            if (program.step == index || program.nextStep == index)
            {
                if (IsActive(program))
                {
                    // The step was on show, or a change-over led to it. The junctions leave
                    // what they show now through amber and all red, like any step change,
                    // for the step that came after it (its number after the removal).
                    TakeOver(em, leader, ref program, (byte)(index % (count - 1)));
                }
                else
                {
                    program.step = (byte)math.min(index, count - 2);
                    program.nextStep = program.step;
                    program.phase = TrafficLightPhase.Green;
                    program.frames = 0;
                }
                em.SetComponentData(leader, program);
            }
            ShiftTimeline(em, leader, s => s > index ? s - 1 : s);
            return true;
        }

        /// <summary>Swaps a step with its neighbour (<paramref name="direction"/> -1 or +1).</summary>
        public static bool MoveStep(EntityManager em, Entity node, int index, int direction)
        {
            if (!HasProgram(em, node)) return false;
            Entity leader = LeaderOf(em, node);
            int count = StepCount(em, leader);
            int other = index + direction;
            if (index < 0 || index >= count || other < 0 || other >= count) return false;
            var members = new List<Entity>();
            CollectGroup(em, leader, members);
            for (int m = 0; m < members.Count; m++)
            {
                var steps = em.GetBuffer<TrafficLightStep>(members[m]);
                if (index < steps.Length && other < steps.Length)
                {
                    var swap = steps[index];
                    steps[index] = steps[other];
                    steps[other] = swap;
                }
                Renumber(em, members[m], s => s == index ? other : (s == other ? index : s));
            }
            ShiftTimeline(em, leader, s => s == index ? other : (s == other ? index : s));
            return true;
        }

        public static void RenameStep(EntityManager em, Entity node, int index, string name)
        {
            var fixedName = new FixedString32Bytes();
            if (!string.IsNullOrEmpty(name))
            {
                // Cut by characters until it fits: FixedString32Bytes holds 29 bytes of UTF-8.
                string trimmed = name.Trim();
                while (trimmed.Length > 0 && System.Text.Encoding.UTF8.GetByteCount(trimmed) > FixedString32Bytes.UTF8MaxLengthInBytes)
                    trimmed = trimmed.Substring(0, trimmed.Length - 1);
                if (trimmed.Length > 0) fixedName = new FixedString32Bytes(trimmed);
            }
            EditSteps(em, node, index, (ref TrafficLightStep step) => step.name = fixedName);
        }

        public static void SetStepTimes(EntityManager em, Entity node, int index, int minSeconds, int maxSeconds)
        {
            ushort min = (ushort)math.clamp(minSeconds, 1, kMaxSeconds);
            ushort max = (ushort)math.clamp(maxSeconds, min, kMaxSeconds);
            EditSteps(em, node, index, (ref TrafficLightStep step) =>
            {
                step.minSeconds = min;
                step.maxSeconds = max;
            });
        }

        private delegate void StepEdit(ref TrafficLightStep step);

        private static void EditSteps(EntityManager em, Entity node, int index, StepEdit edit)
        {
            if (!HasProgram(em, node)) return;
            var members = new List<Entity>();
            CollectGroup(em, LeaderOf(em, node), members);
            for (int m = 0; m < members.Count; m++)
            {
                var steps = em.GetBuffer<TrafficLightStep>(members[m]);
                if (index < 0 || index >= steps.Length) continue;
                var step = steps[index];
                edit(ref step);
                steps[index] = step;
            }
        }

        private static void Renumber(EntityManager em, Entity node, System.Func<int, int> map)
        {
            var lights = em.GetBuffer<TrafficLightStepLight>(node);
            for (int i = 0; i < lights.Length; i++)
            {
                var light = lights[i];
                if (light.step == TrafficLightProgram.kSnapshotStep) continue;
                light.step = (byte)map(light.step);
                lights[i] = light;
            }
        }

        private static void ShiftTimeline(EntityManager em, Entity leader, System.Func<int, int> map)
        {
            var program = Get(em, leader);
            if (program.step != TrafficLightProgram.kSnapshotStep) program.step = (byte)map(program.step);
            if (program.nextStep != TrafficLightProgram.kSnapshotStep) program.nextStep = (byte)map(program.nextStep);
            em.SetComponentData(leader, program);
        }

        // ---- Groups ----

        public static bool InGroup(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node)) return false;
            if (LeaderOf(em, node) != node) return true;
            var members = new List<Entity>();
            CollectGroup(em, node, members);
            return members.Count > 1;
        }

        /// <summary>Adds <paramref name="node"/> to the group led by <paramref name="anyMember"/>'s
        /// leader. A junction without a program joins with the group's steps, every light
        /// red; one with a program must have a timed program of its own with as many steps.</summary>
        public static GroupResult AddToGroup(EntityManager em, Entity anyMember, Entity node)
        {
            if (!HasProgram(em, anyMember) || node == anyMember || !CanHaveProgram(em, node)) return GroupResult.NotEligible;
            Entity leader = LeaderOf(em, anyMember);
            var leaderProgram = Get(em, leader);
            if (leaderProgram.kind != TrafficLightProgramKind.Timed) return GroupResult.Manual;
            int count = StepCount(em, leader);
            if (HasProgram(em, node))
            {
                var own = Get(em, node);
                if (own.kind != TrafficLightProgramKind.Timed) return GroupResult.Manual;
                if (InGroup(em, node)) return GroupResult.OtherGroup;
                if (StepCount(em, node) != count) return GroupResult.StepCount;
                var steps = em.GetBuffer<TrafficLightStep>(node);
                var leaderSteps = em.GetBuffer<TrafficLightStep>(leader, isReadOnly: true);
                for (int i = 0; i < count; i++) steps[i] = leaderSteps[i];
            }
            else
            {
                var steps = new List<TrafficLightStep>();
                var leaderSteps = em.GetBuffer<TrafficLightStep>(leader, isReadOnly: true);
                for (int i = 0; i < leaderSteps.Length; i++) steps.Add(leaderSteps[i]);
                AddProgram(em, node, new TrafficLightProgram { kind = TrafficLightProgramKind.Timed }, steps, new List<TrafficLightStepLight>());
            }
            if (IsActive(leaderProgram)) SnapshotSignals(em, node);
            var program = Get(em, node);
            program.leader = leader;
            program.flags = TrafficLightProgramFlags.None;
            em.SetComponentData(node, program);
            log.Debug($"traffic light program: node {node.Index} joined the group of node {leader.Index}");
            return GroupResult.Ok;
        }

        /// <summary>Takes the junction out of its group; it keeps its program, stopped. A
        /// leader hands the group and its timeline to the next member.</summary>
        public static void LeaveGroup(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node)) return;
            var program = Get(em, node);
            if (program.leader != Entity.Null)
            {
                program.leader = Entity.Null;
                program.flags = TrafficLightProgramFlags.None;
                em.SetComponentData(node, program);
                return;
            }
            var members = new List<Entity>();
            CollectGroup(em, node, members);
            if (members.Count < 2) return;
            Entity heir = members[1];
            var heirProgram = Get(em, heir);
            heirProgram.leader = Entity.Null;
            heirProgram.flags = program.flags;
            heirProgram.step = program.step;
            heirProgram.nextStep = program.nextStep;
            heirProgram.phase = program.phase;
            heirProgram.frames = program.frames;
            em.SetComponentData(heir, heirProgram);
            for (int i = 2; i < members.Count; i++)
            {
                var member = Get(em, members[i]);
                member.leader = heir;
                em.SetComponentData(members[i], member);
            }
            program.flags = TrafficLightProgramFlags.None;
            em.SetComponentData(node, program);
            log.Debug($"traffic light program: node {heir.Index} now leads the group of node {node.Index}");
        }

        // ---- Copy, paste, rotate ----

        public static TrafficLightClipboard Copy(EntityManager em, Entity node)
        {
            if (!HasProgram(em, node) || Get(em, node).kind != TrafficLightProgramKind.Timed) return null;
            var approaches = new List<SignalApproach>();
            if (!CollectApproaches(em, node, approaches)) return null;
            var clipboard = new TrafficLightClipboard { approaches = approaches.Count };
            var steps = em.GetBuffer<TrafficLightStep>(node, isReadOnly: true);
            for (int i = 0; i < steps.Length; i++) clipboard.steps.Add(steps[i]);
            var lights = em.GetBuffer<TrafficLightStepLight>(node, isReadOnly: true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].step == TrafficLightProgram.kSnapshotStep) continue;
                int a = IndexOf(approaches, lights[i].edge.Index);
                if (a >= 0) clipboard.lights.Add((lights[i].step, a, lights[i].green));
            }
            return clipboard;
        }

        public static bool CanPaste(EntityManager em, Entity node, TrafficLightClipboard clipboard)
        {
            if (clipboard == null || !CanHaveProgram(em, node) || InGroup(em, node)) return false;
            var approaches = new List<SignalApproach>();
            return CollectApproaches(em, node, approaches) && approaches.Count == clipboard.approaches;
        }

        /// <summary>Replaces the junction's program with the copied one, road by road in the
        /// same clockwise order, stopped.</summary>
        public static bool Paste(EntityManager em, Entity node, TrafficLightClipboard clipboard)
        {
            if (!CanPaste(em, node, clipboard)) return false;
            var approaches = new List<SignalApproach>();
            CollectApproaches(em, node, approaches);
            var lights = new List<TrafficLightStepLight>();
            for (int i = 0; i < clipboard.lights.Count; i++)
            {
                var (step, a, green) = clipboard.lights[i];
                lights.Add(new TrafficLightStepLight { edge = approaches[a].edge, step = step, green = green & (approaches[a].movements | SignalMovements.Pedestrian) });
            }
            AddProgram(em, node, new TrafficLightProgram { kind = TrafficLightProgramKind.Timed, flags = TrafficLightProgramFlags.Hold }, clipboard.steps, lights);
            var program = Get(em, node);
            TakeOver(em, node, ref program, 0);
            em.SetComponentData(node, program);
            log.Debug($"traffic light program: pasted to node {node.Index}");
            return true;
        }

        /// <summary>Moves every road's lights to the next road clockwise
        /// (<paramref name="direction"/> +1) or anticlockwise (-1).</summary>
        public static bool Rotate(EntityManager em, Entity node, int direction)
        {
            if (!HasProgram(em, node)) return false;
            var approaches = new List<SignalApproach>();
            if (!CollectApproaches(em, node, approaches) || approaches.Count < 2) return false;
            int n = approaches.Count;
            var lights = em.GetBuffer<TrafficLightStepLight>(node);
            for (int i = 0; i < lights.Length; i++)
            {
                var light = lights[i];
                if (light.step == TrafficLightProgram.kSnapshotStep) continue;
                int a = IndexOf(approaches, light.edge.Index);
                if (a < 0) continue;
                light.edge = approaches[((a + direction) % n + n) % n].edge;
                lights[i] = light;
            }
            log.Debug($"traffic light program: node {node.Index} rotated {direction}");
            return true;
        }

        // ---- Presets ----

        // Crossings that no green movement of the step drives over, entering or leaving.
        // permissiveTurns: turns do not count, as in the game's own grouping, where a
        // crossing shares its green with turning traffic that gives way
        // (TrafficLightInitializationSystem.ProcessPedestrianLaneGroups).
        private static int FreeCrossings(List<SignalApproach> approaches, SignalMovements[] green, bool permissiveTurns)
        {
            int touched = 0;
            for (int a = 0; a < approaches.Count; a++)
            {
                for (int bit = 1; bit <= (int)SignalMovements.UTurn; bit <<= 1)
                {
                    var movement = (SignalMovements)bit;
                    if ((green[a] & movement) == 0) continue;
                    if (permissiveTurns && movement != SignalMovements.Ahead) continue;
                    touched |= (1 << a) | approaches[a].TargetsOf(movement);
                }
            }
            return ~touched;
        }

        private static void AddPresetStep(List<SignalApproach> approaches, SignalMovements[] green, bool permissiveTurns, ushort min, ushort max,
            List<TrafficLightStep> steps, List<TrafficLightStepLight> lights)
        {
            byte index = (byte)steps.Count;
            if (index >= TrafficLightProgram.kMaxSteps) return;
            int free = FreeCrossings(approaches, green, permissiveTurns);
            for (int a = 0; a < approaches.Count; a++)
            {
                var value = green[a] & approaches[a].movements;
                if ((free & (1 << a)) != 0) value |= approaches[a].movements & SignalMovements.Pedestrian;
                if (value != SignalMovements.None) lights.Add(new TrafficLightStepLight { edge = approaches[a].edge, step = index, green = value });
            }
            steps.Add(new TrafficLightStep { minSeconds = min, maxSeconds = max });
        }

        private static void BuildSplit(List<SignalApproach> approaches, List<TrafficLightStep> steps, List<TrafficLightStepLight> lights)
        {
            for (int a = 0; a < approaches.Count; a++)
            {
                if ((approaches[a].movements & SignalMovements.Vehicles) == 0) continue;
                var green = new SignalMovements[approaches.Count];
                green[a] = SignalMovements.Vehicles;
                AddPresetStep(approaches, green, false, kDefaultMin, kDefaultMax, steps, lights);
            }
        }

        private static void BuildOpposite(List<SignalApproach> approaches, bool leftHandTraffic, List<TrafficLightStep> steps, List<TrafficLightStepLight> lights)
        {
            SignalMovements near = leftHandTraffic ? SignalMovements.Left : SignalMovements.Right;
            SignalMovements far = (leftHandTraffic ? SignalMovements.Right : SignalMovements.Left) | SignalMovements.UTurn;
            int n = approaches.Count;
            var partner = new int[n];
            for (int i = 0; i < n; i++) partner[i] = -1;
            // Most opposite pairs first.
            while (true)
            {
                int bestA = -1, bestB = -1;
                float bestDot = -0.7f;
                for (int a = 0; a < n; a++)
                {
                    if (partner[a] >= 0 || (approaches[a].movements & SignalMovements.Vehicles) == 0) continue;
                    for (int b = a + 1; b < n; b++)
                    {
                        if (partner[b] >= 0 || (approaches[b].movements & SignalMovements.Vehicles) == 0) continue;
                        float dot = math.dot(approaches[a].outward, approaches[b].outward);
                        if (dot < bestDot)
                        {
                            bestDot = dot;
                            bestA = a;
                            bestB = b;
                        }
                    }
                }
                if (bestA < 0) break;
                partner[bestA] = bestB;
                partner[bestB] = bestA;
            }
            for (int a = 0; a < n; a++)
            {
                if ((approaches[a].movements & SignalMovements.Vehicles) == 0) continue;
                int b = partner[a];
                if (b >= 0 && b < a) continue;
                var green = new SignalMovements[n];
                if (b < 0)
                {
                    green[a] = SignalMovements.Vehicles;
                    AddPresetStep(approaches, green, false, kDefaultMin, 25, steps, lights);
                    continue;
                }
                green[a] = SignalMovements.Ahead | near;
                green[b] = SignalMovements.Ahead | near;
                AddPresetStep(approaches, green, true, kDefaultMin, kDefaultMax, steps, lights);
                if (((approaches[a].movements | approaches[b].movements) & far) == 0) continue;
                var turns = new SignalMovements[n];
                turns[a] = far | near;
                turns[b] = far | near;
                AddPresetStep(approaches, turns, false, 5, 15, steps, lights);
            }
        }
    }
}
