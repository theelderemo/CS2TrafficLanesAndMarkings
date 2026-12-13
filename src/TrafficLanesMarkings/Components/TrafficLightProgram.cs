using System;
using Colossal.Serialization.Entities;
using Unity.Collections;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>Saved in <see cref="TrafficLightProgram.kind"/>; append only.</summary>
    public enum TrafficLightProgramKind : byte
    {
        /// <summary>Manual Traffic Lights: one step that never advances.</summary>
        Manual = 0,
        /// <summary>Timed Traffic Lights: steps that follow each other.</summary>
        Timed = 1,
    }

    /// <summary>Only <see cref="Running"/> is saved; the others last while a tool is open
    /// and are dropped on load.</summary>
    [Flags]
    public enum TrafficLightProgramFlags : byte
    {
        None = 0,
        Running = 1,
        /// <summary>Runs like Running while the Timed Traffic Lights panel is open.</summary>
        Test = 2,
        /// <summary>The timed tool shows the step being edited and does not advance.</summary>
        Hold = 4,
        /// <summary>End the current step now.</summary>
        Skip = 8,

        Saved = Running,
    }

    /// <summary>Where a program's timeline stands. Saved; append only. The three after
    /// Green are the game's own change-over (TrafficLightSystem: Ending, Changing,
    /// Beginning), reused by TrafficLightProgramSystem.</summary>
    public enum TrafficLightPhase : byte
    {
        Green = 0,
        /// <summary>Lights leaving green show amber.</summary>
        Amber = 1,
        /// <summary>Every light that does not stay green is red.</summary>
        AllRed = 2,
        /// <summary>Lights about to turn green let vehicles in when the way is clear.</summary>
        Starting = 3,
    }

    /// <summary>The ways through a junction from one road, as a bit set. Saved; append only.</summary>
    [Flags]
    public enum SignalMovements : byte
    {
        None = 0,
        Left = 1,
        Ahead = 2,
        Right = 4,
        UTurn = 8,
        /// <summary>The pedestrian crossing over this road.</summary>
        Pedestrian = 16,

        Vehicles = Left | Ahead | Right | UTurn,
        All = Vehicles | Pedestrian,
    }

    /// <summary>
    /// A junction's own signal program, on its node: Manual or Timed Traffic Lights.
    /// TrafficLightProgramSystem sets the junction's lane signals from it in place of the
    /// game's cycle. The steps are <see cref="TrafficLightStep"/>, the lights of each step
    /// <see cref="TrafficLightStepLight"/>, both on the same node. A node without the
    /// component runs the game's cycle.
    ///
    /// Groups: a member's <see cref="leader"/> is the node whose timeline it follows; the
    /// leader's is Entity.Null. The game writes and remaps entity references in a mod's
    /// saved components like its own (as for <see cref="JunctionRule.edge"/>).
    /// </summary>
    public struct TrafficLightProgram : IComponentData, ISerializable
    {
        /// <summary>The step whose lights are recorded at the moment a shown light is
        /// switched, so the change goes through amber like a step change.</summary>
        public const byte kSnapshotStep = 255;
        /// <summary>Steps a program can have.</summary>
        public const int kMaxSteps = 16;

        public TrafficLightProgramKind kind;
        public TrafficLightProgramFlags flags;
        public Entity leader;
        /// <summary>The step that is green, or the one being left during a change-over.</summary>
        public byte step;
        /// <summary>The step a change-over leads to.</summary>
        public byte nextStep;
        public TrafficLightPhase phase;
        /// <summary>Simulation frames spent in the current phase.</summary>
        public int frames;
        /// <summary>Roads the junction had when its lights were last checked, to tell the
        /// log that one was added.</summary>
        public byte approachCount;

        // Not saved: the last measurement of the adaptive timing (TrafficLightProgramSystem),
        // in vehicles, for the panel.
        public float wait;
        public float flow;

        private const int kVersion = 1;

        public readonly bool Has(TrafficLightProgramFlags flag) => (flags & flag) != 0;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write((byte)kind);
            writer.Write((byte)(flags & TrafficLightProgramFlags.Saved));
            writer.Write(leader);
            writer.Write(step);
            writer.Write(nextStep);
            writer.Write((byte)phase);
            writer.Write(frames);
            writer.Write(approachCount);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out byte kindValue);
            reader.Read(out byte flagValue);
            reader.Read(out leader);
            reader.Read(out step);
            reader.Read(out nextStep);
            reader.Read(out byte phaseValue);
            reader.Read(out frames);
            reader.Read(out approachCount);
            kind = (TrafficLightProgramKind)kindValue;
            flags = (TrafficLightProgramFlags)flagValue & TrafficLightProgramFlags.Saved;
            phase = phaseValue <= (byte)TrafficLightPhase.Starting ? (TrafficLightPhase)phaseValue : TrafficLightPhase.Green;
        }
    }

    /// <summary>One step of a <see cref="TrafficLightProgram"/>, in order. The times are
    /// simulation seconds; a timed step ends after its maximum, or after its minimum when
    /// more traffic waits on red than flows on green. A group's members hold the same
    /// steps.</summary>
    [InternalBufferCapacity(0)]
    public struct TrafficLightStep : IBufferElementData, ISerializable
    {
        public ushort minSeconds;
        public ushort maxSeconds;
        /// <summary>The player's name for the step; empty for "Step n".</summary>
        public FixedString32Bytes name;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(minSeconds);
            writer.Write(maxSeconds);
            int length = name.Length;
            writer.Write((byte)length);
            for (int i = 0; i < length; i++) writer.Write(name[i]);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out minSeconds);
            reader.Read(out maxSeconds);
            reader.Read(out byte length);
            name = default;
            for (int i = 0; i < length; i++)
            {
                reader.Read(out byte value);
                if (name.Length < FixedString32Bytes.UTF8MaxLengthInBytes)
                {
                    name.Length++;
                    name[name.Length - 1] = value;
                }
            }
        }
    }

    /// <summary>The lights that are green in one step for one road at the junction. A road
    /// without an entry for a step is red in that step. Stored against the road, never
    /// against lanes: the lanes are matched to it each time the signals are set, so a
    /// rebuild of the junction's lanes loses nothing.</summary>
    [InternalBufferCapacity(0)]
    public struct TrafficLightStepLight : IBufferElementData, ISerializable
    {
        public Entity edge;
        public byte step;
        public SignalMovements green;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(edge);
            writer.Write(step);
            writer.Write((byte)green);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out edge);
            reader.Read(out step);
            reader.Read(out byte value);
            green = (SignalMovements)value & SignalMovements.All;
        }
    }
}
