using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Net;
using Game.Pathfind;
using Game.SceneFlow;
using Game.Simulation;
using TrafficLanesMarkings.Localization;
using TrafficLanesMarkings.Systems.City;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Systems.Lanes;
using TrafficLanesMarkings.Systems.Prefabs;
using TrafficLanesMarkings.Systems.Signals;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Systems.Topology;
using TrafficLanesMarkings.Systems.UI;
#if DEBUG
using TrafficLanesMarkings.Diagnostics;
#endif

namespace TrafficLanesMarkings
{
    /// <summary>
    /// Entry point. Replaces the vanilla <see cref="SecondaryLaneSystem"/> with
    /// <see cref="CustomSecondaryLaneSystem"/> and the vanilla <see cref="LaneSystem"/> with
    /// <see cref="CustomLaneSystem"/>, and registers the prefab clone systems, the tools and
    /// the systems that turn user-drawn lines and fills into game entities.
    /// </summary>
    public class Mod : IMod
    {
        public static ILog log = CreateLog();

        private static ILog CreateLog()
        {
            var logger = LogManager.GetLogger($"{nameof(TrafficLanesMarkings)}.{nameof(Mod)}").SetShowsErrorsInUI(false);
            // By default UnityLogger reopens and closes the file on every write. When an open
            // fails (antivirus or cloud sync holding the file), Open() swallows the error, the
            // writer stays null and the write throws a NullReferenceException outside its
            // IOException catch, so it escapes into whichever system was logging. Keeping the
            // stream open means one open per session.
            logger.keepStreamOpen = true;
            return logger;
        }

        public static TLMSetting Settings { get; private set; }
        // TLMUISystem needs the live instance to resolve the mod's ExecutableAsset path:
        // ModManager indexes assets by mod instance, so a new Mod() would not be found.
        public static Mod Instance { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            Instance = this;
            log.Info(nameof(OnLoad));

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                log.Info($"Current mod asset at {asset.path}");

            // Other mods. By name (ModConflicts.kKnownMods; the original Town Road Lane is the
            // first entry) and by behaviour: a game system TLM replaces that is already
            // disabled belongs to another mod, and two replacements of one system must never
            // run together.
            var world = updateSystem.World;
            ModConflicts.Scan();
            if (ModConflicts.StopAll)
            {
                WarnNotRunning(ModConflicts.StopReason);
                return;
            }
            if (!ModConflicts.IsFree<SecondaryLaneSystem>(world))
            {
                WarnNotRunning("Another mod has already switched off the game's lane-marking system to replace it, and two replacements cannot run together.");
                return;
            }

            // The defaults instance must be created before the live one: every ModSetting ctor
            // registers itself in the static ModSetting.instances[id] map, and the game resolves
            // the id to whichever instance was constructed last.
            var settingDefaults = new TLMSetting(this);
            Settings = new TLMSetting(this);
            // Must run before GetAction() resolves anything, otherwise the ToggleMarkingTool
            // ProxyAction silently never fires. Traffic registers key bindings in the same order.
            Settings.RegisterKeyBindings();
            Settings.RegisterInOptionsUI();
            GameManager.instance.localizationManager.AddSource("en-US", new LocaleEN(Settings));
            AssetDatabase.global.LoadSettings(nameof(TrafficLanesMarkings), Settings, settingDefaults);
            // A decode failure silently falls back to SetDefaults(), so log what the load actually
            // produced; user reports then show the real state.
            log.Info($"settings loaded: edge={Settings.EdgeLineEnabled}/{Settings.EdgeLineStyle}, parking={Settings.ParkingMarkingsEnabled}/{Settings.ParkingLineStyle}/{Settings.ParkingEndStyle}, pins='{Settings.PinnedLineStylesCsv}'/'{Settings.PinnedAreaStylesCsv}'");
            if (Settings.VerboseLogging)
            {
                log.effectivenessLevel = Level.Debug;
                log.Info("verbose logging on");
            }

            // Vanilla-surface fill styles; see VanillaSurfaceLateClone for why they are registered
            // after loading.
            VanillaSurfaceLateClone.Register(updateSystem.World);

#if DEBUG
            // Developer prefab surveys. Debug builds only, and even there off unless the hidden
            // DiagnosticDumps setting is on: they write tens of thousands of lines per boot.
            if (Settings.DiagnosticDumps)
            {
                // Read-only structural dump, useful when something changes between game patches.
                updateSystem.UpdateAt<RoadPrefabDumpSystem>(SystemUpdatePhase.PrefabUpdate);
                // One-shot probes for Shader.Find and the vanilla SurfacePrefab inventory.
                // Disables itself after its second pass.
                updateSystem.UpdateAt<AreasPrototypeSystem>(SystemUpdatePhase.PrefabUpdate);
            }
            log.Info($"diagnostic dumps: {(Settings.DiagnosticDumps ? "ON" : "off")}");
            // ParkingPairDumpSystem (parking endpoint debugging) is not registered by default;
            // add it here in GameSimulation when needed.
#endif

            // Marking prefab clones. Both run in PrefabUpdate so that PrefabSystem.UpdatePrefab
            // triggers NetInitializeSystem in the same frame and the SecondaryNetLane buffers are
            // baked before road geometry reads them.
            updateSystem.UpdateAt<EdgeLineCloneSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateAt<ParkingLineCloneSystem>(SystemUpdatePhase.PrefabUpdate);

            // Per-city settings (feature switches, policies). Created before anything reads
            // them; the store has no update of its own. ModConflictSystem looks at the
            // replaced systems again once the first city has loaded.
            world.GetOrCreateSystemManaged<CitySettingsSystem>();
            world.GetOrCreateSystemManaged<ModConflictSystem>();

            // The secondary lane pass (markings). LaneSystem is replaced further down. Every
            // game system TLM replaces is disabled through ModConflicts.Claim, which also
            // puts it under the check after the first city load.
            ModConflicts.Claim<SecondaryLaneSystem, CustomSecondaryLaneSystem>(world, MarkingNodeToolSystem.kToolKey);

            // Must run in Modification4B, where vanilla SecondaryLaneSystem runs and
            // AllowBarrier<ModificationBarrier4B> applies (Game.Common.SystemOrder). In Modification4,
            // SafeCommandBufferSystem.CreateCommandBuffer throws "Trying to create
            // EntityCommandBuffer when it's not allowed!".
            updateSystem.UpdateAt<CustomSecondaryLaneSystem>(SystemUpdatePhase.Modification4B);
            log.Info($"CustomSecondaryLaneSystem registered at Modification4B");

            // "Hide crosswalk paint": the game paints a crosswalk with the crosswalk lane's own
            // mesh, which no marking pass reaches, and does not draw a lane tagged Overridden.
            // This keeps that tag on the crosswalk lanes of the roads set to hide their paint.
            // Modification5 is where the game's own Game.Net.OverrideSystem tags covered fences:
            // the lanes of a rebuilt junction exist and are in its lane list (LaneSystem in 4,
            // LaneReferencesSystem in 4B), and the tag goes through the same barrier, so the
            // systems after it see it as they see the game's. Registered after the game's
            // systems of the phase, so after Game.Net.SearchSystem, whose tree entry it corrects.
            // Needs nothing of CustomLaneSystem: registered with either lane system.
            updateSystem.UpdateAt<CrosswalkPaintSystem>(SystemUpdatePhase.Modification5);

            // LaneSystem builds every traffic lane, including the connection lanes inside
            // junctions. TLM runs its own copy so that lane connections can be changed there
            // (lane connectors, CustomLaneSystem.Connectors.cs); junctions without connectors
            // are built exactly as vanilla builds them. Modification4 is where vanilla runs it and where
            // AllowBarrier<ModificationBarrier4> applies. The hidden UseVanillaLaneSystem
            // setting leaves the game's own system in place, as a way back if the copy
            // misbehaves after a game patch. The same path is taken for this session when
            // another mod replaces LaneSystem: a known one is installed, or the system was
            // already disabled when TLM loaded.
            bool useVanillaLanes = Settings.UseVanillaLaneSystem;
            if (useVanillaLanes)
            {
                log.Warn("UseVanillaLaneSystem is set: vanilla LaneSystem left in place, TLM lane tools will not work");
            }
            else if (ModConflicts.StopLaneSystem)
            {
                useVanillaLanes = true;
                log.Warn("another mod replaces LaneSystem: left to it, TLM lane tools will not work this session");
                ModConflicts.Show("Traffic, Lanes & Markings: running as a markings mod",
                    ModConflicts.StopReason
                    + "\n\nStill working: the marking editor and every marking feature, traffic lights (toggle, manual and timed), parking restrictions, vehicle restrictions, pedestrian crossings and City settings."
                    + "\n\nOff for this session: Lane Connectors, Lane Arrows, Priority Signs, Speed Limits, and the U-turn, lane changing and turn on red rules and policies. Use the other mod for those."
                    + "\n\nTo get them back in Traffic, Lanes & Markings, remove or disable the other mod and restart the game.");
            }
            else if (!ModConflicts.Claim<LaneSystem, CustomLaneSystem>(world, LaneConnectorToolSystem.kToolKey, LaneArrowToolSystem.kToolKey, PrioritySignToolSystem.kToolKey, SpeedLimitToolSystem.kToolKey))
            {
                useVanillaLanes = true;
            }
            if (useVanillaLanes)
            {
                // Still needed for parking bans, which do not depend on the lane system.
                updateSystem.UpdateAt<SegmentRuleSystem>(SystemUpdatePhase.Modification4);
            }
            else
            {
                // Drops lane connectors whose road was removed or changed its lanes. Same
                // phase as the lane system and before it, because it is registered first:
                // the game's UpdateSystem runs a phase's systems in registration order and
                // does not read [UpdateBefore] / [UpdateAfter].
                updateSystem.UpdateAt<LaneConnectorValidationSystem>(SystemUpdatePhase.Modification4);
                updateSystem.UpdateAt<SegmentRuleSystem>(SystemUpdatePhase.Modification4);
                updateSystem.UpdateAt<CustomLaneSystem>(SystemUpdatePhase.Modification4);
                log.Info("CustomLaneSystem registered at Modification4");
            }

            // There is deliberately no system that reapplies settings at runtime: refreshing the
            // clone prefabs (UpdatePrefab) in a live world leaves existing sublanes with stale
            // PrefabRefs, and the next secondary lane rebuild crashes natively inside a Burst job.
            // Settings apply on the next save load through the clone systems' PrefabUpdate pass.

            // ToolBaseSystem adds itself to ToolSystem.tools in OnCreate; registering is enough.
            // Every TLM tool derives from TLMToolSystemBase, which also lists it for the toolbar
            // and for TLMToolHotkeySystem. Toolbar order is the order of these lines.
            updateSystem.UpdateAt<MarkingNodeToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<TrafficLightToolSystem>(SystemUpdatePhase.ToolUpdate);
            // Manual and Timed Traffic Lights. Their programs set the signals right after the
            // game's TrafficLightSystem, in the same frames (same update interval), before any
            // vehicle or pedestrian reads them in the next frame; no game system is replaced.
            // TurnOnRedSystem, registered at the end of the phase, still runs after it. The
            // validation sits after the game has rebuilt a junction's lanes and components.
            updateSystem.UpdateAt<ManualTrafficLightToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<TimedTrafficLightToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAfter<TrafficLightProgramSystem, TrafficLightSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<TrafficLightProgramValidationSystem>(SystemUpdatePhase.Modification5);
            updateSystem.UpdateAt<JunctionRestrictionToolSystem>(SystemUpdatePhase.ToolUpdate);
            // Lane connectors, lane arrows and priority signs are applied by CustomLaneSystem,
            // so their tools only exist with it.
            if (!useVanillaLanes)
            {
                updateSystem.UpdateAt<LaneConnectorToolSystem>(SystemUpdatePhase.ToolUpdate);
                // Markers and curves of the lane connector tool; also its persistent overlay.
                updateSystem.UpdateAt<LaneConnectorOverlaySystem>(SystemUpdatePhase.Rendering);
                updateSystem.UpdateAt<LaneArrowToolSystem>(SystemUpdatePhase.ToolUpdate);
                updateSystem.UpdateAt<LaneArrowOverlaySystem>(SystemUpdatePhase.Rendering);
                updateSystem.UpdateAt<PrioritySignToolSystem>(SystemUpdatePhase.ToolUpdate);
                updateSystem.UpdateAt<SpeedLimitToolSystem>(SystemUpdatePhase.ToolUpdate);
                // Default speeds per road type: the store, and the rebuild of a type's roads
                // when its default changes, a batch per frame; Modification1 so the lane
                // system rebuilds what is tagged in the same frame.
                updateSystem.UpdateAt<RoadTypeSpeedSystem>(SystemUpdatePhase.Modification1);
                // Turn on red: registered after every game system of the phase, so it runs
                // after TrafficLightSystem.
                updateSystem.UpdateAt<TurnOnRedSystem>(SystemUpdatePhase.GameSimulation);
            }
            // Works round a missing check in the game's own CarNavigationSystem. The bug is
            // in the base game and any lane rebuild can trip it: the game's LaneSystem, TLM's
            // copy, or another mod's. So the guard runs with either lane system; it reads
            // only the vehicles' routes, nothing of CustomLaneSystem. It has to run right
            // before CarNavigationSystem, which only the two-type registration gives.
            // LoadSimulation is covered too: the game runs CarNavigationSystem there during a
            // new city's loading screen, on the routes its traffic spawner hands out.
            updateSystem.UpdateBefore<StalePathGuardSystem, CarNavigationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateBefore<StalePathGuardSystem, CarNavigationSystem>(SystemUpdatePhase.LoadSimulation);
            log.Info("StalePathGuardSystem registered before CarNavigationSystem at GameSimulation and LoadSimulation");
            // Vehicles already on their way over a lane whose speed limit or vehicle
            // restriction changed are sent for a new route. Reads what the tools' utilities
            // queued (RouteReplan); idle otherwise.
            updateSystem.UpdateAt<RouteReplanSystem>(SystemUpdatePhase.GameSimulation);
            // Parking Restrictions: works with either lane system. The ban system has to sit
            // between the game's ParkingLaneDataSystem, which clears the flag it sets, and
            // LanesModifiedSystem, which is registered right after that one.
            updateSystem.UpdateAt<ParkingRestrictionToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAfter<ParkingBanSystem, ParkingLaneDataSystem>(SystemUpdatePhase.ModificationEnd);
            // Vehicle Restrictions. The game's LanesModifiedSystem turns lanes into edges of
            // the path-finding graph; TLM runs its own copy in the same place so that an edge
            // can carry the vehicle types the player banned
            // (CustomLanesModifiedSystem.Restrictions.cs). Edges of lanes without a
            // restriction come out exactly as the game makes them. The hidden
            // UseVanillaLanesModifiedSystem setting is the way back after a game patch.
            if (Settings.UseVanillaLanesModifiedSystem)
            {
                log.Warn("UseVanillaLanesModifiedSystem is set: vanilla LanesModifiedSystem left in place, Vehicle Restrictions will not work");
            }
            else if (ModConflicts.Claim<LanesModifiedSystem, CustomLanesModifiedSystem>(world, VehicleRestrictionToolSystem.kToolKey))
            {
                updateSystem.UpdateAfter<CustomLanesModifiedSystem, LanesModifiedSystem>(SystemUpdatePhase.ModificationEnd);
                updateSystem.UpdateAt<VehicleRestrictionToolSystem>(SystemUpdatePhase.ToolUpdate);
                // The bus-lane policy: sends every bus lane to path-finding again when the
                // policy changes, a batch per frame.
                updateSystem.UpdateAt<BusLanePolicySystem>(SystemUpdatePhase.Modification1);
                log.Info("CustomLanesModifiedSystem registered at ModificationEnd");
            }
            // Adjust Roads: bundles of the other tools' rules along a route. It writes only
            // through their utilities and leaves out the parts whose tool is not running, so
            // it is registered with either lane system; last in the tool box. Its overlay
            // draws the route on the road.
            updateSystem.UpdateAt<AdjustRoadsToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<AdjustRoadsOverlaySystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAt<TLMToolHotkeySystem>(SystemUpdatePhase.Modification1);
            // Carries out the options page's "remove all traffic lights". Modification1, so
            // the junctions it tags are rebuilt by the game in the same frame.
            updateSystem.UpdateAt<TrafficLightMaintenanceSystem>(SystemUpdatePhase.Modification1);
            // Feature switches: has the lanes that carry a feature's data built again when
            // its switch is flipped. Maintenance tab: carries out its actions. Both in
            // Modification1, so the game rebuilds or removes what they tag in the same frame,
            // and before the marking systems below, which then see a reset in that frame too.
            updateSystem.UpdateAt<CityFeatureSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<CityMaintenanceSystem>(SystemUpdatePhase.Modification1);
            // Junction policies: has the junctions a changed policy can affect built again,
            // a batch per frame. Same phase and reason as the feature switches.
            updateSystem.UpdateAt<PolicyRebuildSystem>(SystemUpdatePhase.Modification1);
            // Traffic lights the player removed, and the "automatically add traffic lights"
            // policy: writes the game's "no lights" flag on junctions being rebuilt, right
            // before the game system that reads it. That needs the two-type registration.
            updateSystem.UpdateBefore<TrafficLightChoiceSystem, CompositionSelectSystem>(SystemUpdatePhase.Modification3);
            // Idle unless the marking tool is active; writes to OverlayRenderSystem.Buffer.
            updateSystem.UpdateAt<MarkingOverlaySystem>(SystemUpdatePhase.Rendering);
            // Hover and selection rings of whichever TLM tool is active.
            updateSystem.UpdateAt<TLMToolOverlaySystem>(SystemUpdatePhase.Rendering);

            // User lines and fills are emitted as regular vanilla entities (SecondaryLane sublanes
            // and Game.Areas.Area) so the game's own renderer draws them. A custom mesh path
            // cannot work: the vanilla decal shaders need DOTS instance properties
            // (colossal_CurveMatrix) that only the BatchRendererGroup pipeline supplies.
            //
            // Modification1 runs before LaneSystem (4), SecondaryLaneSystem (4B) and
            // SecondaryLaneReferencesSystem (5), which adds the emitted sublanes to the node's
            // SubLane buffer. Ordering inside Modification1 is the registration order below
            // (the attributes on the classes only document it): migration, line topology, line emission; line topology, area
            // topology, area emission.
            updateSystem.UpdateAt<MarkingPairMigrationSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<MarkingTopologySystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<MarkingSegmentEmissionSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<MarkingAreaTopologySystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<MarkingAreaEmissionSystem>(SystemUpdatePhase.Modification1);
            // Stripe, grid and chevron fills, painted with the line clones; after the area
            // topology, whose outlines they clip to.
            updateSystem.UpdateAt<MarkingFillEmissionSystem>(SystemUpdatePhase.Modification1);
            // Markings from traffic rules. Last of the marking systems; it reads the lane flags
            // of junctions rebuilt in the previous frame.
            updateSystem.UpdateAt<AutoMarkingSystem>(SystemUpdatePhase.Modification1);
            // Runs after vanilla Game.Areas.GeometrySystem (Modification2B) and replaces its
            // shrink-and-budget ear clipping, which can leave fills invisible, with a full
            // triangulation of the real outline.
            updateSystem.UpdateAt<MarkingAreaTriangulationSystem>(SystemUpdatePhase.Modification2B);

            updateSystem.UpdateAt<TLMUISystem>(SystemUpdatePhase.UIUpdate);

            // Messages about other mods that leave everything running.
            ModConflicts.ShowSoftWarnings();
        }

        private static void WarnNotRunning(string reason)
        {
            log.Warn($"nothing registered, vanilla SecondaryLaneSystem left alone: {reason}");
            ModConflicts.Show("Traffic, Lanes & Markings is not running",
                reason + " Traffic, Lanes & Markings has switched itself off for this session. Remove or disable one of the two mods and restart the game.");
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }
        }
    }
}
