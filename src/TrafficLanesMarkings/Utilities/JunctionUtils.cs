using Game.Net;
using Unity.Entities;
using Unity.Mathematics;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>Geometry helpers the junction tools share.</summary>
    public static class JunctionUtils
    {
        private const float kRingMinDiameter = 7f;
        private const float kRingMaxDiameter = 60f;
        private const float kRingMargin = 2f;

        /// <summary>Diameter of a circle that encloses the junction's surface, from the node
        /// geometry the game computed; a fixed small size for nodes that have none.</summary>
        public static float RingDiameter(EntityManager em, Entity node)
        {
            if (!em.HasComponent<NodeGeometry>(node)) return kRingMinDiameter;
            var bounds = em.GetComponentData<NodeGeometry>(node).m_Bounds;
            float3 size = bounds.max - bounds.min;
            return math.clamp(math.max(size.x, size.z) + kRingMargin, kRingMinDiameter, kRingMaxDiameter);
        }

        /// <summary>The end of <paramref name="edge"/> that lies within <paramref name="snap"/>
        /// metres of the junction surface nearest to <paramref name="position"/>, or
        /// Entity.Null when the position is out on the open road.</summary>
        public static Entity NearestEnd(EntityManager em, Entity edge, float3 position, float snap)
        {
            if (!em.HasComponent<Edge>(edge)) return Entity.Null;
            var ends = em.GetComponentData<Edge>(edge);
            Entity best = Entity.Null;
            float bestDistance = float.MaxValue;
            Consider(em, ends.m_Start, position, snap, ref best, ref bestDistance);
            Consider(em, ends.m_End, position, snap, ref best, ref bestDistance);
            return best;
        }

        private static void Consider(EntityManager em, Entity node, float3 position, float snap, ref Entity best, ref float bestDistance)
        {
            if (!em.HasComponent<Node>(node)) return;
            float3 nodePosition = em.GetComponentData<Node>(node).m_Position;
            float distance = math.distance(nodePosition.xz, position.xz);
            float reach = RingDiameter(em, node) * 0.5f + snap;
            if (distance <= reach && distance < bestDistance)
            {
                best = node;
                bestDistance = distance;
            }
        }
    }
}
