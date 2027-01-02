import './powder.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { EyesProblem } from './body/eyes';
import { riderColor } from './colors';
import { Controls, type Look, type Way } from './controls';
import type { Mountain } from './mountain';
import { savePhoto } from './photo';
import { Play, type Hud, type Photo, type RiderInfo } from './play';
import { QUALITY, Stage } from './scene/stage';
import { Sounds } from './sounds';

const START: Hud = { phase: 'show', countdown: 0, time: 0, kmh: 0, gates: 0, gatesSeen: 0, place: 0, riding: 1, cheer: '', cheerNo: 0 };

const HOW: Record<Way, string> = {
  body: 'Lean to carve. Crouch for speed. Straighten quickly to jump. Arms out to spin.',
  keys: 'Left and right to carve. Down for speed. Space to jump. Left or right in the air to spin.',
  touch: 'Slide left and right to carve. Pull down for speed. Flick up to jump.',
  tilt: 'Tilt to carve. Tap to jump. Pull down for speed.',
};

const HINTS: Record<Look['hint'], string> = {
  nobody: 'Step in front of the camera',
  back: 'Step back until your hips are in the picture',
  still: 'Stand straight and still',
  none: '',
};

const PROBLEMS: Record<EyesProblem, string> = {
  denied: 'The camera is not allowed. Allow it in the browser and press Stand up again, or play without it.',
  missing: 'No camera was found. Play without it.',
  broken: 'Body steering did not start on this device. Play without it.',
};

const hasFinger = () => typeof matchMedia === 'function' && matchMedia('(pointer: coarse)').matches;

const show = (seconds: number) => {
  const minutes = Math.floor(seconds / 60);
  const rest = (seconds - minutes * 60).toFixed(2);
  return minutes > 0 ? `${minutes}:${rest.padStart(5, '0')}` : rest;
};

const ordinal = (n: number) => `${n}${n % 100 >= 11 && n % 100 <= 13 ? 'th' : (['th', 'st', 'nd', 'rd'][n % 10] ?? 'th')}`;

const SlopeView = memo(function SlopeView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const figureRef = useRef<HTMLCanvasElement>(null);
  const playRef = useRef<Play | null>(null);
  const controlsRef = useRef<Controls | null>(null);
  const soundsRef = useRef<Sounds | null>(null);
  const colorRef = useRef('#e8215b');
  const startRef = useRef<() => void>(() => undefined);
  const [hud, setHud] = useState<Hud>(START);
  const [way, setWay] = useState<Way>('keys');
  const [camera, setCamera] = useState<'off' | 'asking' | 'loading' | 'on'>('off');
  const [look, setLook] = useState<Look>({ phase: 'looking', progress: 0, hint: 'nobody' });
  const [problem, setProblem] = useState('');
  const [photo, setPhoto] = useState<Photo | null>(null);
  const [isPhone] = useState(hasFinger);

  const props = node?.props ?? {};
  const mountainText = String(props.mountain ?? '');
  const ridersText = String(props.riders ?? '[]');
  const me = Number(props.me ?? 0);
  const place = Number(props.place ?? 0);
  const isBest = props.isBest === true;
  const isMenuOpen = props.isMenuOpen === true;
  const tellId = String(props.tellId ?? '');
  const mountain = useMemo(() => (mountainText ? (JSON.parse(mountainText) as Mountain) : null), [mountainText]);
  const riders = useMemo(() => JSON.parse(ridersText) as RiderInfo[], [ridersText]);
  const mine = riders.find((r) => r.client === me);
  const { client } = context;

  const tell = useCallback((what: string) => context.dispatchAction(tellId, what), [context, tellId]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    if (!client) return;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let stage: Stage;
    try {
      stage = new Stage(canvas, hasFinger() ? QUALITY.light : QUALITY.full, isCalm);
    } catch (e) {
      console.warn('The mountain can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const controls = new Controls(canvas, () => figureRef.current, () => colorRef.current);
    const sounds = new Sounds();
    const play = new Play(client, stage, controls);
    play.sounds = sounds;
    play.onHud = setHud;
    play.onPhoto = setPhoto;
    controls.onLook = (l) => setLook({ phase: l.phase, progress: l.progress, hint: l.hint });
    controls.onHandsUp = () => startRef.current();
    [playRef.current, controlsRef.current, soundsRef.current] = [play, controls, sounds];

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
      play.frame(performance.now() / 1000, dt);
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
      sounds.close();
      controls.close();
      play.close();
      playRef.current = null;
    };
  }, [client]);

  useEffect(() => {
    playRef.current?.setPeople(me, riders);
    const color = riders.find((r) => r.client === me)?.color ?? 0;
    colorRef.current = riderColor(color);
  }, [me, riders]);

  useEffect(() => {
    if (mountain) playRef.current?.open(mountain);
  }, [mountain, client]);

  // Ghosts are sent when the slope is there to receive them
  const openRef = useRef<unknown>(null);
  useEffect(() => {
    if (!client || !tellId || openRef.current === client) return;
    openRef.current = client;
    tell('open');
  }, [client, tellId, tell]);

  const isReady = way !== 'body' || (camera === 'on' && look.phase === 'ready');
  const start = useCallback(() => {
    if (mine?.stage !== 'watching' || isMenuOpen) return;
    setPhoto(null);
    setProblem('');
    tell('ready');
  }, [mine?.stage, isMenuOpen, tell]);

  useEffect(() => {
    startRef.current = start;
  }, [start]);

  // Somebody who has been seen standing up is far from the computer, so the start comes by itself
  const hasStartedRef = useRef(false);
  useEffect(() => {
    if (camera === 'on' && look.phase === 'ready' && !hasStartedRef.current) {
      hasStartedRef.current = true;
      start();
    }
  }, [camera, look.phase, start]);

  const standUp = async () => {
    setWay('body');
    setProblem('');
    setLook({ phase: 'looking', progress: 0, hint: 'nobody' });
    setCamera('asking');
    hasStartedRef.current = false;
    controlsRef.current?.stopTilt();
    const wrong = await controlsRef.current?.standUp(() => setCamera((now) => (now === 'asking' ? 'loading' : now)));
    if (wrong) {
      setProblem(PROBLEMS[wrong]);
      sitDown();
    } else setCamera((now) => (now === 'off' ? now : 'on'));
  };

  const sitDown = () => {
    controlsRef.current?.sitDown();
    setCamera('off');
    setWay(isPhone ? 'touch' : 'keys');
  };

  const rideWith = async (by: 'hand' | 'tilt') => {
    if (camera !== 'off') sitDown();
    if (by === 'tilt') {
      if (await controlsRef.current?.startTilt()) setWay('tilt');
      else {
        setProblem('This phone does not share its tilt. Slide a finger to steer.');
        setWay('touch');
        return;
      }
    } else {
      controlsRef.current?.stopTilt();
      setWay(isPhone ? 'touch' : 'keys');
    }
    start();
  };

  const giveUp = () => {
    playRef.current?.show();
    tell('stop');
  };

  const isAtTop = mine?.stage === 'watching' && (hud.phase === 'show' || hud.phase === 'over');
  const isLooking = camera !== 'off' && look.phase !== 'ready';
  const last = hud.phase === 'over' ? mine?.last : null;
  const canPress = isAtTop && !isMenuOpen;

  return (
    <div className={`powder ${className ?? ''}`}>
      <canvas ref={canvasRef} className="powder-slope" role="img" aria-label={mountain ? `A snowboarder on ${mountain.name}` : 'A snowboarder on a mountain'} />

      <p className="powder-blank">This browser can not draw the mountain. Try another browser.</p>

      {(hud.phase === 'count' || hud.phase === 'ride') && (
        <>
          <div className="powder-clock" aria-hidden="true">
            <b>{show(hud.time)}</b>
            {hud.place > 0 && <span>{`${ordinal(hud.place)} of ${hud.riding}`}</span>}
          </div>
          <div className="powder-speed" aria-hidden="true">
            <b>{hud.kmh}</b> km/h
            <i>{`${hud.gates} of ${mountain?.gates.length ?? 0} gates`}</i>
          </div>
          <button type="button" className="powder-quiet powder-stop" onClick={giveUp}>
            Stop
          </button>
        </>
      )}

      {hud.phase === 'count' && (
        <div className="powder-count">
          {hud.countdown > 3.4 ? <b className="powder-wait">{`Others can join for ${Math.ceil(hud.countdown - 3)} s`}</b> : hud.countdown > 0 && <b key={Math.ceil(hud.countdown)}>{Math.min(3, Math.ceil(hud.countdown))}</b>}
          <p>{HOW[way]}</p>
        </div>
      )}

      {hud.phase === 'ride' && hud.cheer && (
        <div className="powder-cheer" key={hud.cheerNo} role="status">
          {hud.cheer}
        </div>
      )}

      {camera !== 'off' && (
        <div className={isLooking ? 'powder-mirror powder-mirror-large' : 'powder-mirror'}>
          <canvas ref={figureRef} width={isLooking ? 480 : 240} height={isLooking ? 360 : 180} aria-hidden="true" />
          {isLooking && (
            <>
              <b role="status">{camera === 'asking' ? 'Allow the camera' : camera === 'loading' ? 'Getting ready' : HINTS[look.hint]}</b>
              <div className="powder-progress">
                <i style={{ width: `${look.progress * 100}%` }} />
              </div>
              <small>The camera picture stays on this device.</small>
              <button type="button" className="powder-quiet" onClick={sitDown}>
                Cancel
              </button>
            </>
          )}
          {!isLooking && look.hint === 'nobody' && <b role="status">Step back into the picture</b>}
        </div>
      )}

      {last && (
        <section className="powder-result" aria-label="Your ride">
          <p>{isBest ? 'Your best yet' : 'You made it down'}</p>
          <h2>{show(last.time)}</h2>
          <ul>
            {isBest && place > 0 && <li>{`${ordinal(place)} on ${mountain?.name}`}</li>}
            <li>{`${last.gates} of ${mountain?.gates.length} gates`}</li>
            {last.longestAir > 0.5 && <li>{`${last.longestAir.toFixed(1)} s of air`}</li>}
            {last.halfTurns > 0 && <li>{`${last.halfTurns * 180}° spin`}</li>}
          </ul>
          {photo && <PhotoCard photo={photo} onSave={() => void savePhoto(photo.image, mountain?.name ?? 'Powder', `${photo.air.toFixed(1)} s of air, down in ${show(last.time)}`)} />}
        </section>
      )}

      {canPress && !isLooking && (
        <div className="powder-start">
          {problem && <p role="alert">{problem}</p>}
          {last && isReady && way === 'body' && <p>Hold both arms up to ride again</p>}
          <div>
            {last ? (
              <button type="button" className="powder-main" onClick={start}>
                Again
              </button>
            ) : (
              <button type="button" className="powder-main" onClick={() => void standUp()}>
                Stand up
              </button>
            )}
            {last && way !== 'body' && (
              <button type="button" className="powder-quiet" onClick={() => void standUp()}>
                Stand up
              </button>
            )}
            {(!last || way === 'body') && (
              <button type="button" className="powder-quiet" onClick={() => void rideWith('hand')}>
                {isPhone ? 'Use a finger' : 'Use the keys'}
              </button>
            )}
            {isPhone && way !== 'tilt' && (
              <button type="button" className="powder-quiet" onClick={() => void rideWith('tilt')}>
                Tilt the phone
              </button>
            )}
          </div>
          {!last && !problem && <p>You steer with your body, and your camera sees how you move. The camera picture stays on this device.</p>}
        </div>
      )}
    </div>
  );
});

function PhotoCard({ photo, onSave }: { photo: Photo; onSave: () => void }) {
  const url = useMemo(() => URL.createObjectURL(photo.image), [photo.image]);
  useEffect(() => () => URL.revokeObjectURL(url), [url]);
  return (
    <figure>
      <img src={url} alt="Your biggest jump" />
      <button type="button" className="powder-quiet" onClick={onSave}>
        Save the picture
      </button>
    </figure>
  );
}

export function createSlopeResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'powder-slope' ? SlopeView : undefined);
}
