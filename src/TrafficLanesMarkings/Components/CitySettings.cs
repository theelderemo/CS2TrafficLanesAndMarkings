using Colossal.Serialization.Entities;
using Unity.Collections;
using Unity.Entities;

namespace TrafficLanesMarkings.Components
{
    /// <summary>The tools that can be switched off for a city. The value is a bit number in
    /// <see cref="CitySettings.featuresOff"/>: saved, append only, below 32.</summary>
    public enum Feature : byte
    {
        JunctionRestrictions = 0,
        LaneConnectors = 1,
        PrioritySigns = 2,
        SpeedLimits = 3,
        ParkingRestrictions = 4,
        VehicleRestrictions = 5,
        /// <summary>Manual and Timed Traffic Lights: off, every junction runs the game's cycle.</summary>
        TimedTrafficLights = 6,
    }

    /// <summary>
    /// What TLM stores for the city as a whole: feature switches and policy values. One of
    /// these sits on the game's city entity (CitySystem.City), next to the game's own
    /// city-wide data, and is saved with it. A city without the component has every feature
    /// on and every policy at its default.
    ///
    /// Plain data, so a copy can be handed to a Burst job as a field. Policies are numbered
    /// slots; what a slot means, and its default, is in Systems/City/CityPolicies.cs.
    /// </summary>
    public struct CitySettings : IComponentData, ISerializable
    {
        /// <summary>Slots a save can hold; the list below has room for 127.</summary>
        public const int kMaxPolicies = 120;

        /// <summary>One bit per <see cref="Feature"/> that is switched off, so zero, and a
        /// feature added later, mean "on".</summary>
        public uint featuresOff;

        /// <summary>Policy values by slot. Shorter than the number of known policies in a
        /// save made before the later ones existed; CitySettingsSystem fills the rest with
        /// their defaults after loading.</summary>
        public FixedList512Bytes<int> policies;

        private const int kVersion = 1;

        public readonly bool IsOn(Feature feature) => (featuresOff & (1u << (int)feature)) == 0;

        public void Set(Feature feature, bool on)
        {
            uint bit = 1u << (int)feature;
            featuresOff = on ? featuresOff & ~bit : featuresOff | bit;
        }

        /// <summary>The value in a slot, or 0 for a slot this city has no value for.</summary>
        public int GetRaw(int slot) => slot >= 0 && slot < policies.Length ? policies[slot] : 0;

        public void SetRaw(int slot, int value)
        {
            if (slot < 0 || slot >= kMaxPolicies) return;
            while (policies.Length <= slot) policies.Add(0);
            policies[slot] = value;
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kVersion);
            writer.Write(featuresOff);
            writer.Write(policies.Length);
            for (int i = 0; i < policies.Length; i++) writer.Write(policies[i]);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int _);
            reader.Read(out featuresOff);
            reader.Read(out int count);
            policies.Clear();
            for (int i = 0; i < count; i++)
            {
                reader.Read(out int value);
                if (i < kMaxPolicies) policies.Add(value);
            }
        }
    }
}
