using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using CarLane = Game.Net.CarLane;
using SubLane = Game.Net.SubLane;
using SecondaryLane = Game.Net.SecondaryLane;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>Why the Lane Connectors tool can or cannot work on a node.</summary>
    public enum ConnectorNodeState
    {
        /// <summary>Not a place where road lanes meet.</summary>
        NotEligible,
        Usable,
        /// <summary>The game builds a roundabout's lanes its own way; connectors do not apply.</summary>
        Roundabout,
    }

    /// <summary>Where one car lane of a road meets a junction.</summary>
    public struct LaneEnd
    {
        public Entity edge;
        /// <summary>The lane's index in the edge's composition: the game's own name for it.</summary>
        public byte laneIndex;
        /// <summary>The lane entity on the edge.</summary>
        public Entity lane;
        /// <summary>True when traffic drives from this lane into the junction; false when it
        /// leaves the junction on this lane.</summary>
        public bool isSource;
        /// <summary>True when the junction is the edge's end node.</summary>
        public bool edgeEnd;
        /// <summary>The point where the lane meets the junction.</summary>
        public float3 position;
        /// <summary>Unit direction of travel at that point.</summary>
        public float3 direction;
        public RoadTypes roadTypes;
        /// <summary>The lane's carriageway group in the edge's composition
        /// (<c>NetCompositionLane.m_Group</c>). Lanes of one road end with the same group are
        /// what the game's LaneSystem builds together.</summary>
        public byte group;
        /// <summary>Place among the junction's sources (or among its targets), in a stable
        /// order. The overlay picks a source's colour from it.</summary>
        public int order;

        public bool Is(Entity otherEdge, byte otherLane) => edge == otherEdge && laneIndex == otherLane;
    }

    /// <summary>A connection that exists inside a junction right now, read from the lanes the
    /// game built: from one <see cref="LaneEnd"/> to another.</summary>
    public struct LaneLink
    {
        /// <summary>Index of the source and of the target in the list of lane ends.</summary>
        public int source;
        public int target;
        public Bezier4x3 curve;
        /// <summary>The two lanes touch and the game joined them without a lane in between
        /// (roads of the same shape meeting end to end). <see cref="curve"/> is unset.</summary>
        public bool direct;
        /// <summary>The junction lane's flags; 0 for a direct link.</summary>
        public CarLaneFlags flags;
        /// <summary>The game built it only as a penalised way round a turn ban.</summary>
        public bool forbidden => (flags & CarLaneFlags.Forbidden) != 0;
    }

    /// <summary>
    /// Reading and writing lane connectors (<see cref="LaneConnector"/>) for the tool, its
    /// overlay and the validation system. Main thread only.
    /// </summary>
    public static class LaneConnectorUtils
    {
        // Lane properties that decide what a lane index means; see Signature.
        private const LaneFlags kSignatureFlags = LaneFlags.Invert | LaneFlags.Slave | LaneFlags.Master | LaneFlags.Road
            | LaneFlags.Track | LaneFlags.Twoway | LaneFlags.PublicOnly | LaneFlags.BicyclesOnly;

        public static ConnectorNodeState GetState(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node)) return ConnectorNodeState.NotEligible;
            if (!em.HasComponent<Node>(node) || !em.HasBuffer<ConnectedEdge>(node) || !em.HasBuffer<SubLane>(node))
                return ConnectorNodeState.NotEligible;
            if (em.HasComponent<Temp>(node) || em.HasComponent<Deleted>(node)) return ConnectorNodeState.NotEligible;

            int roads = 0;
            var edges = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || !em.HasComponent<Road>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start == node || ends.m_End == node) roads++;
            }
            if (roads < 2) return ConnectorNodeState.NotEligible;
            return em.HasComponent<Roundabout>(node) ? ConnectorNodeState.Roundabout : ConnectorNodeState.Usable;
        }

        /// <summary>Fingerprint of an edge's lane layout. A lane index only means the same
        /// lane while this stays the same, so connectors store it and are dropped when it
        /// changes. Built from prefab data only, so it is the same after a save and load.
        /// Never 0; 0 means "no layout".</summary>
        public static uint Signature(EntityManager em, Entity edge)
        {
            if (!em.HasComponent<Composition>(edge)) return 0;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasBuffer<NetCompositionLane>(composition)) return 0;

            var lanes = em.GetBuffer<NetCompositionLane>(composition, isReadOnly: true);
            var hash = Fnv1a.Create();
            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                if ((lane.m_Flags & LaneFlags.Road) == 0) continue;
                hash.Add(lane.m_Index);
                hash.Add(lane.m_Group);
                hash.Add(lane.m_Carriageway);
                hash.Add((int)(lane.m_Flags & kSignatureFlags));
                hash.Add((int)math.round(lane.m_Position.x * 100f));
            }
            uint value = (uint)hash.Value32;
            return value == 0 ? 1u : value;
        }

        /// <summary>Lists where every car lane of every road meets the junction. Bicycle-only
        /// and tram-only lanes are left out; they keep the game's connections. Returns false
        /// when the node is not one the tool works on.</summary>
        public static bool CollectLaneEnds(EntityManager em, Entity node, List<LaneEnd> ends)
        {
            ends.Clear();
            if (GetState(em, node) != ConnectorNodeState.Usable) return false;

            var edges = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || !em.HasComponent<Road>(edge) || !em.HasBuffer<SubLane>(edge)) continue;
                var edgeEnds = em.GetComponentData<Edge>(edge);
                // A loop road starts and ends at the same node: both ends count.
                if (edgeEnds.m_Start == node) AddEdgeLaneEnds(em, edge, false, ends);
                if (edgeEnds.m_End == node) AddEdgeLaneEnds(em, edge, true, ends);
            }

            // Stable order, so a lane keeps its colour from frame to frame.
            ends.Sort((a, b) =>
            {
                if (a.isSource != b.isSource) return a.isSource ? -1 : 1;
                if (a.edge.Index != b.edge.Index) return a.edge.Index.CompareTo(b.edge.Index);
                return a.laneIndex.CompareTo(b.laneIndex);
            });
            int sources = 0, targets = 0;
            for (int i = 0; i < ends.Count; i++)
            {
                var end = ends[i];
                end.order = end.isSource ? sources++ : targets++;
                ends[i] = end;
            }
            return sources > 0 && targets > 0;
        }

        // Mirrors how the game's LaneSystem finds a road's lanes at a node
        // (GetNodeConnectPositions): the edge's own lanes that touch that end.
        private static void AddEdgeLaneEnds(EntityManager em, Entity edge, bool edgeEnd, List<LaneEnd> ends)
        {
            float delta = edgeEnd ? 1f : 0f;
            var subLanes = em.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!em.HasComponent<EdgeLane>(lane) || !em.HasComponent<CarLane>(lane)) continue;
                if (em.HasComponent<MasterLane>(lane) || em.HasComponent<SecondaryLane>(lane)) continue;
                // A lane the game is replacing this frame.
                if (em.HasComponent<Deleted>(lane)) continue;

                Entity prefab = em.GetComponentData<PrefabRef>(lane).m_Prefab;
                if (!em.HasComponent<CarLaneData>(prefab)) continue;
                RoadTypes roadTypes = em.GetComponentData<CarLaneData>(prefab).m_RoadTypes;
                if ((roadTypes & RoadTypes.Car) == 0) continue;

                bool2 touches = em.GetComponentData<EdgeLane>(lane).m_EdgeDelta == delta;
                if (!math.any(touches)) continue;

                // A single lane driven in both directions would be a source and a target at
                // once. No road the game ships has one for cars; such lanes keep the game's
                // connections.
                if ((em.GetComponentData<CarLane>(lane).m_Flags & CarLaneFlags.Twoway) != 0) continue;

                Bezier4x3 curve = em.GetComponentData<Curve>(lane).m_Bezier;
                byte laneIndex = (byte)(em.GetComponentData<Lane>(lane).m_MiddleNode.GetLaneIndex() & 0xFF);
                // A lane whose end touches the node carries traffic into the junction.
                bool flowsIn = touches.y;

                ends.Add(new LaneEnd
                {
                    edge = edge,
                    laneIndex = laneIndex,
                    lane = lane,
                    isSource = flowsIn,
                    edgeEnd = edgeEnd,
                    position = flowsIn ? curve.d : curve.a,
                    direction = math.normalizesafe(flowsIn ? curve.d - curve.c : curve.b - curve.a, new float3(0f, 0f, 1f)),
                    roadTypes = roadTypes,
                    group = GroupOf(em, edge, laneIndex),
                });
            }
        }

        private static byte GroupOf(EntityManager em, Entity edge, byte laneIndex)
        {
            if (!em.HasComponent<Composition>(edge)) return 0;
            Entity composition = em.GetComponentData<Composition>(edge).m_Edge;
            if (composition == Entity.Null || !em.HasBuffer<NetCompositionLane>(composition)) return 0;
            var lanes = em.GetBuffer<NetCompositionLane>(composition, isReadOnly: true);
            for (int i = 0; i < lanes.Length; i++)
            {
                if (lanes[i].m_Index == laneIndex && (lanes[i].m_Flags & (LaneFlags.Road | LaneFlags.Master)) == LaneFlags.Road)
                    return lanes[i].m_Group;
            }
            return 0;
        }

        /// <summary>Lists the connections that exist inside the junction now, whoever made
        /// them. <paramref name="ends"/> is the result of <see cref="CollectLaneEnds"/>.
        /// A junction lane is matched to its two road lanes through the path nodes they
        /// share, which is how the game itself ties them together.</summary>
        public static void CollectLinks(EntityManager em, Entity node, List<LaneEnd> ends, List<LaneLink> links)
        {
            links.Clear();
            if (!em.HasBuffer<SubLane>(node)) return;

            var subLanes = em.GetBuffer<SubLane>(node, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!em.HasComponent<CarLane>(lane) || !em.HasComponent<Lane>(lane) || !em.HasComponent<Curve>(lane)) continue;
                if (em.HasComponent<MasterLane>(lane) || em.HasComponent<SecondaryLane>(lane)) continue;
                if (em.HasComponent<Deleted>(lane)) continue;
                var laneData = em.GetComponentData<Lane>(lane);

                int source = -1, target = -1;
                for (int j = 0; j < ends.Count; j++)
                {
                    var junctionNode = JunctionNode(em, ends[j]);
                    if (ends[j].isSource)
                    {
                        if (source < 0 && junctionNode.EqualsIgnoreCurvePos(laneData.m_StartNode)) source = j;
                    }
                    else if (target < 0 && junctionNode.EqualsIgnoreCurvePos(laneData.m_EndNode)) target = j;
                }
                if (source < 0 || target < 0) continue;
                links.Add(new LaneLink
                {
                    source = source,
                    target = target,
                    curve = em.GetComponentData<Curve>(lane).m_Bezier,
                    flags = em.GetComponentData<CarLane>(lane).m_Flags,
                });
            }

            // Lanes that touch and were joined without a junction lane share one path node.
            for (int s = 0; s < ends.Count; s++)
            {
                if (!ends[s].isSource) continue;
                var sourceNode = JunctionNode(em, ends[s]);
                for (int t = 0; t < ends.Count; t++)
                {
                    if (!ends[t].isSource && JunctionNode(em, ends[t]).EqualsIgnoreCurvePos(sourceNode))
                        links.Add(new LaneLink { source = s, target = t, direct = true });
                }
            }
        }

        // The path node of a road lane on the junction's side: its end node when traffic flows
        // into the junction, its start node when traffic flows out.
        private static Game.Pathfind.PathNode JunctionNode(EntityManager em, in LaneEnd end)
        {
            var lane = em.GetComponentData<Lane>(end.lane);
            return end.isSource ? lane.m_EndNode : lane.m_StartNode;
        }

        public static bool HasConnectors(EntityManager em, Entity node)
            => em.HasBuffer<LaneConnector>(node) && em.GetBuffer<LaneConnector>(node, isReadOnly: true).Length > 0;

        /// <summary>Whether the source lane has at least one connector, which means the
        /// player decides all of its connections.</summary>
        public static bool IsOverridden(EntityManager em, Entity node, in LaneEnd source)
        {
            if (!em.HasBuffer<LaneConnector>(node)) return false;
            var connectors = em.GetBuffer<LaneConnector>(node, isReadOnly: true);
            for (int i = 0; i < connectors.Length; i++)
            {
                if (source.Is(connectors[i].sourceEdge, connectors[i].sourceLane)) return true;
            }
            return false;
        }

        public static bool IsConnected(EntityManager em, Entity node, in LaneEnd source, in LaneEnd target)
        {
            if (!em.HasBuffer<LaneConnector>(node)) return false;
            var connectors = em.GetBuffer<LaneConnector>(node, isReadOnly: true);
            for (int i = 0; i < connectors.Length; i++)
            {
                if (source.Is(connectors[i].sourceEdge, connectors[i].sourceLane) && target.Is(connectors[i].targetEdge, connectors[i].targetLane))
                    return true;
            }
            return false;
        }

        /// <summary>Adds the connector from <paramref name="source"/> to <paramref name="target"/>,
        /// or removes it when it exists, and asks the game to rebuild the junction. Returns
        /// true when the connector exists afterwards.</summary>
        public static bool Toggle(EntityManager em, Entity node, in LaneEnd source, in LaneEnd target)
        {
            bool added = true;
            if (em.HasBuffer<LaneConnector>(node))
            {
                var connectors = em.GetBuffer<LaneConnector>(node);
                for (int i = 0; i < connectors.Length; i++)
                {
                    if (source.Is(connectors[i].sourceEdge, connectors[i].sourceLane) && target.Is(connectors[i].targetEdge, connectors[i].targetLane))
                    {
                        connectors.RemoveAt(i);
                        added = false;
                        break;
                    }
                }
            }
            if (added)
            {
                Add(em, node, source, target);
            }
            else if (em.GetBuffer<LaneConnector>(node, isReadOnly: true).Length == 0)
            {
                em.RemoveComponent<LaneConnector>(node);
            }
            TrafficLightUtils.MarkJunctionUpdated(em, node);
            return added;
        }

        /// <summary>Gives one incoming lane connectors to exactly <paramref name="targets"/>,
        /// keeping those it already has among them; an empty list removes its connectors, so
        /// the lane gets the game's connections back. Other lanes keep theirs. Asks the game to
        /// rebuild the junction when anything changed, and returns whether it did.</summary>
        public static bool SetLaneTargets(EntityManager em, Entity node, in LaneEnd source, List<LaneEnd> targets)
        {
            bool changed = false;
            if (em.HasBuffer<LaneConnector>(node))
            {
                var connectors = em.GetBuffer<LaneConnector>(node);
                for (int i = connectors.Length - 1; i >= 0; i--)
                {
                    if (!source.Is(connectors[i].sourceEdge, connectors[i].sourceLane)) continue;
                    bool wanted = false;
                    for (int t = 0; t < targets.Count && !wanted; t++)
                        wanted = targets[t].Is(connectors[i].targetEdge, connectors[i].targetLane);
                    if (wanted) continue;
                    connectors.RemoveAt(i);
                    changed = true;
                }
            }
            for (int t = 0; t < targets.Count; t++)
            {
                if (IsConnected(em, node, source, targets[t])) continue;
                Add(em, node, source, targets[t]);
                changed = true;
            }
            if (em.HasBuffer<LaneConnector>(node) && em.GetBuffer<LaneConnector>(node, isReadOnly: true).Length == 0)
                em.RemoveComponent<LaneConnector>(node);
            if (changed) TrafficLightUtils.MarkJunctionUpdated(em, node);
            return changed;
        }

        private static void Add(EntityManager em, Entity node, in LaneEnd source, in LaneEnd target)
        {
            var connector = new LaneConnector
            {
                sourceEdge = source.edge,
                targetEdge = target.edge,
                sourceLane = source.laneIndex,
                targetLane = target.laneIndex,
                sourceSignature = Signature(em, source.edge),
                targetSignature = Signature(em, target.edge),
            };
            // AddBuffer moves the node to another chunk, so the buffer is fetched after it.
            if (!em.HasBuffer<LaneConnector>(node)) em.AddBuffer<LaneConnector>(node);
            em.GetBuffer<LaneConnector>(node).Add(connector);
        }

        /// <summary>Removes every connector of the junction, which puts all of its lanes back
        /// to the game's connections. Returns how many were removed.</summary>
        public static int Reset(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<LaneConnector>(node)) return 0;
            int count = em.GetBuffer<LaneConnector>(node, isReadOnly: true).Length;
            em.RemoveComponent<LaneConnector>(node);
            TrafficLightUtils.MarkJunctionUpdated(em, node);
            return count;
        }

        /// <summary>Which approaches <see cref="StayInLane"/> works on.</summary>
        public enum StayInLaneMode
        {
            /// <summary>Every approach that has a road straight ahead.</summary>
            Both = 0,
            /// <summary>Only traffic driving along its road's own direction.</summary>
            Forward = 1,
            /// <summary>Only traffic driving against its road's own direction.</summary>
            Backward = 2,
            /// <summary>No connectors: the junction goes back to the game's connections.</summary>
            None = 3,
        }

        /// <summary>
        /// Replaces the junction's connectors with "stay in lane": each lane of an approach is
        /// tied to the lane straight ahead of it on the road opposite, so nobody changes lanes
        /// inside the junction. Lanes are paired from the median outwards; when the two roads
        /// have different lane counts, the spare lanes on the kerb side merge into, or split
        /// from, the kerb-most paired lane, so no lane is left without a way on.
        ///
        /// Approaches with no road straight ahead (the stem of a T-junction) get no connectors.
        /// Returns how many connectors were written.
        /// </summary>
        public static int StayInLane(EntityManager em, Entity node, List<LaneEnd> ends, StayInLaneMode mode, bool leftHandTraffic)
        {
            if (em.HasBuffer<LaneConnector>(node)) em.RemoveComponent<LaneConnector>(node);

            int written = 0;
            if (mode != StayInLaneMode.None)
            {
                // Approaches: the source lanes of one road end.
                var done = new HashSet<(Entity, bool)>();
                var sources = new List<LaneEnd>();
                var targets = new List<LaneEnd>();
                for (int i = 0; i < ends.Count; i++)
                {
                    if (!ends[i].isSource || !done.Add((ends[i].edge, ends[i].edgeEnd))) continue;
                    if (mode == StayInLaneMode.Forward && !ends[i].edgeEnd) continue;
                    if (mode == StayInLaneMode.Backward && ends[i].edgeEnd) continue;

                    sources.Clear();
                    float3 heading = float3.zero;
                    for (int j = 0; j < ends.Count; j++)
                    {
                        if (ends[j].isSource && ends[j].edge == ends[i].edge && ends[j].edgeEnd == ends[i].edgeEnd)
                        {
                            sources.Add(ends[j]);
                            heading += ends[j].direction;
                        }
                    }
                    heading = math.normalizesafe(heading, ends[i].direction);

                    if (!FindRoadAhead(ends, ends[i], heading, targets)) continue;

                    // Left to right as the driver sees it.
                    float2 right = new float2(heading.z, -heading.x);
                    float2 origin = sources[0].position.xz;
                    sources.Sort((a, b) => math.dot(a.position.xz - origin, right).CompareTo(math.dot(b.position.xz - origin, right)));
                    targets.Sort((a, b) => math.dot(a.position.xz - origin, right).CompareTo(math.dot(b.position.xz - origin, right)));
                    // The median is on the driver's left in right-hand traffic.
                    if (leftHandTraffic)
                    {
                        sources.Reverse();
                        targets.Reverse();
                    }

                    int paired = math.min(sources.Count, targets.Count);
                    for (int k = 0; k < math.max(sources.Count, targets.Count); k++)
                    {
                        var source = sources[math.min(k, sources.Count - 1)];
                        var target = targets[math.min(k, targets.Count - 1)];
                        if (k >= paired && (source.roadTypes & target.roadTypes) == 0) continue;
                        Add(em, node, source, target);
                        written++;
                    }
                }
            }
            TrafficLightUtils.MarkJunctionUpdated(em, node);
            return written;
        }

        // The road an approach continues on: the one whose outgoing lanes point most nearly
        // the way the approach is heading. With a single other road (a bend, or a point where
        // the road changes) that road is it whatever the angle; at a real junction it has to
        // be within 45 degrees of straight on.
        private static bool FindRoadAhead(List<LaneEnd> ends, in LaneEnd approach, float3 heading, List<LaneEnd> targets)
        {
            targets.Clear();
            Entity best = Entity.Null;
            bool bestEdgeEnd = false;
            float bestDot = float.MinValue;
            int otherRoads = 0;
            var seen = new HashSet<(Entity, bool)>();
            for (int i = 0; i < ends.Count; i++)
            {
                if (ends[i].isSource) continue;
                if (ends[i].edge == approach.edge && ends[i].edgeEnd == approach.edgeEnd) continue;
                if (!seen.Add((ends[i].edge, ends[i].edgeEnd))) continue;
                otherRoads++;

                float3 sum = float3.zero;
                for (int j = 0; j < ends.Count; j++)
                {
                    if (!ends[j].isSource && ends[j].edge == ends[i].edge && ends[j].edgeEnd == ends[i].edgeEnd)
                        sum += ends[j].direction;
                }
                float dot = math.dot(heading.xz, math.normalizesafe(sum).xz);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = ends[i].edge;
                    bestEdgeEnd = ends[i].edgeEnd;
                }
            }
            if (best == Entity.Null) return false;
            if (otherRoads > 1 && bestDot < 0.7071f) return false;

            for (int i = 0; i < ends.Count; i++)
            {
                if (!ends[i].isSource && ends[i].edge == best && ends[i].edgeEnd == bestEdgeEnd) targets.Add(ends[i]);
            }
            return targets.Count > 0;
        }

        /// <summary>Removes the junction's connectors, lane arrows, priority signs and junction
        /// rules that no longer point at the road or lane they were made for: the road is gone or no longer meets this node, its lane
        /// layout changed, or the node became a roundabout. Returns how many were removed.</summary>
        public static int RemoveStale(EntityManager em, Entity node)
        {
            int removed = 0;
            bool roundabout = em.HasComponent<Roundabout>(node);
            if (em.HasBuffer<LaneConnector>(node))
            {
                var connectors = em.GetBuffer<LaneConnector>(node);
                for (int i = connectors.Length - 1; i >= 0; i--)
                {
                    var connector = connectors[i];
                    if (roundabout
                        || !EdgeStillFits(em, node, connector.sourceEdge, connector.sourceSignature)
                        || !EdgeStillFits(em, node, connector.targetEdge, connector.targetSignature))
                    {
                        connectors.RemoveAt(i);
                        removed++;
                    }
                }
                if (connectors.Length == 0) em.RemoveComponent<LaneConnector>(node);
            }
            if (em.HasBuffer<LaneArrow>(node))
            {
                var arrows = em.GetBuffer<LaneArrow>(node);
                for (int i = arrows.Length - 1; i >= 0; i--)
                {
                    if (roundabout || !EdgeStillFits(em, node, arrows[i].edge, arrows[i].signature))
                    {
                        arrows.RemoveAt(i);
                        removed++;
                    }
                }
                if (arrows.Length == 0) em.RemoveComponent<LaneArrow>(node);
            }
            if (em.HasBuffer<PrioritySign>(node))
            {
                var signs = em.GetBuffer<PrioritySign>(node);
                for (int i = signs.Length - 1; i >= 0; i--)
                {
                    if (roundabout || !EdgeMeetsNode(em, node, signs[i].edge))
                    {
                        signs.RemoveAt(i);
                        removed++;
                    }
                }
                if (signs.Length == 0) em.RemoveComponent<PrioritySign>(node);
            }
            if (em.HasBuffer<JunctionRule>(node))
            {
                var rules = em.GetBuffer<JunctionRule>(node);
                for (int i = rules.Length - 1; i >= 0; i--)
                {
                    if (roundabout || !EdgeMeetsNode(em, node, rules[i].edge))
                    {
                        rules.RemoveAt(i);
                        removed++;
                    }
                }
                if (rules.Length == 0) em.RemoveComponent<JunctionRule>(node);
            }
            return removed;
        }

        private static bool EdgeMeetsNode(EntityManager em, Entity node, Entity edge)
        {
            if (edge == Entity.Null || !em.Exists(edge) || em.HasComponent<Deleted>(edge) || !em.HasComponent<Edge>(edge)) return false;
            var ends = em.GetComponentData<Edge>(edge);
            return ends.m_Start == node || ends.m_End == node;
        }

        private static bool EdgeStillFits(EntityManager em, Entity node, Entity edge, uint signature)
            => EdgeMeetsNode(em, node, edge) && Signature(em, edge) == signature;
    }
}
