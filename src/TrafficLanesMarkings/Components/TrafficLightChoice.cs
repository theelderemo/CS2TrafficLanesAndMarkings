using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>Saved in <see cref="TrafficLightChoice.kind"/>; append only.</summary>
    public enum TrafficLightChoiceKind : byte
    {
        None = 0,
        /// <summary>The player removed the lights with the Toggle Traffic Lights tool.</summary>
        PlayerOff = 1,
        /// <summary>The "automatically add traffic lights" policy is off and took away lights
        /// the game gave this junction by itself.</summary>
        PolicyOff = 2,
        /// <summary>The player added the lights with the tool; the policy leaves them.</summary>
        PlayerOn = 3,
    }

    /// <summary>
    /// Who decided about a junction's traffic lights, on its node. The lights themselves are
    /// the game's road-upgrade flags (Upgraded on the node), but the game deletes a flag that
    /// repeats what it would do anyway, so a "no lights" is forgotten on a junction that has
    /// none by default and the lights come back when a road there is upgraded later.
    /// TrafficLightChoiceSystem writes the flag again from this record whenever the junction
    /// is rebuilt. A node without the component is left to the game and the flags, as before.
    /// </summary>
    public struct TrafficLightChoice : IComponentData, ISerializable
    {
        public TrafficLightChoiceKind kind;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write((byte)kind);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out byte value);
            kind = (TrafficLightChoiceKind)value;
        }
    }
}
