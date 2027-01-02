import './loosescrew.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState, type ChangeEvent, type FormEvent, type ReactNode } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { StepDiagram, toolName } from './diagram';
import { Ears, type EarEvent } from './ears';
import { SamplePicture } from './samples';
import { Sounds } from './sounds';
import { readCard, readHeard, readState, type Card, type State } from './types';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** The longest side of a photo that leaves this device. The server makes it smaller still. */
const PHOTO_SIZE = 1280;
const LONGEST_NOTE = 200;
const LONGEST_ANSWER = 120;

function pictureOf(source: CanvasImageSource, width: number, height: number): string {
  const scale = Math.min(1, PHOTO_SIZE / Math.max(width, height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(width * scale));
  canvas.height = Math.max(1, Math.round(height * scale));
  canvas.getContext('2d')!.drawImage(source, 0, 0, canvas.width, canvas.height);
  return canvas.toDataURL('image/jpeg', 0.85);
}

const ICONS: Record<string, ReactNode> = {
  menu: <path d="M4 7h16M4 12h16M4 17h16" />,
  sound: <path d="M4 10v4h4l5 4V6L8 10zM16 9a4 4 0 0 1 0 6M18.5 6.5a8 8 0 0 1 0 11" />,
  mute: <path d="M4 10v4h4l5 4V6L8 10zM16 9.5l5 5M21 9.5l-5 5" />,
  mic: <path d="M12 4a2.5 2.5 0 0 0-2.5 2.5v5a2.5 2.5 0 0 0 5 0v-5A2.5 2.5 0 0 0 12 4zM6.5 11.5a5.5 5.5 0 0 0 11 0M12 17v3" />,
  camera: <path d="M4 8h3l2-2.5h6L17 8h3v11H4zM12 16.5a3.5 3.5 0 1 0 0-7a3.5 3.5 0 0 0 0 7z" />,
  close: <path d="M6 6l12 12M18 6L6 18" />,
  back: <path d="M14 6l-6 6l6 6" />,
  link: <path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1" />,
  again: <path d="M5 12a7 7 0 1 0 2.2-5.1M5 5v4h4" />,
  tick: <path d="M5 12.5l4.5 4.5L19 7.5" />,
};

function Icon({ name }: { name: string }) {
  return (
    <svg className="ls-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      {ICONS[name]}
    </svg>
  );
}

/** The mark: a screw head with a tilted slot, and an orange arrow. */
function Mark() {
  return (
    <svg className="ls-mark" viewBox="0 0 48 48" aria-hidden="true">
      <circle cx="24" cy="24" r="20" fill="#8fa3ad" stroke="#1e1b16" strokeWidth="4" />
      <path d="M10 24H38" stroke="#1e1b16" strokeWidth="6" strokeLinecap="round" transform="rotate(-28 24 24)" />
      <path d="M40 9a22 22 0 0 1 5 12" fill="none" stroke="#f2541b" strokeWidth="4" strokeLinecap="round" />
    </svg>
  );
}

/** The camera at the back of the phone, for as long as it is wanted. Its picture stays on this device until a button, or "check" said aloud, sends one frame. */
function useCamera() {
  const videoRef = useRef<HTMLVideoElement>(null);
  const [status, setStatus] = useState<'opening' | 'ready' | 'failed'>('opening');

  useEffect(() => {
    let stream: MediaStream | null = null;
    let isGone = false;
    const fail = () => {
      if (!isGone) setStatus('failed');
    };
    const opening = navigator.mediaDevices?.getUserMedia
      ? navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 960 } }, audio: false })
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
    };
  }, []);

  return { videoRef, status };
}

interface CameraProps {
  /** A photo that begins a job, or one that asks whether a step looks right. */
  purpose: 'job' | 'check';
  /** Asked for by voice: the photo is taken after a count of three, with no hand on the phone. */
  isTimed: boolean;
  /** The photo is on its way to the server. The camera stays open with the photo and the note until the job has begun, so a refusal loses neither. */
  isSending: boolean;
  onSend: (photo: string, note: string) => void;
  onClose: () => void;
  onShutter: () => void;
}

function Camera({ purpose, isTimed, isSending, onSend, onClose, onShutter }: CameraProps) {
  const camera = useCamera();
  const [taken, setTaken] = useState('');
  const [note, setNote] = useState('');
  const [count, setCount] = useState(isTimed ? 3 : 0);
  const [isUnreadable, setIsUnreadable] = useState(false);
  const isReady = camera.status === 'ready';

  const again = () => {
    setTaken('');
    // The video was only hidden, so its stream is still attached. A browser may have paused it meanwhile
    void camera.videoRef.current?.play().catch(() => undefined); // Still playing, or the camera is gone: the shutter stays off until there is a picture
  };

  const shoot = useCallback((): string => {
    const video = camera.videoRef.current;
    if (!video || video.videoWidth === 0) return '';
    onShutter();
    return pictureOf(video, video.videoWidth, video.videoHeight);
  }, [camera.videoRef, onShutter]);

  // The count runs only once the camera shows a picture
  useEffect(() => {
    if (!isTimed || !isReady || count <= 0) return;
    const timer = setTimeout(() => {
      if (count > 1) {
        setCount(count - 1);
        return;
      }
      const photo = shoot();
      setCount(0);
      if (photo) onSend(photo, '');
    }, 1000);
    return () => clearTimeout(timer);
  }, [isTimed, isReady, count, shoot, onSend]);

  const press = () => {
    const photo = shoot();
    if (!photo) return;
    // A check is one press: greasy hands should not have to confirm it
    if (purpose === 'check') onSend(photo, '');
    else setTaken(photo);
  };

  const choose = (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;
    const url = URL.createObjectURL(file);
    const image = new Image();
    setIsUnreadable(false);
    image.onload = () => {
      const photo = pictureOf(image, image.naturalWidth, image.naturalHeight);
      URL.revokeObjectURL(url);
      if (purpose === 'check') onSend(photo, '');
      else setTaken(photo);
    };
    image.onerror = () => {
      // A format this browser can't open, such as HEIC on a computer
      URL.revokeObjectURL(url);
      setIsUnreadable(true);
    };
    image.src = url;
  };

  return (
    <div className="ls-camera" role="dialog" aria-label={purpose === 'job' ? 'Photograph what is broken' : 'Photograph the step'}>
      <div className="ls-camera-frame">
        {/* The video stays mounted under a taken photo: the camera's stream is attached to it once, and "Again" must show it again */}
        <video ref={camera.videoRef} className="ls-camera-picture" style={taken ? { display: 'none' } : undefined} playsInline muted aria-label="Your camera" />
        {taken && <img className="ls-camera-picture" src={taken} alt="The photo you took" />}
        {!taken && <div className="ls-camera-aim" aria-hidden="true" />}
        {!taken && (isUnreadable || camera.status === 'failed') && (
          <p className="ls-camera-none" role="alert">
            {isUnreadable ? "That photo can't be read. Choose another." : 'No camera here. Choose a photo instead.'}
          </p>
        )}
        {count > 0 && isReady && <div className="ls-camera-count">{count}</div>}
        <button type="button" className="ls-round ls-camera-close" onClick={onClose} aria-label="Close the camera">
          <Icon name="close" />
        </button>
        <p className="ls-camera-title">{purpose === 'job' ? 'Fill the frame with what is broken' : 'Show what you just did'}</p>
      </div>
      <div className="ls-camera-bar">
        {purpose === 'job' && (
          <input
            className="ls-field"
            value={note}
            maxLength={LONGEST_NOTE}
            onChange={(event) => setNote(event.target.value)}
            disabled={isSending}
            placeholder="What goes wrong? (optional)"
            aria-label="A note about what is wrong"
          />
        )}
        {taken ? (
          <div className="ls-row">
            <button type="button" className="ls-button" onClick={again} disabled={isSending}>
              Again
            </button>
            <button type="button" className="ls-button ls-go ls-grow" onClick={() => onSend(taken, note)} disabled={isSending}>
              {isSending ? 'Sending' : 'Use this photo'}
            </button>
          </div>
        ) : (
          <div className="ls-row ls-camera-controls">
            <label className="ls-button">
              Choose a photo
              <input type="file" accept="image/*" hidden onChange={choose} aria-label="Choose a photo" />
            </label>
            <button type="button" className="ls-shutter" onClick={press} disabled={!isReady || count > 0} aria-label="Take the photo" />
          </div>
        )}
        <p className="ls-small">The photo goes to an AI to be looked at. It is not saved, and nobody else sees it.</p>
      </div>
    </div>
  );
}

function Picture({ state }: { state: State }) {
  if (state.sample) return <SamplePicture which={state.sample} name={state.thing} />;
  return <img className="ls-photo" src={state.photo} alt="Your photo" />;
}

/** A job card as a list: what is wrong, what is needed, and every step with its drawing. Also what a page shows that was opened by a card's link. */
function CardSheet({ card, thing, have, onTick, step }: { card: Card; thing: string; have?: number[]; onTick?: (item: number, has: boolean) => void; step?: number }) {
  const tools = card.items.map((item, i) => ({ ...item, i }));
  const missing = have ? card.items.length - have.length : 0;

  return (
    <article className="ls-card">
      <header className="ls-card-head">
        <span className="ls-tag">Job card</span>
        <span className="ls-card-thing">{thing}</span>
        <span className="ls-hole" aria-hidden="true" />
      </header>
      <h2 className="ls-fault">{card.fault}</h2>
      <p className="ls-facts">
        <b>{card.minutes} min</b>
        <b>{card.steps.length} steps</b>
        {have && card.items.length > 0 && <b className={missing > 0 ? 'ls-warn' : 'ls-ok'}>{missing > 0 ? `${missing} to find` : 'All at hand'}</b>}
      </p>
      {card.items.length > 0 && (
        <section>
          <h3 className="ls-section">{onTick ? 'You need: tick what you have' : 'You need'}</h3>
          <ul className="ls-items">
            {tools.map((item) => {
              const has = have?.includes(item.i) ?? false;
              return (
                <li key={item.i}>
                  {onTick ? (
                    <button type="button" className={`ls-item${has ? ' ls-has' : ''}`} role="checkbox" aria-checked={has} onClick={() => onTick(item.i, !has)}>
                      <span className="ls-box">{has && <Icon name="tick" />}</span>
                      <span className="ls-item-name">{item.name}</span>
                      {item.isPart && <span className="ls-part">Part</span>}
                    </button>
                  ) : (
                    <span className="ls-item ls-item-plain">
                      <span className="ls-item-name">{item.name}</span>
                      {item.isPart && <span className="ls-part">Part</span>}
                    </span>
                  )}
                </li>
              );
            })}
          </ul>
        </section>
      )}
      <section>
        <h3 className="ls-section">Steps</h3>
        <ol className="ls-steps">
          {card.steps.map((item, i) => (
            <li key={`${item.do} ${item.result}`} className={step !== undefined && i < step ? 'ls-step-done' : undefined}>
              <span className="ls-step-n">{i + 1}</span>
              <span className="ls-step-thumb">
                <StepDiagram d={item.d} isStill />
              </span>
              <span className="ls-step-text">
                {item.do}
                {item.caution && <em>{item.caution}</em>}
              </span>
            </li>
          ))}
        </ol>
      </section>
    </article>
  );
}

const VERDICTS: Record<string, string> = { right: 'Looks right', notyet: 'Not yet', canttell: "Can't tell from this photo" };

const HEARD: Record<string, string> = {
  next: 'Next',
  back: 'Back',
  repeat: 'Again',
  check: 'Check',
  start: 'Start',
  stop: 'Listening off',
  off: 'Listening off',
  answer: 'Answer',
  late: 'Too late for that step',
};

/** What the strip says after a sound that was no command. It names only what does something where the job stands. */
const SAY: Record<string, string> = { asking: 'Say your answer, or tap one', card: 'Say: start', steps: 'Say: next, back, repeat or check' };

const BenchView = memo(function BenchView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const stateJson = text(props['state']);
  const state = useMemo(() => readState(stateJson), [stateJson]);
  const cardState = text(props['cardState']);
  const cardJson = text(props['card']);
  const sent = useMemo(() => readCard(cardJson), [cardJson]);
  const heardJson = text(props['heard']);
  const heard = useMemo(() => readHeard(heardJson), [heardJson]);
  const actId = text(props['actId']);
  const problem = text(props['problem']);
  const isMenuOpen = props['isMenuOpen'] === true;
  const isMuted = props['isMuted'] === true;
  const { phase, card } = state;

  // The moment of the job that this page shows. It goes with every press, so the server can tell a press that was meant for a step or a question that has passed
  const momentRef = useRef('');
  useEffect(() => {
    momentRef.current = state.moment;
  }, [state.moment]);

  const act = useCallback(
    (what: string, more?: { v?: string; n?: string; q?: number; on?: boolean; m?: string }) => {
      if (actId) context.dispatchAction(actId, JSON.stringify({ t: what, m: momentRef.current, ...more }));
    },
    [actId, context],
  );

  const soundsRef = useRef<Sounds | null>(null);
  const wake = useCallback(() => {
    soundsRef.current ??= new Sounds();
    soundsRef.current.wake();
  }, []);
  useEffect(() => () => soundsRef.current?.close(), []);

  // The moment is the one the page showed when the camera opened: a step's photo is for that step, also when another page has moved on meanwhile
  const [camera, setCamera] = useState<{ purpose: 'job' | 'check'; isTimed: boolean; moment: string } | null>(null);
  // A photo that begins a job is on its way: the moment that the page showed when it was sent, and a message from before that was still on the page
  const [sending, setSending] = useState<{ moment: string; stale: string } | null>(null);
  const [isEnding, setIsEnding] = useState(false);
  const [draft, setDraft] = useState('');
  const [isListening, setIsListening] = useState(false);
  const [ear, setEar] = useState({ level: 0, isHearing: false });
  const [earNote, setEarNote] = useState('');
  const [chip, setChip] = useState<{ id: number; what: string; words: string } | null>(null);

  const isJob = state.mode === 'job';
  const canListen = isJob && (phase === 'asking' || phase === 'card' || phase === 'steps');

  // While a dialog or the camera is open, or the voice is talking, what the microphone hears is not for the app
  const isBusyRef = useRef(false);
  useEffect(() => {
    isBusyRef.current = isMenuOpen || camera !== null || isEnding;
  }, [isMenuOpen, camera, isEnding]);

  const earsRef = useRef<Ears | null>(null);
  // Until when the voice is talking. Kept here and not only in the ears, so that ears opened in the middle of a line are deaf to the rest of it
  const deafUntilRef = useRef(0);
  useEffect(() => {
    if (!isListening || !canListen) return;
    let lastLevel = 0;
    const ears = new Ears((event: EarEvent) => {
      if (event.kind === 'piece') {
        if (!isBusyRef.current) act('say', { v: event.sound });
      } else if (event.kind === 'level') {
        // Drawn a few times a second: the meter needs no more
        const now = performance.now();
        if (now - lastLevel > 90) {
          lastLevel = now;
          setEar({ level: event.level, isHearing: event.isHearing });
        }
      } else if (event.kind === 'toolong') {
        setEarNote('Too much noise to pick a word out of');
      } else {
        setEarNote('No microphone here');
        setIsListening(false);
      }
    });
    earsRef.current = ears;
    const stillTalking = deafUntilRef.current - performance.now();
    if (stillTalking > 0) ears.deafFor(stillTalking);
    void ears.open();
    return () => {
      ears.close();
      earsRef.current = null;
      setEar({ level: 0, isHearing: false });
    };
  }, [isListening, canListen, act]);

  // The voice is about to speak: the page stops listening for as long as the line takes, so the voice does not hear itself
  const lineId = state.line?.id ?? 0;
  const lineSeconds = state.line?.seconds ?? 0;
  useEffect(() => {
    if (lineId <= 0 || isMuted) return;
    const milliseconds = lineSeconds * 1000 + 600;
    deafUntilRef.current = Math.max(deafUntilRef.current, performance.now() + milliseconds);
    earsRef.current?.deafFor(milliseconds);
  }, [lineId, lineSeconds, isMuted]);

  useEffect(() => {
    if (!earNote) return;
    const timer = setTimeout(() => setEarNote(''), 4000);
    return () => clearTimeout(timer);
  }, [earNote]);

  // What the server made of the last thing it heard from this page
  useEffect(() => {
    if (!heard) return;
    const heardId = heard.id;
    const show = setTimeout(() => {
      setChip(heard);
      if (heard.what === 'check' && momentRef.current.includes(':step:')) setCamera({ purpose: 'check', isTimed: true, moment: momentRef.current });
      if (heard.what === 'stop' || heard.what === 'off') setIsListening(false);
    }, 0);
    const hide = setTimeout(() => setChip((now) => (now?.id === heardId ? null : now)), 3500);
    return () => {
      clearTimeout(show);
      clearTimeout(hide);
    };
  }, [heard]);

  // A sound for each place the job comes to
  const placeRef = useRef('');
  useEffect(() => {
    const place = `${phase}:${state.step}`;
    if (placeRef.current && placeRef.current !== place) {
      if (phase === 'done') soundsRef.current?.done();
      else if (phase === 'refused') soundsRef.current?.stop();
      else if (phase === 'steps' || phase === 'card' || phase === 'asking') soundsRef.current?.step();
    }
    placeRef.current = place;
  }, [phase, state.step]);

  // A new question starts with an empty answer, and a job that has ended closes what was open over it
  const question = state.question;
  const questionKey = question ? `${state.moment}` : '';
  useEffect(() => {
    const timer = setTimeout(() => {
      setDraft('');
      setIsEnding(false);
      if (!momentRef.current.includes(':step:')) setCamera((now) => (now?.purpose === 'check' ? null : now));
    }, 0);
    return () => clearTimeout(timer);
  }, [questionKey, state.mode]);

  const next = useCallback(() => {
    wake();
    act('next');
  }, [act, wake]);

  // On a computer the arrow keys turn the pages, so the mouse can stay where it is
  useEffect(() => {
    if (phase !== 'steps' || isMenuOpen || camera || isEnding) return;
    const onKey = (event: KeyboardEvent) => {
      // A key pressed on a button, a link or a field is for that control: Space on "Back" goes back
      if (event.repeat || (event.target instanceof Element && event.target.closest('button, a, input, textarea, select, [contenteditable]'))) return;
      if (event.key === 'ArrowRight' || event.key === ' ') {
        event.preventDefault();
        next();
      } else if (event.key === 'ArrowLeft') act('back');
      else if (event.key === 'r') act('repeat');
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [phase, isMenuOpen, camera, isEnding, act, next]);

  const sendPhoto = useCallback(
    (photo: string, note: string) => {
      if (camera?.purpose === 'check') {
        setCamera(null);
        act('check', { v: photo, m: camera.moment });
        return;
      }
      // The camera stays open until the job has begun. A refusal leaves the photo and the note where they are
      setSending({ moment: momentRef.current, stale: problem });
      // An older message is closed first, so that the same words coming again are seen as new
      if (problem) act('ok');
      act('photo', { v: photo, n: note });
    },
    [act, camera, problem],
  );

  // The job that the photo began is on the page, so the camera closes. A new message in its place means the photo was refused, and the camera stays
  const hasArrived = sending !== null && state.moment !== sending.moment;
  const isRefused = sending !== null && problem !== '' && problem !== sending.stale;
  const isStaleGone = sending !== null && sending.stale !== '' && problem === '';
  useEffect(() => {
    if (!sending) return;
    const timer = setTimeout(
      () => {
        if (isStaleGone && !hasArrived) {
          setSending({ moment: sending.moment, stale: '' });
          return;
        }
        setSending(null);
        if (hasArrived) setCamera((now) => (now?.purpose === 'job' ? null : now));
      },
      // With no answer at all, the buttons come back after a while
      hasArrived || isRefused || isStaleGone ? 0 : 20000,
    );
    return () => clearTimeout(timer);
  }, [sending, hasArrived, isRefused, isStaleGone]);

  const shutter = useCallback(() => soundsRef.current?.shutter(), []);
  const closeCamera = useCallback(() => {
    setCamera(null);
    setSending(null);
  }, []);

  const answer = (value: string) => {
    wake();
    if (question && value.trim()) act('answer', { v: value, q: question.n });
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    answer(draft);
  };

  const openCamera = (purpose: 'job' | 'check') => {
    wake();
    setCamera({ purpose, isTimed: false, moment: momentRef.current });
  };

  // A page opened by a card's link shows that card and nothing of anybody's job
  if (cardState) {
    return (
      <div className="ls-root">
        <header className="ls-top">
          <a className="ls-brand" href="/" aria-label="Loose Screw">
            <Mark />
            <span>Loose Screw</span>
          </a>
        </header>
        <main className="ls-main ls-scroll">
          {cardState === 'shown' && sent ? (
            <div className="ls-column">
              <CardSheet card={sent.card} thing={sent.thing} />
              <p className="ls-chalk ls-small">
                {sent.isSample ? "This is one of the app's sample jobs. People wrote its card, not an AI." : 'An AI wrote this card from a photo, for the person who sent it.'} Your own thing may differ: if a step looks unsafe, stop.
              </p>
              <a className="ls-button ls-go" href="/">
                Fix something of your own
              </a>
            </div>
          ) : (
            <div className="ls-column ls-center">
              <h1 className="ls-shout">{cardState === 'loading' ? 'Opening the card' : cardState === 'failed' ? "Can't read the card right now" : 'This card is gone'}</h1>
              {cardState === 'failed' && <p className="ls-chalk">Reload the page in a moment.</p>}
              {cardState === 'gone' && <p className="ls-chalk">Its owner stopped the link or deleted their data, or the card is older than 90 days.</p>}
              {cardState !== 'loading' && (
                <a className="ls-button ls-go" href="/">
                  Fix something of your own
                </a>
              )}
            </div>
          )}
        </main>
      </div>
    );
  }

  const current = card && phase === 'steps' ? card.steps[state.step] : null;
  const isWaiting = phase === 'looking' || phase === 'writing';

  return (
    <div className={`ls-root${isJob ? ' ls-in-job' : ''}`}>
      <header className="ls-top">
        <span className="ls-brand">
          <Mark />
          <span>Loose Screw</span>
        </span>
        <span className="ls-top-buttons">
          {isJob && (
            <button type="button" className="ls-round" onClick={() => setIsEnding(true)} aria-label="End this job">
              <Icon name="close" />
            </button>
          )}
          {isJob && card && (
            <button type="button" className="ls-round" onClick={() => act('send')} aria-label="Send this job card">
              <Icon name="link" />
            </button>
          )}
          {canListen && (
            <button
              type="button"
              className={`ls-round${isListening ? ' ls-on' : ''}`}
              onClick={() => {
                wake();
                setIsListening(!isListening);
              }}
              aria-pressed={isListening}
              aria-label={isListening ? 'Stop listening' : 'Hands-free: listen for my voice'}
            >
              <Icon name="mic" />
            </button>
          )}
          <button
            type="button"
            className="ls-round"
            onClick={() => {
              wake();
              act('mute', { on: !isMuted });
            }}
            aria-label={isMuted ? 'Read the steps aloud' : 'Stop reading aloud'}
            aria-pressed={!isMuted}
          >
            <Icon name={isMuted ? 'mute' : 'sound'} />
          </button>
          <button type="button" className="ls-round" onClick={() => act('menu')} aria-label="About and your data">
            <Icon name="menu" />
          </button>
        </span>
      </header>

      {state.isUnsaved && <p className="ls-strip">Not saved right now. Keep this page open: a reload would lose your place.</p>}
      {state.isUnread && !isJob && <p className="ls-strip">Your saved job can't be read right now. Reload in a moment to get it back. A new job would replace it.</p>}

      {!isJob && (
        <main className="ls-main ls-scroll">
          <div className="ls-bench">
            <section className="ls-hero">
              <h1 className="ls-shout">
                Point at what's broken.
                <br />
                Get the fix, step by step.
              </h1>
              <p className="ls-chalk">Hands-free: the app reads each step aloud, and you say “next”.</p>
              <button type="button" className="ls-button ls-go ls-huge" onClick={() => openCamera('job')}>
                <Icon name="camera" />
                Photograph it
              </button>
              <p className="ls-chalk ls-small">Not for mains electricity, gas, boilers, car brakes, ladders or asbestos. For those the app tells you whom to call.</p>
            </section>
            <section className="ls-samples" aria-label="Sample jobs">
              <h2 className="ls-section ls-chalk">No camera? Try a sample job</h2>
              <div className="ls-sample-row">
                {state.samples.map((sample) => (
                  <button
                    key={sample.key}
                    type="button"
                    className="ls-sample"
                    onClick={() => {
                      wake();
                      act('sample', { v: sample.key });
                    }}
                  >
                    <SamplePicture which={sample.key} name={sample.name} />
                    <span className="ls-sample-name">{sample.name}</span>
                    <span className="ls-sample-facts">
                      {sample.steps} steps · {sample.minutes} min
                    </span>
                  </button>
                ))}
              </div>
            </section>
          </div>
        </main>
      )}

      {isJob && (isWaiting || phase === 'asking' || phase === 'unsure' || phase === 'nocard') && (
        <main className="ls-main ls-scroll">
          <div className="ls-look">
            {(state.sample || state.photo) && (
              <div className={`ls-look-picture${isWaiting && !state.stuck ? ' ls-scanning' : ''}`}>
                <Picture state={state} />
              </div>
            )}
            <div className="ls-look-words">
              {isWaiting && !state.stuck && <h1 className="ls-shout">{phase === 'looking' ? 'Looking' : 'Writing the job card'}</h1>}
              {isWaiting && state.stuck && (
                <>
                  <h1 className="ls-shout">{state.stuck === 'look' ? "Couldn't look at your photo" : "Couldn't write the card"}</h1>
                  <button type="button" className="ls-button ls-go ls-huge" onClick={() => act('again')}>
                    <Icon name="again" />
                    Try again
                  </button>
                </>
              )}
              {(phase === 'asking' || phase === 'writing') && state.says && (
                <p className="ls-seen">
                  <span className="ls-tag">I see</span>
                  {state.says}
                </p>
              )}
              {phase === 'asking' && question && (
                <>
                  <h1 className="ls-ask">{question.text}</h1>
                  <div className="ls-options">
                    {question.options.map((option) => (
                      <button key={option} type="button" className="ls-button ls-option" onClick={() => answer(option)}>
                        {option}
                      </button>
                    ))}
                  </div>
                  <form className="ls-row" onSubmit={submit}>
                    <input className="ls-field ls-grow" value={draft} maxLength={LONGEST_ANSWER} onChange={(event) => setDraft(event.target.value)} placeholder="Or type an answer" aria-label="Your answer" />
                    <button type="submit" className="ls-button" disabled={!draft.trim()}>
                      Send
                    </button>
                  </form>
                  <p className="ls-chalk ls-small">
                    Question {question.n + 1} of {question.of}
                  </p>
                </>
              )}
              {phase === 'unsure' && (
                <>
                  <h1 className="ls-shout">Not sure what this is</h1>
                  <p className="ls-chalk">{state.says || "I can't make it out in this photo."} I won't guess.</p>
                  <button type="button" className="ls-button ls-go ls-huge" onClick={() => openCamera('job')}>
                    <Icon name="camera" />
                    Take another photo
                  </button>
                  <p className="ls-chalk ls-small">Closer, in good light, with the broken part in the middle. A note about what it does helps.</p>
                </>
              )}
              {phase === 'nocard' && (
                <>
                  <h1 className="ls-shout">Can't tell what's wrong</h1>
                  <p className="ls-chalk">{state.says || 'I can see the thing, but not what is wrong with it.'} I won't guess a repair. A repair shop can look at it.</p>
                  <button type="button" className="ls-button ls-go ls-huge" onClick={() => openCamera('job')}>
                    <Icon name="camera" />
                    Take another photo
                  </button>
                </>
              )}
            </div>
          </div>
        </main>
      )}

      {isJob && phase === 'card' && card && (
        <>
          <main className="ls-main ls-scroll">
            <div className="ls-column">
              <CardSheet card={card} thing={state.thing} have={state.have} onTick={(item, has) => { wake(); soundsRef.current?.tick(); act('tick', { q: item, on: has }); }} />
            </div>
          </main>
          <footer className="ls-foot">
            <button
              type="button"
              className="ls-button ls-go ls-huge ls-grow"
              onClick={() => {
                wake();
                act('start');
              }}
            >
              Start
            </button>
          </footer>
        </>
      )}

      {isJob && phase === 'steps' && card && current && (
        <>
          <main className="ls-main">
            <div className="ls-step">
              <div className="ls-progress" aria-label={`Step ${state.step + 1} of ${card.steps.length}`}>
                {card.steps.map((item, i) => (
                  <span key={`${item.do} ${item.result}`} className={i < state.step ? 'ls-past' : i === state.step ? 'ls-now' : undefined} />
                ))}
              </div>
              <div className={`ls-step-body${state.check || state.isChecking ? ' ls-has-verdict' : ''}`}>
                <div className="ls-step-drawing" key={state.step}>
                  <StepDiagram d={current.d} />
                  <span className="ls-step-number">
                    {state.step + 1}
                    <small>/{card.steps.length}</small>
                  </span>
                </div>
                <div className="ls-step-words">
                  {state.isChecking && <p className="ls-verdict ls-checking">Looking at your photo</p>}
                  {!state.isChecking && state.check && (
                    <p className={`ls-verdict ls-${state.check.looks}`} role="status">
                      <b>{VERDICTS[state.check.looks]}</b>
                      {state.check.says}
                    </p>
                  )}
                  <h1 className="ls-do" key={state.step}>
                    {current.do}
                  </h1>
                  {toolName(current.d.tool) && <p className="ls-with">{toolName(current.d.tool)}</p>}
                  {current.caution && <p className="ls-caution">{current.caution}</p>}
                  <p className="ls-result">
                    <span className="ls-tag">Done when</span>
                    {current.result}
                  </p>
                </div>
              </div>
            </div>
          </main>
          <footer className="ls-foot ls-foot-steps">
            <div className="ls-row">
              <button type="button" className="ls-button" onClick={() => act('back')} aria-label="Back one step">
                <Icon name="back" />
              </button>
              <button type="button" className="ls-button" onClick={() => act('repeat')} aria-label="Say it again">
                <Icon name="again" />
              </button>
              <button type="button" className="ls-button ls-grow" onClick={() => openCamera('check')} disabled={state.isChecking}>
                <Icon name="camera" />
                Look right?
              </button>
            </div>
            <button type="button" className="ls-button ls-go ls-next" onClick={next}>
              {state.step === card.steps.length - 1 ? 'Done' : 'Next'}
            </button>
          </footer>
        </>
      )}

      {isJob && phase === 'done' && card && (
        <main className="ls-main ls-scroll">
          <div className="ls-column ls-center">
            <div className="ls-stamp ls-stamp-ok">Fixed</div>
            <h1 className="ls-shout">{card.steps.length} steps done</h1>
            <p className="ls-chalk">{card.fault}</p>
            <div className="ls-row ls-wrap">
              <button type="button" className="ls-button" onClick={() => act('back')}>
                <Icon name="back" />
                Last step
              </button>
              <button type="button" className="ls-button" onClick={() => act('send')}>
                <Icon name="link" />
                Send the card
              </button>
              <button type="button" className="ls-button ls-go" onClick={() => act('end')}>
                Back to the bench
              </button>
            </div>
          </div>
        </main>
      )}

      {isJob && phase === 'refused' && (
        <main className="ls-main ls-scroll">
          <div className="ls-column ls-center">
            <div className="ls-stamp">Call a professional</div>
            <h1 className="ls-shout">I won't walk you through this job</h1>
            {state.refusals.map((refusal) => (
              <div className="ls-refusal" key={refusal.why}>
                <p>{refusal.why}</p>
                <p>
                  <span className="ls-tag">Call</span>
                  {refusal.who}
                </p>
                <p>
                  <span className="ls-tag">For now</span>
                  {refusal.now}
                </p>
              </div>
            ))}
            <button type="button" className="ls-button ls-go" onClick={() => act('end')}>
              Back to the bench
            </button>
          </div>
        </main>
      )}

      {canListen && isListening && (
        <div className="ls-ear" role="status">
          <Icon name="mic" />
          {chip ? (
            <span className="ls-ear-heard">{chip.what === 'nothing' ? (SAY[phase] ?? '') : (HEARD[chip.what] ?? chip.what)}</span>
          ) : (
            <span>{earNote || (phase === 'asking' ? 'Say your answer' : phase === 'card' ? 'Say “start”' : 'Next · Back · Repeat · Check')}</span>
          )}
          <i className={ear.isHearing ? 'ls-ear-hearing' : undefined} style={{ transform: `scaleX(${Math.max(0.04, ear.level)})` }} />
        </div>
      )}

      {problem && (
        <div className="ls-problem" role="alert">
          <span>{problem}</span>
          <button type="button" className="ls-round" onClick={() => act('ok')} aria-label="Close this message">
            <Icon name="close" />
          </button>
        </div>
      )}

      {isEnding && (
        <div className="ls-sheet" role="dialog" aria-label="End this job">
          <div className="ls-sheet-card">
            <h2 className="ls-fault">End this job?</h2>
            <p>The card, your ticks and the photo are thrown away.</p>
            <div className="ls-row">
              <button type="button" className="ls-button ls-grow" onClick={() => setIsEnding(false)}>
                Keep going
              </button>
              <button
                type="button"
                className="ls-button ls-stop ls-grow"
                onClick={() => {
                  setIsEnding(false);
                  act('end');
                }}
              >
                End it
              </button>
            </div>
          </div>
        </div>
      )}

      {camera && <Camera purpose={camera.purpose} isTimed={camera.isTimed} isSending={sending !== null && !isRefused} onSend={sendPhoto} onClose={closeCamera} onShutter={shutter} />}
    </div>
  );
});

export function createBenchResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'loosescrew-bench' ? BenchView : undefined);
}
