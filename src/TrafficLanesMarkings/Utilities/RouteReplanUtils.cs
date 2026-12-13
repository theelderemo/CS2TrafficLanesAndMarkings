using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using CarLane = Game.Net.CarLane;
using TrackLane = Game.Net.TrackLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>
    /// Lanes whose rules the player changed this frame. Vehicles plan a route once and keep it,
    /// so a car already on its way over a lane that is now closed to it would still drive it
    /// (todo.md 3.0, "when changes take effect"). The tools' utilities add the lanes here;
    /// RouteReplanSystem (Systems/Lanes) then marks the route of every vehicle that still has
    /// one of them ahead obsolete, so the vehicle's own AI asks for a new route. Main thread.
    /// </summary>
    public static class RouteReplan
    {
        private static readonly HashSet<Entity> s_Pending = new HashSet<Entity>();

        public static int PendingCount => s_Pending.Count;

        public static void Request(Entity lane)
        {
            if (lane != Entity.Null) s_Pending.Add(lane);
        }

        /// <summary>Every car and track lane along the edge; the junction lanes at its ends
        /// are left out, because a route over them need not use this road.</summary>
        public static void RequestEdgeLanes(EntityManager em, Entity edge)
        {
            if (!em.HasBuffer<SubLane>(edge)) return;
            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!em.HasComponent<EdgeLane>(lane) || em.HasComponent<Deleted>(lane)) continue;
                if (em.HasComponent<CarLane>(lane) || em.HasComponent<TrackLane>(lane)) s_Pending.Add(lane);
            }
        }

        /// <summary>Moves the pending lanes into <paramref name="into"/> and empties the queue.</summary>
        public static void Drain(NativeParallelHashSet<Entity> into)
        {
            foreach (Entity lane in s_Pending) into.Add(lane);
            s_Pending.Clear();
        }

        public static void Clear() => s_Pending.Clear();
    }
}
