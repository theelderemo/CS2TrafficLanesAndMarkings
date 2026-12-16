import {
  ChangeEvent,
  CSSProperties,
  Fragment,
  KeyboardEvent as ReactKeyboardEvent,
  MouseEvent as ReactMouseEvent,
  useEffect,
  useState,
} from "react";
import { createPortal } from "react-dom";
import {
  useTimedLights,
  useTimedLightsLayout,
  cmdTlCreate,
  cmdTlConvert,
  cmdTlSelectStep,
  cmdTlSetFollow,
  cmdTlAddStep,
  cmdTlRemoveStep,
  cmdTlMoveStep,
  cmdTlRenameStep,
  cmdTlSetStepTimes,
  cmdTlSetRunning,
  cmdTlSetTest,
  cmdTlSkip,
  cmdTlSetGroupMode,
  cmdTlLeaveGroup,
  cmdTlCopy,
  cmdTlPaste,
  cmdTlRotate,
  cmdTlRemove,
  cmdSetTimedLightsLayout,
  TimedLightsVM,
  TimedStepVM,
  PHASE_AMBER,
  PHASE_ALL_RED,
  PHASE_STARTING,
  PRESET_EMPTY,
  PRESET_SPLIT,
  PRESET_OPPOSITE,
} from "../hooks/useTrafficLights";
import { useToolHint, TIMED_TRAFFIC_LIGHTS_TOOL_KEY } from "../hooks/useToolbar";
import { useKeyedConfirm } from "../hooks/useConfirm";
import { TooltipProvider, Tooltip } from "../components/Tooltip";
import { useT } from "../i18n";
import { Box, BoxHeader, BoxTitle } from "./toolbox.styles";
import { MESSAGES } from "./toolbar";
import {
  TlBody,
  TlNote,
  TlSection,
  TlRow,
  TlStatus,
  TlMeasure,
  TlConfirm,
  TlMessage,
  TlBtn,
  StepRow,
  StepName,
  StepTime,
  StepLabel,
  StepSpacer,
  SmallBtn,
} from "./traffic-lights-panel.styles";

type Translate = ReturnType<typeof useT>;

// Where the window opens, in UI pixels: right of the tool box's default spot. A drag moves
// it, and the place is saved in the mod settings (GetTimedLightsLayout).
const DEFAULT_POS = { x: 290, y: 110 };
const KEEP_ON_SCREEN = 40;
// Steps a program can have (TrafficLightProgram.kMaxSteps).
const MAX_STEPS = 16;

const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));

const stepTitle = (t: Translate, step: TimedStepVM | undefined, index: number) =>
  step && step.name ? step.name : t("timedLights.step", { n: index + 1 });

// A number field that sends its value when it loses focus or Enter is pressed.
const SecondsInput = ({ value, onCommit }: { value: number; onCommit: (v: number) => void }) => {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = () => {
    if (draft === null) return;
    const parsed = parseInt(draft, 10);
    setDraft(null);
    if (!isNaN(parsed) && parsed !== value) onCommit(parsed);
  };
  return (
    <StepTime
      type="text"
      value={draft ?? String(value)}
      onClick={(e: ReactMouseEvent<HTMLInputElement>) => e.stopPropagation()}
      onChange={(e: ChangeEvent<HTMLInputElement>) => setDraft(e.target.value.replace(/[^0-9]/g, "").slice(0, 3))}
      onBlur={commit}
      onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
        if (e.key === "Enter") commit();
      }}
    />
  );
};

const NameInput = ({ value, placeholder, onCommit }: { value: string; placeholder: string; onCommit: (v: string) => void }) => {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = () => {
    if (draft === null) return;
    const next = draft.trim();
    setDraft(null);
    if (next !== value) onCommit(next);
  };
  return (
    <StepName
      type="text"
      value={draft ?? value}
      placeholder={placeholder}
      onClick={(e: ReactMouseEvent<HTMLInputElement>) => e.stopPropagation()}
      onChange={(e: ChangeEvent<HTMLInputElement>) => setDraft(e.target.value.slice(0, 24))}
      onBlur={commit}
      onKeyDown={(e: ReactKeyboardEvent<HTMLInputElement>) => {
        if (e.key === "Enter") commit();
      }}
    />
  );
};

const Status = ({ vm, t }: { vm: TimedLightsVM; t: Translate }) => {
  const seconds = Math.floor(vm.elapsed);
  let status: string;
  if (vm.currentStep < 0 || vm.phase !== 0) {
    const what =
      vm.phase === PHASE_AMBER ? t("timedLights.phase.amber")
      : vm.phase === PHASE_ALL_RED ? t("timedLights.phase.allRed")
      : vm.phase === PHASE_STARTING ? t("timedLights.phase.starting")
      : "";
    status = t("timedLights.status.changing", { step: stepTitle(t, vm.steps[vm.nextStep], vm.nextStep), what });
  } else {
    status = t("timedLights.status.step", { step: stepTitle(t, vm.steps[vm.currentStep], vm.currentStep), s: seconds });
  }
  const mode = vm.running ? t("timedLights.running") : vm.test ? t("timedLights.testing") : t("timedLights.stopped");
  const step = vm.currentStep >= 0 ? vm.steps[vm.currentStep] : undefined;
  const adaptive = step !== undefined && step.max > step.min;
  return (
    <>
      <TlStatus $running={vm.running || vm.test}>
        {mode} · {status}
      </TlStatus>
      {(vm.running || vm.test) && (
        <TlMeasure $ending={adaptive && vm.wait > vm.flow && vm.elapsed >= (step?.min ?? 0)}>
          {adaptive
            ? t("timedLights.measure", { wait: Math.round(vm.wait), flow: Math.round(vm.flow) })
            : t("timedLights.measure.fixed", { wait: Math.round(vm.wait), flow: Math.round(vm.flow) })}
        </TlMeasure>
      )}
    </>
  );
};

const Steps = ({ vm, t }: { vm: TimedLightsVM; t: Translate }) => {
  const confirm = useKeyedConfirm<number>();
  const shown = vm.phase === 0 && vm.currentStep >= 0 ? vm.currentStep : -1;
  const full = vm.steps.length >= MAX_STEPS;
  return (
    <>
      <TlSection>{t("timedLights.steps")}</TlSection>
      {vm.steps.map((step, index) => (
        <Fragment key={index}>
        <StepRow
          $editing={index === vm.editStep}
          $shown={index === shown && (vm.running || vm.test)}
          onClick={() => cmdTlSelectStep(index)}
        >
          <NameInput
            value={step.name}
            placeholder={t("timedLights.step", { n: index + 1 })}
            onCommit={(name) => cmdTlRenameStep(index, name)}
          />
          <Tooltip content={t("timedLights.min.tooltip")}>
            <StepLabel>{t("timedLights.min")}</StepLabel>
          </Tooltip>
          <SecondsInput value={step.min} onCommit={(v) => cmdTlSetStepTimes(index, v, Math.max(v, step.max))} />
          <Tooltip content={t("timedLights.max.tooltip")}>
            <StepLabel>{t("timedLights.max")}</StepLabel>
          </Tooltip>
          <SecondsInput value={step.max} onCommit={(v) => cmdTlSetStepTimes(index, Math.min(step.min, v), v)} />
          <StepSpacer />
          <Tooltip content={t("timedLights.moveUp")}>
            <SmallBtn
              onClick={(e: ReactMouseEvent<HTMLButtonElement>) => {
                e.stopPropagation();
                // The rows change places: a remove that waits would name another step.
                confirm.disarm();
                cmdTlMoveStep(index, -1);
              }}
            >
              ▲
            </SmallBtn>
          </Tooltip>
          <Tooltip content={t("timedLights.moveDown")}>
            <SmallBtn
              onClick={(e: ReactMouseEvent<HTMLButtonElement>) => {
                e.stopPropagation();
                confirm.disarm();
                cmdTlMoveStep(index, 1);
              }}
            >
              ▼
            </SmallBtn>
          </Tooltip>
          {vm.steps.length > 1 && (
            <Tooltip content={t(confirm.armed === index ? "timedLights.removeStep.confirm" : "timedLights.removeStep")}>
              <SmallBtn
                $armed={confirm.armed === index}
                onClick={(e: ReactMouseEvent<HTMLButtonElement>) => {
                  e.stopPropagation();
                  confirm.press(index, () => cmdTlRemoveStep(index));
                }}
              >
                ×
              </SmallBtn>
            </Tooltip>
          )}
        </StepRow>
        {/* Under its row, so the button stays where the second click will land. */}
        {confirm.armed === index && (
          <TlConfirm>{t("timedLights.removeStep.confirmLine", { step: stepTitle(t, step, index) })}</TlConfirm>
        )}
        </Fragment>
      ))}
      <TlRow>
        <Tooltip content={t("timedLights.addStep.tooltip")}>
          <TlBtn
            $disabled={full}
            onClick={() => {
              if (full) return;
              confirm.disarm();
              cmdTlAddStep(false);
            }}
          >
            {t("timedLights.addStep")}
          </TlBtn>
        </Tooltip>
        <Tooltip content={t("timedLights.addScramble.tooltip")}>
          <TlBtn
            $disabled={full}
            onClick={() => {
              if (full) return;
              confirm.disarm();
              cmdTlAddStep(true);
            }}
          >
            {t("timedLights.addScramble")}
          </TlBtn>
        </Tooltip>
      </TlRow>
      <TlNote>
        {t(vm.follow ? "timedLights.followHint" : "timedLights.editHint", {
          step: stepTitle(t, vm.steps[vm.editStep], vm.editStep),
        })}
      </TlNote>
    </>
  );
};

const Presets = ({ vm, t }: { vm: TimedLightsVM; t: Translate }) => (
  <TlRow>
    <Tooltip content={t("timedLights.preset.opposite.tooltip")}>
      <TlBtn $disabled={vm.inGroup} onClick={() => cmdTlCreate(PRESET_OPPOSITE)}>
        {t("timedLights.preset.opposite")}
      </TlBtn>
    </Tooltip>
    <Tooltip content={t("timedLights.preset.split.tooltip")}>
      <TlBtn $disabled={vm.inGroup} onClick={() => cmdTlCreate(PRESET_SPLIT)}>
        {t("timedLights.preset.split")}
      </TlBtn>
    </Tooltip>
    <Tooltip content={t("timedLights.preset.empty.tooltip")}>
      <TlBtn $disabled={vm.inGroup} onClick={() => cmdTlCreate(PRESET_EMPTY)}>
        {t("timedLights.preset.empty")}
      </TlBtn>
    </Tooltip>
  </TlRow>
);

const Program = ({ vm, t }: { vm: TimedLightsVM; t: Translate }) => {
  return (
    <>
      <Status vm={vm} t={t} />
      <TlRow>
        <TlBtn $active={vm.running} onClick={() => cmdTlSetRunning(!vm.running)}>
          {t(vm.running ? "timedLights.stop" : "timedLights.start")}
        </TlBtn>
        <Tooltip content={t("timedLights.test.tooltip")}>
          <TlBtn $active={vm.test} $disabled={vm.running} onClick={() => !vm.running && cmdTlSetTest(!vm.test)}>
            {t("timedLights.test")}
          </TlBtn>
        </Tooltip>
        <Tooltip content={t("timedLights.skip.tooltip")}>
          <TlBtn $disabled={!vm.running && !vm.test} onClick={() => cmdTlSkip()}>
            {t("timedLights.skip")}
          </TlBtn>
        </Tooltip>
        <Tooltip content={t("timedLights.follow.tooltip")}>
          <TlBtn
            $active={vm.follow}
            $disabled={!vm.running && !vm.test}
            onClick={() => (vm.running || vm.test) && cmdTlSetFollow(!vm.follow)}
          >
            {t("timedLights.follow")}
          </TlBtn>
        </Tooltip>
      </TlRow>
      <Steps vm={vm} t={t} />

      <TlSection>{t("timedLights.group")}</TlSection>
      <TlNote>
        {vm.inGroup ? t("timedLights.group.size", { n: vm.groupSize }) : t("timedLights.group.none")}
      </TlNote>
      <TlRow>
        <Tooltip content={t("timedLights.group.add.tooltip")}>
          <TlBtn $active={vm.groupMode} onClick={() => cmdTlSetGroupMode(!vm.groupMode)}>
            {t("timedLights.group.add")}
          </TlBtn>
        </Tooltip>
        {vm.inGroup && (
          <Tooltip content={t("timedLights.group.leave.tooltip")}>
            <TlBtn onClick={() => cmdTlLeaveGroup()}>{t("timedLights.group.leave")}</TlBtn>
          </Tooltip>
        )}
      </TlRow>

      <TlSection>{t("timedLights.program")}</TlSection>
      <TlRow>
        <Tooltip content={t("timedLights.copy.tooltip")}>
          <TlBtn onClick={() => cmdTlCopy()}>{t("timedLights.copy")}</TlBtn>
        </Tooltip>
        <Tooltip content={t("timedLights.paste.tooltip")}>
          <TlBtn $disabled={!vm.canPaste} onClick={() => vm.canPaste && cmdTlPaste()}>
            {t("timedLights.paste")}
          </TlBtn>
        </Tooltip>
        <Tooltip content={t("timedLights.rotate.tooltip")}>
          <TlBtn onClick={() => cmdTlRotate(-1)}>⟲</TlBtn>
        </Tooltip>
        <Tooltip content={t("timedLights.rotate.tooltip")}>
          <TlBtn onClick={() => cmdTlRotate(1)}>⟳</TlBtn>
        </Tooltip>
        {/* The two presses are counted in C# (TimedTrafficLightToolSystem.RemoveProgram), so
            the reset key and this button share them. */}
        <Tooltip content={t(vm.removeArmed ? "timedLights.remove.confirm" : "timedLights.remove.tooltip")}>
          <TlBtn $armed={vm.removeArmed} onClick={() => cmdTlRemove()}>
            {t("timedLights.remove")}
          </TlBtn>
        </Tooltip>
      </TlRow>
      {vm.removeArmed && <TlConfirm>{t("timedLights.remove.confirmLine")}</TlConfirm>}
      {!vm.inGroup && (
        <>
          <TlNote>{t("timedLights.preset.replace")}</TlNote>
          <Presets vm={vm} t={t} />
        </>
      )}
    </>
  );
};

// The Timed Traffic Lights window: shown while that tool is active, whether or not the
// tool box is open. What it shows lives in C# (TimedTrafficLightToolSystem and the
// junction's program); every button is a trigger.
export const TrafficLightsPanel = () => {
  const t = useT();
  const vm = useTimedLights();
  const hint = useToolHint();
  const saved = useTimedLightsLayout();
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
      if (last) cmdSetTimedLightsLayout(last.x, last.y);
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

  // The tool's message, shown here too: the tool box, which shows it, may be closed.
  const message = hint.tool === TIMED_TRAFFIC_LIGHTS_TOOL_KEY && hint.message ? MESSAGES[hint.message] : undefined;

  let body;
  if (!vm.selected) {
    body = <TlNote>{t("timedLights.select")}</TlNote>;
  } else if (vm.state === "manual") {
    body = (
      <>
        <TlNote>{t("timedLights.manual")}</TlNote>
        <TlRow>
          <TlBtn onClick={() => cmdTlConvert()}>{t("timedLights.convert")}</TlBtn>
        </TlRow>
      </>
    );
  } else if (vm.state === "none") {
    body = (
      <>
        <TlNote>{t("timedLights.none")}</TlNote>
        <Presets vm={vm} t={t} />
        {vm.hasClipboard && (
          <TlRow>
            <Tooltip content={t("timedLights.paste.tooltip")}>
              <TlBtn $disabled={!vm.canPaste} onClick={() => vm.canPaste && cmdTlPaste()}>
                {t("timedLights.paste")}
              </TlBtn>
            </Tooltip>
          </TlRow>
        )}
      </>
    );
  } else {
    body = <Program vm={vm} t={t} />;
  }

  return createPortal(
    <TooltipProvider>
      <Box style={style}>
        <BoxHeader onMouseDown={startDrag}>
          <BoxTitle>{t("timedLights.title")}</BoxTitle>
        </BoxHeader>
        <TlBody>
          {body}
          {message && <TlMessage>{t(message)}</TlMessage>}
        </TlBody>
      </Box>
    </TooltipProvider>,
    document.body,
  );
};
