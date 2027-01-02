import './machine.css';

import { memo, useEffect, useRef, type PointerEvent as Press } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { NAMES, type MachineState, type PartName } from './model';
import { Scene } from './scene';
import { Sounds } from './sounds';

interface Live {
  scene: Scene | null;
  sounds: Sounds;
  state: MachineState;
  hovered: PartName | '';
  hand: { part: PartName | ''; presses: boolean; since: number; x: number; y: number };
}

const text = (v: unknown) => (typeof v === 'string' ? v : '');
const NOTHING: MachineState = { display: '', on: false, heating: false, lid: false, stone: false, tankOut: false, tankCrooked: false, steam: false, handleOut: false, cup: false };

const MachineView = memo(function MachineView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const handRef = useRef<HTMLDivElement>(null);
  const nameRef = useRef<HTMLDivElement>(null);
  const dragRef = useRef<{ x: number; moved: number } | null>(null);
  const beatRef = useRef(-1);
  const liveRef = useRef<Live | null>(null);
  liveRef.current ??= { scene: null, sounds: new Sounds(), state: NOTHING, hovered: '', hand: { part: '', presses: false, since: 0, x: -60, y: 120 } };

  const props = node?.props ?? {};
  const machine = text(props.machine);
  const effect = text(props.effect);
  const effectBeat = Number(props.effectBeat ?? 0);
  const hand = text(props.hand) as PartName | '';
  const handPresses = props.handPresses === true;
  const handBeat = Number(props.handBeat ?? 0);
  const ringing = props.ringing === true;

  useEffect(() => {
    const live = liveRef.current!;
    const scene = new Scene(hostRef.current!);
    live.scene = scene;
    let last = performance.now();
    let frame = 0;
    const tick = (at: number) => {
      frame = requestAnimationFrame(tick);
      const now = at / 1000;
      const dt = Math.min(0.1, (at - last) / 1000);
      last = at;
      const { hand: h } = live;
      const age = now - h.since;
      scene.draw(now, dt, live.state, h.part !== '' && !h.presses && age > 0.5 ? h.part : '', live.hovered);

      const arrow = handRef.current!;
      arrow.classList.toggle('here', h.part !== '');
      arrow.classList.toggle('pressing', h.presses && age > 0.85 && age < 1.1);
      if (h.part !== '') {
        const to = scene.whereIs(h.part);
        const pull = Math.min(1, dt * 6);
        h.x += (to.x - h.x) * pull;
        h.y += (to.y - h.y) * pull;
        arrow.style.transform = `translate(${h.x}px, ${h.y}px)`;
      }

      const name = nameRef.current!;
      name.classList.toggle('here', live.hovered !== '');
      if (live.hovered !== '') {
        const to = scene.whereIs(live.hovered);
        name.textContent = NAMES[live.hovered];
        name.style.transform = `translate(${to.x}px, ${to.y - 58}px) translateX(-50%)`;
      }
    };
    frame = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(frame);
      scene.close();
      live.sounds.close();
      live.scene = null;
    };
  }, []);

  useEffect(() => {
    if (machine !== '') liveRef.current!.state = JSON.parse(machine) as MachineState;
  }, [machine]);

  useEffect(() => {
    // A page that has just opened doesn't play what happened before it came
    const isNews = beatRef.current >= 0 && beatRef.current !== effectBeat;
    beatRef.current = effectBeat;
    if (!isNews) return;
    liveRef.current!.scene?.machine.play(effect);
    liveRef.current!.sounds.play(effect);
  }, [effect, effectBeat]);

  useEffect(() => {
    const live = liveRef.current!;
    Object.assign(live.hand, { part: hand, presses: handPresses, since: performance.now() / 1000 });
    if (!handPresses || hand === '') return;
    const timer = window.setTimeout(() => live.scene?.machine.press(hand), 900);
    return () => window.clearTimeout(timer);
  }, [hand, handPresses, handBeat]);

  useEffect(() => {
    const { sounds } = liveRef.current!;
    sounds.ring(ringing);
    return () => sounds.ring(false);
  }, [ringing]);

  const down = (e: Press<HTMLDivElement>) => {
    dragRef.current = { x: e.clientX, moved: 0 };
    e.currentTarget.setPointerCapture(e.pointerId);
  };
  const move = (e: Press<HTMLDivElement>) => {
    const { scene } = liveRef.current!;
    const drag = dragRef.current;
    if (drag) {
      drag.moved += Math.abs(e.clientX - drag.x);
      if (drag.moved > 8) scene?.spin((e.clientX - drag.x) * 0.006);
      drag.x = e.clientX;
      return;
    }
    if (e.pointerType !== 'mouse') return;
    const part = scene?.at(e.clientX, e.clientY) ?? '';
    liveRef.current!.hovered = part;
    e.currentTarget.style.cursor = part === '' ? 'default' : 'pointer';
  };
  const up = (e: Press<HTMLDivElement>) => {
    const drag = dragRef.current;
    dragRef.current = null;
    if (!drag || drag.moved > 8) return;
    const { scene } = liveRef.current!;
    const part = scene?.at(e.clientX, e.clientY) ?? '';
    if (part === '') return;
    scene?.machine.press(part);
    context.dispatchAction?.(text(props.pressId), { part });
  };
  const leave = () => {
    liveRef.current!.hovered = '';
  };

  return (
    <div
      ref={hostRef}
      className={`coffee-machine ${className ?? ''}`}
      role="img"
      aria-label={text(props.label)}
      onPointerDown={down}
      onPointerMove={move}
      onPointerUp={up}
      onPointerCancel={() => {
        dragRef.current = null;
      }}
      onPointerLeave={leave}
    >
      <div ref={nameRef} className="part-name" />
      <div ref={handRef} className="helping-hand" data-part={hand} data-beat={handBeat}>
        <svg viewBox="0 0 34 34">
          <path d="M4 3.5 30 14.8 18.6 18.7 14.4 30Z" fill="#c43a20" stroke="#fff7ee" strokeWidth="2.6" strokeLinejoin="round" />
        </svg>
        <span>{text(props.handName)}</span>
      </div>
    </div>
  );
});

export function createMachineResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'coffee-machine' ? MachineView : undefined);
}
