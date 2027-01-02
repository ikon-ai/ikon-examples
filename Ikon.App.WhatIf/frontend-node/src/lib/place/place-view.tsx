import './place.css';

import { memo, type PointerEvent as ReactPointerEvent, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Day, tally } from './day';
import { Link } from './link';
import { type Look } from './look';
import { amount, readMoney } from './money';
import { Sound } from './sound';
import { Stage, type View } from './stage';

/** What stands beside a version. The words and the sums of the season come from the server. */
interface Side {
  title: string;
  result: string;
  about: string;
  lift: number;
}

const text = (value: unknown) => (typeof value === 'string' ? value : '');

const calm = window.matchMedia('(prefers-reduced-motion: reduce)');
const useIsStill = () =>
  useSyncExternalStore(
    (changed) => {
      calm.addEventListener('change', changed);
      return () => calm.removeEventListener('change', changed);
    },
    () => calm.matches,
  );

const clock = (minute: number) => `${String(Math.floor(minute / 60) % 24).padStart(2, '0')}:${String(Math.floor(minute % 60)).padStart(2, '0')}`;

const SIDES = ['now', 'then'];
/** The height in pixels that a view keeps for its sign. When the two views are one above the other there is less room, so the sign leaves out the line about the day. */
const SIGN_HEIGHT = { beside: 76, above: 54 };

/** Both versions beside each other when that is wide enough, or else one above the other. */
function layOut(width: number, height: number, count: number): View[] {
  if (count === 1) return [{ x: 0, y: 0, width, height }];
  if (width > height * 1.05) return [0, 1].map((i) => ({ x: (i * width) / 2, y: 0, width: width / 2, height }));
  return [0, 1].map((i) => ({ x: 0, y: (i * height) / 2, width, height: height / 2 }));
}

const PlaceView = memo(function PlaceView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const lookJson = text(props['look']);
  const sidesJson = text(props['sides']);
  const moneyJson = text(props['money']);
  const look = useMemo(() => JSON.parse(lookJson || 'null') as Look | null, [lookJson]);
  const sides = useMemo(() => JSON.parse(sidesJson || '[]') as Side[], [sidesJson]);
  const money = useMemo(() => readMoney(moneyJson), [moneyJson]);
  const [soldWord, lostWord, date] = [text(props['sold']), text(props['lostWord']), text(props['date'])];
  const onReadyId = text(props['onReadyId']);
  const canPoint = props['canPoint'] === true;
  const isStill = useIsStill();
  const rootRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const stageRef = useRef<Stage | null>(null);
  const linkRef = useRef<Link | null>(null);
  const [sound] = useState(() => new Sound());
  const [isLoud, setIsLoud] = useState(sound.isOn);
  const [hasFailed, setHasFailed] = useState(false);
  const liveRef = useRef<(HTMLSpanElement | null)[]>([]);
  const timeRef = useRef<HTMLSpanElement>(null);
  const latestRef = useRef({ look, money, soldWord, lostWord, onReadyId });
  useEffect(() => {
    latestRef.current = { look, money, soldWord, lostWord, onReadyId };
  });
  const isReady = look !== null;
  const count = Math.max(1, sides.length);
  const [size, setSize] = useState({ width: 0, height: 0 });

  useEffect(() => {
    const canvas = canvasRef.current;
    const { client } = context;
    if (!canvas || !client || !isReady) return;
    const link = new Link(client);
    linkRef.current = link;
    let stage: Stage;
    try {
      stage = new Stage(canvas, link, latestRef.current.look!);
    } catch (error) {
      // Without WebGL there is no picture. The numbers beside it still work
      console.warn('The picture could not start', error);
      link.close();
      setHasFailed(true);
      return;
    }
    stageRef.current = stage;
    context.dispatchAction(latestRef.current.onReadyId, '');
    stage.onEvent = (side, kind) => sound.play(kind, side);
    let written = 0;
    stage.onMinute = (minute) => {
      sound.weather(link.days[0]?.isRainy && !link.days[0].isFreezing ? 1 : 0);
      const now = performance.now();
      if (now - written < 90) return;
      written = now;
      canvas.dataset['rate'] = stage.rate.toFixed(0);
      if (timeRef.current && link.days[0]) timeRef.current.textContent = clock(minute);
      link.days.forEach((day: Day | null, side) => {
        const at = liveRef.current[side];
        if (!at || !day) return;
        const t = tally(day, minute);
        const { money: m, soldWord: s, lostWord: l } = latestRef.current;
        at.textContent = `${amount(t.till, m)} ${s} · ${t.lost} ${l}`;
      });
    };
    return () => {
      stage.close();
      link.close();
      stageRef.current = null;
      linkRef.current = null;
    };
  }, [context, isReady, sound]);

  useEffect(() => () => sound.close(), [sound]);

  useEffect(() => {
    const root = rootRef.current;
    if (!root) return;
    const watch = new ResizeObserver(() => setSize({ width: root.clientWidth, height: root.clientHeight }));
    watch.observe(root);
    return () => watch.disconnect();
  }, []);

  const views = useMemo(() => layOut(size.width, size.height, count), [size, count]);
  const isStacked = count > 1 && views[1].y > 0;

  useEffect(() => {
    const stage = stageRef.current;
    if (!stage || size.width === 0) return;
    stage.resize(size.width, size.height, views, isStacked ? SIGN_HEIGHT.above : SIGN_HEIGHT.beside);
  }, [size, views, isStacked, isReady]);

  useEffect(() => {
    if (look) stageRef.current?.show(look);
  }, [look]);

  useEffect(() => {
    const stage = stageRef.current;
    if (!stage) return;
    stage.isStill = isStill;
    stage.lifts = [sides[0]?.lift ?? 0, sides[1]?.lift ?? 0];
  }, [isStill, sides, isReady]);

  const touchesRef = useRef(new Map<number, { x: number; y: number }>());
  const sentRef = useRef(0);

  const press = (e: ReactPointerEvent) => {
    sound.wake();
    touchesRef.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
    e.currentTarget.setPointerCapture(e.pointerId);
  };

  const move = (e: ReactPointerEvent) => {
    const stage = stageRef.current;
    if (!stage) return;
    const before = touchesRef.current.get(e.pointerId);
    if (before) {
      const other = [...touchesRef.current].find(([id]) => id !== e.pointerId)?.[1];
      if (other) stage.closer(Math.hypot(e.clientX - other.x, e.clientY - other.y) / Math.max(20, Math.hypot(before.x - other.x, before.y - other.y)));
      else stage.orbit(e.clientX - before.x, e.clientY - before.y);
      touchesRef.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
    }
    const now = performance.now();
    if (!canPoint || now - sentRef.current < 50) return;
    sentRef.current = now;
    const box = e.currentTarget.getBoundingClientRect();
    const at = stage.under(e.clientX - box.left, e.clientY - box.top);
    if (at) linkRef.current?.point(at.side, at.x, at.z);
    else linkRef.current?.point(-1, 0, 0);
  };

  const release = (e: ReactPointerEvent) => touchesRef.current.delete(e.pointerId);

  const turn = () => {
    sound.turn(!sound.isOn);
    setIsLoud(sound.isOn);
  };

  return (
    <div ref={rootRef} className={`place ${className ?? ''}`}>
      <canvas
        ref={canvasRef}
        className="place-canvas"
        role="img"
        aria-label={text(props['content'])}
        onPointerDown={press}
        onPointerMove={move}
        onPointerUp={release}
        onPointerCancel={release}
        onPointerLeave={() => canPoint && linkRef.current?.point(-1, 0, 0)}
        onWheel={(e) => stageRef.current?.closer(Math.exp(-e.deltaY * 0.0015))}
      />
      {sides.map((side, i) => (
        <div key={SIDES[i]} className="place-sign" data-side={i} data-alone={sides.length === 1} style={{ left: views[i]?.x, top: views[i]?.y, width: views[i]?.width }}>
          <div className="place-sign-main">
            {side.title && <span className="place-title">{side.title}</span>}
            <span className="place-result">{side.result}</span>
          </div>
          <span className="place-about">{side.about}</span>
          <span className="place-live" hidden={isStacked}>
            <span ref={(e) => void (liveRef.current[i] = e)} />
          </span>
        </div>
      ))}
      <div className="place-time">
        <span>{date}</span>
        <span ref={timeRef} className="place-clock" />
        <button type="button" className="place-sound" onClick={turn} aria-pressed={isLoud} aria-label={isLoud ? 'Turn the sound off' : 'Turn the sound on'}>
          <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
            <path d="M4 9.5v5h3.5L12 18.5v-13L7.5 9.5z" fill="currentColor" />
            {isLoud ? <path d="M15.5 9a4 4 0 0 1 0 6M18 6.5a7.5 7.5 0 0 1 0 11" /> : <path d="M16 9.5l5 5M21 9.5l-5 5" />}
          </svg>
        </button>
      </div>
      {hasFailed && <p className="place-failed">This browser can’t draw the picture. The numbers still work.</p>}
    </div>
  );
});

export function createPlaceResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'whatif-place' ? PlaceView : undefined);
}
