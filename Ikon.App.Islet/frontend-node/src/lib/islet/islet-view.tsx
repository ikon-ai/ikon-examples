import { memo, useEffect, useRef } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { IslandScene, type PlacedThing } from './island-scene';
import type { Painting } from './painting';

/** A press that moves further than this, in page pixels, drags the thing. */
const DRAG_FROM = 6;

export const IsletView = memo(function IsletView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props;
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const sceneRef = useRef<IslandScene | null>(null);
  const sendRef = useRef<(action: 'chooseId' | 'moveId', id: string, x?: number, y?: number) => void>(() => {});

  useEffect(() => {
    sendRef.current = (action, id, x = 0, y = 0) => {
      const actionId = props?.[action];
      if (typeof actionId === 'string') context.dispatchAction?.(actionId, { id, x, y });
    };
  }, [props, context]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return undefined;

    const scene = new IslandScene(canvas);
    sceneRef.current = scene;
    const observer = new ResizeObserver(() => scene.resize());
    observer.observe(canvas);
    let press: { id: string | null; clientX: number; clientY: number; offsetX: number; offsetY: number; drags: boolean } | null = null;

    const down = (event: PointerEvent) => {
      const id = scene.thingAt(event.clientX, event.clientY);
      const [x, y] = scene.pointAt(event.clientX, event.clientY);
      const [atX, atY] = id ? scene.placeOf(id) : [x, y];
      press = { id, clientX: event.clientX, clientY: event.clientY, offsetX: atX - x, offsetY: atY - y, drags: false };
      canvas.setPointerCapture(event.pointerId);
    };
    const move = (event: PointerEvent) => {
      if (!press) {
        if (event.pointerType !== 'touch') canvas.style.cursor = scene.thingAt(event.clientX, event.clientY) ? 'grab' : 'default';
        return;
      }
      if (!press.id) return;
      press.drags ||= Math.hypot(event.clientX - press.clientX, event.clientY - press.clientY) > DRAG_FROM;
      if (!press.drags) return;
      canvas.style.cursor = 'grabbing';
      const [x, y] = scene.pointAt(event.clientX, event.clientY);
      scene.drag(press.id, x + press.offsetX, y + press.offsetY);
    };
    const up = (event: PointerEvent) => {
      if (!press) return;
      const { id, drags, offsetX, offsetY } = press;
      press = null;
      scene.drag(null);
      canvas.style.cursor = 'default';
      const [x, y] = scene.pointAt(event.clientX, event.clientY);
      if (id && drags) sendRef.current('moveId', id, Math.round(x + offsetX), Math.round(y + offsetY));
      else sendRef.current('chooseId', id ?? '');
    };
    const cancel = () => {
      press = null;
      scene.drag(null);
    };

    canvas.addEventListener('pointerdown', down);
    canvas.addEventListener('pointermove', move);
    canvas.addEventListener('pointerup', up);
    canvas.addEventListener('pointercancel', cancel);

    return () => {
      canvas.removeEventListener('pointerdown', down);
      canvas.removeEventListener('pointermove', move);
      canvas.removeEventListener('pointerup', up);
      canvas.removeEventListener('pointercancel', cancel);
      observer.disconnect();
      scene.dispose();
      sceneRef.current = null;
    };
  }, []);

  const ground = props?.['ground'];
  useEffect(() => {
    if (typeof ground === 'string') sceneRef.current?.setGround(JSON.parse(ground) as Painting);
  }, [ground]);

  useEffect(() => {
    const things = props?.['things'];
    if (typeof things !== 'string') return;
    sceneRef.current?.setThings(JSON.parse(things) as PlacedThing[], (id) => {
      const painting = props?.[`painting:${id}`];
      return typeof painting === 'string' ? painting : undefined;
    });
    sceneRef.current?.setChosen(typeof props?.['chosen'] === 'string' ? props['chosen'] : null);
    sceneRef.current?.setNight(props?.['night'] === true);
  }, [props]);

  return (
    <div className={[...(node?.styleIds ?? []), className].filter(Boolean).join(' ')}>
      <canvas ref={canvasRef} aria-hidden="true" style={{ width: '100%', height: '100%', display: 'block', touchAction: 'none' }} />
    </div>
  );
});
