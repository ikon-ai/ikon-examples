import { memo, type PointerEvent, useCallback, useRef, useState } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Ink, pathOf } from './ink';

/** A finger that moved less than this, of 1000, adds no point. */
const NEAR = 6;

/** Paper to draw on with a finger, a pen or a mouse. The strokes leave the page only when the person presses the button. */
export const PadView = memo(function PadView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const color = String(node?.props['color'] ?? '#fff');
  const done = String(node?.props['done'] ?? 'Done');
  const isBusy = node?.props['busy'] === true;
  const doneId = String(node?.props['onDoneId'] ?? '');
  const [ink, setInk] = useState<Ink>([]);
  const fingerRef = useRef<number | null>(null);

  const place = (e: { clientX: number; clientY: number }, box: DOMRect) => [
    Math.round(Math.min(1000, Math.max(0, ((e.clientX - box.left) / box.width) * 1000))),
    Math.round(Math.min(1000, Math.max(0, ((e.clientY - box.top) / box.height) * 1000))),
  ];

  const down = (e: PointerEvent<SVGSVGElement>) => {
    if (fingerRef.current !== null || isBusy) return;
    fingerRef.current = e.pointerId;
    e.currentTarget.setPointerCapture(e.pointerId);
    const point = place(e, e.currentTarget.getBoundingClientRect());
    setInk((now) => [...now, point]);
  };

  const move = (e: PointerEvent<SVGSVGElement>) => {
    if (fingerRef.current !== e.pointerId) return;
    const box = e.currentTarget.getBoundingClientRect();
    const events = e.nativeEvent.getCoalescedEvents?.() ?? [];
    const points = (events.length > 0 ? events : [e.nativeEvent]).map((event) => place(event, box));
    setInk((now) => {
      const stroke = [...now[now.length - 1]];
      for (const [x, y] of points) if (Math.hypot(x - stroke[stroke.length - 2], y - stroke[stroke.length - 1]) >= NEAR) stroke.push(x, y);
      return [...now.slice(0, -1), stroke];
    });
  };

  const up = (e: PointerEvent<SVGSVGElement>) => {
    if (fingerRef.current === e.pointerId) fingerRef.current = null;
  };

  // A second finger can press Undo while the first one draws. That stroke is over then
  const undo = () => {
    fingerRef.current = null;
    setInk((now) => now.slice(0, -1));
  };

  const send = useCallback(() => context.dispatchAction(doneId, ink), [context, doneId, ink]);

  return (
    <div className={`ringer-pad ${className ?? ''}`} data-testid="pad">
      <svg className="ringer-paper" style={{ background: color }} viewBox="0 0 1000 1000" onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={up} role="img" aria-label="Draw here">
        {ink.map((stroke, i) => (
          // A stroke never changes its place in the list
          // eslint-disable-next-line @eslint-react/no-array-index-key
          <path key={i} d={pathOf(stroke)} />
        ))}
      </svg>
      <div className="ringer-pad-row">
        <button type="button" className="ringer-undo" disabled={ink.length === 0 || isBusy} onClick={undo}>
          Undo
        </button>
        <button type="button" className="ringer-done" disabled={ink.length === 0 || isBusy} onClick={send}>
          {done}
        </button>
      </div>
    </div>
  );
});
