using System;
using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>Saved in <see cref="LaneArrow.directions"/>; append only.</summary>
    [Flags]
    public enum ArrowDirection : byte
    {
        None = 0,
        Left = 1,
        Forward = 2,
        Right = 4,
    }

    /// <summary>
    /// The directions the player allows from one incoming lane of a junction; a buffer of these
    /// sits on the junction's node. Unlike a <see cref="LaneConnector"/> it names no target lane:
    /// CustomLaneSystem.Connectors.cs works out the lanes each time the junction is built, so a
    /// change to another road of the junction does not invalidate it. A lane that also has
    /// connectors follows the connectors.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LaneArrow : IBufferElementData, ISerializable
    {
        public Entity edge;
        public byte lane;
        public ArrowDirection directions;
        /// <summary>LaneConnectorUtils.Signature of <see cref="edge"/> when the arrows were set.</summary>
        public uint signature;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(edge);
            writer.Write(lane);
            writer.Write((byte)directions);
            writer.Write(signature);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out edge);
            reader.Read(out lane);
            reader.Read(out byte value);
            directions = (ArrowDirection)value;
            reader.Read(out signature);
        }
    }
}
