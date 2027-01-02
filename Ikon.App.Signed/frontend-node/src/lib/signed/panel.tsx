import { useEffect, type ReactNode, type RefObject } from 'react';

/** The panel that the server draws, beside the card or below it on a phone. What lies above it finds its height in --sg-panel. */
export const Panel = ({ panelRef, isAway = false, className = '', children }: { panelRef: RefObject<HTMLDivElement | null>; isAway?: boolean; className?: string; children: ReactNode }) => {
  useEffect(() => {
    const panel = panelRef.current!;
    const parent = panel.parentElement!;
    const size = new ResizeObserver(() => parent.style.setProperty('--sg-panel', isAway ? '0px' : `${panel.offsetHeight}px`));
    size.observe(panel);
    return () => size.disconnect();
  }, [panelRef, isAway]);
  return (
    <div className={`sg-panel ${className} ${isAway ? 'is-away' : ''}`} inert={isAway} ref={panelRef}>
      {children}
    </div>
  );
};
