using System;
using Colossal.Core;
using Colossal.IO.AssetDatabase;
using Game.Input;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Game.UI;
using TrafficLanesMarkings.Systems.Tool;
using TrafficLanesMarkings.Systems.Topology;

namespace TrafficLanesMarkings
{
    /// <summary>
    /// Mod settings: an on/off switch and a mesh style (vanilla or G87) per automatic feature,
    /// segment-splitting thresholds for the marking editor, and keybinds. Each clone system reads
    /// its style when it builds prefabs; G87 options fall back to vanilla when the G87 Road
    /// Markings mod isn't loaded. Style changes need a game restart (see the note above the
    /// keybind group).
    /// </summary>
    [FileLocation(nameof(TrafficLanesMarkings))]
    [SettingsUIGroupOrder(kEdgeGroup, kParkingGroup, kAutoMarkingsGroup, kSegmentGroup, kSegmentDevGroup, kInterfaceGroup, kOverlayGroup, kMaintenanceGroup, kKeybindGroup)]
    [SettingsUIShowGroupName(kEdgeGroup, kParkingGroup, kAutoMarkingsGroup, kSegmentGroup, kSegmentDevGroup, kInterfaceGroup, kOverlayGroup, kMaintenanceGroup, kKeybindGroup)]
    [SettingsUIKeyboardAction(ToggleToolbox, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleMarkingTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleTrafficLightTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleJunctionRestrictionTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleLaneConnectorTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleLaneArrowTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(TogglePrioritySignTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleSpeedLimitTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleParkingRestrictionTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleVehicleRestrictionTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleManualTrafficLightTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleTimedTrafficLightTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ToggleAdjustRoadsTool, Usages.kDefaultUsage, Usages.kEditorUsage, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(SpeedLimitUp, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(SpeedLimitDown, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(SpeedLimitUnlimited, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(ResetSelection, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(DedicatedTurningLanes, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(StayInLane, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(CycleMarkingStyle, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(EnterAreaMode, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(CycleAreaStyle, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(CopyMarkings, Usages.kToolUsage)]
    [SettingsUIKeyboardAction(PasteMarkings, Usages.kToolUsage)]
    // The class name must be unique among all installed mods: ApplyAndSave() calls
    // AssetDatabase.SaveSpecificSetting(GetType().Name), which matches settings by bare type name
    // across every mod and takes the first hit. With the template name "Setting" and another
    // template-based mod installed, changes are written to the other mod's file and ours never
    // persist.
    public class TLMSetting : ModSetting
    {
        public const string kSection = "Main";
        public const string kEdgeGroup = "EdgeLine";
        public const string kParkingGroup = "ParkingMarkings";
        public const string kAutoMarkingsGroup = "AutoMarkings";
        public const string kSegmentGroup = "SegmentSplit";
        public const string kSegmentDevGroup = "SegmentSplitDev";
        public const string kInterfaceGroup = "Interface";
        public const string kOverlayGroup = "Overlays";
        public const string kMaintenanceGroup = "Maintenance";
        public const string kKeybindGroup = "Keybinds";

        // Action names. Each must match its SettingsUIKeyboardAction attribute on this class and
        // its binding property below.
        // Opens and closes the tool box, like the TLM button in the top-left row. Polled by
        // TLMToolHotkeySystem, which counts the presses for the UI.
        public const string ToggleToolbox = "ToggleToolbox";
        public const string ToggleMarkingTool = "ToggleMarkingTool";
        public const string ToggleTrafficLightTool = "ToggleTrafficLightTool";
        public const string ToggleJunctionRestrictionTool = "ToggleJunctionRestrictionTool";
        public const string ToggleLaneConnectorTool = "ToggleLaneConnectorTool";
        public const string ToggleLaneArrowTool = "ToggleLaneArrowTool";
        public const string TogglePrioritySignTool = "TogglePrioritySignTool";
        public const string ToggleSpeedLimitTool = "ToggleSpeedLimitTool";
        public const string ToggleParkingRestrictionTool = "ToggleParkingRestrictionTool";
        public const string ToggleVehicleRestrictionTool = "ToggleVehicleRestrictionTool";
        public const string ToggleManualTrafficLightTool = "ToggleManualTrafficLightTool";
        public const string ToggleTimedTrafficLightTool = "ToggleTimedTrafficLightTool";
        public const string ToggleAdjustRoadsTool = "ToggleAdjustRoadsTool";

        // Speed Limits: step the picked speed up or down, or pick "no limit".
        // Usages.kToolUsage; the tool enables them only while it is active.
        public const string SpeedLimitUp = "SpeedLimitUp";
        public const string SpeedLimitDown = "SpeedLimitDown";
        public const string SpeedLimitUnlimited = "SpeedLimitUnlimited";

        // Puts the selected junction (later: segment, lane) back to its defaults. Usages.kToolUsage,
        // and each tool enables it only while it is active.
        public const string ResetSelection = "ResetSelection";

        // Lane Connectors: applies the next "stay in lane" preset to the selected junction.
        // Usages.kToolUsage; the tool enables it only while it is active.
        public const string StayInLane = "StayInLane";

        // Lane Arrows: applies the next turning lane layout to the selected junction.
        // Usages.kToolUsage; the tool enables it only while it is active.
        public const string DedicatedTurningLanes = "DedicatedTurningLanes";

        // Cycles the line style for the next drawn line. This and the two actions below use
        // Usages.kToolUsage, so their keys only listen while the marking tool is active and don't
        // clash with vanilla shortcuts.
        public const string CycleMarkingStyle = "CycleMarkingStyle";

        // Starts polygon-area selection from a selected node.
        public const string EnterAreaMode = "EnterAreaMode";

        // Cycles the fill style for the next closed area.
        public const string CycleAreaStyle = "CycleAreaStyle";

        // Marking tool: copies the selected junction's markings, and pastes them on the
        // selected junction. Usages.kToolUsage; the tool enables them only while it is active.
        public const string CopyMarkings = "CopyMarkings";
        public const string PasteMarkings = "PasteMarkings";

        public TLMSetting(IMod mod) : base(mod) { }

        // Vanilla ApplyAndSave() is async void: every checkbox click or pin toggle starts its own
        // read-modify-write of the settings file, and two quick changes race, so the slower task
        // can overwrite the faster one's write. ApplyAndSave isn't virtual, so instead Apply()
        // marks the state dirty and one extra save writes the final in-memory state once the UI
        // has been quiet for a couple of seconds.
        private const int kQuietFramesBeforeSave = 120; // ~2 s at 60 fps

        private bool _saveDirty;
        private int _quietFrames;
        private bool _saverRegistered;

        public override void Apply()
        {
            base.Apply();
            _saveDirty = true;
            _quietFrames = 0;
            if (_saverRegistered) return;
            _saverRegistered = true;
            MainThreadDispatcher.RegisterUpdater(SaveWhenQuiet);
        }

        // Never unregisters (returns false), so later Apply() calls reuse it. Idle cost is one
        // bool check per frame.
        private bool SaveWhenQuiet()
        {
            if (!_saveDirty) return false;
            if (++_quietFrames < kQuietFramesBeforeSave) return false;
            _saveDirty = false;
            SaveNow();
            return false;
        }

        private async void SaveNow()
        {
            try
            {
                await AssetDatabase.global.SaveSpecificSetting(GetType().Name);
                Mod.log.Debug($"settings: coalesced save landed (edge={EdgeLineEnabled}/{EdgeLineStyle}, parking={ParkingMarkingsEnabled}/{ParkingLineStyle}/{ParkingEndStyle})");
            }
            catch (Exception e)
            {
                Mod.log.Warn($"settings: coalesced save failed: {e.Message}");
            }
        }

        // Edge line: curb-side line on city roads with 3 m lanes.

        [SettingsUISection(kSection, kEdgeGroup)]
        public bool EdgeLineEnabled { get; set; } = true;

        [SettingsUISection(kSection, kEdgeGroup)]
        [SettingsUIDisableByCondition(typeof(TLMSetting), nameof(IsEdgeDisabled))]
        public EdgeLineStyleEnum EdgeLineStyle { get; set; } = EdgeLineStyleEnum.WhiteSolid;

        // US convention: NA-theme cities get a yellow line on the left (median) edge of one-way
        // and divided carriageways, while the white edge line stays curb-side. No explicit theme
        // check is needed: the yellow clone is based on the NA prefab and inherits its
        // ThemeObject, so EU-theme cities never spawn it.
        [SettingsUISection(kSection, kEdgeGroup)]
        [SettingsUIDisableByCondition(typeof(TLMSetting), nameof(IsEdgeDisabled))]
        public bool YellowLeftLineEnabled { get; set; } = true;

        // Parallel street-parking markings.

        [SettingsUISection(kSection, kParkingGroup)]
        public bool ParkingMarkingsEnabled { get; set; } = true;

        [SettingsUISection(kSection, kParkingGroup)]
        [SettingsUIDisableByCondition(typeof(TLMSetting), nameof(IsParkingDisabled))]
        // G87 is a dependency of the mod, so the G87 dashed decal is the default. Without G87,
        // ParkingLineCloneSystem falls back to the vanilla dense dashed mesh.
        public ParkingLineStyleEnum ParkingLineStyle { get; set; } = ParkingLineStyleEnum.WhiteDashed_G87;

        [SettingsUISection(kSection, kParkingGroup)]
        [SettingsUIDisableByCondition(typeof(TLMSetting), nameof(IsParkingDisabled))]
        public ParkingEndStyleEnum ParkingEndStyle { get; set; } = ParkingEndStyleEnum.WhiteSolid;

        // Markings from traffic rules (AutoMarkingSystem): stop lines and shark teeth the game
        // leaves out, solid lines before junctions where lane changing is banned, no parallel
        // parking lines where parking is banned. Applies at once: nothing here touches prefabs.
        [SettingsUISection(kSection, kAutoMarkingsGroup)]
        public bool AutoMarkingsEnabled { get; set; } = true;

        // Segment-splitting thresholds for MarkingTopologySystem. Unlike the styles above, these
        // need no restart: a junction re-segments the next time its lines change, and every
        // junction re-segments on save load because the topology hash isn't saved.
        [SettingsUISlider(min = 0.2f, max = 3f, step = 0.1f, unit = Unit.kFloatSingleFraction)]
        [SettingsUISection(kSection, kSegmentGroup)]
        public float SegmentMinLengthM { get; set; } = MarkingTopologySystem.kDefaultMinSegmentLengthM;

        [SettingsUISlider(min = 0f, max = 4f, step = 0.1f, unit = Unit.kFloatSingleFraction)]
        [SettingsUISection(kSection, kSegmentGroup)]
        public float SegmentAnchorDeadZoneM { get; set; } = MarkingTopologySystem.kDefaultEndpointMarginM;

        [SettingsUISlider(min = 0, max = 20, step = 1, unit = Unit.kInteger)]
        [SettingsUISection(kSection, kSegmentDevGroup)]
        public int SegmentMinCrossingAngleDeg { get; set; } = MarkingTopologySystem.kDefaultMinCrossingAngleDeg;

        [SettingsUISlider(min = 0.25f, max = 3f, step = 0.25f, unit = Unit.kFloatSingleFraction)]
        [SettingsUISection(kSection, kSegmentDevGroup)]
        public float SegmentHitClusterM { get; set; } = MarkingTopologySystem.kDefaultHitClusterM;

        // There is deliberately no runtime "reapply" button. Refreshing the clone prefabs
        // (UpdatePrefab) while a world is live leaves existing sublanes with stale PrefabRefs, and
        // the next SecondaryLane rebuild (any road edit, even a bulldozer hover creating Temp
        // roads) crashes natively in a Burst job. Style changes therefore apply after a game
        // restart, when ApplyOrUpdate runs before anything references the clones. Reloading a
        // save is not enough: the clone prefabs live for the whole game process.

        // Interface.

        // Opacity of the icons the tools draw over the map (traffic light states and, later,
        // signs and restrictions), in percent.
        [SettingsUISlider(min = 20, max = 100, step = 5, unit = Unit.kPercentage)]
        [SettingsUISection(kSection, kInterfaceGroup)]
        public int OverlayOpacity { get; set; } = 90;

        // Size of the icons the tools draw over the map, in percent of the built-in size.
        // Applied once, in WorldIconMetrics.Scale, so the drawn size and the clickable
        // area always agree.
        [SettingsUISlider(min = 50, max = 150, step = 10, unit = Unit.kPercentage)]
        [SettingsUISection(kSection, kInterfaceGroup)]
        public int IconSize { get; set; } = 100;

        // Speed Limits shows and picks speeds in mph instead of km/h. Display only: limits
        // are stored in metres per second.
        [SettingsUISection(kSection, kInterfaceGroup)]
        public bool SpeedUnitMph { get; set; } = false;

        // Overlays: which tools keep showing what the player changed while the tool box is open
        // and another tool, or none, is active. Off by default, as in TM:PE.

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentJunctionRestrictions { get; set; } = false;

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentLaneConnectors { get; set; } = false;

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentPrioritySigns { get; set; } = false;

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentSpeedLimits { get; set; } = false;

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentParkingRestrictions { get; set; } = false;

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentVehicleRestrictions { get; set; } = false;

        [SettingsUISection(kSection, kOverlayGroup)]
        public bool PersistentTrafficLightPrograms { get; set; } = false;

        // Maintenance: one-off actions on the loaded city.

        // Queued, then carried out by TrafficLightMaintenanceSystem. Level crossings keep
        // their signals. Only meaningful with a city loaded.
        [SettingsUIButton]
        [SettingsUIConfirmation]
        [SettingsUISection(kSection, kMaintenanceGroup)]
        [SettingsUIDisableByCondition(typeof(TLMSetting), nameof(IsNotInGame))]
        public bool RemoveAllTrafficLights
        {
            set
            {
                Mod.log.Info("settings button: remove all traffic lights");
                TrafficLightMaintenanceSystem.RequestRemoveAll();
            }
        }

        // Tools: the settings button always works, the keybind may be taken by another mod.

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateMarkingTool
        {
            set
            {
                Mod.log.Debug("settings button: activate marking tool");
                TLMToolHotkeySystem.RequestToggle(MarkingNodeToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateTrafficLightTool
        {
            set
            {
                Mod.log.Debug("settings button: activate traffic light tool");
                TLMToolHotkeySystem.RequestToggle(TrafficLightToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateJunctionRestrictionTool
        {
            set
            {
                Mod.log.Debug("settings button: activate junction restriction tool");
                TLMToolHotkeySystem.RequestToggle(JunctionRestrictionToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateLaneConnectorTool
        {
            set
            {
                Mod.log.Debug("settings button: activate lane connector tool");
                TLMToolHotkeySystem.RequestToggle(LaneConnectorToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateLaneArrowTool
        {
            set
            {
                Mod.log.Debug("settings button: activate lane arrow tool");
                TLMToolHotkeySystem.RequestToggle(LaneArrowToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivatePrioritySignTool
        {
            set
            {
                Mod.log.Debug("settings button: activate priority sign tool");
                TLMToolHotkeySystem.RequestToggle(PrioritySignToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateSpeedLimitTool
        {
            set
            {
                Mod.log.Debug("settings button: activate speed limit tool");
                TLMToolHotkeySystem.RequestToggle(SpeedLimitToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateParkingRestrictionTool
        {
            set
            {
                Mod.log.Debug("settings button: activate parking restriction tool");
                TLMToolHotkeySystem.RequestToggle(ParkingRestrictionToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateVehicleRestrictionTool
        {
            set
            {
                Mod.log.Debug("settings button: activate vehicle restriction tool");
                TLMToolHotkeySystem.RequestToggle(VehicleRestrictionToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateManualTrafficLightTool
        {
            set
            {
                Mod.log.Debug("settings button: activate manual traffic light tool");
                TLMToolHotkeySystem.RequestToggle(ManualTrafficLightToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateTimedTrafficLightTool
        {
            set
            {
                Mod.log.Debug("settings button: activate timed traffic light tool");
                TLMToolHotkeySystem.RequestToggle(TimedTrafficLightToolSystem.kToolKey);
            }
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindGroup)]
        public bool ActivateAdjustRoadsTool
        {
            set
            {
                Mod.log.Debug("settings button: activate adjust roads tool");
                TLMToolHotkeySystem.RequestToggle(AdjustRoadsToolSystem.kToolKey);
            }
        }

        // The tool box itself, first of the key rows.
        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.B, ToggleToolbox, ctrl: true, shift: true)]
        public ProxyBinding ToggleToolboxBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.M, ToggleMarkingTool, ctrl: true)]
        public ProxyBinding ToggleMarkingToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.T, ToggleTrafficLightTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleTrafficLightToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.J, ToggleJunctionRestrictionTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleJunctionRestrictionToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.C, ToggleLaneConnectorTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleLaneConnectorToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.A, ToggleLaneArrowTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleLaneArrowToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.P, TogglePrioritySignTool, ctrl: true, shift: true)]
        public ProxyBinding TogglePrioritySignToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.L, ToggleSpeedLimitTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleSpeedLimitToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.K, ToggleParkingRestrictionTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleParkingRestrictionToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.V, ToggleVehicleRestrictionTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleVehicleRestrictionToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.N, ToggleManualTrafficLightTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleManualTrafficLightToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.G, ToggleTimedTrafficLightTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleTimedTrafficLightToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.R, ToggleAdjustRoadsTool, ctrl: true, shift: true)]
        public ProxyBinding ToggleAdjustRoadsToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Equals, SpeedLimitUp)]
        public ProxyBinding SpeedLimitUpBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Minus, SpeedLimitDown)]
        public ProxyBinding SpeedLimitDownBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Slash, SpeedLimitUnlimited)]
        public ProxyBinding SpeedLimitUnlimitedBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.D, DedicatedTurningLanes, ctrl: true)]
        public ProxyBinding DedicatedTurningLanesBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Delete, ResetSelection)]
        public ProxyBinding ResetSelectionBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.S, StayInLane, ctrl: true)]
        public ProxyBinding StayInLaneBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Y, CycleMarkingStyle)]
        public ProxyBinding CycleMarkingStyleBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.A, EnterAreaMode)]
        public ProxyBinding EnterAreaModeBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.U, CycleAreaStyle)]
        public ProxyBinding CycleAreaStyleBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.C, CopyMarkings, ctrl: true)]
        public ProxyBinding CopyMarkingsBinding { get; set; }

        [SettingsUISection(kSection, kKeybindGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.V, PasteMarkings, ctrl: true)]
        public ProxyBinding PasteMarkingsBinding { get; set; }

        public bool IsEdgeDisabled() => !EdgeLineEnabled;
        public bool IsParkingDisabled() => !ParkingMarkingsEnabled;
        // True on the main menu and in the editors: city-wide actions have nothing to act on.
        public bool IsNotInGame() => !GameManager.instance.gameMode.IsGame();

        // Pinned styles for the in-game style dropdowns: CSV of numeric style ids, e.g. "2,6".
        // Set by the pin buttons (TogglePin* triggers in TLMUISystem) and hidden from
        // the options screen; they live here only to be persisted with the other settings.
        [SettingsUIHidden]
        public string PinnedLineStylesCsv { get; set; } = "";

        [SettingsUIHidden]
        public string PinnedAreaStylesCsv { get; set; } = "";

        // Position and size of the floating tool box as "x,y,w,h" in UI pixels; empty until
        // the player first drags or resizes it. Written by the SetToolboxLayout trigger in
        // TLMUISystem.Toolbar.cs.
        [SettingsUIHidden]
        public string ToolboxLayout { get; set; } = "";

        // Position of the Speed Limits window as "x,y" in UI pixels; empty until the player
        // first drags it. Written by the SetSpeedPaletteLayout trigger in TLMUISystem.Speed.cs.
        [SettingsUIHidden]
        public string SpeedPaletteLayout { get; set; } = "";

        // Position of the Timed Traffic Lights window as "x,y" in UI pixels; empty until the
        // player first drags it. Written by the SetTimedLightsLayout trigger in
        // TLMUISystem.TrafficLights.cs.
        [SettingsUIHidden]
        public string TimedLightsLayout { get; set; } = "";

        // Position of the Adjust Roads panel as "x,y" in UI pixels; empty until the player
        // first drags it. Written by the SetAdjustRoadsLayout trigger in
        // TLMUISystem.AdjustRoads.cs.
        [SettingsUIHidden]
        public string AdjustRoadsLayout { get; set; } = "";

        // Whether the tool box shows the hints panel; toggled by the "?" button on the box
        // (SetHintsVisible trigger in TLMUISystem.Overlay.cs).
        [SettingsUIHidden]
        public bool HintsVisible { get; set; } = true;

        // Whether the tool box is locked in place: no dragging or resizing. Toggled by the lock
        // button on the box (SetToolboxLocked trigger in TLMUISystem.Overlay.cs).
        [SettingsUIHidden]
        public bool ToolboxLocked { get; set; } = false;

        // Way back from TLM's copy of the game's LaneSystem (Systems/Lanes/CustomLaneSystem.cs):
        // true leaves the vanilla system running and switches TLM's lane tools off. Hidden from
        // the options screen; to enable, set "UseVanillaLaneSystem": true in
        // TrafficLanesMarkings.coc and restart the game.
        [SettingsUIHidden]
        public bool UseVanillaLaneSystem { get; set; } = false;

        // The same for TLM's copy of the game's LanesModifiedSystem
        // (Systems/Lanes/CustomLanesModifiedSystem.cs): true leaves the vanilla system running
        // and switches Vehicle Restrictions off. Set "UseVanillaLanesModifiedSystem": true in
        // TrafficLanesMarkings.coc and restart the game.
        [SettingsUIHidden]
        public bool UseVanillaLanesModifiedSystem { get; set; } = false;

        // Per-action tool, panel and rebuild messages at Debug level, for bug reports. Hidden from
        // the options screen; to enable, set "VerboseLogging": true in TrafficLanesMarkings.coc and
        // restart the game.
        [SettingsUIHidden]
        public bool VerboseLogging { get; set; } = false;

#if DEBUG
        // Developer prefab dumps at boot (RoadPrefabDumpSystem, AreasPrototypeSystem): tens of
        // thousands of log lines per start, enough for Skyve to flag the mod for extreme logging.
        // Debug builds only and hidden from the options screen; to enable, set
        // "DiagnosticDumps": true in TrafficLanesMarkings.coc and restart the game.
        [SettingsUIHidden]
        public bool DiagnosticDumps { get; set; } = false;
#endif

        public override void SetDefaults()
        {
            EdgeLineEnabled = true;
            EdgeLineStyle = EdgeLineStyleEnum.WhiteSolid;
            YellowLeftLineEnabled = true;
            ParkingMarkingsEnabled = true;
            ParkingLineStyle = ParkingLineStyleEnum.WhiteDashed_G87;
            ParkingEndStyle = ParkingEndStyleEnum.WhiteSolid;
            AutoMarkingsEnabled = true;
            SegmentMinLengthM = MarkingTopologySystem.kDefaultMinSegmentLengthM;
            SegmentAnchorDeadZoneM = MarkingTopologySystem.kDefaultEndpointMarginM;
            SegmentMinCrossingAngleDeg = MarkingTopologySystem.kDefaultMinCrossingAngleDeg;
            SegmentHitClusterM = MarkingTopologySystem.kDefaultHitClusterM;
            PinnedLineStylesCsv = "";
            PinnedAreaStylesCsv = "";
            ToolboxLayout = "";
            SpeedPaletteLayout = "";
            TimedLightsLayout = "";
            AdjustRoadsLayout = "";
            HintsVisible = true;
            ToolboxLocked = false;
            OverlayOpacity = 90;
            IconSize = 100;
            PersistentJunctionRestrictions = false;
            PersistentLaneConnectors = false;
            PersistentPrioritySigns = false;
            PersistentSpeedLimits = false;
            PersistentParkingRestrictions = false;
            PersistentVehicleRestrictions = false;
            PersistentTrafficLightPrograms = false;
            UseVanillaLanesModifiedSystem = false;
            SpeedUnitMph = false;
            UseVanillaLaneSystem = false;
            VerboseLogging = false;
#if DEBUG
            DiagnosticDumps = false;
#endif
        }

        // Common prefixes of G87 RenderPrefab names.
        private const string kG87 = "G87 UK Road Markings RoadMarking G87 ";
        private const string kG87Dec = "G87 UK Road Markings RoadMarkings G87 ";

        /// <summary>Resolves the chosen edge-line style to a render-prefab name (vanilla or G87).</summary>
        public string EdgeLineMeshName() => EdgeLineStyle switch
        {
            EdgeLineStyleEnum.WhiteSolid => "White Solid Line Mesh",
            EdgeLineStyleEnum.WhiteSolidThick => "White Solid Line Mesh - Thick",
            EdgeLineStyleEnum.WhiteDashed => "White Dashed Line Mesh",
            EdgeLineStyleEnum.YellowSolid => "Yellow Solid Line Mesh",
            EdgeLineStyleEnum.WhiteSolid_G87 => kG87 + "UK Carriageway Line White NetLaneDecal_RenderPrefab",
            EdgeLineStyleEnum.WhiteDashed_G87 => kG87 + "UK Carriageway Line White Dashed NetLaneDecal_RenderPrefab",
            EdgeLineStyleEnum.YellowSolid_G87 => kG87 + "UK Carriageway Line Yellow NetLaneDecal_RenderPrefab",
            _ => "White Solid Line Mesh",
        };

        /// <summary>Resolves the chosen longitudinal parking-line style to a render-prefab name (vanilla or G87).</summary>
        public string ParkingLineMeshName() => ParkingLineStyle switch
        {
            ParkingLineStyleEnum.WhiteDashedDense => "White Dashed Line Mesh - Dense",
            ParkingLineStyleEnum.WhiteDashed => "White Dashed Line Mesh",
            ParkingLineStyleEnum.WhiteSolid => "White Solid Line Mesh",
            ParkingLineStyleEnum.YellowDashed => "Yellow Dashed Line Mesh - Long",
            ParkingLineStyleEnum.YellowSolid => "Yellow Solid Line Mesh",
            ParkingLineStyleEnum.WhiteSolid_G87 => kG87 + "UK Carriageway Line White NetLaneDecal_RenderPrefab",
            ParkingLineStyleEnum.WhiteDashed_G87 => kG87 + "UK Carriageway Line White Dashed NetLaneDecal_RenderPrefab",
            ParkingLineStyleEnum.YellowSolid_G87 => kG87 + "UK Carriageway Line Yellow NetLaneDecal_RenderPrefab",
            ParkingLineStyleEnum.YellowDashed_G87 => kG87 + "UK Carriageway Line Yellow Dashed NetLaneDecal_RenderPrefab",
            ParkingLineStyleEnum.BlueSolid_G87 => kG87 + "RM Line Blue NetLaneDecal_RenderPrefab",
            ParkingLineStyleEnum.BlueDashed_G87 => kG87 + "RM Line Blue Dashed NetLaneDecal_RenderPrefab",
            _ => "White Dashed Line Mesh - Dense",
        };

        /// <summary>Resolves the chosen end-tick style to a render-prefab name (vanilla or G87); null means no end ticks.</summary>
        public string ParkingEndMeshName() => ParkingEndStyle switch
        {
            ParkingEndStyleEnum.None => null,
            ParkingEndStyleEnum.WhiteSolid => "White Solid Line Mesh",
            ParkingEndStyleEnum.WhiteSolidThick => "White Solid Line Mesh - Thick",
            ParkingEndStyleEnum.WhiteTerminal_G87 => kG87Dec + "UK Terminal Line White Decal_RenderPrefab",
            ParkingEndStyleEnum.YellowTerminal_G87 => kG87Dec + "UK Terminal Line Yellow Decal_RenderPrefab",
            ParkingEndStyleEnum.BlueSolid_G87 => kG87 + "RM Line Blue NetLaneDecal_RenderPrefab",
            _ => "White Solid Line Mesh",
        };

        public enum EdgeLineStyleEnum
        {
            WhiteSolid,
            WhiteSolidThick,
            WhiteDashed,
            YellowSolid,
            WhiteSolid_G87,
            WhiteDashed_G87,
            YellowSolid_G87,
        }

        public enum ParkingLineStyleEnum
        {
            WhiteDashedDense,
            WhiteDashed,
            WhiteSolid,
            YellowDashed,
            YellowSolid,
            WhiteSolid_G87,
            WhiteDashed_G87,
            YellowSolid_G87,
            YellowDashed_G87,
            BlueSolid_G87,
            BlueDashed_G87,
        }

        public enum ParkingEndStyleEnum
        {
            None,
            WhiteSolid,
            WhiteSolidThick,
            WhiteTerminal_G87,
            YellowTerminal_G87,
            BlueSolid_G87,
        }
    }
}
