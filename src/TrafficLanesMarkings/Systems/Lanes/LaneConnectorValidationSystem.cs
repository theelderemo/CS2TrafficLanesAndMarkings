using Game;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Lanes
{
    /// <summary>
    /// Keeps lane connectors, lane arrows and priority signs honest when roads change under
    /// them. Connectors and arrows name a lane by its edge and its index in that edge's lane
    /// layout; when the edge is bulldozed, split, replaced or upgraded to another layout, that
    /// name no longer means the lane the player picked, and the entry is dropped. A priority
    /// sign or junction rule names only its road and is dropped when that road no longer meets the junction. Nothing is migrated, as in TM:PE: the lanes it
    /// covered go back to the game's connections.
    ///
    /// Runs on junctions that are being rebuilt this frame, in the same phase as
    /// <see cref="CustomLaneSystem"/> and before it, so the lane system never sees a stale
    /// connector. The road's new composition was assigned one phase earlier (Modification3).
    /// </summary>
    public partial class LaneConnectorValidationSystem : GameSystemBase
    {
        private EntityQuery _updatedQuery;

        protected override void OnCreate()
        {
            base.OnCreate();
            _updatedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<LaneConnector>(), ComponentType.ReadOnly<LaneArrow>(), ComponentType.ReadOnly<PrioritySign>(), ComponentType.ReadOnly<JunctionRule>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            RequireForUpdate(_updatedQuery);
        }

        protected override void OnUpdate()
        {
            using var nodes = _updatedQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                int removed = LaneConnectorUtils.RemoveStale(EntityManager, nodes[i]);
                if (removed > 0)
                    Mod.log.Info($"lane rules: node {nodes[i].Index}: {removed} dropped, their road was removed or its lanes changed");
            }
        }
    }
}
