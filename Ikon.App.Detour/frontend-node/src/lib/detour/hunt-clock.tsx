import { memo, useEffect, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

const text = (seconds: number) => `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;

const HuntClock = memo(function HuntClock({ nodeId, context, className }: UiComponentRendererProps) {
  const props = useUiNode(context.store, nodeId)?.props;
  const elapsed = props?.elapsed as number | null | undefined;
  const spanRef = useRef<HTMLSpanElement>(null);

  // The server says how long it has been; the page counts on from there
  useEffect(() => {
    const show = (seconds: number) => {
      if (spanRef.current) spanRef.current.textContent = text(seconds);
    };
    if (elapsed == null) {
      show(0);
      return;
    }
    const began = performance.now() - elapsed * 1000;
    const tick = () => show((performance.now() - began) / 1000);
    tick();
    const timer = setInterval(tick, 250);
    return () => clearInterval(timer);
  }, [elapsed, props?.run]);

  return <span ref={spanRef} role="timer" className={className} style={{ fontVariantNumeric: 'tabular-nums' }} />;
});

export function createClockResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'hunt-clock' ? HuntClock : undefined);
}
