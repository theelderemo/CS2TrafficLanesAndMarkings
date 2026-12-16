// Tooltips in place of the native `title` attribute, which cohtml renders badly or not at
// all. Adapted from TrafficToolEssentials' tooltip-context.tsx.
//
// TooltipProvider holds the one active tooltip, <Tooltip> wraps a target and calls
// show/hide on mouse enter/leave (and show again when its text changes under the pointer),
// and a single <div> portalled to document.body renders the content outside the panel's
// overflow and transforms.
//
// Each <Tooltip> is the owner of the tooltip it puts up, and only the owner can hide it or
// swap its text. A <Tooltip> also hides its tooltip when it unmounts, because a target that
// is removed under the pointer (a delete button that removes its own row) gets no mouse
// leave.
//
// cohtml notes: the tooltip needs `display: block` (the default is flex, which wraps lines
// badly); measurement after render uses setTimeout(0) rather than requestAnimationFrame; no
// transform, and pointer-events: none so the tooltip never takes clicks. Not known, and not
// relied on: whether cohtml sends a mouse leave to a target that is removed, hidden or moved
// from under a pointer that stays still. The hide on unmount is React's, not cohtml's.

import {
  createContext,
  CSSProperties,
  ReactNode,
  useCallback,
  useContext,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
} from "react";
import { createPortal } from "react-dom";
import { tokens as T } from "../styles/tokens";

const OFFSET = 6;
const EDGE_PADDING = 8;

export type TooltipPosition = "bottom" | "top";

interface TooltipState {
  content: ReactNode;
  left: number;
  top: number;
  visible: boolean;
}

// One per <Tooltip>, for as long as it is mounted. Compared by identity only.
type TooltipOwner = object;

interface TooltipContextValue {
  // keep: the tooltip is already on show for this owner and only its text changed. Ignored
  // when the owner no longer has the tooltip.
  show: (
    owner: TooltipOwner,
    content: ReactNode,
    rect: DOMRect,
    position: TooltipPosition,
    keep?: boolean,
  ) => void;
  // Does nothing unless this owner put up the tooltip that is on show.
  hide: (owner: TooltipOwner) => void;
}

const TooltipContext = createContext<TooltipContextValue | null>(null);

// No-ops without a provider, so a <Tooltip> outside one doesn't crash. One object, so the
// effects that depend on show and hide don't run again on every render.
const noTooltip: TooltipContextValue = { show: () => {}, hide: () => {} };

const useTooltip = (): TooltipContextValue => useContext(TooltipContext) ?? noTooltip;

const tooltipBaseStyle: CSSProperties = {
  position: "fixed",
  display: "block",
  fontSize: "11rem",
  color: T.colorTextPrimary,
  // Solid, no blur: tooltips often sit over the panel itself, where a glass surface smears
  // the controls underneath.
  background: T.colorSurfaceSolid,
  border: `1rem solid ${T.colorBorderMid}`,
  borderRadius: T.radiusSm,
  padding: "5rem 8rem",
  margin: 0,
  textAlign: "left",
  zIndex: 9999999,
  maxWidth: "220rem",
  whiteSpace: "normal",
  wordWrap: "break-word",
  lineHeight: 1.35,
  pointerEvents: "none",
  boxShadow: T.shadowSm,
};

export const TooltipProvider = ({ children }: { children: ReactNode }) => {
  const [state, setState] = useState<TooltipState>({
    content: null,
    left: 0,
    top: 0,
    visible: false,
  });
  const measureRef = useRef<HTMLDivElement>(null);
  // The latest show call that has not been hidden: who made it, and a new object per call
  // so the measure step can tell that it is still the current one.
  const active = useRef<{ owner: TooltipOwner } | null>(null);

  const show = useCallback((
    owner: TooltipOwner,
    content: ReactNode,
    rect: DOMRect,
    position: TooltipPosition,
    keep?: boolean,
  ) => {
    // A text swap is only for the tooltip this owner has up: after another target took
    // over, or after a hide, there is nothing of its own to swap.
    if (keep && active.current?.owner !== owner) return;

    const request = { owner };
    active.current = request;

    // Render invisibly first to measure the box, then position it. With keep, a tooltip
    // that is on show stays where it is with the new text until it is measured again.
    setState((prev) => (keep && prev.visible ? { ...prev, content } : { content, left: 0, top: 0, visible: false }));

    setTimeout(() => {
      // Hidden or replaced since: leave the screen to whoever has it now.
      if (active.current !== request) return;
      if (!measureRef.current) return;
      const ttRect = measureRef.current.getBoundingClientRect();
      const screenW = window.innerWidth;
      const screenH = window.innerHeight;

      // Flip to the other side if the requested one doesn't fit.
      let pos = position;
      const spaceBelow = screenH - rect.bottom - EDGE_PADDING;
      const spaceAbove = rect.top - EDGE_PADDING;
      if (pos === "bottom" && spaceBelow < ttRect.height && spaceAbove > spaceBelow) {
        pos = "top";
      } else if (pos === "top" && spaceAbove < ttRect.height && spaceBelow > spaceAbove) {
        pos = "bottom";
      }

      let left = rect.left + rect.width / 2 - ttRect.width / 2;
      const top =
        pos === "bottom" ? rect.bottom + OFFSET : rect.top - ttRect.height - OFFSET;

      left = Math.max(
        EDGE_PADDING,
        Math.min(left, screenW - ttRect.width - EDGE_PADDING),
      );

      setState({ content, left, top: Math.max(EDGE_PADDING, top), visible: true });
    }, 0);
  }, []);

  const hide = useCallback((owner: TooltipOwner) => {
    if (active.current?.owner !== owner) return;
    active.current = null;
    setState((prev) => ({ ...prev, visible: false, content: null }));
  }, []);

  return (
    <TooltipContext.Provider value={{ show, hide }}>
      {children}
      {state.content &&
        createPortal(
          <div
            ref={measureRef}
            style={{
              ...tooltipBaseStyle,
              left: state.left,
              top: state.top,
              opacity: state.visible ? 1 : 0,
            }}
          >
            {state.content}
          </div>,
          document.body,
        )}
    </TooltipContext.Provider>
  );
};

// Wraps children in a span that catches the mouse events. The span uses display: flex
// because cohtml fails to parse inline-flex (Player.log shows the error) and leaves the
// default display; every mount point is a flex container anyway.
export const Tooltip = ({
  content,
  position = "bottom",
  children,
}: {
  content: ReactNode;
  position?: TooltipPosition;
  children: ReactNode;
}) => {
  const { show, hide } = useTooltip();
  const ref = useRef<HTMLSpanElement>(null);
  // This <Tooltip>, as the provider knows it.
  const owner = useRef<TooltipOwner>({}).current;
  // The pointer is on the target: between its mouse enter and its mouse leave.
  const hovered = useRef(false);

  // The text can change while the pointer rests on the target (a two-click button after
  // its first click): show the new one. Text only: an element is a new object on every
  // render and would bring the tooltip up again each time.
  useEffect(() => {
    if (!hovered.current || !ref.current) return;
    if (typeof content === "object" && content !== null) return;
    show(owner, content, ref.current.getBoundingClientRect(), position, true);
  }, [content, position, show, owner]);

  // A target removed while the pointer is on it gets no mouse leave. Layout effect, so the
  // tooltip goes in the same frame as the target.
  useLayoutEffect(() => () => hide(owner), [hide, owner]);

  return (
    <span
      ref={ref}
      style={{ display: "flex" }}
      onMouseEnter={() => {
        hovered.current = true;
        if (ref.current) show(owner, content, ref.current.getBoundingClientRect(), position);
      }}
      onMouseLeave={() => {
        hovered.current = false;
        hide(owner);
      }}
    >
      {children}
    </span>
  );
};
