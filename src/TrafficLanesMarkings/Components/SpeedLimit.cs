using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>
    /// A speed limit the player set on a road or track; a buffer of these sits on the edge.
    /// One entry with <see cref="lane"/> = <see cref="kWholeRoad"/> covers every lane; an entry
    /// for a single lane wins over it. CustomLaneSystem.Connectors.cs (TlmSpeed) gives the
    /// value to the lanes as the game's own default speed, from which the game also works out
    /// district modifiers, path costs and the speed signs.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct SpeedLimit : IBufferElementData, ISerializable
    {
        public const int kWholeRoad = -1;

        /// <summary>No limit: vehicles run at their own top speed. The value the game uses
        /// for its "unlimited highway speed" city policy (400 km/h).</summary>
        public const float kUnlimited = 111.111115f;

        /// <summary>NetCompositionLane.m_Index, or <see cref="kWholeRoad"/>.</summary>
        public int lane;
        /// <summary>Metres per second.</summary>
        public float speed;
        /// <summary>LaneConnectorUtils.Signature of the edge when a single lane's limit was
        /// set; 0 on a whole-road entry, which does not depend on the lane layout.</summary>
        public uint signature;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(lane);
            writer.Write(speed);
            writer.Write(signature);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out lane);
            reader.Read(out speed);
            reader.Read(out signature);
        }
    }
}
