using System;
using System.Collections.Generic;
using Game.Net;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Tool;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>The Adjust Roads buttons. The numbers are part of the UI contract
    /// (hooks/useAdjustRoads.ts); add at the end.</summary>
    public enum Bundle
    {
        PriorityYield = 0,
        PriorityStop = 1,
        HighPriority = 2,
        Roundabout = 3,
        RingSpeed = 4,
        Clear = 5,
        ClearLights = 6,
    }

    /// <summary>Why a junction, or one part of a bundle at a junction, was left alone. The
    /// UI names each by <c>adjustRoads.skip.&lt;name&gt;</c> (camelCase of the value).</summary>
    public enum SkipReason
    {
        Lights,
        LevelCrossing,
        Roundabout,
        NotEligible,
        OneWay,
        NotDivided,
        RouteTurns,
        Connectors,
        NoLaneLeft,
        LaneCounts,
        OneLane,
        ProgramKept,
    }

    /// <summary>What one press of a bundle button did.</summary>
    public class BundleReport
    {
        public Bundle bundle;
        public bool removed;
        public readonly HashSet<Entity> junctions = new HashSet<Entity>();
        public readonly HashSet<Entity> roads = new HashSet<Entity>();
        public readonly Dictionary<SkipReason, int> skipped = new Dictionary<SkipReason, int>();
        /// <summary>Tool keys of the parts left out because their feature is switched off for
        /// the city or their tool is not running this session.</summary>
        public readonly List<string> partsOff = new List<string>();
    }

    /// <summary>What the bundles need to know about the city and the session.</summary>
    public struct BulkContext
    {
        public bool leftHandTraffic;
        /// <summary>The city's "lane changing while going straight on" policy is on.</summary>
        public bool laneChangePolicy;
        /// <summary>The ring speed limit in m/s (RingSpeed); 0 for none.</summary>
        public float ringSpeed;
        /// <summary>Whether the tool with this key can be used: its feature is on for the city
        /// and it runs this session. A part whose tool cannot is not written to.</summary>
        public Func<string, bool> available;
    }

    /// <summary>
    /// The Adjust Roads bundles (todo.md 3.12): each writes a set of rules along a route
    /// through the tools' own utilities. They store nothing of their own. A bundle counts as
    /// on when every rule it would write is there; removing it gives each of those rules back
    /// to the game, whoever set it. Everything one press does happens in one call, so each
    /// junction is tagged for a rebuild in the same frame and rebuilt once. Main thread only.
    /// </summary>
    public static class BulkRuleUtils
    {
        private const float kSameSpeed = 0.3f;

        private enum Mode { Check, Apply, Remove }

        private sealed class Pass
        {
            public EntityManager em;
            public Route route;
            public BulkContext ctx;
            public Mode mode;
            public BundleReport report;
            public int items;
            public int satisfied;

            public readonly List<Entity> junctions = new List<Entity>();
            public readonly List<Entity> nodes = new List<Entity>();
            // Junctions where Priority Signs would put a sign (the high-priority road works
            // only there).
            public readonly HashSet<Entity> usable = new HashSet<Entity>();
            public readonly List<LaneEnd> ends = new List<LaneEnd>();
            public readonly List<LaneLink> links = new List<LaneLink>();
            public readonly List<SignApproach> approaches = new List<SignApproach>();
            public readonly List<ArrowLane> arrows = new List<ArrowLane>();
            public readonly List<ParkingSide> sides = new List<ParkingSide>();
            public readonly List<ParkingSide> sidesScratch = new List<ParkingSide>();

            public bool Writing => mode != Mode.Check;

            public void Item(bool ok)
            {
                items++;
                if (ok) satisfied++;
            }

            public void Skip(SkipReason reason)
            {
                report.skipped.TryGetValue(reason, out int n);
                report.skipped[reason] = n + 1;
            }

            public bool Available(string toolKey)
            {
                if (ctx.available != null && ctx.available(toolKey)) return true;
                if (!report.partsOff.Contains(toolKey)) report.partsOff.Add(toolKey);
                return false;
            }
        }

        /// <summary>Whether every rule the bundle writes on the route is there now. False for
        /// a bundle with nothing to write here, and for the two Clear buttons.</summary>
        public static bool IsOn(EntityManager em, Route route, Bundle bundle, in BulkContext ctx)
        {
            if (bundle == Bundle.Clear || bundle == Bundle.ClearLights) return false;
            var pass = Run(em, route, bundle, ctx, Mode.Check);
            return pass.items > 0 && pass.satisfied == pass.items;
        }

        /// <summary>How many rules the bundle would write or clear on the route; 0 means the
        /// button has nothing to do here.</summary>
        public static int CountItems(EntityManager em, Route route, Bundle bundle, in BulkContext ctx)
            => Run(em, route, bundle, ctx, Mode.Check).items;

        public static BundleReport Apply(EntityManager em, Route route, Bundle bundle, in BulkContext ctx)
            => Run(em, route, bundle, ctx, Mode.Apply).report;

        public static BundleReport Remove(EntityManager em, Route route, Bundle bundle, in BulkContext ctx)
            => Run(em, route, bundle, ctx, Mode.Remove).report;

        private static Pass Run(EntityManager em, Route route, Bundle bundle, in BulkContext ctx, Mode mode)
        {
            var pass = new Pass
            {
                em = em,
                route = route,
                ctx = ctx,
                mode = mode,
                report = new BundleReport { bundle = bundle, removed = mode == Mode.Remove },
            };
            if (route == null || route.IsEmpty) return pass;
            RouteUtils.CollectJunctions(em, route, pass.junctions);

            switch (bundle)
            {
                case Bundle.PriorityYield:
                    Gate(pass);
                    Signs(pass, PrioritySignType.Yield);
                    break;
                case Bundle.PriorityStop:
                    Gate(pass);
                    Signs(pass, PrioritySignType.Stop);
                    break;
                case Bundle.HighPriority:
                    Gate(pass);
                    Signs(pass, PrioritySignType.Yield);
                    Crossings(pass, pass.junctions, gated: true);
                    LaneChanges(pass);
                    FarTurns(pass);
                    break;
                case Bundle.Roundabout:
                    if (!RouteUtils.IsOneWayRing(em, route)) break;
                    Gate(pass);
                    Signs(pass, PrioritySignType.Yield);
                    StayInLane(pass);
                    route.InteriorNodes(pass.nodes);
                    Crossings(pass, pass.nodes, gated: false);
                    Parking(pass);
                    break;
                case Bundle.RingSpeed:
                    if (RouteUtils.IsOneWayRing(em, route)) RingSpeed(pass);
                    break;
                case Bundle.Clear:
                    ClearRules(pass);
                    break;
                case Bundle.ClearLights:
                    ClearLights(pass);
                    break;
            }
            if (mode != Mode.Check)
            {
                Mod.log.Debug($"Adjust Roads: {bundle} {(mode == Mode.Remove ? "removed" : "applied")} on {route.edges.Count} roads: "
                    + $"{pass.report.junctions.Count} junctions and {pass.report.roads.Count} roads changed, "
                    + $"{pass.report.skipped.Count} skip reasons, parts off: {string.Join(",", pass.report.partsOff)}");
            }
            return pass;
        }

        // Priority Signs refuses junctions with traffic lights, level crossings and
        // roundabouts the game built; the signs and the rest of the high-priority road stand
        // aside there. Lights are refused even under the "signs count at lights" policy: a
        // signalled junction is where pedestrians cross a high-priority road.
        private static void Gate(Pass p)
        {
            for (int i = 0; i < p.junctions.Count; i++)
            {
                Entity node = p.junctions[i];
                switch (PrioritySignUtils.GetState(p.em, node))
                {
                    case SignNodeState.Usable:
                        p.usable.Add(node);
                        break;
                    case SignNodeState.Signals:
                        p.Skip(IsLevelCrossing(p.em, node) ? SkipReason.LevelCrossing : SkipReason.Lights);
                        break;
                    case SignNodeState.Roundabout:
                        p.Skip(SkipReason.Roundabout);
                        break;
                    default:
                        p.Skip(SkipReason.NotEligible);
                        break;
                }
            }
        }

        private static bool IsLevelCrossing(EntityManager em, Entity node)
            => em.HasComponent<TrafficLights>(node)
               && (em.GetComponentData<TrafficLights>(node).m_Flags & (TrafficLightFlags.LevelCrossing | TrafficLightFlags.MoveableBridge)) != 0;

        // The route's own approaches get priority, every other road entering the junction
        // gets the side sign.
        private static void Signs(Pass p, PrioritySignType side)
        {
            if (!p.Available(PrioritySignToolSystem.kToolKey)) return;
            for (int i = 0; i < p.junctions.Count; i++)
            {
                Entity node = p.junctions[i];
                if (!p.usable.Contains(node) || !LaneConnectorUtils.CollectLaneEnds(p.em, node, p.ends)) continue;
                PrioritySignUtils.CollectApproaches(p.em, node, p.ends, null, p.approaches);
                for (int a = 0; a < p.approaches.Count; a++)
                {
                    var approach = p.approaches[a];
                    var wanted = p.route.edgeSet.Contains(approach.edge) ? PrioritySignType.Priority : side;
                    switch (p.mode)
                    {
                        case Mode.Check:
                            p.Item(approach.sign == wanted);
                            break;
                        case Mode.Apply:
                            if (approach.sign == wanted) break;
                            PrioritySignUtils.Set(p.em, node, approach.edge, wanted);
                            p.report.junctions.Add(node);
                            break;
                        case Mode.Remove:
                            if (approach.sign == PrioritySignType.None) break;
                            PrioritySignUtils.Set(p.em, node, approach.edge, PrioritySignType.None);
                            p.report.junctions.Add(node);
                            break;
                    }
                }
            }
        }

        // No pedestrian crossing over the route's own roads at the given nodes. Crossings over
        // side roads are not touched.
        private static void Crossings(Pass p, List<Entity> nodes, bool gated)
        {
            if (!p.Available(JunctionRestrictionToolSystem.kToolKey)) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                Entity node = nodes[i];
                if (gated && !p.usable.Contains(node)) continue;
                if (!RouteUtils.EdgesAt(p.route, node, out Entity before, out Entity after)) continue;
                for (int k = 0; k < 2; k++)
                {
                    Entity edge = k == 0 ? before : after;
                    if (k == 1 && after == before) break;
                    var state = CrosswalkUtils.GetState(p.em, node, edge, p.ctx.leftHandTraffic);
                    if (state == CrossingState.NotApplicable) continue;
                    bool none = state == CrossingState.DefaultOff || state == CrossingState.Banned;
                    switch (p.mode)
                    {
                        case Mode.Check:
                            p.Item(none);
                            break;
                        case Mode.Apply:
                            // Toggle takes an added crossing back, and removes a built one.
                            if (none) break;
                            CrosswalkUtils.Toggle(p.em, node, edge, p.ctx.leftHandTraffic);
                            p.report.junctions.Add(node);
                            break;
                        case Mode.Remove:
                            if (state != CrossingState.Banned) break;
                            CrosswalkUtils.Toggle(p.em, node, edge, p.ctx.leftHandTraffic);
                            p.report.junctions.Add(node);
                            break;
                    }
                }
            }
        }

        // No lane changing inside the junction for traffic on the route. The game builds none
        // there by itself; the player's "allow" goes, and under the city's lane-change policy
        // the approach gets the "not here" rule.
        private static void LaneChanges(Pass p)
        {
            if (!p.Available(JunctionRestrictionToolSystem.kToolKey)) return;
            for (int i = 0; i < p.junctions.Count; i++)
            {
                Entity node = p.junctions[i];
                if (!p.usable.Contains(node) || !JunctionRuleUtils.IsJunction(p.em, node)) continue;
                if (!RouteUtils.EdgesAt(p.route, node, out Entity before, out Entity after)) continue;
                if (!LaneConnectorUtils.CollectLaneEnds(p.em, node, p.ends)) continue;
                LaneConnectorUtils.CollectLinks(p.em, node, p.ends, p.links);
                for (int k = 0; k < 2; k++)
                {
                    Entity edge = k == 0 ? before : after;
                    if (k == 1 && after == before) break;
                    bool edgeEnd = p.em.GetComponentData<Edge>(edge).m_End == node;
                    var rules = JunctionRuleUtils.Describe(p.em, node, edge, edgeEnd, p.ends, p.links, p.ctx.leftHandTraffic);
                    if (!rules.laneChangeApplies) continue;
                    var flags = rules.flags;
                    bool ok = (flags & JunctionRuleFlags.LaneChange) == 0
                              && (!p.ctx.laneChangePolicy || (flags & JunctionRuleFlags.NoLaneChange) != 0);
                    switch (p.mode)
                    {
                        case Mode.Check:
                            p.Item(ok);
                            break;
                        case Mode.Apply:
                            if (ok) break;
                            var wanted = flags & ~JunctionRuleFlags.LaneChange;
                            if (p.ctx.laneChangePolicy) wanted |= JunctionRuleFlags.NoLaneChange;
                            JunctionRuleUtils.Set(p.em, node, edge, wanted);
                            p.report.junctions.Add(node);
                            break;
                        case Mode.Remove:
                            var reset = flags & ~(JunctionRuleFlags.LaneChange | JunctionRuleFlags.NoLaneChange);
                            if (reset == flags) break;
                            JunctionRuleUtils.Set(p.em, node, edge, reset);
                            p.report.junctions.Add(node);
                            break;
                    }
                }
            }
        }

        // Traffic on the route may not turn across the other carriageway into a side road:
        // the far-side arrow (left in right-hand traffic) goes from the route's lanes. Only
        // where both route roads at the junction are divided two-way roads, the route itself
        // goes on straight or to the near side, and no lane of the route is decided by lane
        // connectors; elsewhere the junction is skipped and counted.
        private static void FarTurns(Pass p)
        {
            if (!p.Available(LaneArrowToolSystem.kToolKey)) return;
            ArrowDirection far = p.ctx.leftHandTraffic ? ArrowDirection.Right : ArrowDirection.Left;
            ArrowDirection near = p.ctx.leftHandTraffic ? ArrowDirection.Left : ArrowDirection.Right;
            var writes = new List<(int end, ArrowDirection directions)>();
            var resets = new List<int>();
            for (int i = 0; i < p.junctions.Count; i++)
            {
                Entity node = p.junctions[i];
                if (!p.usable.Contains(node)) continue;
                if (!RouteUtils.EdgesAt(p.route, node, out Entity before, out Entity after) || before == after) continue;
                if (RouteUtils.IsOneWay(p.em, before) || RouteUtils.IsOneWay(p.em, after)) { p.Skip(SkipReason.OneWay); continue; }
                if (!RouteUtils.IsDivided(p.em, before) || !RouteUtils.IsDivided(p.em, after)) { p.Skip(SkipReason.NotDivided); continue; }
                if (!LaneConnectorUtils.CollectLaneEnds(p.em, node, p.ends)) { p.Skip(SkipReason.NotEligible); continue; }
                LaneConnectorUtils.CollectLinks(p.em, node, p.ends, p.links);
                LaneArrowUtils.Collect(p.em, node, p.ends, p.links, p.arrows);

                writes.Clear();
                resets.Clear();
                SkipReason? skip = null;
                int items = 0, satisfied = 0;
                for (int k = 0; k < 2 && skip == null; k++)
                {
                    Entity incoming = k == 0 ? before : after;
                    Entity onward = k == 0 ? after : before;
                    bool edgeEnd = p.em.GetComponentData<Edge>(incoming).m_End == node;
                    int source = -1, target = -1;
                    for (int e = 0; e < p.ends.Count; e++)
                    {
                        if (source < 0 && p.ends[e].isSource && p.ends[e].edge == incoming && p.ends[e].edgeEnd == edgeEnd) source = e;
                        if (target < 0 && !p.ends[e].isSource && p.ends[e].edge == onward) target = e;
                    }
                    if (source < 0 || target < 0) continue;
                    if (LaneArrowUtils.Direction(p.ends, source, target, out _) == far) { skip = SkipReason.RouteTurns; break; }

                    for (int l = 0; l < p.arrows.Count; l++)
                    {
                        var lane = p.arrows[l];
                        var end = p.ends[lane.end];
                        if (end.edge != incoming || end.edgeEnd != edgeEnd || (lane.available & far) == 0) continue;
                        bool ok = (lane.current & far) == 0;
                        items++;
                        if (ok)
                        {
                            satisfied++;
                            if (lane.isSet) resets.Add(lane.end);
                            continue;
                        }
                        if (lane.locked) { skip = SkipReason.Connectors; break; }
                        var directions = lane.current & ~far;
                        if (directions == ArrowDirection.None)
                        {
                            if ((lane.available & ArrowDirection.Forward) != 0) directions = ArrowDirection.Forward;
                            else if ((lane.available & near) != 0) directions = near;
                            else { skip = SkipReason.NoLaneLeft; break; }
                        }
                        writes.Add((lane.end, directions));
                    }
                }
                if (skip != null)
                {
                    p.Skip(skip.Value);
                    continue;
                }
                switch (p.mode)
                {
                    case Mode.Check:
                        p.items += items;
                        p.satisfied += satisfied;
                        break;
                    case Mode.Apply:
                        for (int w = 0; w < writes.Count; w++) LaneArrowUtils.Set(p.em, node, p.ends[writes[w].end], writes[w].directions);
                        if (writes.Count > 0) p.report.junctions.Add(node);
                        break;
                    case Mode.Remove:
                        for (int r = 0; r < resets.Count; r++)
                        {
                            if (LaneArrowUtils.ResetLane(p.em, node, p.ends[resets[r]])) p.report.junctions.Add(node);
                        }
                        break;
                }
            }
        }

        // Stay in lane inside the ring: at each junction of the ring, every lane coming round
        // the ring that only goes on round it is tied to the lane at the same place on the
        // ring's next road. A lane the game also lets out into a side road keeps the game's
        // connections, so every exit stays reachable. Only where the ring has as many lanes
        // after the junction as before it, and at least two.
        private static void StayInLane(Pass p)
        {
            if (!p.Available(LaneConnectorToolSystem.kToolKey)) return;
            var sources = new List<int>();
            var targets = new List<int>();
            var one = new List<LaneEnd>(1);
            var none = new List<LaneEnd>();
            for (int i = 0; i < p.junctions.Count; i++)
            {
                Entity node = p.junctions[i];
                if (!RouteUtils.EdgesAt(p.route, node, out Entity before, out Entity after) || before == after) continue;
                if (!LaneConnectorUtils.CollectLaneEnds(p.em, node, p.ends))
                {
                    p.Skip(LaneConnectorUtils.GetState(p.em, node) == ConnectorNodeState.Roundabout ? SkipReason.Roundabout : SkipReason.NotEligible);
                    continue;
                }
                LaneConnectorUtils.CollectLinks(p.em, node, p.ends, p.links);

                sources.Clear();
                Entity incoming = Entity.Null;
                for (int e = 0; e < p.ends.Count; e++)
                {
                    if (!p.ends[e].isSource || (p.ends[e].edge != before && p.ends[e].edge != after)) continue;
                    if (incoming == Entity.Null) incoming = p.ends[e].edge;
                    if (p.ends[e].edge == incoming) sources.Add(e);
                }
                if (incoming == Entity.Null) continue;
                Entity onward = incoming == before ? after : before;
                targets.Clear();
                for (int e = 0; e < p.ends.Count; e++)
                {
                    if (!p.ends[e].isSource && p.ends[e].edge == onward) targets.Add(e);
                }
                if (sources.Count < 2) { if (p.Writing) p.Skip(SkipReason.OneLane); continue; }
                if (sources.Count != targets.Count) { p.Skip(SkipReason.LaneCounts); continue; }

                // Left to right across the ring, both sides the same way.
                float3 heading = float3.zero;
                for (int s = 0; s < sources.Count; s++) heading += p.ends[sources[s]].direction;
                float2 right = math.normalizesafe(new float2(heading.z, -heading.x));
                float2 origin = p.ends[sources[0]].position.xz;
                var ends = p.ends;
                sources.Sort((a, b) => math.dot(ends[a].position.xz - origin, right).CompareTo(math.dot(ends[b].position.xz - origin, right)));
                targets.Sort((a, b) => math.dot(ends[a].position.xz - origin, right).CompareTo(math.dot(ends[b].position.xz - origin, right)));

                for (int s = 0; s < sources.Count; s++)
                {
                    int source = sources[s];
                    bool exits = false;
                    for (int l = 0; l < p.links.Count && !exits; l++)
                        exits = p.links[l].source == source && !p.links[l].forbidden && ends[p.links[l].target].edge != onward;
                    if (exits) continue;
                    var sourceEnd = ends[source];
                    var targetEnd = ends[targets[s]];
                    bool tied = LaneConnectorUtils.IsConnected(p.em, node, sourceEnd, targetEnd);
                    switch (p.mode)
                    {
                        case Mode.Check:
                            p.Item(tied);
                            break;
                        case Mode.Apply:
                            if (tied) break;
                            one.Clear();
                            one.Add(targetEnd);
                            if (LaneConnectorUtils.SetLaneTargets(p.em, node, sourceEnd, one)) p.report.junctions.Add(node);
                            break;
                        case Mode.Remove:
                            if (LaneConnectorUtils.SetLaneTargets(p.em, node, sourceEnd, none)) p.report.junctions.Add(node);
                            break;
                    }
                }
            }
        }

        // No parking on the ring's roads, both sides.
        private static void Parking(Pass p)
        {
            if (!p.Available(ParkingRestrictionToolSystem.kToolKey)) return;
            for (int i = 0; i < p.route.edges.Count; i++)
            {
                Entity edge = p.route.edges[i];
                if (!ParkingRestrictionUtils.CollectSides(p.em, edge, p.sides)) continue;
                // Set reads the sides again into its own list.
                for (int s = 0; s < p.sides.Count; s++)
                {
                    var side = p.sides[s];
                    switch (p.mode)
                    {
                        case Mode.Check:
                            p.Item(side.banned);
                            break;
                        case Mode.Apply:
                            if (!side.banned && ParkingRestrictionUtils.Set(p.em, edge, side.side, true, p.sidesScratch)) p.report.roads.Add(edge);
                            break;
                        case Mode.Remove:
                            if (side.banned && ParkingRestrictionUtils.Set(p.em, edge, side.side, false, p.sidesScratch)) p.report.roads.Add(edge);
                            break;
                    }
                }
            }
        }

        private static void RingSpeed(Pass p)
        {
            if (!p.Available(SpeedLimitToolSystem.kToolKey) || p.ctx.ringSpeed <= 0f) return;
            for (int i = 0; i < p.route.edges.Count; i++)
            {
                Entity edge = p.route.edges[i];
                bool has = HasWholeRoadLimit(p.em, edge, p.ctx.ringSpeed);
                switch (p.mode)
                {
                    case Mode.Check:
                        p.Item(has);
                        break;
                    case Mode.Apply:
                        if (!has && SpeedLimitUtils.SetEdge(p.em, edge, p.ctx.ringSpeed)) p.report.roads.Add(edge);
                        break;
                    case Mode.Remove:
                        if (p.em.HasBuffer<SpeedLimit>(edge) && SpeedLimitUtils.SetEdge(p.em, edge, null)) p.report.roads.Add(edge);
                        break;
                }
            }
        }

        private static bool HasWholeRoadLimit(EntityManager em, Entity edge, float speed)
        {
            if (!em.HasBuffer<SpeedLimit>(edge)) return false;
            var limits = em.GetBuffer<SpeedLimit>(edge, isReadOnly: true);
            return limits.Length == 1 && limits[0].lane == SpeedLimit.kWholeRoad && math.abs(limits[0].speed - speed) < kSameSpeed;
        }

        /// <summary>
        /// The ring's speed from its radius, by the speed-radius relation of NCHRP Report 672
        /// (Roundabouts: An Informational Guide, 2nd edition, 2010) for a circulating roadway
        /// that slopes outwards (superelevation -0.02): V = 8.6164 R^0.3673, V in km/h, R in
        /// metres. The result is taken as the number on the sign, as the Speed Limits tool
        /// labels speeds, and rounded down to a speed its window offers in the player's unit
        /// (the lowest it offers when the formula is below every one). Offered only when that
        /// is below the own speed of every road of the ring. <paramref name="display"/> is the
        /// value in the player's unit.
        /// </summary>
        public static bool TryGetRingSpeed(EntityManager em, Route route, bool mph, bool naSigns, out float metresPerSecond, out int display)
        {
            metresPerSecond = 0f;
            display = 0;
            if (!RouteUtils.IsOneWayRing(em, route)) return false;
            float radius = RouteUtils.RingRadius(em, route);
            if (radius <= 1f) return false;
            float signKmh = 8.6164f * math.pow(radius, 0.3673f);
            // A displayed km/h is metres per second times 1.8 (SpeedUnits).
            display = SpeedUnits.RoundDownOffered(signKmh / 1.8f, mph, naSigns);
            metresPerSecond = SpeedUnits.FromDisplay(display, mph, naSigns);
            for (int i = 0; i < route.edges.Count; i++)
            {
                if (RouteUtils.TryGetOwnSpeed(em, route.edges[i], out float own) && metresPerSecond >= own - kSameSpeed) return false;
            }
            return true;
        }

        // Every rule of the tools on the route's roads and at the nodes it passes through.
        // At the two ends of an open route only the crossing flags kept on the route's own
        // roads go; the rest of those junctions belongs to other roads. Traffic lights stay.
        private static void ClearRules(Pass p)
        {
            var em = p.em;
            bool connectors = p.Available(LaneConnectorToolSystem.kToolKey);
            bool arrows = p.Available(LaneArrowToolSystem.kToolKey);
            bool signs = p.Available(PrioritySignToolSystem.kToolKey);
            bool rules = p.Available(JunctionRestrictionToolSystem.kToolKey);
            bool speeds = p.Available(SpeedLimitToolSystem.kToolKey);
            bool parking = p.Available(ParkingRestrictionToolSystem.kToolKey);
            bool vehicles = p.Available(VehicleRestrictionToolSystem.kToolKey);
            bool write = p.mode == Mode.Apply;

            p.route.InteriorNodes(p.nodes);
            for (int i = 0; i < p.nodes.Count; i++)
            {
                Entity node = p.nodes[i];
                if (!em.HasBuffer<ConnectedEdge>(node)) continue;
                int found = 0;
                if (connectors && LaneConnectorUtils.HasConnectors(em, node)) { found++; if (write) LaneConnectorUtils.Reset(em, node); }
                if (arrows && em.HasBuffer<LaneArrow>(node)) { found++; if (write) LaneArrowUtils.Reset(em, node); }
                if (signs && em.HasBuffer<PrioritySign>(node)) { found++; if (write) PrioritySignUtils.Reset(em, node); }
                if (rules && em.HasBuffer<JunctionRule>(node)) { found++; if (write) JunctionRuleUtils.Reset(em, node); }
                if (rules && HasCrossingChange(p, node)) { found++; if (write) CrosswalkUtils.Reset(em, node, p.ctx.leftHandTraffic); }
                p.items += found;
                if (found > 0) p.report.junctions.Add(node);
            }
            if (rules && !p.route.closed)
            {
                for (int k = 0; k < 2; k++)
                {
                    Entity node = k == 0 ? p.route.First : p.route.Last;
                    Entity edge = k == 0 ? p.route.edges[0] : p.route.edges[p.route.edges.Count - 1];
                    var state = CrosswalkUtils.GetState(em, node, edge, p.ctx.leftHandTraffic);
                    if (state != CrossingState.Banned && state != CrossingState.Added) continue;
                    p.items++;
                    p.report.roads.Add(edge);
                    if (write) CrosswalkUtils.Toggle(em, node, edge, p.ctx.leftHandTraffic);
                }
            }
            for (int i = 0; i < p.route.edges.Count; i++)
            {
                Entity edge = p.route.edges[i];
                int found = 0;
                if (speeds && em.HasBuffer<SpeedLimit>(edge)) { found++; if (write) SpeedLimitUtils.SetEdge(em, edge, null); }
                if (parking && em.HasComponent<ParkingBan>(edge)) { found++; if (write) ParkingRestrictionUtils.Clear(em, edge); }
                if (vehicles && em.HasBuffer<VehicleRestriction>(edge)) { found++; if (write) VehicleRestrictionUtils.Clear(em, edge); }
                p.items += found;
                if (found > 0) p.report.roads.Add(edge);
            }
        }

        private static bool HasCrossingChange(Pass p, Entity node)
        {
            var connected = p.em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                var state = CrosswalkUtils.GetState(p.em, node, connected[i].m_Edge, p.ctx.leftHandTraffic);
                if (state == CrossingState.Banned || state == CrossingState.Added) return true;
            }
            return false;
        }

        // The junctions' traffic lights back to the game: a manual setting or timed program
        // goes, and so does the choice made with Toggle Traffic Lights (or the game's own road
        // tools, which store it in the same flags). With Timed Traffic Lights switched off a
        // junction with a program is left as it is.
        private static void ClearLights(Pass p)
        {
            var em = p.em;
            bool programs = p.ctx.available != null && p.ctx.available(TimedTrafficLightToolSystem.kToolKey);
            bool write = p.mode == Mode.Apply;
            p.route.InteriorNodes(p.nodes);
            for (int i = 0; i < p.nodes.Count; i++)
            {
                Entity node = p.nodes[i];
                bool program = TrafficLightProgramUtils.HasProgram(em, node);
                if (program && !programs)
                {
                    if (!p.report.partsOff.Contains(TimedTrafficLightToolSystem.kToolKey)) p.report.partsOff.Add(TimedTrafficLightToolSystem.kToolKey);
                    if (p.Writing) p.Skip(SkipReason.ProgramKept);
                    continue;
                }
                bool choice = em.HasComponent<TrafficLightChoice>(node)
                    || (em.HasComponent<Upgraded>(node)
                        && (em.GetComponentData<Upgraded>(node).m_Flags.m_General
                            & (Game.Prefabs.CompositionFlags.General.TrafficLights | Game.Prefabs.CompositionFlags.General.RemoveTrafficLights)) != 0);
                if (!program && !choice) continue;
                p.items++;
                p.report.junctions.Add(node);
                if (!write) continue;
                if (program) TrafficLightProgramUtils.Remove(em, node);
                TrafficLightUtils.ResetToDefault(em, node);
            }
        }
    }
}
