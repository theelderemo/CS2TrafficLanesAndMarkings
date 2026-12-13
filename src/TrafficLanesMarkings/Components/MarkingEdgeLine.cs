using Colossal.Serialization.Entities;
using Unity.Entities;
using TrafficLanesMarkings.Systems.Emission;

namespace TrafficLanesMarkings.Components
{
    /// <summary>What happens to one of the game's lines along a road. Saved as a byte in
    /// <see cref="MarkingEdgeLine.mode"/>; append only. An unknown value leaves the line as the
    /// game paints it.</summary>
    public enum MarkingEdgeLineMode : byte
    {
        Hidden = 1,
        // Painted with MarkingEdgeLine.style instead of the game's marking.
        Restyled = 2,
    }

    /// <summary>
    /// The player's setting for one of the game's lines along a road, in a buffer on the edge,
    /// one entry per line that is not left as the game paints it. Read by
    /// <see cref="CustomSecondaryLaneSystem"/>.
    ///
    /// A line is a lane boundary of the edge's composition, named by its lateral position:
    /// metres from the composition's centre, positive towards the edge's right side (the
    /// EdgeGeometry m_Right kerb). <see cref="signature"/> is the lane layout the position
    /// belongs to (LaneConnectorUtils.Signature); entries of another layout are dropped.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct MarkingEdgeLine : IBufferElementData, ISerializable
    {
        public float lateralM;
        public MarkingEdgeLineMode mode;
        // A MarkingStyle value, used when mode is Restyled.
        public int style;
        public uint signature;

        /// <summary>Two boundaries closer than this are the same line, in metres. Lanes are at
        /// least a metre wide.</summary>
        public const float kMatchM = 0.25f;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(lateralM);
            writer.Write((byte)mode);
            writer.Write(style);
            writer.Write(signature);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out lateralM);
            reader.Read(out byte value);
            mode = (MarkingEdgeLineMode)value;
            reader.Read(out style);
            reader.Read(out signature);
        }
    }

    /// <summary>
    /// On a road that carries lines or fills drawn with the marking editor (the edge owns them,
    /// as a node owns a junction's): the lane layout they were drawn on
    /// (LaneConnectorUtils.Signature). Their dots are numbered by that layout, so they are
    /// dropped when it changes (SegmentRuleSystem).
    /// </summary>
    public struct MarkingRoadSettings : IComponentData, ISerializable
    {
        public uint signature;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(signature);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out signature);
        }
    }
}
