import './blackout.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState, type ChangeEvent, type PointerEvent as ReactPointerEvent } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { SampleRoom, SHEET, middleOf } from './sample-room';
import { Sounds } from './sounds';
import { clock, readState, type State, type Thing } from './types';

const text = (value: unknown) => (typeof value === 'string' ? value : '');
const count = (value: unknown) => (typeof value === 'number' ? value : 0);

/** The longest side of a photo of the room, and of the picture of one scan. The server makes them smaller still. */
const PHOTO_SIZE = 1280;
const FRAME_SIZE = 720;
const MOST_PHOTOS = 3;

/** If nothing comes back for a scan, the button wakes up again after this long. */
const SCAN_WAIT = 14000;

function pictureOf(source: CanvasImageSource, width: number, height: number, longest: number): string {
  const scale = Math.min(1, longest / Math.max(width, height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(width * scale));
  canvas.height = Math.max(1, Math.round(height * scale));
  canvas.getContext('2d')!.drawImage(source, 0, 0, canvas.width, canvas.height);
  return canvas.toDataURL('image/jpeg', 0.82);
}

/** The camera at the back of the phone, for as long as it is wanted. Its picture stays on this device until a button sends one frame. */
function useCamera(isWanted: boolean) {
  const videoRef = useRef<HTMLVideoElement>(null);
  const [status, setStatus] = useState<'off' | 'ready' | 'failed'>('off');

  useEffect(() => {
    if (!isWanted) return;
    let stream: MediaStream | null = null;
    let isGone = false;
    const fail = () => {
      if (!isGone) setStatus('failed');
    };

    const opening = navigator.mediaDevices?.getUserMedia
      ? navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 720 } }, audio: false })
      : Promise.reject(new Error('This browser has no camera'));

    opening.then((opened) => {
      stream = opened;
      const video = videoRef.current;
      // The page may have moved on while the browser asked for the camera
      if (isGone || !video) {
        opened.getTracks().forEach((track) => track.stop());
        return;
      }
      video.srcObject = opened;
      video.play().then(() => {
        if (!isGone) setStatus('ready');
      }, fail);
    }, fail);

    return () => {
      isGone = true;
      stream?.getTracks().forEach((track) => track.stop());
      setStatus('off');
    };
  }, [isWanted]);

  return { videoRef, status };
}

/** The seconds left, counted down on the page between the server's words. */
function useLeft(state: State): number {
  const [base, setBase] = useState(() => ({ left: state.left, at: performance.now() }));
  const [now, setNow] = useState(() => performance.now());

  // Every new state from the server sets the clock again. The time is read in a timer, because rendering must not read it
  useEffect(() => {
    const timer = setTimeout(() => {
      const at = performance.now();
      setBase({ left: state.left, at });
      setNow(at);
    }, 0);
    return () => clearTimeout(timer);
  }, [state]);

  useEffect(() => {
    if (state.stage !== 'play') return;
    const timer = setInterval(() => setNow(performance.now()), 200);
    return () => clearInterval(timer);
  }, [state.stage]);

  return state.stage === 'play' ? Math.max(0, base.left - Math.max(0, now - base.at) / 1000) : state.left;
}

const RoomView = memo(function RoomView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const stateJson = text(props['state']);
  const state = useMemo(() => readState(stateJson), [stateJson]);
  const actId = text(props['actId']);
  const problem = text(props['problem']);
  const isMenuOpen = props['isMenuOpen'] === true;
  const { stage, lock } = state;

  // The place in the game that this page shows. It goes with every press, so the server can tell a press that was meant for a lock that has opened since
  const momentRef = useRef({ n: 0, at: 0, w: 0, k: false });
  useEffect(() => {
    momentRef.current = { n: state.n, at: state.at, w: lock?.wired.length ?? 0, k: lock?.keypad ?? false };
  }, [state.n, state.at, lock?.wired.length, lock?.keypad]);

  const act = useCallback(
    (what: string, value?: string) => {
      if (actId) context.dispatchAction(actId, JSON.stringify({ t: what, v: value ?? '', ...momentRef.current }));
    },
    [actId, context],
  );

  const soundsRef = useRef<Sounds | null>(null);
  const wake = () => {
    soundsRef.current ??= new Sounds();
    soundsRef.current.wake();
  };
  useEffect(() => () => soundsRef.current?.close(), []);

  const [isTakingPhotos, setIsTakingPhotos] = useState(false);
  const [photos, setPhotos] = useState<{ id: number; url: string }[]>([]);
  const photoIdRef = useRef(0);
  const [picked, setPicked] = useState<number | null>(null);
  const [isScanning, setIsScanning] = useState(false);
  const [code, setCode] = useState('');
  const [lineGone, setLineGone] = useState(0);

  const isPhotoScreen = stage === 'lobby' && isTakingPhotos;
  const isGame = stage === 'play' || stage === 'won' || stage === 'lost';
  const camera = useCamera(isPhotoScreen || (state.isOwn && (isGame || stage === 'found')));
  const isCameraStage = isPhotoScreen || (state.isOwn && (isGame || stage === 'found'));
  const left = useLeft(state);

  // A page without a camera, or whose camera's eye the server has shut, points by tapping a thing in the list
  const taps = !state.isOwn || !state.canLook || camera.status === 'failed';
  const isCameraFailed = camera.status === 'failed';

  useEffect(() => {
    if (isCameraFailed && state.isOwn && stage === 'play' && state.canLook) act('nocam');
  }, [isCameraFailed, state.isOwn, stage, state.canLook, act]);

  // Another game or another room: nothing of the last one stays on the page
  const [seenGame, setSeenGame] = useState(state.n);
  if (seenGame !== state.n) {
    setSeenGame(state.n);
    setPicked(null);
    setIsScanning(false);
    setCode('');
  }

  const [seenStage, setSeenStage] = useState(stage);
  if (seenStage !== stage) {
    setSeenStage(stage);
    // While the photos are looked at they stay here: when the look fails, the person is back at the photo screen and can send them again
    if (stage !== 'lobby' && stage !== 'looking') {
      setIsTakingPhotos(false);
      setPhotos([]);
    }
  }

  useEffect(() => {
    if (stage === 'play') soundsRef.current?.lightsOut();
    if (stage === 'won') soundsRef.current?.lightsOn();
    if (stage === 'lost') soundsRef.current?.lost();
  }, [stage, state.n]);

  // What the last scan or code did: every page of the room sees it
  const flashId = state.flash?.id ?? 0;
  const flashOutcome = state.flash?.outcome ?? '';
  const [seenFlash, setSeenFlash] = useState(flashId);
  if (seenFlash !== flashId) {
    setSeenFlash(flashId);
    setIsScanning(false);
    setPicked(null);
    if (flashOutcome === 'wrong' || flashOutcome === 'solved') setCode('');
  }

  useEffect(() => {
    if (!flashId) return;
    if (flashOutcome === 'wrong') soundsRef.current?.wrong();
    if (flashOutcome === 'right') soundsRef.current?.right();
    if (flashOutcome === 'opened' || flashOutcome === 'solved') soundsRef.current?.open();
  }, [flashId, flashOutcome]);

  // A refusal from the server ends the wait for a scan
  const [seenProblem, setSeenProblem] = useState(problem);
  if (seenProblem !== problem) {
    setSeenProblem(problem);
    if (problem) setIsScanning(false);
  }

  useEffect(() => {
    if (!isScanning) return;
    const timer = setTimeout(() => setIsScanning(false), SCAN_WAIT);
    return () => clearTimeout(timer);
  }, [isScanning]);

  // What the voice said stays on the page for as long as it takes to read
  const lineId = state.line?.id ?? 0;
  const lineLength = state.line?.words.length ?? 0;
  useEffect(() => {
    if (!lineId) return;
    const timer = setTimeout(() => setLineGone(lineId), 3600 + lineLength * 65);
    return () => clearTimeout(timer);
  }, [lineId, lineLength]);

  const whole = Math.ceil(left);
  useEffect(() => {
    if (stage === 'play' && whole <= 60 && whole > 0) soundsRef.current?.tick(whole <= 10);
  }, [whole, stage]);

  // The torch: a hole in the dark that follows the finger, the thing that is picked, or the middle of the camera's picture
  const stageRef = useRef<HTMLDivElement>(null);
  const darkRef = useRef<HTMLDivElement>(null);
  const pointerRef = useRef<{ x: number; y: number; at: number } | null>(null);
  const aimRef = useRef({ picked: null as { x: number; y: number } | null, isCamera: false, isAttract: false, isLow: false });
  const pickedThing = state.things.find((thing) => thing.id === picked) ?? null;

  useEffect(() => {
    aimRef.current = { picked: pickedThing && !isCameraStage ? middleOf(pickedThing.kind) : null, isCamera: isCameraStage, isAttract: stage === 'lobby', isLow: stage === 'play' };
  }, [pickedThing, isCameraStage, stage]);

  useEffect(() => {
    const dark = darkRef.current;
    const stageElement = stageRef.current;
    if (!dark || !stageElement) return;
    let size = stageElement.getBoundingClientRect();
    const observer = new ResizeObserver(() => (size = stageElement.getBoundingClientRect()));
    observer.observe(stageElement);
    const at = { x: size.width / 2, y: size.height / 2 };
    let frame = 0;

    const draw = (now: number) => {
      const { width, height } = size;
      const scale = Math.min(width / SHEET.width, height / SHEET.height);
      const top = (height - SHEET.height * scale) * (aimRef.current.isLow ? 1 : 0.5);
      const onSheet = (point: { x: number; y: number }) => ({ x: (width - SHEET.width * scale) / 2 + point.x * scale, y: top + point.y * scale });
      const seconds = now / 1000;
      const aim = aimRef.current;
      const finger = pointerRef.current;
      const target = aim.isCamera
        ? // A hand never holds a torch quite still
          { x: width / 2 + Math.sin(seconds * 0.9) * 5, y: height * 0.46 + Math.cos(seconds * 1.3) * 4 }
        : finger && now - finger.at < (aim.isAttract ? 2500 : 60000) && !aim.picked
          ? finger
          : aim.picked
            ? onSheet(aim.picked)
            : // Nobody holds the torch: it wanders over the room by itself
              onSheet({ x: 600 + Math.sin(seconds * 0.42) * 470, y: 470 + Math.sin(seconds * 0.67 + 1) * 250 });

      at.x += (target.x - at.x) * 0.16;
      at.y += (target.y - at.y) * 0.16;
      const flicker = 1 + Math.sin(seconds * 23) * 0.006 + Math.sin(seconds * 7.3) * 0.008;
      const radius = Math.min(250, Math.max(118, Math.max(width, height) * 0.21)) * flicker;
      dark.style.setProperty('--x', `${at.x.toFixed(1)}px`);
      dark.style.setProperty('--y', `${at.y.toFixed(1)}px`);
      dark.style.setProperty('--r', `${radius.toFixed(1)}px`);
      frame = requestAnimationFrame(draw);
    };

    frame = requestAnimationFrame(draw);
    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
    };
  }, []);

  const movePointer = (event: ReactPointerEvent<HTMLDivElement>) => {
    const box = event.currentTarget.getBoundingClientRect();
    pointerRef.current = { x: event.clientX - box.left, y: event.clientY - box.top, at: performance.now() };
  };

  const pick = (thing: Thing) => {
    if (stage !== 'play' || !taps) return;
    wake();
    soundsRef.current?.click();
    setPicked(thing.id);
  };

  const scan = () => {
    wake();
    if (stage !== 'play' || isScanning) return;

    if (taps) {
      if (picked === null) return;
      soundsRef.current?.scan();
      act('tap', String(picked));
      return;
    }

    const video = camera.videoRef.current;
    if (!video || camera.status !== 'ready' || video.videoWidth === 0) return;
    soundsRef.current?.scan();
    setIsScanning(true);
    act('scan', pictureOf(video, video.videoWidth, video.videoHeight, FRAME_SIZE));
  };

  const shoot = () => {
    wake();
    const video = camera.videoRef.current;
    if (!video || camera.status !== 'ready' || video.videoWidth === 0 || photos.length >= MOST_PHOTOS) return;
    soundsRef.current?.click();
    const url = pictureOf(video, video.videoWidth, video.videoHeight, PHOTO_SIZE);
    setPhotos((before) => [...before, { id: ++photoIdRef.current, url }]);
  };

  const choose = (event: ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(event.target.files ?? []).slice(0, MOST_PHOTOS - photos.length);
    event.target.value = '';
    files.forEach((file) => {
      const url = URL.createObjectURL(file);
      const image = new Image();
      image.onload = () => {
        const picture = pictureOf(image, image.naturalWidth, image.naturalHeight, PHOTO_SIZE);
        setPhotos((before) => (before.length < MOST_PHOTOS ? [...before, { id: ++photoIdRef.current, url: picture }] : before));
        URL.revokeObjectURL(url);
      };
      image.onerror = () => URL.revokeObjectURL(url);
      image.src = url;
    });
  };

  /** The photos leave this device here, and only here. The page keeps them until a room has come of them. */
  const sendPhotos = () => {
    wake();
    if (photos.length === 0) return;
    photos.forEach((photo) => act('photo', photo.url));
    act('look');
  };

  const press = (digit: string) => {
    wake();
    soundsRef.current?.key();
    setCode((before) => (before.length < 3 ? before + digit : before));
  };

  useEffect(() => {
    if (stage !== 'play' || !lock?.keypad || isMenuOpen) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement) return;
      if (event.key >= '1' && event.key <= '9') setCode((before) => (before.length < 3 ? before + event.key : before));
      if (event.key === 'Backspace') setCode((before) => before.slice(0, -1));
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [stage, lock?.keypad, isMenuOpen]);

  const marked = [...state.opened, ...(lock?.wired ?? [])];
  const nameOf = (id: number) => state.things.find((thing) => thing.id === id)?.label ?? '';
  const isLow = stage === 'play' && left <= 60;
  const escapes = count(props['escapes']);
  const flash = state.flash;
  const canScan = stage === 'play' && !isScanning && !(lock?.kind === 'code' && lock.keypad) && (taps ? picked !== null : camera.status === 'ready');

  return (
    <div className={`bo-root bo-at-${stage} ${isCameraStage ? 'bo-cam' : 'bo-drawn'} ${isPhotoScreen || stage === 'found' ? 'bo-lights' : ''} ${isLow ? 'bo-low' : ''}`} onPointerDown={wake}>
      <div className="bo-stage" ref={stageRef} onPointerMove={movePointer} onPointerDown={movePointer}>
        {isCameraStage ? (
          <video ref={camera.videoRef} className="bo-video" playsInline muted aria-label="Your camera" />
        ) : (
          <SampleRoom isLow={stage === 'play'} kinds={stage === 'play' ? state.things.map((thing) => thing.kind) : []} onPick={(kind) => state.things.filter((thing) => thing.kind === kind).forEach(pick)} />
        )}
        <div className="bo-dark" ref={darkRef} />
        {!isCameraStage && isGame && (
          <svg className="bo-sheet bo-marks" viewBox={`0 0 ${SHEET.width} ${SHEET.height}`} preserveAspectRatio={stage === 'play' ? 'xMidYMax meet' : 'xMidYMid meet'} aria-hidden="true">
            {state.things.map((thing) => {
              const middle = middleOf(thing.kind);
              if (!middle) return null;
              const isMarked = marked.includes(thing.id);
              const isPicked = picked === thing.id;
              return (
                <g key={thing.id}>
                  {isMarked && (
                    <g className="bo-mark">
                      <circle cx={middle.x} cy={middle.y} r="46" />
                      <path d={`M${middle.x - 20} ${middle.y + 2} l14 14 l28 -30`} />
                    </g>
                  )}
                  {isPicked && (
                    <g className="bo-aim">
                      <circle cx={middle.x} cy={middle.y} r="92" />
                      <text x={middle.x} y={middle.y + 136} textAnchor="middle">
                        {thing.label}
                      </text>
                    </g>
                  )}
                </g>
              );
            })}
          </svg>
        )}
        {isCameraStage && stage === 'play' && <div className={`bo-reticle ${isScanning ? 'bo-scanning' : ''}`} />}
        {isCameraStage && camera.status === 'failed' && <p className="bo-nocam">{stage === 'play' ? 'No camera here. Tap a thing in the list, then Scan.' : 'The camera can’t be opened. Choose photos instead.'}</p>}
        {flash && stage === 'play' && <div key={flash.id} className={`bo-flash bo-flash-${flash.outcome}`} />}
      </div>

      {stage === 'lobby' && !isTakingPhotos && (
        <div className="bo-lobby">
          <h1 className="bo-title">Blackout</h1>
          <p className="bo-pitch">An escape room made of the room you’re sitting in.</p>
          <div className="bo-lobby-buttons">
            <button
              type="button"
              className="bo-button bo-main"
              onClick={() => {
                wake();
                setIsTakingPhotos(true);
              }}
            >
              Use my room
            </button>
            <button type="button" className="bo-button" onClick={() => act('sample')}>
              Sample room
            </button>
          </div>
          {escapes > 0 && (
            <p className="bo-record">
              Out {escapes} {escapes === 1 ? 'time' : 'times'} · best {clock(count(props['best']))} left
            </p>
          )}
        </div>
      )}

      {isPhotoScreen && (
        <div className="bo-photos">
          <div className="bo-card bo-photos-top">
            <strong>Photograph your room</strong>
            <span>Up to three photos, lights on, from where you sit. An AI names the things in them and keeps no photo. Nobody else ever sees one.</span>
          </div>
          <div className="bo-photos-bottom">
            <div className="bo-thumbs">
              {photos.map((photo) => (
                <button key={photo.id} type="button" className="bo-thumb" aria-label="Remove this photo" onClick={() => setPhotos((before) => before.filter((other) => other.id !== photo.id))}>
                  <img src={photo.url} alt="" />
                </button>
              ))}
            </div>
            <div className="bo-photos-row">
              <button type="button" className="bo-button bo-small" onClick={() => setIsTakingPhotos(false)}>
                Back
              </button>
              <button type="button" className="bo-shutter" aria-label="Take a photo" onClick={shoot} disabled={camera.status !== 'ready' || photos.length >= MOST_PHOTOS} />
              <label className="bo-button bo-small">
                Choose
                <input type="file" accept="image/*" multiple hidden onChange={choose} aria-label="Choose photos" />
              </label>
            </div>
            <button type="button" className="bo-button bo-main" onClick={sendPhotos} disabled={photos.length === 0}>
              {photos.length === 0 ? 'Take a photo first' : `Look at ${photos.length === 1 ? 'this photo' : `these ${photos.length} photos`}`}
            </button>
          </div>
        </div>
      )}

      {stage === 'looking' && (
        <div className="bo-looking">
          <div className="bo-sweep" />
          <p>{state.isLooker ? 'Looking at your room' : 'An AI is looking at photos of the room'}</p>
        </div>
      )}

      {stage === 'found' && (
        <div className="bo-found">
          <div className="bo-card">
            <strong>{state.things.length} things to hide a lock on</strong>
            <div className="bo-chips">
              {state.things.map((thing, i) => (
                <span key={thing.id} className="bo-chip" style={{ animationDelay: `${i * 90}ms` }}>
                  {thing.label}
                </span>
              ))}
            </div>
            <button type="button" className="bo-button bo-main" onClick={() => act('out')}>
              Lights out
            </button>
            <button
              type="button"
              className="bo-button bo-small"
              onClick={() => {
                // The server drops this room's things, and this page goes straight to the photo screen
                setIsTakingPhotos(true);
                act('leave');
              }}
            >
              Other photos
            </button>
          </div>
        </div>
      )}

      {isGame && (
        <header className="bo-top">
          <span className={`bo-clock ${flash?.outcome === 'wrong' ? 'bo-hit' : ''}`} key={flash?.outcome === 'wrong' ? flash.id : 'clock'} aria-label={`${clock(left)} left`}>
            {clock(left)}
          </span>
          <span className="bo-pips" aria-label={`${state.at} of ${state.locks} locks open`}>
            {Array.from({ length: state.locks }, (_, i) => i).map((pip) => (
              <i key={pip} className={pip < state.at ? 'bo-pip-open' : pip === state.at && stage === 'play' ? 'bo-pip-now' : ''} />
            ))}
          </span>
          {state.people > 1 && <span className="bo-people">{state.people} in the dark</span>}
        </header>
      )}

      {isGame && state.line && lineGone !== state.line.id && (
        <p className="bo-line" key={state.line.id} role="status">
          <i />
          {state.line.words}
        </p>
      )}

      {stage === 'play' && lock && (
        <section className="bo-panel">
          <div className="bo-panel-scroll">
            <h2 className="bo-lock-title">
              <small>
                Lock {state.at + 1} of {state.locks}
              </small>
              {lock.title}
            </h2>
            <p className="bo-task">{lock.task}</p>

            {lock.kind === 'order' && (
              <ol className="bo-wires">
                {lock.wires.map((wire) => {
                  const place = lock.wires.indexOf(wire);
                  return (
                    <li key={wire} className={place < lock.wired.length ? 'bo-wire-done' : ''}>
                      {place < lock.wired.length ? nameOf(lock.wired[place]) : place + 1}
                    </li>
                  );
                })}
              </ol>
            )}

            <ul className="bo-clues">
              {lock.clues.map((clue) => (
                <li key={clue}>{clue}</li>
              ))}
              {lock.clues.length === 0 && <li className="bo-none">You hold no clue for this lock. Ask the others.</li>}
            </ul>
            {lock.elsewhere > 0 && (
              <p className="bo-elsewhere">
                {lock.elsewhere} more {lock.elsewhere === 1 ? 'clue is' : 'clues are'} on the other {state.people > 2 ? 'phones' : 'phone'}
              </p>
            )}

            {lock.kind === 'code' && lock.keypad && (
              <div className="bo-keypad">
                <div className="bo-digits" aria-label="The digits so far">
                  {[0, 1, 2].map((i) => (
                    <b key={i}>{code[i] ?? ''}</b>
                  ))}
                </div>
                <div className="bo-keys">
                  {['1', '2', '3', '4', '5', '6', '7', '8', '9'].map((digit) => (
                    <button key={digit} type="button" onClick={() => press(digit)}>
                      {digit}
                    </button>
                  ))}
                  <button type="button" className="bo-key-wide" onClick={() => setCode('')}>
                    Clear
                  </button>
                  <button type="button" className="bo-key-wide bo-key-enter" disabled={code.length !== 3} onClick={() => act('code', code)}>
                    Enter
                  </button>
                </div>
              </div>
            )}

            <div className="bo-things">
              {state.things.map((thing) => (
                <button key={thing.id} type="button" data-thing={thing.label} className={`bo-chip ${picked === thing.id ? 'bo-chip-picked' : ''} ${marked.includes(thing.id) ? 'bo-chip-marked' : ''}`} disabled={!taps} onClick={() => pick(thing)}>
                  {thing.label}
                </button>
              ))}
            </div>
          </div>

          <div className="bo-actions">
            <button type="button" className="bo-button bo-main bo-scan" onClick={scan} disabled={!canScan}>
              {isScanning ? 'Looking' : lock.kind === 'code' && lock.keypad ? 'Enter the digits' : taps && picked === null ? 'Pick a thing' : taps ? `Scan the ${pickedThing?.label ?? ''}` : 'Scan'}
            </button>
            <button type="button" className="bo-button bo-hint" onClick={() => act('hint')} disabled={lock.noHint !== null} title={lock.noHint ?? ''}>
              Hint <small>−0:30</small>
            </button>
          </div>
          {lock.noHint && <p className="bo-nohint">{lock.noHint}</p>}
        </section>
      )}

      {(stage === 'won' || stage === 'lost') && (
        <div className="bo-result">
          <h1 className="bo-title">{stage === 'won' ? 'You’re out' : 'Still dark'}</h1>
          <p className="bo-pitch">
            {stage === 'won' ? `${clock(state.left)} left · ` : `${state.at} of ${state.locks} locks · `}
            {state.mistakes} {state.mistakes === 1 ? 'mistake' : 'mistakes'} · {state.hints} {state.hints === 1 ? 'hint' : 'hints'}
          </p>
          {state.isEscapeLost && <p className="bo-record">This escape could not be saved for everybody who played.</p>}
          <div className="bo-lobby-buttons">
            <button type="button" className="bo-button bo-main" onClick={() => act('again')}>
              {stage === 'won' ? 'Again, new locks' : 'Try again'}
            </button>
            <button type="button" className="bo-button" onClick={() => act('leave')}>
              Another room
            </button>
          </div>
        </div>
      )}
    </div>
  );
});

export function createRoomResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'blackout-room' ? RoomView : undefined);
}
