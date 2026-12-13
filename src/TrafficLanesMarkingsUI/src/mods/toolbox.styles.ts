// Styled components for the tool box, the floating window that holds one button per TLM
// tool. The cohtml constraints listed at the top of panel.styles.ts apply here too: no
// `gap`, no calc(), var() only in longhands.

import { styled } from "../styles/styled";
import { tokens as T } from "../styles/tokens";

// Portalled to document.body and positioned with `position: fixed`, like the panel's
// popovers. left / top here are the default spot, below the game's top-left button row;
// once the player has dragged the box, an inline style overrides them (and width / height
// after a resize). The minimum size keeps one tool button visible.
export const Box = styled.div`
  position: fixed;
  left: 10rem;
  top: 110rem;
  min-width: 96rem;
  min-height: 92rem;
  display: flex;
  flex-direction: column;
  background: ${T.colorPanelBg};
  backdrop-filter: ${T.backdropBlur};
  color: ${T.colorTextPrimary};
  border: 1rem solid ${T.colorBorderSoft};
  border-radius: ${T.radiusLg};
  font-size: ${T.fontSizeMd};
  line-height: ${T.lineHeightBase};
  pointer-events: auto;
  box-shadow: ${T.shadowMd};
  overflow: hidden;
  // Below the dropdown menus and tooltips (999999 and up), above the game HUD.
  z-index: 999990;
`;

// Title bar and drag handle.
export const BoxHeader = styled.div`
  display: flex;
  align-items: center;
  flex-shrink: 0;
  padding: ${T.space1} ${T.space1} ${T.space1} ${T.space2};
  border-bottom: 1rem solid ${T.colorBorderSoft};
  cursor: move;
  pointer-events: auto;
`;

export const BoxTitle = styled.div`
  flex: 1;
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightBold};
  color: ${T.colorTextMuted};
  white-space: nowrap;
  overflow: hidden;
`;

// Tool buttons flow left to right and wrap, so the box can be sized into a row, a column or
// a grid. The bottom padding leaves room for the resize grip.
export const BoxBody = styled.div`
  flex: 1;
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  align-content: flex-start;
  padding: ${T.space1} ${T.space1} ${T.space3} ${T.space1};
`;

// The active tool gets an accent fill, as the game marks selected toggles.
export const ToolBtn = styled.button<{ $active?: boolean }>`
  width: 40rem;
  height: 40rem;
  margin: 2rem;
  padding: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  // background-color (longhand): the active fill is a var()-based token.
  background-color: ${(p) => (p.$active ? T.colorAccent : T.colorBtnBg)};
  border: 1rem solid ${(p) => (p.$active ? T.colorAccentSoft : "transparent")};
  border-radius: ${T.radiusMd};
  cursor: pointer;
  pointer-events: auto;
  transition: background-color ${T.transitionFast}, border-color ${T.transitionFast};

  &:hover {
    background-color: ${(p) => (p.$active ? "var(--accentColorNormal-hover)" : T.colorBtnBgHover)};
    border-color: ${T.colorBorderMid};
  }
`;

export const ToolIcon = styled.img`
  width: 26rem;
  height: 26rem;
  pointer-events: none;
`;

// The "?" in the title bar that shows or hides the hints panel. Same footprint as the close
// button next to it; lit while the hints are shown.
export const HintsToggle = styled.button<{ $active?: boolean }>`
  width: 22rem;
  height: 22rem;
  margin-right: 2rem;
  padding: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  background: transparent;
  color: ${(p) => (p.$active ? T.colorTextPrimary : T.colorTextDim)};
  border: 1rem solid transparent;
  border-radius: ${T.radiusSm};
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightBold};
  cursor: pointer;
  pointer-events: auto;
  transition: background ${T.transitionFast}, color ${T.transitionFast}, border-color ${T.transitionFast};

  &:hover {
    background: ${T.colorRowBgHover};
    border-color: ${T.colorBorderMid};
    color: ${T.colorTextPrimary};
  }
`;

// Hints panel under the tool buttons: the active tool's name, what the mouse and keys do in
// its current step, and a short message when a click was refused. The max-width keeps a
// long line from stretching a box that was never resized; the bottom padding leaves room
// for the resize grip.
export const Hints = styled.div`
  flex-shrink: 0;
  max-width: 250rem;
  padding: ${T.space1} ${T.space2} ${T.space3} ${T.space2};
  border-top: 1rem solid ${T.colorBorderSoft};
`;

export const HintTitle = styled.div`
  margin-bottom: 2rem;
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightBold};
  color: ${T.colorTextPrimary};
`;

export const HintLine = styled.div`
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${T.colorTextMuted};
`;

export const HintMessage = styled.div`
  margin-top: ${T.space1};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  font-weight: ${T.fontWeightMedium};
  color: ${T.colorWarning};
`;

// Bottom-right corner; drag to resize. Drawn as two edges of a square.
export const ResizeGrip = styled.div`
  position: absolute;
  right: 2rem;
  bottom: 2rem;
  width: 10rem;
  height: 10rem;
  border-right: 2rem solid ${T.colorBorderStrong};
  border-bottom: 2rem solid ${T.colorBorderStrong};
  border-bottom-right-radius: ${T.radiusSm};
  cursor: nwse-resize;
  pointer-events: auto;

  &:hover {
    border-right-color: ${T.colorTextPrimary};
    border-bottom-color: ${T.colorTextPrimary};
  }
`;
