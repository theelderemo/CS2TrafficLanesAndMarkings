using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Logging;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using PedestrianLane = Game.Net.PedestrianLane;
using SubLane = Game.Net.SubLane;

namespace TrafficLanesMarkings.Systems.Emission
{
    /// <summary>
    /// Makes "hide crosswalk paint" (<see cref="MarkingApproach"/>) hide the paint. The game
    /// paints a crosswalk with the crosswalk lane's own mesh, and does not draw a lane tagged
    /// <see cref="Overridden"/> (PreCullingSystem gives it the debug layer only). This system
    /// keeps that tag in line with the switch on every crosswalk lane of a junction: tagged
    /// when the road the lane crosses (<see cref="CrosswalkPaint"/>) has the switch on, not
    /// tagged otherwise. Nothing else of the lane is touched: its prefab, its flags and what
    /// path-finding, pedestrians and vehicles read stay as the game built them.
    ///
    /// It runs on junctions that are being rebuilt (Updated; every edit of the switch, a
    /// reset, a paste, a preset and an import tag the node), after the lanes exist again: the
    /// game keeps a lane that did not change, with its tag, so the tag is removed as well as
    /// added. And once after a load, on every junction with a MarkingApproach buffer, for
    /// cities saved before this system existed.
    ///
    /// A changed lane is handled as the game's own Game.Net.OverrideSystem handles a covered
    /// fence (its lines 457-468): the tag and Updated through ModificationBarrier5, and the
    /// lane's entry in the lane search tree rewritten, because Game.Net.SearchSystem has
    /// already run this frame and the camera culling reads that entry's layers. Modification5,
    /// registered after the game's systems of the phase. Main thread, and it only does
    /// anything on frames where a junction is rebuilt.
    /// </summary>
    public partial class CrosswalkPaintSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private struct Change
        {
            public Entity lane;
            public bool hide;
        }

        private EntityQuery _updatedNodes;
        private EntityQuery _approachNodes;
        private EntityQuery _taggedCrosswalks;
        private ModificationBarrier5 _barrier;
        private Game.Net.SearchSystem _netSearchSystem;
        private ToolSystem _toolSystem;
        private bool _loadPending;
        private readonly List<Change> _changes = new List<Change>();

        private BufferLookup<SubLane> _subLanes;
        private BufferLookup<ConnectedEdge> _connectedEdges;
        private BufferLookup<MarkingApproach> _approaches;
        private ComponentLookup<PedestrianLane> _pedestrianLanes;
        private ComponentLookup<Curve> _curves;
        private ComponentLookup<Edge> _edges;
        private ComponentLookup<EdgeGeometry> _edgeGeometries;
        private ComponentLookup<Overridden> _overridden;
        private ComponentLookup<Deleted> _deleted;
        private ComponentLookup<Owner> _owners;
        private ComponentLookup<PrefabRef> _prefabRefs;
        private ComponentLookup<NetLaneGeometryData> _laneGeometries;
        private ComponentLookup<NetData> _netData;
        private ComponentLookup<NetGeometryData> _netGeometryData;

        protected override void OnCreate()
        {
            base.OnCreate();
            _barrier = World.GetOrCreateSystemManaged<ModificationBarrier5>();
            _netSearchSystem = World.GetOrCreateSystemManaged<Game.Net.SearchSystem>();
            _toolSystem = World.GetOrCreateSystemManaged<ToolSystem>();

            var notTempDeleted = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() };
            _updatedNodes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<SubLane>(), ComponentType.ReadOnly<Updated>() },
                None = notTempDeleted,
            });
            _approachNodes = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<SubLane>(), ComponentType.ReadOnly<MarkingApproach>() },
                None = notTempDeleted,
            });
            // The game tags fences only (Game.Net.OverrideSystem), so a tagged pedestrian lane
            // is one of ours.
            _taggedCrosswalks = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<PedestrianLane>(), ComponentType.ReadOnly<Overridden>() },
                None = notTempDeleted,
            });

            _subLanes = GetBufferLookup<SubLane>(isReadOnly: true);
            _connectedEdges = GetBufferLookup<ConnectedEdge>(isReadOnly: true);
            _approaches = GetBufferLookup<MarkingApproach>(isReadOnly: true);
            _pedestrianLanes = GetComponentLookup<PedestrianLane>(isReadOnly: true);
            _curves = GetComponentLookup<Curve>(isReadOnly: true);
            _edges = GetComponentLookup<Edge>(isReadOnly: true);
            _edgeGeometries = GetComponentLookup<EdgeGeometry>(isReadOnly: true);
            _overridden = GetComponentLookup<Overridden>(isReadOnly: true);
            _deleted = GetComponentLookup<Deleted>(isReadOnly: true);
            _owners = GetComponentLookup<Owner>(isReadOnly: true);
            _prefabRefs = GetComponentLookup<PrefabRef>(isReadOnly: true);
            _laneGeometries = GetComponentLookup<NetLaneGeometryData>(isReadOnly: true);
            _netData = GetComponentLookup<NetData>(isReadOnly: true);
            _netGeometryData = GetComponentLookup<NetGeometryData>(isReadOnly: true);
        }

        protected override void OnGameLoaded(Colossal.Serialization.Entities.Context serializationContext)
        {
            base.OnGameLoaded(serializationContext);
            _loadPending = true;
        }

        protected override void OnUpdate()
        {
            bool loaded = _loadPending;
            _loadPending = false;
            if (!loaded && _updatedNodes.IsEmptyIgnoreFilter) return;
            // No junction has a setting and no crosswalk carries the tag: nothing to add and
            // nothing to remove, in a city that does not use the switch.
            if (_approachNodes.IsEmptyIgnoreFilter && _taggedCrosswalks.IsEmptyIgnoreFilter) return;

            // Read on the main thread below: the jobs of this frame that write the node's lane
            // list and the lanes (the lane references systems of 4B and 5) have to be done.
            CompleteDependency();
            _subLanes.Update(this);
            _connectedEdges.Update(this);
            _approaches.Update(this);
            _pedestrianLanes.Update(this);
            _curves.Update(this);
            _edges.Update(this);
            _edgeGeometries.Update(this);
            _overridden.Update(this);
            _deleted.Update(this);
            _owners.Update(this);
            _prefabRefs.Update(this);
            _laneGeometries.Update(this);
            _netData.Update(this);
            _netGeometryData.Update(this);

            _changes.Clear();
            Collect(_updatedNodes, skipUpdated: false);
            // Junctions rebuilt in the frame of the load are in the first list already.
            if (loaded) Collect(_approachNodes, skipUpdated: true);
            if (_changes.Count == 0) return;

            Apply();
            _changes.Clear();
        }

        /// <summary>Every crosswalk lane of the query's junctions whose tag is not what the
        /// switch of the road it crosses says.</summary>
        private void Collect(EntityQuery query, bool skipUpdated)
        {
            using var nodes = query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                Entity node = nodes[i];
                if (skipUpdated && EntityManager.HasComponent<Updated>(node)) continue;
                if (!_subLanes.TryGetBuffer(node, out var subLanes)) continue;
                bool hasSettings = _approaches.TryGetBuffer(node, out var approaches) && approaches.Length > 0;
                bool hasRoads = _connectedEdges.TryGetBuffer(node, out var connected);
                for (int j = 0; j < subLanes.Length; j++)
                {
                    Entity lane = subLanes[j].m_SubLane;
                    if (!_pedestrianLanes.TryGetComponent(lane, out var pedestrian) || (pedestrian.m_Flags & PedestrianLaneFlags.Crosswalk) == 0) continue;
                    if (_deleted.HasComponent(lane)) continue;
                    bool hide = false;
                    if (hasSettings && hasRoads && _curves.TryGetComponent(lane, out var curve))
                    {
                        float2 middle = MathUtils.Position(curve.m_Bezier, 0.5f).xz;
                        Entity crossed = CrosswalkPaint.CrossedRoad(node, middle, connected, ref _edges, ref _edgeGeometries);
                        hide = CrosswalkPaint.IsHidden(approaches, crossed);
                    }
                    if (hide != _overridden.HasComponent(lane)) _changes.Add(new Change { lane = lane, hide = hide });
                }
            }
        }

        private void Apply()
        {
            EntityCommandBuffer commands = _barrier.CreateCommandBuffer();
            bool editor = _toolSystem.actionMode.IsEditor();
            // Written here, so every job that reads or writes the tree has to be done first.
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = _netSearchSystem.GetLaneSearchTree(readOnly: false, out JobHandle treeJobs);
            treeJobs.Complete();

            int hidden = 0;
            for (int i = 0; i < _changes.Count; i++)
            {
                Entity lane = _changes[i].lane;
                bool hide = _changes[i].hide;
                commands.AddComponent<Updated>(lane);
                if (hide)
                {
                    commands.AddComponent<Overridden>(lane);
                    hidden++;
                }
                else
                {
                    commands.RemoveComponent<Overridden>(lane);
                }
                if (TryGetTreeMask(lane, hide, editor, out BoundsMask mask) && tree.TryGet(lane, out QuadTreeBoundsXZ bounds))
                {
                    bounds.m_Mask = (bounds.m_Mask & ~(BoundsMask.AllLayers | BoundsMask.NotOverridden)) | mask;
                    tree.Update(lane, bounds);
                }
            }
            log.Debug($"crosswalk paint: {hidden} crosswalk lane(s) hidden, {_changes.Count - hidden} shown again");
        }

        /// <summary>The part of a lane's search tree mask that depends on the tag, as
        /// Game.Net.SearchSystem and Game.Net.OverrideSystem.AddTreeAction work it out: nothing
        /// when the lane is tagged, "not overridden" and the mesh's layers when it is not. False
        /// for a lane without a mesh, whose entry does not depend on the tag.</summary>
        private bool TryGetTreeMask(Entity lane, bool hide, bool editor, out BoundsMask mask)
        {
            mask = default;
            if (!_prefabRefs.TryGetComponent(lane, out PrefabRef prefabRef) || !_laneGeometries.TryGetComponent(prefabRef.m_Prefab, out NetLaneGeometryData geometry)) return false;
            if (hide) return true;
            mask = BoundsMask.NotOverridden;
            if (_curves.TryGetComponent(lane, out Curve curve) && curve.m_Length > 0.1f)
            {
                _owners.TryGetComponent(lane, out Owner owner);
                MeshLayer layers = Game.Net.SearchSystem.GetLayers(owner, default, editor ? geometry.m_EditorLayers : geometry.m_GameLayers,
                    ref _prefabRefs, ref _netData, ref _netGeometryData);
                mask |= CommonUtils.GetBoundsMask(layers);
            }
            return true;
        }
    }
}
