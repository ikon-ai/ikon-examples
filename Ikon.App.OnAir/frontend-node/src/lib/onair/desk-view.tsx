import './onair.css';

import { memo, useEffect, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Desk } from './desk';

const text = (v: unknown) => (typeof v === 'string' ? v : '');

/** The desk. Everything it shows comes from the server as properties, except the level of the voice, which is measured from what this page plays. */
const DeskView = memo(function DeskView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const deskRef = useRef<Desk | null>(null);

  const props = node?.props ?? {};
  const onAir = props.onAir === true;
  const speaker = text(props.speaker);
  const speaking = props.speaking === true;
  const listening = props.listening === true;
  const hears = props.hears === true;
  const content = text(props.content);

  useEffect(() => {
    const desk = new Desk(canvasRef.current!);
    deskRef.current = desk;
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      desk.draw(now / 1000, dt);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, []);

  useEffect(() => {
    if (deskRef.current) {
      deskRef.current.heard = () => {
        const heard = context.client?.viseme?.getCurrentVisemeValues({ slot: 'air' });
        return heard ? Math.min(1, heard.mouthOpenY * 1.7) : null;
      };
    }
  }, [context]);

  useEffect(() => {
    if (deskRef.current) {
      deskRef.current.state = { onAir, speaker, speaking, listening, hears };
    }
  }, [onAir, speaker, speaking, listening, hears]);

  return (
    <div className="onair-desk">
      <canvas ref={canvasRef} role="img" aria-label={content} />
    </div>
  );
});

export function createDeskResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'onair-desk' ? DeskView : undefined);
}
