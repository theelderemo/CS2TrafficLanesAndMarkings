using Colossal.Logging;
using Colossal.Serialization.Entities;
using Game;
using Game.Simulation;
using Unity.Entities;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Systems.City
{
    /// <summary>
    /// The per-city settings store: feature switches and policies
    /// (<see cref="CitySettings"/>). The values live in a component on the game's city
    /// entity (<see cref="CitySystem.City"/>), which is where the game keeps its own
    /// city-wide data (money, XP, city policies) and which is saved with the city.
    ///
    /// For callers, on the main thread:
    ///   - <c>CitySettingsSystem.IsOn(Feature.X)</c>, <c>CitySettingsSystem.Get(PolicyId.X)</c>;
    ///   - <c>CitySettingsSystem.Current</c> is the whole set as a plain value: put it in a
    ///     job field and ask it there (<c>m_City.IsOn(...)</c>, <c>m_City.Get(...)</c>);
    ///   - <c>SetFeature</c> / <c>SetPolicy</c> write a value;
    ///   - <c>Version</c> goes up with every change and every load, <c>Generation</c> with
    ///     every load only. A system that has to react compares the number it saw last.
    /// The store rebuilds nothing itself; CityFeatureSystem is what reacts to the switches.
    ///
    /// Created in Mod.cs and never put in an update phase: it only answers and listens to
    /// the game's load events.
    /// </summary>
    public partial class CitySettingsSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private static CitySettingsSystem s_Instance;
        private static CitySettings s_Current = Defaults();
        private static int s_Version = 1;
        private static int s_Generation = 1;

        private CitySystem _citySystem;
        // False from the moment a load starts until the new city's values have been read.
        private bool _loaded;
        // The old world is still there while a load runs; nothing is read from it.
        private bool _loading;

        private static CitySettings Defaults()
        {
            CitySettings settings = default;
            CityPolicies.FillDefaults(ref settings);
            return settings;
        }

        /// <summary>The loaded city's settings; the defaults while no city is loaded.</summary>
        public static CitySettings Current
        {
            get
            {
                s_Instance?.EnsureLoaded();
                return s_Current;
            }
        }

        public static int Version => s_Version;

        public static int Generation => s_Generation;

        /// <summary>True when there is a city to store settings in.</summary>
        public static bool HasCity
        {
            get
            {
                CitySettingsSystem system = s_Instance;
                if (system == null) return false;
                system.EnsureLoaded();
                return system._loaded;
            }
        }

        public static bool IsOn(Feature feature)
        {
            s_Instance?.EnsureLoaded();
            return s_Current.IsOn(feature);
        }

        public static int Get(PolicyId id)
        {
            s_Instance?.EnsureLoaded();
            return s_Current.GetRaw((int)id);
        }

        public static bool IsSet(PolicyId id) => Get(id) != 0;

        /// <summary>Switches a feature on or off for this city. Returns false when nothing
        /// changed or no city is loaded.</summary>
        public static bool SetFeature(Feature feature, bool on)
        {
            CitySettingsSystem system = s_Instance;
            if (system == null || !HasCity || s_Current.IsOn(feature) == on) return false;
            s_Current.Set(feature, on);
            system.Store();
            log.Info($"city settings: feature {feature} switched {(on ? "on" : "off")}");
            return true;
        }

        /// <summary>Sets a policy for this city; the value is pulled into the policy's range.
        /// Returns false when nothing changed, the policy is unknown or no city is loaded.</summary>
        public static bool SetPolicy(PolicyId id, int value)
        {
            CitySettingsSystem system = s_Instance;
            PolicyDefinition definition = CityPolicies.Find(id);
            if (system == null || definition == null || !HasCity) return false;
            value = definition.Clamp(value);
            if (s_Current.GetRaw((int)id) == value) return false;
            s_Current.SetRaw((int)id, value);
            system.Store();
            log.Info($"city settings: policy {definition.key} = {value}");
            return true;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            _citySystem = World.GetOrCreateSystemManaged<CitySystem>();
            s_Instance = this;
        }

        protected override void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
                s_Current = Defaults();
            }
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            _loading = true;
            Forget();
        }

        // LoadGameSystem calls this right after the Deserialize phase, before any other
        // phase of the new city runs, so the first lanes built are built with its values.
        protected override void OnGameLoaded(Context serializationContext)
        {
            base.OnGameLoaded(serializationContext);
            _loading = false;
            Forget();
            EnsureLoaded();
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            _loading = false;
        }

        private void Forget()
        {
            _loaded = false;
            s_Current = Defaults();
            s_Version++;
            s_Generation++;
        }

        private void EnsureLoaded()
        {
            if (_loaded || _loading) return;
            Entity city = _citySystem.City;
            if (city == Entity.Null || !EntityManager.Exists(city)) return;

            bool stored = EntityManager.HasComponent<CitySettings>(city);
            CitySettings settings = stored ? EntityManager.GetComponentData<CitySettings>(city) : default;
            CityPolicies.FillDefaults(ref settings);
            s_Current = settings;
            _loaded = true;
            s_Version++;
            s_Generation++;
            log.Info($"city settings: {(stored ? "read from the city" : "none stored, defaults")}; features off mask {settings.featuresOff}, {settings.policies.Length} policy values");
        }

        private void Store()
        {
            Entity city = _citySystem.City;
            if (EntityManager.HasComponent<CitySettings>(city)) EntityManager.SetComponentData(city, s_Current);
            else EntityManager.AddComponentData(city, s_Current);
            s_Version++;
        }
    }
}
