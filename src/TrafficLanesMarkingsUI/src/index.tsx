// Entry point: the game imports this .mjs, calls the default-exported `register` and mounts
// the components into the requested slots.
import { ModRegistrar } from "cs2/modding";
import "./index.scss";
import { TLMPanel } from "mods/tlm-panel";
import { Toolbar } from "mods/toolbar";
import { TrafficLightsPanel } from "mods/traffic-lights-panel";
import { AdjustRoadsPanel } from "mods/adjust-roads-panel";
import { startWorldIcons } from "hooks/worldIcons";

const register: ModRegistrar = (moduleRegistry) => {
  // Icons the tools pin to places in the city; drawn outside React (see hooks/worldIcons.ts).
  startWorldIcons();
  moduleRegistry.append("GameTopLeft", Toolbar);
  // The panel decides itself when to render (tool active and a node selected).
  moduleRegistry.append("GameTopRight", TLMPanel);
  // The Timed Traffic Lights window shows itself while that tool is active; it portals
  // to document.body like the Speed Limits window.
  moduleRegistry.append("GameTopLeft", TrafficLightsPanel);
  // The Adjust Roads panel shows itself while that tool is active, the same way.
  moduleRegistry.append("GameTopLeft", AdjustRoadsPanel);
  console.log("TrafficLanesMarkings UI: registered (GameTopLeft toolbar + GameTopRight panel)");
};

export default register;
