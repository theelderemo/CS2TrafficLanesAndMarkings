import { useMemo } from "react";
import { bindValue, useValue, trigger } from "cs2/api";
import { BINDING_GROUP } from "../bindingGroup";

// Mirrors the view models published by the C# `TLMUISystem`: ToolbarVM and ToolboxLayoutVM
// (TLMUISystem.Toolbar.cs), ToolHintVM and UiOptionsVM (TLMUISystem.Overlay.cs), SpeedPaletteVM
// (TLMUISystem.Speed.cs) and CityWindowVM (TLMUISystem.City.cs).

export interface ToolButtonVM {
  key: string;      // TLMToolSystemBase.ToolKey
  active: boolean;
}

// One entry per TLM tool the player can use now, in toolbar order: a tool whose feature is
// switched off for the city is not listed, and the press count of the tool box key. C# pushes
// a new object only when the list, the active tool or the count changes.
export interface ToolbarVM {
  tools: ToolButtonVM[];
  // Presses of the tool box key so far, plus one: C# starts at 1, so 0 is only ever the
  // placeholder below, before the first value has arrived.
  toolboxTick: number;
}

// Saved rectangle of the tool box in UI pixels. x = -1: never moved, use the default spot.
// w and h 0: fit the content.
export interface ToolboxLayoutVM {
  x: number;
  y: number;
  w: number;
  h: number;
}

// What the hints panel shows (ToolHintVM, TLMUISystem.Overlay.cs): the active tool's key,
// the key of the hint for its current step, and the key of a short message that C# shows
// for a few seconds (why a click was refused, for example). Empty strings mean "none".
export interface ToolHintVM {
  tool: string;
  hint: string;
  message: string;
}

// Settings the UI reads (UiOptionsVM): whether the hints panel is shown, whether the tool
// box is locked in place, and the opacity of the world icons in (0, 1].
export interface UiOptionsVM {
  hintsVisible: boolean;
  toolboxLocked: boolean;
  overlayOpacity: number;
}

// kToolKey of each C# tool system.
export const MARKINGS_TOOL_KEY = "markings";
export const TRAFFIC_LIGHTS_TOOL_KEY = "trafficLights";
export const JUNCTION_RESTRICTIONS_TOOL_KEY = "junctionRestrictions";
export const LANE_CONNECTORS_TOOL_KEY = "laneConnectors";
export const LANE_ARROWS_TOOL_KEY = "laneArrows";
export const PRIORITY_SIGNS_TOOL_KEY = "prioritySigns";
export const SPEED_LIMITS_TOOL_KEY = "speedLimits";
export const PARKING_RESTRICTIONS_TOOL_KEY = "parkingRestrictions";
export const VEHICLE_RESTRICTIONS_TOOL_KEY = "vehicleRestrictions";
export const MANUAL_TRAFFIC_LIGHTS_TOOL_KEY = "manualTrafficLights";
export const TIMED_TRAFFIC_LIGHTS_TOOL_KEY = "timedTrafficLights";
export const ADJUST_ROADS_TOOL_KEY = "adjustRoads";

const EMPTY: ToolbarVM = { tools: [], toolboxTick: 0 };
const DEFAULT_LAYOUT: ToolboxLayoutVM = { x: -1, y: -1, w: 0, h: 0 };
const NO_HINT: ToolHintVM = { tool: "", hint: "", message: "" };
export const DEFAULT_UI_OPTIONS: UiOptionsVM = { hintsVisible: true, toolboxLocked: false, overlayOpacity: 1 };

const TOOLBAR_BINDING = bindValue<ToolbarVM>(BINDING_GROUP, "GetToolbar", EMPTY);
const LAYOUT_BINDING = bindValue<ToolboxLayoutVM>(BINDING_GROUP, "GetToolboxLayout", DEFAULT_LAYOUT);
const HINT_BINDING = bindValue<ToolHintVM>(BINDING_GROUP, "GetToolHint", NO_HINT);
export const UI_OPTIONS_BINDING = bindValue<UiOptionsVM>(BINDING_GROUP, "GetUiOptions", DEFAULT_UI_OPTIONS);

export const useToolbar = (): ToolbarVM => {
  const toolbar = useValue(TOOLBAR_BINDING);
  return useMemo(
    () => (toolbar && Array.isArray(toolbar.tools) ? toolbar : EMPTY),
    [toolbar],
  );
};

export const useToolboxLayout = (): ToolboxLayoutVM => {
  const layout = useValue(LAYOUT_BINDING);
  return layout ?? DEFAULT_LAYOUT;
};

export const useToolHint = (): ToolHintVM => useValue(HINT_BINDING) ?? NO_HINT;

export const useUiOptions = (): UiOptionsVM => useValue(UI_OPTIONS_BINDING) ?? DEFAULT_UI_OPTIONS;

// The Speed Limits window (SpeedPaletteVM, TLMUISystem.Speed.cs). pick is a speed in the
// current unit, or one of the two values below.
export interface SpeedPaletteVM {
  active: boolean;   // the Speed Limits tool is the active tool
  laneMode: boolean; // clicks set one lane, not the whole road
  mph: boolean;
  pick: number;
  values: number[];  // the speeds on offer, in the current unit
  typeMode: boolean; // clicks set the city's default for a road type; wins over laneMode
  naSigns: boolean;  // the city's signs are North American: upright signs
  underground: boolean; // the tool works on tunnels and subways
}
export const SPEED_PICK_RESET = -1;     // give the road its own speed back
export const SPEED_PICK_UNLIMITED = 0;  // no limit

const NO_PALETTE: SpeedPaletteVM = {
  active: false,
  laneMode: false,
  mph: false,
  pick: 50,
  values: [],
  typeMode: false,
  naSigns: false,
  underground: false,
};
const SPEED_PALETTE_BINDING = bindValue<SpeedPaletteVM>(BINDING_GROUP, "GetSpeedPalette", NO_PALETTE);
// Where the player last dragged the window (x, y in UI pixels; x = -1: never moved). The
// same shape as the tool box layout; w and h are unused.
const SPEED_LAYOUT_BINDING = bindValue<ToolboxLayoutVM>(BINDING_GROUP, "GetSpeedPaletteLayout", DEFAULT_LAYOUT);

export const useSpeedPalette = (): SpeedPaletteVM => {
  const palette = useValue(SPEED_PALETTE_BINDING);
  return palette && Array.isArray(palette.values) ? palette : NO_PALETTE;
};

export const useSpeedPaletteLayout = (): ToolboxLayoutVM => useValue(SPEED_LAYOUT_BINDING) ?? DEFAULT_LAYOUT;

export const cmdSetSpeedPick = (value: number) => {
  trigger(BINDING_GROUP, "SetSpeedPick", value);
};

export const cmdSetSpeedLaneMode = (laneMode: boolean) => {
  trigger(BINDING_GROUP, "SetSpeedLaneMode", laneMode);
};

export const cmdSetSpeedTypeMode = (typeMode: boolean) => {
  trigger(BINDING_GROUP, "SetSpeedTypeMode", typeMode);
};

export const cmdSetSpeedUnit = (mph: boolean) => {
  trigger(BINDING_GROUP, "SetSpeedUnit", mph);
};

export const cmdSetSpeedUnderground = (underground: boolean) => {
  trigger(BINDING_GROUP, "SetSpeedUnderground", underground);
};

// Saves the window position to the mod settings. Sent once when a drag ends.
export const cmdSetSpeedPaletteLayout = (x: number, y: number) => {
  trigger(BINDING_GROUP, "SetSpeedPaletteLayout", Math.round(x), Math.round(y));
};

// The city window (CityWindowVM, TLMUISystem.City.cs): settings and actions that belong to
// the loaded city.
export interface CityFeatureVM {
  key: string;      // ToolKey of the feature's tool
  on: boolean;
  locked: boolean;  // the tool is not running this session, whatever the switch says
}

// PolicyKind in C# (Systems/City/CityPolicies.cs).
export const POLICY_SWITCH = 0;
export const POLICY_CHOICE = 1;
export const POLICY_NUMBER = 2;

export interface CityPolicyVM {
  key: string;
  group: number;      // PolicyGroup
  kind: number;       // PolicyKind
  value: number;
  min: number;
  max: number;
  step: number;
  choices: string[];  // option names of a choice, in value order
}

// What the last maintenance action did. action is one of MAINTENANCE_ACTIONS, or empty.
export interface CityResultVM {
  action: string;
  ok: boolean;
  a: number;
  b: number;
  detail: string;  // a file path, or an error text
  error: string;   // for a failure: "noFile", "io", "format" or "markingsFormat"
  serial: number;
}

export interface CityWindowVM {
  available: boolean;  // a city is loaded
  features: CityFeatureVM[];
  policies: CityPolicyVM[];
  busy: boolean;       // a maintenance action is running
  result: CityResultVM;
  filePath: string;    // where Export writes and Import reads
  markingsFilePath: string;  // the same for Export markings and Import markings
}

// Keys of the maintenance actions (kMaintenanceKeys in TLMUISystem.City.cs).
export const MAINTENANCE_ACTIONS = [
  "clearTraffic",
  "removeParked",
  "resetRules",
  "resetMarkings",
  "export",
  "import",
  "exportMarkings",
  "importMarkings",
] as const;
export type MaintenanceAction = (typeof MAINTENANCE_ACTIONS)[number];

const NO_RESULT: CityResultVM = { action: "", ok: false, a: 0, b: 0, detail: "", error: "", serial: 0 };
const NO_CITY: CityWindowVM = {
  available: false,
  features: [],
  policies: [],
  busy: false,
  result: NO_RESULT,
  filePath: "",
  markingsFilePath: "",
};
const CITY_BINDING = bindValue<CityWindowVM>(BINDING_GROUP, "GetCityWindow", NO_CITY);

export const useCityWindow = (): CityWindowVM => {
  const city = useValue(CITY_BINDING);
  return useMemo(
    () =>
      city && Array.isArray(city.features) && Array.isArray(city.policies)
        ? { ...city, result: city.result ?? NO_RESULT }
        : NO_CITY,
    [city],
  );
};

// Switches the feature of the tool with this key on or off for the loaded city.
export const cmdSetCityFeature = (toolKey: string, on: boolean) => {
  trigger(BINDING_GROUP, "SetCityFeature", toolKey, on);
};

export const cmdSetCityPolicy = (key: string, value: number) => {
  trigger(BINDING_GROUP, "SetCityPolicy", key, Math.round(value));
};

export const cmdRunCityMaintenance = (action: MaintenanceAction) => {
  trigger(BINDING_GROUP, "RunCityMaintenance", action);
};

// Tells C# whether the tool box is open. Persistent overlays are drawn only while it is.
export const cmdSetToolboxOpen = (open: boolean) => {
  trigger(BINDING_GROUP, "SetToolboxOpen", open);
};

// Shows or hides the hints panel; saved in the mod settings.
export const cmdSetHintsVisible = (visible: boolean) => {
  trigger(BINDING_GROUP, "SetHintsVisible", visible);
};

// Locks or unlocks the tool box (no dragging or resizing while locked); saved in the mod
// settings.
export const cmdSetToolboxLocked = (locked: boolean) => {
  trigger(BINDING_GROUP, "SetToolboxLocked", locked);
};

// Activates the tool with this key, or closes it when it is already active. Same as the
// tool's hotkey.
export const cmdToggleTool = (key: string) => {
  trigger(BINDING_GROUP, "ToggleTool", key);
};

// Saves the tool box rectangle to the mod settings. Sent once when a drag or resize ends.
export const cmdSetToolboxLayout = (layout: ToolboxLayoutVM) => {
  trigger(
    BINDING_GROUP,
    "SetToolboxLayout",
    Math.round(layout.x),
    Math.round(layout.y),
    Math.round(layout.w),
    Math.round(layout.h),
  );
};
