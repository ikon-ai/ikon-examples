import './sky.css';

import { memo, type PointerEvent as ReactPointerEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import * as THREE from 'three';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { godColor } from './colors';
import type { LandData } from './ground';
import { ToolIcon } from './icons';
import type { PersonData } from './scene/people';
import { QUALITY, Stage } from './scene/stage';
import { Sounds } from './sounds';
import { type Bubble, type Tool, TOOLS, Watch } from './watch';

const NAMES: Record<Tool, string> = { rain: 'Rain', seed: 'Seed', star: 'Star', fish: 'Fish' };
const HOW: Record<Tool, string> = { rain: 'Tap where it should rain', seed: 'Tap where it should grow', star: 'Tap the sky', fish: 'Tap where it should land' };

/** A finger that moved less than this, in pixels, has tapped. */
const TAP = 8;

interface Finger {
  x: number;
  y: number;
  startX: number;
  startY: number;
  /** What was under it when it came down. */
  under: ReturnType<Watch['under']>;
  hasMoved: boolean;
}

const SkyView = memo(function SkyView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const layerRef = useRef<HTMLDivElement>(null);
  const bubbleRef = useRef<HTMLDivElement>(null);
  const awayRef = useRef<HTMLButtonElement>(null);
  const dragRef = useRef<HTMLDivElement>(null);
  const watchRef = useRef<Watch | null>(null);
  const armedRef = useRef<Tool | null>(null);
  const heardRef = useRef({ listener: 0, chosen: 0 });
  const [bubble, setBubble] = useState<Bubble | null>(null);
  const [armed, setArmed] = useState<Tool | null>(null);
  const [dragged, setDragged] = useState<Tool | null>(null);
  const [isReady, setIsReady] = useState(false);

  const props = node?.props ?? {};
  const landText = String(props.land ?? '');
  const peopleText = String(props.people ?? '[]');
  const me = Number(props.me ?? 0);
  const listener = Number(props.listener ?? 0);
  const chosen = Number(props.chosen ?? 0);
  const isMenuOpen = props.isMenuOpen === true;
  const chooseId = String(props.chooseId ?? '');
  const people = useMemo(() => JSON.parse(peopleText) as PersonData[], [peopleText]);
  const { client } = context;
  const nameOf = (who: number) => people.find((p) => p.id === who)?.name ?? '';

  const choose = useCallback((who: number) => context.dispatchAction(chooseId, String(who)), [context, chooseId]);
  const chooseRef = useRef(choose);
  const arm = useCallback((tool: Tool | null) => {
    armedRef.current = tool;
    setArmed(tool);
  }, []);

  useEffect(() => {
    chooseRef.current = choose;
    heardRef.current = { listener, chosen };
    if (watchRef.current) Object.assign(watchRef.current, heardRef.current);
  }, [choose, listener, chosen]);

  useEffect(() => {
    if (chosen) watchRef.current?.goTo(chosen);
  }, [chosen]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    if (!client || !landText) return;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const sounds = new Sounds();
    let stage: Stage;
    try {
      stage = new Stage(canvas, JSON.parse(landText) as LandData, JSON.parse(peopleText) as PersonData[], matchMedia('(pointer: coarse)').matches ? QUALITY.light : QUALITY.full, isCalm);
    } catch (e) {
      console.warn('The world can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const watch = new Watch(client, stage, sounds, () => client.sessionId ?? 0, isCalm);
    Object.assign(watch, heardRef.current);
    watch.onBubble = setBubble;
    watch.onReady = () => setIsReady(true);
    watchRef.current = watch;

    const fit = () => stage.resize(canvas.clientWidth, canvas.clientHeight);
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    fit();
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      watch.frame(dt, canvas.clientWidth, canvas.clientHeight);
      placeWords(watch, layerRef.current!, bubbleRef.current, awayRef.current!, canvas.clientWidth, canvas.clientHeight);
    };
    frame = requestAnimationFrame(tick);

    let isAwake = false;
    const wake = () => {
      sounds.wake();
      if (isAwake) return;
      isAwake = true;
      watch.awake();
    };
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      watch.close();
      sounds.close();
      stage.close();
      watchRef.current = null;
    };
  }, [client, landText, peopleText]);

  // One finger turns or lifts, two come closer, the wheel too
  useEffect(() => {
    const canvas = canvasRef.current!;
    const fingers = new Map<number, Finger>();
    const place = (e: { clientX: number; clientY: number }) => {
      const box = canvas.getBoundingClientRect();
      const [x, y] = [e.clientX - box.left, e.clientY - box.top];
      return { x, y, u: (x / box.width) * 2 - 1, v: 1 - (y / box.height) * 2, width: box.width, height: box.height };
    };
    const down = (e: PointerEvent) => {
      const watch = watchRef.current;
      if (!watch) return;
      canvas.setPointerCapture(e.pointerId);
      const p = place(e);
      fingers.set(e.pointerId, { x: p.x, y: p.y, startX: p.x, startY: p.y, under: watch.under(p.x, p.y, p.width, p.height), hasMoved: false });
      if (fingers.size > 1) watch.letGo();
    };
    const move = (e: PointerEvent) => {
      const watch = watchRef.current;
      if (!watch) return;
      const p = place(e);
      const finger = fingers.get(e.pointerId);
      if (!finger) {
        canvas.style.cursor = armedRef.current ? 'crosshair' : watch.under(p.x, p.y, p.width, p.height) ? 'pointer' : 'grab';
        watch.move(p.u, p.v);
        return;
      }
      const [dx, dy] = [p.x - finger.x, p.y - finger.y];
      if (fingers.size === 2) {
        const other = [...fingers].find(([id]) => id !== e.pointerId)![1];
        const before = Math.hypot(finger.x - other.x, finger.y - other.y);
        const after = Math.hypot(p.x - other.x, p.y - other.y);
        watch.stage.lens.closer((after - before) / 420);
        fingers.forEach((f) => (f.hasMoved = true));
        watch.touch();
      } else {
        const isFar = Math.hypot(p.x - finger.startX, p.y - finger.startY) > TAP;
        if (isFar && !finger.hasMoved) {
          finger.hasMoved = true;
          if (finger.under && !armedRef.current) watch.grab(finger.under.id, finger.under.isCloud, p.u, p.v);
        }
        if (watch.isHolding) watch.move(p.u, p.v);
        else if (finger.hasMoved) {
          watch.stage.lens.drag(dx, dy);
          watch.touch();
        }
      }
      [finger.x, finger.y] = [p.x, p.y];
    };
    const up = (e: PointerEvent) => {
      const watch = watchRef.current;
      const finger = fingers.get(e.pointerId);
      fingers.delete(e.pointerId);
      if (!watch || !finger) return;
      if (watch.isHolding) {
        watch.letGo();
        watch.touch();
      } else if (!finger.hasMoved && e.type === 'pointerup') {
        const p = place(e);
        if (armedRef.current) {
          if (watch.use(armedRef.current, p.u, p.v)) arm(null);
        } else chooseRef.current(finger.under?.isPerson ? finger.under.id : 0);
      }
      if (e.pointerType !== 'mouse') watch.leave();
    };
    const wheel = (e: WheelEvent) => {
      e.preventDefault();
      watchRef.current?.stage.lens.closer(-e.deltaY * (e.ctrlKey ? 0.008 : 0.0011));
      watchRef.current?.touch();
    };
    const out = () => watchRef.current?.leave();
    canvas.addEventListener('pointerdown', down);
    canvas.addEventListener('pointermove', move);
    canvas.addEventListener('pointerup', up);
    canvas.addEventListener('pointercancel', up);
    canvas.addEventListener('pointerleave', out);
    canvas.addEventListener('wheel', wheel, { passive: false });
    return () => {
      canvas.removeEventListener('pointerdown', down);
      canvas.removeEventListener('pointermove', move);
      canvas.removeEventListener('pointerup', up);
      canvas.removeEventListener('pointercancel', up);
      canvas.removeEventListener('pointerleave', out);
      canvas.removeEventListener('wheel', wheel);
    };
  }, [arm]);

  useEffect(() => {
    if (isMenuOpen) return;
    const key = (e: KeyboardEvent) => {
      const watch = watchRef.current;
      const target = e.target as HTMLElement;
      if (!watch || e.metaKey || e.ctrlKey || e.altKey || target.closest('input, textarea, [contenteditable="true"], [role="dialog"]')) return;
      const turn = ({ ArrowLeft: [46, 0], ArrowRight: [-46, 0], ArrowUp: [0, 46], ArrowDown: [0, -46] } as Record<string, [number, number]>)[e.key];
      const tool = TOOLS[Number(e.key) - 1];
      if (turn) {
        watch.stage.lens.drag(...turn);
        watch.touch();
      } else if (e.key === '+' || e.key === '=') watch.stage.lens.closer(0.09);
      else if (e.key === '-') watch.stage.lens.closer(-0.09);
      else if (tool) arm(armedRef.current === tool ? null : tool);
      else if (e.key === 'Enter' && armedRef.current) {
        if (watch.use(armedRef.current, 0, armedRef.current === 'star' ? 0.8 : 0)) arm(null);
      } else if (e.key === 'Escape') {
        if (armedRef.current) arm(null);
        else chooseRef.current(0);
      } else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', key);
    return () => window.removeEventListener('keydown', key);
  }, [isMenuOpen, arm]);

  /** Takes something out of the tray: a tap arms it, and a drag carries it into the world. */
  const take = (tool: Tool, e: ReactPointerEvent<HTMLButtonElement>) => {
    const button = e.currentTarget;
    const [startX, startY] = [e.clientX, e.clientY];
    let isDrag = false;
    button.setPointerCapture(e.pointerId);
    const move = (m: PointerEvent) => {
      if (!isDrag && Math.hypot(m.clientX - startX, m.clientY - startY) > TAP) {
        isDrag = true;
        arm(null);
        setDragged(tool);
      }
      if (isDrag && dragRef.current) dragRef.current.style.transform = `translate(${m.clientX}px, ${m.clientY}px)`;
    };
    const up = (u: PointerEvent) => {
      button.removeEventListener('pointermove', move);
      button.removeEventListener('pointerup', up);
      button.removeEventListener('pointercancel', up);
      if (!isDrag) return;
      setDragged(null);
      const box = canvasRef.current!.getBoundingClientRect();
      const isBack = u.type === 'pointercancel' || button.parentElement!.getBoundingClientRect().top < u.clientY;
      if (!isBack) watchRef.current?.use(tool, ((u.clientX - box.left) / box.width) * 2 - 1, 1 - ((u.clientY - box.top) / box.height) * 2);
      // The click that follows a drag is not a tap
      button.dataset.dragged = 'true';
      setTimeout(() => delete button.dataset.dragged);
    };
    button.addEventListener('pointermove', move);
    button.addEventListener('pointerup', up);
    button.addEventListener('pointercancel', up);
  };

  return (
    <div className={`sky ${className ?? ''}`} data-ready={isReady}>
      <canvas ref={canvasRef} className="sky-world" role="img" aria-label="A small round world with a village, a sea and twelve people" />
      <p className="sky-blank">This browser can not draw the world. Try another browser.</p>

      <div ref={layerRef} className="sky-names" aria-hidden="true">
        {people.map((p) => (
          <span key={p.id} data-who={p.id} data-listens={p.id === listener}>
            {p.name}
          </span>
        ))}
      </div>

      <div ref={bubbleRef} className="sky-bubble" role="log" aria-live="polite" hidden={!bubble}>
        {bubble && (
          <p key={bubble.no} data-god={bubble.color >= 0} style={bubble.color >= 0 ? { background: godColor(bubble.color) } : undefined}>
            {bubble.color < 0 && <b>{nameOf(bubble.who)}</b>}
            {bubble.words}
          </p>
        )}
      </div>

      <button ref={awayRef} type="button" className="sky-away" hidden onClick={() => bubble && watchRef.current?.goTo(bubble.who)}>
        {bubble && `${nameOf(bubble.who)} is ${bubble.asks ? 'asking' : 'talking'}`}
      </button>

      <div className="sky-tray" role="toolbar" aria-label="What you can send down">
        {armed && <p role="status">{HOW[armed]}</p>}
        {TOOLS.map((tool) => (
          <button key={tool} type="button" aria-pressed={armed === tool} onPointerDown={(e) => take(tool, e)} onClick={(e) => e.currentTarget.dataset.dragged || arm(armed === tool ? null : tool)}>
            <ToolIcon tool={tool} />
            {NAMES[tool]}
          </button>
        ))}
      </div>

      <div ref={dragRef} className="sky-drag" hidden={!dragged} style={{ borderColor: godColor(me) }}>
        {dragged && <ToolIcon tool={dragged} />}
      </div>
    </div>
  );
});

/** Keeps the names and the words over the heads they belong to. */
function placeWords(watch: Watch, layer: HTMLElement, bubble: HTMLElement | null, away: HTMLElement, width: number, height: number) {
  const at = new THREE.Vector3();
  const taken: [number, number][] = [];
  const speaker = watch.bubble?.who ?? 0;
  const labels = [...layer.children].map((child) => {
    const label = child as HTMLElement;
    const who = Number(label.dataset.who);
    const top = watch.stage.people.top(who, at);
    return { label, who, p: top ? watch.stage.project(top, width, height) : null, isAwake: watch.stage.people.all.get(who)?.visible };
  });
  labels.sort((a, b) => Number(b.who === watch.listener) - Number(a.who === watch.listener) || (a.p?.far ?? 0) - (b.p?.far ?? 0));
  const said = { x: Number(bubble?.dataset.x ?? -999), y: Number(bubble?.dataset.y ?? -999), wide: bubble?.offsetWidth ?? 0, high: bubble?.offsetHeight ?? 0 };
  const isClose = watch.stage.lens.closeness > 0.42;
  for (const { label, who, p, isAwake } of labels) {
    const isUnderWords = p && Math.abs(p.x - said.x) < said.wide / 2 + 20 && p.y > said.y - said.high && p.y < said.y + 14;
    const isFree = p && !isUnderWords && !taken.some(([x, y]) => Math.abs(x - p.x) < 52 && Math.abs(y - p.y) < 20);
    const isShown = p !== null && p.isSeen && isAwake && isFree && who !== speaker && (isClose || who === watch.listener);
    label.style.opacity = isShown ? '1' : '0';
    if (!isShown) continue;
    taken.push([p.x, p.y]);
    label.style.transform = `translate(${p.x.toFixed(1)}px, ${p.y.toFixed(1)}px) translate(-50%, -100%)`;
  }
  const p = labels.find((l) => l.who === speaker)?.p;
  const isIn = p && p.isSeen && p.x > 0 && p.x < width && p.y > 40 && p.y < height - 120;
  away.hidden = !speaker || !!isIn;
  if (!bubble) return;
  bubble.style.visibility = isIn ? 'visible' : 'hidden';
  if (!isIn) return;
  // The words stay on the screen when the head is near its edge
  const [wide, high] = [bubble.offsetWidth, bubble.offsetHeight];
  const x = THREE.MathUtils.clamp(p.x, wide / 2 + 12, width - wide / 2 - 12);
  const y = Math.max(p.y, high + 116);
  bubble.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px) translate(-50%, -100%)`;
  [bubble.dataset.x, bubble.dataset.y] = [x.toFixed(0), y.toFixed(0)];
  bubble.style.setProperty('--tail', `${THREE.MathUtils.clamp(p.x - x + wide / 2, 22, wide - 22).toFixed(1)}px`);
}

export function createSkyResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'sky-world' ? SkyView : undefined);
}
