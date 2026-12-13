using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>Saved in <see cref="PrioritySign.sign"/>; append only.</summary>
    public enum PrioritySignType : byte
    {
        None = 0,
        Priority = 1,
        Yield = 2,
        Stop = 3,
    }

    /// <summary>
    /// The sign the player put on one road where it enters a junction; a buffer of these sits on
    /// the junction's node. Applied by CustomLaneSystem.Connectors.cs (TlmYield) as the lane
    /// flags the game itself uses for right of way: RightOfWay, Yield, Stop. A road without an
    /// entry keeps what the game decides. Ignored while the junction has traffic lights.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct PrioritySign : IBufferElementData, ISerializable
    {
        public Entity edge;
        public PrioritySignType sign;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(edge);
            writer.Write((byte)sign);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out edge);
            reader.Read(out byte value);
            sign = (PrioritySignType)value;
        }
    }
}
