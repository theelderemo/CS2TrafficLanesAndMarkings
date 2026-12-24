import { IconBase, IconProps } from "./Icon";

// Padlock, closed: the tool box is locked in place.
export const Lock = (props: IconProps) => (
  <IconBase {...props}>
    <rect x="3" y="7" width="10" height="7" rx="1.5" />
    <path d="M5.5 7 V5 a2.5 2.5 0 0 1 5 0 V7" />
  </IconBase>
);

// Padlock with the shackle open: the tool box can be moved and resized.
export const Unlock = (props: IconProps) => (
  <IconBase {...props}>
    <rect x="3" y="7" width="10" height="7" rx="1.5" />
    <path d="M5.5 7 V5 a2.5 2.5 0 0 1 5 0" />
  </IconBase>
);
