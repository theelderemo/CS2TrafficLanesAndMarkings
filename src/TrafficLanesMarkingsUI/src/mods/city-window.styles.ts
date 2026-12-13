// Styled components for the city window (Policies, Features, Maintenance). The cohtml
// constraints listed at the top of panel.styles.ts apply here too: no `gap`, no calc(),
// var() only in longhands.

import { styled } from "../styles/styled";
import { tokens as T } from "../styles/tokens";

export const TabRow = styled.div`
  display: flex;
  flex-direction: row;
  flex-shrink: 0;
  padding: ${T.space1} ${T.space2} 0 ${T.space2};
  border-bottom: 1rem solid ${T.colorBorderSoft};
`;

// The open tab gets an accent fill, as the game marks selected toggles.
export const TabBtn = styled.button<{ $active?: boolean }>`
  height: 26rem;
  margin: 0 ${T.space1} ${T.space1} 0;
  padding: 0 ${T.space3};
  display: flex;
  align-items: center;
  justify-content: center;
  // background-color (longhand): the active fill is a var()-based token.
  background-color: ${(p) => (p.$active ? T.colorAccent : T.colorBtnBg)};
  color: ${(p) => (p.$active ? T.colorTextOnAccent : T.colorTextPrimary)};
  border: 1rem solid transparent;
  border-radius: ${T.radiusMd};
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightMedium};
  white-space: nowrap;
  cursor: pointer;
  pointer-events: auto;
  transition: background-color ${T.transitionFast};

  &:hover {
    background-color: ${(p) => (p.$active ? "var(--accentColorNormal-hover)" : T.colorBtnBgHover)};
  }
`;

// A fixed width keeps the text columns steady from tab to tab; a long tab scrolls.
export const WindowBody = styled.div`
  width: 380rem;
  max-height: 520rem;
  overflow-x: hidden;
  overflow-y: auto;
  padding: ${T.space2} ${T.space3} ${T.space3} ${T.space3};
`;

export const GroupTitle = styled.div`
  margin: ${T.space2} 0 ${T.space1} 0;
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightBold};
  color: ${T.colorTextMuted};
  text-transform: uppercase;
`;

export const Note = styled.div`
  margin-bottom: ${T.space2};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${T.colorTextMuted};
`;

// A file path, one element per folder so that it wraps at the separators: a path has no
// spaces to break at, and word-break is not something cohtml is known to honour.
export const PathWrap = styled.div`
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  margin-bottom: ${T.space2};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${T.colorTextDim};
`;

// Text on the left, its control on the right.
export const Row = styled.div`
  display: flex;
  flex-direction: row;
  align-items: center;
  margin-bottom: ${T.space1};
  padding: ${T.space1} ${T.space2};
  background: ${T.colorRowBg};
  border-radius: ${T.radiusMd};
`;

export const RowText = styled.div`
  flex: 1;
  min-width: 0;
  margin-right: ${T.space2};
`;

export const RowLabel = styled.div`
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightMedium};
  color: ${T.colorTextPrimary};
`;

export const RowDescription = styled.div`
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${T.colorTextMuted};
`;

export const RowControl = styled.div`
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  align-items: center;
  justify-content: flex-end;
  flex-shrink: 0;
  max-width: 190rem;
`;

// On / off. Also the options of a choice and the two ends of a number stepper.
export const ValueBtn = styled.button<{ $active?: boolean; $disabled?: boolean }>`
  min-width: 44rem;
  height: 24rem;
  margin: 2rem;
  padding: 0 ${T.space2};
  display: flex;
  align-items: center;
  justify-content: center;
  // background-color (longhand): the active fill is a var()-based token.
  background-color: ${(p) => (p.$active ? T.colorAccent : T.colorBtnBg)};
  color: ${(p) => (p.$active ? T.colorTextOnAccent : T.colorTextPrimary)};
  border: 1rem solid ${(p) => (p.$active ? T.colorAccentSoft : "transparent")};
  border-radius: ${T.radiusMd};
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightMedium};
  white-space: nowrap;
  opacity: ${(p) => (p.$disabled ? 0.45 : 1)};
  cursor: ${(p) => (p.$disabled ? "default" : "pointer")};
  pointer-events: auto;
  transition: background-color ${T.transitionFast}, border-color ${T.transitionFast};

  &:hover {
    border-color: ${(p) => (p.$disabled ? "transparent" : T.colorBorderMid)};
  }
`;

export const NumberValue = styled.div`
  min-width: 40rem;
  text-align: center;
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightMedium};
  color: ${T.colorTextPrimary};
`;

// A maintenance action: its button above its description.
export const Action = styled.div`
  margin-bottom: ${T.space2};
  padding: ${T.space2};
  background: ${T.colorRowBg};
  border-radius: ${T.radiusMd};
`;

// Armed (pressed once, waiting for the second press) turns the button red.
export const ActionBtn = styled.button<{ $armed?: boolean; $disabled?: boolean }>`
  height: 28rem;
  margin-bottom: ${T.space1};
  padding: 0 ${T.space3};
  display: flex;
  align-items: center;
  justify-content: center;
  background: ${(p) => (p.$armed ? T.colorDangerSoft : T.colorBtnBg)};
  color: ${T.colorTextPrimary};
  border: 1rem solid ${(p) => (p.$armed ? T.colorDanger : "transparent")};
  border-radius: ${T.radiusMd};
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightMedium};
  white-space: nowrap;
  opacity: ${(p) => (p.$disabled ? 0.45 : 1)};
  cursor: ${(p) => (p.$disabled ? "default" : "pointer")};
  pointer-events: auto;
  transition: background ${T.transitionFast}, border-color ${T.transitionFast};

  &:hover {
    border-color: ${(p) => (p.$disabled ? "transparent" : p.$armed ? T.colorDanger : T.colorBorderMid)};
  }
`;

// What the last action did.
export const Result = styled.div<{ $ok?: boolean }>`
  margin-bottom: ${T.space2};
  padding: ${T.space1} ${T.space2};
  border: 1rem solid ${T.colorBorderSoft};
  border-radius: ${T.radiusMd};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${(p) => (p.$ok ? T.colorSuccess : T.colorWarning)};
`;
