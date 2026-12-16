// React's KeyboardEvent is aliased so the bare name stays the DOM type, which the
// document-level hotkey handler below uses.
import { ChangeEvent, Component, ErrorInfo, KeyboardEvent as ReactKeyboardEvent, MouseEvent as ReactMouseEvent, ReactNode, useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import {
  useToolState,
  cmdToggleSegment,
  cmdSetLineStyle,
  cmdSetSegmentStyle,
  cmdDeleteLine,
  cmdSetHoveredLine,
  cmdSetHoveredSegment,
  cmdSetHoveredArea,
  cmdClearHoveredArea,
  cmdSetLineCurvature,
  cmdToggleVanillaMarkings,
  cmdSetCurrentStyle,
  cmdSetCurrentAreaStyle,
  cmdToggleAreaMode,
  cmdSetAreaStyle,
  cmdToggleAreaVisible,
  cmdDeleteArea,
  cmdResetNode,
  cmdSetAutoMode,
  cmdToggleApproachCrosswalk,
  cmdSetHoveredApproach,
  cmdSetSourceDotOffset,
  cmdSetAreaFillKind,
  cmdSetAreaFillAngle,
  cmdSetAreaFillSpacing,
  cmdSetAreaFillLineStyle,
  cmdSetRoadLine,
  cmdSetHoveredRoadLine,
  cmdCopyMarkings,
  cmdPasteMarkings,
  cmdRotateMarkings,
  cmdSaveMarkingPreset,
  cmdApplyMarkingPreset,
  cmdRenameMarkingPreset,
  cmdDeleteMarkingPreset,
  cmdSaveLineTemplate,
  cmdSaveFillTemplate,
  cmdPickLineTemplate,
  cmdPickFillTemplate,
  cmdApplyLineTemplate,
  cmdApplyFillTemplate,
  cmdRenameMarkingTemplate,
  cmdDeleteMarkingTemplate,
  TOOL_STATE,
  FILL_KIND,
  AUTO_MODE,
  ROAD_LINE,
  LineVM,
  SegmentVM,
  AreaVM,
  ApproachVM,
  RoadLineVM,
  LineTemplateVM,
  FillTemplateVM,
  ToolStateVM,
} from "../hooks/useToolState";
import { cmdToggleTool, MARKINGS_TOOL_KEY } from "../hooks/useToolbar";
import {
  usePinnedStyles,
  cmdTogglePinLineStyle,
  cmdTogglePinAreaStyle,
} from "../hooks/usePinnedStyles";
import { registerSegmentAnchor, setAnchorExpanded, segKey, areaKey } from "../hooks/positionRegistry";
import { useConfirm, useKeyedConfirm, Confirm } from "../hooks/useConfirm";
import { ChevronRight, Cross, Eye, EyeOff, Trash, Cycle } from "../components/icons";
import { LineStylePreview, AreaStylePreview, FillPreview, isG87LineStyle } from "../components/stylePreviews";
import { Dropdown, DropdownOption } from "../components/Dropdown";
import { TooltipProvider, Tooltip } from "../components/Tooltip";
import { useT } from "../i18n";
import type { StringKey } from "../i18n";
import { tokens as T } from "../styles/tokens";
import {
  Panel,
  PanelStickyChrome,
  PanelTitle,
  PanelHeaderRow,
  CloseBtn,
  StatusRow,
  StatusDot,
  ToggleRow,
  IconToggleBtn,
  FoldoutHeader,
  NodeIdText,
  PanelHint,
  PanelList,
  ModeRow,
  ModeBtn,
  DraftBox,
  DraftHint,
  FieldRow,
  FieldLabel,
  SectionTitle,
  HintsBox,
  HintRow,
  HintKey,
  LineRowOuter,
  LineHeader,
  LineChevron,
  LineTitle,
  SwatchWrap,
  G87Mark,
  LineSegCount,
  LineBody,
  StyleRow,
  CurvRow,
  CurvLabel,
  CurvInput,
  CurvUnit,
  CurvResetBtn,
  CurvStepBtn,
  PopoverRoot,
  PopoverBtn,
  PopoverMarker,
  PopoverDropdownWrap,
  SegmentRow,
  SegmentInfo,
  SegmentLen,
  SegmentIndicator,
  Btn,
  ConfirmRow,
  PresetRow,
  PresetNameInput,
  PresetName,
} from "./panel.styles";

// An exception inside the panel must not reach the game's React root, where it would take
// down the whole HUD. The error is logged and a small error panel with a retry button is
// shown instead.
class PanelErrorBoundary extends Component<{ children: ReactNode }, { error: Error | null }> {
  state = { error: null as Error | null };
  static getDerivedStateFromError(error: Error) { return { error }; }
  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error("TrafficLanesMarkings panel crashed:", error, info);
  }
  render() {
    if (this.state.error) {
      return <PanelErrorFallback error={this.state.error} onRetry={() => this.setState({ error: null })} />;
    }
    return this.props.children;
  }
}

const PanelErrorFallback = ({ error, onRetry }: { error: Error; onRetry: () => void }) => {
  const t = useT();
  return (
    <Panel style={{ borderColor: T.colorDanger }}>
      <PanelTitle>{t("panel.error.title")}</PanelTitle>
      <PanelHint>{error.message}</PanelHint>
      <Btn onClick={onRetry}>{t("panel.error.retry")}</Btn>
    </Panel>
  );
};

// MarkingStyle values from C#, in dropdown order.
const STYLE_VALUES = [0, 1, 5, 8, 4, 14, 10, 11, 13, 12, 2, 3, 6, 7, 15, 16, 9, 17, 18] as const;
type StyleValue = typeof STYLE_VALUES[number];

// STYLE_VALUES groups related looks for the dropdown (vanilla white, vanilla yellow, G87,
// curb). The enum values themselves only ever get appended, so their numeric order means
// nothing for display.
const STYLE_KEYS: Record<number, StringKey> = {
  0: "style.solid",
  1: "style.dashed",
  2: "style.g87Solid",
  3: "style.g87Dashed",
  4: "style.doubleSolid",
  5: "style.dashedDense",
  6: "style.g87Yellow",
  7: "style.g87YellowDashed",
  8: "style.dashedLong",
  9: "style.curb",
  10: "style.yellowSolid",
  11: "style.yellowDashed",
  12: "style.yellowDoubleSolid",
  13: "style.yellowSolidDashed",
  14: "style.whiteSolidThick",
  15: "style.g87BlueSolid",
  16: "style.g87BlueDashed",
  17: "style.stopLine",
  18: "style.sharkTeeth",
};

const styleLabel = (t: ReturnType<typeof useT>, style: number): string =>
  t(STYLE_KEYS[style] ?? "style.unknown");

// Area fill styles; ids match kStyleSurfaceNames in MarkingAreaEmissionSystem. Ids are
// saved with each area, so they only get appended and their order means nothing for
// display. 7-13 and 16 are unused slots and stay hidden; 15 and 17+ are the vanilla surfaces
// built by VanillaSurfaceLateClone.
const AREA_STYLE_VALUES = [0, 14, 1, 2, 3, 4, 5, 6, 15, 17, 18, 19, 20, 21, 22] as const;
const AREA_STYLE_ID_SET: ReadonlySet<number> = new Set(AREA_STYLE_VALUES);

const areaStyleLabel = (t: ReturnType<typeof useT>, styleId: number): string => {
  const key = `areaStyle.${styleId}` as StringKey;
  return AREA_STYLE_ID_SET.has(styleId) ? t(key) : t("style.unknown");
};

const FILL_KINDS = [FILL_KIND.Surface, FILL_KIND.Stripes, FILL_KIND.Grid, FILL_KIND.Chevron] as const;
// The fill settings an area and a fill template share.
type FillSettings = Pick<AreaVM, "styleId" | "fillKind" | "fillLineStyle">;

const isLineFill = (area: FillSettings) => area.fillKind !== FILL_KIND.Surface && FILL_KINDS.includes(area.fillKind as 0 | 1 | 2 | 3);

const areaLabel = (t: ReturnType<typeof useT>, area: FillSettings): string =>
  isLineFill(area)
    ? `${t(`fill.kind.${area.fillKind}` as StringKey)} · ${styleLabel(t, area.fillLineStyle)}`
    : areaStyleLabel(t, area.styleId);

const AreaSwatch = ({ area, size }: { area: FillSettings; size: number }) =>
  isLineFill(area)
    ? <FillPreview kind={area.fillKind} lineStyle={area.fillLineStyle} size={size} />
    : <AreaStylePreview styleId={area.styleId} size={size} />;

// Option lists for every style picker (panel rows and popovers). Pinned favourites
// (usePinnedStyles) come first, both groups in catalogue order.
const sortPinnedFirst = <V,>(opts: DropdownOption<V>[]): DropdownOption<V>[] =>
  [...opts.filter((o) => o.pinned), ...opts.filter((o) => !o.pinned)];

const makeLineStyleOptions = (t: ReturnType<typeof useT>, pinned: number[]): DropdownOption<StyleValue>[] =>
  sortPinnedFirst(
    STYLE_VALUES.map((s) => ({
      value: s,
      label: styleLabel(t, s),
      preview: <LineStylePreview style={s} width={28} height={8} />,
      pinned: pinned.includes(s),
    })),
  );

const makeAreaStyleOptions = (t: ReturnType<typeof useT>, pinned: number[]): DropdownOption<number>[] =>
  sortPinnedFirst(
    AREA_STYLE_VALUES.map((s) => ({
      value: s,
      label: areaStyleLabel(t, s),
      preview: <AreaStylePreview styleId={s} size={12} />,
      pinned: pinned.includes(s),
    })),
  );

// Named templates in a style list: a template's option is its name (a string), a style's
// its number. They come first, above the pinned styles, in the lists a template can be
// picked from: the two "next" lists, and the style list of a line's and of a fill's row.
type LineOption = StyleValue | string;
type FillOption = number | string;

const makeLineTemplateOptions = (templates: LineTemplateVM[]): DropdownOption<string>[] =>
  templates.map((template) => ({
    value: template.name,
    label: template.name,
    preview: <LineStylePreview style={template.style} width={28} height={8} />,
  }));

const makeFillTemplateOptions = (templates: FillTemplateVM[]): DropdownOption<string>[] =>
  templates.map((template) => ({
    value: template.name,
    label: template.name,
    preview: <AreaSwatch area={template} size={12} />,
  }));

// The pin of a style list that also holds templates: a template has none to toggle.
const pinLineStyle = (v: LineOption) => {
  if (typeof v === "number") cmdTogglePinLineStyle(v);
};
const pinAreaStyle = (v: FillOption) => {
  if (typeof v === "number") cmdTogglePinAreaStyle(v);
};

// Mounted into GameTopRight by moduleRegistry.
export const TLMPanel = () => (
  <PanelErrorBoundary>
    <TooltipProvider>
      <TLMPanelInner />
    </TooltipProvider>
  </PanelErrorBoundary>
);

// Hover expansion shared by the in-world popovers. Collapsed, a popover is a small marker so
// a line with many segments doesn't fill the view with buttons; hovering shows its buttons.
// `hover` and `unhover` drive the in-world highlight.
const usePopoverHover = (anchorKey: string, hover: () => void, unhover: () => void) => {
  const [expanded, setExpanded] = useState(false);
  // The style menu is portalled to document.body, so while it is open the cursor is outside
  // PopoverRoot. Collapsing then would unmount the dropdown mid-pick.
  const [styleOpen, setStyleOpen] = useState(false);
  const deleteConfirm = useConfirm();
  const showButtons = expanded || styleOpen;

  // Lets the registry keep the popover at full size while the buttons are shown. The
  // flag is cleared on unmount when the ref callback unregisters the anchor.
  useEffect(() => {
    setAnchorExpanded(anchorKey, showButtons);
  }, [anchorKey, showButtons]);

  return {
    showButtons,
    deleteConfirm,
    onMouseEnter: () => {
      setExpanded(true);
      hover();
    },
    onMouseLeave: () => {
      deleteConfirm.disarm();
      // Moving into the portalled style menu also leaves the root. Keep the buttons
      // while the menu is open; onStyleOpenChange collapses them when it closes.
      if (styleOpen) return;
      setExpanded(false);
      unhover();
    },
    onStyleOpenChange: (open: boolean) => {
      setStyleOpen(open);
      // The cursor may be over the portalled menu, outside the root, so no mouseleave will
      // come. Collapse here; hovering again re-expands.
      if (!open) {
        setExpanded(false);
        unhover();
      }
    },
  };
};

const ARMED_DELETE_STYLE = {
  background: T.colorDangerSoft,
  borderColor: T.colorDanger,
  color: T.colorDanger,
};

// Two-press delete in a popover: one button, red while armed like the panel's confirm row.
const PopoverDeleteButton = ({
  confirm,
  label,
  onDelete,
}: {
  confirm: Confirm;
  label: string;
  onDelete: () => void;
}) => {
  const t = useT();
  return (
    <Tooltip content={confirm.armed ? t("line.delete.confirm.btn") : label}>
      <PopoverBtn
        $active={confirm.armed}
        style={confirm.armed ? ARMED_DELETE_STYLE : undefined}
        onClick={() => confirm.press(onDelete)}
      >
        <Trash size={14} color={confirm.armed ? T.colorDanger : undefined} />
      </PopoverBtn>
    </Tooltip>
  );
};

// In-world popover at a segment's midpoint. The collapsed marker is white when the segment
// is visible and red when hidden; the buttons are the visibility toggle, style picker and a
// two-press delete of the whole line.
//
// Position is not React state: the root registers with positionRegistry, which writes
// left/top/transform on each GetScreenPoints push, hides the popover while its segment is
// off-screen and scales it with camera distance.
const SegmentPopover = ({ seg }: { seg: SegmentVM }) => {
  const t = useT();
  const pinned = usePinnedStyles();
  const key = segKey(seg.lineIndex, seg.segmentIndex);
  const popover = usePopoverHover(
    key,
    // Highlight just this segment, not the whole line.
    () => cmdSetHoveredSegment(seg.lineIndex, seg.segmentIndex),
    () => cmdSetHoveredSegment(-1, -1),
  );

  // Portalled to document.body: inside GameTopRight, `position: fixed` would be relative to
  // the slot rather than the viewport (the slot probably has a transform), while the screen
  // points from Camera.WorldToScreenPoint are viewport coordinates.
  return createPortal(
    <PopoverRoot
      ref={(el: HTMLElement | null) => registerSegmentAnchor(key, el)}
      onMouseEnter={popover.onMouseEnter}
      onMouseLeave={popover.onMouseLeave}
    >
      {!popover.showButtons ? (
        <PopoverMarker $hidden={!seg.visible} />
      ) : (
        <>
          <Tooltip
            content={seg.visible ? t("segment.hide.tooltip") : t("segment.show.tooltip")}
          >
            <PopoverBtn
              // Highlighted while the segment is hidden.
              $active={!seg.visible}
              onClick={() => cmdToggleSegment(seg.lineIndex, seg.segmentIndex)}
            >
              {seg.visible ? <Eye size={14} /> : <EyeOff size={14} />}
            </PopoverBtn>
          </Tooltip>
          <PopoverDropdownWrap>
            <Dropdown
              value={seg.style as StyleValue}
              options={makeLineStyleOptions(t, pinned.lineStyles)}
              onChange={(s) => cmdSetSegmentStyle(seg.lineIndex, seg.segmentIndex, s)}
              onTogglePin={cmdTogglePinLineStyle}
              onOpenChange={popover.onStyleOpenChange}
            />
          </PopoverDropdownWrap>
          <PopoverDeleteButton
            confirm={popover.deleteConfirm}
            label={t("line.delete")}
            onDelete={() => cmdDeleteLine(seg.lineIndex)}
          />
        </>
      )}
    </PopoverRoot>,
    document.body,
  );
};

// In-world popover at an area's centroid (sent on GetScreenPoints under an `area:` key).
// Works like SegmentPopover, but the collapsed face is the area's fill swatch.
const AreaPopover = ({ area }: { area: AreaVM }) => {
  const t = useT();
  const pinned = usePinnedStyles();
  const key = areaKey(area.areaIndex);
  const popover = usePopoverHover(
    key,
    () => cmdSetHoveredArea(area.areaIndex),
    () => cmdClearHoveredArea(area.areaIndex),
  );

  return createPortal(
    <PopoverRoot
      ref={(el: HTMLElement | null) => registerSegmentAnchor(key, el)}
      onMouseEnter={popover.onMouseEnter}
      onMouseLeave={popover.onMouseLeave}
    >
      {!popover.showButtons ? (
        area.visible ? (
          <AreaSwatch area={area} size={12} />
        ) : (
          <PopoverMarker $hidden />
        )
      ) : (
        <>
          <Tooltip content={area.visible ? t("area.hide.tooltip") : t("area.show.tooltip")}>
            <PopoverBtn
              $active={!area.visible}
              onClick={() => cmdToggleAreaVisible(area.areaIndex)}
            >
              {area.visible ? <Eye size={14} /> : <EyeOff size={14} />}
            </PopoverBtn>
          </Tooltip>
          <PopoverDropdownWrap>
            <Dropdown
              value={area.styleId}
              options={makeAreaStyleOptions(t, pinned.areaStyles)}
              onChange={(s) => cmdSetAreaStyle(area.areaIndex, s)}
              onTogglePin={cmdTogglePinAreaStyle}
              onOpenChange={popover.onStyleOpenChange}
            />
          </PopoverDropdownWrap>
          <PopoverDeleteButton
            confirm={popover.deleteConfirm}
            label={t("area.delete")}
            onDelete={() => cmdDeleteArea(area.areaIndex)}
          />
        </>
      )}
    </PopoverRoot>,
    document.body,
  );
};

// Hotkey list, collapsed by default so it doesn't take a third of the panel. It starts
// open on the "select a node" card, where the panel is otherwise empty.
const HotkeysFoldout = ({ defaultOpen = false }: { defaultOpen?: boolean }) => {
  const t = useT();
  const [open, setOpen] = useState(defaultOpen);
  return (
    <HintsBox>
      <FoldoutHeader onClick={() => setOpen(!open)}>
        <LineChevron $open={open}>
          <ChevronRight size={10} />
        </LineChevron>
        <span>{t("hotkeys.title")}</span>
      </FoldoutHeader>
      {open && (
        <>
          <HintRow><HintKey>Ctrl+M</HintKey><span>{t("hotkeys.toggle")}</span></HintRow>
          <HintRow><HintKey>Y</HintKey><span>{t("hotkeys.cycleLine")}</span></HintRow>
          <HintRow><HintKey>A</HintKey><span>{t("hotkeys.areaMode")}</span></HintRow>
          <HintRow><HintKey>U</HintKey><span>{t("hotkeys.cycleArea")}</span></HintRow>
          <HintRow><HintKey>Ctrl+C</HintKey><span>{t("hotkeys.copy")}</span></HintRow>
          <HintRow><HintKey>Ctrl+V</HintKey><span>{t("hotkeys.paste")}</span></HintRow>
          <HintRow><HintKey>{t("hotkeys.rmb")}</HintKey><span>{t("hotkeys.rmb.desc")}</span></HintRow>
          <HintRow><HintKey>{t("hotkeys.esc")}</HintKey><span>{t("hotkeys.esc.desc")}</span></HintRow>
        </>
      )}
    </HintsBox>
  );
};

// Title and close button, the same on both panel states.
const PanelHeader = () => {
  const t = useT();
  return (
    <PanelHeaderRow>
      <PanelTitle>{t("panel.appTitle")}</PanelTitle>
      <Tooltip content={t("panel.close.tooltip")}>
        <CloseBtn onClick={() => cmdToggleTool(MARKINGS_TOOL_KEY)}>
          <Cross size={10} />
        </CloseBtn>
      </Tooltip>
    </PanelHeaderRow>
  );
};

// The next step for the user in the current tool state.
const toolStatus = (t: ReturnType<typeof useT>, state: { toolState: number; areaVertexCount: number }): string => {
  if (state.toolState === TOOL_STATE.AreaSelecting) {
    return t("status.area", { n: state.areaVertexCount });
  }
  if (state.toolState === TOOL_STATE.SourceSelected) {
    return t("status.line.second");
  }
  return t("status.line.first");
};

const TLMPanelInner = () => {
  const state = useToolState();
  const t = useT();
  const pinned = usePinnedStyles();
  // Expanded line row, -1 for none.
  const [expandedLine, setExpandedLine] = useState<number>(-1);
  // Expanded area row, independent of expandedLine.
  const [expandedArea, setExpandedArea] = useState<number>(-1);
  // Line armed for deletion by the Delete key; a second press in time deletes it.
  // DeleteLineButton shows its confirm row while this matches its line.
  const keyDelete = useKeyedConfirm<number>();
  // Folded lists keep only the header (with count) and the row that is expanded or hovered
  // in the world, so a busy junction doesn't turn the panel into a wall. Kept across node
  // switches on purpose.
  const [linesFolded, setLinesFolded] = useState(false);
  const [areasFolded, setAreasFolded] = useState(false);

  // The expanded rows react to changes pushed by C#. They are adjusted while rendering, on
  // the render that first sees the change, instead of in effects that would commit a frame
  // with the stale row first. The seen values start out null so the first render applies
  // them too.
  const lineListKey = `${state.selectedNodeIndex}:${state.lines.length}`;
  const areaListKey = `${state.selectedNodeIndex}:${state.areas.length}`;
  const [seenLineListKey, setSeenLineListKey] = useState<string | null>(null);
  const [seenAreaListKey, setSeenAreaListKey] = useState<string | null>(null);
  const [seenClickTick, setSeenClickTick] = useState<number | null>(null);

  if (lineListKey !== seenLineListKey || state.lastClickedTick !== seenClickTick) {
    let next = expandedLine;
    // Another node or line count: a node with a single line opens with that line expanded,
    // and a row past the end of the list is dropped.
    if (lineListKey !== seenLineListKey) {
      setSeenLineListKey(lineListKey);
      if (state.lines.length === 1) next = 0;
      else if (next >= state.lines.length) next = -1;
    }
    // A click on a line in the world expands its row, a click that hit no line collapses.
    // The tick changes on every click, so clicking the same line again still counts.
    if (state.lastClickedTick !== seenClickTick) {
      setSeenClickTick(state.lastClickedTick);
      if (state.lastClickedLine >= 0 && state.lastClickedLine < state.lines.length) {
        next = state.lastClickedLine;
      } else if (state.lastClickedTick > 0 && state.lastClickedLine === -1) {
        next = -1;
      }
    }
    if (next !== expandedLine) setExpandedLine(next);
  }

  // Drop the expanded area row when the list shrinks below it.
  if (areaListKey !== seenAreaListKey) {
    setSeenAreaListKey(areaListKey);
    if (expandedArea >= state.areas.length) setExpandedArea(-1);
  }

  // Panel shortcuts while a node is selected. Keys typed into text fields and combos with
  // Ctrl/Meta/Alt are left alone; those belong to the input or the game.
  useEffect(() => {
    if (!state.isActive || state.selectedNodeIndex < 0) return;

    const handler = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.metaKey || e.altKey) return;
      const tag = (e.target as HTMLElement | null)?.tagName?.toUpperCase();
      if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") return;

      const lineCount = state.lines.length;

      // Tab / Shift+Tab: cycle the expanded line.
      if (e.key === "Tab" && lineCount > 0) {
        e.preventDefault();
        const cur = expandedLine < 0 ? -1 : expandedLine;
        const step = e.shiftKey ? -1 : 1;
        const next = ((cur + step) % lineCount + lineCount) % lineCount;
        setExpandedLine(next);
        keyDelete.disarm();
        return;
      }

      // Esc: cancel a pending delete first, then collapse.
      if (e.key === "Escape") {
        if (keyDelete.armed !== null) {
          keyDelete.disarm();
        } else if (expandedLine >= 0) {
          setExpandedLine(-1);
        }
        return;
      }

      // Enter: expand the first line when nothing is expanded.
      if (e.key === "Enter") {
        if (expandedLine < 0 && lineCount > 0) setExpandedLine(0);
        return;
      }

      // Delete: the first press arms, the second deletes, as with the button.
      if (e.key === "Delete" && expandedLine >= 0) {
        keyDelete.press(expandedLine, () => cmdDeleteLine(expandedLine));
        return;
      }

      // 1..5: pick one of the first five dropdown styles for the expanded line.
      if (expandedLine >= 0 && /^[1-5]$/.test(e.key)) {
        const idx = parseInt(e.key, 10) - 1;
        if (idx >= 0 && idx < STYLE_VALUES.length) {
          cmdSetLineStyle(expandedLine, STYLE_VALUES[idx]);
        }
        return;
      }
    };

    document.addEventListener("keydown", handler);
    return () => document.removeEventListener("keydown", handler);
  }, [state.isActive, state.selectedNodeIndex, state.lines.length, expandedLine, keyDelete]);

  if (!state.isActive) return null;

  const inAreaMode = state.toolState === TOOL_STATE.AreaSelecting;
  // A road is edited like a junction (same drawing, lines and areas); only the settings at the
  // bottom differ.
  const isRoad = state.selectedEdgeIndex >= 0;

  // No node selected yet: a short "how to start" card, so activating the tool gives
  // visible feedback before the first node click.
  if (state.selectedNodeIndex < 0) {
    return (
      <Panel>
        <PanelHeader />
        <StatusRow>
          <StatusDot />
          <span>{t("panel.hint.selectNode")}</span>
        </StatusRow>
        <HotkeysFoldout defaultOpen />
      </Panel>
    );
  }

  const popoverLine =
    expandedLine >= 0 && expandedLine < state.lines.length ? state.lines[expandedLine] : null;
  const popoverArea = state.areas.find((a) => a.areaIndex === expandedArea) ?? null;

  const lineStyleOptions = makeLineStyleOptions(t, pinned.lineStyles);
  const areaStyleOptions = makeAreaStyleOptions(t, pinned.areaStyles);
  const fillTemplateOptions = makeFillTemplateOptions(state.fillTemplates);
  const lineOptions: DropdownOption<LineOption>[] = [...makeLineTemplateOptions(state.lineTemplates), ...lineStyleOptions];
  const fillOptions: DropdownOption<FillOption>[] = [...fillTemplateOptions, ...areaStyleOptions];
  // A fill of stripes, grid or chevron shows its line style where a surface shows its fill
  // style, so that list has the fill templates too.
  const fillLineOptions: DropdownOption<LineOption>[] = [...fillTemplateOptions, ...lineStyleOptions];

  return (
    <>
      <Panel>
        <PanelStickyChrome>
          <PanelHeader />
          <StatusRow>
            <StatusDot />
            <span>{toolStatus(t, state)}</span>
          </StatusRow>

          <SectionTitle>{t("section.drawing")}</SectionTitle>
          <ModeRow>
            <Tooltip content={t("mode.lines.tooltip")}>
              <ModeBtn
                $active={!inAreaMode}
                onClick={() => { if (inAreaMode) cmdToggleAreaMode(); }}
              >
                {t("mode.lines")}
              </ModeBtn>
            </Tooltip>
            <Tooltip content={t("mode.area.tooltip")}>
              <ModeBtn
                $active={inAreaMode}
                onClick={() => { if (!inAreaMode) cmdToggleAreaMode(); }}
              >
                {t("mode.area")}
              </ModeBtn>
            </Tooltip>
          </ModeRow>

          {inAreaMode ? (
            <>
              <FieldRow>
                <Tooltip content={t("next.areaStyle.tooltip")}>
                  <FieldLabel>{t("next.areaStyle")}</FieldLabel>
                </Tooltip>
                <Dropdown
                  value={state.fillTemplate !== "" ? state.fillTemplate : state.currentAreaStyle}
                  options={fillOptions}
                  onChange={(s) => (typeof s === "string" ? cmdPickFillTemplate(s) : cmdSetCurrentAreaStyle(s))}
                  onTogglePin={pinAreaStyle}
                />
              </FieldRow>
              <DraftBox>
                <DraftHint>{t("area.draft.hint.add")}</DraftHint>
                <DraftHint>{t("area.draft.hint.undo")}</DraftHint>
                <DraftHint>{t("area.draft.hint.close")}</DraftHint>
                <Btn $full onClick={() => cmdToggleAreaMode()}>
                  <span>{t("area.draft.cancel")}</span>
                </Btn>
              </DraftBox>
            </>
          ) : (
            <>
              <FieldRow>
                <Tooltip content={t("next.lineStyle.tooltip")}>
                  <FieldLabel>{t("next.lineStyle")}</FieldLabel>
                </Tooltip>
                <Dropdown
                  value={state.lineTemplate !== "" ? state.lineTemplate : (state.currentStyle as StyleValue)}
                  options={lineOptions}
                  onChange={(s) => (typeof s === "string" ? cmdPickLineTemplate(s) : cmdSetCurrentStyle(s))}
                  onTogglePin={pinLineStyle}
                />
              </FieldRow>
              {state.hasSourceDot && (
                <NumberField
                  label={t("dot.offset")}
                  tooltip={t("dot.offset.tooltip")}
                  unit={t("unit.metres")}
                  value={state.sourceDotOffsetM}
                  decimals={2}
                  step={0.1}
                  bigStep={0.5}
                  min={-5}
                  max={5}
                  resetTo={0}
                  resetTooltip={t("dot.offset.reset")}
                  onCommit={(v) => cmdSetSourceDotOffset(Math.round(v * 100))}
                />
              )}
            </>
          )}
        </PanelStickyChrome>

        {state.lines.length > 0 && (
          <>
            <FoldoutHeader onClick={() => setLinesFolded(!linesFolded)}>
              <LineChevron $open={!linesFolded}>
                <ChevronRight size={10} />
              </LineChevron>
              <span>{`${t("section.lines")} · ${state.lines.length}`}</span>
            </FoldoutHeader>
            <PanelList>
              {state.lines.map((line) => {
                if (
                  linesFolded &&
                  expandedLine !== line.lineIndex &&
                  state.hoveredLineInGame !== line.lineIndex
                )
                  return null;
                return (
                  <LineRow
                    key={line.lineIndex}
                    line={line}
                    isExpanded={expandedLine === line.lineIndex}
                    isGameHovered={state.hoveredLineInGame === line.lineIndex}
                    isPendingDelete={keyDelete.armed === line.lineIndex}
                    styleOptions={lineOptions}
                    templateSaveArmed={state.templateSaveArmedFill ? "" : state.templateSaveArmed}
                    templateSavedTick={state.templateSavedTick}
                    onToggleExpand={() =>
                      setExpandedLine(expandedLine === line.lineIndex ? -1 : line.lineIndex)
                    }
                    onCancelPendingDelete={keyDelete.disarm}
                  />
                );
              })}
            </PanelList>
          </>
        )}

        {state.areas.length > 0 && (
          <>
            <FoldoutHeader onClick={() => setAreasFolded(!areasFolded)}>
              <LineChevron $open={!areasFolded}>
                <ChevronRight size={10} />
              </LineChevron>
              <span>{`${t("section.areas")} · ${state.areas.length}`}</span>
            </FoldoutHeader>
            <PanelList>
              {state.areas.map((area) => {
                if (
                  areasFolded &&
                  expandedArea !== area.areaIndex &&
                  state.hoveredAreaInGame !== area.areaIndex
                )
                  return null;
                return (
                  <AreaRow
                    key={area.areaIndex}
                    area={area}
                    isExpanded={expandedArea === area.areaIndex}
                    isGameHovered={state.hoveredAreaInGame === area.areaIndex}
                    areaStyleOptions={fillOptions}
                    lineStyleOptions={fillLineOptions}
                    templateSaveArmed={state.templateSaveArmedFill ? state.templateSaveArmed : ""}
                    templateSavedTick={state.templateSavedTick}
                    onToggleExpand={() =>
                      setExpandedArea(expandedArea === area.areaIndex ? -1 : area.areaIndex)
                    }
                  />
                );
              })}
            </PanelList>
          </>
        )}

        {/* Node settings sit at the bottom: the vanilla toggle is a setting, not an action,
            and the full reset is rare and destructive. */}
        {isRoad ? (
          <>
            <RoadSection state={state} />
            <ClipboardSection state={state} isRoad />
            <PresetSection state={state} isRoad />
            <TemplateSection state={state} />
            {(state.lines.length > 0 || state.areas.length > 0 || state.vanillaHidden || state.roadHasSettings) && (
              <ResetNodeButton label="road.reset" tooltip="road.reset.tooltip" />
            )}
            <NodeIdText>{t("panel.roadTitle", { n: state.selectedEdgeIndex })}</NodeIdText>
          </>
        ) : (
          <>
            <SectionTitle>{t("section.node")}</SectionTitle>
            <ToggleRow>
              <FieldLabel>{t("node.vanilla.label")}</FieldLabel>
              <Tooltip content={t("vanilla.tooltip")}>
                <IconToggleBtn
                  $active={state.vanillaHidden}
                  onClick={cmdToggleVanillaMarkings}
                >
                  {state.vanillaHidden ? <EyeOff size={14} /> : <Eye size={14} />}
                </IconToggleBtn>
              </Tooltip>
            </ToggleRow>
            <ApproachList approaches={state.approaches} />

            <SectionTitle>{t("section.rules")}</SectionTitle>
            <Tooltip content={t("auto.mode.tooltip")}>
              <ModeRow>
                <ModeBtn
                  $active={state.autoMode === AUTO_MODE.Automatic}
                  onClick={() => cmdSetAutoMode(AUTO_MODE.Automatic)}
                >
                  {t("auto.mode.auto")}
                </ModeBtn>
                <ModeBtn
                  $active={state.autoMode === AUTO_MODE.Manual}
                  onClick={() => cmdSetAutoMode(AUTO_MODE.Manual)}
                >
                  {t("auto.mode.manual")}
                </ModeBtn>
              </ModeRow>
            </Tooltip>
            {!state.autoGlobalOn && <PanelHint>{t("auto.globalOff")}</PanelHint>}

            <ClipboardSection state={state} />
            <PresetSection state={state} />
            <TemplateSection state={state} />

            {(state.lines.length > 0 || state.areas.length > 0 || state.vanillaHidden) && (
              <ResetNodeButton />
            )}
            <NodeIdText>{t("panel.title", { n: state.selectedNodeIndex })}</NodeIdText>
          </>
        )}

        <HotkeysFoldout />
      </Panel>
      {!inAreaMode && popoverLine?.segments.map((seg) => (
        <SegmentPopover
          key={`pop-${seg.lineIndex}-${seg.segmentIndex}`}
          seg={seg}
        />
      ))}
      {!inAreaMode && popoverArea && (
        <AreaPopover key={`pop-area-${popoverArea.areaIndex}`} area={popoverArea} />
      )}
    </>
  );
};

const LineRow = ({
  line,
  isExpanded,
  isGameHovered,
  isPendingDelete,
  styleOptions,
  templateSaveArmed,
  templateSavedTick,
  onToggleExpand,
  onCancelPendingDelete,
}: {
  line: LineVM;
  isExpanded: boolean;
  isGameHovered: boolean;
  isPendingDelete: boolean;
  styleOptions: DropdownOption<LineOption>[];
  templateSaveArmed: string;
  templateSavedTick: number;
  onToggleExpand: () => void;
  onCancelPendingDelete: () => void;
}) => {
  const t = useT();
  const visibleCount = line.segments.filter((s) => s.visible).length;
  return (
    <LineRowOuter
      $expanded={isExpanded}
      $gameHovered={isGameHovered}
      onMouseEnter={() => cmdSetHoveredLine(line.lineIndex)}
      onMouseLeave={() => cmdSetHoveredLine(-1)}
    >
      <LineHeader onClick={onToggleExpand}>
        <LineChevron $open={isExpanded}>
          <ChevronRight size={10} />
        </LineChevron>
        {/* 1-based for humans; commands keep the raw index. */}
        <LineTitle>{t("line.title", { n: line.lineIndex + 1 })}</LineTitle>
        <Tooltip content={styleLabel(t, line.style)}>
          <SwatchWrap>
            <LineStylePreview style={line.style} width={28} height={8} />
            {isG87LineStyle(line.style) && <G87Mark>G87</G87Mark>}
          </SwatchWrap>
        </Tooltip>
        <LineSegCount>
          {t("line.segCount", { visible: visibleCount, total: line.segments.length })}
        </LineSegCount>
      </LineHeader>
      <LineBody $open={isExpanded}>
        <StyleSelector line={line} options={styleOptions} />
        <CurvatureInput line={line} />
        <TemplateSaveRow fill={false} index={line.lineIndex} armed={templateSaveArmed} savedTick={templateSavedTick} />
        {line.segments.map((seg) => (
          <SegmentRowComponent key={`${seg.lineIndex}-${seg.segmentIndex}`} seg={seg} />
        ))}
        <DeleteLineButton
          lineIndex={line.lineIndex}
          keyboardConfirming={isPendingDelete}
          onKeyboardCancel={onCancelPendingDelete}
        />
      </LineBody>
    </LineRowOuter>
  );
};

// Same layout as LineRow. The body has the fill style, a visibility toggle and a two-step
// delete.
const AreaRow = ({
  area,
  isExpanded,
  isGameHovered,
  areaStyleOptions,
  lineStyleOptions,
  templateSaveArmed,
  templateSavedTick,
  onToggleExpand,
}: {
  area: AreaVM;
  isExpanded: boolean;
  isGameHovered: boolean;
  // Both lists start with the fill templates.
  areaStyleOptions: DropdownOption<FillOption>[];
  lineStyleOptions: DropdownOption<LineOption>[];
  templateSaveArmed: string;
  templateSavedTick: number;
  onToggleExpand: () => void;
}) => {
  const t = useT();
  const deleteConfirm = useConfirm();

  return (
    <LineRowOuter
      $expanded={isExpanded}
      $gameHovered={isGameHovered}
      onMouseEnter={() => cmdSetHoveredArea(area.areaIndex)}
      onMouseLeave={() => cmdClearHoveredArea(area.areaIndex)}
    >
      <LineHeader onClick={onToggleExpand}>
        <LineChevron $open={isExpanded}>
          <ChevronRight size={10} />
        </LineChevron>
        {/* 1-based for humans; commands keep the raw index. */}
        <LineTitle>{t("area.title", { n: area.areaIndex + 1 })}</LineTitle>
        <Tooltip content={areaLabel(t, area)}>
          <SwatchWrap>
            <AreaSwatch area={area} size={12} />
          </SwatchWrap>
        </Tooltip>
        <LineSegCount>
          {area.pieceCount > 1
            ? t("area.pieces", { visible: area.visiblePieces, total: area.pieceCount })
            : t("area.meta.vertices", { n: area.vertexCount })}
        </LineSegCount>
      </LineHeader>
      <LineBody $open={isExpanded}>
        <Tooltip content={t("fill.kind.tooltip")}>
          <ModeRow>
            {FILL_KINDS.map((k) => (
              <ModeBtn
                key={k}
                $active={area.fillKind === k || (k === FILL_KIND.Surface && !isLineFill(area))}
                onClick={() => cmdSetAreaFillKind(area.areaIndex, k)}
              >
                {t(`fill.kind.${k}` as StringKey)}
              </ModeBtn>
            ))}
          </ModeRow>
        </Tooltip>
        {isLineFill(area) ? (
          <>
            <NumberField
              label={t("fill.angle")}
              tooltip={t("fill.angle.tooltip")}
              unit={t("unit.degrees")}
              value={area.fillAngle}
              decimals={0}
              step={5}
              bigStep={15}
              min={10}
              max={170}
              onCommit={(v) => cmdSetAreaFillAngle(area.areaIndex, Math.round(v))}
            />
            <NumberField
              label={t("fill.spacing")}
              tooltip={t("fill.spacing.tooltip")}
              unit={t("unit.metres")}
              value={area.fillSpacing}
              decimals={1}
              step={0.1}
              bigStep={0.5}
              min={0.5}
              max={10}
              onCommit={(v) => cmdSetAreaFillSpacing(area.areaIndex, Math.round(v * 10))}
            />
            <FieldRow>
              <FieldLabel>{t("fill.lineStyle")}</FieldLabel>
              <Dropdown
                value={area.fillLineStyle as LineOption}
                options={lineStyleOptions}
                onChange={(s) =>
                  typeof s === "string" ? cmdApplyFillTemplate(area.areaIndex, s) : cmdSetAreaFillLineStyle(area.areaIndex, s)
                }
                onTogglePin={pinLineStyle}
              />
            </FieldRow>
          </>
        ) : (
          <FieldRow>
            <FieldLabel>{t("area.style")}</FieldLabel>
            <Dropdown
              value={area.styleId as FillOption}
              options={areaStyleOptions}
              onChange={(s) =>
                typeof s === "string" ? cmdApplyFillTemplate(area.areaIndex, s) : cmdSetAreaStyle(area.areaIndex, s)
              }
              onTogglePin={pinAreaStyle}
            />
          </FieldRow>
        )}
        <TemplateSaveRow fill index={area.areaIndex} armed={templateSaveArmed} savedTick={templateSavedTick} />
        <Tooltip content={area.visible ? t("area.hide.tooltip") : t("area.show.tooltip")}>
          <Btn $full onClick={() => cmdToggleAreaVisible(area.areaIndex)}>
            {area.visible ? <Eye size={12} /> : <EyeOff size={12} />}
            <span>{area.visible ? t("area.hide.tooltip") : t("area.show.tooltip")}</span>
          </Btn>
        </Tooltip>
        {!deleteConfirm.armed ? (
          <Btn $danger $full onClick={deleteConfirm.arm}>
            <Trash size={12} color={T.colorDanger} />
            <span>{t("area.delete")}</span>
          </Btn>
        ) : (
          <ConfirmDeleteRow
            onCancel={deleteConfirm.disarm}
            onConfirm={() => deleteConfirm.confirm(() => cmdDeleteArea(area.areaIndex))}
          />
        )}
      </LineBody>
    </LineRowOuter>
  );
};

// Removes every line and area on the node and the vanilla-hide override (on a road, every
// setting of its lines). Destructive, so it needs the same two-step confirm as deletes.
const ResetNodeButton = ({ label = "node.reset", tooltip = "node.reset.tooltip" }: { label?: StringKey; tooltip?: StringKey }) => {
  const t = useT();
  const resetConfirm = useConfirm();

  if (!resetConfirm.armed) {
    return (
      <Tooltip content={t(tooltip)}>
        <Btn $danger $full onClick={resetConfirm.arm}>
          <Trash size={12} color={T.colorDanger} />
          <span>{t(label)}</span>
        </Btn>
      </Tooltip>
    );
  }
  return (
    <ConfirmDeleteRow
      onCancel={resetConfirm.disarm}
      onConfirm={() => resetConfirm.confirm(cmdResetNode)}
    />
  );
};

// Copy, paste and rotate of the junction's markings. C# keeps the clipboard and the second
// press Paste asks for on a junction that already has markings (state.pasteArmed), because
// the copy and paste hotkeys go the same way; the buttons only show that state.
// A road has the same section with one Flip button in place of the two rotate buttons: its
// copy goes on two ways round, as copied and end for end. A junction's copy cannot be pasted
// on a road, nor a road's on a junction (state.pasteWrongKind): Paste is then dimmed.
// Rotate and Flip are dimmed too when no other way round would paste anything
// (state.pasteNoOtherWay).
// Each button fills its tooltip wrapper, so they share the row's width.
const CLIPBOARD_BTN_STYLE = { flex: 1 };

// The section's texts for a junction and for a road.
const CLIPBOARD_TEXT: Record<"junction" | "road", {
  copy: StringKey; copyNone: StringKey; paste: StringKey; wrongKind: StringKey;
  confirm: StringKey; turn: StringKey; turnNone: StringKey; turnOnly: StringKey;
  result: StringKey; resultAll: StringKey; switches: StringKey;
}> = {
  junction: {
    copy: "clipboard.copy.tooltip",
    copyNone: "clipboard.copy.none",
    paste: "clipboard.paste.tooltip",
    wrongKind: "clipboard.paste.wrongKind",
    confirm: "clipboard.paste.confirm",
    turn: "clipboard.rotate.tooltip",
    turnNone: "clipboard.rotate.none",
    turnOnly: "clipboard.rotate.only",
    result: "clipboard.result",
    resultAll: "clipboard.result.all",
    switches: "clipboard.result.switches",
  },
  road: {
    copy: "clipboard.copy.tooltip.road",
    copyNone: "clipboard.copy.none.road",
    paste: "clipboard.paste.tooltip.road",
    wrongKind: "clipboard.paste.wrongKind.road",
    confirm: "clipboard.paste.confirm.road",
    turn: "clipboard.flip.tooltip",
    turnNone: "clipboard.flip.none",
    turnOnly: "clipboard.flip.only",
    result: "clipboard.result.road",
    resultAll: "clipboard.result.all",
    switches: "clipboard.result.switches.road",
  },
};

// The line under the buttons after a paste or a preset, on a junction and on a road. No
// count in it is ever 0: a kind is listed only when some of it was pasted, and the skipped
// part of the sentence is there only when something of the copy had no place here.
// Nothing pasted and nothing skipped: the copy holds switches only, and has nothing to count.
// Nothing pasted and something skipped does not get here, so there is no text for it. C# never
// pastes a copy that holds lines, fills or moved dots where none of them fits, nor a road's
// copy of nothing but choices for the game's lines where the road has none of those lines
// (MarkingClipboardUtils.TryBestRotation and TryNextRotation): the road or junction is left as
// it is and a message says so. A copy of switches only has nothing that is counted as skipped
// (MarkingClipboardUtils.Map).
const pasteResultText = (t: ReturnType<typeof useT>, state: ToolStateVM, isRoad: boolean): string => {
  const text = CLIPBOARD_TEXT[isRoad ? "road" : "junction"];
  const parts: string[] = [];
  if (state.pasteApplied > 0) parts.push(t("clipboard.result.drawn", { n: state.pasteApplied }));
  if (state.pasteMovedDots > 0) parts.push(t("clipboard.result.dots", { n: state.pasteMovedDots }));
  if (state.pasteLineChoices > 0) parts.push(t("clipboard.result.choices", { n: state.pasteLineChoices }));
  if (parts.length === 0) return t(text.switches);
  const what = parts.join(", ");
  if (state.pasteSkipped === 0) return t(text.resultAll, { what });
  return t(text.result, { what, skipped: state.pasteSkipped });
};

const ClipboardSection = ({ state, isRoad = false }: { state: ToolStateVM; isRoad?: boolean }) => {
  const t = useT();
  const text = CLIPBOARD_TEXT[isRoad ? "road" : "junction"];
  const turnTooltip = t(state.canRotateMarkings ? text.turn : state.pasteNoOtherWay ? text.turnOnly : text.turnNone);
  const pasteTooltip = t(state.canPasteMarkings ? text.paste : state.pasteWrongKind ? text.wrongKind : "clipboard.paste.none");
  return (
    <>
      <SectionTitle>{t("section.clipboard")}</SectionTitle>
      <ConfirmRow>
        <Tooltip content={t(state.canCopyMarkings ? text.copy : text.copyNone)}>
          <Btn style={CLIPBOARD_BTN_STYLE} $disabled={!state.canCopyMarkings} onClick={() => state.canCopyMarkings && cmdCopyMarkings()}>
            <span>{t("clipboard.copy")}</span>
          </Btn>
        </Tooltip>
        <Tooltip content={pasteTooltip}>
          <Btn
            style={CLIPBOARD_BTN_STYLE}
            $disabled={!state.canPasteMarkings}
            $armed={state.pasteArmed}
            onClick={() => state.canPasteMarkings && cmdPasteMarkings()}
          >
            <span>{t("clipboard.paste")}</span>
          </Btn>
        </Tooltip>
        {isRoad ? (
          <Tooltip content={turnTooltip}>
            <Btn style={CLIPBOARD_BTN_STYLE} $disabled={!state.canRotateMarkings} onClick={() => state.canRotateMarkings && cmdRotateMarkings(1)}>
              <span>{t("clipboard.flip")}</span>
            </Btn>
          </Tooltip>
        ) : (
          <>
            <Tooltip content={turnTooltip}>
              <Btn style={CLIPBOARD_BTN_STYLE} $disabled={!state.canRotateMarkings} onClick={() => state.canRotateMarkings && cmdRotateMarkings(-1)}>
                <span>⟲</span>
              </Btn>
            </Tooltip>
            <Tooltip content={turnTooltip}>
              <Btn style={CLIPBOARD_BTN_STYLE} $disabled={!state.canRotateMarkings} onClick={() => state.canRotateMarkings && cmdRotateMarkings(1)}>
                <span>⟳</span>
              </Btn>
            </Tooltip>
          </>
        )}
      </ConfirmRow>
      {state.pasteArmed && <PanelHint>{t(text.confirm)}</PanelHint>}
      {state.pasteShown && <PanelHint>{pasteResultText(t, state, isRoad)}</PanelHint>}
    </>
  );
};

// Named presets: saved copies of a junction's or a road's markings. C# keeps them as files
// that every city shares, and lists here the ones that fit the selection: a junction's for a
// junction, a road's for a road. A click on one pastes it the way Paste pastes the copy, so
// Rotate and Flip above work afterwards; C# holds its second click (state.presetArmed), as
// it holds Paste's, and the second click of a save under a name that is taken
// (state.presetSaveArmed). C# also checks every name. Delete's second click is held here.
// As long as MarkingPresetFile.kMaxNameLength.
const PRESET_NAME_MAX = 48;

// The preset's button fills its tooltip wrapper, which fills the row.
const PRESET_BTN_STYLE = { flex: 1, minWidth: 0 };

// The swatch before a template's name on its button.
const TEMPLATE_SWATCH_STYLE = { flexShrink: 0, marginRight: T.space1 };

// The name field a preset's button turns into while it is renamed. `onDone` gets the name
// to keep, or null to leave the old one.
const PresetRenameInput = ({ name, onDone }: { name: string; onDone: (next: string | null) => void }) => {
  const [draft, setDraft] = useState(name);
  // Enter ends the rename and removes the field, which may blur it: only the first counts.
  const done = useRef(false);
  const finish = (next: string | null) => {
    if (done.current) return;
    done.current = true;
    onDone(next);
  };
  return (
    <PresetNameInput
      type="text"
      autoFocus
      value={draft}
      onChange={(e: ChangeEvent<HTMLInputElement>) => setDraft(e.target.value.slice(0, PRESET_NAME_MAX))}
      onBlur={() => finish(draft)}
      onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
        if (e.key === "Enter") finish(draft);
        else if (e.key === "Escape") finish(null);
      }}
    />
  );
};

const PresetSection = ({ state, isRoad = false }: { state: ToolStateVM; isRoad?: boolean }) => {
  const t = useT();
  const [name, setName] = useState("");
  const [renaming, setRenaming] = useState<string | null>(null);
  const deleteConfirm = useKeyedConfirm<string>();

  // A saved preset empties the name box.
  useEffect(() => setName(""), [state.presetSavedTick]);

  const save = () => {
    if (state.canCopyMarkings) cmdSaveMarkingPreset(name);
  };
  const saveArmed = state.presetSaveArmed !== "";
  const saveTooltip: StringKey = state.canCopyMarkings
    ? (isRoad ? "preset.save.tooltip.road" : "preset.save.tooltip")
    : (isRoad ? "preset.save.none.road" : "preset.save.none");

  return (
    <>
      <SectionTitle>{t("section.presets")}</SectionTitle>
      <PresetRow>
        <PresetNameInput
          type="text"
          value={name}
          placeholder={t("preset.name.placeholder")}
          onChange={(e: ChangeEvent<HTMLInputElement>) => setName(e.target.value.slice(0, PRESET_NAME_MAX))}
          onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
            if (e.key === "Enter") save();
          }}
        />
        <Tooltip content={t(saveTooltip)}>
          <Btn $disabled={!state.canCopyMarkings} $armed={saveArmed} onClick={save}>
            <span>{t("preset.save")}</span>
          </Btn>
        </Tooltip>
      </PresetRow>
      {saveArmed && <PanelHint>{t("preset.save.confirm", { name: state.presetSaveArmed })}</PanelHint>}
      {state.presets.length === 0 && <PanelHint>{t(isRoad ? "preset.none.road" : "preset.none")}</PanelHint>}
      {state.presets.map((preset) => (
        <PresetRow key={preset}>
          {renaming === preset ? (
            <PresetRenameInput
              name={preset}
              onDone={(next) => {
                setRenaming(null);
                // C# refuses an empty name with a message; the same name again is no rename.
                if (next !== null && next.trim() !== preset) cmdRenameMarkingPreset(preset, next);
              }}
            />
          ) : (
            <Tooltip content={t(isRoad ? "preset.apply.tooltip.road" : "preset.apply.tooltip")}>
              <Btn
                style={PRESET_BTN_STYLE}
                $armed={state.presetArmed === preset}
                onClick={() => cmdApplyMarkingPreset(preset)}
              >
                <PresetName>{preset}</PresetName>
              </Btn>
            </Tooltip>
          )}
          <Tooltip content={t("preset.rename.tooltip")}>
            <Btn onClick={() => setRenaming(preset)}>
              <span>{t("preset.rename")}</span>
            </Btn>
          </Tooltip>
          <Tooltip content={t(deleteConfirm.armed === preset ? "preset.delete.confirm" : "preset.delete.tooltip")}>
            <Btn
              $armed={deleteConfirm.armed === preset}
              onClick={() => deleteConfirm.press(preset, () => cmdDeleteMarkingPreset(preset))}
            >
              <Trash size={12} color={T.colorDanger} />
            </Btn>
          </Tooltip>
        </PresetRow>
      ))}
      {state.presetArmed !== "" && (
        <PanelHint>{t(isRoad ? "preset.apply.confirm.road" : "preset.apply.confirm")}</PanelHint>
      )}
    </>
  );
};

// "Save as template" in a line's or a fill's row: keeps the row's settings under the name
// typed. C# keeps the templates in one file that every city shares, checks every name, and
// holds the second click of a save under a name that is taken (`armed`, empty for none).
const TemplateSaveRow = ({ fill, index, armed, savedTick }: { fill: boolean; index: number; armed: string; savedTick: number }) => {
  const t = useT();
  const [name, setName] = useState("");

  // A saved template empties the name box.
  useEffect(() => setName(""), [savedTick]);

  const save = () => (fill ? cmdSaveFillTemplate(index, name) : cmdSaveLineTemplate(index, name));
  // The save that waits is this row's when its box holds the name it waits for.
  const isArmed = armed !== "" && armed.toLowerCase() === name.trim().toLowerCase();

  return (
    <>
      <PresetRow>
        <PresetNameInput
          type="text"
          value={name}
          placeholder={t("template.name.placeholder")}
          onChange={(e: ChangeEvent<HTMLInputElement>) => setName(e.target.value.slice(0, PRESET_NAME_MAX))}
          onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
            if (e.key === "Enter") save();
          }}
        />
        <Tooltip content={t(fill ? "template.save.tooltip.fill" : "template.save.tooltip.line")}>
          <Btn $armed={isArmed} onClick={save}>
            <span>{t("template.save")}</span>
          </Btn>
        </Tooltip>
      </PresetRow>
      {isArmed && <PanelHint>{t("template.save.confirm", { name: armed })}</PanelHint>}
    </>
  );
};

// What a fill template holds, in words: the fill style, or for stripes, grid and chevron
// the kind, the line style, the angle and the spacing.
const fillTemplateText = (t: ReturnType<typeof useT>, template: FillTemplateVM): string =>
  isLineFill(template)
    ? t("template.fill.lines", { what: areaLabel(t, template), angle: template.fillAngle, spacing: template.fillSpacing.toFixed(1) })
    : areaLabel(t, template);

// The list of templates, line templates first: a click on one picks it for the next line
// or fill, as picking it at the top of the "next" style list does; Rename and Delete work
// as a preset's, with Delete's second click held here.
const TemplateSection = ({ state }: { state: ToolStateVM }) => {
  const t = useT();
  // `${fill ? "fill" : "line"}:${name}`: a line and a fill template may share a name.
  const [renaming, setRenaming] = useState<string | null>(null);
  const deleteConfirm = useKeyedConfirm<string>();

  const rows = [
    ...state.lineTemplates.map((template) => ({
      key: `line:${template.name}`,
      fill: false,
      name: template.name,
      inUse: state.lineTemplate === template.name,
      preview: <LineStylePreview style={template.style} width={28} height={8} />,
      tooltip: t("template.pick.tooltip.line", { what: styleLabel(t, template.style), curv: template.curv }),
    })),
    ...state.fillTemplates.map((template) => ({
      key: `fill:${template.name}`,
      fill: true,
      name: template.name,
      inUse: state.fillTemplate === template.name,
      preview: <AreaSwatch area={template} size={12} />,
      tooltip: t("template.pick.tooltip.fill", { what: fillTemplateText(t, template) }),
    })),
  ];

  return (
    <>
      <SectionTitle>{t("section.templates")}</SectionTitle>
      {rows.length === 0 && <PanelHint>{t("template.none")}</PanelHint>}
      {rows.map((row) => (
        <PresetRow key={row.key}>
          {renaming === row.key ? (
            <PresetRenameInput
              name={row.name}
              onDone={(next) => {
                setRenaming(null);
                // C# refuses an empty name with a message; the same name again is no rename.
                if (next !== null && next.trim() !== row.name) cmdRenameMarkingTemplate(row.fill, row.name, next);
              }}
            />
          ) : (
            <Tooltip content={row.tooltip}>
              <Btn
                style={PRESET_BTN_STYLE}
                onClick={() => (row.fill ? cmdPickFillTemplate(row.name) : cmdPickLineTemplate(row.name))}
              >
                <SwatchWrap style={TEMPLATE_SWATCH_STYLE}>{row.preview}</SwatchWrap>
                <PresetName>{row.inUse ? `${row.name} · ${t("template.inUse")}` : row.name}</PresetName>
              </Btn>
            </Tooltip>
          )}
          <Tooltip content={t("template.rename.tooltip")}>
            <Btn onClick={() => setRenaming(row.key)}>
              <span>{t("preset.rename")}</span>
            </Btn>
          </Tooltip>
          <Tooltip content={t(deleteConfirm.armed === row.key ? "template.delete.confirm" : "template.delete.tooltip")}>
            <Btn
              $armed={deleteConfirm.armed === row.key}
              onClick={() => deleteConfirm.press(row.key, () => cmdDeleteMarkingTemplate(row.fill, row.name))}
            >
              <Trash size={12} color={T.colorDanger} />
            </Btn>
          </Tooltip>
        </PresetRow>
      ))}
    </>
  );
};

// Second step of a panel delete: the first click swaps the button for this row, which goes
// back after CONFIRM_TIMEOUT_MS. Inline rather than a modal, because overlay positioning in
// cohtml is fragile and the item stays visible above while confirming.
const ConfirmDeleteRow = ({ onCancel, onConfirm }: { onCancel: () => void; onConfirm: () => void }) => {
  const t = useT();
  return (
    <ConfirmRow>
      <Btn onClick={onCancel}>
        <span>{t("line.delete.cancel")}</span>
      </Btn>
      <Btn $danger onClick={onConfirm}>
        <Trash size={12} color={T.colorDanger} />
        <span>{t("line.delete.confirm.btn")}</span>
      </Btn>
    </ConfirmRow>
  );
};

const DeleteLineButton = ({
  lineIndex,
  keyboardConfirming,
  onKeyboardCancel,
}: {
  lineIndex: number;
  keyboardConfirming: boolean;
  onKeyboardCancel: () => void;
}) => {
  const t = useT();
  // Armed either by a click here or by the Delete key through keyboardConfirming. Only the
  // click arm lives here; the parent owns and times out the keyboard one.
  const clickConfirm = useConfirm();

  // Clears both arms. After a delete the next line takes over this row's index, and must
  // not inherit the armed state.
  const disarm = () => {
    clickConfirm.disarm();
    if (keyboardConfirming) onKeyboardCancel();
  };

  if (!clickConfirm.armed && !keyboardConfirming) {
    return (
      <Btn $danger $full onClick={clickConfirm.arm}>
        <Trash size={12} color={T.colorDanger} />
        <span>{t("line.delete")}</span>
      </Btn>
    );
  }

  return (
    <ConfirmDeleteRow
      onCancel={disarm}
      onConfirm={() => {
        disarm();
        cmdDeleteLine(lineIndex);
      }}
    />
  );
};

// Curvature in percent of the C# pull factor range 0..0.8 (50% is the default 0.4 arc).
// A text field, since range sliders don't work in cohtml: digits only, committed on Enter
// or blur and clamped to 0..100. While the user types, the draft owns the field; otherwise
// it shows the C# value.
const CURV_DEFAULT = 50;

const CurvatureInput = ({ line }: { line: LineVM }) => {
  const t = useT();
  const [draft, setDraft] = useState<string | null>(null);

  const commit = () => {
    if (draft === null) return;
    const v = parseInt(draft, 10);
    if (!isNaN(v)) {
      cmdSetLineCurvature(line.lineIndex, Math.max(0, Math.min(100, v)));
    }
    setDraft(null);
  };

  // −/+: ±1, Shift ±10, Ctrl ±5. Steps from an uncommitted draft when there is one, since
  // that is what the user sees.
  const step = (dir: 1 | -1, e: ReactMouseEvent<HTMLButtonElement>) => {
    const mag = e.shiftKey ? 10 : e.ctrlKey ? 5 : 1;
    const parsed = draft !== null ? parseInt(draft, 10) : NaN;
    const base = !isNaN(parsed) ? parsed : line.curv;
    setDraft(null);
    cmdSetLineCurvature(line.lineIndex, Math.max(0, Math.min(100, base + dir * mag)));
  };

  return (
    <CurvRow>
      <Tooltip content={t("line.curvature.tooltip")}>
        <CurvLabel>{t("line.curvature")}</CurvLabel>
      </Tooltip>
      <Tooltip content={t("line.curvature.step")}>
        <CurvStepBtn onClick={(e: ReactMouseEvent<HTMLButtonElement>) => step(-1, e)}>−</CurvStepBtn>
      </Tooltip>
      <CurvInput
        type="text"
        value={draft ?? String(line.curv)}
        onChange={(e: ChangeEvent<HTMLInputElement>) =>
          setDraft(e.target.value.replace(/[^0-9]/g, "").slice(0, 3))
        }
        onBlur={commit}
        onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
          if (e.key === "Enter") commit();
        }}
      />
      <Tooltip content={t("line.curvature.step")}>
        <CurvStepBtn onClick={(e: ReactMouseEvent<HTMLButtonElement>) => step(1, e)}>+</CurvStepBtn>
      </Tooltip>
      <CurvUnit>%</CurvUnit>
      {line.curv !== CURV_DEFAULT && (
        <Tooltip content={t("line.curvature.reset")}>
          <CurvResetBtn
            onClick={() => cmdSetLineCurvature(line.lineIndex, CURV_DEFAULT)}
          >
            <Cycle size={12} />
          </CurvResetBtn>
        </Tooltip>
      )}
    </CurvRow>
  );
};

// The line's style list: a style sets the line's style, a line template at the top its style
// and curvature. The panel rebuilds the options on each render, so they follow locale changes.
const StyleSelector = ({ line, options }: { line: LineVM; options: DropdownOption<LineOption>[] }) => (
  <StyleRow>
    <Dropdown
      value={line.style as LineOption}
      options={options}
      onChange={(s) => (typeof s === "string" ? cmdApplyLineTemplate(line.lineIndex, s) : cmdSetLineStyle(line.lineIndex, s))}
      onTogglePin={pinLineStyle}
    />
  </StyleRow>
);

const SegmentRowComponent = ({ seg }: { seg: SegmentVM }) => {
  const t = useT();
  return (
    <SegmentRow
      $hidden={!seg.visible}
      onClick={() => cmdToggleSegment(seg.lineIndex, seg.segmentIndex)}
    >
      {/* 1-based for humans; commands keep the raw index. */}
      <SegmentInfo>{t("segment.label", { n: seg.segmentIndex + 1 })}</SegmentInfo>
      <SegmentLen>{t("segment.length", { m: seg.lengthM.toFixed(1) })}</SegmentLen>
      <SegmentIndicator>
        {seg.visible ? <Eye size={12} /> : <EyeOff size={12} />}
      </SegmentIndicator>
    </SegmentRow>
  );
};

// The settings of a selected road: the whole-road switch and the game's lines along it, left
// to right, each with the junction editor's line styles plus "the game's own" and "hidden".
// Hovering a row draws that line on the road; Shift while choosing is read by C#.
const RoadSection = ({ state }: { state: ToolStateVM }) => {
  const t = useT();
  const pinned = usePinnedStyles();
  const options: DropdownOption<number>[] = [
    { value: ROAD_LINE.Game, label: t("road.line.game") },
    { value: ROAD_LINE.Hidden, label: t("road.line.hidden"), preview: <EyeOff size={12} /> },
    ...makeLineStyleOptions(t, pinned.lineStyles),
  ];
  const stretchShown = state.stretchApplied + state.stretchSkipped > 0;

  return (
    <>
      <SectionTitle>{t("section.road")}</SectionTitle>
      <ToggleRow>
        <FieldLabel>{t("node.vanilla.label")}</FieldLabel>
        <Tooltip content={t("road.vanilla.tooltip")}>
          <IconToggleBtn $active={state.vanillaHidden} onClick={cmdToggleVanillaMarkings}>
            {state.vanillaHidden ? <EyeOff size={14} /> : <Eye size={14} />}
          </IconToggleBtn>
        </Tooltip>
      </ToggleRow>

      <FieldLabel>{t("road.lines")}</FieldLabel>
      {state.roadLines.length === 0 ? (
        <PanelHint>{t("road.lines.none")}</PanelHint>
      ) : (
        state.roadLines.map((line) => <RoadLineRow key={line.rowIndex} line={line} options={options} />)
      )}
      {state.roadLines.length > 0 && <PanelHint>{t("road.shift.hint")}</PanelHint>}
      {stretchShown && (
        <PanelHint>{t("road.stretch.result", { applied: state.stretchApplied, skipped: state.stretchSkipped })}</PanelHint>
      )}
    </>
  );
};

const RoadLineRow = ({ line, options }: { line: RoadLineVM; options: DropdownOption<number>[] }) => {
  const t = useT();
  const title = t("road.line.title", { n: line.rowIndex + 1 });
  return (
    <FieldRow
      onMouseEnter={() => cmdSetHoveredRoadLine(line.rowIndex)}
      onMouseLeave={() => cmdSetHoveredRoadLine(-1)}
    >
      <Tooltip content={t("road.line.tooltip")}>
        <FieldLabel>{line.painted ? title : `${title} · ${t("road.line.unpainted")}`}</FieldLabel>
      </Tooltip>
      <Dropdown
        value={line.choice}
        options={options}
        onChange={(choice) => cmdSetRoadLine(line.rowIndex, choice)}
        onTogglePin={(v) => { if (v >= 0) cmdTogglePinLineStyle(v); }}
      />
    </FieldRow>
  );
};

// The roads entering the junction, each with its crosswalk paint switch. Hovering a row
// draws that road's edge at the junction.
const ApproachList = ({ approaches }: { approaches: ApproachVM[] }) => {
  const t = useT();
  if (approaches.length === 0) return null;
  return (
    <>
      <FieldLabel>{t("section.approaches")}</FieldLabel>
      {approaches.map((a) => (
        <ToggleRow
          key={a.approachIndex}
          onMouseEnter={() => cmdSetHoveredApproach(a.approachIndex)}
          onMouseLeave={() => cmdSetHoveredApproach(-1)}
        >
          <FieldLabel>{`${t("approach.title", { n: a.approachIndex + 1 })} · ${t("approach.crosswalk")}`}</FieldLabel>
          <Tooltip content={t("approach.crosswalk.tooltip")}>
            <IconToggleBtn
              $active={a.hideCrosswalk}
              onClick={() => cmdToggleApproachCrosswalk(a.approachIndex)}
            >
              {a.hideCrosswalk ? <EyeOff size={14} /> : <Eye size={14} />}
            </IconToggleBtn>
          </Tooltip>
        </ToggleRow>
      ))}
    </>
  );
};

// A number with −/+ steppers and a text field, committed on Enter or blur and clamped; the
// curvature field's pattern, for any unit. Shift+click steps by bigStep.
const NumberField = ({
  label,
  tooltip,
  unit,
  value,
  decimals,
  step,
  bigStep,
  min,
  max,
  resetTo,
  resetTooltip,
  onCommit,
}: {
  label: string;
  tooltip: string;
  unit: string;
  value: number;
  decimals: number;
  step: number;
  bigStep: number;
  min: number;
  max: number;
  resetTo?: number;
  resetTooltip?: string;
  onCommit: (value: number) => void;
}) => {
  const t = useT();
  const [draft, setDraft] = useState<string | null>(null);
  const clamp = (v: number) => Math.max(min, Math.min(max, v));
  const round = (v: number) => Number(v.toFixed(decimals));

  const commit = () => {
    if (draft === null) return;
    const v = parseFloat(draft.replace(",", "."));
    if (!isNaN(v)) onCommit(round(clamp(v)));
    setDraft(null);
  };

  const stepBy = (dir: 1 | -1, e: ReactMouseEvent<HTMLButtonElement>) => {
    const parsed = draft !== null ? parseFloat(draft.replace(",", ".")) : NaN;
    const base = !isNaN(parsed) ? parsed : value;
    setDraft(null);
    onCommit(round(clamp(base + dir * (e.shiftKey ? bigStep : step))));
  };

  return (
    <CurvRow>
      <Tooltip content={tooltip}>
        <CurvLabel>{label}</CurvLabel>
      </Tooltip>
      <Tooltip content={t("number.step")}>
        <CurvStepBtn onClick={(e: ReactMouseEvent<HTMLButtonElement>) => stepBy(-1, e)}>−</CurvStepBtn>
      </Tooltip>
      <CurvInput
        type="text"
        value={draft ?? value.toFixed(decimals)}
        onChange={(e: ChangeEvent<HTMLInputElement>) =>
          setDraft(e.target.value.replace(/[^0-9.,-]/g, "").slice(0, 6))
        }
        onBlur={commit}
        onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
          if (e.key === "Enter") commit();
        }}
      />
      <Tooltip content={t("number.step")}>
        <CurvStepBtn onClick={(e: ReactMouseEvent<HTMLButtonElement>) => stepBy(1, e)}>+</CurvStepBtn>
      </Tooltip>
      <CurvUnit>{unit}</CurvUnit>
      {resetTo !== undefined && value !== resetTo && (
        <Tooltip content={resetTooltip ?? ""}>
          <CurvResetBtn onClick={() => onCommit(resetTo)}>
            <Cycle size={12} />
          </CurvResetBtn>
        </Tooltip>
      )}
    </CurvRow>
  );
};
