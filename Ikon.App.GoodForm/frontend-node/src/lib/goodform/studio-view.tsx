import './goodform.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { IKON_CAPTURE_EXCLUDE_ATTRIBUTE } from '@ikonai/sdk';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Eyes, type EyesProblem } from './body/eyes';
import { cameraStep, START_WITHIN_MS, type CameraStart } from './camera-start';
import { Play, Replay, type Hud, type Kit, type KitMove, type Stats } from './play';

interface ShownRep {
  no: number;
  score: number;
  seconds: number;
  peak: number;
  faults: string[];
  faultBits: number;
}

/** A finished set, as GoodFormNodes.ShownReview describes it. */
interface Review {
  id: string;
  movement: string;
  name: string;
  isHold: boolean;
  isMine: boolean;
  isShared: boolean;
  isSample: boolean;
  saved: 'no' | 'saving' | 'yes' | 'failed';
  sum: string;
  score: number;
  held: number;
  best: number;
  worst: number;
  main: string;
  reps: ShownRep[];
  changes: string[];
  practise: string;
  unjudged: string[];
  words: { state: 'none' | 'writing' | 'ready' | 'spent' | 'failed'; summary: string; tiredness: string; practise: string };
  at: string;
  trimmed: string;
  link: string;
}

interface Past {
  id: string;
  name: string;
  at: string;
  reps: number;
  score: number;
  held: number;
  isHold: boolean;
}

/** What the server tells this page to show (GoodFormNodes.Studio). */
interface Studio {
  stage: 'home' | 'set' | 'review' | 'history';
  no: number;
  movement: string;
  sample: string;
  isCamera: boolean;
  reps: number;
  cue: { text: string; no: number; tone: 'count' | 'fix' | 'good' | 'info' | 'warn' } | null;
  note: string;
  problem: string;
  isMuted: boolean;
  hasAgreed: boolean;
  review: Review | null;
  past: Past[];
  isMenuOpen: boolean;
  /** The person has not signed in, so their sets are tied to this browser. */
  isGuest: boolean;
}

const EMPTY: Studio = { stage: 'home', no: 0, movement: 'Squat', sample: '', isCamera: false, reps: 0, cue: null, note: '', problem: '', isMuted: false, hasAgreed: false, review: null, past: [], isMenuOpen: false, isGuest: false };

/** The camera's picture is on the page only. The platform's screenshot for a feedback report leaves out whatever carries this mark, with everything inside it. */
const NOT_IN_SCREENSHOTS = { [IKON_CAPTURE_EXCLUDE_ATTRIBUTE]: '' };
const NO_KIT: Kit = { notMedical: '', stopOnPain: '', movements: [] };

const PROBLEMS: Record<EyesProblem, string> = {
  denied: "This page may not use the camera. You can allow it in the browser's settings.",
  missing: 'No camera was found on this device.',
  busy: 'The camera could not be opened. Another program may be using it.',
  broken: 'The body could not be tracked on this device.',
};

interface Hook {
  stats(): Stats;
  dump(): ReturnType<Play['dump']>;
  state(): { stage: string; no: number; reps: number; cue: string; camera: string; review: { no: number; score: number; peak: number; seconds: number; faults: string[] }[]; words: string; saved: string };
}

const ICONS = {
  sound: 'M11 5 6 9H3v6h3l5 4zM15.5 8.5a5 5 0 0 1 0 7M18.5 5.5a9 9 0 0 1 0 13',
  quiet: 'M11 5 6 9H3v6h3l5 4zM22 9l-6 6M16 9l6 6',
  past: 'M3 12a9 9 0 1 0 3-6.7L3 8M3 3v5h5M12 7v5l3 2',
  about: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20zM12 16v-4M12 8h.01',
  back: 'M19 12H5M12 19l-7-7 7-7',
  camera: 'M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2zM12 17a4 4 0 1 0 0-8 4 4 0 0 0 0 8z',
  play: 'M6 4l14 8-14 8z',
};

const Icon = ({ name }: { name: keyof typeof ICONS }) => (
  <svg viewBox="0 0 24 24" aria-hidden="true">
    <path d={ICONS[name]} />
  </svg>
);

const when = (iso: string) => {
  const at = new Date(iso);
  return Number.isNaN(at.getTime()) ? '' : at.toLocaleString(undefined, { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
};

/** Whole seconds a hold had lasted when its piece of this number ended. The last piece may be shorter than five seconds. */
const heldBefore = (reps: ShownRep[], no: number) => Math.floor(reps.filter((r) => r.no <= no).reduce((sum, r) => sum + r.seconds, 0) + 0.001);

/** The best and the worst rep, played side by side as joints only. */
const Replays = memo(function Replays({ review, clips, move }: { review: Review; clips: string; move: KitMove }) {
  const bestRef = useRef<HTMLCanvasElement>(null);
  const worstRef = useRef<HTMLCanvasElement>(null);
  const [best, worst] = [review.reps.find((r) => r.no === review.best), review.reps.find((r) => r.no === review.worst)];
  const [bestBits, worstBits] = [best?.faultBits ?? 0, worst?.faultBits ?? 0];

  useEffect(() => {
    const [bestClip, worstClip, bestAngles, worstAngles] = clips.split(',');
    if (!bestClip || !bestRef.current) return;
    const replays = [new Replay(bestRef.current, bestClip, bestAngles ?? '', move, bestBits)];
    if (worstClip && worstRef.current) replays.push(new Replay(worstRef.current, worstClip, worstAngles ?? '', move, worstBits));

    // Both start together and wait for the longer one, so that the eye can compare them
    const round = Math.max(...replays.map((r) => r.seconds)) + 0.9;
    const began = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const seconds = ((now - began) / 1000) % round;
      for (const replay of replays) replay.draw(seconds, now / 1000);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [clips, move, bestBits, worstBits]);

  const unit = review.isHold ? 'Seconds' : 'Rep';

  // Two reps with the same score are the first and the last such, and neither is the worse
  const isEven = best != null && worst != null && best.score === worst.score;
  const label = (rep: ShownRep) => (review.isHold ? `${heldBefore(review.reps, rep.no - 1)} to ${heldBefore(review.reps, rep.no)}` : rep.no);
  return (
    <div className="gf-replays">
      {best && (
        <figure className="gf-replay" data-kind="best">
          <canvas ref={bestRef} role="img" aria-label={`The joints of the best ${unit.toLowerCase()}, moving`} />
          <figcaption>
            <span>
              {isEven ? 'First' : worst ? 'Best' : 'Your'} · {unit} {label(best)}
            </span>
            <b>{best.score}</b>
          </figcaption>
          <div className="gf-chips">{best.faults.length === 0 ? <span className="gf-chip gf-chip-fine">Clean</span> : best.faults.map((f) => <span key={f} className="gf-chip">{f}</span>)}</div>
        </figure>
      )}
      {worst && (
        <figure className="gf-replay" data-kind={isEven ? 'best' : 'worst'}>
          <canvas ref={worstRef} role="img" aria-label={`The joints of the worst ${unit.toLowerCase()}, moving`} />
          <figcaption>
            <span>
              {isEven ? 'Last' : 'Worst'} · {unit} {label(worst)}
            </span>
            <b>{worst.score}</b>
          </figcaption>
          <div className="gf-chips">{worst.faults.length === 0 ? <span className="gf-chip gf-chip-fine">Clean</span> : worst.faults.map((f) => <span key={f} className="gf-chip">{f}</span>)}</div>
        </figure>
      )}
    </div>
  );
});

const StudioView = memo(function StudioView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const videoRef = useRef<HTMLDivElement>(null);
  const playRef = useRef<Play | null>(null);
  const eyesRef = useRef<Eyes | null>(null);
  const studioRef = useRef<Studio>(EMPTY);
  const wasLiveRef = useRef(false);
  const wantedRef = useRef('Squat');
  const [start, setStart] = useState<CameraStart | null>(null);
  const [hud, setHud] = useState<Hud>({ isSeen: false, isReady: false, isMoving: false, held: 0, reps: 0 });
  const [camera, setCamera] = useState<'off' | 'asking' | 'loading' | 'on'>('off');
  const [cameraProblem, setCameraProblem] = useState('');
  const [isNoticeOpen, setIsNoticeOpen] = useState(false);
  const [copied, setCopied] = useState('');
  const [held, setHeld] = useState<{ cue: Studio['cue']; no: number; from: number }>({ cue: null, no: 0, from: 0 });

  const props = node?.props ?? {};
  const studioText = String(props.studio ?? '');
  const kitText = String(props.kit ?? '');
  const track = String(props.track ?? '');
  const clips = String(props.clips ?? '');
  const tellId = String(props.tellId ?? '');
  const studio = useMemo(() => (studioText ? (JSON.parse(studioText) as Studio) : EMPTY), [studioText]);
  const kit = useMemo(() => (kitText ? (JSON.parse(kitText) as Kit) : NO_KIT), [kitText]);
  const move = kit.movements.find((m) => m.id === studio.movement) ?? null;
  const { client } = context;
  const tell = useCallback((what: string) => context.dispatchAction(tellId, what), [context, tellId]);
  const tellRef = useRef(tell);

  useEffect(() => {
    studioRef.current = studio;
    tellRef.current = tell;
  }, [studio, tell]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!client || !canvas) return;
    let play: Play;
    try {
      play = new Play(client, canvas);
    } catch (e) {
      console.warn('The studio can not be drawn:', e);
      return;
    }
    play.onHud = setHud;
    play.onTell = (what) => tellRef.current(what);
    playRef.current = play;
    const hook: Hook = {
      stats: () => play.stats(),
      dump: () => play.dump(),
      state: () => {
        const now = studioRef.current;
        const reps = (now.review?.reps ?? []).map((r) => ({ no: r.no, score: r.score, peak: Math.round(r.peak), seconds: Math.round(r.seconds * 10) / 10, faults: r.faults }));
        return { stage: now.stage, no: now.no, reps: now.reps, cue: now.cue?.text ?? '', camera: eyesRef.current ? 'on' : 'off', review: reps, words: now.review?.words.state ?? '', saved: now.review?.saved ?? '' };
      },
    };
    // For checks from outside the page: how fast it draws and tracks, and where it is
    (window as unknown as { goodform?: Hook }).goodform = hook;
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, Math.max(0, (now - last) / 1000));
      last = now;
      play.frame(now / 1000, dt);
    };
    frame = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(frame);
      eyesRef.current?.close();
      eyesRef.current = null;
      play.close();
      playRef.current = null;
      delete (window as unknown as { goodform?: Hook }).goodform;
    };
  }, [client]);

  useEffect(() => {
    playRef.current?.setTrack(track);
  }, [track, client]);

  useEffect(() => {
    playRef.current?.setState(studio.no, studio.stage, move, studio.isCamera);
  }, [studio.no, studio.stage, studio.isCamera, move, client]);

  const stopCamera = useCallback(() => {
    eyesRef.current?.close();
    eyesRef.current?.video.remove();
    eyesRef.current = null;
    setCamera('off');
  }, []);

  // The camera is on for a set, and before it only for the few seconds a set takes to begin
  const isLive = studio.stage === 'set' && studio.isCamera;
  useEffect(() => {
    if (isLive) wasLiveRef.current = true;
    else if (wasLiveRef.current) {
      wasLiveRef.current = false;
      stopCamera();
    }
  }, [isLive, stopCamera]);

  // A press on "Use my camera" becomes a set only on the screen it was made on, and only once "I understand" is saved
  const step = start ? cameraStep(start, { no: studio.no, hasAgreed: studio.hasAgreed, isLive, problem: studio.problem }, camera === 'on') : null;
  useEffect(() => {
    if (!start || !step || step === 'wait') return;
    // After this render, so that the page is not drawn twice for one change
    const timer = setTimeout(() => {
      if (step === 'send') tell(`live:${start.movement}:${start.no}`);
      if (step === 'drop') stopCamera();
      setStart(step === 'send' ? { ...start, isSent: true } : null);
    }, 0);
    return () => clearTimeout(timer);
  }, [start, step, tell, stopCamera]);

  // The server may refuse the set or never hear of it. Then the camera must not stay on behind "Getting ready"
  const isStarting = start != null && camera === 'on' && !isLive;
  useEffect(() => {
    if (!isStarting) return;
    const timer = setTimeout(() => {
      stopCamera();
      setStart(null);
      setCameraProblem('The set did not start, so the camera was turned off. Press "Use my camera" to try again.');
    }, START_WITHIN_MS);
    return () => clearTimeout(timer);
  }, [isStarting, stopCamera]);

  // A camera watches nobody on a page that is out of view, and sends no frames from there that could end the set
  useEffect(() => {
    if (!isLive) return;
    const onHidden = () => {
      if (document.hidden) tellRef.current(`done::${studioRef.current.no}`);
    };
    document.addEventListener('visibilitychange', onHidden);
    return () => document.removeEventListener('visibilitychange', onHidden);
  }, [isLive]);

  // A correction stays to be read while reps are counted. A count is on the counter already and takes no place
  const cue = studio.cue;
  if (held.from !== studio.no) setHeld({ cue: null, no: 0, from: studio.no });
  else if (cue && cue.tone !== 'count' && cue.no !== held.no) setHeld({ cue, no: cue.no, from: studio.no });
  const shownCue = held.cue;
  const heldNo = held.no;
  useEffect(() => {
    if (heldNo === 0) return;
    const timer = setTimeout(() => setHeld((now) => (now.no === heldNo ? { ...now, cue: null } : now)), 6500);
    return () => clearTimeout(timer);
  }, [heldNo]);

  /** @param no The number of the state the button was pressed in. */
  const startCamera = async (movement: string, no: number) => {
    const play = playRef.current;
    if (!play || camera !== 'off') return;
    setCameraProblem('');
    setCamera('asking');
    setStart({ movement, no, isSent: false, problem: studio.problem });
    const eyes = new Eyes((sight) => play.see(sight));
    eyesRef.current = eyes;
    const wrong = await eyes.open(() => setCamera((now) => (now === 'asking' ? 'loading' : now)));
    if (eyesRef.current !== eyes) return;
    if (wrong) {
      eyesRef.current = null;
      setCamera('off');
      setStart(null);
      setCameraProblem(`${PROBLEMS[wrong]} The sample sets work without a camera.`);
      return;
    }
    videoRef.current?.appendChild(eyes.video);
    setCamera('on');
  };

  const wantCamera = (movement: string) => {
    wantedRef.current = movement;
    if (!studio.hasAgreed) setIsNoticeOpen(true);
    else void startCamera(movement, studio.no);
  };

  const agree = () => {
    setIsNoticeOpen(false);
    tell(`agree::${studio.no}`);
    void startCamera(wantedRef.current, studio.no);
  };

  const copy = async (link: string) => {
    try {
      await navigator.clipboard.writeText(link);
      setCopied(link);
    } catch {
      // The link is on the page to be marked and copied by hand
      setCopied('');
    }
  };

  const review = studio.review;
  const reviewMove = review ? (kit.movements.find((m) => m.id === review.movement) ?? null) : null;
  const isRunning = studio.stage === 'home' || studio.stage === 'set';
  const isHome = studio.stage === 'home';
  const count = move?.isHold ? hud.held : Math.max(hud.reps, isHome ? 0 : studio.reps);
  const status = !isLive || camera !== 'on' ? '' : !hud.isSeen ? (move?.stands ? 'Step back until your whole body is in the picture. Stand half turned to the camera.' : 'Get into position, half turned to the camera.') : !hud.isReady && !move?.isHold ? 'Stand still for a moment.' : '';
  const sample = move?.samples.find((s) => s.id === studio.sample);
  const otherSample = move?.samples.find((s) => s.id !== studio.sample);
  const problem = studio.problem || cameraProblem;

  return (
    <div className={`gf ${className ?? ''}`} data-stage={studio.stage}>
      <div ref={videoRef} className="gf-video" hidden={!isLive} {...NOT_IN_SCREENSHOTS} />
      <canvas ref={canvasRef} className="gf-stage" role="img" aria-label={move ? `A body doing a ${move.name.toLowerCase()}, drawn as joints with its angles` : 'A body drawn as joints'} hidden={!isRunning} />

      {isRunning && move && (
        <>
          {!isLive && (
            <div className="gf-tag">
              Sample set · <b>a drawn figure</b>
            </div>
          )}
          {isLive && camera === 'on' && (
            <div className="gf-tag gf-tag-live">
              <b>Camera</b> · the picture stays on this device
            </div>
          )}
          <div className="gf-count" aria-live="off">
            <small>{move.isHold ? 'Seconds' : 'Reps'}</small>
            <b key={count} className={count > 0 ? 'gf-bump' : ''}>
              {count}
            </b>
            <span>{move.name}</span>
          </div>
          {status && (
            <div className="gf-status" role="status">
              {status}
            </div>
          )}
          {shownCue && !status && (
            <div key={shownCue.no} className="gf-cue" data-tone={shownCue.tone} role="status">
              {shownCue.text}
            </div>
          )}
        </>
      )}

      {isHome && move && camera === 'off' && (
        <div className="gf-panel">
          {studio.note && <p className="gf-note">{studio.note}</p>}
          <div className="gf-moves" role="group" aria-label="Movement">
            {kit.movements.map((m) => (
              <button key={m.id} type="button" className="gf-move" aria-pressed={m.id === move.id} onClick={() => tell(`pick:${m.id}:${studio.no}`)}>
                {m.name === 'Overhead reach' ? 'Reach' : m.name}
              </button>
            ))}
          </div>
          <button type="button" className="gf-button gf-main" onClick={() => wantCamera(move.id)}>
            <Icon name="camera" />
            Use my camera
          </button>
          <button type="button" className="gf-button" onClick={() => tell(`sample:${studio.sample}:${studio.no}`)}>
            <Icon name="play" />
            Watch a sample set
          </button>
          <p className="gf-fine">Your camera picture never leaves this device. Only joint positions are sent.</p>
        </div>
      )}

      {isHome && camera !== 'off' && (
        <div className="gf-status" role="status">
          {camera === 'asking' ? 'Allow the camera to begin.' : 'Getting ready to see you.'}
        </div>
      )}

      {studio.stage === 'set' && (
        <div className="gf-end">
          {studio.note && <p className="gf-note">{studio.note}</p>}
          <button type="button" className="gf-button" onClick={() => tell(`done::${studio.no}`)}>
            {isLive ? 'End set' : 'Skip to the review'}
          </button>
        </div>
      )}

      {studio.stage === 'review' && review && reviewMove && (
        <div className="gf-page">
          <div className="gf-review">
            <Replays review={review} clips={clips} move={reviewMove} />
            <div className="gf-facts">
              <div className="gf-score">
                <b>{review.score}</b>
                <div>
                  <span>{review.isSample ? `Sample set · ${sample?.label ?? 'a drawn figure'}` : review.isMine ? when(review.at) : 'A shared set'}</span>
                  <h2>{review.name}</h2>
                  <p>{review.sum}</p>
                </div>
              </div>

              <div>
                <p className="gf-label">{review.isHold ? 'Each five seconds' : 'Each rep'}</p>
                <div className="gf-bars">
                  {review.reps.map((rep) => (
                    <div
                      key={rep.no}
                      className="gf-bar"
                      style={{ height: `${Math.max(14, rep.score)}%` }}
                      data-fault={rep.faults.length > 0}
                      data-pick={rep.no === review.best || rep.no === review.worst}
                      title={`${review.isHold ? `${heldBefore(review.reps, rep.no)} s` : `Rep ${rep.no}`}: ${rep.score}${rep.faults.length ? `, ${rep.faults.join(', ')}` : ''}`}
                    >
                      <i>{review.isHold ? heldBefore(review.reps, rep.no) : rep.no}</i>
                    </div>
                  ))}
                </div>
              </div>

              {review.changes.length > 0 && (
                <div>
                  <p className="gf-label">{review.isMine ? 'As you tired' : 'Over the set'}</p>
                  <ul className="gf-list">
                    {review.changes.map((change) => (
                      <li key={change}>{change}</li>
                    ))}
                  </ul>
                </div>
              )}

              <div className="gf-practise">
                <p className="gf-label">{review.isMine || review.isSample ? 'One thing to practise' : 'What this set calls for'}</p>
                {review.practise}
              </div>

              {review.words.state === 'ready' && (
                <blockquote className="gf-words">
                  <p className="gf-label">The coach</p>
                  <p>{review.words.summary}</p>
                  <p>{review.words.tiredness}</p>
                  <p>{review.words.practise}</p>
                </blockquote>
              )}
              {review.words.state === 'writing' && <p className="gf-fine">The coach is writing about this set.</p>}
              {review.words.state === 'spent' && <p className="gf-fine">You&apos;ve reached today&apos;s limit for what the coach writes for you. The numbers are all here.</p>}
              {review.words.state === 'failed' && <p className="gf-fine">The coach couldn&apos;t write about this set. The numbers are all here.</p>}

              {review.unjudged.length > 0 && <p className="gf-fine">Not judged from where the camera stood: {review.unjudged.join(', ').toLowerCase()}. Stand half turned to the camera to have everything judged.</p>}
              {review.saved === 'failed' && <p className="gf-note">This set could not be saved.</p>}
              {review.saved === 'no' && review.isMine && <p className="gf-note">This set was not saved, because your data was deleted while it ran.</p>}
              {review.trimmed && <p className="gf-fine">{review.trimmed}</p>}
              {review.link && (
                <div className="gf-link">
                  <code>{review.link}</code>
                  <button type="button" className="gf-button gf-small" onClick={() => void copy(review.link)}>
                    {copied === review.link ? 'Copied' : 'Copy'}
                  </button>
                </div>
              )}

              <div className="gf-actions">
                {review.isSample ? (
                  <>
                    <button type="button" className="gf-button gf-main" onClick={() => wantCamera(review.movement)}>
                      <Icon name="camera" />
                      Use my camera
                    </button>
                    {otherSample && (
                      <button type="button" className="gf-button" onClick={() => tell(`sample:${otherSample.id}:${studio.no}`)}>
                        Watch {otherSample.label.toLowerCase()}
                      </button>
                    )}
                  </>
                ) : (
                  <button type="button" className="gf-button gf-main" onClick={() => wantCamera(review.movement)}>
                    <Icon name="camera" />
                    {review.isMine ? 'Again' : 'Try it yourself'}
                  </button>
                )}
                {review.saved === 'failed' && (
                  <button type="button" className="gf-button" onClick={() => tell(`save:${review.id}:${studio.no}`)}>
                    Try saving again
                  </button>
                )}
                {review.isMine && review.saved === 'yes' && (
                  <button type="button" className="gf-button" onClick={() => tell(`${review.isShared ? 'unshare' : 'share'}:${review.id}:${studio.no}`)}>
                    {review.isShared ? 'Stop sharing' : 'Share'}
                  </button>
                )}
                {review.isMine && review.saved === 'yes' && (
                  <button type="button" className="gf-button gf-danger" onClick={() => tell(`delete:${review.id}:${studio.no}`)}>
                    Delete
                  </button>
                )}
              </div>
              {camera !== 'off' && <p className="gf-fine">{camera === 'asking' ? 'Allow the camera to begin.' : 'Getting ready to see you.'}</p>}
            </div>
          </div>
        </div>
      )}

      {studio.stage === 'history' && (
        <div className="gf-page">
          <div className="gf-past">
            <h2>Your sets</h2>
            <p className="gf-fine">Your 30 newest sets are kept. A set nobody has looked at for 90 days is deleted.</p>
            {studio.isGuest && (
              <p className="gf-fine">
                You are not signed in, so these sets belong to this browser. If its data is cleared, nobody can open or delete them, and they are deleted after 90 days. Sets you do after signing in are kept with your account.{' '}
                <button type="button" className="gf-button gf-small" onClick={() => tell(`signin::${studio.no}`)}>
                  Sign in
                </button>
              </p>
            )}
            {studio.past.length === 0 && <p className="gf-empty">No sets yet. A set you do in front of the camera is kept here.</p>}
            {studio.past.map((past) => (
              <button key={past.id} type="button" className="gf-row" onClick={() => tell(`open:${past.id}:${studio.no}`)}>
                <b>{past.score}</b>
                <div>
                  <strong>{past.name}</strong>
                  <span>{past.isHold ? `${Math.round(past.held)} seconds` : `${past.reps} ${past.reps === 1 ? 'rep' : 'reps'}`}</span>
                </div>
                <span>{when(past.at)}</span>
              </button>
            ))}
          </div>
        </div>
      )}

      <div className="gf-top">
        <h1 className="gf-mark">
          {isHome ? (
            <svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="#B8F25A" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round">
              <path d="M4 20h16M4 20 15 4M10.5 20a7 7 0 0 0-1.9-5" />
            </svg>
          ) : (
            <button type="button" className="gf-tool" aria-label="Back to the first screen" onClick={() => tell(`home::${studio.no}`)}>
              <Icon name="back" />
            </button>
          )}
          Good Form
        </h1>
        <div className="gf-tools">
          <button type="button" className="gf-tool" aria-label={studio.isMuted ? "Turn the coach's voice on" : "Turn the coach's voice off"} onClick={() => tell(`mute:${studio.isMuted ? 0 : 1}:${studio.no}`)}>
            <Icon name={studio.isMuted ? 'quiet' : 'sound'} />
          </button>
          {studio.stage !== 'set' && studio.stage !== 'history' && (
            <button type="button" className="gf-tool" aria-label="Your sets" onClick={() => tell(`history::${studio.no}`)}>
              <Icon name="past" />
            </button>
          )}
          {studio.stage !== 'set' && (
            <button type="button" className="gf-tool" aria-label="About Good Form" onClick={() => tell(`about::${studio.no}`)}>
              <Icon name="about" />
            </button>
          )}
        </div>
      </div>

      {problem && (
        <div className="gf-toast" role="alert">
          <span>{problem}</span>
          <button
            type="button"
            className="gf-button gf-small"
            onClick={() => {
              setCameraProblem('');
              if (studio.problem) tell(`dismiss::${studio.no}`);
            }}
          >
            OK
          </button>
        </div>
      )}

      {isNoticeOpen && (
        <div className="gf-sheet-back">
          <div className="gf-sheet" role="dialog" aria-modal="true" aria-labelledby="gf-notice">
            <h2 id="gf-notice">Before you start</h2>
            <p>{kit.notMedical} It compares the angles of your joints with common coaching rules, and it can be wrong.</p>
            <p>{kit.stopOnPain}</p>
            <p className="gf-fine">Prop the device up, step back until your whole body shows, and stand half turned to it.</p>
            <button type="button" className="gf-button gf-main" onClick={agree}>
              I understand
            </button>
            <button type="button" className="gf-button" onClick={() => setIsNoticeOpen(false)}>
              Not now
            </button>
          </div>
        </div>
      )}
    </div>
  );
});

export function createStudioResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'goodform-studio' ? StudioView : undefined);
}
