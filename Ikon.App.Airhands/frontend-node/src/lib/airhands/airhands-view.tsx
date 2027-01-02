import './airhands.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { fromBase64, personColor, RAW, type Finish } from './finish';
import { Eyes, type EyesProblem } from './hands/eyes';
import { Play, type Hud, type Mode } from './play';
import { Stage, type Exhibit, type Layout } from './scene/stage';
import { Sounds } from './sounds';

interface ShownPiece {
  key: string;
  grains: string;
  finish: string;
  label: string;
  note: string;
  color: number;
  isFunniest: boolean;
}

/** What the server tells this page to show (AirhandsNodes.Workshop). */
interface Shop {
  scene: 'bench' | 'shelf' | 'piece' | 'visit' | 'results';
  me: number;
  people: number[];
  lump: number;
  finish: string;
  finishNo: number;
  stage: 'none' | 'shaping' | 'guessing' | 'shown';
  subject: string;
  endsInMs: number;
  exhibits: ShownPiece[];
  line: string;
  lineNo: number;
  isMuted: boolean;
  isMenuOpen: boolean;
}

const EMPTY: Shop = { scene: 'bench', me: 0, people: [], lump: 0, finish: '', finishNo: 0, stage: 'none', subject: '', endsInMs: 0, exhibits: [], line: '', lineNo: 0, isMuted: false, isMenuOpen: false };

const PROBLEMS: Record<EyesProblem, string> = {
  denied: "This page may not use the camera. You can allow it in the browser's settings.",
  missing: 'No camera was found on this device.',
  busy: 'The camera could not be opened. Another program may be using it.',
  broken: 'Hands could not be read on this device.',
};

const MODES: { mode: Mode; label: string; how: string }[] = [
  { mode: 'pull', label: 'Pull', how: 'Drag the glass to pull it. Drag beside it to turn it.' },
  { mode: 'press', label: 'Press', how: 'Hold on the glass to press it in.' },
  { mode: 'cut', label: 'Cut', how: 'Stroke across the glass to cut it in two.' },
];

const LAYOUTS: Record<Shop['scene'], Layout> = { bench: 'one', shelf: 'shelf', piece: 'one', visit: 'one', results: 'row' };

const hasFinger = () => typeof matchMedia === 'function' && matchMedia('(pointer: coarse)').matches;

interface Hook {
  play(name: string): boolean;
  stats(): ReturnType<Play['stats']>;
  state(): ReturnType<Play['state']>;
  wake(): void;
}

const WorkshopView = memo(function WorkshopView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const labelsRef = useRef<HTMLDivElement>(null);
  const playRef = useRef<Play | null>(null);
  const stageRef = useRef<Stage | null>(null);
  const soundsRef = useRef<Sounds | null>(null);
  const eyesRef = useRef<Eyes | null>(null);
  const shopRef = useRef<Shop>(EMPTY);
  const deadlineRef = useRef(0);
  const [hud, setHud] = useState<Hud>({ isDemo: true, hands: 0, pieces: 1 });
  const [camera, setCamera] = useState<'off' | 'asking' | 'loading' | 'on'>('off');
  const [problem, setProblem] = useState('');
  const [mode, setMode] = useState<Mode>('pull');
  const [left, setLeft] = useState(0);
  const [isPhone] = useState(hasFinger);

  const props = node?.props ?? {};
  const shopText = String(props.shop ?? '');
  const tellId = String(props.tellId ?? '');
  const shop = useMemo(() => (shopText ? (JSON.parse(shopText) as Shop) : EMPTY), [shopText]);
  const { client } = context;
  const tell = useCallback((what: string) => context.dispatchAction(tellId, what), [context, tellId]);

  useEffect(() => {
    shopRef.current = shop;
  }, [shop]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    if (!client) return;
    let stage: Stage;
    try {
      stage = new Stage(canvas, hasFinger());
    } catch (e) {
      console.warn('The workshop can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const sounds = new Sounds();
    const play = new Play(client, stage, shopRef.current.me);
    play.sounds = sounds;
    play.onHud = setHud;
    [playRef.current, stageRef.current, soundsRef.current] = [play, stage, sounds];
    const hook: Hook = { play: (name) => play.playFilm(name), stats: () => play.stats(), state: () => play.state(), wake: () => play.wake() };
    // For checks from outside the page: plays made-up hands and reads how the glass and the page are doing
    (window as unknown as { airhands?: Hook }).airhands = hook;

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
      play.frame(now / 1000, dt);
      const labels = labelsRef.current;
      if (labels) {
        for (const place of stage.places()) {
          const label = labels.querySelector<HTMLElement>(`[data-key="${place.key}"]`);
          if (label) label.style.transform = `translate(${Math.round(place.x)}px, ${Math.round(place.y)}px) translateX(-50%)`;
        }
      }
    };
    frame = requestAnimationFrame(tick);
    const wake = () => sounds.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      eyesRef.current?.close();
      eyesRef.current = null;
      sounds.close();
      play.close();
      stage.dispose();
      playRef.current = stageRef.current = null;
      delete (window as unknown as { airhands?: Hook }).airhands;
    };
  }, [client]);

  const peopleKey = shop.people.join(',');
  useEffect(() => {
    playRef.current?.setPeople(shop.me, new Map(peopleKey.split(',').filter(Boolean).map((seat) => [Number(seat), Number(seat)])));
  }, [shop.me, peopleKey, client]);

  useEffect(() => {
    playRef.current?.setLump(shop.lump);
  }, [shop.lump, client]);

  // Somebody who watches sees the lump the others are shaping, not the first screen's show
  useEffect(() => {
    if (shop.me < 0 && shopText) playRef.current?.wake();
  }, [shop.me, shopText, client]);

  const exhibitsKey = shop.exhibits.map((e) => e.key).join(',');
  useEffect(() => {
    const shown = shopRef.current;
    playRef.current?.setBench(shown.scene === 'bench');
    const exhibits = shown.exhibits.map((e): Exhibit => ({ key: e.key, grains: fromBase64(e.grains), finish: JSON.parse(e.finish) as Finish }));
    stageRef.current?.show(shown.scene === 'bench' ? [] : exhibits, LAYOUTS[shown.scene]);
  }, [shop.scene, exhibitsKey, client]);

  const shownFinishRef = useRef(-1);
  useEffect(() => {
    const play = playRef.current;
    if (!play) return;
    const isNew = shownFinishRef.current >= 0 && shop.finishNo !== shownFinishRef.current;
    shownFinishRef.current = shop.finishNo;
    play.setFinish(shop.finish ? (JSON.parse(shop.finish) as Finish) : RAW, isNew);
    if (isNew && shop.finish && (JSON.parse(shop.finish) as Finish).color !== RAW.color) soundsRef.current?.glaze();
  }, [shop.finish, shop.finishNo, client]);

  useEffect(() => {
    if (soundsRef.current) soundsRef.current.isMuted = shop.isMuted;
  }, [shop.isMuted, client]);

  // A challenge puts everybody's hands on their own lump at once, and its clock runs here between the server's words
  useEffect(() => {
    if (shop.stage !== 'shaping') return;
    playRef.current?.wake();
    deadlineRef.current = performance.now() + shop.endsInMs;
    const show = () => setLeft(Math.max(0, Math.ceil((deadlineRef.current - performance.now()) / 1000)));
    show();
    const timer = setInterval(show, 250);
    return () => clearInterval(timer);
  }, [shop.stage, shop.endsInMs]);

  const stopCamera = useCallback(() => {
    eyesRef.current?.close();
    eyesRef.current = null;
    playRef.current?.setCamera(false);
    setCamera('off');
  }, []);

  const startCamera = async () => {
    const play = playRef.current;
    if (!play || camera !== 'off') return;
    setProblem('');
    setCamera('asking');
    const eyes = new Eyes((sight) => play.see(sight));
    eyesRef.current = eyes;
    const wrong = await eyes.open(() => setCamera((now) => (now === 'asking' ? 'loading' : now)));
    if (eyesRef.current !== eyes) return;
    if (wrong) {
      eyesRef.current = null;
      setCamera('off');
      play.wake();
      setProblem(`${PROBLEMS[wrong]} ${isPhone ? 'You can shape the glass with a finger.' : 'You can shape the glass with the mouse.'}`);
      return;
    }
    play.setCamera(true);
    setCamera('on');
  };

  const choose = (next: Mode) => {
    setMode(next);
    if (playRef.current) playRef.current.mode = next;
  };

  const onDown = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    const [x, y] = [e.clientX - box.left, e.clientY - box.top];
    if (shop.isMenuOpen) return;
    if (shop.scene === 'shelf') {
      const key = stageRef.current?.pick(x, y);
      if (key) tell(`pick:${key}`);
      return;
    }
    if (shop.scene !== 'bench' || shop.stage === 'guessing' || shop.me < 0) return;
    e.currentTarget.setPointerCapture(e.pointerId);
    playRef.current?.down(e.pointerId, x, y);
  };

  const onMove = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    playRef.current?.move(e.pointerId, e.clientX - box.left, e.clientY - box.top);
  };

  const isBench = shop.scene === 'bench';
  const isFree = isBench && shop.stage === 'none';
  const isShaping = isBench && shop.stage === 'shaping';
  const isWatching = shop.me < 0;
  const canShape = (isFree || isShaping) && !isWatching;
  const how = MODES.find((m) => m.mode === mode)!.how;
  const label = isBench ? 'A lump of soft glass floating in a dark workshop' : shop.exhibits.map((e) => e.label).join(', ');

  return (
    <div className={`airhands ${className ?? ''}`}>
      <canvas
        ref={canvasRef}
        className="airhands-room"
        role="img"
        aria-label={label}
        onPointerDown={onDown}
        onPointerMove={onMove}
        onPointerUp={(e) => playRef.current?.up(e.pointerId)}
        onPointerCancel={(e) => playRef.current?.up(e.pointerId)}
        onContextMenu={(e) => e.preventDefault()}
      />
      <p className="airhands-blank">This browser can not draw the workshop. Try another browser.</p>

      {isShaping && (
        <div className="airhands-task" role="status">
          <span>Make</span>
          <b>{shop.subject}</b>
          <i className={left <= 10 ? 'airhands-late' : ''}>{left}</i>
        </div>
      )}
      {isBench && shop.stage === 'guessing' && (
        <div className="airhands-task" role="status">
          <span>Hands off</span>
          <b>Wick is looking</b>
        </div>
      )}
      {shop.scene === 'results' && (
        <div className="airhands-task">
          <span>It was meant to be</span>
          <b>{shop.subject}</b>
        </div>
      )}

      {(shop.scene === 'piece' || shop.scene === 'visit') && shop.exhibits[0] && (
        <div className="airhands-task">
          <b>{shop.exhibits[0].label}</b>
        </div>
      )}

      <div ref={labelsRef} className="airhands-labels" aria-hidden={isBench}>
        {(shop.scene === 'shelf' || shop.scene === 'results') &&
          shop.exhibits.map((e) => (
            <div key={e.key} data-key={e.key} className={`airhands-label ${shop.scene === 'shelf' ? 'airhands-label-small' : ''}`}>
              {e.isFunniest && <em>Funniest</em>}
              <b>{e.label}</b>
              {e.note && (
                <span>
                  <i style={{ background: personColor(e.color) }} />
                  {e.color === shop.me ? 'You' : e.note}
                </span>
              )}
            </div>
          ))}
      </div>

      {isBench && isWatching && (
        <div className="airhands-hands" role="status">
          <b>Eight people are shaping. You are watching.</b>
        </div>
      )}

      {canShape && hud.isDemo && camera === 'off' && (
        <div className="airhands-start">
          <div>
            <button type="button" className="airhands-main" onClick={() => void startCamera()}>
              Use my hands
            </button>
            <button type="button" className="airhands-quiet" onClick={() => playRef.current?.wake()}>
              {isPhone ? 'Use a finger' : 'Use the mouse'}
            </button>
          </div>
          <p>Your camera sees your hands. Its picture never leaves this device.</p>
        </div>
      )}

      {canShape && camera !== 'off' && (
        <div className="airhands-hands" role="status">
          <b>{camera === 'asking' ? 'Allow the camera' : camera === 'loading' ? 'Getting ready' : hud.hands === 0 ? 'Hold your hands up' : 'Pinch to pull. Press with a palm. Chop to cut.'}</b>
          <small>The camera picture never leaves this device.</small>
          <button type="button" className="airhands-quiet airhands-small" onClick={stopCamera}>
            Stop the camera
          </button>
        </div>
      )}

      {canShape && !hud.isDemo && camera === 'off' && (
        <div className="airhands-tools">
          {problem && <p role="alert">{problem}</p>}
          <div role="group" aria-label="What a drag does">
            {MODES.map((m) => (
              <button key={m.mode} type="button" className={m.mode === mode ? 'airhands-chip airhands-chip-on' : 'airhands-chip'} aria-pressed={m.mode === mode} onClick={() => choose(m.mode)}>
                {m.label}
              </button>
            ))}
            <button type="button" className="airhands-chip airhands-chip-hands" onClick={() => void startCamera()}>
              Use my hands
            </button>
          </div>
          <small>{mode === 'pull' && isPhone ? 'Drag the glass to pull it. Two fingers stretch and twist it.' : how}</small>
        </div>
      )}

      {(isBench || shop.scene === 'results') && shop.line && (
        <div className="airhands-wick" key={shop.lineNo} role="status">
          <svg viewBox="0 0 64 80" aria-hidden="true">
            <path className="airhands-flame" d="M32 4 C40 22 58 34 58 52 A26 26 0 0 1 6 52 C6 38 18 30 22 18 C26 26 30 22 32 4 Z" />
            <path className="airhands-core" d="M32 34 C38 44 46 50 46 58 A14 14 0 0 1 18 58 C18 50 28 46 32 34 Z" />
            <circle cx="25" cy="56" r="3.4" />
            <circle cx="39" cy="56" r="3.4" />
          </svg>
          <p>{shop.line}</p>
        </div>
      )}
    </div>
  );
});

export function createWorkshopResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'airhands-workshop' ? WorkshopView : undefined);
}
