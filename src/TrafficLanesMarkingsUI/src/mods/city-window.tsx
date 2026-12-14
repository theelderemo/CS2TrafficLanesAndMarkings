import { CSSProperties, MouseEvent as ReactMouseEvent, useEffect, useState } from "react";
import { createPortal } from "react-dom";
import {
  cmdSetCityFeature,
  cmdSetCityPolicy,
  cmdRunCityMaintenance,
  CityWindowVM,
  CityFeatureVM,
  CityPolicyVM,
  CityResultVM,
  MaintenanceAction,
  MAINTENANCE_ACTIONS,
  POLICY_SWITCH,
  POLICY_CHOICE,
} from "../hooks/useToolbar";
import { useKeyedConfirm } from "../hooks/useConfirm";
import { TooltipProvider, Tooltip } from "../components/Tooltip";
import { Cross } from "../components/icons";
import { useT, STRINGS, DEFAULT_LOCALE } from "../i18n";
import type { StringKey } from "../i18n";
import { CloseBtn } from "./panel.styles";
import { Box, BoxHeader, BoxTitle } from "./toolbox.styles";
import {
  TabRow,
  TabBtn,
  WindowBody,
  GroupTitle,
  Note,
  PathWrap,
  Row,
  RowText,
  RowLabel,
  RowDescription,
  RowControl,
  ValueBtn,
  NumberValue,
  Action,
  ActionBtn,
  Result,
} from "./city-window.styles";

// Where the window opens, in UI pixels: right of the tool box's default spot. A drag moves
// it for the rest of the session.
const DEFAULT_POS = { x: 300, y: 140 };
// How much of the window must stay on screen, so the title bar can always be grabbed again.
const KEEP_ON_SCREEN = 40;

const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));

type Translate = (key: StringKey, params?: Record<string, string | number>) => string;

// Policies come from a C# list, so their text keys are built at run time. A key that has no
// entry in strings.ts yet shows the fallback, so a new policy is visible before it is named.
const isKey = (key: string): key is StringKey => key in STRINGS[DEFAULT_LOCALE];
const dynamic = (t: Translate, key: string, fallback: string) => (isKey(key) ? t(key) : fallback);

type Tab = "policies" | "features" | "maintenance";
const TABS: { id: Tab; label: StringKey }[] = [
  { id: "policies", label: "city.tab.policies" },
  { id: "features", label: "city.tab.features" },
  { id: "maintenance", label: "city.tab.maintenance" },
];

const PolicyControl = ({ policy, t }: { policy: CityPolicyVM; t: Translate }) => {
  if (policy.kind === POLICY_SWITCH) {
    const on = policy.value !== 0;
    return (
      <ValueBtn $active={on} onClick={() => cmdSetCityPolicy(policy.key, on ? 0 : 1)}>
        {t(on ? "city.on" : "city.off")}
      </ValueBtn>
    );
  }
  if (policy.kind === POLICY_CHOICE) {
    return (
      <>
        {policy.choices.map((name, index) => (
          <ValueBtn key={name} $active={policy.value === index} onClick={() => cmdSetCityPolicy(policy.key, index)}>
            {dynamic(t, `policy.${policy.key}.choice.${name}`, name)}
          </ValueBtn>
        ))}
      </>
    );
  }
  const step = Math.max(1, policy.step);
  const set = (value: number) => cmdSetCityPolicy(policy.key, clamp(value, policy.min, policy.max));
  return (
    <>
      <ValueBtn $disabled={policy.value <= policy.min} onClick={() => set(policy.value - step)}>
        -
      </ValueBtn>
      <NumberValue>{policy.value}</NumberValue>
      <ValueBtn $disabled={policy.value >= policy.max} onClick={() => set(policy.value + step)}>
        +
      </ValueBtn>
    </>
  );
};

// Every registered policy, under its group's heading, in the order C# lists them.
const PoliciesTab = ({ policies, t }: { policies: CityPolicyVM[]; t: Translate }) => {
  if (policies.length === 0) return <Note>{t("city.policies.none")}</Note>;
  const groups: number[] = [];
  for (const policy of policies) {
    if (!groups.includes(policy.group)) groups.push(policy.group);
  }
  return (
    <>
      <Note>{t("city.policies.intro")}</Note>
      {groups.map((group) => (
        <div key={group}>
          <GroupTitle>{dynamic(t, `policy.group.${group}`, String(group))}</GroupTitle>
          {policies
            .filter((policy) => policy.group === group)
            .map((policy) => (
              <Row key={policy.key}>
                <RowText>
                  <RowLabel>{dynamic(t, `policy.${policy.key}.label`, policy.key)}</RowLabel>
                  <RowDescription>{dynamic(t, `policy.${policy.key}.description`, "")}</RowDescription>
                </RowText>
                <RowControl>
                  <PolicyControl policy={policy} t={t} />
                </RowControl>
              </Row>
            ))}
        </div>
      ))}
    </>
  );
};

const FeaturesTab = ({ features, t }: { features: CityFeatureVM[]; t: Translate }) => (
  <>
    <Note>{t("city.features.intro")}</Note>
    {features.map((feature) => (
      <Row key={feature.key}>
        <RowText>
          <RowLabel>{dynamic(t, `toolbar.tool.${feature.key}.name`, feature.key)}</RowLabel>
          <RowDescription>
            {feature.locked ? t("city.features.locked") : dynamic(t, `city.feature.${feature.key}.note`, "")}
          </RowDescription>
        </RowText>
        <RowControl>
          <ValueBtn
            $active={feature.on && !feature.locked}
            $disabled={feature.locked}
            onClick={() => {
              if (!feature.locked) cmdSetCityFeature(feature.key, !feature.on);
            }}
          >
            {t(feature.on ? "city.on" : "city.off")}
          </ValueBtn>
        </RowControl>
      </Row>
    ))}
  </>
);

// A path, cut after each separator so that it can wrap (see PathWrap).
const FilePath = ({ path }: { path: string }) => (
  <PathWrap>
    {(path.match(/[^\\/]*[\\/]?/g) ?? []).filter((part) => part.length > 0).map((part, index) => (
      <span key={index}>{part}</span>
    ))}
  </PathWrap>
);

const ACTION_TEXT: Record<MaintenanceAction, { label: StringKey; description: StringKey; result: StringKey }> = {
  clearTraffic: {
    label: "city.action.clearTraffic",
    description: "city.action.clearTraffic.description",
    result: "city.result.clearTraffic",
  },
  removeParked: {
    label: "city.action.removeParked",
    description: "city.action.removeParked.description",
    result: "city.result.removeParked",
  },
  resetRules: {
    label: "city.action.resetRules",
    description: "city.action.resetRules.description",
    result: "city.result.resetRules",
  },
  resetMarkings: {
    label: "city.action.resetMarkings",
    description: "city.action.resetMarkings.description",
    result: "city.result.resetMarkings",
  },
  export: {
    label: "city.action.export",
    description: "city.action.export.description",
    result: "city.result.export",
  },
  import: {
    label: "city.action.import",
    description: "city.action.import.description",
    result: "city.result.import",
  },
  exportMarkings: {
    label: "city.action.exportMarkings",
    description: "city.action.exportMarkings.description",
    result: "city.result.exportMarkings",
  },
  importMarkings: {
    label: "city.action.importMarkings",
    description: "city.action.importMarkings.description",
    result: "city.result.importMarkings",
  },
};

const ERROR_TEXT: Record<string, StringKey> = {
  noFile: "city.error.noFile",
  io: "city.error.io",
  format: "city.error.format",
  markingsFormat: "city.error.markingsFormat",
};

const isAction = (key: string): key is MaintenanceAction =>
  (MAINTENANCE_ACTIONS as readonly string[]).includes(key);

const ResultLine = ({ result, t }: { result: CityResultVM; t: Translate }) => {
  if (!isAction(result.action)) return null;
  const label = t(ACTION_TEXT[result.action].label);
  if (!result.ok) {
    // For a missing file the detail is the path looked for; otherwise the system's message.
    const missing = result.error === "noFile";
    return (
      <Result $ok={false}>
        {label}: {t(ERROR_TEXT[result.error] ?? "city.error.io", { detail: missing ? "" : result.detail })}
        {missing && <FilePath path={result.detail} />}
      </Result>
    );
  }
  return (
    <Result $ok>
      {label}: {t(ACTION_TEXT[result.action].result, { a: result.a, b: result.b })}
    </Result>
  );
};

// Each action needs two presses: the first arms the button, the second within a few seconds
// runs it. Nothing can be started while another action is still working.
const MaintenanceTab = ({ city, t }: { city: CityWindowVM; t: Translate }) => {
  const confirm = useKeyedConfirm<MaintenanceAction>();
  return (
    <>
      {city.busy ? <Result $ok>{t("city.busy")}</Result> : <ResultLine result={city.result} t={t} />}
      {MAINTENANCE_ACTIONS.map((action) => {
        const armed = confirm.armed === action;
        return (
          <Action key={action}>
            <ActionBtn
              $armed={armed}
              $disabled={city.busy}
              onClick={() => {
                if (!city.busy) confirm.press(action, () => cmdRunCityMaintenance(action));
              }}
            >
              {t(armed ? "city.confirm" : ACTION_TEXT[action].label)}
            </ActionBtn>
            <RowDescription>{t(ACTION_TEXT[action].description)}</RowDescription>
          </Action>
        );
      })}
      <Note>{t("city.file")}</Note>
      <FilePath path={city.filePath} />
      <Note>{t("city.file.markings")}</Note>
      <FilePath path={city.markingsFilePath ?? ""} />
    </>
  );
};

// The city window: settings and actions that belong to the loaded city, not to the game as
// a whole (those are on the options page). Opened from the tool box; dragged by its title
// bar like the Speed Limits window.
export const CityWindow = ({ city, onClose }: { city: CityWindowVM; onClose: () => void }) => {
  const t = useT();
  const [tab, setTab] = useState<Tab>("policies");
  const [pos, setPos] = useState(DEFAULT_POS);
  const [drag, setDrag] = useState<{ startX: number; startY: number; x: number; y: number } | null>(null);

  useEffect(() => {
    if (!drag) return;
    const onMove = (e: MouseEvent) => {
      e.preventDefault();
      setPos({
        x: clamp(drag.x + e.clientX - drag.startX, 0, window.innerWidth - KEEP_ON_SCREEN),
        y: clamp(drag.y + e.clientY - drag.startY, 0, window.innerHeight - KEEP_ON_SCREEN),
      });
    };
    const onUp = (e: MouseEvent) => {
      e.preventDefault();
      setDrag(null);
    };
    document.addEventListener("mousemove", onMove);
    document.addEventListener("mouseup", onUp);
    return () => {
      document.removeEventListener("mousemove", onMove);
      document.removeEventListener("mouseup", onUp);
    };
  }, [drag]);

  const startDrag = (e: ReactMouseEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.stopPropagation();
    setDrag({ startX: e.clientX, startY: e.clientY, x: pos.x, y: pos.y });
  };

  // min-width / min-height 0: the tool box's minimums do not apply to this window.
  const style: CSSProperties = { left: pos.x, top: pos.y, minWidth: 0, minHeight: 0 };

  return createPortal(
    <TooltipProvider>
      <Box style={style}>
        <BoxHeader onMouseDown={startDrag}>
          <BoxTitle>{t("city.title")}</BoxTitle>
          <Tooltip content={t("city.close.tooltip")}>
            {/* Its own mousedown must not start a drag of the window. */}
            <CloseBtn
              onMouseDown={(e: ReactMouseEvent<HTMLButtonElement>) => e.stopPropagation()}
              onClick={onClose}
            >
              <Cross size={10} />
            </CloseBtn>
          </Tooltip>
        </BoxHeader>
        <TabRow>
          {TABS.map((entry) => (
            <TabBtn key={entry.id} $active={tab === entry.id} onClick={() => setTab(entry.id)}>
              {t(entry.label)}
            </TabBtn>
          ))}
        </TabRow>
        <WindowBody>
          {tab === "policies" && <PoliciesTab policies={city.policies} t={t} />}
          {tab === "features" && <FeaturesTab features={city.features} t={t} />}
          {tab === "maintenance" && <MaintenanceTab city={city} t={t} />}
        </WindowBody>
      </Box>
    </TooltipProvider>,
    document.body,
  );
};
