import { Component, CSSProperties, ErrorInfo, MouseEvent as ReactMouseEvent, ReactNode, useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { FloatingButton, Tooltip as GameTooltip } from "cs2/ui";
import {
  useToolbar,
  useToolboxLayout,
  useToolHint,
  useUiOptions,
  useCityWindow,
  cmdToggleTool,
  cmdSetToolboxLayout,
  cmdSetToolboxOpen,
  cmdSetHintsVisible,
  cmdSetToolboxLocked,
  MARKINGS_TOOL_KEY,
  TRAFFIC_LIGHTS_TOOL_KEY,
  JUNCTION_RESTRICTIONS_TOOL_KEY,
  LANE_CONNECTORS_TOOL_KEY,
  LANE_ARROWS_TOOL_KEY,
  PRIORITY_SIGNS_TOOL_KEY,
  SPEED_LIMITS_TOOL_KEY,
  PARKING_RESTRICTIONS_TOOL_KEY,
  VEHICLE_RESTRICTIONS_TOOL_KEY,
  MANUAL_TRAFFIC_LIGHTS_TOOL_KEY,
  TIMED_TRAFFIC_LIGHTS_TOOL_KEY,
  ADJUST_ROADS_TOOL_KEY,
  ToolButtonVM,
  ToolboxLayoutVM,
} from "../hooks/useToolbar";
import { TooltipProvider, Tooltip } from "../components/Tooltip";
import { Cross, Lock, Unlock } from "../components/icons";
import { tokens as T } from "../styles/tokens";
import { useT } from "../i18n";
import type { StringKey } from "../i18n";
import { CloseBtn } from "./panel.styles";
import {
  Box,
  BoxHeader,
  BoxTitle,
  BoxBody,
  ToolBtn,
  ToolIcon,
  ResizeGrip,
  HintsToggle,
  Hints,
  HintTitle,
  HintLine,
  HintMessage,
} from "./toolbox.styles";
import mainIconSrc from "../assets/tlm.svg";
import markingIconSrc from "../assets/marking-tool.svg";
import trafficLightIconSrc from "../assets/traffic-light-tool.svg";
import junctionRestrictionsIconSrc from "../assets/junction-restrictions-tool.svg";
import laneConnectorsIconSrc from "../assets/lane-connectors-tool.svg";
import laneArrowsIconSrc from "../assets/lane-arrows-tool.svg";
import prioritySignsIconSrc from "../assets/priority-signs-tool.svg";
import speedLimitsIconSrc from "../assets/speed-limits-tool.svg";
import parkingRestrictionsIconSrc from "../assets/parking-restrictions-tool.svg";
import vehicleRestrictionsIconSrc from "../assets/vehicle-restrictions-tool.svg";
import manualTrafficLightsIconSrc from "../assets/manual-traffic-lights-tool.svg";
import timedTrafficLightsIconSrc from "../assets/timed-traffic-lights-tool.svg";
import adjustRoadsIconSrc from "../assets/adjust-roads-tool.svg";
import cityIconSrc from "../assets/city-settings-tool.svg";
import { SpeedPalette } from "./speed-palette";
import { CityWindow } from "./city-window";

// Icon, tooltip and name per tool, keyed by the C# tool's ToolKey. A tool C# reports that
// has no entry here gets no button, so add the entry together with the tool.
const TOOLS: Record<string, { icon: string; tooltip: StringKey; name: StringKey }> = {
  [MARKINGS_TOOL_KEY]: {
    icon: markingIconSrc,
    tooltip: "toolbar.tool.markings.tooltip",
    name: "toolbar.tool.markings.name",
  },
  [TRAFFIC_LIGHTS_TOOL_KEY]: {
    icon: trafficLightIconSrc,
    tooltip: "toolbar.tool.trafficLights.tooltip",
    name: "toolbar.tool.trafficLights.name",
  },
  [JUNCTION_RESTRICTIONS_TOOL_KEY]: {
    icon: junctionRestrictionsIconSrc,
    tooltip: "toolbar.tool.junctionRestrictions.tooltip",
    name: "toolbar.tool.junctionRestrictions.name",
  },
  [LANE_CONNECTORS_TOOL_KEY]: {
    icon: laneConnectorsIconSrc,
    tooltip: "toolbar.tool.laneConnectors.tooltip",
    name: "toolbar.tool.laneConnectors.name",
  },
  [LANE_ARROWS_TOOL_KEY]: {
    icon: laneArrowsIconSrc,
    tooltip: "toolbar.tool.laneArrows.tooltip",
    name: "toolbar.tool.laneArrows.name",
  },
  [PRIORITY_SIGNS_TOOL_KEY]: {
    icon: prioritySignsIconSrc,
    tooltip: "toolbar.tool.prioritySigns.tooltip",
    name: "toolbar.tool.prioritySigns.name",
  },
  [SPEED_LIMITS_TOOL_KEY]: {
    icon: speedLimitsIconSrc,
    tooltip: "toolbar.tool.speedLimits.tooltip",
    name: "toolbar.tool.speedLimits.name",
  },
  [PARKING_RESTRICTIONS_TOOL_KEY]: {
    icon: parkingRestrictionsIconSrc,
    tooltip: "toolbar.tool.parkingRestrictions.tooltip",
    name: "toolbar.tool.parkingRestrictions.name",
  },
  [VEHICLE_RESTRICTIONS_TOOL_KEY]: {
    icon: vehicleRestrictionsIconSrc,
    tooltip: "toolbar.tool.vehicleRestrictions.tooltip",
    name: "toolbar.tool.vehicleRestrictions.name",
  },
  [MANUAL_TRAFFIC_LIGHTS_TOOL_KEY]: {
    icon: manualTrafficLightsIconSrc,
    tooltip: "toolbar.tool.manualTrafficLights.tooltip",
    name: "toolbar.tool.manualTrafficLights.name",
  },
  [TIMED_TRAFFIC_LIGHTS_TOOL_KEY]: {
    icon: timedTrafficLightsIconSrc,
    tooltip: "toolbar.tool.timedTrafficLights.tooltip",
    name: "toolbar.tool.timedTrafficLights.name",
  },
  [ADJUST_ROADS_TOOL_KEY]: {
    icon: adjustRoadsIconSrc,
    tooltip: "toolbar.tool.adjustRoads.tooltip",
    name: "toolbar.tool.adjustRoads.name",
  },
};

// Hint lines per hint key (TLMToolSystemBase.HintKey): what the mouse and keys do in the
// tool's current step. Shown in the hints panel under the tool buttons.
const HINTS: Record<string, StringKey[]> = {
  "markings": ["hint.markings.select", "hint.common.escClose"],
  "markings.node": [
    "hint.markings.node.dot",
    "hint.markings.node.other",
    "hint.markings.node.area",
    "hint.markings.node.offset",
    "hint.markings.node.copy",
    "hint.common.escBack",
  ],
  "markings.source": ["hint.markings.source.dot", "hint.markings.source.repeat", "hint.markings.node.offset", "hint.common.escBack"],
  "markings.area": ["hint.markings.area.add", "hint.markings.area.undo", "hint.markings.area.close", "hint.common.escBack"],
  "markings.edge": [
    "hint.markings.node.dot",
    "hint.markings.edge.other",
    "hint.markings.node.area",
    "hint.markings.edge.rows",
    "hint.markings.edge.shift",
    "hint.markings.edge.copy",
    "hint.common.escBack",
  ],
  "trafficLights": [
    "hint.trafficLights.click",
    "hint.trafficLights.icons",
    "hint.trafficLights.zoom",
    "hint.common.rightClickClose",
  ],
  "junctionRestrictions": [
    "hint.junctionRestrictions.select",
    "hint.junctionRestrictions.summary",
    "hint.common.rightClickClose",
  ],
  "junctionRestrictions.selected": [
    "hint.junctionRestrictions.toggle",
    "hint.junctionRestrictions.rules",
    "hint.junctionRestrictions.icons",
    "hint.junctionRestrictions.reset",
    "hint.common.rightClickBack",
  ],
  "laneConnectors": [
    "hint.laneConnectors.select",
    "hint.laneConnectors.summary",
    "hint.common.rightClickClose",
  ],
  "laneConnectors.node": [
    "hint.laneConnectors.source",
    "hint.laneConnectors.legend",
    "hint.laneConnectors.keys",
    "hint.laneConnectors.back",
  ],
  "prioritySigns": [
    "hint.prioritySigns.select",
    "hint.prioritySigns.summary",
    "hint.common.rightClickClose",
  ],
  "prioritySigns.selected": [
    "hint.prioritySigns.cycle",
    "hint.prioritySigns.fill",
    "hint.prioritySigns.route",
    "hint.prioritySigns.icons",
    "hint.prioritySigns.reset",
    "hint.common.rightClickBack",
  ],
  "speedLimits": [
    "hint.speedLimits.pick",
    "hint.speedLimits.click",
    "hint.speedLimits.route",
    "hint.speedLimits.namedRoad",
    "hint.speedLimits.ctrl",
    "hint.speedLimits.keys",
    "hint.speedLimits.underground",
    "hint.speedLimits.icons",
    "hint.common.rightClickClose",
  ],
  "speedLimits.lane": [
    "hint.speedLimits.pick",
    "hint.speedLimits.clickLane",
    "hint.speedLimits.route",
    "hint.speedLimits.namedRoad",
    "hint.speedLimits.ctrl",
    "hint.speedLimits.keys",
    "hint.speedLimits.underground",
    "hint.speedLimits.icons",
    "hint.common.rightClickClose",
  ],
  "speedLimits.type": [
    "hint.speedLimits.pick",
    "hint.speedLimits.clickType",
    "hint.speedLimits.typeReset",
    "hint.speedLimits.keys",
    "hint.speedLimits.underground",
    "hint.speedLimits.icons",
    "hint.common.rightClickClose",
  ],
  "parkingRestrictions": [
    "hint.parkingRestrictions.click",
    "hint.parkingRestrictions.route",
    "hint.parkingRestrictions.effect",
    "hint.parkingRestrictions.icons",
    "hint.common.rightClickClose",
  ],
  "vehicleRestrictions": [
    "hint.vehicleRestrictions.point",
    "hint.vehicleRestrictions.summary",
    "hint.common.rightClickClose",
  ],
  "vehicleRestrictions.road": [
    "hint.vehicleRestrictions.click",
    "hint.vehicleRestrictions.kinds",
    "hint.vehicleRestrictions.rows",
    "hint.vehicleRestrictions.route",
    "hint.vehicleRestrictions.hard",
    "hint.common.rightClickBack",
  ],
  "laneArrows": ["hint.laneArrows.select", "hint.common.rightClickClose"],
  "laneArrows.selected": [
    "hint.laneArrows.toggle",
    "hint.laneArrows.legend",
    "hint.laneArrows.layouts",
    "hint.laneArrows.reset",
    "hint.common.rightClickBack",
  ],
  "manualTrafficLights": [
    "hint.manualTrafficLights.select",
    "hint.manualTrafficLights.summary",
    "hint.common.rightClickClose",
  ],
  "manualTrafficLights.selected": [
    "hint.manualTrafficLights.click",
    "hint.manualTrafficLights.lights",
    "hint.manualTrafficLights.auto",
    "hint.manualTrafficLights.stays",
    "hint.common.rightClickBack",
  ],
  "timedTrafficLights": [
    "hint.timedTrafficLights.select",
    "hint.timedTrafficLights.summary",
    "hint.common.rightClickClose",
  ],
  "timedTrafficLights.selected": [
    "hint.timedTrafficLights.click",
    "hint.timedTrafficLights.panel",
    "hint.timedTrafficLights.reset",
    "hint.common.rightClickBack",
  ],
  "timedTrafficLights.group": [
    "hint.timedTrafficLights.group.click",
    "hint.timedTrafficLights.group.back",
  ],
  "adjustRoads": [
    "hint.adjustRoads.click",
    "hint.adjustRoads.street",
    "hint.common.rightClickClose",
  ],
  "adjustRoads.route": [
    "hint.adjustRoads.extend",
    "hint.adjustRoads.shorten",
    "hint.adjustRoads.new",
    "hint.adjustRoads.panel",
    "hint.adjustRoads.remove",
    "hint.common.rightClickBack",
  ],
  "laneConnectors.lane": [
    "hint.laneConnectors.target",
    "hint.laneConnectors.rule",
    "hint.laneConnectors.keys",
    "hint.laneConnectors.back",
  ],
};

// Text per message key (TLMToolSystemBase.MessageKey). Also read by the Timed Traffic
// Lights window, which is on screen with the tool box closed.
export const MESSAGES: Record<string, StringKey> = {
  "trafficLights.levelCrossing": "message.trafficLights.levelCrossing",
  "trafficLights.roundabout": "message.trafficLights.roundabout",
  "prioritySigns.signals": "message.prioritySigns.signals",
  "prioritySigns.roundabout": "message.prioritySigns.roundabout",
  "prioritySigns.route": "message.prioritySigns.route",
  "prioritySigns.routeNone": "message.prioritySigns.routeNone",
  "speedLimits.routeLanes": "message.speedLimits.routeLanes",
  "speedLimits.typeSet": "message.speedLimits.typeSet",
  "speedLimits.typeReset": "message.speedLimits.typeReset",
  "vehicleRestrictions.routeLanes": "message.vehicleRestrictions.routeLanes",
  "laneArrows.roundabout": "message.laneArrows.roundabout",
  "laneArrows.locked": "message.laneArrows.locked",
  "laneArrows.lastArrow": "message.laneArrows.lastArrow",
  "laneArrows.layout": "message.laneArrows.layout",
  "laneArrows.layoutReset": "message.laneArrows.layoutReset",
  "laneArrows.noLayout": "message.laneArrows.noLayout",
  "laneConnectors.roundabout": "message.laneConnectors.roundabout",
  "laneConnectors.incompatible": "message.laneConnectors.incompatible",
  "laneConnectors.stay.both": "message.laneConnectors.stay.both",
  "laneConnectors.stay.forward": "message.laneConnectors.stay.forward",
  "laneConnectors.stay.backward": "message.laneConnectors.stay.backward",
  "laneConnectors.stay.none": "message.laneConnectors.stay.none",
  "laneConnectors.stay.noStraight": "message.laneConnectors.stay.noStraight",
  "laneConnectors.stay.tooMany": "message.laneConnectors.stay.tooMany",
  "trafficLightPrograms.noLights": "message.trafficLightPrograms.noLights",
  "trafficLightPrograms.levelCrossing": "message.trafficLightPrograms.levelCrossing",
  "manualTrafficLights.timed": "message.manualTrafficLights.timed",
  "timedTrafficLights.groupAdded": "message.timedTrafficLights.groupAdded",
  "timedTrafficLights.groupOther": "message.timedTrafficLights.groupOther",
  "timedTrafficLights.groupSteps": "message.timedTrafficLights.groupSteps",
  "timedTrafficLights.groupManual": "message.timedTrafficLights.groupManual",
  "timedTrafficLights.inGroup": "message.timedTrafficLights.inGroup",
  "timedTrafficLights.copied": "message.timedTrafficLights.copied",
  "timedTrafficLights.pasteMismatch": "message.timedTrafficLights.pasteMismatch",
  "timedTrafficLights.lastStep": "message.timedTrafficLights.lastStep",
  "markings.copied": "message.markings.copied",
  "markings.copied.road": "message.markings.copied.road",
  "markings.nothingToCopy": "message.markings.nothingToCopy",
  "markings.nothingToCopy.road": "message.markings.nothingToCopy.road",
  "markings.nothingCopied": "message.markings.nothingCopied",
  "markings.pasteConfirm": "message.markings.pasteConfirm",
  "markings.pasteConfirm.road": "message.markings.pasteConfirm.road",
  "markings.pasteNoMatch": "message.markings.pasteNoMatch",
  "markings.pasteNoMatch.road": "message.markings.pasteNoMatch.road",
  "markings.junctionCopy": "message.markings.junctionCopy",
  "markings.roadCopy": "message.markings.roadCopy",
  "markings.presetSaved": "message.markings.presetSaved",
  "markings.presetNothing": "message.markings.presetNothing",
  "markings.presetNothing.road": "message.markings.presetNothing.road",
  "markings.presetBadName": "message.markings.presetBadName",
  "markings.presetReplaceConfirm": "message.markings.presetReplaceConfirm",
  "markings.presetNameTaken": "message.markings.presetNameTaken",
  "markings.presetOtherKind": "message.markings.presetOtherKind",
  "markings.presetOtherKind.road": "message.markings.presetOtherKind.road",
  "markings.presetFileFailed": "message.markings.presetFileFailed",
  "markings.presetUnreadable": "message.markings.presetUnreadable",
  "markings.presetConfirm": "message.markings.presetConfirm",
  "markings.presetConfirm.road": "message.markings.presetConfirm.road",
  "markings.presetNoMatch": "message.markings.presetNoMatch",
  "markings.presetNoMatch.road": "message.markings.presetNoMatch.road",
  "markings.templateSaved": "message.markings.templateSaved",
  "markings.templateBadName": "message.markings.templateBadName",
  "markings.templateReplaceConfirm": "message.markings.templateReplaceConfirm",
  "markings.templateNameTaken": "message.markings.templateNameTaken",
  "markings.templateFileFailed": "message.markings.templateFileFailed",
  "markings.templateUnreadable": "message.markings.templateUnreadable",
  "adjustRoads.middle": "message.adjustRoads.middle",
  "adjustRoads.noJoin": "message.adjustRoads.noJoin",
  "adjustRoads.routeLost": "message.adjustRoads.routeLost",
  "adjustRoads.street": "message.adjustRoads.street",
};

// Shown when no tool is active.
const IDLE_HINTS: StringKey[] = ["hint.idle.pick"];

// Smallest box a resize can produce, in UI pixels. The CSS min-width / min-height in
// toolbox.styles.ts (in rem, so they follow the UI scale) are the real floor; this only
// stops the stored size from going to zero or negative.
const MIN_SIZE = 40;
// How much of the box must stay on screen, so the title bar can always be grabbed again.
const KEEP_ON_SCREEN = 40;

const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));

type Gesture = {
  kind: "move" | "resize";
  startX: number;
  startY: number;
  rect: ToolboxLayoutVM; // box rectangle when the gesture started; w / h 0 = fit content
};

// The floating window with one button per tool and, below them, the hints panel for the
// active tool. Dragged by its title bar, resized by the grip in the bottom-right corner,
// unless the lock button in the title bar is on: then both do nothing and the grip is not
// shown. Mouse handling follows the game's own draggable panel: mousedown on the handle,
// then mousemove / mouseup on the document while the button is held.
//
// After the tools comes the button of the city window, when a city is loaded: it opens a
// window, not a tool, so it is lit while that window is open.
type ToolBoxProps = {
  tools: ToolButtonVM[];
  onClose: () => void;
  cityAvailable: boolean;
  cityOpen: boolean;
  onToggleCity: () => void;
};

const ToolBox = ({ tools, onClose, cityAvailable, cityOpen, onToggleCity }: ToolBoxProps) => {
  const t = useT();
  const saved = useToolboxLayout();
  const hint = useToolHint();
  const { hintsVisible, toolboxLocked } = useUiOptions();
  const hintLines = hint.tool ? HINTS[hint.hint] ?? [] : IDLE_HINTS;
  const hintTitle = hint.tool && TOOLS[hint.tool] ? t(TOOLS[hint.tool].name) : null;
  const message = hint.message ? MESSAGES[hint.message] : undefined;
  // Rectangle the player set in this session. It wins over the saved one from the moment
  // of the first drag, so the box doesn't jump back while the save round-trips through C#.
  const [live, setLive] = useState<ToolboxLayoutVM | null>(null);
  const [gesture, setGesture] = useState<Gesture | null>(null);
  const boxRef = useRef<HTMLDivElement>(null);

  const rect = live ?? saved;

  const startGesture = (kind: Gesture["kind"]) => (e: ReactMouseEvent<HTMLDivElement>) => {
    const el = boxRef.current;
    if (!el || toolboxLocked) return;
    const r = el.getBoundingClientRect();
    e.preventDefault();
    e.stopPropagation();
    setGesture({
      kind,
      startX: e.clientX,
      startY: e.clientY,
      // A move keeps "fit content" (0) when the box was never resized; a resize starts
      // from the size the box has on screen.
      rect: {
        x: r.left,
        y: r.top,
        w: kind === "resize" ? r.width : rect.w,
        h: kind === "resize" ? r.height : rect.h,
      },
    });
  };

  useEffect(() => {
    if (!gesture) return;
    // Last rectangle this gesture produced; null until the mouse actually moves.
    let last: ToolboxLayoutVM | null = null;
    // Set by mouseup. The cleanup saves for a gesture that was cut short another way (the
    // box locked, or unmounted, mid-drag), so the box stays where it was left.
    let finished = false;

    const onMove = (e: MouseEvent) => {
      e.preventDefault();
      const dx = e.clientX - gesture.startX;
      const dy = e.clientY - gesture.startY;
      const start = gesture.rect;
      const next: ToolboxLayoutVM =
        gesture.kind === "move"
          ? {
              ...start,
              x: clamp(start.x + dx, 0, window.innerWidth - KEEP_ON_SCREEN),
              y: clamp(start.y + dy, 0, window.innerHeight - KEEP_ON_SCREEN),
            }
          : {
              ...start,
              w: clamp(start.w + dx, MIN_SIZE, window.innerWidth - start.x),
              h: clamp(start.h + dy, MIN_SIZE, window.innerHeight - start.y),
            };
      last = next;
      setLive(next);
    };

    const onUp = (e: MouseEvent) => {
      e.preventDefault();
      finished = true;
      setGesture(null);
      // A click on the title bar without movement changes nothing and is not saved.
      if (last) cmdSetToolboxLayout(last);
    };

    document.addEventListener("mousemove", onMove);
    document.addEventListener("mouseup", onUp);
    return () => {
      document.removeEventListener("mousemove", onMove);
      document.removeEventListener("mouseup", onUp);
      if (!finished && last) cmdSetToolboxLayout(last);
    };
  }, [gesture]);

  // Locking the box ends a drag or resize that is under way: the listeners above go with
  // the gesture, so nothing stays stuck to the pointer.
  useEffect(() => {
    if (toolboxLocked) setGesture(null);
  }, [toolboxLocked]);

  // No inline position until the box has been placed: the styled default applies. A saved
  // position is clamped again, in case the resolution or UI scale changed since.
  const style: CSSProperties = {};
  if (rect.x >= 0 && rect.y >= 0) {
    style.left = clamp(rect.x, 0, window.innerWidth - KEEP_ON_SCREEN);
    style.top = clamp(rect.y, 0, window.innerHeight - KEEP_ON_SCREEN);
  }
  if (rect.w > 0) style.width = rect.w;
  if (rect.h > 0) style.height = rect.h;

  return createPortal(
    <TooltipProvider>
      <Box ref={boxRef} style={style}>
        <BoxHeader onMouseDown={startGesture("move")}>
          <BoxTitle>{t("toolbox.title")}</BoxTitle>
          <Tooltip content={t(hintsVisible ? "toolbox.hints.hide.tooltip" : "toolbox.hints.show.tooltip")}>
            {/* Its own mousedown must not start a drag of the box. */}
            <HintsToggle
              $active={hintsVisible}
              onMouseDown={(e: ReactMouseEvent<HTMLButtonElement>) => e.stopPropagation()}
              onClick={() => cmdSetHintsVisible(!hintsVisible)}
            >
              ?
            </HintsToggle>
          </Tooltip>
          <Tooltip content={t(toolboxLocked ? "toolbox.unlock.tooltip" : "toolbox.lock.tooltip")}>
            {/* Its own mousedown must not start a drag of the box. */}
            <HintsToggle
              $active={toolboxLocked}
              onMouseDown={(e: ReactMouseEvent<HTMLButtonElement>) => e.stopPropagation()}
              onClick={() => cmdSetToolboxLocked(!toolboxLocked)}
            >
              {/* Lit when locked, dim when not, like the "?" button; the icon's default
                  colour is the panel's near-white, a var() does not resolve inside SVG. */}
              {toolboxLocked ? <Lock size={12} /> : <Unlock size={12} color={T.colorTextDim} />}
            </HintsToggle>
          </Tooltip>
          <Tooltip content={t("toolbox.close.tooltip")}>
            {/* Its own mousedown must not start a drag of the box. */}
            <CloseBtn
              onMouseDown={(e: ReactMouseEvent<HTMLButtonElement>) => e.stopPropagation()}
              onClick={onClose}
            >
              <Cross size={10} />
            </CloseBtn>
          </Tooltip>
        </BoxHeader>
        <BoxBody>
          {tools.map((tool) => {
            const def = TOOLS[tool.key];
            if (!def) return null;
            return (
              <Tooltip key={tool.key} content={t(def.tooltip)}>
                <ToolBtn $active={tool.active} onClick={() => cmdToggleTool(tool.key)}>
                  <ToolIcon src={def.icon} />
                </ToolBtn>
              </Tooltip>
            );
          })}
          {cityAvailable && (
            <Tooltip content={t("toolbar.city.tooltip")}>
              <ToolBtn $active={cityOpen} onClick={onToggleCity}>
                <ToolIcon src={cityIconSrc} />
              </ToolBtn>
            </Tooltip>
          )}
        </BoxBody>
        {/* A refusal message is shown even with the hints hidden: it answers a click. */}
        {(hintsVisible || message) && (
          <Hints>
            {hintsVisible && hintTitle && <HintTitle>{hintTitle}</HintTitle>}
            {hintsVisible && hintLines.map((key) => <HintLine key={key}>{t(key)}</HintLine>)}
            {message && <HintMessage>{t(message)}</HintMessage>}
          </Hints>
        )}
        {!toolboxLocked && <ResizeGrip onMouseDown={startGesture("resize")} />}
      </Box>
    </TooltipProvider>,
    document.body,
  );
};

// Keeps a crash in the tool box, city window or speed palette from unmounting the toolbar
// button with them: the failed part renders nothing until the next try.
class ToolbarPartBoundary extends Component<{ name: string; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error(`TrafficLanesMarkings ${this.props.name} crashed:`, error, info);
  }
  render() { return this.state.failed ? null : this.props.children; }
}

// TLM's entry in the game's top-left button row: a single button that opens and closes the
// tool box. The tools themselves live in the box, not in the row, so the row stays short
// next to other mods' buttons. The tool box key (rebindable in the mod options) does the
// same as a click on the button.
//
// Built on the vanilla FloatingButton, the component the game uses for tool toggles. The
// tooltip wraps the button: FloatingButton ignores its own tooltipLabel prop here.
export const Toolbar = () => {
  const { tools, toolboxTick } = useToolbar();
  const city = useCityWindow();
  const t = useT();
  const [open, setOpen] = useState(false);
  const [cityOpen, setCityOpen] = useState(false);
  const anyToolActive = tools.some((tool) => tool.active);

  // The tool box key. C# counts its presses (toolboxTick, from 1 up) and the box flips when
  // the count rises, adjusted while rendering like the panel's seen values. The first count
  // seen is where C# stands, not a press, so it is only recorded; the same goes for the first
  // real count after the binding's 0 placeholder, so a rebuilt UI does not flip the box.
  const [seenToolboxTick, setSeenToolboxTick] = useState<number | null>(null);
  if (toolboxTick !== seenToolboxTick) {
    setSeenToolboxTick(toolboxTick);
    if (seenToolboxTick !== null && seenToolboxTick !== 0 && toolboxTick > seenToolboxTick) setOpen(!open);
  }

  // C# draws persistent overlays only while the tool box is open.
  useEffect(() => {
    cmdSetToolboxOpen(open);
    return () => cmdSetToolboxOpen(false);
  }, [open]);

  return (
    <>
      <GameTooltip tooltip={t("toolbar.main.tooltip")}>
        <FloatingButton
          src={mainIconSrc}
          selected={open || anyToolActive}
          onSelect={() => setOpen(!open)}
        />
      </GameTooltip>
      {open && (
        <ToolbarPartBoundary name="tool box">
        <ToolBox
          tools={tools}
          onClose={() => setOpen(false)}
          cityAvailable={city.available}
          cityOpen={cityOpen}
          onToggleCity={() => setCityOpen(!cityOpen)}
        />
        </ToolbarPartBoundary>
      )}
      {/* Stays open when the tool box is closed; gone when the city is. */}
      {cityOpen && city.available && (
        <ToolbarPartBoundary name="city window">
          <CityWindow city={city} onClose={() => setCityOpen(false)} />
        </ToolbarPartBoundary>
      )}
      {/* Shows itself while the Speed Limits tool is active, tool box open or not. */}
      <ToolbarPartBoundary name="speed palette">
        <SpeedPalette />
      </ToolbarPartBoundary>
    </>
  );
};
