import './contrail.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { Start } from './flight';
import { Game, type Hud, type Person } from './game';
import { clamp, turn } from './look';
import { QUALITY, Stage } from './scene/stage';
import { World } from './world';

const hasFinger = () => matchMedia('(pointer: coarse)').matches;

const SkyNode = memo(function SkyNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const startText = String(props.start ?? '');
  const peopleText = String(props.people ?? '[]');
  const start = useMemo(() => (startText ? (JSON.parse(startText) as Start) : null), [startText]);
  const people = useMemo(() => JSON.parse(peopleText) as Person[], [peopleText]);
  const { client } = context;
  if (!client || !start) return null;
  const press = (id: unknown, what: string | number = 'open') => context.dispatchAction(String(id), what);
  return (
    <SkyView
      client={client}
      me={Number(props.me ?? 0)}
      start={start}
      people={people}
      isShared={props.isShared !== false}
      canPhotograph={props.canPhotograph === true}
      isMenuOpen={props.isMenuOpen === true}
      isSoundOn={props.isSoundOn !== false}
      isOnAir={props.isOnAir === true}
      onOpen={() => press(props.openId)}
      onPhoto={() => press(props.photoId)}
      onPick={(pilot) => press(props.pickId, pilot)}
    />
  );
});

interface SkyProps {
  client: ConstructorParameters<typeof Game>[0];
  me: number;
  start: Start;
  people: Person[];
  isShared: boolean;
  canPhotograph: boolean;
  isMenuOpen: boolean;
  isSoundOn: boolean;
  isOnAir: boolean;
  onOpen: () => void;
  onPhoto: () => void;
  onPick: (pilot: number) => void;
}

function SkyView({ client, me, start, people, isShared, canPhotograph, isMenuOpen, isSoundOn, isOnAir, onOpen, onPhoto, onPick }: SkyProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const gameRef = useRef<Game | null>(null);
  const [world, setWorld] = useState<World | null>(null);
  const [hud, setHud] = useState<Hud | null>(null);
  const [isPhone, setIsPhone] = useState(hasFinger);
  const openRef = useRef(onOpen);
  openRef.current = onOpen;
  const photoRef = useRef(onPhoto);
  photoRef.current = () => {
    if (!canPhotograph) return;
    gameRef.current?.sounds.camera();
    onPhoto();
  };
  const pickRef = useRef(onPick);
  pickRef.current = onPick;

  useEffect(() => {
    World.load().then(setWorld, (e) => {
      console.warn('The islands did not load:', e);
      canvasRef.current!.dataset.failed = 'true';
    });
  }, []);

  useEffect(() => {
    if (!world) return;
    const canvas = canvasRef.current!;
    let stage: Stage;
    try {
      stage = new Stage(canvas, world, hasFinger() ? QUALITY.light : QUALITY.full);
    } catch (e) {
      console.warn('The sky can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const game = new Game(client, stage, world, canvas, matchMedia('(prefers-reduced-motion: reduce)').matches);
    gameRef.current = game;
    game.onHud = setHud;
    game.onPick = (pilot) => pickRef.current(pilot);
    const fit = () => stage.resize(canvas.clientWidth, canvas.clientHeight);
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    fit();
    // The server sends the trails that are in the sky once the page can hear them, and again after it was away
    openRef.current();
    let hiddenAt = 0;
    const back = () => {
      if (document.hidden) hiddenAt = performance.now();
      else if (performance.now() - hiddenAt > 3000) openRef.current();
    };
    let last = performance.now();
    let frame = requestAnimationFrame(function tick() {
      frame = requestAnimationFrame(tick);
      const now = performance.now();
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      game.frame(now / 1000, dt);
    });
    const wake = () => game.sounds.wake();
    const touch = (e: PointerEvent) => e.pointerType === 'touch' && setIsPhone(true);
    const key = (e: KeyboardEvent) => {
      wake();
      if (e.code.startsWith('Arrow')) setIsPhone(false);
      if (e.code === 'KeyP' && !e.repeat && !game.hands.isBusy && !(e.target instanceof HTMLInputElement)) photoRef.current();
    };
    document.addEventListener('visibilitychange', back);
    window.addEventListener('pointerdown', wake);
    window.addEventListener('pointerdown', touch);
    window.addEventListener('keydown', key);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      document.removeEventListener('visibilitychange', back);
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('pointerdown', touch);
      window.removeEventListener('keydown', key);
      game.close();
      gameRef.current = null;
    };
  }, [client, world]);

  useEffect(() => {
    gameRef.current?.set(me, start, people, isShared, isMenuOpen, isSoundOn, isOnAir);
  }, [client, world, me, start, people, isShared, isMenuOpen, isSoundOn, isOnAir]);

  return (
    <div className="sky" data-fingers={isPhone}>
      <canvas ref={canvasRef} className="sky-canvas" role="img" aria-label="The sky over the islands, seen from behind your aeroplane" />
      <p className="sky-broken">The sky can not be drawn here. Reload, or try another browser.</p>
      {hud && <Dials hud={hud} />}
      {hud && hud.labels.map((l) => {
        const look = { className: 'sky-name', 'data-far': l.far > 1500, style: { transform: `translate(${l.x.toFixed(1)}px, ${l.y.toFixed(1)}px) translate(-50%, -100%)` } };
        // A finger goes through the name to the sky, which knows what is under it. The button is for the keyboard
        return l.isComputer ? (
          <p key={l.id} {...look}>
            {l.name}
            <small> computer</small>
          </p>
        ) : (
          <button key={l.id} type="button" {...look} onClick={() => onPick(l.id)}>
            {l.name}
          </button>
        );
      })}
      {hud?.held && (
        <span className="sky-stick" style={{ left: hud.held.x, top: hud.held.y }}>
          <i style={{ transform: `translate(${hud.held.toX * 0.45}px, ${hud.held.toY * 0.45}px)` }} />
        </span>
      )}
      {hud && !hud.hasFlown && !isMenuOpen && <p className="sky-hint">{isPhone ? 'Drag the sky to fly' : 'Arrow keys to fly'}</p>}
      {hud?.hasFlown && hud.isOnGround && hud.speed < 8 && !isMenuOpen && <p className="sky-hint">{isPhone ? 'Slide the power up to take off' : 'Hold E to take off'}</p>}
      {hud && !isMenuOpen && (
        <div className="sky-side">
          <button type="button" className="sky-button" data-on={hud.isTrailOn} aria-pressed={hud.isTrailOn} aria-label="Trail" onClick={() => gameRef.current?.hands.toggleTrail()}>
            <TrailIcon />
          </button>
          <button type="button" className="sky-button sky-wave" aria-label="Wave with the wings" onClick={() => gameRef.current?.hands.wave()}>
            <WaveIcon />
          </button>
          {canPhotograph && (
            <button type="button" className="sky-button sky-camera" aria-label="Take the photo" onClick={() => photoRef.current()}>
              <CameraIcon />
            </button>
          )}
          {isPhone && <Power value={hud.throttle} onChange={(v) => gameRef.current && (gameRef.current.hands.throttle = v)} />}
        </div>
      )}
    </div>
  );
}

const NAMES: Record<number, string> = { 0: 'N', 90: 'E', 180: 'S', 270: 'W' };

/** Heading, speed, height and fuel. */
function Dials({ hud }: { hud: Hud }) {
  const marks = [];
  for (let d = Math.ceil((hud.heading - 48) / 10) * 10; d <= hud.heading + 48; d += 10) {
    const whole = ((d % 360) + 360) % 360;
    marks.push({ d, x: d - hud.heading, text: whole % 30 === 0 ? (NAMES[whole] ?? String(whole)) : '' });
  }
  const t = hud.target;
  const at = t ? clamp(t.turn, -46, 46) : 0;
  return (
    <>
      <div className="sky-tape">
        <div className="sky-marks">
          {marks.map((m) => (
            <span key={m.d} data-long={m.text !== ''} style={{ left: `${50 + m.x * 1.04}%` }}>
              {m.text}
            </span>
          ))}
        </div>
        <b>{String(Math.round(hud.heading / 10) * 10 === 0 ? 360 : Math.round(hud.heading / 10) * 10).padStart(3, '0')}</b>
        {t && (
          <p className="sky-target" style={{ left: `${50 + at * 1.04}%` }} data-side={turn(0, t.turn) < -46 ? 'left' : t.turn > 46 ? 'right' : 'ahead'}>
            <i />
            <span>
              {t.name} {t.far < 950 ? `${Math.round(t.far / 50) * 50} m` : `${(t.far / 1000).toFixed(1)} km`}
            </span>
          </p>
        )}
      </div>
      <div className="sky-dial sky-speed">
        <b>{Math.round(hud.speed / 5) * 5}</b>
        <small>km/h</small>
        <div className="sky-fuel" data-low={hud.fuel < 0.2} role="meter" aria-label="Fuel" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(hud.fuel * 100)}>
          <i style={{ transform: `scaleX(${hud.fuel})` }} />
        </div>
        <small>Fuel</small>
      </div>
      <div className="sky-dial sky-height">
        <b>{Math.round(hud.height / 10) * 10}</b>
        <small>metres</small>
      </div>
    </>
  );
}

/** The power lever for a thumb. */
function Power({ value, onChange }: { value: number; onChange: (value: number) => void }) {
  const slide = (e: React.PointerEvent<HTMLDivElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    onChange(clamp(1 - (e.clientY - box.top - 18) / (box.height - 36)));
  };
  return (
    <div
      className="sky-power"
      role="slider"
      aria-label="Power"
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(value * 100)}
      tabIndex={0}
      onPointerDown={(e) => {
        e.currentTarget.setPointerCapture(e.pointerId);
        slide(e);
      }}
      onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && slide(e)}
    >
      <i style={{ bottom: `calc(${value} * (100% - 36px))` }} />
    </div>
  );
}

const TrailIcon = () => (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true">
    <path d="M3 17c5 2 9-1 8-6s-7-3-5 1 9 4 14-3" />
    <path d="M17 6.5l4 1.8-2.6 3.4" strokeLinejoin="round" />
  </svg>
);

const WaveIcon = () => (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <path d="M3.5 16.5 20.5 7.5" />
    <circle cx="12" cy="12" r="2.6" fill="currentColor" />
    <path d="M3.5 10.5v-3h3M20.5 13.5v3h-3" />
  </svg>
);

const CameraIcon = () => (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinejoin="round" aria-hidden="true">
    <path d="M4 8h3l2-3h6l2 3h3v11H4z" />
    <circle cx="12" cy="13" r="3.5" />
  </svg>
);

export function createSkyResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'contrail-sky' ? SkyNode : undefined);
}
