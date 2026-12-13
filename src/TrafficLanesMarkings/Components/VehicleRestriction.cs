using System;
using Colossal.Serialization.Entities;
using Game.Vehicles;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>The vehicle groups Vehicle Restrictions tells apart. Saved in
    /// <see cref="VehicleRestriction.banned"/>; append only.</summary>
    [Flags]
    public enum VehicleKinds : ushort
    {
        None = 0,
        Cars = 1,
        Taxis = 2,
        Buses = 4,
        Trucks = 8,
        Services = 16,
        Emergency = 32,
        All = Cars | Taxis | Buses | Trucks | Services | Emergency,
    }

    /// <summary>
    /// Vehicle groups the player banned from one lane group of a road; a buffer of these sits
    /// on the edge. A lane group is what the game plans routes on: the lanes of one direction
    /// that lie side by side and are alike share one path-finding lane, and
    /// <see cref="lane"/> is that lane's index (or the index of a lane that stands alone).
    /// CustomLanesModifiedSystem adds the banned types to the lane's path edge, where the
    /// game's route planner refuses them outright.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct VehicleRestriction : IBufferElementData, ISerializable
    {
        /// <summary>NetCompositionLane.m_Index of the group's path-finding lane.</summary>
        public int lane;
        public VehicleKinds banned;
        /// <summary>LaneConnectorUtils.Signature of the edge when the restriction was set.</summary>
        public uint signature;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(lane);
            writer.Write((ushort)banned);
            writer.Write(signature);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out lane);
            reader.Read(out ushort value);
            banned = (VehicleKinds)value;
            reader.Read(out signature);
        }

        /// <summary>The game's vehicle types behind each group. Every route request names one
        /// of these types (PathfindParameters.m_VehicleTypes).</summary>
        public static CarTypes ToCarTypes(VehicleKinds kinds)
        {
            CarTypes types = CarTypes.None;
            if ((kinds & VehicleKinds.Cars) != 0) types |= CarTypes.PersonalCar;
            if ((kinds & VehicleKinds.Taxis) != 0) types |= CarTypes.Taxi;
            if ((kinds & VehicleKinds.Buses) != 0) types |= CarTypes.PublicTransport;
            if ((kinds & VehicleKinds.Trucks) != 0) types |= CarTypes.DeliveryTruck | CarTypes.WorkCar;
            if ((kinds & VehicleKinds.Services) != 0) types |= CarTypes.Maintenance | CarTypes.GarbageTruck | CarTypes.PostVan | CarTypes.Hearse;
            if ((kinds & VehicleKinds.Emergency) != 0) types |= CarTypes.Ambulance | CarTypes.FireTruck | CarTypes.Police;
            return types;
        }
    }
}
