// Styled components for the Speed Limits window. The cohtml constraints listed at the top of
// panel.styles.ts apply here too: no `gap`, no calc(), var() only in longhands.

import { styled } from "../styles/styled";
import { tokens as T } from "../styles/tokens";

export const PaletteBody = styled.div`
  display: flex;
  flex-direction: column;
  padding: ${T.space1} ${T.space2} ${T.space2} ${T.space2};
`;

export const PaletteRow = styled.div`
  display: flex;
  flex-direction: row;
  align-items: center;
  margin-bottom: ${T.space1};
`;

// Pushes what follows to the right end of a row.
export const RowSpacer = styled.div`
  flex: 1;
  min-width: ${T.space3};
`;

// Text button for the modes, the unit and the two picks that are not a number.
export const TextBtn = styled.button<{ $active?: boolean }>`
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
  cursor: pointer;
  pointer-events: auto;
  transition: background-color ${T.transitionFast}, border-color ${T.transitionFast};

  &:hover {
    background-color: ${(p) => (p.$active ? "var(--accentColorNormal-hover)" : T.colorBtnBgHover)};
    border-color: ${T.colorBorderMid};
  }
`;

// The speeds wrap into rows; the width keeps seven round signs on a row.
export const SpeedGrid = styled.div`
  display: flex;
  flex-direction: row;
  flex-wrap: wrap;
  width: 280rem;
`;

// One speed, drawn as the sign it stands for: round with a red rim in a European city,
// upright in a North American one ($mph, kept for its name: the look follows the city's
// signs, not the unit). The picked one is ringed and a little larger.
export const SpeedBtn = styled.button<{ $active?: boolean; $mph?: boolean }>`
  width: ${(p) => (p.$mph ? "30rem" : "34rem")};
  height: 34rem;
  margin: 3rem ${(p) => (p.$mph ? "5rem" : "3rem")};
  padding: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  background: #ffffff;
  color: #15191f;
  border: 3rem solid #d92b2b;
  border-radius: ${(p) => (p.$mph ? "5rem" : "17rem")};
  font-size: ${T.fontSizeLg};
  font-weight: ${T.fontWeightBold};
  cursor: pointer;
  pointer-events: auto;
  opacity: ${(p) => (p.$active ? 1 : 0.78)};
  transform: scale(${(p) => (p.$active ? 1.14 : 1)});
  box-shadow: ${(p) => (p.$active ? "0 0 0 3rem #9ee2fc" : "none")};
  transition: opacity ${T.transitionFast}, transform ${T.transitionFast};

  &:hover {
    opacity: 1;
  }
`;
