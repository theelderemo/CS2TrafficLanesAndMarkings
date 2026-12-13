// Styled components for the Adjust Roads panel. The cohtml constraints listed at the top of
// panel.styles.ts apply here too: no `gap`, no calc(), var() only in longhands.

import { styled } from "../styles/styled";
import { tokens as T } from "../styles/tokens";

export const ArBody = styled.div`
  display: flex;
  flex-direction: column;
  width: 340rem;
  max-height: 600rem;
  overflow-x: hidden;
  overflow-y: auto;
  padding: ${T.space2} ${T.space3} ${T.space3} ${T.space3};
`;

export const ArName = styled.div`
  margin-bottom: 2rem;
  font-size: ${T.fontSizeMd};
  font-weight: ${T.fontWeightBold};
  color: ${T.colorTextPrimary};
`;

export const ArNote = styled.div`
  margin-bottom: ${T.space2};
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${T.colorTextMuted};
`;

export const ArSection = styled.div`
  margin: ${T.space2} 0 ${T.space1} 0;
  font-size: ${T.fontSizeSm};
  font-weight: ${T.fontWeightBold};
  color: ${T.colorTextMuted};
  text-transform: uppercase;
`;

export const ArRow = styled.div`
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  align-items: center;
  margin-bottom: ${T.space1};
`;

// A bundle button: filled while the bundle is on (a press removes it), red rim while a
// destructive press waits for its confirmation.
export const ArBtn = styled.button<{ $on?: boolean; $armed?: boolean; $disabled?: boolean }>`
  height: 26rem;
  margin: 2rem;
  padding: 0 ${T.space2};
  display: flex;
  align-items: center;
  justify-content: center;
  // background-color (longhand): the active fill is a var()-based token.
  background-color: ${(p) => (p.$armed ? T.colorDangerSoft : p.$on ? T.colorAccent : T.colorBtnBg)};
  color: ${(p) => (p.$on && !p.$armed ? T.colorTextOnAccent : T.colorTextPrimary)};
  border: 1rem solid ${(p) => (p.$armed ? T.colorDanger : p.$on ? T.colorAccentSoft : "transparent")};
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

export const ArReport = styled.div`
  margin-top: ${T.space2};
  padding: ${T.space1} ${T.space2};
  background: ${T.colorRowBg};
  border-left: 3rem solid ${T.colorSuccess};
  border-radius: ${T.radiusMd};
`;

export const ArReportLine = styled.div<{ $muted?: boolean }>`
  font-size: ${T.fontSizeSm};
  line-height: ${T.lineHeightBase};
  color: ${(p) => (p.$muted ? T.colorTextMuted : T.colorTextPrimary)};
`;
