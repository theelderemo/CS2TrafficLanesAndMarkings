import { useMemo } from "react";
import { bindValue, useValue, trigger } from "cs2/api";
import { BINDING_GROUP } from "../bindingGroup";

// Mirrors PanelStateVM published by the C# `TLMUISystem`. The binding is typed
// through GenericUIWriter, so field names are the contract. C# pushes a new object only when
// a hash of the marking buffers changes. Screen-space popover anchors travel on a separate
// per-frame binding (positionRegistry.ts).

export interface SegmentVM {
  lineIndex: number;
  segmentIndex: number;   // dense per-line index in buffer order, hidden segments included
  tStart: number;
  tEnd: number;
  visible: boolean;
  // Starts as the line's style; the user can override single segments in the popover.
  style: number;
  lengthM: number;        // arc length in metres along the segment's Bezier
}

export interface LineVM {
  lineIndex: number;
  style: number;          // MarkingStyle enum value
  // Curvature in integer percent: 0 is a straight chord, 50 the default arc (pull factor
  // 0.4), 100 the roundest (pull factor 0.8).
  curv: number;
  segments: SegmentVM[];
}

// A closed polygon area on the selected node. Lines crossing the area cut it into pieces;
// pieceCount and visiblePieces count those.
export interface AreaVM {
  areaIndex: number;
  styleId: number;        // index into the C# kStyleSurfaceNames catalogue
  visible: boolean;
  vertexCount: number;
  pieceCount: number;
  visiblePieces: number;
  // MarkingFillKind (FILL_KIND): a surface of styleId, or stripes, grid or chevron painted
  // with lines of fillLineStyle at fillAngle degrees and fillSpacing metres.
  fillKind: number;
  fillAngle: number;
  fillSpacing: number;
  fillLineStyle: number;
}

// A named line template: a MarkingStyle value and a curvature in percent, as LineVM.curv.
// Mirrors LineTemplateVM.
export interface LineTemplateVM {
  name: string;
  style: number;
  curv: number;
}

// A named fill template: the fill settings as AreaVM gives them. fillAngle, fillSpacing and
// fillLineStyle count for stripes, grid and chevron only. Mirrors FillTemplateVM.
export interface FillTemplateVM {
  name: string;
  styleId: number;
  fillKind: number;
  fillAngle: number;
  fillSpacing: number;
  fillLineStyle: number;
}

// Mirrors C# MarkingFillKind.
export const FILL_KIND = {
  Surface: 0,
  Stripes: 1,
  Grid: 2,
  Chevron: 3,
} as const;

// One road entering the selected junction, in the C# ConnectedEdge order.
export interface ApproachVM {
  approachIndex: number;
  hideCrosswalk: boolean;
}

// One of the game's lines along the selected road, left to right. Mirrors RoadLineVM.
export interface RoadLineVM {
  rowIndex: number;
  // ROAD_LINE.Game, ROAD_LINE.Hidden, or the MarkingStyle value it is painted with.
  choice: number;
  // Something is painted along it now.
  painted: boolean;
}

// Choices for a road line besides a MarkingStyle value; mirror kRoadLineGame / kRoadLineHidden
// in TLMUISystem.MarkingRoads.cs.
export const ROAD_LINE = {
  Game: -1,
  Hidden: -2,
} as const;

// Mirrors C# MarkingAutoMode.
export const AUTO_MODE = {
  Automatic: 0,
  Manual: 1,
} as const;

// Mirrors MarkingNodeToolSystem.State.
export const TOOL_STATE = {
  Default: 0,
  NodeSelected: 1,
  SourceSelected: 2,
  AreaSelecting: 3,
} as const;

export interface ToolStateVM {
  isActive: boolean;
  // TOOL_STATE value. In AreaSelecting the panel shows the contour progress and a cancel
  // button.
  toolState: number;
  // Vertices collected so far in the area contour being drawn (AreaSelecting only).
  areaVertexCount: number;
  // Fill style for the next area the user closes (cycled by U or set in the panel).
  currentAreaStyle: number;
  selectedNodeIndex: number; // -1 when no node is selected
  currentStyle: number;    // style for the next line drawn
  // Line the user clicked in the world (near its Bezier, not on a dot). lastClickedTick is
  // bumped on every click, even on the same line, and the panel expands the matching row
  // when it changes.
  lastClickedLine: number;
  lastClickedTick: number;
  // Line under the cursor in the world, -1 for none. The panel highlights its row, the
  // counterpart of cmdSetHoveredLine.
  hoveredLineInGame: number;
  // Area whose piece is under the cursor in the world. Lines and dots win when both match.
  hoveredAreaInGame: number;
  // The selected node carries MarkingOverride{All}: its vanilla markings are hidden
  // regardless of user lines.
  vanillaHidden: boolean;
  lines: LineVM[];
  areas: AreaVM[];
  // Markings from traffic rules: the junction's AUTO_MODE and the city-wide option.
  autoMode: number;
  autoGlobalOn: boolean;
  approaches: ApproachVM[];
  // The dot picked as the start of a line (SourceSelected) and its sideways offset.
  hasSourceDot: boolean;
  sourceDotOffsetM: number;
  // A selected road instead of a junction (-1 = none; selectedNodeIndex then holds the same
  // edge, the owner of its lines and areas), the game's lines along it, whether anything is
  // set on it, and the result of the last Shift+click along the stretch.
  selectedEdgeIndex: number;
  roadLines: RoadLineVM[];
  roadHasSettings: boolean;
  stretchApplied: number;
  stretchSkipped: number;
  stretchTick: number;
  // Copy and paste of a junction's or a road's markings: what the buttons can do now, whether
  // there is a copy of the other kind (a junction's with a road selected, or the reverse),
  // whether Paste waits for its second press (there are markings here already), whether
  // rotate (on a road: flip) is off only because no other way round would write anything
  // (pasteNoOtherWay), and the result of the last paste or rotate here (pasteShown false: none
  // to show): lines and fills pasted, dots moved, choices set for the game's lines along a
  // road, and how many of all those were skipped.
  canCopyMarkings: boolean;
  canPasteMarkings: boolean;
  pasteWrongKind: boolean;
  pasteArmed: boolean;
  canRotateMarkings: boolean;
  pasteNoOtherWay: boolean;
  pasteShown: boolean;
  pasteApplied: number;
  pasteMovedDots: number;
  pasteLineChoices: number;
  pasteSkipped: number;
  pasteTick: number;
  // Named presets (saved copies, shared by all cities): the names of those that fit the
  // selection, a junction's for a junction and a road's for a road; the preset whose paste
  // waits for its second click (there are markings here already); the name a save waits to
  // replace; and a counter that goes up with every save. Empty strings for none.
  presets: string[];
  presetArmed: string;
  presetSaveArmed: string;
  presetSavedTick: number;
  // Named templates (settings of a line or of a fill, shared by all cities): the line
  // templates and the fill templates; the one picked for the next line and the one for the
  // next fill; the name a save waits to replace, and whether that is a fill template's; and a
  // counter that goes up with every save. Empty strings for none.
  lineTemplates: LineTemplateVM[];
  fillTemplates: FillTemplateVM[];
  lineTemplate: string;
  fillTemplate: string;
  templateSaveArmed: string;
  templateSaveArmedFill: boolean;
  templateSavedTick: number;
}

const EMPTY: ToolStateVM = {
  isActive: false,
  toolState: 0,
  areaVertexCount: 0,
  currentAreaStyle: 0,
  selectedNodeIndex: -1,
  currentStyle: 0,
  lastClickedLine: -1,
  lastClickedTick: 0,
  hoveredLineInGame: -1,
  hoveredAreaInGame: -1,
  vanillaHidden: false,
  lines: [],
  areas: [],
  autoMode: 0,
  autoGlobalOn: true,
  approaches: [],
  hasSourceDot: false,
  sourceDotOffsetM: 0,
  selectedEdgeIndex: -1,
  roadLines: [],
  roadHasSettings: false,
  stretchApplied: 0,
  stretchSkipped: 0,
  stretchTick: 0,
  canCopyMarkings: false,
  canPasteMarkings: false,
  pasteWrongKind: false,
  pasteArmed: false,
  canRotateMarkings: false,
  pasteNoOtherWay: false,
  pasteShown: false,
  pasteApplied: 0,
  pasteMovedDots: 0,
  pasteLineChoices: 0,
  pasteSkipped: 0,
  pasteTick: 0,
  presets: [],
  presetArmed: "",
  presetSaveArmed: "",
  presetSavedTick: 0,
  lineTemplates: [],
  fillTemplates: [],
  lineTemplate: "",
  fillTemplate: "",
  templateSaveArmed: "",
  templateSaveArmedFill: false,
  templateSavedTick: 0,
};

const STATE_BINDING = bindValue<ToolStateVM>(BINDING_GROUP, "GetPanelState", EMPTY);

// GenericUIWriter always writes every field and C# initialises the arrays, so only a null or
// undefined push needs guarding.
const normalizeToolState = (state: ToolStateVM | null | undefined): ToolStateVM =>
  state
    ? {
        ...state,
        lines: Array.isArray(state.lines) ? state.lines : [],
        areas: Array.isArray(state.areas) ? state.areas : [],
        approaches: Array.isArray(state.approaches) ? state.approaches : [],
        roadLines: Array.isArray(state.roadLines) ? state.roadLines : [],
        presets: Array.isArray(state.presets) ? state.presets : [],
        lineTemplates: Array.isArray(state.lineTemplates) ? state.lineTemplates : [],
        fillTemplates: Array.isArray(state.fillTemplates) ? state.fillTemplates : [],
      }
    : EMPTY;

// useValue returns the same object until C# pushes a new one, so memoizing on it keeps the
// result stable between pushes.
export const useToolState = (): ToolStateVM => {
  const state = useValue(STATE_BINDING);
  return useMemo(() => normalizeToolState(state), [state]);
};

// Commands to C#.

export const cmdToggleSegment = (lineIndex: number, segmentIndex: number) => {
  trigger(BINDING_GROUP, "ToggleSegment", lineIndex, segmentIndex);
};

export const cmdSetLineStyle = (lineIndex: number, style: number) => {
  trigger(BINDING_GROUP, "SetLineStyle", lineIndex, style);
};

// Per-segment style override; the line's own style stays unchanged.
export const cmdSetSegmentStyle = (lineIndex: number, segmentIndex: number, style: number) => {
  trigger(BINDING_GROUP, "SetSegmentStyle", lineIndex, segmentIndex, style);
};

export const cmdDeleteLine = (lineIndex: number) => {
  trigger(BINDING_GROUP, "DeleteLine", lineIndex);
};

// percent is 0..100; C# maps it onto the Bezier pull factor range 0..0.8.
export const cmdSetLineCurvature = (lineIndex: number, percent: number) => {
  trigger(BINDING_GROUP, "SetLineCurvature", lineIndex, percent);
};

// Toggles the "hide vanilla markings" override on the selected node or road. Works with no
// lines drawn. On a road, Shift held applies the new state along the stretch.
export const cmdToggleVanillaMarkings = () => {
  trigger(BINDING_GROUP, "ToggleVanillaMarkings");
};

// Style for the next line drawn; the panel counterpart of the Y hotkey.
export const cmdSetCurrentStyle = (style: number) => {
  trigger(BINDING_GROUP, "SetCurrentStyle", style);
};

// Fill style for the next area closed; the panel counterpart of the U hotkey.
export const cmdSetCurrentAreaStyle = (styleId: number) => {
  trigger(BINDING_GROUP, "SetCurrentAreaStyle", styleId);
};

// Switches between line drawing (NodeSelected) and area drawing (AreaSelecting), like the
// A hotkey. Leaving area mode drops an unfinished contour.
export const cmdToggleAreaMode = () => {
  trigger(BINDING_GROUP, "ToggleAreaMode");
};

export const cmdSetAreaStyle = (areaIndex: number, styleId: number) => {
  trigger(BINDING_GROUP, "SetAreaStyle", areaIndex, styleId);
};

export const cmdToggleAreaVisible = (areaIndex: number) => {
  trigger(BINDING_GROUP, "ToggleAreaVisible", areaIndex);
};

// The area's pieces and vanilla Area entities go away on the next tick.
export const cmdDeleteArea = (areaIndex: number) => {
  trigger(BINDING_GROUP, "DeleteArea", areaIndex);
};

// Removes all lines and areas from the selected node and clears the vanilla-hide override; on
// a selected road, gives every line back to the game.
export const cmdResetNode = () => {
  trigger(BINDING_GROUP, "ResetNode");
};

// Line row hovered in the panel; MarkingOverlaySystem draws that line thicker and brighter
// on the road. Pass -1 on leave.
export const cmdSetHoveredLine = (lineIndex: number) => {
  trigger(BINDING_GROUP, "SetHoveredLine", lineIndex);
};

// Like cmdSetHoveredLine, but highlights a single segment. Pass (-1, -1) on leave.
export const cmdSetHoveredSegment = (lineIndex: number, segmentIndex: number) => {
  trigger(BINDING_GROUP, "SetHoveredSegment", lineIndex, segmentIndex);
};

// Area counterpart of cmdSetHoveredLine: the overlay outlines every piece of the area.
export const cmdSetHoveredArea = (areaIndex: number) => {
  trigger(BINDING_GROUP, "SetHoveredArea", areaIndex);
};

// Passes the row's own index, and C# clears the hover only if that index still holds it:
// cohtml can deliver the next row's mouseenter before this row's mouseleave.
export const cmdClearHoveredArea = (areaIndex: number) => {
  trigger(BINDING_GROUP, "ClearHoveredArea", areaIndex);
};

// Automatic (AUTO_MODE.Automatic) or manual markings from traffic rules on the selected junction.
export const cmdSetAutoMode = (mode: number) => {
  trigger(BINDING_GROUP, "SetAutoMode", mode);
};

// Hides or shows the game's crosswalk paint across one road of the selected junction.
export const cmdToggleApproachCrosswalk = (approachIndex: number) => {
  trigger(BINDING_GROUP, "ToggleApproachCrosswalk", approachIndex);
};

// Approach row hovered in the panel; the overlay draws that road's edge. Pass -1 on leave.
export const cmdSetHoveredApproach = (approachIndex: number) => {
  trigger(BINDING_GROUP, "SetHoveredApproach", approachIndex);
};

// Sideways offset of the picked dot, in centimetres.
export const cmdSetSourceDotOffset = (centimetres: number) => {
  trigger(BINDING_GROUP, "SetSourceDotOffset", centimetres);
};

export const cmdSetAreaFillKind = (areaIndex: number, kind: number) => {
  trigger(BINDING_GROUP, "SetAreaFillKind", areaIndex, kind);
};

export const cmdSetAreaFillAngle = (areaIndex: number, degrees: number) => {
  trigger(BINDING_GROUP, "SetAreaFillAngle", areaIndex, degrees);
};

// Spacing in decimetres.
export const cmdSetAreaFillSpacing = (areaIndex: number, decimetres: number) => {
  trigger(BINDING_GROUP, "SetAreaFillSpacing", areaIndex, decimetres);
};

export const cmdSetAreaFillLineStyle = (areaIndex: number, style: number) => {
  trigger(BINDING_GROUP, "SetAreaFillLineStyle", areaIndex, style);
};

// One of the selected road's lines: ROAD_LINE.Game, ROAD_LINE.Hidden or a MarkingStyle value.
// C# reads Shift itself: held, the same line changes along the stretch.
export const cmdSetRoadLine = (rowIndex: number, choice: number) => {
  trigger(BINDING_GROUP, "SetRoadLine", rowIndex, choice);
};

// Road line row hovered in the panel; the overlay draws that line. Pass -1 on leave.
export const cmdSetHoveredRoadLine = (rowIndex: number) => {
  trigger(BINDING_GROUP, "SetHoveredRoadLine", rowIndex);
};

// Copies the selected junction's lines, fills, dot offsets and vanilla-markings switch (a
// selected road's: also the choice for each of the game's lines); the panel counterpart of
// the copy hotkey. Kept by C# for the session.
export const cmdCopyMarkings = () => {
  trigger(BINDING_GROUP, "CopyMarkings");
};

// Replaces the selected junction's or road's markings with the copied ones; the panel
// counterpart of the paste hotkey. C# holds the two-press confirm (pasteArmed), so button and
// key share it.
export const cmdPasteMarkings = () => {
  trigger(BINDING_GROUP, "PasteMarkings");
};

// Moves the pasted markings to the next road round the junction: +1 clockwise, -1 the other way.
// On a road either one turns them end for end (the Flip button).
export const cmdRotateMarkings = (direction: number) => {
  trigger(BINDING_GROUP, "RotateMarkings", direction);
};

// Saves what Copy would take from the selected junction or road as a preset of this name.
// C# trims and checks the name, and holds the second click a taken name needs
// (presetSaveArmed).
export const cmdSaveMarkingPreset = (name: string) => {
  trigger(BINDING_GROUP, "SaveMarkingPreset", name);
};

// Pastes a preset on the selected junction or road, the way cmdPasteMarkings pastes the copy.
// C# holds the two-click confirm (presetArmed).
export const cmdApplyMarkingPreset = (name: string) => {
  trigger(BINDING_GROUP, "ApplyMarkingPreset", name);
};

// C# checks the new name like a save's, and refuses one that is taken.
export const cmdRenameMarkingPreset = (from: string, to: string) => {
  trigger(BINDING_GROUP, "RenameMarkingPreset", from, to);
};

// Deletes the preset's file, in every city. The panel asks for the second click.
export const cmdDeleteMarkingPreset = (name: string) => {
  trigger(BINDING_GROUP, "DeleteMarkingPreset", name);
};

// Keeps the style and curvature of one of the selected junction's or road's lines as a line
// template of this name. C# checks the name as a preset's, and holds the second click a
// taken name needs (templateSaveArmed).
export const cmdSaveLineTemplate = (lineIndex: number, name: string) => {
  trigger(BINDING_GROUP, "SaveLineTemplate", lineIndex, name);
};

// The same for one of its fills: fill style and kind, and for stripes, grid and chevron the
// line style, angle and spacing.
export const cmdSaveFillTemplate = (areaIndex: number, name: string) => {
  trigger(BINDING_GROUP, "SaveFillTemplate", areaIndex, name);
};

// The next lines drawn get this template's style and curvature, until a plain style is picked.
export const cmdPickLineTemplate = (name: string) => {
  trigger(BINDING_GROUP, "PickLineTemplate", name);
};

// The next fills drawn get this template's settings, until a plain fill style is picked.
export const cmdPickFillTemplate = (name: string) => {
  trigger(BINDING_GROUP, "PickFillTemplate", name);
};

// Sets an existing line's style and curvature from a line template.
export const cmdApplyLineTemplate = (lineIndex: number, name: string) => {
  trigger(BINDING_GROUP, "ApplyLineTemplate", lineIndex, name);
};

// Sets an existing fill's settings from a fill template.
export const cmdApplyFillTemplate = (areaIndex: number, name: string) => {
  trigger(BINDING_GROUP, "ApplyFillTemplate", areaIndex, name);
};

// `fill` says which of the two lists the template is in. C# checks the new name like a
// save's, and refuses one that is taken.
export const cmdRenameMarkingTemplate = (fill: boolean, from: string, to: string) => {
  trigger(BINDING_GROUP, "RenameMarkingTemplate", fill, from, to);
};

// Deletes the template, in every city. The panel asks for the second click.
export const cmdDeleteMarkingTemplate = (fill: boolean, name: string) => {
  trigger(BINDING_GROUP, "DeleteMarkingTemplate", fill, name);
};
