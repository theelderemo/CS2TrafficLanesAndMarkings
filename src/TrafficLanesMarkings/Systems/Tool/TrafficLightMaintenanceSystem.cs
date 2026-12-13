using Colossal.Logging;
using Game;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// City-wide traffic light actions from the mod's options page. Today: "remove all
    /// traffic lights". The request is queued and carried out on this system's next update,
    /// because an options button runs outside the frame phase where roads may be changed.
    /// It writes the game's flags only and records no choice per junction: whether lights
    /// come back at a junction that is rebuilt later is the "automatically add traffic
    /// lights" policy's business.
    /// </summary>
    public partial class TrafficLightMaintenanceSystem : GameSystemBase
    {
        private static readonly ILog log = Mod.log;

        private EntityQuery _lightsQuery;
        private bool _removeAllRequested;

        /// <summary>Asks for every plain traffic light on the map to be removed. Level
        /// crossings keep their signals: the game does not allow them to be switched off.</summary>
        public static void RequestRemoveAll()
        {
            var system = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TrafficLightMaintenanceSystem>();
            if (system == null) { log.Warn("TrafficLightMaintenanceSystem not found — cannot remove traffic lights"); return; }
            system._removeAllRequested = true;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            _lightsQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<TrafficLights>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnUpdate()
        {
            if (!_removeAllRequested) return;
            _removeAllRequested = false;

            int removed = 0, kept = 0;
            // SetLights adds components, so the query result is copied before the loop.
            using var nodes = _lightsQuery.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (TrafficLightUtils.GetState(EntityManager, nodes[i]) == JunctionLightState.On
                    && TrafficLightUtils.SetLights(EntityManager, nodes[i], on: false, remember: false))
                    removed++;
                else
                    kept++;
            }
            log.Info($"remove all traffic lights: {removed} junctions switched off, {kept} left alone (level crossings and other fixed signals)");
        }
    }
}
