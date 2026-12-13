using System.Collections.Generic;
using Colossal.Logging;
using Game;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Signals
{
    /// <summary>
    /// Keeps traffic light programs valid when their junction changes. Runs on junctions with
    /// a program that the game is rebuilding (Updated) or removing (Deleted):
    ///
    ///   - the junction lost its lights (Toggle Traffic Lights, the game's road tools, a
    ///     policy, "remove all") or became a level crossing: the program goes;
    ///   - a road was removed (or split, which replaces the edge): the lights stored for it
    ///     go, with one log line; a program left with nothing green goes too;
    ///   - a road was added: it is red in every step until the player sets it, one log line;
    ///   - a group whose leader went is led by its first remaining member.
    ///
    /// Modification5: after NetComponentsSystem (Modification4) has added or removed the
    /// node's TrafficLights and the lanes are rebuilt, before the Cleanup that destroys
    /// what is Deleted. Main thread, and only on frames where such a junction changes.
    /// Nothing here touches lanes.
    /// </summary>
    public partial class TrafficLightProgramValidationSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private EntityQuery _changedQuery;
        private EntityQuery _allQuery;
        private readonly List<SignalApproach> _approaches = new List<SignalApproach>();
        private readonly HashSet<Entity> _roads = new HashSet<Entity>();
        private readonly HashSet<Entity> _dropped = new HashSet<Entity>();

        protected override void OnCreate()
        {
            base.OnCreate();
            _changedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TrafficLightProgram>() },
                Any = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Deleted>() },
                None = new[] { ComponentType.ReadOnly<Temp>() },
            });
            _allQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TrafficLightProgram>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            RequireForUpdate(_changedQuery);
        }

        protected override void OnUpdate()
        {
            using (var changed = _changedQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < changed.Length; i++)
                {
                    Entity node = changed[i];
                    if (EntityManager.HasComponent<Deleted>(node)) continue;
                    Validate(node);
                }
            }
            RepairGroups();
        }

        private void Validate(Entity node)
        {
            var em = EntityManager;
            if (!TrafficLightProgramUtils.CanHaveProgram(em, node))
            {
                TrafficLightProgramUtils.Remove(em, node, "the junction has no traffic lights of its own any more");
                return;
            }

            _roads.Clear();
            var connected = em.GetBuffer<ConnectedEdge>(node, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (!em.HasComponent<Edge>(edge) || em.HasComponent<Deleted>(edge)) continue;
                var ends = em.GetComponentData<Edge>(edge);
                if (ends.m_Start == node || ends.m_End == node) _roads.Add(edge);
            }

            _dropped.Clear();
            bool anyGreen = false;
            var lights = em.GetBuffer<TrafficLightStepLight>(node);
            for (int i = lights.Length - 1; i >= 0; i--)
            {
                if (!_roads.Contains(lights[i].edge))
                {
                    _dropped.Add(lights[i].edge);
                    lights.RemoveAt(i);
                }
                else if (lights[i].step != TrafficLightProgram.kSnapshotStep && lights[i].green != SignalMovements.None)
                {
                    anyGreen = true;
                }
            }

            var program = em.GetComponentData<TrafficLightProgram>(node);
            if (_dropped.Count > 0)
            {
                log.Info($"traffic light program at node {node.Index}: {_dropped.Count} road(s) removed or replaced, their lights dropped");
                if (!anyGreen)
                {
                    TrafficLightProgramUtils.Remove(em, node, "no light is green in any step after a road changed");
                    return;
                }
            }
            int roads = _roads.Count;
            if (roads > program.approachCount && program.approachCount > 0)
                log.Info($"traffic light program at node {node.Index}: {roads - program.approachCount} road(s) added, red in every step until set");
            if (program.approachCount != roads)
            {
                program.approachCount = (byte)System.Math.Min(255, roads);
                em.SetComponentData(node, program);
            }
        }

        /// <summary>A member whose leader is gone, has no program or follows someone else
        /// itself: the members of that old leader are regrouped under the first of them.</summary>
        private void RepairGroups()
        {
            var em = EntityManager;
            using var nodes = _allQuery.ToEntityArray(Allocator.Temp);
            var heirs = new Dictionary<Entity, Entity>();
            for (int i = 0; i < nodes.Length; i++)
            {
                Entity node = nodes[i];
                var program = em.GetComponentData<TrafficLightProgram>(node);
                Entity leader = program.leader;
                if (leader == Entity.Null) continue;
                bool valid = leader != node && em.Exists(leader) && !em.HasComponent<Deleted>(leader)
                             && em.HasComponent<TrafficLightProgram>(leader)
                             && em.GetComponentData<TrafficLightProgram>(leader).leader == Entity.Null;
                if (valid) continue;
                if (heirs.TryGetValue(leader, out Entity heir))
                {
                    program.leader = heir;
                }
                else
                {
                    heirs[leader] = node;
                    program.leader = Entity.Null;
                    log.Info($"traffic light group of node {leader.Index}: now led by node {node.Index}");
                }
                em.SetComponentData(node, program);
            }
        }
    }
}
