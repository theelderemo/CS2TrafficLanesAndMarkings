using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Keeps the rules stored on edges (<see cref="SpeedLimit"/>, <see cref="ParkingBan"/>,
    /// <see cref="VehicleRestriction"/>) in step with the roads.
    ///
    /// Split: when a road is cut by a new junction, the game deletes the edge and creates two
    /// new ones, copying the components it knows (GenerateEdgesSystem.SplitEdge) and nothing
    /// of a mod's. The deleted edge and its pieces exist together for this one frame, so the
    /// rules are copied here: to every new edge of the same road type that lies on the
    /// deleted edge's curve.
    ///
    /// Upgrade: an edge keeps its entity when the road is replaced by another type, so a
    /// whole-road rule stays; rules for single lanes are dropped when the lane layout changed.
    ///
    /// Runs before <see cref="CustomLaneSystem"/> in the same phase, so the lanes of the
    /// pieces are built with the rules already in place.
    /// </summary>
    public partial class SegmentRuleSystem : GameSystemBase
    {
        private const float kOnCurveDistance = 1f;
        private const float kOnCurveHeight = 2f;

        private EntityQuery _updatedQuery;
        private EntityQuery _deletedQuery;
        private EntityQuery _createdQuery;
        private readonly List<SpeedLimit> _scratch = new List<SpeedLimit>();
        private readonly List<VehicleRestriction> _restrictionScratch = new List<VehicleRestriction>();

        protected override void OnCreate()
        {
            base.OnCreate();
            _updatedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<SpeedLimit>(), ComponentType.ReadOnly<VehicleRestriction>(), ComponentType.ReadOnly<MarkingEdgeLine>(), ComponentType.ReadOnly<MarkingRoadSettings>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            _deletedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Deleted>() },
                Any = new[] { ComponentType.ReadOnly<SpeedLimit>(), ComponentType.ReadOnly<ParkingBan>(), ComponentType.ReadOnly<VehicleRestriction>(), ComponentType.ReadOnly<MarkingEdgeLine>(), ComponentType.ReadOnly<MarkingOverride>(), ComponentType.ReadOnly<MarkingRoadSettings>() },
                None = new[] { ComponentType.ReadOnly<Temp>() },
            });
            _createdQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Curve>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnUpdate()
        {
            if (!_deletedQuery.IsEmptyIgnoreFilter && !_createdQuery.IsEmptyIgnoreFilter) CarryOver();
            if (!_updatedQuery.IsEmptyIgnoreFilter) DropStale();
        }

        private void CarryOver()
        {
            using var deleted = _deletedQuery.ToEntityArray(Allocator.Temp);
            using var created = _createdQuery.ToEntityArray(Allocator.Temp);
            for (int d = 0; d < deleted.Length; d++)
            {
                Entity old = deleted[d];
                if (!EntityManager.HasComponent<Curve>(old)) continue;
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(old).m_Prefab;
                var oldCurve = EntityManager.GetComponentData<Curve>(old).m_Bezier;

                for (int c = 0; c < created.Length; c++)
                {
                    Entity piece = created[c];
                    if (EntityManager.GetComponentData<PrefabRef>(piece).m_Prefab != prefab) continue;
                    var curve = EntityManager.GetComponentData<Curve>(piece).m_Bezier;
                    if (!IsOn(oldCurve, curve.a, out _) || !IsOn(oldCurve, curve.d, out _)
                        || !IsOn(oldCurve, MathUtils.Position(curve, 0.5f), out float t)) continue;

                    // Lane indices describe the road as seen along the edge, so they only
                    // carry over to a piece that runs the same way.
                    bool sameWay = math.dot(MathUtils.Tangent(oldCurve, t).xz, curve.d.xz - curve.a.xz) > 0f;
                    if (EntityManager.HasBuffer<SpeedLimit>(old) && !EntityManager.HasBuffer<SpeedLimit>(piece))
                    {
                        _scratch.Clear();
                        var source = EntityManager.GetBuffer<SpeedLimit>(old, isReadOnly: true);
                        for (int i = 0; i < source.Length; i++)
                        {
                            if (sameWay || source[i].lane == SpeedLimit.kWholeRoad) _scratch.Add(source[i]);
                        }
                        if (_scratch.Count > 0)
                        {
                            var target = EntityManager.AddBuffer<SpeedLimit>(piece);
                            for (int i = 0; i < _scratch.Count; i++) target.Add(_scratch[i]);
                        }
                    }
                    // The piece's parking lanes are new and tagged Updated, so ParkingBanSystem
                    // flags them at the end of this frame.
                    if (EntityManager.HasComponent<ParkingBan>(old) && !EntityManager.HasComponent<ParkingBan>(piece))
                    {
                        var sides = EntityManager.GetComponentData<ParkingBan>(old).sides;
                        EntityManager.AddComponentData(piece, new ParkingBan { sides = sameWay ? sides : ParkingRestrictionUtils.Flip(sides) });
                    }
                    // Lane indices again: only to a piece that runs the same way. Its lanes
                    // are new, so they reach path-finding with the restriction this frame.
                    if (sameWay && EntityManager.HasBuffer<VehicleRestriction>(old) && !EntityManager.HasBuffer<VehicleRestriction>(piece))
                    {
                        _restrictionScratch.Clear();
                        var source = EntityManager.GetBuffer<VehicleRestriction>(old, isReadOnly: true);
                        for (int i = 0; i < source.Length; i++) _restrictionScratch.Add(source[i]);
                        var target = EntityManager.AddBuffer<VehicleRestriction>(piece);
                        for (int i = 0; i < _restrictionScratch.Count; i++) target.Add(_restrictionScratch[i]);
                    }
                    // The road's settings for the game's lines (marking editor).
                    MarkingEdgeLines.CarryOver(EntityManager, old, piece, sameWay);
                    Mod.log.Debug($"segment rules: carried from edge {old.Index} to its piece {piece.Index}");
                }
            }
        }

        private static bool IsOn(Bezier4x3 curve, float3 point, out float t)
        {
            if (MathUtils.Distance(curve.xz, point.xz, out t) > kOnCurveDistance) return false;
            return math.abs(MathUtils.Position(curve, t).y - point.y) <= kOnCurveHeight;
        }

        private void DropStale()
        {
            using var edges = _updatedQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < edges.Length; i++)
            {
                int removed = SpeedLimitUtils.RemoveStale(EntityManager, edges[i]);
                if (removed > 0)
                    Mod.log.Info($"segment rules: edge {edges[i].Index}: {removed} lane speed limits dropped, the road's lanes changed");
                removed = VehicleRestrictionUtils.RemoveStale(EntityManager, edges[i]);
                if (removed > 0)
                    Mod.log.Info($"segment rules: edge {edges[i].Index}: {removed} vehicle restrictions dropped, the road's lanes changed");
                removed = MarkingEdgeLines.RemoveStale(EntityManager, edges[i]);
                if (removed > 0)
                    Mod.log.Info($"segment rules: edge {edges[i].Index}: {removed} road line markings dropped, the road's lanes changed");
                if (MarkingEdgeLines.RemoveStaleDrawn(EntityManager, edges[i]))
                    Mod.log.Info($"segment rules: edge {edges[i].Index}: lines and fills drawn on the road dropped, the road's lanes changed");
            }
        }
    }
}
