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
using TrafficLanesMarkings.Systems.Dressing;
using TrafficLanesMarkings.Systems.Emission;
using TrafficLanesMarkings.Systems.Infoviews;
using TrafficLanesMarkings.Systems.Lanes;
using TrafficLanesMarkings.Systems.Prefabs;
using TrafficLanesMarkings.Systems.Signals;
using TrafficLanesMarkings.Systems.Signs;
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

            // Other mods. By name (ModConflicts.kKnownMods) and by behaviour: a game system TLM
            // replaces that is already disabled belongs to another mod, and two replacements of
            // one system must never run together. The original Town Road Lane is the exception:
            // TLM takes its job over (ModConflicts.TownRoadLane.cs).
            var world = updateSystem.World;
            ModConflicts.Scan();

            // The road types with a center turn lane, with their lane and its lines. Before the
            // two checks below, which can end OnLoad: a city that has these roads loses them when
            // their prefabs are missing, whoever paints the lines or builds the lanes. The system
            // needs nothing else of TLM. First in the phase, so that every prefab system of the
            // game sees the road types as new, like the game's own roads.
            updateSystem.UpdateBefore<TurnLaneRoadSystem>(SystemUpdatePhase.PrefabUpdate);

            if (ModConflicts.StopAll)
            {
                WarnNotRunning(ModConflicts.StopReason);
                return;
            }
            if (!ModConflicts.TownRoadLaneInstalled && !ModConflicts.IsFree<SecondaryLaneSystem>(world))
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
            Settings.TakeOverOldValues();
            // A decode failure silently falls back to SetDefaults(), so log what the load actually
            // produced; user reports then show the real state.
            log.Info($"settings loaded: edge={Settings.EdgeLineEnabled}/{Settings.EdgeLineStyle}, parking={Settings.ParkingMarkingsEnabled}/{Settings.ParkingLineStyle}/{Settings.ParkingEndStyle}, pins='{Settings.PinnedLineStylesCsv}'/'{Settings.PinnedAreaStylesCsv}', other mods={Settings.OtherModLanes}");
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

            // TLM's own line meshes, which the clones below use. First in the phase: the game's
            // MeshSystem must still see them as new, see LineMeshSystem.
            updateSystem.UpdateBefore<LineMeshSystem>(SystemUpdatePhase.PrefabUpdate);
            // The prefabs of lines with a colour, a width or settings of their own, made when a line
            // needs one: before the game's systems of the phase for the same reason. LinePaintSystem
            // puts them on the painted lanes, right after the markings of a road are made
            // (Modification4B) and before the first system that lists or draws them, and takes them
            // off while the game saves.
            updateSystem.UpdateBefore<LineLookSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateBefore<LinePaintSystem>(SystemUpdatePhase.Modification5);
            updateSystem.UpdateBefore<LinePaintSaveSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAfter<LinePaintSavedSystem>(SystemUpdatePhase.Serialize);

            // Marking prefab clones. All run in PrefabUpdate so that PrefabSystem.UpdatePrefab
            // triggers NetInitializeSystem in the same frame and the SecondaryNetLane buffers are
            // baked before road geometry reads them.
            updateSystem.UpdateAt<EdgeLineCloneSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateAt<ParkingLineCloneSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateAt<CrosswalkCloneSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateAt<SymbolCloneSystem>(SystemUpdatePhase.PrefabUpdate);

            // Per-city settings (feature switches, policies). Created before anything reads
            // them; the store has no update of its own. The watchdog looks from the moment every
            // mod has loaded, every frame, whether TLM's copies of the replaced systems are still
            // the ones that run; ModConflictSystem has it look at the key moments of a load.
            world.GetOrCreateSystemManaged<CitySettingsSystem>();
            world.GetOrCreateSystemManaged<ModConflictSystem>();
            ModConflicts.StartWatching(world);

            // The secondary lane pass (markings). LaneSystem is replaced further down. Every
            // game system TLM replaces is disabled through ModConflicts.Claim, which also
            // puts it under the watchdog.
            ModConflicts.Claim<SecondaryLaneSystem, CustomSecondaryLaneSystem>(world, ModConflicts.Job.Markings, SystemUpdatePhase.Modification4B, MarkingNodeToolSystem.kToolKey);

            // Must run in Modification4B, where vanilla SecondaryLaneSystem runs and
            // AllowBarrier<ModificationBarrier4B> applies (Game.Common.SystemOrder). In Modification4,
            // SafeCommandBufferSystem.CreateCommandBuffer throws "Trying to create
            // EntityCommandBuffer when it's not allowed!".
            updateSystem.UpdateAt<CustomSecondaryLaneSystem>(SystemUpdatePhase.Modification4B);
            log.Info($"CustomSecondaryLaneSystem registered at Modification4B");

            // Crosswalk styles: the game paints a crosswalk with the crosswalk lane's own
            // mesh, which no marking pass reaches, and does not draw a lane tagged Overridden.
            // This keeps that tag on the crosswalk lanes of the roads set to have no paint or one
            // of TLM's patterns, which AutoMarkingSystem paints.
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
            // another mod replaces LaneSystem (a known one is installed, or the system was
            // already disabled when TLM loaded), unless the player chose that TLM builds the
            // lanes: then TLM claims the job as when it is alone, and the watchdog switches the
            // other mod's lane builder off once every mod has loaded.
            bool useVanillaLanes = Settings.UseVanillaLaneSystem;
            if (useVanillaLanes)
            {
                log.Warn("UseVanillaLaneSystem is set: vanilla LaneSystem left in place, TLM lane tools will not work");
            }
            else if (ModConflicts.StopLaneSystem && !ModConflicts.TlmBuildsLanes)
            {
                useVanillaLanes = true;
                ModConflicts.LeaveLanes<LaneSystem, CustomLaneSystem>(world, SystemUpdatePhase.Modification4);
            }
            else if (!ModConflicts.Claim<LaneSystem, CustomLaneSystem>(world, ModConflicts.Job.Lanes, SystemUpdatePhase.Modification4, CityFeatures.LaneTools))
            {
                useVanillaLanes = true;
            }
            // After a split, hands the settings of the old road to its pieces. With either lane
            // system: parking bans, for one, do not depend on it.
            updateSystem.UpdateAt<SegmentRuleSystem>(SystemUpdatePhase.Modification4);
            // Drops lane connectors whose road was removed or changed its lanes, and junction
            // rules of roads that are gone, of which one works with either lane system. Same
            // phase as TLM's lane system and before it, because it is registered first:
            // the game's UpdateSystem runs a phase's systems in registration order and
            // does not read [UpdateBefore] / [UpdateAfter].
            updateSystem.UpdateAt<LaneConnectorValidationSystem>(SystemUpdatePhase.Modification4);
            if (!useVanillaLanes)
            {
                updateSystem.UpdateAt<CustomLaneSystem>(SystemUpdatePhase.Modification4);
                log.Info("CustomLaneSystem registered at Modification4");
            }
            // Pinned routes: puts the roads SegmentRuleSystem found in the place of those that went.
            // Same phase and registered after it in both cases above, while the old roads are still
            // there.
            updateSystem.UpdateAt<PinnedRouteSystem>(SystemUpdatePhase.Modification4);
            // Drawings at a junction whose road or dot is gone. Same phase as SegmentRuleSystem
            // and registered after it in both cases above, so what that hands over is not
            // dropped; before the marking pass of Modification4B, which leaves the game's
            // markings out while a junction has drawn lines. Needs nothing of CustomLaneSystem.
            updateSystem.UpdateAt<MarkingValidationSystem>(SystemUpdatePhase.Modification4);
            // Lines and fills follow a junction or road that moved without anything drawn on it
            // having changed (Move It writes the new places itself). Same phase, after the drawings
            // that are gone; the marking systems below work out what it tags in the next frame.
            updateSystem.UpdateAt<MarkingMotionSystem>(SystemUpdatePhase.Modification4);
            // Junction Shape: what a road change leaves of its values. After SegmentRuleSystem
            // for the same reason; needs nothing of CustomLaneSystem.
            updateSystem.UpdateAt<JunctionShapeValidationSystem>(SystemUpdatePhase.Modification4);

            // No system refreshes the clone prefabs at runtime: UpdatePrefab in a live world leaves
            // existing sublanes with stale PrefabRefs, and the next secondary lane rebuild crashes
            // natively inside a Burst job. An option chooses among clones that are all there from
            // the start (CustomSecondaryLaneSystem), and AutoLineSystem has the roads repainted.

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
            // The traffic lights on the posts where turns of one road have different lights:
            // divides those the game placed and adds the missing ones, in the phase in which the
            // game's SecondaryObjectSystem places them.
            updateSystem.UpdateAt<SignalHeadSystem>(SystemUpdatePhase.Modification4B);
            // Arrows on the traffic lights whose lanes all turn the same way: worked out when a
            // junction has been rebuilt or its lights divided, after the game has listed the new
            // lights (Modification5), and drawn every frame.
            updateSystem.UpdateAt<SignalArrowSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAt<SignalArrowRenderSystem>(SystemUpdatePhase.Rendering);
            // Train signals: puts them up at train and metro junctions and before stations, in the
            // phase in which the game's SecondaryObjectSystem places its objects of roads and
            // tracks. What they show is worked out right before the game moves the trains and as
            // often, because a track is held by a reservation the trains look for then. The posts
            // are left out of the save: the last system is the first and the last of its phase.
            // None of them needs TLM's lane system.
            updateSystem.UpdateAt<TrainSignalToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<TrainSignalSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateBefore<TrainSignalStateSystem, TrainNavigationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateBefore<TrainSignalSaveSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAfter<TrainSignalSaveSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAt<JunctionRestrictionToolSystem>(SystemUpdatePhase.ToolUpdate);
            // Its rule "enter a blocked junction": changes the flags the game's LaneOverlapSystem
            // (Modification4B) put on the lanes of a road, and puts them back right before that
            // system in the frames in which the game chooses the arrows painted on standing roads.
            // That needs the two-type registration. With either lane system.
            updateSystem.UpdateBefore<EnterBlockedRestoreSystem, LaneOverlapSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateAt<EnterBlockedSystem>(SystemUpdatePhase.ModificationEnd);
            // Keeps the city's default lines and speeds with a road type that Road Builder renames.
            // Same phase as the two systems that hold them, and registered before them.
            updateSystem.UpdateAt<RoadTypeNameSystem>(SystemUpdatePhase.Modification1);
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
                // The junction lanes for emergency vehicles on a call: looks at a vehicle's
                // route before CarNavigationSystem takes lanes from it. Idle without such lanes.
                updateSystem.UpdateBefore<EmergencyRouteSystem, CarNavigationSystem>(SystemUpdatePhase.GameSimulation);
            }
            // The arrows painted on the lanes show the merges and U-turns of TLM's connectors and
            // rules. The game chooses them by the flags of the lanes, so the first system sets
            // those right before it does and the second puts them back right after, before
            // anything else reads them; no game system is replaced. That needs the two-type
            // registration. Without TLM's lane system there is nothing of its own to show.
            if (!useVanillaLanes)
            {
                updateSystem.UpdateBefore<LaneArrowPaintSystem, Game.Objects.SecondaryObjectSystem>(SystemUpdatePhase.Modification4B);
                updateSystem.UpdateAfter<LaneArrowRestoreSystem, Game.Objects.SecondaryObjectSystem>(SystemUpdatePhase.Modification4B);
                LaneArrowPaintSystem.IsRegistered = true;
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
            // The highway policies: enters the lanes vehicles are to drive in right before the
            // game's CarNavigationSystem picks them, in both phases it runs in. Nothing of the
            // game is replaced; idle while the policies are off.
            updateSystem.UpdateBefore<HighwayDrivingSystem, CarNavigationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateBefore<HighwayDrivingSystem, CarNavigationSystem>(SystemUpdatePhase.LoadSimulation);
            // Reckless drivers and driving styles. The first has the game look at a reckless driver
            // as at a vehicle on a call, so it is the last of TLM's systems before
            // CarNavigationSystem; the second takes that back right after it, before anything else
            // reads it, and sets each driver's own speed before CarMoveSystem drives at it. Both
            // in the phases CarNavigationSystem runs in; idle while both policies are off.
            updateSystem.UpdateBefore<RecklessDriverSystem, CarNavigationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateBefore<RecklessDriverSystem, CarNavigationSystem>(SystemUpdatePhase.LoadSimulation);
            updateSystem.UpdateAfter<DrivingStyleSystem, CarNavigationSystem.Actions>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<DrivingStyleSystem, CarNavigationSystem.Actions>(SystemUpdatePhase.LoadSimulation);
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
            else if (ModConflicts.Claim<LanesModifiedSystem, CustomLanesModifiedSystem>(world, ModConflicts.Job.Routes, SystemUpdatePhase.ModificationEnd, VehicleRestrictionToolSystem.kToolKey))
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
            // it is registered with either lane system. Its overlay draws the route on the
            // road.
            updateSystem.UpdateAt<AdjustRoadsToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<AdjustRoadsOverlaySystem>(SystemUpdatePhase.Rendering);
            // Junction Shape: works its values into the curves of the roads, from which the
            // game's own systems build the junction; needs nothing of the lane system. The
            // second system keeps the values applied when the game rebuilds a road; before the
            // marking systems below, like the other systems that tag junctions.
            updateSystem.UpdateAt<JunctionShapeToolSystem>(SystemUpdatePhase.ToolUpdate);
            // Its node types, before the values: a type that goes takes the values it set along.
            updateSystem.UpdateAt<JunctionTypeSystem>(SystemUpdatePhase.Modification1);
            // The types whose roads run through without the surface of a junction: between the
            // game's choice of the parts a node is built of (CompositionSelectSystem, Modification3)
            // and the first system that reads them. That needs the two-type registration.
            updateSystem.UpdateBefore<JunctionSurfaceSystem, Game.Prefabs.NetCompositionSystem>(SystemUpdatePhase.Modification4);
            updateSystem.UpdateAt<JunctionShapeSystem>(SystemUpdatePhase.Modification1);
            // The heights of junctions with a slope set, corrected right after the game has built
            // their geometry and before the lanes, pillars and terrain that follow from it. That
            // needs the two-type registration; the game's system keeps running.
            updateSystem.UpdateAfter<JunctionHeightSystem, GeometrySystem>(SystemUpdatePhase.Modification4);
            // The same system also widens and tilts the road ends with a stretch or a twist, for
            // which the game has no input. Before the game works on them again it gets its own edges
            // back: first in the phase, so also before a geometry system another mod runs in place
            // of the game's (Node Controller's), whichever mod is loaded first. Nothing between the
            // start of the phase and that system reads the edges.
            updateSystem.UpdateBefore<JunctionRestoreSystem>(SystemUpdatePhase.Modification4);
            // What the game keeps upright on such a road leans along. Pillars: before the first
            // system of the phase after the one the game's AlignSystem places them in. Vehicles:
            // where they are drawn, right after the game has worked that out, and back before it
            // does so again; parked ones only while the game takes their place over for drawing.
            updateSystem.UpdateBefore<PillarLeanSystem, Game.Objects.ObjectEmergeSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateBefore<VehicleLeanRestoreSystem, Game.Rendering.ObjectInterpolateSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<VehicleLeanSystem, Game.Rendering.ObjectInterpolateSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateBefore<ParkedCarLeanSystem, Game.Rendering.BatchDataSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<ParkedCarLeanRestoreSystem, Game.Rendering.BatchDataSystem>(SystemUpdatePhase.Rendering);
            // Road Dressing. Notes which pillars the game is about to put up anew, right before it
            // does; that needs the two-type registration.
            updateSystem.UpdateBefore<PillarRebuildSystem, Game.Objects.SubObjectSystem>(SystemUpdatePhase.Modification2B);
            // Puts the streetlights the player chose for a road up in place of
            // those the game has just placed there. Before every other system of Modification5:
            // the game has placed its lights by then (SecondaryObjectSystem, Modification4B), and
            // the systems that list and draw new objects have not seen them. Needs nothing of the
            // lane system.
            updateSystem.UpdateAt<RoadDressingToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateBefore<DressedLightSystem>(SystemUpdatePhase.Modification5);
            // The same for changed bridge pillars and for guardrails and fences.
            updateSystem.UpdateBefore<DressedPillarSystem>(SystemUpdatePhase.Modification5);
            updateSystem.UpdateBefore<RoadEdgingSystem>(SystemUpdatePhase.Modification5);
            // And for the props, trees, decals and networks of the marking editor's lines: after
            // DressedLightSystem, which decides whether a road is lit. Their models in another size,
            // or without the job they have in the game, are prefabs of TLM's own, made like those of
            // lines with a look of their own.
            updateSystem.UpdateBefore<ScaledModelSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateBefore<LineObjectSystem>(SystemUpdatePhase.Modification5);
            // Hidden overhead wires: after all systems that build roads or show objects again.
            updateSystem.UpdateAt<OverheadWireSystem>(SystemUpdatePhase.ModificationEnd);
            // The signs that stand by themselves, guide signs, exit signs and street names: worked
            // out a little each frame when roads, names, lanes or connectors have changed, after the
            // game has built and listed the junction, and drawn every frame. The Signs page of Road
            // Dressing changes single ones. Needs nothing of the lane system.
            updateSystem.UpdateAt<RoadSignSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAt<RoadSignRenderSystem>(SystemUpdatePhase.Rendering);
            // Edit Network: changes the roads through the game's own road-building steps and
            // needs nothing of the lane system, so it is registered with either one; last in
            // the tool box.
            updateSystem.UpdateAt<EditNetworkToolSystem>(SystemUpdatePhase.ToolUpdate);
            // Its Unlock mode: a building that levels up does not build the roads again that were
            // taken off it. Right before the game system that builds nodes from the definitions of
            // the roads to come. That needs the two-type registration.
            updateSystem.UpdateBefore<UnlockedRoadSystem, Game.Tools.GenerateNodesSystem>(SystemUpdatePhase.Modification1);
            // Roundabout builder: builds the same way as Edit Network. The second system puts signs, lane
            // connectors, crossings, parking bans and the apron in order once the roads are there,
            // through the utilities of the tools that have them; it leaves out the parts whose tool
            // does not run. Modification1 and before the marking systems, so that what it changes
            // is built and drawn in the same frame.
            updateSystem.UpdateAt<RoundaboutToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<RoundaboutSetupSystem>(SystemUpdatePhase.Modification1);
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
            // Export and import of everything TLM saves with a city, and what a new city starts
            // from. Same phase and reason.
            updateSystem.UpdateAt<CityFileSystem>(SystemUpdatePhase.Modification1);
            // City tools: which traffic the game may remove when it is jammed, and Reset stuck
            // vehicles. Right after the game system that marks jammed traffic and in the same
            // frames; the second after the first, so it only sees the marks that count.
            updateSystem.UpdateAfter<JamDespawnSystem, StuckMovingObjectSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<StuckVehicleSystem, StuckMovingObjectSystem>(SystemUpdatePhase.GameSimulation);
            // Junction policies: has the junctions a changed policy can affect built again,
            // a batch per frame. Same phase and reason as the feature switches.
            updateSystem.UpdateAt<PolicyRebuildSystem>(SystemUpdatePhase.Modification1);
            // Default markings per road type: the store, and the repaint of a type's roads when
            // its lines change, a batch per frame. Read by CustomSecondaryLaneSystem, which runs
            // with either lane system, so this does too; before the marking systems below, for
            // the same reason as above.
            // RoadTypeFileSystem reads TLM's own files and those of packs and of the player for
            // it, a first time when it is created here; before it, so new files count in the
            // same frame.
            updateSystem.UpdateAt<RoadTypeFileSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<RoadTypeLineSystem>(SystemUpdatePhase.Modification1);
            // The options for the edge, yellow left and parking lines: the roads a change affects
            // are painted again, a batch per frame. Same phase and reason.
            // The first one has the lists of the lanes follow those options while another mod paints
            // the markings.
            updateSystem.UpdateAt<AutoLineListSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<AutoLineSystem>(SystemUpdatePhase.Modification1);
            // Once per city: joins the roads again that earlier versions took apart for path-finding,
            // and has lines that found no way because of it planned again. Whoever builds the lanes
            // or paints the markings. After AutoLineSystem, whose pass does the roads for it where
            // both are due.
            updateSystem.UpdateAt<RoadJointRepairSystem>(SystemUpdatePhase.Modification1);
            // Traffic lights the player removed, and the "automatically add traffic lights"
            // policy: writes the game's "no lights" flag on junctions being rebuilt, right
            // before the game system that reads it. That needs the two-type registration.
            updateSystem.UpdateBefore<TrafficLightChoiceSystem, CompositionSelectSystem>(SystemUpdatePhase.Modification3);
            // Idle unless the marking tool is active; writes to OverlayRenderSystem.Buffer.
            updateSystem.UpdateAt<MarkingOverlaySystem>(SystemUpdatePhase.Rendering);
            // Hover and selection rings of whichever TLM tool is active.
            updateSystem.UpdateAt<TLMToolOverlaySystem>(SystemUpdatePhase.Rendering);

            // The info views Parking and Transit access, in the game's own list. Their prefabs: first
            // in the phase, so the game's systems see them as new. What they show, and the colours:
            // right after the game has coloured every building and road, and before BatchDataSystem
            // takes the colours over. Idle while neither view is open.
            updateSystem.UpdateBefore<InfoviewPrefabSystem>(SystemUpdatePhase.PrefabUpdate);
            updateSystem.UpdateAfter<ParkingUseSystem, Game.Rendering.NetColorSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<TransitAccessSystem, Game.Rendering.NetColorSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAfter<InfoviewColorSystem, Game.Rendering.NetColorSystem>(SystemUpdatePhase.Rendering);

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
            // Raised islands, drawn as blocks every frame.
            updateSystem.UpdateAt<IslandRenderSystem>(SystemUpdatePhase.Rendering);
            // Markings from traffic rules, and crosswalk patterns. Last of the marking systems; it reads the lane flags
            // of junctions rebuilt in the previous frame.
            updateSystem.UpdateAt<AutoMarkingSystem>(SystemUpdatePhase.Modification1);
            // Symbols and texts of the marking editor, and the lane arrows the game has none for.
            updateSystem.UpdateAt<MarkingSymbolEmissionSystem>(SystemUpdatePhase.Modification1);
            // Raised islands after a road change: what they close now, and those that lie on a lane
            // of a road. After the systems above, which tag what has to be built once more.
            updateSystem.UpdateAt<IslandCheckSystem>(SystemUpdatePhase.Modification1);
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
            log.Warn($"nothing registered but the road types with a turn lane, vanilla SecondaryLaneSystem left alone: {reason}");
            ModConflicts.Show("Traffic, Lanes & Markings is not running",
                reason + " Traffic, Lanes & Markings has switched itself off for this session. Remove or disable one of the two mods and restart the game.");
        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            ModConflicts.StopWatching();
            RoadTypeFileSystem.Unsubscribe();
            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }
        }
    }
}
