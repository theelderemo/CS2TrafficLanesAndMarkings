using Game.Prefabs;
using Unity.Entities;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>Which road-sign world a city lives in.</summary>
    public static class ThemeUtils
    {
        /// <summary>Whether the city's default theme (CityConfigurationSystem.defaultTheme) is
        /// the North American one. The same test, by prefab name, that the yellow edge line
        /// uses (MarkingSegmentEmissionSystem.IsNATheme); the game has no flag for it.</summary>
        public static bool IsNorthAmerican(PrefabSystem prefabSystem, Entity theme)
        {
            if (theme == Entity.Null || prefabSystem == null) return false;
            if (!prefabSystem.TryGetPrefab<PrefabBase>(theme, out var prefab) || prefab == null) return false;
            string name = prefab.name;
            return !string.IsNullOrEmpty(name) && (name.Contains("North American") || name.StartsWith("NA "));
        }
    }
}
