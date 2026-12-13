using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>The arrows of one incoming lane, as the Lane Arrows tool shows them.</summary>
    public struct ArrowLane
    {
        /// <summary>Index of the lane in the junction's list of lane ends.</summary>
        public int end;
        /// <summary>Lanes of one approach share this number.</summary>
        public int approach;
        /// <summary>Directions in which a road leaves the junction, seen from this approach.</summary>
        public ArrowDirection available;
        /// <summary>Directions this lane leads in now: the player's arrows when set, otherwise
        /// read from the connections the game built.</summary>
        public ArrowDirection current;
        /// <summary>The player set this lane's arrows.</summary>
        public bool isSet;
        /// <summary>The lane has lane connectors, which decide instead of arrows.</summary>
        public bool locked;
    }

    /// <summary>Reading and writing lane arrows (<see cref="LaneArrow"/>). Main thread only.</summary>
    public static class LaneArrowUtils
    {
        public static bool SameGroup(in LaneEnd a, in LaneEnd b)
            => a.isSource == b.isSource && a.edge == b.edge && a.edgeEnd == b.edgeEnd && a.group == b.group;

        /// <summary>Which way the carriageway of <paramref name="target"/> lies for traffic
        /// arriving on the carriageway of <paramref name="source"/>. The same test, on the same
        /// averages, as TlmApplyArrows in CustomLaneSystem.Connectors.cs: the game's
        /// NetUtils.IsTurn, which also decides the turn flags of the lanes it builds.</summary>
        public static ArrowDirection Direction(List<LaneEnd> ends, int source, int target, out bool uturn)
        {
            float3 sourcePosition = float3.zero, targetPosition = float3.zero;
            float2 sourceTangent = float2.zero, targetTangent = float2.zero;
            int sources = 0, targets = 0;
            for (int i = 0; i < ends.Count; i++)
            {
                if (SameGroup(ends[i], ends[source]))
                {
                    sourcePosition += ends[i].position;
                    sourceTangent += math.normalizesafe(ends[i].direction.xz);
                    sources++;
                }
                else if (SameGroup(ends[i], ends[target]))
                {
                    targetPosition += ends[i].position;
                    // LaneSystem's tangents point into the junction at both ends.
                    targetTangent += math.normalizesafe(-ends[i].direction.xz);
                    targets++;
                }
            }
            bool turn = NetUtils.IsTurn(
                (sourcePosition / math.max(1, sources)).xz, math.normalizesafe(sourceTangent),
                (targetPosition / math.max(1, targets)).xz, math.normalizesafe(targetTangent),
                out bool right, out bool _, out uturn);
            return !turn ? ArrowDirection.Forward : (right ? ArrowDirection.Right : ArrowDirection.Left);
        }

        /// <summary>Builds the arrow state of every incoming lane of the junction from its lane
        /// ends and existing connections (LaneConnectorUtils.CollectLaneEnds / CollectLinks).</summary>
        public static void Collect(EntityManager em, Entity node, List<LaneEnd> ends, List<LaneLink> links, List<ArrowLane> lanes)
        {
            lanes.Clear();
            var approaches = new List<int>();
            var targetGroups = new List<int>();
            for (int i = 0; i < ends.Count; i++)
            {
                var list = ends[i].isSource ? approaches : targetGroups;
                bool known = false;
                for (int j = 0; j < list.Count && !known; j++) known = SameGroup(ends[list[j]], ends[i]);
                if (!known) list.Add(i);
            }

            var directions = new ArrowDirection[approaches.Count, targetGroups.Count];
            var uturns = new bool[approaches.Count, targetGroups.Count];
            for (int a = 0; a < approaches.Count; a++)
            {
                for (int g = 0; g < targetGroups.Count; g++)
                    directions[a, g] = Direction(ends, approaches[a], targetGroups[g], out uturns[a, g]);
            }

            DynamicBuffer<LaneArrow> arrows = default;
            bool hasArrows = em.HasBuffer<LaneArrow>(node);
            if (hasArrows) arrows = em.GetBuffer<LaneArrow>(node, isReadOnly: true);

            for (int i = 0; i < ends.Count; i++)
            {
                if (!ends[i].isSource) continue;
                int approach = IndexOfGroup(ends, approaches, i);
                var lane = new ArrowLane { end = i, approach = approach };
                for (int g = 0; g < targetGroups.Count; g++)
                {
                    if (!uturns[approach, g]) lane.available |= directions[approach, g];
                }

                if (hasArrows)
                {
                    for (int k = 0; k < arrows.Length; k++)
                    {
                        if (!ends[i].Is(arrows[k].edge, arrows[k].lane)) continue;
                        lane.isSet = true;
                        lane.current = arrows[k].directions & lane.available;
                        break;
                    }
                }
                if (!lane.isSet)
                {
                    for (int k = 0; k < links.Count; k++)
                    {
                        if (links[k].source != i || links[k].forbidden) continue;
                        int g = IndexOfGroup(ends, targetGroups, links[k].target);
                        if (!uturns[approach, g]) lane.current |= directions[approach, g];
                    }
                }
                lanes.Add(lane);
            }

            // After the arrows buffer is no longer read: IsOverridden reads another buffer.
            for (int i = 0; i < lanes.Count; i++)
            {
                var lane = lanes[i];
                lane.locked = LaneConnectorUtils.IsOverridden(em, node, ends[lane.end]);
                lanes[i] = lane;
            }
        }

        private static int IndexOfGroup(List<LaneEnd> ends, List<int> groups, int end)
        {
            for (int i = 0; i < groups.Count; i++)
            {
                if (SameGroup(ends[groups[i]], ends[end])) return i;
            }
            return 0;
        }

        /// <summary>Sets the lane's arrows and asks the game to rebuild the junction.</summary>
        public static void Set(EntityManager em, Entity node, in LaneEnd lane, ArrowDirection directions)
        {
            Write(em, node, lane, directions);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
        }

        private static void Write(EntityManager em, Entity node, in LaneEnd lane, ArrowDirection directions)
        {
            var arrow = new LaneArrow
            {
                edge = lane.edge,
                lane = lane.laneIndex,
                directions = directions,
                signature = LaneConnectorUtils.Signature(em, lane.edge),
            };
            if (!em.HasBuffer<LaneArrow>(node)) em.AddBuffer<LaneArrow>(node);
            var arrows = em.GetBuffer<LaneArrow>(node);
            for (int i = 0; i < arrows.Length; i++)
            {
                if (lane.Is(arrows[i].edge, arrows[i].lane))
                {
                    arrows[i] = arrow;
                    return;
                }
            }
            arrows.Add(arrow);
        }

        /// <summary>Removes every lane arrow of the junction. Returns how many lanes had them.</summary>
        public static int Reset(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<LaneArrow>(node)) return 0;
            int count = em.GetBuffer<LaneArrow>(node, isReadOnly: true).Length;
            em.RemoveComponent<LaneArrow>(node);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
            return count;
        }

        /// <summary>Removes the arrows of one lane, which gives it the game's directions back,
        /// and asks the game to rebuild the junction. Returns false when it had none.</summary>
        public static bool ResetLane(EntityManager em, Entity node, in LaneEnd lane)
        {
            if (!em.HasBuffer<LaneArrow>(node)) return false;
            var arrows = em.GetBuffer<LaneArrow>(node);
            bool removed = false;
            for (int i = arrows.Length - 1; i >= 0; i--)
            {
                if (!lane.Is(arrows[i].edge, arrows[i].lane)) continue;
                arrows.RemoveAt(i);
                removed = true;
            }
            if (arrows.Length == 0) em.RemoveComponent<LaneArrow>(node);
            if (removed) TrafficLightUtils.MarkJunctionUpdated(em, node);
            return removed;
        }

        /// <summary>Removes the arrows of the lanes of one approach.</summary>
        public static void ResetApproach(EntityManager em, Entity node, List<LaneEnd> ends, List<ArrowLane> lanes, int approach)
        {
            if (!em.HasBuffer<LaneArrow>(node)) return;
            var arrows = em.GetBuffer<LaneArrow>(node);
            for (int i = 0; i < lanes.Count; i++)
            {
                if (lanes[i].approach != approach) continue;
                for (int k = arrows.Length - 1; k >= 0; k--)
                {
                    if (ends[lanes[i].end].Is(arrows[k].edge, arrows[k].lane)) arrows.RemoveAt(k);
                }
            }
            if (arrows.Length == 0) em.RemoveComponent<LaneArrow>(node);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
        }

        /// <summary>The lanes of one approach, left to right as the driver sees them.</summary>
        public static void ApproachLanes(List<LaneEnd> ends, List<ArrowLane> lanes, int approach, List<ArrowLane> result)
        {
            result.Clear();
            float3 heading = float3.zero;
            for (int i = 0; i < lanes.Count; i++)
            {
                if (lanes[i].approach != approach) continue;
                result.Add(lanes[i]);
                heading += ends[lanes[i].end].direction;
            }
            if (result.Count == 0) return;
            float2 right = math.normalizesafe(new float2(heading.z, -heading.x));
            float2 origin = ends[result[0].end].position.xz;
            result.Sort((a, b) => math.dot(ends[a.end].position.xz - origin, right)
                .CompareTo(math.dot(ends[b.end].position.xz - origin, right)));
        }

        /// <summary>
        /// Dedicated turning lane layouts for an approach of <paramref name="laneCount"/> lanes:
        /// each entry lists the arrows per lane, left to right. Turns that cross oncoming
        /// traffic (the far side) are served first, as in TM:PE. With enough lanes every
        /// direction gets its own and the spare ones go straight on, then one to each turn in
        /// later layouts; with two lanes and three directions one turn gets its own lane and
        /// the other lane takes the rest. Empty when there is nothing to separate.
        /// </summary>
        public static List<ArrowDirection[]> Layouts(int laneCount, ArrowDirection available, bool leftHandTraffic)
        {
            var layouts = new List<ArrowDirection[]>();
            bool left = (available & ArrowDirection.Left) != 0;
            bool forward = (available & ArrowDirection.Forward) != 0;
            bool right = (available & ArrowDirection.Right) != 0;
            int directions = (left ? 1 : 0) + (forward ? 1 : 0) + (right ? 1 : 0);
            if (laneCount < 2 || directions < 2) return layouts;

            bool farIsLeft = !leftHandTraffic;
            if (laneCount < directions)
            {
                var farAlone = new[] { ArrowDirection.Left, ArrowDirection.Forward | ArrowDirection.Right };
                var nearAlone = new[] { ArrowDirection.Left | ArrowDirection.Forward, ArrowDirection.Right };
                layouts.Add(farIsLeft ? farAlone : nearAlone);
                layouts.Add(farIsLeft ? nearAlone : farAlone);
                return layouts;
            }

            int spare = laneCount - directions;
            bool far = farIsLeft ? left : right;
            bool near = farIsLeft ? right : left;
            // (far, straight, near) shares of the spare lanes.
            AddLayout(layouts, laneCount, left, forward, right, farIsLeft,
                forward ? 0 : (far ? spare : 0), forward ? spare : 0, forward || far ? 0 : spare);
            if (spare > 0 && far && (forward || near))
                AddLayout(layouts, laneCount, left, forward, right, farIsLeft, 1, forward ? spare - 1 : 0, forward ? 0 : spare - 1);
            if (spare > 0 && near && (forward || far))
                AddLayout(layouts, laneCount, left, forward, right, farIsLeft, forward ? 0 : spare - 1, forward ? spare - 1 : 0, 1);
            return layouts;
        }

        /// <summary>
        /// The arrows of lane <paramref name="lane"/> (0 = leftmost) in the first layout
        /// <see cref="Layouts"/> returns for the same approach, or None when it returns no
        /// layout. For the lane system's job (the dedicated-turning-lanes policy), which
        /// cannot use lists: plain values only, so Burst can compile it. Keep the two in step.
        /// </summary>
        public static ArrowDirection FirstLayoutArrow(int laneCount, ArrowDirection available, bool leftHandTraffic, int lane)
        {
            bool left = (available & ArrowDirection.Left) != 0;
            bool forward = (available & ArrowDirection.Forward) != 0;
            bool right = (available & ArrowDirection.Right) != 0;
            int directions = (left ? 1 : 0) + (forward ? 1 : 0) + (right ? 1 : 0);
            if (laneCount < 2 || directions < 2 || lane < 0 || lane >= laneCount) return ArrowDirection.None;

            bool farIsLeft = !leftHandTraffic;
            if (laneCount < directions)
            {
                if (farIsLeft) return lane == 0 ? ArrowDirection.Left : ArrowDirection.Forward | ArrowDirection.Right;
                return lane == 0 ? ArrowDirection.Left | ArrowDirection.Forward : ArrowDirection.Right;
            }

            int spare = laneCount - directions;
            int lefts = left ? 1 : 0;
            int forwards = forward ? 1 + spare : 0;
            if (!forward && farIsLeft) lefts += spare;
            return lane < lefts ? ArrowDirection.Left : (lane < lefts + forwards ? ArrowDirection.Forward : ArrowDirection.Right);
        }

        private static void AddLayout(List<ArrowDirection[]> layouts, int laneCount, bool left, bool forward, bool right,
            bool farIsLeft, int extraFar, int extraForward, int extraNear)
        {
            int lefts = left ? 1 + (farIsLeft ? extraFar : extraNear) : 0;
            int forwards = forward ? 1 + extraForward : 0;
            int rights = right ? 1 + (farIsLeft ? extraNear : extraFar) : 0;
            if (lefts + forwards + rights != laneCount) return;

            var layout = new ArrowDirection[laneCount];
            for (int i = 0; i < laneCount; i++)
                layout[i] = i < lefts ? ArrowDirection.Left : (i < lefts + forwards ? ArrowDirection.Forward : ArrowDirection.Right);

            for (int k = 0; k < layouts.Count; k++)
            {
                bool same = true;
                for (int i = 0; i < laneCount && same; i++) same = layouts[k][i] == layout[i];
                if (same) return;
            }
            layouts.Add(layout);
        }

        /// <summary>Writes one layout to an approach; <paramref name="approachLanes"/> is the
        /// result of <see cref="ApproachLanes"/>.</summary>
        public static void ApplyLayout(EntityManager em, Entity node, List<LaneEnd> ends, List<ArrowLane> approachLanes, ArrowDirection[] layout)
        {
            if (layout.Length != approachLanes.Count) return;
            for (int i = 0; i < layout.Length; i++) Write(em, node, ends[approachLanes[i].end], layout[i]);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
        }
    }
}
