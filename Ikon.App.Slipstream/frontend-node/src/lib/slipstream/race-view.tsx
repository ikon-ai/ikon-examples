import './slipstream.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Game, type Hud, type Screen, type TileHud } from './game';
import type { Pedal } from './hands';
import { outlineOf } from './map-view';
import { QUALITY, Stage } from './scene/stage';
import { CAR_COLORS, isLight, ordinal, showTime, type SeatInfo, type Track } from './track';
import { WheelView } from './wheel-view';

const EMPTY: Hud = { tiles: [], time: -9, order: [], dots: [], ghost: null, isUsed: false };

const hasFinger = () => matchMedia('(pointer: coarse)').matches;

const RaceNode = memo(function RaceNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const trackText = String(props.track ?? '');
  const seatsText = String(props.seats ?? '[]');
  const track = useMemo(() => (trackText ? (JSON.parse(trackText) as Track) : null), [trackText]);
  const seats = useMemo(() => JSON.parse(seatsText) as SeatInfo[], [seatsText]);
  const openId = String(props.openId ?? '');
  const { client } = context;

  const isLettered = useLetters();
  const isShown = Boolean(client && track && isLettered);

  // The server tells a page about the race once the page can hear it. The view below listens by then, because React runs its effects before this one
  const toldRef = useRef<unknown>(null);
  useEffect(() => {
    if (!isShown || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [isShown, client, openId, context]);

  if (!client || !track || !isLettered) return null;
  const shared = { client, track, seats, me: Number(props.me ?? 0), phase: String(props.phase), race: Number(props.race ?? 0), laps: Number(props.laps ?? 3) };
  return props.screen === 'wheel' ? <WheelView {...shared} /> : <RaceView {...shared} screen={props.screen as Screen} isMenuOpen={props.isMenuOpen === true} />;
});

/** The names on the cars are drawn once, so they wait a moment for the letters to arrive. */
function useLetters() {
  const [isThere, setIsThere] = useState(false);
  useEffect(() => {
    const late = setTimeout(() => setIsThere(true), 1500);
    // Without them the names are drawn in the letters of the browser
    void Promise.allSettled([document.fonts.load('800 44px Saira'), document.fonts.load('900 92px Saira')]).then(() => setIsThere(true));
    return () => clearTimeout(late);
  }, []);
  return isThere;
}

export interface RaceProps {
  client: ConstructorParameters<typeof Game>[0];
  track: Track;
  seats: SeatInfo[];
  me: number;
  phase: string;
  race: number;
  laps: number;
}

function RaceView({ client, track, seats, me, phase, race, laps, screen, isMenuOpen }: RaceProps & { screen: Screen; isMenuOpen: boolean }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const gameRef = useRef<Game | null>(null);
  const [hud, setHud] = useState(EMPTY);
  const [isPhone, setIsPhone] = useState(hasFinger);

  // A computer with a touch screen shows its buttons at the first touch, and hides them at the first key
  useEffect(() => {
    const touch = (e: PointerEvent) => e.pointerType === 'touch' && setIsPhone(true);
    const key = (e: KeyboardEvent) => e.key.startsWith('Arrow') && setIsPhone(false);
    window.addEventListener('pointerdown', touch);
    window.addEventListener('keydown', key);
    return () => {
      window.removeEventListener('pointerdown', touch);
      window.removeEventListener('keydown', key);
    };
  }, []);

  useEffect(() => {
    const canvas = canvasRef.current!;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let stage: Stage;
    try {
      stage = new Stage(canvas, hasFinger() ? QUALITY.light : QUALITY.full, isCalm);
    } catch (e) {
      console.warn('The race can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const game = new Game(client, stage, isCalm);
    game.onHud = setHud;
    gameRef.current = game;
    const fit = () => stage.resize(canvas.clientWidth, canvas.clientHeight);
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    fit();
    let last = performance.now();
    let frame = requestAnimationFrame(function tick() {
      frame = requestAnimationFrame(tick);
      const now = performance.now();
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      game.frame(now / 1000, dt);
    });
    const wake = () => game.sounds.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      game.close();
      gameRef.current = null;
    };
  }, [client]);

  useEffect(() => {
    gameRef.current?.open(track, laps);
  }, [client, track, laps]);

  useEffect(() => {
    gameRef.current?.set(seats, me, screen, phase, race, isMenuOpen);
  }, [client, track, laps, seats, me, screen, phase, race, isMenuOpen]);

  const isRacing = phase === 'racing';
  const mine = seats.find((s) => s.client === me && s.driver === 'screen');
  const isWhole = hud.tiles.length === 1;
  const count = Math.ceil(-hud.time);

  return (
    <div className="slip" data-fingers={isPhone}>
      <canvas ref={canvasRef} className="slip-canvas" role="img" aria-label={`Race cars on ${track.name}`} />
      <p className="slip-broken">This browser can not draw the race. Try another browser.</p>
      {isRacing && isWhole && hud.tiles[0].seat >= 0 && <Own hud={hud} tile={hud.tiles[0]} seats={seats} laps={laps} track={track} />}
      {isRacing && !isWhole && hud.tiles.map((tile) => <Tile key={`${tile.x} ${tile.y}`} tile={tile} seats={seats} laps={laps} />)}
      {isRacing && (hud.tiles.length === 0 || hud.tiles.some((t) => t.seat < 0)) && <Tower order={hud.order} seats={seats} tile={hud.tiles.find((t) => t.seat < 0)} />}
      {isRacing && hud.time < 0 && hud.time > -3 && (
        <p key={count} className="slip-count" aria-live="assertive">
          {count}
        </p>
      )}
      {isRacing && hud.time >= 0 && hud.time < 1.1 && <p className="slip-count slip-go">Go!</p>}
      {isRacing && mine && !hud.isUsed && hud.time > -3.6 && !hud.tiles[0]?.isDone && (
        <p className="slip-hint">{isPhone ? 'Touch the screen to take the wheel' : 'Press an arrow key to take the wheel'}</p>
      )}
      {isRacing && mine && isPhone && !isMenuOpen && <Fingers game={gameRef} />}
      {isRacing && mine && !isPhone && hud.isUsed && hud.time < 9 && <p className="slip-keys">Arrows to drive. Space to boost. In a corner, hold gas and brake to drift.</p>}
    </div>
  );
}

function Plate({ seat }: { seat: number }) {
  return (
    <span className="slip-plate" style={{ background: CAR_COLORS[seat], color: isLight(seat) ? '#0B2523' : '#FFFFFF' }}>
      {seat + 1}
    </span>
  );
}

/** The boost that is saved up. It fills in the tow and in a slide. */
export function Boost({ value, draft, isOn }: { value: number; draft: number; isOn: boolean }) {
  return (
    <div className="slip-boost" data-on={isOn} data-tow={draft > 0.3} role="meter" aria-label="Boost" aria-valuenow={Math.round(value * 100)} aria-valuemin={0} aria-valuemax={100}>
      <i style={{ transform: `scaleX(${value})` }} />
    </div>
  );
}

function Own({ hud, tile, seats, laps, track }: { hud: Hud; tile: TileHud; seats: SeatInfo[]; laps: number; track: Track }) {
  const at = hud.order.indexOf(tile.seat);
  const from = Math.max(0, Math.min(at - 1, hud.order.length - 4));
  return (
    <>
      <div className="slip-place">
        <b>
          {tile.place}
          <small>{ordinal(tile.place).slice(-2)}</small>
        </b>
        <span>{tile.lap === laps ? 'Last lap' : `Lap ${tile.lap} of ${laps}`}</span>
        <ol>
          {hud.order.slice(from, from + 4).map((seat, i) => (
            <li key={seat} data-me={seat === tile.seat}>
              <em>{from + i + 1}</em>
              <Plate seat={seat} />
              {seats[seat]?.name}
            </li>
          ))}
        </ol>
      </div>
      <div className="slip-dash">
        <p className="slip-tow" data-on={tile.draft > 0.3 && !tile.isBoosting}>
          Slipstream
        </p>
        <Boost value={tile.boost} draft={tile.draft} isOn={tile.isBoosting} />
        <b>
          {tile.kmh}
          <small>km/h</small>
        </b>
        <span>
          {showTime(Math.max(0, hud.time))}
          {hud.ghost !== null && <i data-ahead={hud.ghost < 0}>{`${hud.ghost < 0 ? '−' : '+'}${Math.abs(hud.ghost).toFixed(1)}`}</i>}
        </span>
      </div>
      <MiniMap hud={hud} track={track} me={tile.seat} />
    </>
  );
}

function MiniMap({ hud, track, me }: { hud: Hud; track: Track; me: number }) {
  const { path, box } = useMemo(() => outlineOf(track.points.flatMap((p) => [p.x, p.z]), 40), [track]);
  return (
    <svg className="slip-minimap" viewBox={box} aria-hidden="true">
      <path d={path} fill="none" stroke="rgba(9,38,36,0.55)" strokeWidth="26" />
      <path d={path} fill="none" stroke="#FFF6EA" strokeWidth="12" />
      {[...hud.order].reverse().map((seat) => (
        <circle key={seat} cx={-hud.dots[seat * 2]} cy={-hud.dots[seat * 2 + 1]} r={seat === me ? 24 : 15} fill={CAR_COLORS[seat]} stroke={seat === me ? '#FFFFFF' : '#12312E'} strokeWidth={seat === me ? 8 : 4} />
      ))}
    </svg>
  );
}

function Tile({ tile, seats, laps }: { tile: TileHud; seats: SeatInfo[]; laps: number }) {
  const style = { left: `${tile.x * 100}%`, top: `${tile.y * 100}%`, width: `${tile.w * 100}%`, height: `${tile.h * 100}%` };
  return (
    <div className="slip-tile" style={style}>
      {tile.seat >= 0 && (
        <div className="slip-tile-bar" style={{ borderColor: CAR_COLORS[tile.seat] }}>
          <b>{ordinal(tile.place)}</b>
          <Plate seat={tile.seat} />
          <span>{seats[tile.seat]?.name}</span>
          <Boost value={tile.boost} draft={tile.draft} isOn={tile.isBoosting} />
          <em>{tile.lap === laps ? 'Last lap' : `Lap ${tile.lap}`}</em>
        </div>
      )}
    </div>
  );
}

/** Everybody's place, as on television. */
function Tower({ order, seats, tile }: { order: number[]; seats: SeatInfo[]; tile?: TileHud }) {
  const isSmall = !!tile && tile.w < 1;
  return (
    <ol className="slip-tower" data-small={isSmall} style={tile ? { left: `calc(${tile.x * 100}% + ${isSmall ? 10 : 24}px)`, top: `calc(${tile.y * 100}% + ${isSmall ? 10 : 24}px)` } : undefined}>
      {order.map((seat, i) => (
        <li key={seat} data-person={seats[seat]?.driver !== 'computer'}>
          <em>{i + 1}</em>
          <Plate seat={seat} />
          {seats[seat]?.name}
        </li>
      ))}
    </ol>
  );
}

/** Driving with fingers: the left thumb slides to steer, and the right one has the buttons. The gas is always on. */
function Fingers({ game }: { game: React.RefObject<Game | null> }) {
  const startRef = useRef<{ id: number; x: number } | null>(null);
  const [knob, setKnob] = useState<{ x: number; y: number; to: number } | null>(null);
  const reach = 62;

  // Buttons that leave the page while they are held, as at the finish, never hear the finger go
  useEffect(() => () => game.current?.controls.lift(), [game]);
  const move = (e: React.PointerEvent) => {
    const start = startRef.current;
    if (!start || start.id !== e.pointerId) return;
    const to = Math.max(-1, Math.min(1, (e.clientX - start.x) / reach));
    // The middle follows a thumb that slides past the end, so turning back works at once
    if (Math.abs(e.clientX - start.x) > reach) start.x = e.clientX - to * reach;
    game.current?.controls.steer(Math.sign(to) * Math.abs(to) ** 1.35);
    setKnob((k) => k && { ...k, x: start.x, to });
  };
  const end = (e: React.PointerEvent) => {
    if (startRef.current?.id !== e.pointerId) return;
    startRef.current = null;
    game.current?.controls.steer(null);
    setKnob(null);
  };
  const pedal = (name: Pedal) => ({
    onPointerDown: (e: React.PointerEvent) => {
      e.currentTarget.setPointerCapture(e.pointerId);
      if (game.current) game.current.controls.isTouch = true;
      game.current?.controls.press(name, true);
      navigator.vibrate?.(12);
    },
    onPointerUp: () => game.current?.controls.press(name, false),
    onPointerCancel: () => game.current?.controls.press(name, false),
    onContextMenu: (e: React.MouseEvent) => e.preventDefault(),
  });
  return (
    <>
      <div
        className="slip-thumb"
        aria-label="Slide to steer"
        onPointerDown={(e) => {
          e.currentTarget.setPointerCapture(e.pointerId);
          if (game.current) game.current.controls.isTouch = true;
          startRef.current = { id: e.pointerId, x: e.clientX };
          game.current?.controls.steer(0);
          setKnob({ x: e.clientX, y: e.clientY, to: 0 });
        }}
        onPointerMove={move}
        onPointerUp={end}
        onPointerCancel={end}
      >
        {knob && (
          <span className="slip-knob" style={{ left: knob.x, top: knob.y }}>
            <i style={{ transform: `translateX(${knob.to * reach}px)` }} />
          </span>
        )}
      </div>
      <div className="slip-buttons">
        <button type="button" {...pedal('brake')}>
          Brake
        </button>
        <button type="button" {...pedal('drift')}>
          Drift
        </button>
        <button type="button" className="slip-main" {...pedal('boost')}>
          Boost
        </button>
      </div>
    </>
  );
}

export function createRaceResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'slipstream-race' ? RaceNode : undefined);
}
