using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>
    /// Which repair of its roads a city has been through (RoadJointRepairSystem), on the game's
    /// city entity. Set when the repair is through to its last step, so a city saved halfway is
    /// repaired after its next load. A city without it is from before there was one, or new.
    /// </summary>
    public struct RoadJointRepair : IComponentData, ISerializable
    {
        /// <summary>1: roads built again without the junctions at their ends, up to TLM
        /// 2.0.0.</summary>
        public const int kCurrent = 1;

        public int done;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(done);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out done);
        }
    }
}
