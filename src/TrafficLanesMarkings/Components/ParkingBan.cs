using System;
using Colossal.Serialization.Entities;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>Sides of a road as seen along its edge. Saved in <see cref="ParkingBan.sides"/>;
    /// append only.</summary>
    [Flags]
    public enum RoadSides : byte
    {
        None = 0,
        Left = 1,
        Right = 2,
        Both = Left | Right,
    }

    /// <summary>
    /// Roadside parking the player banned; sits on the edge. ParkingBanSystem turns it into the
    /// game's own "parking disabled" flag on that side's parking lanes, which route planning
    /// and drivers looking for a space already obey.
    /// </summary>
    public struct ParkingBan : IComponentData, ISerializable
    {
        public RoadSides sides;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write((byte)sides);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out byte value);
            sides = (RoadSides)value;
        }
    }
}
