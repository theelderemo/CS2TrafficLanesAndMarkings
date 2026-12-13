import { useMemo } from "react";
import { bindValue, useValue, trigger } from "cs2/api";
import { BINDING_GROUP } from "../bindingGroup";
import type { ToolboxLayoutVM } from "./useToolbar";

// The Adjust Roads panel. Mirrors AdjustRoadsVM, AdjustBundleVM, AdjustReportVM and
// AdjustSkipVM (ViewModels.cs), published by TLMUISystem.AdjustRoads.cs while the tool is
// active.

export interface AdjustBundleVM {
  offered: boolean; // the bundle has something to do on the route
  on: boolean;      // every rule it writes is there: the button removes them
  items: number;    // rules it covers
}

export interface AdjustSkipVM {
  reason: string; // SkipReason in camelCase: text "adjustRoads.skip.<reason>"
  count: number;
}

export interface AdjustReportVM {
  serial: number; // 0: nothing pressed yet
  bundle: number; // BUNDLE_*
  removed: boolean;
  junctions: number;
  roads: number;
  skipped: AdjustSkipVM[];
  off: string[];  // tool keys of the parts left out (feature switched off)
}

export interface AdjustRoadsVM {
  active: boolean;
  hasRoute: boolean;
  name: string;      // the first street's name
  streets: number;   // streets the route runs along
  roads: number;
  lengthM: number;
  junctions: number;
  closed: boolean;
  ring: boolean;     // a closed ring of one-way roads: the roundabout buttons apply
  ringSpeed: number; // what the ring speed button sets, in the player's unit; 0 none
  ringSpeedMph: boolean;
  bundles: AdjustBundleVM[]; // indexed by BUNDLE_*
  report: AdjustReportVM;
}

// Bundle (Utilities/BulkRuleUtils.cs).
export const BUNDLE_PRIORITY_YIELD = 0;
export const BUNDLE_PRIORITY_STOP = 1;
export const BUNDLE_HIGH_PRIORITY = 2;
export const BUNDLE_ROUNDABOUT = 3;
export const BUNDLE_RING_SPEED = 4;
export const BUNDLE_CLEAR = 5;
export const BUNDLE_CLEAR_LIGHTS = 6;

const NO_REPORT: AdjustReportVM = { serial: 0, bundle: 0, removed: false, junctions: 0, roads: 0, skipped: [], off: [] };
const NONE: AdjustRoadsVM = {
  active: false,
  hasRoute: false,
  name: "",
  streets: 0,
  roads: 0,
  lengthM: 0,
  junctions: 0,
  closed: false,
  ring: false,
  ringSpeed: 0,
  ringSpeedMph: false,
  bundles: [],
  report: NO_REPORT,
};
const DEFAULT_LAYOUT: ToolboxLayoutVM = { x: -1, y: -1, w: 0, h: 0 };

const ADJUST_BINDING = bindValue<AdjustRoadsVM>(BINDING_GROUP, "GetAdjustRoads", NONE);
// Where the player last dragged the panel (x = -1: never moved); w and h unused.
const ADJUST_LAYOUT_BINDING = bindValue<ToolboxLayoutVM>(BINDING_GROUP, "GetAdjustRoadsLayout", DEFAULT_LAYOUT);

export const useAdjustRoads = (): AdjustRoadsVM => {
  const vm = useValue(ADJUST_BINDING);
  return useMemo(
    () =>
      vm && Array.isArray(vm.bundles)
        ? { ...vm, report: vm.report && Array.isArray(vm.report.skipped) ? vm.report : NO_REPORT }
        : NONE,
    [vm],
  );
};

export const useAdjustRoadsLayout = (): ToolboxLayoutVM => useValue(ADJUST_LAYOUT_BINDING) ?? DEFAULT_LAYOUT;

// Applies the bundle along the route, or removes it when `remove`.
export const cmdAdjustRoadsRun = (bundle: number, remove: boolean) =>
  trigger(BINDING_GROUP, "AdjustRoadsRun", bundle, remove);

// Saves the panel position to the mod settings. Sent once when a drag ends.
export const cmdSetAdjustRoadsLayout = (x: number, y: number) =>
  trigger(BINDING_GROUP, "SetAdjustRoadsLayout", Math.round(x), Math.round(y));
