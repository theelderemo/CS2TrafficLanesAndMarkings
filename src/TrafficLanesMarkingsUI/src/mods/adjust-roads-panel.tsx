import { CSSProperties, MouseEvent as ReactMouseEvent, useEffect, useState } from "react";
import { createPortal } from "react-dom";
import {
  useAdjustRoads,
  useAdjustRoadsLayout,
  cmdAdjustRoadsRun,
  cmdSetAdjustRoadsLayout,
  AdjustRoadsVM,
  BUNDLE_PRIORITY_YIELD,
  BUNDLE_PRIORITY_STOP,
  BUNDLE_HIGH_PRIORITY,
  BUNDLE_ROUNDABOUT,
  BUNDLE_RING_SPEED,
  BUNDLE_CLEAR,
  BUNDLE_CLEAR_LIGHTS,
} from "../hooks/useAdjustRoads";
import { useKeyedConfirm, KeyedConfirm } from "../hooks/useConfirm";
import { TooltipProvider, Tooltip } from "../components/Tooltip";
import { useT } from "../i18n";
import type { StringKey } from "../i18n";
import { Box, BoxHeader, BoxTitle } from "./toolbox.styles";
import { ArBody, ArName, ArNote, ArSection, ArRow, ArBtn, ArReport, ArReportLine } from "./adjust-roads-panel.styles";

type Translate = ReturnType<typeof useT>;

// Where the panel opens, in UI pixels: right of the tool box's default spot. A drag moves
// it, and the place is saved in the mod settings (GetAdjustRoadsLayout).
const DEFAULT_POS = { x: 290, y: 110 };
const KEEP_ON_SCREEN = 40;

const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));

// Name and tooltip per bundle, indexed by BUNDLE_*.
const BUNDLES: { name: StringKey; tooltip: StringKey }[] = [
  { name: "adjustRoads.bundle.priorityYield", tooltip: "adjustRoads.bundle.priorityYield.tooltip" },
  { name: "adjustRoads.bundle.priorityStop", tooltip: "adjustRoads.bundle.priorityStop.tooltip" },
  { name: "adjustRoads.bundle.highPriority", tooltip: "adjustRoads.bundle.highPriority.tooltip" },
  { name: "adjustRoads.bundle.roundabout", tooltip: "adjustRoads.bundle.roundabout.tooltip" },
  { name: "adjustRoads.bundle.ringSpeed", tooltip: "adjustRoads.bundle.ringSpeed.tooltip" },
  { name: "adjustRoads.bundle.clear", tooltip: "adjustRoads.bundle.clear.tooltip" },
  { name: "adjustRoads.bundle.clearLights", tooltip: "adjustRoads.bundle.clearLights.tooltip" },
];

// Text of a skip reason (SkipReason in C#, camelCase) and of a part left out (a tool key).
const SKIP_REASONS: Record<string, StringKey> = {
  lights: "adjustRoads.skip.lights",
  levelCrossing: "adjustRoads.skip.levelCrossing",
  roundabout: "adjustRoads.skip.roundabout",
  notEligible: "adjustRoads.skip.notEligible",
  oneWay: "adjustRoads.skip.oneWay",
  notDivided: "adjustRoads.skip.notDivided",
  routeTurns: "adjustRoads.skip.routeTurns",
  connectors: "adjustRoads.skip.connectors",
  noLaneLeft: "adjustRoads.skip.noLaneLeft",
  laneCounts: "adjustRoads.skip.laneCounts",
  oneLane: "adjustRoads.skip.oneLane",
  programKept: "adjustRoads.skip.programKept",
};
const PART_NAMES: Record<string, StringKey> = {
  prioritySigns: "toolbar.tool.prioritySigns.name",
  junctionRestrictions: "toolbar.tool.junctionRestrictions.name",
  laneArrows: "toolbar.tool.laneArrows.name",
  laneConnectors: "toolbar.tool.laneConnectors.name",
  speedLimits: "toolbar.tool.speedLimits.name",
  parkingRestrictions: "toolbar.tool.parkingRestrictions.name",
  vehicleRestrictions: "toolbar.tool.vehicleRestrictions.name",
  timedTrafficLights: "toolbar.tool.timedTrafficLights.name",
};

const bundleName = (t: Translate, vm: AdjustRoadsVM, bundle: number) =>
  bundle === BUNDLE_RING_SPEED
    ? t(BUNDLES[bundle].name, { n: vm.ringSpeed, unit: t(vm.ringSpeedMph ? "adjustRoads.unit.mph" : "adjustRoads.unit.kmh") })
    : t(BUNDLES[bundle].name);

// A bundle that can be applied and removed: lit while every rule it writes is there.
const BundleButton = ({ vm, bundle, t }: { vm: AdjustRoadsVM; bundle: number; t: Translate }) => {
  const state = vm.bundles[bundle];
  const offered = !!state && state.offered;
  const on = offered && state.on;
  const tooltip = !offered
    ? t("adjustRoads.nothing")
    : `${t(BUNDLES[bundle].tooltip)} ${t(on ? "adjustRoads.press.remove" : "adjustRoads.press.apply")}`;
  return (
    <Tooltip content={tooltip}>
      <ArBtn $on={on} $disabled={!offered} onClick={() => offered && cmdAdjustRoadsRun(bundle, on)}>
        {on ? t("adjustRoads.remove", { name: bundleName(t, vm, bundle) }) : bundleName(t, vm, bundle)}
      </ArBtn>
    </Tooltip>
  );
};

// A one-way action that needs a second press to confirm.
const ClearButton = ({ vm, bundle, t, confirm }: { vm: AdjustRoadsVM; bundle: number; t: Translate; confirm: KeyedConfirm<number> }) => {
  const state = vm.bundles[bundle];
  const offered = !!state && state.offered;
  const armed = confirm.armed === bundle;
  return (
    <Tooltip content={!offered ? t("adjustRoads.nothingToClear") : armed ? t("adjustRoads.confirm") : t(BUNDLES[bundle].tooltip)}>
      <ArBtn
        $armed={armed}
        $disabled={!offered}
        onClick={() => offered && confirm.press(bundle, () => cmdAdjustRoadsRun(bundle, false))}
      >
        {t(BUNDLES[bundle].name)}
      </ArBtn>
    </Tooltip>
  );
};

const Report = ({ vm, t }: { vm: AdjustRoadsVM; t: Translate }) => {
  const report = vm.report;
  if (report.serial === 0) return null;
  const name = bundleName(t, vm, report.bundle);
  const head =
    report.bundle === BUNDLE_CLEAR || report.bundle === BUNDLE_CLEAR_LIGHTS
      ? t("adjustRoads.report.cleared", { name, j: report.junctions, r: report.roads })
      : t(report.removed ? "adjustRoads.report.removed" : "adjustRoads.report.applied", { name, j: report.junctions, r: report.roads });
  return (
    <ArReport>
      <ArReportLine>{head}</ArReportLine>
      {report.skipped.map((skip) => (
        <ArReportLine key={skip.reason} $muted>
          {t("adjustRoads.report.skipped", {
            n: skip.count,
            reason: SKIP_REASONS[skip.reason] ? t(SKIP_REASONS[skip.reason]) : skip.reason,
          })}
        </ArReportLine>
      ))}
      {report.off.length > 0 && (
        <ArReportLine $muted>
          {t("adjustRoads.report.off", {
            parts: report.off.map((key) => (PART_NAMES[key] ? t(PART_NAMES[key]) : key)).join(", "),
          })}
        </ArReportLine>
      )}
    </ArReport>
  );
};

const RouteBody = ({ vm, t }: { vm: AdjustRoadsVM; t: Translate }) => {
  const confirm = useKeyedConfirm<number>();
  const name = vm.name || t("adjustRoads.unnamed");
  return (
    <>
      <ArName>{vm.streets > 1 ? t("adjustRoads.name.more", { name, n: vm.streets - 1 }) : name}</ArName>
      <ArNote>
        {t(vm.closed ? "adjustRoads.summary.ring" : "adjustRoads.summary", { m: vm.lengthM, r: vm.roads, j: vm.junctions })}
      </ArNote>

      <ArSection>{t("adjustRoads.section.priority")}</ArSection>
      <ArRow>
        <BundleButton vm={vm} bundle={BUNDLE_PRIORITY_YIELD} t={t} />
        <BundleButton vm={vm} bundle={BUNDLE_PRIORITY_STOP} t={t} />
      </ArRow>
      <ArRow>
        <BundleButton vm={vm} bundle={BUNDLE_HIGH_PRIORITY} t={t} />
      </ArRow>

      <ArSection>{t("adjustRoads.section.roundabout")}</ArSection>
      {vm.ring ? (
        <ArRow>
          <BundleButton vm={vm} bundle={BUNDLE_ROUNDABOUT} t={t} />
          {vm.ringSpeed > 0 && <BundleButton vm={vm} bundle={BUNDLE_RING_SPEED} t={t} />}
        </ArRow>
      ) : (
        <ArNote>{t("adjustRoads.roundabout.notRing")}</ArNote>
      )}

      <ArSection>{t("adjustRoads.section.clear")}</ArSection>
      <ArRow>
        <ClearButton vm={vm} bundle={BUNDLE_CLEAR} t={t} confirm={confirm} />
        <ClearButton vm={vm} bundle={BUNDLE_CLEAR_LIGHTS} t={t} confirm={confirm} />
      </ArRow>

      <ArNote>{t("adjustRoads.removeNote")}</ArNote>
      <Report vm={vm} t={t} />
    </>
  );
};

// The Adjust Roads panel: shown while that tool is active, whether or not the tool box is
// open. The route and every state live in C# (AdjustRoadsToolSystem); each button is a
// trigger.
export const AdjustRoadsPanel = () => {
  const t = useT();
  const vm = useAdjustRoads();
  const saved = useAdjustRoadsLayout();
  const [live, setLive] = useState<{ x: number; y: number } | null>(null);
  const [drag, setDrag] = useState<{ startX: number; startY: number; x: number; y: number } | null>(null);
  const pos = live ?? (saved.x >= 0 && saved.y >= 0 ? { x: saved.x, y: saved.y } : DEFAULT_POS);

  useEffect(() => {
    if (!drag) return;
    let last: { x: number; y: number } | null = null;
    const onMove = (e: MouseEvent) => {
      e.preventDefault();
      last = {
        x: clamp(drag.x + e.clientX - drag.startX, 0, window.innerWidth - KEEP_ON_SCREEN),
        y: clamp(drag.y + e.clientY - drag.startY, 0, window.innerHeight - KEEP_ON_SCREEN),
      };
      setLive(last);
    };
    const onUp = (e: MouseEvent) => {
      e.preventDefault();
      setDrag(null);
      if (last) cmdSetAdjustRoadsLayout(last.x, last.y);
    };
    document.addEventListener("mousemove", onMove);
    document.addEventListener("mouseup", onUp);
    return () => {
      document.removeEventListener("mousemove", onMove);
      document.removeEventListener("mouseup", onUp);
    };
  }, [drag]);

  if (!vm.active) return null;

  const startDrag = (e: ReactMouseEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.stopPropagation();
    setDrag({ startX: e.clientX, startY: e.clientY, x: pos.x, y: pos.y });
  };

  const style: CSSProperties = {
    left: clamp(pos.x, 0, window.innerWidth - KEEP_ON_SCREEN),
    top: clamp(pos.y, 0, window.innerHeight - KEEP_ON_SCREEN),
    minWidth: 0,
    minHeight: 0,
  };

  return createPortal(
    <TooltipProvider>
      <Box style={style}>
        <BoxHeader onMouseDown={startDrag}>
          <BoxTitle>{t("adjustRoads.title")}</BoxTitle>
        </BoxHeader>
        <ArBody>{vm.hasRoute ? <RouteBody vm={vm} t={t} /> : <ArNote>{t("adjustRoads.select")}</ArNote>}</ArBody>
      </Box>
    </TooltipProvider>,
    document.body,
  );
};
