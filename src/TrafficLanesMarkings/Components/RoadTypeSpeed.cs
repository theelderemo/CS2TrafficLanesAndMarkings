using Colossal.Serialization.Entities;
using Unity.Collections;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>
    /// A default speed the player set for every road or track of one type (prefab) that has
    /// no <see cref="SpeedLimit"/> of its own; a buffer of these sits on the game's city
    /// entity, next to <see cref="CitySettings"/>. The type is named the way the game names a
    /// prefab in a save (PrefabID: the prefab's type name and its name), so an entry survives
    /// save and load and a change of the mod list; <see cref="prefab"/> is looked up from the
    /// names after each load (RoadTypeSpeedSystem) and is not saved. CustomLaneSystem.Speed.cs
    /// (TlmSpeed) hands the value to the lanes as the road's own speed.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct RoadTypeSpeed : IBufferElementData, ISerializable
    {
        public FixedString64Bytes prefabType;
        public FixedString128Bytes prefabName;
        /// <summary>Metres per second; <see cref="SpeedLimit.kUnlimited"/> for no limit.</summary>
        public float speed;
        /// <summary>The prefab in this session; Entity.Null until resolved, and when the prefab
        /// is not installed.</summary>
        public Entity prefab;

        private const int kVersion = 1;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(prefabType.ToString());
            writer.Write(prefabName.ToString());
            writer.Write(speed);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out string type);
            reader.Read(out string name);
            reader.Read(out speed);
            prefabType = default;
            prefabType.CopyFromTruncated(type ?? "");
            prefabName = default;
            prefabName.CopyFromTruncated(name ?? "");
            prefab = Entity.Null;
        }
    }
}
