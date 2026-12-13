using System.Collections.Generic;
using Colossal.Logging;
using Colossal.Mathematics;
using Game;
using Game.City;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.Prefabs;
using TrafficLanesMarkings.Utilities;
using CarLane = Game.Net.CarLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// The markings TLM derives from the traffic rules (todo.md section 6), painted on junctions
    /// in automatic mode (<see cref="MarkingNodeSettings"/>) while the "Markings from traffic
    /// rules" option is on:
    ///
    ///   - a stop line across an incoming lane that has to stop (stop sign or traffic lights),
    ///     and shark teeth across one that has to yield, but only where the game paints
    ///     nothing: its own pass draws these from the same lane flags, on lanes whose prefab
    ///     hosts a crossing marking with RequireStop / RequireYield. The placement is the game's
    ///     (SecondaryLaneSystem, crossing lanes): the node-side cap of the edge, moved by the
    ///     marking prefab's position offset, from the lane's right corner to its left;
    ///   - a solid line from the second row of dots to the junction on every divider between
    ///     two incoming lanes, where lane changing inside the junction is banned as an
    ///     exception to a city policy that allows it.
    ///
    /// Items are worked out one frame after a junction is rebuilt (the lane flags then come
    /// from the rebuilt lanes) and whenever its marking settings or hand-drawn lines change; a
    /// hand-drawn line in the same place wins. They are painted with the line style clones,
    /// owned by the node and tagged <see cref="TLMAutoLink"/>, like hand-drawn lines, and never
    /// written to the node's saved buffers.
    ///
    /// Also: after a load, junctions that already carried hand-drawn markings are set to
    /// manual once, and untagged copies of automatic and fill sublanes the save brought back
    /// are removed; a change to a road's parking ban has the road's markings redrawn, so
    /// CustomSecondaryLaneSystem can leave out the parallel parking lines on a banned side.
    /// </summary>
    public partial class AutoMarkingSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        // Junctions worked out per frame; a load queues every junction of the city.
        private const int kNodesPerFrame = 256;
        // Two banks of slots, so a changed item never shares PathNodes with the one it replaces
        // while both exist in the same frame.
        private const int kSlotsPerBank = 1024;
        private const int kMaxItems = kSlotsPerBank / 3;
        // A hand-drawn line counts as being in the same place when it passes this close to an
        // automatic item's ends and middle.
        private const float kHandDrawnCoverM = 0.75f;
        // Neighbouring incoming lanes closer than this share a divider.
        private const float kTouchingLanesM = 0.75f;

        private struct Item
        {
            public MarkingStyle style;
            public Bezier4x3 curve;
            public int Hash
            {
                get
                {
                    var h = Fnv1a.Create();
                    h.Add((int)style);
                    h.Add((int)math.round(curve.a.x * 20f)); h.Add((int)math.round(curve.a.z * 20f));
                    h.Add((int)math.round(curve.d.x * 20f)); h.Add((int)math.round(curve.d.z * 20f));
                    h.Add((int)math.round((curve.a.y + curve.d.y) * 10f));
                    return h.Value32;
                }
            }
        }

        private readonly Dictionary<Entity, List<Item>> _items = new Dictionary<Entity, List<Item>>();
        private readonly Dictionary<Entity, int> _bank = new Dictionary<Entity, int>();
        // Junction -> frame it was queued in; worked out from the next frame on.
        private readonly Dictionary<Entity, int> _dirty = new Dictionary<Entity, int>();
        private readonly Dictionary<Entity, RoadSides> _bans = new Dictionary<Entity, RoadSides>();
        private int _frame;
        private bool _loadPending;
        private bool _diffPending;
        private int _countAfterPass = -1;
        private bool _lastOn = true;
        private bool _lastParkingFollow = true;
        private int _lastCityVersion = -1;
        private int _lastBanOrderVersion = -1;

        private EntityQuery _junctions;
        private EntityQuery _updatedNodes;
        private EntityQuery _updatedEdges;
        private EntityQuery _ourLanes;
        private EntityQuery _changedSettings;
        private EntityQuery _changedLines;
        private EntityQuery _changedSegments;
        private EntityQuery _changedOffsets;
        private EntityQuery _rulesNodes;
        private EntityQuery _bannedEdges;
        private EntityQuery _changedBans;
        private EntityQuery _handDrawnNodes;
        private EntityQuery _untaggedSecondary;

        private PrefabSystem _prefabSystem;
        private EdgeLineCloneSystem _edgeLineSys;
        private CityConfigurationSystem _cityConfig;

        // Scratch, reused.
        private readonly List<(float f, float hw, bool incoming)> _capLanes = new List<(float, float, bool)>(16);
        private readonly List<Bezier4x3> _handDrawn = new List<Bezier4x3>(16);
        private readonly List<(float3 a, float3 b, float2 tangent)> _crossings = new List<(float3, float3, float2)>(8);

        /// <summary>The global "Markings from traffic rules" option.</summary>
        public static bool GlobalOn => Mod.Settings == null || Mod.Settings.AutoMarkingsEnabled;

        /// <summary>Parallel parking lines are left out on banned sides: the option is on and the
        /// bans apply (Parking Restrictions is not switched off for the city, the same test
        /// ParkingBanSystem stands aside on).</summary>
        public static bool ParkingLinesFollowBans => GlobalOn && CitySettingsSystem.IsOn(Feature.ParkingRestrictions);

        protected override void OnCreate()
        {
            base.OnCreate();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            _edgeLineSys = World.GetOrCreateSystemManaged<EdgeLineCloneSystem>();
            _cityConfig = World.GetOrCreateSystemManaged<CityConfigurationSystem>();

            var notTempDeleted = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() };
            _junctions = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<ConnectedEdge>() },
                None = notTempDeleted,
            });
            _updatedNodes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Updated>() },
                None = notTempDeleted,
            });
            _updatedEdges = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Updated>() },
                None = notTempDeleted,
            });
            _ourLanes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TLMAutoLink>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
            });
            // Change-filtered queries need component sets of their own (see the segment emission).
            _changedSettings = ChangedQuery(ComponentType.ReadOnly<MarkingNodeSettings>());
            _changedLines = ChangedQuery(ComponentType.ReadOnly<MarkingLine>());
            _changedSegments = ChangedQuery(ComponentType.ReadOnly<MarkingSegment>());
            _changedOffsets = ChangedQuery(ComponentType.ReadOnly<MarkingPointOffset>());
            _changedBans = ChangedQuery(ComponentType.ReadOnly<ParkingBan>());
            _rulesNodes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<JunctionRule>(), ComponentType.ReadOnly<Node>() },
                None = notTempDeleted,
            });
            _bannedEdges = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<ParkingBan>(), ComponentType.ReadOnly<Edge>() },
                None = notTempDeleted,
            });
            _handDrawnNodes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>() },
                Any = new[] { ComponentType.ReadOnly<MarkingLine>(), ComponentType.ReadOnly<MarkingArea>() },
                None = new[] { ComponentType.ReadOnly<MarkingNodeSettings>(), ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _untaggedSecondary = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Game.Net.SecondaryLane>(), ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Owner>() },
                None = new[]
                {
                    ComponentType.ReadOnly<TLMAutoLink>(), ComponentType.ReadOnly<TLMFillLink>(), ComponentType.ReadOnly<TLMSegmentLink>(),
                    ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>(),
                },
            });
        }

        private EntityQuery ChangedQuery(ComponentType watched)
        {
            var q = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { watched },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            q.SetChangedVersionFilter(watched);
            return q;
        }

        protected override void OnGameLoaded(Colossal.Serialization.Entities.Context serializationContext)
        {
            base.OnGameLoaded(serializationContext);
            // Entity indices are reused between saves.
            _items.Clear();
            _bank.Clear();
            _dirty.Clear();
            _bans.Clear();
            _loadPending = true;
            _diffPending = true;
            _lastBanOrderVersion = -1;
            _lastCityVersion = -1;
        }

        protected override void OnUpdate()
        {
            _frame++;
            bool on = GlobalOn;

            if (_loadPending)
            {
                _loadPending = false;
                MigrateHandDrawnJunctions();
                SweepUntaggedCopies();
                if (on) QueueAll();
                _lastOn = on;
                _lastParkingFollow = ParkingLinesFollowBans;
            }

            if (on != _lastOn)
            {
                _lastOn = on;
                log.Info($"auto-markings: {(on ? "on" : "off")}");
                if (on) QueueAll();
                else { _items.Clear(); _dirty.Clear(); }
                _diffPending = true;
            }

            bool parkingFollow = ParkingLinesFollowBans;
            if (parkingFollow != _lastParkingFollow)
            {
                _lastParkingFollow = parkingFollow;
                // Parking lines on banned sides come back, or go, with the road's redraw.
                using var banned = _bannedEdges.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < banned.Length; i++) EntityManager.MarkUpdated(banned[i]);
            }

            WatchParkingBans();
            if (on)
            {
                QueueChanged();
                ProcessDirty();
            }

            if (_diffPending || _ourLanes.CalculateEntityCount() != _countAfterPass)
                Diff();
        }

        /// <summary>Nodes that carried hand-drawn markings before junctions had a mode start as
        /// manual, so nothing is painted on top of existing work. The tool stores Automatic on
        /// a node it draws on first, so this only meets older junctions.</summary>
        private void MigrateHandDrawnJunctions()
        {
            int migrated = 0;
            using var nodes = _handDrawnNodes.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                bool hasLines = EntityManager.HasBuffer<MarkingLine>(nodes[i]) && EntityManager.GetBuffer<MarkingLine>(nodes[i], isReadOnly: true).Length > 0;
                bool hasAreas = EntityManager.HasBuffer<MarkingArea>(nodes[i]) && EntityManager.GetBuffer<MarkingArea>(nodes[i], isReadOnly: true).Length > 0;
                if (!hasLines && !hasAreas) continue;
                EntityManager.AddComponentData(nodes[i], new MarkingNodeSettings { autoMode = MarkingAutoMode.Manual });
                migrated++;
            }
            if (migrated > 0) log.Info($"auto-markings: {migrated} junction(s) with hand-drawn markings set to manual");
        }

        /// <summary>The game saves our sublanes but not their tags (TLMAutoLink, TLMFillLink).
        /// A junction without hand-drawn lines is not rebuilt after a load, so its copies would
        /// stay and pile up save after save: every node-owned secondary lane in the automatic or
        /// fill slot range without a tag is removed once.</summary>
        private void SweepUntaggedCopies()
        {
            int removed = 0;
            using var lanes = _untaggedSecondary.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < lanes.Length; i++)
            {
                var owner = EntityManager.GetComponentData<Owner>(lanes[i]).m_Owner;
                if (!EntityManager.HasComponent<Node>(owner)) continue;
                int slot = EntityManager.GetComponentData<Lane>(lanes[i]).m_StartNode.GetLaneIndex();
                if (slot < MarkingSublanes.kAutoSlotBase || slot >= MarkingSublanes.kLineSlotBase) continue;
                EntityManager.AddComponent<Deleted>(lanes[i]);
                removed++;
            }
            if (removed > 0) log.Info($"auto-markings: removed {removed} untagged automatic or fill sublane(s) restored by the save");
        }

        private void QueueAll()
        {
            using var nodes = _junctions.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
                if (EntityManager.GetBuffer<ConnectedEdge>(nodes[i], isReadOnly: true).Length >= 2) _dirty[nodes[i]] = _frame;
        }

        private void QueueNow(Entity node)
        {
            // Worked out this frame: nothing about the lanes changed.
            if (!_dirty.TryGetValue(node, out int stamp) || stamp >= _frame) _dirty[node] = _frame - 1;
        }

        /// <summary>Junctions whose lanes are being rebuilt this frame (worked out on the next,
        /// when the lane flags are current), and junctions whose marking settings or hand-drawn
        /// lines changed (worked out now).</summary>
        private void QueueChanged()
        {
            using (var nodes = _updatedNodes.ToEntityArray(Allocator.Temp))
                for (int i = 0; i < nodes.Length; i++) _dirty[nodes[i]] = _frame;
            using (var edges = _updatedEdges.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < edges.Length; i++)
                {
                    var e = EntityManager.GetComponentData<Edge>(edges[i]);
                    _dirty[e.m_Start] = _frame;
                    _dirty[e.m_End] = _frame;
                }
            }
            QueueChangedNow(_changedSettings);
            QueueChangedNow(_changedLines);
            QueueChangedNow(_changedSegments);
            QueueChangedNow(_changedOffsets);

            // Policies and feature switches decide the solid approach lines.
            if (CitySettingsSystem.Version != _lastCityVersion)
            {
                _lastCityVersion = CitySettingsSystem.Version;
                using var nodes = _rulesNodes.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < nodes.Length; i++) QueueNow(nodes[i]);
            }
        }

        private void QueueChangedNow(EntityQuery query)
        {
            if (query.IsEmpty) return;
            using var nodes = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (EntityManager.HasComponent<Node>(nodes[i]))
                {
                    QueueNow(nodes[i]);
                }
                else if (EntityManager.HasComponent<Edge>(nodes[i]))
                {
                    // Lines drawn on a road win over the automatic items of its two junctions.
                    var ends = EntityManager.GetComponentData<Edge>(nodes[i]);
                    QueueNow(ends.m_Start);
                    QueueNow(ends.m_End);
                }
            }
        }

        private readonly List<Entity> _ready = new List<Entity>(kNodesPerFrame);

        private void ProcessDirty()
        {
            if (_dirty.Count == 0) return;
            _ready.Clear();
            foreach (var kv in _dirty)
            {
                if (kv.Value >= _frame) continue;
                _ready.Add(kv.Key);
                if (_ready.Count >= kNodesPerFrame) break;
            }
            for (int i = 0; i < _ready.Count; i++)
            {
                Entity node = _ready[i];
                if (!EntityManager.Exists(node) || EntityManager.HasComponent<Deleted>(node) || !EntityManager.HasComponent<Node>(node))
                {
                    _dirty.Remove(node);
                    if (_items.Remove(node)) _diffPending = true;
                    continue;
                }
                var items = new List<Item>();
                if (!Compute(node, items))
                {
                    // A road is not ready yet (the first frames after a load): try again.
                    _dirty[node] = _frame;
                    continue;
                }
                _dirty.Remove(node);
                bool had = _items.TryGetValue(node, out var old);
                if (items.Count == 0)
                {
                    if (had) { _items.Remove(node); _diffPending = true; }
                    continue;
                }
                if (had && SameItems(old, items)) continue;
                _items[node] = items;
                _bank[node] = _bank.TryGetValue(node, out int b) ? 1 - b : 0;
                _diffPending = true;
            }
        }

        private static bool SameItems(List<Item> a, List<Item> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].Hash != b[i].Hash) return false;
            return true;
        }

        /// <summary>Works out the junction's items. False when a connected road exists but has
        /// no geometry yet.</summary>
        private bool Compute(Entity node, List<Item> items)
        {
            if (EntityManager.HasComponent<Temp>(node)) return true;
            if (EntityManager.HasComponent<MarkingNodeSettings>(node)
                && EntityManager.GetComponentData<MarkingNodeSettings>(node).autoMode == MarkingAutoMode.Manual)
                return true;
            var connected = EntityManager.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            if (connected.Length < 2) return true;
            for (int i = 0; i < connected.Length; i++)
                if (MarkingEndpointExtractor.IsEdgeAliveButUnready(EntityManager, connected[i].m_Edge)) return false;

            CollectHandDrawn(node);
            for (int i = 0; i < connected.Length; i++)
                AddHandDrawn(connected[i].m_Edge);
            bool isNA = MarkingSublanes.IsNATheme(_prefabSystem, _cityConfig);
            float3 stopOffset = PositionOffset(MarkingStyle.StopLine, isNA);
            float3 yieldOffset = PositionOffset(MarkingStyle.SharkTeeth, isNA);
            bool laneChangeLines = CitySettingsSystem.IsOn(Feature.JunctionRestrictions)
                && CitySettingsSystem.IsSet(PolicyId.LaneChange)
                && EntityManager.HasBuffer<JunctionRule>(node)
                && JunctionRuleUtils.IsJunction(EntityManager, node);
            List<MarkingEndpoint> dots = null;

            // A copy: ConnectedEdge must not be held across the structural-change-free reads
            // below either way, and the buffer is short.
            var edges = new Entity[connected.Length];
            for (int i = 0; i < connected.Length; i++) edges[i] = connected[i].m_Edge;
            foreach (var edge in edges)
            {
                if (!EntityManager.HasComponent<Edge>(edge) || !EntityManager.HasComponent<EdgeGeometry>(edge)) continue;
                if (!EntityManager.HasBuffer<SubLane>(edge)) continue;
                var ends = EntityManager.GetComponentData<Edge>(edge);
                bool atStart = ends.m_Start == node;
                if (!atStart && ends.m_End != node) continue;

                AddCrossings(edge, atStart, stopOffset, yieldOffset, items);

                if (laneChangeLines && (JunctionRuleUtils.Get(EntityManager, node, edge) & JunctionRuleFlags.NoLaneChange) != 0)
                {
                    dots ??= MarkingEndpointExtractor.Extract(EntityManager, node);
                    AddApproachLines(edge, atStart, dots, items);
                }
            }

            // A hand-drawn line in the same place wins.
            for (int i = items.Count - 1; i >= 0; i--)
                if (CoveredByHandDrawn(items[i].curve)) items.RemoveAt(i);
            if (items.Count > kMaxItems) items.RemoveRange(kMaxItems, items.Count - kMaxItems);
            return true;
        }

        private float3 PositionOffset(MarkingStyle style, bool isNA)
        {
            Entity prefab = _edgeLineSys.GetCloneEntity(style, isNA);
            return prefab != Entity.Null && EntityManager.HasComponent<SecondaryLaneData>(prefab)
                ? EntityManager.GetComponentData<SecondaryLaneData>(prefab).m_PositionOffset
                : float3.zero;
        }

        /// <summary>Stop lines and shark teeth across the incoming lanes of one approach that
        /// have to stop or yield but whose lane prefab hosts no such crossing marking, so the
        /// game paints nothing there (SecondaryLaneSystem: the RequireStop / RequireYield
        /// entries of the lane's SecondaryNetLane buffer, drawn when the lane carries Stop,
        /// TrafficLights or LevelCrossing, resp. Yield). Level crossings are left to the game.
        /// Placed as the game places its own: on the node-side cap, moved by the marking's
        /// position offset, from the lane's right corner to its left; neighbouring lanes are
        /// joined into one line as the game joins its crossing lanes (AddCrossingLane).</summary>
        private void AddCrossings(Entity edge, bool atStart, float3 stopOffset, float3 yieldOffset, List<Item> items)
        {
            var geom = EntityManager.GetComponentData<EdgeGeometry>(edge);
            // The game's cap lines: start cap from its right point to its left, end cap from
            // left to right (SecondaryLaneSystem.UpdateLanes).
            Line3 cap = atStart
                ? new Line3(geom.m_Start.m_Right.a, geom.m_Start.m_Left.a)
                : new Line3(geom.m_End.m_Left.d, geom.m_End.m_Right.d);
            float2 capNormal = MathUtils.Right(math.normalizesafe(cap.b.xz - cap.a.xz));
            float nodeDelta = atStart ? 0f : 1f;

            for (int kind = 0; kind < 2; kind++)
            {
                bool stop = kind == 0;
                float3 off = stop ? stopOffset : yieldOffset;
                Line3 line = cap;
                line.xz += capNormal * off.z + MathUtils.Right(capNormal) * off.x;
                line.y += off.y;

                _crossings.Clear();
                var subLanes = EntityManager.GetBuffer<SubLane>(edge, isReadOnly: true);
                for (int i = 0; i < subLanes.Length; i++)
                {
                    Entity lane = subLanes[i].m_SubLane;
                    if (!EntityManager.HasComponent<CarLane>(lane) || !EntityManager.HasComponent<EdgeLane>(lane)) continue;
                    if (EntityManager.HasComponent<MasterLane>(lane) || EntityManager.HasComponent<Game.Net.SecondaryLane>(lane)) continue;
                    if (EntityManager.GetComponentData<EdgeLane>(lane).m_EdgeDelta.y != nodeDelta) continue;
                    var flags = EntityManager.GetComponentData<CarLane>(lane).m_Flags;
                    if ((flags & CarLaneFlags.LevelCrossing) != 0) continue;
                    bool wants = stop
                        ? (flags & (CarLaneFlags.Stop | CarLaneFlags.TrafficLights)) != 0
                        : (flags & CarLaneFlags.Yield) != 0 && (flags & (CarLaneFlags.Stop | CarLaneFlags.TrafficLights)) == 0;
                    if (!wants) continue;
                    Entity prefab = EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab;
                    if (GameHostsCrossing(prefab, stop ? SecondaryNetLaneFlags.RequireStop : SecondaryNetLaneFlags.RequireYield)) continue;

                    var curve = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
                    float width = EntityManager.HasComponent<NetLaneData>(prefab) ? EntityManager.GetComponentData<NetLaneData>(prefab).m_Width : 3f;
                    float2 tangent = math.normalizesafe(MathUtils.EndTangent(curve).xz);
                    float3 left = curve.d, right = curve.d;
                    left.xz += MathUtils.Left(tangent) * (width * 0.5f);
                    right.xz += MathUtils.Right(tangent) * (width * 0.5f);
                    if (!MathUtils.Intersect(line.xz, new Line2(right.xz, right.xz + tangent), out float2 tr)) continue;
                    if (!MathUtils.Intersect(line.xz, new Line2(left.xz, left.xz + tangent), out float2 tl)) continue;
                    JoinCrossing(MathUtils.Position(line, tr.x), MathUtils.Position(line, tl.x), tangent);
                }
                for (int c = 0; c < _crossings.Count; c++)
                {
                    items.Add(new Item
                    {
                        style = stop ? MarkingStyle.StopLine : MarkingStyle.SharkTeeth,
                        curve = NetUtils.StraightCurve(_crossings[c].a, _crossings[c].b),
                    });
                }
            }
        }

        /// <summary>The game's AddCrossingLane: a piece that starts or ends within 1 m of
        /// another joins it.</summary>
        private void JoinCrossing(float3 start, float3 end, float2 tangent)
        {
            bool joined = true;
            while (joined)
            {
                joined = false;
                for (int i = 0; i < _crossings.Count; i++)
                {
                    var c = _crossings[i];
                    if (math.distancesq(c.b, start) < 1f) { start = c.a; _crossings.RemoveAt(i); joined = true; break; }
                    if (math.distancesq(c.a, end) < 1f) { end = c.b; _crossings.RemoveAt(i); joined = true; break; }
                }
            }
            _crossings.Add((start, end, tangent));
        }

        private bool GameHostsCrossing(Entity lanePrefab, SecondaryNetLaneFlags require)
        {
            if (!EntityManager.HasBuffer<SecondaryNetLane>(lanePrefab)) return false;
            var hosted = EntityManager.GetBuffer<SecondaryNetLane>(lanePrefab, isReadOnly: true);
            for (int i = 0; i < hosted.Length; i++)
            {
                var f = hosted[i].m_Flags;
                if ((f & SecondaryNetLaneFlags.Crossing) != 0 && (f & require) != 0) return true;
            }
            return false;
        }

        /// <summary>Solid lines on the dividers between incoming lanes of one approach, from the
        /// second row of dots (8 m back) to the dot at the junction.</summary>
        private void AddApproachLines(Entity edge, bool atStart, List<MarkingEndpoint> dots, List<Item> items)
        {
            var geom = EntityManager.GetComponentData<EdgeGeometry>(edge);
            float3 left = atStart ? geom.m_Start.m_Left.a : geom.m_End.m_Left.d;
            float3 right = atStart ? geom.m_Start.m_Right.a : geom.m_End.m_Right.d;
            float2 span = (right - left).xz;
            float spanLen = math.length(span);
            if (spanLen < 0.5f) return;
            float nodeDelta = atStart ? 0f : 1f;

            _capLanes.Clear();
            var subLanes = EntityManager.GetBuffer<SubLane>(edge, isReadOnly: true);
            for (int i = 0; i < subLanes.Length; i++)
            {
                Entity lane = subLanes[i].m_SubLane;
                if (!EntityManager.HasComponent<CarLane>(lane) || !EntityManager.HasComponent<EdgeLane>(lane)) continue;
                if (EntityManager.HasComponent<MasterLane>(lane) || EntityManager.HasComponent<Game.Net.SecondaryLane>(lane)) continue;
                var delta = EntityManager.GetComponentData<EdgeLane>(lane).m_EdgeDelta;
                bool incoming = delta.y == nodeDelta;
                if (!incoming && delta.x != nodeDelta) continue;
                var curve = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
                float3 p = incoming ? curve.d : curve.a;
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab;
                float width = EntityManager.HasComponent<NetLaneData>(prefab) ? EntityManager.GetComponentData<NetLaneData>(prefab).m_Width : 3f;
                _capLanes.Add((math.dot((p - left).xz, span) / (spanLen * spanLen), width * 0.5f / spanLen, incoming));
            }
            _capLanes.Sort((a, b) => a.f.CompareTo(b.f));

            for (int i = 0; i + 1 < _capLanes.Count; i++)
            {
                var a = _capLanes[i];
                var b = _capLanes[i + 1];
                if (!a.incoming || !b.incoming) continue;
                float edgeA = a.f + a.hw, edgeB = b.f - b.hw;
                if ((edgeB - edgeA) * spanLen > kTouchingLanesM) continue;
                float boundary = (edgeA + edgeB) * 0.5f;

                int best = -1;
                float bestDist = kTouchingLanesM / spanLen;
                for (int d = 0; d < dots.Count; d++)
                {
                    if (dots[d].edge != edge || dots[d].gapIndex >= 1000) continue;
                    float f = math.dot((dots[d].position - left).xz, span) / (spanLen * spanLen);
                    float dist = math.abs(f - boundary);
                    if (dist < bestDist) { bestDist = dist; best = d; }
                }
                if (best < 0) continue;
                int setbackGap = 2000 + dots[best].gapIndex;
                for (int d = 0; d < dots.Count; d++)
                {
                    if (dots[d].edge != edge || dots[d].gapIndex != setbackGap) continue;
                    items.Add(new Item { style = MarkingStyle.Solid, curve = NetUtils.StraightCurve(dots[d].position, dots[best].position) });
                    break;
                }
            }
        }

        /// <summary>The visible pieces of the node's hand-drawn lines.</summary>
        private void CollectHandDrawn(Entity node)
        {
            _handDrawn.Clear();
            AddHandDrawn(node);
        }

        /// <summary>Adds the visible pieces of the hand-drawn lines of <paramref name="node"/>:
        /// a junction, or a road whose own lines may lie where an automatic item of its junction
        /// would go.</summary>
        private void AddHandDrawn(Entity node)
        {
            if (!EntityManager.HasBuffer<MarkingLine>(node) || !EntityManager.HasBuffer<MarkingSegment>(node)) return;
            var lines = EntityManager.GetBuffer<MarkingLine>(node, isReadOnly: true);
            if (lines.Length == 0) return;
            var segs = EntityManager.GetBuffer<MarkingSegment>(node, isReadOnly: true);
            var endpoints = MarkingEndpointExtractor.Extract(EntityManager, node);
            var curves = new Bezier4x3?[lines.Length];
            for (int i = 0; i < lines.Length; i++)
                if (MarkingCurveBuilder.TryBuild(endpoints, lines[i], out var bez)) curves[i] = bez;
            for (int s = 0; s < segs.Length; s++)
            {
                var seg = segs[s];
                if (!seg.visible || seg.lineIndex < 0 || seg.lineIndex >= lines.Length) continue;
                if (!(curves[seg.lineIndex] is Bezier4x3 full)) continue;
                _handDrawn.Add(MathUtils.Cut(full, new float2(seg.tStart, seg.tEnd)));
            }
        }

        private bool CoveredByHandDrawn(Bezier4x3 curve)
        {
            if (_handDrawn.Count == 0) return false;
            return NearHandDrawn(MathUtils.Position(curve, 0.1f))
                && NearHandDrawn(MathUtils.Position(curve, 0.5f))
                && NearHandDrawn(MathUtils.Position(curve, 0.9f));
        }

        private bool NearHandDrawn(float3 p)
        {
            for (int i = 0; i < _handDrawn.Count; i++)
            {
                if (MathUtils.Distance(_handDrawn[i].xz, p.xz, out _) < kHandDrawnCoverM) return true;
            }
            return false;
        }

        /// <summary>A change to an edge's parking ban has its markings redrawn, so the parallel
        /// parking lines go from, or come back to, the banned side (CustomSecondaryLaneSystem).
        /// Bans are set and lifted by Parking Restrictions through its utility, which does not
        /// touch markings.</summary>
        private void WatchParkingBans()
        {
            int order = EntityManager.GetComponentOrderVersion<ParkingBan>();
            if (order == _lastBanOrderVersion && _changedBans.IsEmpty) return;
            bool first = _lastBanOrderVersion < 0;
            _lastBanOrderVersion = order;

            var seen = new HashSet<Entity>();
            using (var edges = _bannedEdges.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < edges.Length; i++)
                {
                    var sides = EntityManager.GetComponentData<ParkingBan>(edges[i]).sides;
                    seen.Add(edges[i]);
                    if (_bans.TryGetValue(edges[i], out var before) && before == sides) continue;
                    _bans[edges[i]] = sides;
                    if (!first && ParkingLinesFollowBans) EntityManager.MarkUpdated(edges[i]);
                }
            }
            var lifted = new List<Entity>();
            foreach (var edge in _bans.Keys)
                if (!seen.Contains(edge)) lifted.Add(edge);
            for (int i = 0; i < lifted.Count; i++)
            {
                _bans.Remove(lifted[i]);
                if (ParkingLinesFollowBans && EntityManager.Exists(lifted[i]) && EntityManager.HasComponent<Edge>(lifted[i])
                    && !EntityManager.HasComponent<Deleted>(lifted[i]))
                    EntityManager.MarkUpdated(lifted[i]);
            }
        }

        /// <summary>Keeps one sublane per wanted item: creates the missing, deletes the rest.</summary>
        private void Diff()
        {
            _diffPending = false;
            var wanted = new Dictionary<(Entity, int, int), (Item item, int hash)>();
            var gone = new List<Entity>();
            foreach (var kv in _items)
            {
                if (!EntityManager.Exists(kv.Key) || EntityManager.HasComponent<Deleted>(kv.Key)) { gone.Add(kv.Key); continue; }
                int bank = _bank.TryGetValue(kv.Key, out int b) ? b : 0;
                for (int i = 0; i < kv.Value.Count; i++)
                    wanted[(kv.Key, i, bank)] = (kv.Value[i], kv.Value[i].Hash);
            }
            for (int i = 0; i < gone.Count; i++) { _items.Remove(gone[i]); _bank.Remove(gone[i]); }

            var ecb = new EntityCommandBuffer(Allocator.Temp);
            int deleted = 0, created = 0;
            using (var existing = _ourLanes.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    var link = EntityManager.GetComponentData<TLMAutoLink>(existing[i]);
                    var key = (link.node, link.itemIndex, link.bank);
                    if (wanted.TryGetValue(key, out var w) && w.hash == link.hash) { wanted.Remove(key); continue; }
                    ecb.AddComponent<Deleted>(existing[i]);
                    deleted++;
                }
            }

            if (wanted.Count > 0)
            {
                bool isNA = MarkingSublanes.IsNATheme(_prefabSystem, _cityConfig);
                if (!MarkingSublanes.TryResolveStylePrefab(EntityManager, _edgeLineSys, MarkingStyle.Solid, isNA, out var solidPair))
                {
                    _diffPending = true;
                }
                else
                {
                    var prefabByStyle = new Dictionary<MarkingStyle, (Entity prefab, EntityArchetype arch)> { [MarkingStyle.Solid] = solidPair };
                    foreach (var entry in wanted)
                    {
                        var (node, index, bank) = entry.Key;
                        var item = entry.Value.item;
                        if (!prefabByStyle.TryGetValue(item.style, out var pair))
                        {
                            if (!MarkingSublanes.TryResolveStylePrefab(EntityManager, _edgeLineSys, item.style, isNA, out pair)) pair = solidPair;
                            prefabByStyle[item.style] = pair;
                        }
                        int slot = MarkingSublanes.kAutoSlotBase + bank * kSlotsPerBank + index * 3;
                        Entity e = MarkingSublanes.Spawn(ecb, pair.arch, pair.prefab, node, (ushort)slot, item.curve);
                        ecb.AddComponent(e, new TLMAutoLink { node = node, itemIndex = index, bank = bank, hash = entry.Value.hash });
                        created++;
                    }
                }
            }

            ecb.Playback(EntityManager);
            ecb.Dispose();
            _countAfterPass = _ourLanes.CalculateEntityCount();
            if (created > 0 || deleted > 0)
                log.Debug($"auto-markings: +{created} created, -{deleted} deleted ({_items.Count} junction(s) with items)");
        }
    }
}
