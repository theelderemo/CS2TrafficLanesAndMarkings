using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>
    /// One lane connection the player drew with the Lane Connectors tool: vehicles in
    /// <c>sourceLane</c> of <c>sourceEdge</c> may drive through the junction into
    /// <c>targetLane</c> of <c>targetEdge</c>. A buffer of these sits on the junction's node.
    ///
    /// A source lane that has at least one entry connects only to its entries; a lane with none
    /// keeps the connections the game gives it. CustomLaneSystem.Connectors.cs applies them.
    ///
    /// Lanes are named the way the game's own LaneSystem names them (its ConnectionKey): the
    /// edge and the lane's index in that edge's composition (<c>NetCompositionLane.m_Index</c>).
    /// That index means something else once the road's lane layout changes, so each end also
    /// stores a fingerprint of the layout it was drawn on (<c>LaneConnectorUtils.Signature</c>);
    /// LaneConnectorValidationSystem drops entries whose edge is gone or changed.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LaneConnector : IBufferElementData, ISerializable
    {
        public Entity sourceEdge;
        public Entity targetEdge;
        public byte sourceLane;
        public byte targetLane;
        public uint sourceSignature;
        public uint targetSignature;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(sourceEdge);
            writer.Write(targetEdge);
            writer.Write(sourceLane);
            writer.Write(targetLane);
            writer.Write(sourceSignature);
            writer.Write(targetSignature);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);  // version; 1 is the only layout so far
            reader.Read(out sourceEdge);
            reader.Read(out targetEdge);
            reader.Read(out sourceLane);
            reader.Read(out targetLane);
            reader.Read(out sourceSignature);
            reader.Read(out targetSignature);
        }
    }
}
