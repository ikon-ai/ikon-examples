import './job.css';

import { memo, type MouseEvent as Click, useEffect, useRef, useState, type PointerEvent as Touch } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Hud, Night, type Told } from './night';
import type { Use } from './plan';

const KEYS: Record<string, [number, number]> = { KeyA: [-1, 0], ArrowLeft: [-1, 0], KeyD: [1, 0], ArrowRight: [1, 0], KeyW: [0, -1], ArrowUp: [0, -1], KeyS: [0, 1], ArrowDown: [0, 1] };
const TIPTOE = 34; // how far a finger moves to tiptoe at full speed, in CSS pixels
const RUN = 74; // and to run
const STILL: Hud = { use: null, isHidden: false, work: 0, light: 0, isFree: false };

const isTyping = () => {
  const at = document.activeElement;
  return at instanceof HTMLElement && (at.isContentEditable || at.tagName === 'INPUT' || at.tagName === 'TEXTAREA');
};

const nameOf = (use: Use, told: Told, isFetching: boolean) => {
  switch (use.kind) {
    case 'goal':
      return isFetching ? 'Take' : 'Put back';
    case 'item':
      return told.holding === use.name ? `Leave the ${use.name}` : `Take the ${use.name}`;
    case 'switch':
      return 'Lights';
    case 'lock':
      return 'Pick the lock';
    case 'stairs':
      return use.spot.floor === 0 ? 'Up' : 'Down';
    case 'lift':
      return 'Lift';
    case 'hide':
      return 'Hide';
    case 'leave':
      return 'Ride home';
  }
};

const JobView = memo(function JobView({ nodeId, context, className }: UiComponentRendererProps) {
  const props = useUiNode(context.store, nodeId)?.props;
  const told: Told = {
    isPaused: props?.isPaused === true,
    isTalking: props?.isTalking === true,
    hasThing: props?.hasThing === true,
    isGoalMet: props?.isGoalMet === true,
    holding: String(props?.holding ?? ''),
    quiet: props?.quiet === true,
  };
  const key = JSON.stringify(told);
  const job = Number(props?.job);
  const building = String(props?.building ?? '');
  const replay = String(props?.replay ?? '');
  const hostRef = useRef<HTMLDivElement>(null);
  const labelsRef = useRef<HTMLDivElement>(null);
  const nightRef = useRef<Night | null>(null);
  const toldRef = useRef(told);
  const fingerRef = useRef<{ id: number; x: number; y: number } | null>(null);
  const keysRef = useRef(new Set<string>());
  const [hasFailed, setHasFailed] = useState(false);
  const [hasMoved, setHasMoved] = useState(false);
  const [hud, setHud] = useState(STILL);
  const [stick, setStick] = useState<{ x: number; y: number; dx: number; dy: number } | null>(null);
  const { client } = context;
  const { isTalking } = told;

  // Somebody who is caught still holds a key, and it would write into the field
  useEffect(() => {
    if (!isTalking || matchMedia('(pointer: coarse)').matches) return;
    const focus = () => {
      if (keysRef.current.size) return;
      removeEventListener('keyup', later);
      document.querySelector<HTMLElement>('[aria-label^="Say something to"]')?.focus();
    };
    let timer = setTimeout(focus, 350);
    // The key counts as held until its own listener has heard this too
    const later = () => {
      clearTimeout(timer);
      timer = setTimeout(focus);
    };
    addEventListener('keyup', later);
    return () => {
      removeEventListener('keyup', later);
      clearTimeout(timer);
    };
  }, [isTalking]);

  useEffect(() => {
    const next = JSON.parse(key) as Told;
    toldRef.current = next;
    nightRef.current?.set(next);
  }, [key]);

  useEffect(() => {
    if (!hostRef.current || !labelsRef.current || !client || !building) return;
    try {
      nightRef.current = new Night(hostRef.current, labelsRef.current, client, job, JSON.parse(building), toldRef.current, replay ? JSON.parse(replay) : null, setHud, () => setHud(STILL));
    } catch (e) {
      console.error('The building could not be drawn', e);
      setHasFailed(true);
    }
    return () => {
      nightRef.current?.close();
      nightRef.current = null;
      setHud(STILL);
      setStick(null);
      fingerRef.current = null;
    };
  }, [client, job, building, replay]);

  useEffect(() => {
    const held = new Set<string>();
    const keys = keysRef.current;
    const walk = (isFast: boolean) => {
      const night = nightRef.current;
      if (!night || fingerRef.current) return;
      const [x, z] = [...held].reduce((sum, k) => [sum[0] + KEYS[k][0], sum[1] + KEYS[k][1]], [0, 0]);
      const long = Math.hypot(x, z) || 1;
      Object.assign(night.controls, { x: x / long, z: z / long, run: isFast });
    };
    const down = (e: KeyboardEvent) => {
      keys.add(e.code);
      if (isTyping() || e.metaKey || e.ctrlKey || e.altKey) return;
      const night = nightRef.current;
      if (!night) return;
      const isOnButton = document.activeElement instanceof HTMLButtonElement && document.activeElement.matches(':focus-visible');
      if (KEYS[e.code]) {
        held.add(e.code);
        setHasMoved(true);
      } else if (e.code === 'KeyE' || (e.code === 'Space' && !isOnButton)) {
        if (!e.repeat) night.use();
      } else if (e.code === 'KeyQ') {
        if (!e.repeat) night.whistle();
      } else if (e.key !== 'Shift') return;
      if (e.key !== 'Shift') e.preventDefault();
      night.sounds.wake();
      walk(e.shiftKey);
    };
    const up = (e: KeyboardEvent) => {
      held.delete(e.code);
      keys.delete(e.code);
      walk(e.shiftKey);
    };
    const drop = () => {
      held.clear();
      walk(false);
    };
    const leave = () => {
      keys.clear();
      drop();
    };
    const wake = () => nightRef.current?.sounds.wake();
    const hide = () => nightRef.current?.sounds.quiet(toldRef.current.quiet);
    addEventListener('keydown', down);
    addEventListener('keyup', up);
    addEventListener('blur', leave);
    addEventListener('focusin', drop);
    // A finger counts as a touch only when it lifts
    addEventListener('pointerdown', wake);
    addEventListener('pointerup', wake);
    document.addEventListener('visibilitychange', hide);
    return () => {
      removeEventListener('keydown', down);
      removeEventListener('keyup', up);
      removeEventListener('blur', leave);
      removeEventListener('focusin', drop);
      removeEventListener('pointerdown', wake);
      removeEventListener('pointerup', wake);
      document.removeEventListener('visibilitychange', hide);
    };
  }, []);

  const onDown = (e: Touch<HTMLDivElement>) => {
    if (fingerRef.current || replay) return;
    if (isTyping()) (document.activeElement as HTMLElement).blur();
    e.currentTarget.setPointerCapture(e.pointerId);
    fingerRef.current = { id: e.pointerId, x: e.clientX, y: e.clientY };
    setStick({ x: e.clientX, y: e.clientY, dx: 0, dy: 0 });
  };
  const onMove = (e: Touch<HTMLDivElement>) => {
    const f = fingerRef.current;
    const night = nightRef.current;
    if (!night || f?.id !== e.pointerId) return;
    const [dx, dy] = [e.clientX - f.x, e.clientY - f.y];
    const far = Math.hypot(dx, dy);
    const push = Math.min(1, far / TIPTOE) / (far || 1);
    Object.assign(night.controls, { x: dx * push, z: dy * push, run: far > RUN });
    if (far > 8) setHasMoved(true);
    const most = Math.min(1, RUN / (far || 1));
    setStick({ x: f.x, y: f.y, dx: dx * most, dy: dy * most });
  };
  const onUp = (e: Touch<HTMLDivElement>) => {
    if (fingerRef.current?.id !== e.pointerId) return;
    fingerRef.current = null;
    setStick(null);
    if (nightRef.current) Object.assign(nightRef.current.controls, { x: 0, z: 0, run: false });
  };

  // A finger acts when it comes down. The click that follows it has a count of presses, and one from the keyboard or a screen reader has none
  const press = (act: (night: Night) => void) => ({
    onPointerDown: (e: Touch<HTMLButtonElement>) => {
      e.preventDefault();
      if (nightRef.current) act(nightRef.current);
    },
    onClick: (e: Click<HTMLButtonElement>) => {
      if (e.detail === 0 && nightRef.current) act(nightRef.current);
    },
  });

  const isPlaying = !replay && hud.isFree && !told.isTalking;
  const isFetching = building.includes('"errand":"fetch"');
  return (
    <div className={`job ${className ?? ''}`}>
      <div ref={hostRef} className="job-night" role="application" aria-label={String(props?.content ?? '')} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerCancel={onUp} />
      <div ref={labelsRef} className="job-labels" aria-hidden="true" />
      {stick && (
        <div className="job-stick" style={{ left: stick.x, top: stick.y }} aria-hidden="true">
          <i style={{ transform: `translate(${stick.dx}px, ${stick.dy}px)` }} data-run={Math.hypot(stick.dx, stick.dy) > RUN - 1} />
        </div>
      )}
      {hasFailed && (
        <p className="job-failed" role="alert">
          The building did not open.
          <button type="button" onClick={() => location.reload()}>Try again</button>
        </p>
      )}
      {isPlaying && !hasMoved && (
        <p className="job-keys">
          <span className="job-keyboard"><kbd>W</kbd><kbd>A</kbd><kbd>S</kbd><kbd>D</kbd> tiptoe <kbd>Shift</kbd> run <kbd>E</kbd> use <kbd>Q</kbd> whistle</span>
          <span className="job-touch">Drag to tiptoe, further to run</span>
        </p>
      )}
      {isPlaying && (
        <div className="job-hands">
          <span className="job-eye" data-light={hud.isHidden ? 0 : hud.light} role="img" aria-label={hud.isHidden ? 'Hidden' : hud.light > 0.45 ? 'In the light' : 'In the dark'}>
            <svg viewBox="0 0 24 24" aria-hidden="true">
              {hud.isHidden || hud.light < 0.3 ? <path d="M3 11c4 5 14 5 18 0M6 14.5 4.5 17M12 15.5V18.5M18 14.5l1.5 2.5" /> : <><path d="M2.5 12c4-7 15-7 19 0-4 7-15 7-19 0z" /><circle cx="12" cy="12" r="3" /></>}
            </svg>
          </span>
          <button type="button" className="job-whistle" aria-label="Whistle" {...press((night) => night.whistle())}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 18V6l10-2v11M9 18a3 2.4 0 1 1-3-2.4A3 2.4 0 0 1 9 18zM19 15a3 2.4 0 1 1-3-2.4 3 2.4 0 0 1 3 2.4z" /></svg>
          </button>
          {(hud.use || hud.isHidden) && (
            <button type="button" className="job-use" style={{ ['--work' as string]: `${hud.work * 100}%` }} {...press((night) => night.use())}>
              {hud.isHidden ? 'Come out' : nameOf(hud.use!, told, isFetching)}
              <kbd>E</kbd>
            </button>
          )}
        </div>
      )}
    </div>
  );
});

export function createJobResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'job-scene' ? JobView : undefined);
}
