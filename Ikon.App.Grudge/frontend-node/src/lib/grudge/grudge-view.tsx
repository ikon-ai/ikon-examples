import './grudge.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { EMPTY, Game, type Hud } from './game';
import type { Deed } from './hands';
import type { Look, Person } from './look';
import { QUALITY, Stage } from './scene/stage';
import { BEATEN, GLOATS, POSES, PREENS } from './snapshot';

const hasFinger = () => matchMedia('(pointer: coarse)').matches;

const GrudgeNode = memo(function GrudgeNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const lookText = String(props.look ?? '');
  const peopleText = String(props.people ?? '[]');
  const look = useMemo(() => (lookText ? (JSON.parse(lookText) as Look) : null), [lookText]);
  const people = useMemo(() => JSON.parse(peopleText) as Person[], [peopleText]);
  const openId = String(props.openId ?? '');
  const { client } = context;

  const toldRef = useRef<unknown>(null);
  useEffect(() => {
    if (!client || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [client, openId, context]);

  if (!client || !look) return null;
  return (
    <GrudgeView
      client={client}
      look={look}
      people={people}
      form={Number(props.form ?? 1)}
      title={String(props.title ?? '')}
      me={Number(props.me ?? 0)}
      line={String(props.line ?? '')}
      isCard={props.isCard === true}
      isMenuOpen={props.isMenuOpen === true}
      isMuted={props.isMuted === true}
    />
  );
});

interface GrudgeProps {
  client: ConstructorParameters<typeof Game>[0];
  look: Look;
  people: Person[];
  form: number;
  title: string;
  me: number;
  line: string;
  isCard: boolean;
  isMenuOpen: boolean;
  isMuted: boolean;
}

function GrudgeView({ client, look, people, form, title, me, line, isCard, isMenuOpen, isMuted }: GrudgeProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const stageRef = useRef<Stage | null>(null);
  const gameRef = useRef<Game | null>(null);
  const [hud, setHud] = useState<Hud>(EMPTY);
  const [isPhone, setIsPhone] = useState(hasFinger);

  // A computer with a touch screen shows its buttons at the first touch, and hides them at the first key
  useEffect(() => {
    const touch = (e: PointerEvent) => e.pointerType === 'touch' && setIsPhone(true);
    const key = (e: KeyboardEvent) => (e.code === 'Space' || e.key.startsWith('Arrow')) && setIsPhone(false);
    window.addEventListener('pointerdown', touch);
    window.addEventListener('keydown', key);
    return () => {
      window.removeEventListener('pointerdown', touch);
      window.removeEventListener('keydown', key);
    };
  }, []);

  useEffect(() => {
    const canvas = canvasRef.current!;
    let stage: Stage;
    try {
      stage = new Stage(canvas, hasFinger() ? QUALITY.light : QUALITY.full, matchMedia('(prefers-reduced-motion: reduce)').matches);
    } catch (e) {
      console.warn('The arena can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const game = new Game(client, stage);
    game.onHud = setHud;
    gameRef.current = game;
    stageRef.current = stage;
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
      stageRef.current = null;
    };
  }, [client]);

  useEffect(() => {
    gameRef.current?.dress(look);
  }, [client, look, form]);

  useEffect(() => {
    gameRef.current?.set(people, me, isCard, line !== '', isMenuOpen, isMuted);
  }, [client, people, me, isCard, line, isMenuOpen, isMuted]);

  const isOver = hud.mode === BEATEN || hud.mode === GLOATS;
  const isPreening = hud.mode === PREENS;
  const has = (what: string) => hud.tried.includes(what);

  const savePicture = async () => {
    const photo = await stageRef.current?.photo(`We beat form ${form}`, `Duke Pomade, ${title}`);
    if (!photo) return;
    const link = document.createElement('a');
    link.href = URL.createObjectURL(photo);
    link.download = `form-${form}.jpg`;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 10_000);
  };

  return (
    <div className="gru" data-fingers={isPhone}>
      <canvas ref={canvasRef} className="gru-canvas" role="img" aria-label="An arena with an enormous, vain creature in the middle" />
      <p className="gru-broken">This browser can not draw the arena. Try another browser.</p>
      {!isCard && (
        <>
          <header className="gru-top" data-over={isOver}>
            <h1>
              Duke Pomade, <span>{title}</span>
            </h1>
            <div className="gru-health" role="meter" aria-label="How much of the Duke's pride is left" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(hud.health * 100)}>
              <i style={{ transform: `scaleX(${hud.health})` }} />
              <b style={{ left: '33.3%' }} />
              <b style={{ left: '66.6%' }} />
              <em>Form {form}</em>
            </div>
            <Falls falls={hud.falls} most={hud.mostFalls} />
          </header>
          {line && (
            <p key={line} className="gru-line" aria-live="polite">
              {line}
            </p>
          )}
          {hud.shout && (
            <p key={hud.shout.id} className="gru-shout" data-kind={hud.shout.kind}>
              {hud.shout.text}
            </p>
          )}
          {hud.mode === POSES && <p className="gru-now">The Duke poses. Everything counts double!</p>}
          {isPreening && hud.isIn && !isMenuOpen && !line && <p className="gru-now">{has('throw') ? "Hit the Duke's hair to begin" : isPhone ? "Hold Throw and hit the Duke's hair" : "Hold the mouse button and hit the Duke's hair"}</p>}
          {hud.isIn && !isOver && !isPhone && !isMenuOpen && (
            <div className="gru-keys">
              {!has('move') && <Key name="WASD">Move</Key>}
              {!has('throw') && <Key name="Click">Throw</Key>}
              {!has('dodge') && <Key name="Space">Dodge</Key>}
            </div>
          )}
          {hud.isIn && !isOver && !isPreening && !isPhone && <Leap charge={hud.charge} />}
          {hud.isIn && !isOver && isPhone && !isMenuOpen && <Fingers game={gameRef} charge={hud.charge} hasMoved={has('move')} />}
        </>
      )}
      {isCard && (
        <>
          <h1 className="gru-card">
            We beat form {form}
            <span>Duke Pomade, {title}</span>
          </h1>
          <button type="button" className="gru-save" onClick={savePicture}>
            Save the picture
          </button>
        </>
      )}
    </div>
  );
}

const Key = ({ name, children }: { name: string; children: string }) => (
  <p>
    <kbd>{name}</kbd> {children}
  </p>
);

/** The falls that are left before he wins. */
function Falls({ falls, most }: { falls: number; most: number }) {
  const left = Math.max(0, most - falls);
  if (most > 8)
    return (
      <p className="gru-falls" aria-label={`${left} falls left`}>
        <i data-gone={false} /> {left}
      </p>
    );
  return (
    <p className="gru-falls" aria-label={`${left} falls left`}>
      {Array.from({ length: most }, (_, i) => (
        <i key={i} data-gone={i >= left} />
      ))}
    </p>
  );
}

/** The leap into his hair. It fills with every hit and every close escape. */
function Leap({ charge }: { charge: number }) {
  return (
    <div className="gru-leap" data-ready={charge >= 1} role="meter" aria-label="Leap" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(charge * 100)}>
      <i style={{ transform: `scaleX(${charge})` }} />
      <span>{charge >= 1 ? 'Press E to grab the hair!' : 'Leap'}</span>
    </div>
  );
}

/** Fighting with fingers: the left thumb moves, and the right one has the buttons. */
function Fingers({ game, charge, hasMoved }: { game: React.RefObject<Game | null>; charge: number; hasMoved: boolean }) {
  const startRef = useRef<{ id: number; x: number; y: number } | null>(null);
  const [knob, setKnob] = useState<{ x: number; y: number; dx: number; dy: number } | null>(null);
  const reach = 52;
  // When the buttons go while a finger is on them, nobody tells that it was lifted
  useEffect(
    () => () => {
      const controls = game.current?.controls;
      controls?.steer(null);
      for (const name of ['dodge', 'throw', 'leap'] as const) controls?.touch(name, false);
    },
    [game],
  );
  const move = (e: React.PointerEvent) => {
    const start = startRef.current;
    if (!start || start.id !== e.pointerId) return;
    let [dx, dy] = [e.clientX - start.x, e.clientY - start.y];
    const far = Math.hypot(dx, dy);
    if (far > reach) {
      // The middle follows a thumb that slides past the edge, so turning back works at once
      start.x += dx * (1 - reach / far);
      start.y += dy * (1 - reach / far);
      dx *= reach / far;
      dy *= reach / far;
    }
    game.current?.controls.steer({ x: dx / reach, y: dy / reach });
    setKnob({ x: start.x, y: start.y, dx, dy });
  };
  const end = (e: React.PointerEvent) => {
    if (startRef.current?.id !== e.pointerId) return;
    startRef.current = null;
    game.current?.controls.steer(null);
    setKnob(null);
  };
  const deed = (name: Deed) => ({
    onPointerDown: (e: React.PointerEvent) => {
      e.currentTarget.setPointerCapture(e.pointerId);
      game.current?.controls.touch(name, true);
      navigator.vibrate?.(10);
    },
    onPointerUp: () => game.current?.controls.touch(name, false),
    onPointerCancel: () => game.current?.controls.touch(name, false),
    onContextMenu: (e: React.MouseEvent) => e.preventDefault(),
  });
  return (
    <>
      <div
        className="gru-thumb"
        aria-label="Slide to move"
        onPointerDown={(e) => {
          e.currentTarget.setPointerCapture(e.pointerId);
          startRef.current = { id: e.pointerId, x: e.clientX, y: e.clientY };
          setKnob({ x: e.clientX, y: e.clientY, dx: 0, dy: 0 });
        }}
        onPointerMove={move}
        onPointerUp={end}
        onPointerCancel={end}
      >
        {!hasMoved && !knob && <span className="gru-slide">Slide to move</span>}
        {knob && (
          <span className="gru-knob" style={{ left: knob.x, top: knob.y }}>
            <i style={{ transform: `translate(${knob.dx}px, ${knob.dy}px)` }} />
          </span>
        )}
      </div>
      <div className="gru-buttons">
        <button type="button" className="gru-b-leap" disabled={charge < 1} {...deed('leap')} style={{ '--full': `${charge * 100}%` } as React.CSSProperties}>
          Leap
        </button>
        <button type="button" className="gru-b-dodge" {...deed('dodge')}>
          Dodge
        </button>
        <button type="button" className="gru-b-throw" {...deed('throw')}>
          Throw
        </button>
      </div>
    </>
  );
}

export function createGrudgeResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'grudge-arena' ? GrudgeNode : undefined);
}
