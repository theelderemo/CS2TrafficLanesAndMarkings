using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Vehicles;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Lanes;
using SubLane = Game.Net.SubLane;
using ParkingLane = Game.Net.ParkingLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>One side of an edge that has roadside parking.</summary>
    public struct ParkingSide
    {
        public Entity edge;
        public RoadSides side;
        /// <summary>A point on the parking lane near the middle of the edge.</summary>
        public float3 position;
        public bool banned;
    }

    /// <summary>Reading and writing <see cref="ParkingBan"/>. Main thread only.</summary>
    public static class ParkingRestrictionUtils
    {
        public static RoadSides Get(EntityManager em, Entity edge)
            => em.HasComponent<ParkingBan>(edge) ? em.GetComponentData<ParkingBan>(edge).sides : RoadSides.None;

        /// <summary>Mirrors left and right, for an edge that runs the other way.</summary>
        public static RoadSides Flip(RoadSides sides)
            => ((sides & RoadSides.Left) != 0 ? RoadSides.Right : RoadSides.None)
             | ((sides & RoadSides.Right) != 0 ? RoadSides.Left : RoadSides.None);

        /// <summary>Lists the sides of the edge that have real parking spaces: lanes along
        /// the edge that are not stop-only (virtual) lanes. Returns false when there are
        /// none.</summary>
        public static bool CollectSides(EntityManager em, Entity edge, List<ParkingSide> sides)
        {
            sides.Clear();
            if (!SpeedLimitUtils.IsEligible(em, edge)) return false;

            float3 middle = SpeedLimitUtils.Midpoint(em, edge);
            RoadSides banned = Get(em, edge);
            float leftDistanceSq = float.MaxValue, rightDistanceSq = float.MaxValue;
            float3 left = default, right = default;

            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!IsParkingLane(em, lane, out var parkingLane)) continue;
                var curve = em.GetComponentData<Curve>(lane).m_Bezier;
                MathUtils.Distance(curve.xz, middle.xz, out float t);
                float3 position = MathUtils.Position(curve, t);
                float distanceSq = math.distancesq(position, middle);
                if (ParkingBanSystem.SideOf(parkingLane.m_Flags) == RoadSides.Right)
                {
                    if (distanceSq < rightDistanceSq) { rightDistanceSq = distanceSq; right = position; }
                }
                else if (distanceSq < leftDistanceSq)
                {
                    leftDistanceSq = distanceSq;
                    left = position;
                }
            }
            if (leftDistanceSq < float.MaxValue)
                sides.Add(new ParkingSide { edge = edge, side = RoadSides.Left, position = left, banned = (banned & RoadSides.Left) != 0 });
            if (rightDistanceSq < float.MaxValue)
                sides.Add(new ParkingSide { edge = edge, side = RoadSides.Right, position = right, banned = (banned & RoadSides.Right) != 0 });
            return sides.Count > 0;
        }

        private static bool IsParkingLane(EntityManager em, Entity lane, out ParkingLane parkingLane)
        {
            parkingLane = default;
            if (!em.HasComponent<ParkingLane>(lane) || !em.HasComponent<EdgeLane>(lane) || em.HasComponent<Deleted>(lane)) return false;
            parkingLane = em.GetComponentData<ParkingLane>(lane);
            return (parkingLane.m_Flags & ParkingLaneFlags.VirtualLane) == 0;
        }

        /// <summary>Bans or allows parking on one side of the edge. Returns false when that
        /// was already so, or the side has no parking.</summary>
        public static bool Set(EntityManager em, Entity edge, RoadSides side, bool banned, List<ParkingSide> scratch)
        {
            if (!CollectSides(em, edge, scratch)) return false;
            bool hasSide = false;
            for (int i = 0; i < scratch.Count; i++) hasSide |= scratch[i].side == side;
            if (!hasSide) return false;

            RoadSides before = Get(em, edge);
            RoadSides after = banned ? before | side : before & ~side;
            if (after == before) return false;

            if (after == RoadSides.None) em.RemoveComponent<ParkingBan>(edge);
            else if (em.HasComponent<ParkingBan>(edge)) em.SetComponentData(edge, new ParkingBan { sides = after });
            else em.AddComponentData(edge, new ParkingBan { sides = after });

            ApplyToLanes(em, edge, side, banned);
            return true;
        }

        /// <summary>Has the game work out the edge's banned sides again without changing the
        /// ban. With <paramref name="enforce"/> the ban is applied as when it was set (cars
        /// parked there move away); without, the lanes are only recalculated, which lifts the
        /// game's flag while ParkingBanSystem stands aside (the feature is switched off).</summary>
        public static void Refresh(EntityManager em, Entity edge, bool enforce)
        {
            RoadSides sides = Get(em, edge);
            if (!em.HasBuffer<SubLane>(edge)) return;
            if ((sides & RoadSides.Left) != 0) ApplyToLanes(em, edge, RoadSides.Left, enforce);
            if ((sides & RoadSides.Right) != 0) ApplyToLanes(em, edge, RoadSides.Right, enforce);
        }

        /// <summary>Removes the edge's ban, whether or not its sides still have parking.
        /// Returns false when there was none.</summary>
        public static bool Clear(EntityManager em, Entity edge)
        {
            if (!em.HasComponent<ParkingBan>(edge)) return false;
            RoadSides sides = Get(em, edge);
            em.RemoveComponent<ParkingBan>(edge);
            if (!em.HasBuffer<SubLane>(edge)) return true;
            if ((sides & RoadSides.Left) != 0) ApplyToLanes(em, edge, RoadSides.Left, false);
            if ((sides & RoadSides.Right) != 0) ApplyToLanes(em, edge, RoadSides.Right, false);
            return true;
        }

        /// <summary>
        /// Makes the change count at once. Banning sets the game's flag on the side's lanes
        /// now, not at the end of the frame, because the cars parked there are sent to look
        /// for another space straight away and must not pick the same lanes again. Either way
        /// the lanes are tagged for ParkingLaneDataSystem, which recalculates them (clearing
        /// the flag where parking is allowed again) and has path-finding pick them up.
        /// </summary>
        private static void ApplyToLanes(EntityManager em, Entity edge, RoadSides side, bool banned)
        {
            var lanes = new List<Entity>();
            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (IsParkingLane(em, lane, out var parkingLane) && ParkingBanSystem.SideOf(parkingLane.m_Flags) == side) lanes.Add(lane);
            }

            var parked = new List<Entity>();
            for (int i = 0; i < lanes.Count; i++)
            {
                Entity lane = lanes[i];
                if (banned)
                {
                    var parkingLane = em.GetComponentData<ParkingLane>(lane);
                    parkingLane.m_Flags |= ParkingLaneFlags.ParkingDisabled;
                    em.SetComponentData(lane, parkingLane);

                    if (em.HasBuffer<LaneObject>(lane))
                    {
                        var objects = em.GetBuffer<LaneObject>(lane, isReadOnly: true);
                        for (int k = 0; k < objects.Length; k++)
                        {
                            Entity vehicle = objects[k].m_LaneObject;
                            if (em.HasComponent<ParkedCar>(vehicle) && em.GetComponentData<ParkedCar>(vehicle).m_Lane == lane) parked.Add(vehicle);
                        }
                    }
                    // The game's own way of re-parking a car (FixParkingLocationSystem): with
                    // no lane of its own left, the car takes the nearest free space within the
                    // game's search distance, or is put away until its owner needs it.
                    for (int k = 0; k < parked.Count; k++)
                    {
                        Entity vehicle = parked[k];
                        var parkedCar = em.GetComponentData<ParkedCar>(vehicle);
                        parkedCar.m_Lane = Entity.Null;
                        em.SetComponentData(vehicle, parkedCar);
                        if (em.HasComponent<FixParkingLocation>(vehicle)) em.SetComponentData(vehicle, new FixParkingLocation(lane, vehicle));
                        else em.AddComponentData(vehicle, new FixParkingLocation(lane, vehicle));
                        em.MarkUpdated(vehicle);
                    }
                    parked.Clear();
                }
                if (!em.HasComponent<PathfindUpdated>(lane)) em.AddComponent<PathfindUpdated>(lane);
            }
        }
    }
}
