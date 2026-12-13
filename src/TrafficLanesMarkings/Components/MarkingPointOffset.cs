using Colossal.Serialization.Entities;
using Unity.Entities;
using TrafficLanesMarkings.Geometry;

namespace TrafficLanesMarkings.Components
{
    /// <summary>
    /// Sideways offset of one anchor dot, one entry per moved dot, in a buffer on the node.
    /// The dot keeps its identity (edge + gap index, see <see cref="MarkingEndpointExtractor"/>);
    /// the extractor moves its position along the road's cross-section by
    /// <see cref="offsetM"/> (positive towards the edge's right kerb), so every line and fill
    /// anchored on it follows. Dots without an entry sit where they always did.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct MarkingPointOffset : IBufferElementData, ISerializable
    {
        public Entity edge;
        public int gapIndex;
        public float offsetM;

        /// <summary>Largest offset the panel and the scroll wheel allow, in metres either way.</summary>
        public const float kMaxOffsetM = 5f;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(edge);
            writer.Write(gapIndex);
            writer.Write(offsetM);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out edge);
            reader.Read(out gapIndex);
            reader.Read(out offsetM);
        }
    }
}
