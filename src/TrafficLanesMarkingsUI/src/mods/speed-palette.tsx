import { CSSProperties, MouseEvent as ReactMouseEvent, useEffect, useState } from "react";
import { createPortal } from "react-dom";
import {
  useSpeedPalette,
  useSpeedPaletteLayout,
  cmdSetSpeedPick,
  cmdSetSpeedLaneMode,
  cmdSetSpeedTypeMode,
  cmdSetSpeedUnit,
  cmdSetSpeedUnderground,
  cmdSetSpeedPaletteLayout,
  SPEED_PICK_RESET,
  SPEED_PICK_UNLIMITED,
} from "../hooks/useToolbar";
import { TooltipProvider, Tooltip } from "../components/Tooltip";
import { useT } from "../i18n";
import { Box, BoxHeader, BoxTitle } from "./toolbox.styles";
import { PaletteBody, PaletteRow, RowSpacer, TextBtn, SpeedGrid, SpeedBtn } from "./speed-palette.styles";

// Where the window opens, in UI pixels: right of the tool box's default spot. A drag moves
// it, and the place is saved in the mod settings (GetSpeedPaletteLayout).
const DEFAULT_POS = { x: 290, y: 110 };
// How much of the window must stay on screen, so the title bar can always be grabbed again.
const KEEP_ON_SCREEN = 40;

const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));

// The Speed Limits window: shown while that tool is active, whether or not the tool box is
// open. Road, lane or road type mode, km/h or mph, the underground view, and the speed the
// next click on the map applies. What is picked lives in C# (SpeedLimitToolSystem), because
// the tool's keys change it too.
export const SpeedPalette = () => {
  const t = useT();
  const palette = useSpeedPalette();
  const saved = useSpeedPaletteLayout();
  // Position the player set in this session. It wins over the saved one from the moment of
  // the first drag, so the window doesn't jump back while the save round-trips through C#.
  const [live, setLive] = useState<{ x: number; y: number } | null>(null);
  const [drag, setDrag] = useState<{ startX: number; startY: number; x: number; y: number } | null>(null);

  const pos = live ?? (saved.x >= 0 && saved.y >= 0 ? { x: saved.x, y: saved.y } : DEFAULT_POS);

  useEffect(() => {
    if (!drag) return;
    // Last position this drag produced; null until the mouse actually moves.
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
      // A click on the title bar without movement changes nothing and is not saved.
      if (last) cmdSetSpeedPaletteLayout(last.x, last.y);
    };
    document.addEventListener("mousemove", onMove);
    document.addEventListener("mouseup", onUp);
    return () => {
      document.removeEventListener("mousemove", onMove);
      document.removeEventListener("mouseup", onUp);
    };
  }, [drag]);

  if (!palette.active) return null;

  const startDrag = (e: ReactMouseEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.stopPropagation();
    setDrag({ startX: e.clientX, startY: e.clientY, x: pos.x, y: pos.y });
  };

  // min-width / min-height 0: the tool box's minimums do not apply to this window. A saved
  // position is clamped again, in case the resolution or UI scale changed since.
  const style: CSSProperties = {
    left: clamp(pos.x, 0, window.innerWidth - KEEP_ON_SCREEN),
    top: clamp(pos.y, 0, window.innerHeight - KEEP_ON_SCREEN),
    minWidth: 0,
    minHeight: 0,
  };
  const roadMode = !palette.laneMode && !palette.typeMode;

  return createPortal(
    <TooltipProvider>
      <Box style={style}>
        <BoxHeader onMouseDown={startDrag}>
          <BoxTitle>{t("speed.title")}</BoxTitle>
        </BoxHeader>
        <PaletteBody>
          <PaletteRow>
            <Tooltip content={t("speed.mode.road.tooltip")}>
              <TextBtn
                $active={roadMode}
                onClick={() => {
                  cmdSetSpeedTypeMode(false);
                  cmdSetSpeedLaneMode(false);
                }}
              >
                {t("speed.mode.road")}
              </TextBtn>
            </Tooltip>
            <Tooltip content={t("speed.mode.lane.tooltip")}>
              <TextBtn $active={palette.laneMode} onClick={() => cmdSetSpeedLaneMode(true)}>
                {t("speed.mode.lane")}
              </TextBtn>
            </Tooltip>
            <Tooltip content={t("speed.mode.type.tooltip")}>
              <TextBtn $active={palette.typeMode} onClick={() => cmdSetSpeedTypeMode(true)}>
                {t("speed.mode.type")}
              </TextBtn>
            </Tooltip>
            <RowSpacer />
            <Tooltip content={t("speed.unit.tooltip")}>
              <TextBtn $active={!palette.mph} onClick={() => cmdSetSpeedUnit(false)}>
                {t("speed.unit.kmh")}
              </TextBtn>
            </Tooltip>
            <Tooltip content={t("speed.unit.tooltip")}>
              <TextBtn $active={palette.mph} onClick={() => cmdSetSpeedUnit(true)}>
                {t("speed.unit.mph")}
              </TextBtn>
            </Tooltip>
          </PaletteRow>
          <SpeedGrid>
            {palette.values.map((value) => (
              <SpeedBtn
                key={value}
                $mph={palette.naSigns}
                $active={palette.pick === value}
                onClick={() => cmdSetSpeedPick(value)}
              >
                {value}
              </SpeedBtn>
            ))}
          </SpeedGrid>
          <PaletteRow>
            <Tooltip content={t("speed.reset.tooltip")}>
              <TextBtn $active={palette.pick === SPEED_PICK_RESET} onClick={() => cmdSetSpeedPick(SPEED_PICK_RESET)}>
                {t("speed.reset")}
              </TextBtn>
            </Tooltip>
            <Tooltip content={t("speed.unlimited.tooltip")}>
              <TextBtn
                $active={palette.pick === SPEED_PICK_UNLIMITED}
                onClick={() => cmdSetSpeedPick(SPEED_PICK_UNLIMITED)}
              >
                {t("speed.unlimited")}
              </TextBtn>
            </Tooltip>
            <RowSpacer />
            <Tooltip content={t("speed.underground.tooltip")}>
              <TextBtn $active={palette.underground} onClick={() => cmdSetSpeedUnderground(!palette.underground)}>
                {t("speed.underground")}
              </TextBtn>
            </Tooltip>
          </PaletteRow>
        </PaletteBody>
      </Box>
    </TooltipProvider>,
    document.body,
  );
};
