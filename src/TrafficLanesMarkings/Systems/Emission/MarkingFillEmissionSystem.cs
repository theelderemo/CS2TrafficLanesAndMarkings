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
using TrafficLanesMarkings.Systems.Prefabs;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// Paints the areas whose fill is a line pattern (stripes, grid, chevron; see
    /// <see cref="MarkingFillKind"/>): one SecondaryLane sublane per stripe and draw pass, tagged
    /// <see cref="TLMFillLink"/>, in the area's line style. The stripes come from
    /// <see cref="MarkingFillGeometry"/> clipped to the area's resolved outline
    /// (<see cref="MarkingAreaPiece"/>), so this is the hand-drawn line path
    /// (<see cref="MarkingSegmentEmissionSystem"/>) with computed curves: the same clones, the
    /// same owner, the same way of being replaced. MarkingAreaEmissionSystem leaves these areas
    /// out.
    ///
    /// The diff compares keys only, like the segment emission. Whatever changes a stripe's
    /// geometry also marks the node Updated (the area topology rebuild, the panel's fill
    /// commands), CustomSecondaryLaneSystem then deletes the node's lanes, ours included, and
    /// they are spawned again on the next frame from the new outline.
    /// </summary>
    public partial class MarkingFillEmissionSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        // PathNode slots (see MarkingSublanes): 1024 per area, 9 per stripe (three passes of
        // three). Areas from index 14 on would leave the fill range, as would stripe 113 on.
        private const int kSlotsPerArea = 1024;
        private const int kMaxFillAreas = 14;
        private const int kMaxStripesPerArea = 113;

        private EntityQuery _nodesWithAreas;
        private EntityQuery _ourSubLanes;
        private EntityQuery _changedAreas;
        private EntityQuery _changedPieces;
        private int _countAfterPass = -1;
        private bool _passPending = true;
        private readonly HashSet<(Entity, int)> _overflowWarned = new HashSet<(Entity, int)>();
        private readonly List<float3> _ring = new List<float3>(32);
        private readonly List<(float3 a, float3 b)> _stripes = new List<(float3, float3)>(64);
        private PrefabSystem _prefabSystem;
        private EdgeLineCloneSystem _edgeLineSys;
        private CityConfigurationSystem _cityConfig;

        protected override void OnCreate()
        {
            base.OnCreate();
            _prefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            _edgeLineSys = World.GetOrCreateSystemManaged<EdgeLineCloneSystem>();
            _cityConfig = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            _nodesWithAreas = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<MarkingArea>(), ComponentType.ReadOnly<MarkingAreaPiece>() },
                // Junction nodes, and edges for markings along a road.
                Any = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Edge>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _ourSubLanes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TLMFillLink>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
            });
            // A change-filtered query needs a component set of its own (see the segment emission).
            _changedAreas = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<MarkingArea>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _changedAreas.SetChangedVersionFilter(ComponentType.ReadOnly<MarkingArea>());
            _changedPieces = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<MarkingAreaPiece>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            _changedPieces.SetChangedVersionFilter(ComponentType.ReadOnly<MarkingAreaPiece>());
        }

        protected override void OnGameLoaded(Colossal.Serialization.Entities.Context serializationContext)
        {
            base.OnGameLoaded(serializationContext);
            _passPending = true;
            _overflowWarned.Clear();
        }

        protected override void OnUpdate()
        {
            if (!_passPending && _changedAreas.IsEmpty && _changedPieces.IsEmpty
                && _ourSubLanes.CalculateEntityCount() == _countAfterPass)
                return;
            _passPending = false;

            // Wanted stripes with their curve and style.
            var wanted = new Dictionary<(Entity, int, int, int), (Bezier4x3 curve, MarkingStyle style)>();
            using (var nodes = _nodesWithAreas.ToEntityArray(Allocator.Temp))
            {
                for (int n = 0; n < nodes.Length; n++)
                    CollectWanted(nodes[n], wanted);
            }

            var ecb = new EntityCommandBuffer(Allocator.Temp);
            int deleted = 0;
            using (var existing = _ourSubLanes.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    var link = EntityManager.GetComponentData<TLMFillLink>(existing[i]);
                    if (wanted.Remove((link.node, link.areaIndex, link.stripeIndex, link.passIndex))) continue;
                    ecb.AddComponent<Deleted>(existing[i]);
                    deleted++;
                }
            }

            int created = 0;
            if (wanted.Count > 0)
            {
                bool isNA = MarkingSublanes.IsNATheme(_prefabSystem, _cityConfig);
                if (!MarkingSublanes.TryResolveStylePrefab(EntityManager, _edgeLineSys, MarkingStyle.Solid, isNA, out var solidPair))
                {
                    _passPending = true;
                }
                else
                {
                    var prefabByStyle = new Dictionary<MarkingStyle, (Entity prefab, EntityArchetype arch)> { [MarkingStyle.Solid] = solidPair };
                    foreach (var entry in wanted)
                    {
                        var (node, areaIndex, stripe, pass) = entry.Key;
                        var style = entry.Value.style;
                        if (!prefabByStyle.TryGetValue(style, out var pair))
                        {
                            if (!MarkingSublanes.TryResolveStylePrefab(EntityManager, _edgeLineSys, style, isNA, out pair)) pair = solidPair;
                            prefabByStyle[style] = pair;
                        }
                        int slot = MarkingSublanes.kFillSlotBase + areaIndex * kSlotsPerArea + (stripe * 3 + pass) * 3;
                        Entity e = MarkingSublanes.Spawn(ecb, pair.arch, pair.prefab, node, (ushort)slot, entry.Value.curve);
                        ecb.AddComponent(e, new TLMFillLink { node = node, areaIndex = areaIndex, stripeIndex = stripe, passIndex = pass });
                        created++;
                    }
                }
            }

            ecb.Playback(EntityManager);
            ecb.Dispose();
            _countAfterPass = _ourSubLanes.CalculateEntityCount();
            if (created > 0 || deleted > 0)
                log.Debug($"fill-emission: +{created} created, -{deleted} deleted");
        }

        private void CollectWanted(Entity node, Dictionary<(Entity, int, int, int), (Bezier4x3, MarkingStyle)> wanted)
        {
            if (!EntityManager.HasBuffer<MarkingAreaPieceVertex>(node)) return;
            var areas = EntityManager.GetBuffer<MarkingArea>(node, isReadOnly: true);
            var pieces = EntityManager.GetBuffer<MarkingAreaPiece>(node, isReadOnly: true);
            var verts = EntityManager.GetBuffer<MarkingAreaPieceVertex>(node, isReadOnly: true);
            for (int p = 0; p < pieces.Length; p++)
            {
                var pd = pieces[p];
                if (!pd.visible || pd.vertexCount < 3) continue;
                if (pd.areaIndex < 0 || pd.areaIndex >= areas.Length) continue;
                var ad = areas[pd.areaIndex];
                if (!ad.visible || !IsLineFill(ad.fillKind)) continue;
                if (pd.areaIndex >= kMaxFillAreas)
                {
                    if (_overflowWarned.Add((node, pd.areaIndex)))
                        log.Warn($"fill-emission node#{node.Index}: area {pd.areaIndex} has a line fill, but only the first {kMaxFillAreas} areas of a junction can — not drawn");
                    continue;
                }

                _ring.Clear();
                for (int v = 0; v < pd.vertexCount; v++)
                {
                    int idx = pd.firstVertex + v;
                    if (idx < 0 || idx >= verts.Length) { _ring.Clear(); break; }
                    _ring.Add(verts[idx].position);
                }
                if (_ring.Count < 3) continue;
                MarkingFillGeometry.Build(_ring, ad.fillKind, ad.fillAngleDeg, ad.fillSpacingM, _stripes);

                var style = (MarkingStyle)ad.fillLineStyle;
                int passes = math.min(3, style.DrawPasses());
                int count = _stripes.Count;
                if (count > kMaxStripesPerArea)
                {
                    if (_overflowWarned.Add((node, pd.areaIndex)))
                        log.Warn($"fill-emission node#{node.Index}: area {pd.areaIndex} needs {count} stripes, {kMaxStripesPerArea} are drawn — widen the spacing");
                    count = kMaxStripesPerArea;
                }
                for (int s = 0; s < count; s++)
                {
                    var (a, b) = _stripes[s];
                    var curve = NetUtils.StraightCurve(a, b);
                    for (int pass = 0; pass < passes; pass++)
                        wanted[(node, pd.areaIndex, s, pass)] = (curve, style);
                }
            }
        }

        /// <summary>True for the kinds this system paints; unknown values are surfaces.</summary>
        public static bool IsLineFill(MarkingFillKind kind)
            => kind == MarkingFillKind.Stripes || kind == MarkingFillKind.Grid || kind == MarkingFillKind.Chevron;
    }
}
