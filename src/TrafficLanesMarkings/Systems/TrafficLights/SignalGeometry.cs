using Colossal.Mathematics;
using Game.Net;
using Unity.Collections;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;

// Not named after the folder: a namespace TrafficLanesMarkings.Systems.TrafficLights would
// hide the game's TrafficLights component from every other TLM system namespace.
namespace TrafficLanesMarkings.Systems.Signals
{
    /// <summary>
    /// How a junction's signalled lanes are matched to the roads and directions a program is
    /// stored against. Plain functions on game data, used by TrafficLightProgramSystem in its
    /// job and by the tools on the main thread, so both see the same matching.
    ///
    ///   - A junction car lane starts at a path node owned by the road it comes from
    ///     (Lane.m_StartNode, as TurnOnRedSystem reads it); its direction is in its CarLane
    ///     flags, the ones TrafficLightInitializationSystem reads to tell straight lanes from
    ///     turns.
    ///   - A crossing's path nodes belong to the node (LaneSystem.CreateNodePedestrianLanes),
    ///     so its road is found by geometry: the road whose direction away from the junction
    ///     best matches the direction from the junction to the middle of the crossing.
    /// </summary>
    public static class SignalGeometry
    {
        public const CarLaneFlags kUTurn = CarLaneFlags.UTurnLeft | CarLaneFlags.UTurnRight;
        public const CarLaneFlags kLeft = CarLaneFlags.TurnLeft | CarLaneFlags.GentleTurnLeft;
        public const CarLaneFlags kRight = CarLaneFlags.TurnRight | CarLaneFlags.GentleTurnRight;

        public static SignalMovements MovementOf(CarLaneFlags flags)
        {
            if ((flags & kUTurn) != 0) return SignalMovements.UTurn;
            if ((flags & kLeft) != 0) return SignalMovements.Left;
            if ((flags & kRight) != 0) return SignalMovements.Right;
            return SignalMovements.Ahead;
        }

        /// <summary>A lane without car flags (a tram track through the junction), by the
        /// angle between its start and end directions.</summary>
        public static SignalMovements MovementOf(Bezier4x3 curve)
        {
            float2 start = math.normalizesafe(MathUtils.StartTangent(curve).xz);
            float2 end = math.normalizesafe(MathUtils.EndTangent(curve).xz);
            float dot = math.dot(start, end);
            if (dot < -0.7f) return SignalMovements.UTurn;
            if (dot > 0.7f) return SignalMovements.Ahead;
            // Left of the direction of travel is a positive cross product (x east, z north).
            float cross = start.x * end.y - start.y * end.x;
            return cross > 0f ? SignalMovements.Left : SignalMovements.Right;
        }

        /// <summary>Unit direction in which the edge leaves the node, on the ground.</summary>
        public static float2 Outward(Bezier4x3 edgeCurve, bool nodeIsStart)
        {
            float2 tangent = nodeIsStart
                ? MathUtils.StartTangent(edgeCurve).xz
                : -MathUtils.EndTangent(edgeCurve).xz;
            return math.normalizesafe(tangent, new float2(0f, 1f));
        }

        /// <summary>Index into <paramref name="outward"/> of the road a crossing lies across,
        /// or -1.</summary>
        public static int CrossingRoad(float3 nodePosition, Bezier4x3 crossing, in FixedList128Bytes<float2> outward)
        {
            float2 toMiddle = math.normalizesafe(MathUtils.Position(crossing, 0.5f).xz - nodePosition.xz);
            int best = -1;
            float bestDot = 0.2f;
            for (int i = 0; i < outward.Length; i++)
            {
                float dot = math.dot(toMiddle, outward[i]);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = i;
                }
            }
            return best;
        }
    }
}
