import { bindValue } from "cs2/api";
import { BINDING_GROUP } from "../bindingGroup";
import { UI_OPTIONS_BINDING, DEFAULT_UI_OPTIONS } from "./useToolbar";
import tlOffSrc from "../assets/tl-off.svg";
import tlOnSrc from "../assets/tl-on.svg";
import tlLockedSrc from "../assets/tl-locked.svg";
import crossingDefaultSrc from "../assets/crossing-default.svg";
import crossingNoneSrc from "../assets/crossing-none.svg";
import crossingBannedSrc from "../assets/crossing-banned.svg";
import crossingAddedSrc from "../assets/crossing-added.svg";
import signNoneSrc from "../assets/sign-none.svg";
import signBuiltInYieldSrc from "../assets/sign-builtin-yield.svg";
import signBuiltInStopSrc from "../assets/sign-builtin-stop.svg";
import signPrioritySrc from "../assets/sign-priority.svg";
import signYieldSrc from "../assets/sign-yield.svg";
import signStopSrc from "../assets/sign-stop.svg";
import uturn_defaultSrc from "../assets/uturn-default.svg";
import uturn_noneSrc from "../assets/uturn-none.svg";
import uturn_bannedSrc from "../assets/uturn-banned.svg";
import uturn_addedSrc from "../assets/uturn-added.svg";
import lanechange_offSrc from "../assets/lanechange-off.svg";
import lanechange_onSrc from "../assets/lanechange-on.svg";
import tor_near_offSrc from "../assets/tor-near-off.svg";
import tor_near_onSrc from "../assets/tor-near-on.svg";
import tor_far_offSrc from "../assets/tor-far-off.svg";
import tor_far_onSrc from "../assets/tor-far-on.svg";
import speedDefaultSrc from "../assets/speed-default.svg";
import speedSetSrc from "../assets/speed-set.svg";
import speedUnlimitedSrc from "../assets/speed-unlimited.svg";
import speedDefaultMphSrc from "../assets/speed-default-mph.svg";
import speedSetMphSrc from "../assets/speed-set-mph.svg";
import parkingAllowedSrc from "../assets/parking-allowed.svg";
import parkingBannedSrc from "../assets/parking-banned.svg";
import vehicle_carSrc from "../assets/vehicle-car.svg";
import vehicle_car_bannedSrc from "../assets/vehicle-car-banned.svg";
import vehicle_taxiSrc from "../assets/vehicle-taxi.svg";
import vehicle_taxi_bannedSrc from "../assets/vehicle-taxi-banned.svg";
import vehicle_busSrc from "../assets/vehicle-bus.svg";
import vehicle_bus_bannedSrc from "../assets/vehicle-bus-banned.svg";
import vehicle_truckSrc from "../assets/vehicle-truck.svg";
import vehicle_truck_bannedSrc from "../assets/vehicle-truck-banned.svg";
import vehicle_serviceSrc from "../assets/vehicle-service.svg";
import vehicle_service_bannedSrc from "../assets/vehicle-service-banned.svg";
import vehicle_emergencySrc from "../assets/vehicle-emergency.svg";
import vehicle_emergency_bannedSrc from "../assets/vehicle-emergency-banned.svg";
import vehicle_restrictedSrc from "../assets/vehicle-restricted.svg";
import lanechange_defaultOnSrc from "../assets/lanechange-default-on.svg";
import lanechange_bannedSrc from "../assets/lanechange-banned.svg";
import tor_near_defaultOnSrc from "../assets/tor-near-default-on.svg";
import tor_near_bannedSrc from "../assets/tor-near-banned.svg";
import tor_far_defaultOnSrc from "../assets/tor-far-default-on.svg";
import tor_far_bannedSrc from "../assets/tor-far-banned.svg";
import signYieldNaSrc from "../assets/sign-yield-na.svg";
import signPriorityNaSrc from "../assets/sign-priority-na.svg";
import speedTypeDefaultSrc from "../assets/speed-type-default.svg";
import speedTypeDefaultMphSrc from "../assets/speed-type-default-mph.svg";
import signalLeftRedSrc from "../assets/signal-left-red.svg";
import signalLeftGreenSrc from "../assets/signal-left-green.svg";
import signalAheadRedSrc from "../assets/signal-ahead-red.svg";
import signalAheadGreenSrc from "../assets/signal-ahead-green.svg";
import signalRightRedSrc from "../assets/signal-right-red.svg";
import signalRightGreenSrc from "../assets/signal-right-green.svg";
import signalUTurnRedSrc from "../assets/signal-uturn-red.svg";
import signalUTurnGreenSrc from "../assets/signal-uturn-green.svg";
import signalPedestrianRedSrc from "../assets/signal-pedestrian-red.svg";
import signalPedestrianGreenSrc from "../assets/signal-pedestrian-green.svg";
import signalProgramManualSrc from "../assets/signal-program-manual.svg";
import signalProgramTimedSrc from "../assets/signal-program-timed.svg";
import signalProgramRunningSrc from "../assets/signal-program-running.svg";
import signalAutoSrc from "../assets/signal-auto.svg";

// The world icon layer: icons that TLM tools pin to places in the city (the traffic light
// state of a junction, the crossing on each road entering it). C# projects every icon to the screen and publishes the
// whole list on `GetWorldIcons` whenever it changes, which is every frame while the camera
// moves. Like positionRegistry, this stays outside React: one subscription creates, moves
// and removes plain <img> elements directly, so a camera pan costs no React render.
//
// The icons are only pictures. They take no mouse input, so a click on one lands on the
// map underneath and the active tool handles it; where an icon is meant to be clicked, the
// tool compares the cursor with the icon's place on screen itself and sends highlight.

// Mirrors WorldIconVM (ViewModels.cs).
interface WorldIconVM {
  source: number; // index of the tool in the toolbar
  id: number;     // the tool's own id for the icon
  kind: number;   // WorldIconKind
  highlight: boolean; // the icon under the cursor: drawn larger
  label: string;  // short text over the picture (a speed); empty for none
  x: number;      // CSS px, origin top-left
  y: number;
  scale: number;
}

// WorldIconKind (Systems/Tool/ToolOverlayTypes.cs) to image. A kind with no entry here is
// not drawn, so add the entry together with the C# value.
const ICONS: Record<number, string> = {
  1: tlOffSrc,
  2: tlOnSrc,
  3: tlLockedSrc,
  4: crossingDefaultSrc,
  5: crossingNoneSrc,
  6: crossingBannedSrc,
  7: crossingAddedSrc,
  8: signNoneSrc,
  9: signBuiltInYieldSrc,
  10: signBuiltInStopSrc,
  11: signPrioritySrc,
  12: signYieldSrc,
  13: signStopSrc,
  14: uturn_defaultSrc,
  15: uturn_noneSrc,
  16: uturn_bannedSrc,
  17: uturn_addedSrc,
  18: lanechange_offSrc,
  19: lanechange_onSrc,
  20: tor_near_offSrc,
  21: tor_near_onSrc,
  22: tor_far_offSrc,
  23: tor_far_onSrc,
  24: speedDefaultSrc,
  25: speedSetSrc,
  26: speedUnlimitedSrc,
  27: speedDefaultMphSrc,
  28: speedSetMphSrc,
  29: parkingAllowedSrc,
  30: parkingBannedSrc,
  31: vehicle_carSrc,
  32: vehicle_car_bannedSrc,
  33: vehicle_taxiSrc,
  34: vehicle_taxi_bannedSrc,
  35: vehicle_busSrc,
  36: vehicle_bus_bannedSrc,
  37: vehicle_truckSrc,
  38: vehicle_truck_bannedSrc,
  39: vehicle_serviceSrc,
  40: vehicle_service_bannedSrc,
  41: vehicle_emergencySrc,
  42: vehicle_emergency_bannedSrc,
  43: vehicle_restrictedSrc,
  44: lanechange_defaultOnSrc,
  45: lanechange_bannedSrc,
  46: tor_near_defaultOnSrc,
  47: tor_near_bannedSrc,
  48: tor_far_defaultOnSrc,
  49: tor_far_bannedSrc,
  50: signYieldNaSrc,
  51: signPriorityNaSrc,
  52: speedTypeDefaultSrc,
  53: speedTypeDefaultMphSrc,
  54: signalLeftRedSrc,
  55: signalLeftGreenSrc,
  56: signalAheadRedSrc,
  57: signalAheadGreenSrc,
  58: signalRightRedSrc,
  59: signalRightGreenSrc,
  60: signalUTurnRedSrc,
  61: signalUTurnGreenSrc,
  62: signalPedestrianRedSrc,
  63: signalPedestrianGreenSrc,
  64: signalProgramManualSrc,
  65: signalProgramTimedSrc,
  66: signalProgramRunningSrc,
  67: signalAutoSrc,
};

// Icon size at scale 1, in rem (one game pixel at the player's UI scale). Matches
// WorldIconMetrics.kSizeRem in C#, which tools use to test the cursor against an icon.
const ICON_SIZE_REM = 34;
// How much larger the icon under the cursor is drawn.
const HIGHLIGHT_SCALE = 1.3;

const ICONS_BINDING = bindValue<WorldIconVM[]>(BINDING_GROUP, "GetWorldIcons", []);

let layer: HTMLDivElement | null = null;
// An icon is a box holding the picture and, for the kinds that carry one, a text over it.
type IconEntry = { el: HTMLDivElement; img: HTMLImageElement; text: HTMLDivElement; kind: number; label: string };
const elements = new Map<string, IconEntry>();

// Label size in rem by text length, so three digits still fit the sign face.
const labelSize = (label: string): number => (label.length >= 3 ? 12 : 15);

const ensureLayer = (): HTMLDivElement => {
  if (layer) return layer;
  layer = document.createElement("div");
  const s = layer.style;
  s.position = "fixed";
  s.left = "0";
  s.top = "0";
  s.width = "0";
  s.height = "0";
  s.pointerEvents = "none";
  s.opacity = String(DEFAULT_UI_OPTIONS.overlayOpacity);
  // First child of <body>: the game's own UI root comes later in the document and paints
  // over the icons, so HUD panels cover them instead of the other way round.
  document.body.insertBefore(layer, document.body.firstChild);
  return layer;
};

const sync = (icons: WorldIconVM[] | undefined | null): void => {
  const list = icons ?? [];
  if (list.length === 0 && elements.size === 0) return;
  const root = ensureLayer();
  const seen = new Set<string>();

  for (const icon of list) {
    const src = ICONS[icon.kind];
    if (!src) continue;
    const key = `${icon.source}:${icon.id}`;
    seen.add(key);

    let entry = elements.get(key);
    if (!entry) {
      const el = document.createElement("div");
      el.style.position = "absolute";
      el.style.width = `${ICON_SIZE_REM}rem`;
      el.style.height = `${ICON_SIZE_REM}rem`;
      el.style.pointerEvents = "none";
      const img = document.createElement("img");
      img.style.position = "absolute";
      img.style.left = "0";
      img.style.top = "0";
      img.style.width = "100%";
      img.style.height = "100%";
      img.src = src;
      const text = document.createElement("div");
      text.style.position = "absolute";
      text.style.left = "0";
      text.style.top = "0";
      text.style.width = "100%";
      text.style.height = "100%";
      text.style.display = "flex";
      text.style.alignItems = "center";
      text.style.justifyContent = "center";
      text.style.fontWeight = "600";
      text.style.color = "#15191f";
      el.appendChild(img);
      el.appendChild(text);
      root.appendChild(el);
      entry = { el, img, text, kind: icon.kind, label: "" };
      elements.set(key, entry);
    } else if (entry.kind !== icon.kind) {
      entry.img.src = src;
      entry.kind = icon.kind;
    }
    const label = icon.label ?? "";
    if (entry.label !== label) {
      entry.text.textContent = label;
      entry.text.style.fontSize = `${labelSize(label)}rem`;
      entry.label = label;
    }

    const base = icon.scale > 0 ? icon.scale : 1;
    const scale = icon.highlight ? base * HIGHLIGHT_SCALE : base;
    entry.el.style.left = `${icon.x}px`;
    entry.el.style.top = `${icon.y}px`;
    entry.el.style.transform = `translate(-50%, -50%) scale(${scale})`;
  }

  for (const [key, entry] of elements) {
    if (seen.has(key)) continue;
    root.removeChild(entry.el);
    elements.delete(key);
  }
};

let started = false;

/** Starts drawing world icons. Called once when the mod's UI registers; safe to call again. */
export const startWorldIcons = (): void => {
  if (started) return;
  started = true;
  ICONS_BINDING.subscribe(sync);
  UI_OPTIONS_BINDING.subscribe((options) => {
    const opacity = options?.overlayOpacity ?? DEFAULT_UI_OPTIONS.overlayOpacity;
    ensureLayer().style.opacity = String(opacity);
  });
};
