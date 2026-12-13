using Colossal.Mathematics;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Prefabs;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// What every system that paints with the line style clones shares: picking the clone for
    /// the city's theme, and spawning one SecondaryLane sublane owned by a node. Used by
    /// <see cref="MarkingSegmentEmissionSystem"/> (hand-drawn lines),
    /// <see cref="MarkingFillEmissionSystem"/> (stripe fills) and <see cref="AutoMarkingSystem"/>.
    ///
    /// PathNode slots of a node's secondary lanes must not collide. The game numbers its own
    /// from 0 per owner, three per lane (SecondaryLaneSystem.CreateSecondaryLane), so they stay
    /// far below these ranges:
    ///   16384..18431  automatic markings (AutoMarkingSystem)
    ///   18432..32767  stripe fills (MarkingFillEmissionSystem)
    ///   32768..65535  hand-drawn lines (MarkingSegmentEmissionSystem)
    /// </summary>
    internal static class MarkingSublanes
    {
        public const int kAutoSlotBase = 16384;
        public const int kFillSlotBase = 18432;
        public const int kLineSlotBase = 32768;

        /// <summary>Whether the city's default theme is North American. Both EU and NA clones
        /// exist; this picks which one is used.</summary>
        public static bool IsNATheme(PrefabSystem prefabSystem, CityConfigurationSystem cityConfig)
        {
            var theme = cityConfig.defaultTheme;
            if (theme == Entity.Null) return false;
            if (prefabSystem.TryGetPrefab<PrefabBase>(theme, out var themePrefab) && themePrefab != null)
            {
                var n = themePrefab.name;
                if (!string.IsNullOrEmpty(n) && (n.Contains("North American") || n.StartsWith("NA "))) return true;
            }
            return false;
        }

        /// <summary>False while the clone for (style, theme) is not registered or its
        /// NetLaneArchetypeData is not baked yet.</summary>
        public static bool TryResolveStylePrefab(EntityManager em, EdgeLineCloneSystem clones, MarkingStyle style, bool isNA,
            out (Entity prefab, EntityArchetype arch) pair)
        {
            pair = default;
            if (clones == null) return false;
            Entity prefab = clones.GetCloneEntity(style, isNA);
            if (prefab == Entity.Null) return false;
            if (!em.HasComponent<NetLaneArchetypeData>(prefab)) return false;
            pair = (prefab, em.GetComponentData<NetLaneArchetypeData>(prefab).m_LaneArchetype);
            return true;
        }

        /// <summary>One sublane along <paramref name="curve"/>, owned by <paramref name="node"/>,
        /// using PathNode slots slotBase..slotBase+2. The caller adds its own link tag. The owner
        /// node is deliberately not marked Updated: that cascades through LaneReferencesSystem
        /// into a runaway spawn loop.</summary>
        public static Entity Spawn(EntityCommandBuffer ecb, EntityArchetype archetype, Entity prefab, Entity node, ushort slotBase, Bezier4x3 curve)
        {
            var lane = new Lane
            {
                m_StartNode = new PathNode(new PathNode(node, slotBase), secondaryNode: true),
                m_MiddleNode = new PathNode(new PathNode(node, (ushort)(slotBase + 1)), secondaryNode: true),
                m_EndNode = new PathNode(new PathNode(node, (ushort)(slotBase + 2)), secondaryNode: true),
            };
            Entity e = ecb.CreateEntity(archetype);
            ecb.SetComponent(e, new PrefabRef(prefab));
            ecb.SetComponent(e, lane);
            ecb.SetComponent(e, new Curve { m_Bezier = curve, m_Length = MathUtils.Length(curve) });
            ecb.AddComponent(e, new Owner { m_Owner = node });
            ecb.AddComponent(e, default(Elevation));
            ecb.AddComponent(e, default(Created));
            ecb.AddComponent(e, default(Updated));
            return e;
        }
    }
}
