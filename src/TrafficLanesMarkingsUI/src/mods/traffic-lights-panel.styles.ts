// Styled components for the Timed Traffic Lights window. The cohtml constraints listed at
// the top of panel.styles.ts apply here too: no `gap`, no calc(), var() only in longhands.

import { styled } from "../styles/styled";
import { tokens as T } from "../styles/tokens";

export const TlBody = styled.div`
  display: flex;
  flex-direction: column;
  width: 360rem;
  max-height: 560rem;
  overflow-x: hidden;
  overflow-y: auto;
  padding: ${T.space2} ${T.space3} ${T.space3} ${T.space3};
`;

export const TlNote = styled.div`
  margin-bottom: ${T.space2};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${T.colorTextMuted};
`;

export const TlSection = styled.div`
  margin: ${T.space2} 0 ${T.space1} 0;
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightBold};
  color: ${T.colorTextMuted};
  text-transform: uppercase;
`;

export const TlRow = styled.div`
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  align-items: center;
  margin-bottom: ${T.space1};
`;

export const TlStatus = styled.div<{ $running?: boolean }>`
  margin-bottom: ${T.space1};
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightMedium};
  color: ${(p) => (p.$running ? T.colorSuccess : T.colorTextPrimary)};
`;

export const TlMeasure = styled.div<{ $ending?: boolean }>`
  margin-bottom: ${T.space1};
  font-size: ${T.fontSizeSm};
  color: ${(p) => (p.$ending ? T.colorWarning : T.colorTextMuted)};
`;

// Under a remove button that waits for its second click: says what the click will do.
export const TlConfirm = styled.div`
  margin-bottom: ${T.space1};
  padding: 0 ${T.space1};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  font-weight: ${T.fontWeightMedium};
  color: ${T.colorDanger};
`;

// The tool's message (why a click was refused), as in the tool box's hints.
export const TlMessage = styled.div`
  margin-top: ${T.space1};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  font-weight: ${T.fontWeightMedium};
  color: ${T.colorWarning};
`;

export const TlBtn = styled.button<{ $active?: boolean; $armed?: boolean; $disabled?: boolean }>`
  height: 24rem;
  margin: 2rem;
  padding: 0 ${T.space2};
  display: flex;
  align-items: center;
  justify-content: center;
  // background-color (longhand): the active fill is a var()-based token.
  background-color: ${(p) => (p.$armed ? T.colorDangerSoft : p.$active ? T.colorAccent : T.colorBtnBg)};
  color: ${(p) => (p.$active && !p.$armed ? T.colorTextOnAccent : T.colorTextPrimary)};
  border: 1rem solid ${(p) => (p.$armed ? T.colorDanger : p.$active ? T.colorAccentSoft : "transparent")};
  border-radius: ${T.radiusMd};
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightMedium};
  white-space: nowrap;
  opacity: ${(p) => (p.$disabled ? 0.45 : 1)};
  cursor: ${(p) => (p.$disabled ? "default" : "pointer")};
  pointer-events: auto;
  transition: background-color ${T.transitionFast}, border-color ${T.transitionFast};

  &:hover {
    border-color: ${(p) => (p.$disabled ? "transparent" : p.$armed ? T.colorDanger : T.colorBorderMid)};
  }
`;

// One step. The one being edited is filled; the one on show has a green bar on the left.
export const StepRow = styled.div<{ $editing?: boolean; $shown?: boolean }>`
  display: flex;
  flex-direction: row;
  align-items: center;
  margin-bottom: ${T.space1};
  padding: 2rem ${T.space1};
  background: ${(p) => (p.$editing ? T.colorRowBgActive : T.colorRowBg)};
  border-left: 3rem solid ${(p) => (p.$shown ? T.colorSuccess : "transparent")};
  border-radius: ${T.radiusMd};
  cursor: pointer;
  pointer-events: auto;

  &:hover {
    background: ${(p) => (p.$editing ? T.colorRowBgActive : T.colorRowBgHover)};
  }
`;

export const StepName = styled.input`
  width: 110rem;
  height: 22rem;
  margin-right: ${T.space1};
  padding: 0 ${T.space1};
  background: ${T.colorBtnBg};
  color: ${T.colorTextPrimary};
  border: 1rem solid transparent;
  border-radius: ${T.radiusSm};
  font-size: ${T.fontSizeSm};
  pointer-events: auto;
`;

export const StepTime = styled.input`
  width: 34rem;
  height: 22rem;
  margin: 0 2rem;
  padding: 0;
  background: ${T.colorBtnBg};
  color: ${T.colorTextPrimary};
  border: 1rem solid transparent;
  border-radius: ${T.radiusSm};
  font-size: ${T.fontSizeSm};
  text-align: center;
  pointer-events: auto;
`;

export const StepLabel = styled.span`
  margin: 0 2rem;
  font-size: ${T.fontSizeXs};
  color: ${T.colorTextMuted};
`;

export const StepSpacer = styled.div`
  flex: 1;
  min-width: ${T.space1};
`;

export const SmallBtn = styled.button<{ $armed?: boolean }>`
  width: 20rem;
  height: 20rem;
  margin: 0 1rem;
  padding: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  background: ${(p) => (p.$armed ? T.colorDangerSoft : T.colorBtnBg)};
  color: ${T.colorTextPrimary};
  border: 1rem solid ${(p) => (p.$armed ? T.colorDanger : "transparent")};
  border-radius: ${T.radiusSm};
  font-size: ${T.fontSizeSm};
  cursor: pointer;
  pointer-events: auto;

  &:hover {
    border-color: ${(p) => (p.$armed ? T.colorDanger : T.colorBorderMid)};
  }
`;
