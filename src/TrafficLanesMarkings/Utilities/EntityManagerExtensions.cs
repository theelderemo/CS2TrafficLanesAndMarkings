using Game.Common;
using Game.Net;
using Unity.Entities;

namespace TrafficLanesMarkings.Utilities
{
    public static class EntityManagerExtensions
    {
        /// <summary>Tags the entity Updated unless it already is, so the game and the mod's own
        /// rebuild systems pick up the change this frame.
        ///
        /// A road is tagged together with the junctions at both its ends, as the game does it
        /// (BuildingConstructionSystem, ReplacePrefabSystem, SubElementDeleteSystem). Its lanes are
        /// written anew, and some of what belongs on them comes only from a junction that is built
        /// in the same frame:
        ///   - where the road runs on into the next one without a gap, the junction has no lane. The
        ///     two roads are then joined for path-finding by one path node in the lanes of both
        ///     (LaneReferencesSystem);
        ///   - the turns, the right of way and the lights ahead of a lane (LaneOverlapSystem), and by
        ///     the turns the arrow painted on it.
        /// A road built alone loses both, and is saved like that. So a road is never tagged in any
        /// other way than through here.</summary>
        public static void MarkUpdated(this EntityManager em, Entity entity)
        {
            bool isRoad = em.HasComponent<Edge>(entity);
            Edge ends = isRoad ? em.GetComponentData<Edge>(entity) : default;
            Tag(em, entity);
            if (!isRoad) return;
            TagEnd(em, ends.m_Start);
            TagEnd(em, ends.m_End);
        }

        private static void TagEnd(EntityManager em, Entity node)
        {
            if (em.Exists(node) && !em.HasComponent<Deleted>(node)) Tag(em, node);
        }

        private static void Tag(EntityManager em, Entity entity)
        {
            if (!em.HasComponent<Updated>(entity))
                em.AddComponent<Updated>(entity);
        }
    }
}
