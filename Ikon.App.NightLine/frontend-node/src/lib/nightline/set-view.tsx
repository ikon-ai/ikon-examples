import './nightline.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Music } from './music';

interface PaperLine {
  id: number;
  line: number;
  words: string;
}

const NUMBERS = ['one', 'two', 'three', 'four', 'five', 'six'];

/** Letters a second that the newest line is typed with: about as fast as the host reads it. */
const TYPING = 15;

/** Where the station sits on the dial, and where the pointer rests when the set is off, in percent of the glass. */
const STATION = 76;
const PARKED = 95;

const SetNode = memo(function SetNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const openId = String(props.openId ?? '');
  const tuneId = String(props.tuneId ?? '');
  const callInId = String(props.callInId ?? '');
  const { client } = context;

  // The server answers with its clock once the page is there
  const toldRef = useRef<unknown>(null);
  useEffect(() => {
    if (!client || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [client, openId, context]);

  const paperText = String(props.paper ?? '[]');
  const paper = useMemo(() => {
    try {
      return JSON.parse(paperText) as PaperLine[];
    } catch {
      return [];
    }
  }, [paperText]);
  const lampsText = String(props.lamps ?? '0 0 0 0 0 0');
  const lamps = useMemo(() => lampsText.split(' ').map(Number), [lampsText]);

  return (
    <SetView
      phase={Number(props.phase ?? 0)}
      isSpeaking={props.isSpeaking === true}
      track={String(props.track ?? '')}
      seed={Number(props.seed ?? 1)}
      bpm={Number(props.bpm ?? 72)}
      musicKey={Number(props.musicKey ?? 0)}
      mood={Number(props.mood ?? 0)}
      trackBegan={Number(props.trackBegan ?? 0)}
      lamps={lamps}
      callStep={Number(props.callStep ?? -1)}
      isHeld={props.isHeld === true}
      listeners={Number(props.listeners ?? 0)}
      paper={paper}
      minute={Number(props.minute ?? 0)}
      myLine={Number(props.myLine ?? 0)}
      isTuned={props.isTuned === true}
      isTyping={props.isTyping === true}
      clock={Number(props.clock ?? 0)}
      onTune={(isOn) => context.dispatchAction(tuneId, isOn ? 'on' : 'off')}
      onCallIn={() => context.dispatchAction(callInId, 'call')}
    />
  );
});

interface SetProps {
  phase: number;
  isSpeaking: boolean;
  track: string;
  seed: number;
  bpm: number;
  musicKey: number;
  mood: number;
  trackBegan: number;
  lamps: number[];
  callStep: number;
  isHeld: boolean;
  listeners: number;
  paper: PaperLine[];
  minute: number;
  myLine: number;
  isTuned: boolean;
  isTyping: boolean;
  clock: number;
  onTune: (isOn: boolean) => void;
  onCallIn: () => void;
}

function SetView(props: SetProps) {
  const { phase, isSpeaking, track, lamps, callStep, isHeld, listeners, paper, minute, myLine, isTuned } = props;
  const musicRef = useRef<Music | null>(null);
  const needleRef = useRef<SVGLineElement>(null);
  const eyeRef = useRef<HTMLDivElement>(null);
  if (!musicRef.current) musicRef.current = new Music();
  const music = musicRef.current;

  // The clock that is furthest ahead of this device's is the closest, because it spent the least time on the way
  const offsetRef = useRef(Number.NEGATIVE_INFINITY);
  useEffect(() => {
    if (props.clock <= 0) return;
    offsetRef.current = Math.max(offsetRef.current, props.clock - Date.now());
    music.offset = offsetRef.current;
  }, [props.clock, music]);

  useEffect(() => {
    // Any press wakes the sound, also a press on a button outside the set
    const wake = () => music.unlock();
    window.addEventListener('pointerdown', wake, true);
    window.addEventListener('keydown', wake, true);
    return () => {
      window.removeEventListener('pointerdown', wake, true);
      window.removeEventListener('keydown', wake, true);
      music.close();
    };
  }, [music]);

  useEffect(() => music.turn(isTuned), [music, isTuned]);
  useEffect(() => {
    if (props.trackBegan > 0) music.play({ seed: props.seed, bpm: props.bpm, key: props.musicKey, mood: props.mood, began: props.trackBegan });
  }, [music, props.seed, props.bpm, props.musicKey, props.mood, props.trackBegan]);
  useEffect(() => music.setLevel(phase === 0 ? 1 : phase === 1 ? 0.3 : isSpeaking ? 0.16 : 0.24), [music, phase, isSpeaking]);

  // The needle of the meter follows the music this page is really playing
  useEffect(() => {
    let frame = 0;
    let shown = 0;
    const draw = () => {
      const heard = music.loudness();
      shown += (heard - shown) * (heard > shown ? 0.35 : 0.04);
      needleRef.current?.setAttribute('transform', `rotate(${-48 + shown * 96} 100 118)`);
      if (eyeRef.current) eyeRef.current.style.setProperty('--glow', String(0.25 + shown * 0.75));
      frame = requestAnimationFrame(draw);
    };
    frame = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(frame);
  }, [music]);

  const isLive = phase === 2 || isSpeaking;
  const onAirLine = lamps.indexOf(2) + 1;
  const status = phase === 0 ? 'Music' : phase === 1 ? 'Mara' : callStep === 1 ? (isHeld ? `Line ${onAirLine} is talking` : `Line ${onAirLine}, go ahead`) : callStep === 2 ? 'Mara is listening' : onAirLine > 0 ? `Mara and line ${onAirLine}` : 'Mara';

  const pressKnob = useCallback(() => {
    music.unlock();
    props.onTune(!isTuned);
  }, [music, props, isTuned]);

  return (
    <div className={`nl-room ${isTuned ? 'is-tuned' : ''} ${props.isTyping ? 'is-typing' : ''}`}>
      <Sky />
      <div className="nl-set" role="group" aria-label="Night Line radio">
        <div className="nl-top">
          <div className="nl-glass">
            <div className="nl-scale" aria-hidden="true">
              {Array.from({ length: 41 }, (_, i) => (
                <i key={i} className={i % 5 === 0 ? 'is-long' : ''} style={{ left: `${2 + i * 2.4}%` }} />
              ))}
              {[88, 92, 96, 100, 104, 108].map((mark, i) => (
                <b key={mark} style={{ left: `${2 + i * 19.2}%` }}>{mark}</b>
              ))}
            </div>
            <div className="nl-name" style={{ left: `${STATION}%` }}>
              <span>Night Line</span>
            </div>
            <div className="nl-pointer" style={{ left: `${isTuned ? STATION : PARKED}%` }} aria-hidden="true" />
            <div className="nl-playing" aria-live="polite">
              {isTuned ? (
                <>
                  <span className="nl-small">{phase === 0 ? 'Now playing' : status}</span>
                  <span className="nl-title">{phase === 0 ? track : phase === 1 ? 'on the air' : 'on the phones'}</span>
                </>
              ) : (
                <>
                  <span className="nl-small">The set is off</span>
                  <span className="nl-title">Turn the knob</span>
                </>
              )}
            </div>
          </div>
          <button type="button" className="nl-knob" onClick={pressKnob} aria-pressed={isTuned} aria-label={isTuned ? 'Turn the radio off' : 'Tune in'}>
            <span className="nl-knob-cap" />
          </button>
        </div>

        <div className="nl-body">
          <div className="nl-left">
            <div className={`nl-onair ${isLive ? 'is-lit' : ''}`} role="status" aria-label={isLive ? 'On air' : 'Off air'}>
              <span>ON AIR</span>
            </div>
            <div className="nl-meter" aria-hidden="true">
              <svg viewBox="0 0 200 130">
                <path d="M 28 96 A 82 82 0 0 1 172 96" className="nl-arc" />
                <path d="M 138 52 A 82 82 0 0 1 172 96" className="nl-arc is-hot" />
                {Array.from({ length: 9 }, (_, i) => {
                  const angle = ((-48 + i * 12 - 90) * Math.PI) / 180;
                  return <line key={i} x1={100 + Math.cos(angle) * 74} y1={118 + Math.sin(angle) * 74} x2={100 + Math.cos(angle) * 84} y2={118 + Math.sin(angle) * 84} className="nl-tick" />;
                })}
                <text x="100" y="92" textAnchor="middle" className="nl-meter-name">MUSIC</text>
                <line ref={needleRef} x1="100" y1="118" x2="100" y2="34" className="nl-needle" transform="rotate(-48 100 118)" />
                <circle cx="100" cy="118" r="7" className="nl-pin" />
              </svg>
            </div>
            <div className={`nl-reels ${isTuned && phase === 0 ? 'is-turning' : isTuned ? 'is-slow' : ''}`} aria-hidden="true">
              <Reel />
              <div ref={eyeRef} className="nl-eye" />
              <Reel />
            </div>
          </div>

          <Paper lines={paper} status={status} />

          <div className="nl-right">
            <div className="nl-plates">
              <div className="nl-plate" aria-label={`It is 3:${String(minute).padStart(2, '0')} in the morning`}>
                <span className="nl-digits">3:{String(minute).padStart(2, '0')}</span>
                <span className="nl-small">always a.m.</span>
              </div>
              <div className="nl-plate" aria-label={`${listeners} listening`}>
                <span className="nl-digits">{String(Math.min(listeners, 999)).padStart(3, '0')}</span>
                <span className="nl-small">listening</span>
              </div>
            </div>
            <div className="nl-phones">
              <span className="nl-small">Phone lines</span>
              <div className="nl-keys">
                {lamps.map((lamp, i) => {
                  const line = i + 1;
                  const isMine = myLine === line;
                  const what = lamp === 2 ? 'on the air' : lamp === 1 ? 'waiting' : 'free';
                  return (
                    <button
                      type="button"
                      key={line}
                      className={`nl-key ${lamp === 2 ? 'is-live' : lamp === 1 ? 'is-waiting' : ''} ${isMine ? 'is-mine' : ''}`}
                      disabled={lamp !== 0 || myLine > 0}
                      onClick={props.onCallIn}
                      aria-label={`Line ${NUMBERS[i]}, ${what}${isMine ? ', yours' : lamp === 0 && myLine === 0 ? ', call in' : ''}`}
                    >
                      <i />
                      <span>{line}</span>
                      {isMine && <em>you</em>}
                    </button>
                  );
                })}
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

/** The roll of paper that the studio's teleprinter types the show on. Everything on it has been checked before it got here. */
function Paper({ lines, status }: { lines: PaperLine[]; status: string }) {
  const newest = lines.length > 0 ? lines[lines.length - 1] : null;
  const newestId = newest?.id ?? -1;
  const length = newest?.words.length ?? 0;
  const [typed, setTyped] = useState(0);
  const seenRef = useRef(-1);

  // It follows the newest line's number, not the list: when an older line is taken off, the typing of the newest goes on
  useEffect(() => {
    if (newestId === -1) return;

    // A page that opens in the middle of the show finds the last line already typed
    if (seenRef.current === -1) {
      seenRef.current = newestId;
      setTyped(length);
      return;
    }
    if (seenRef.current === newestId) return;
    seenRef.current = newestId;
    const began = performance.now();
    setTyped(0);
    let frame = 0;
    const type = () => {
      const now = Math.min(length, Math.floor(((performance.now() - began) / 1000) * TYPING));
      setTyped(now);
      if (now < length) frame = requestAnimationFrame(type);
    };
    frame = requestAnimationFrame(type);
    return () => cancelAnimationFrame(frame);
  }, [newestId, length]);

  return (
    <div className="nl-paper" aria-live="polite" aria-label="What is being said">
      <div className="nl-paper-head">
        <span>NIGHT LINE · PORT HALCYON</span>
        <span>{status}</span>
      </div>
      <div className="nl-lines">
        {lines.length === 0 && <p className="nl-stamp">On the air all night</p>}
        {lines.map((line) => {
          const isNewest = line === newest;
          const words = isNewest ? line.words.slice(0, typed) : line.words;
          return (
            <p key={line.id} className={`${line.line > 0 ? 'is-caller' : ''} ${isNewest ? 'is-newest' : ''}`}>
              <b>{line.line > 0 ? `LINE ${line.line}` : 'MARA'}</b>
              {words}
              {isNewest && typed < line.words.length && <i className="nl-caret" />}
            </p>
          );
        })}
      </div>
    </div>
  );
}

function Reel() {
  return (
    <svg viewBox="0 0 60 60" className="nl-reel">
      <circle cx="30" cy="30" r="28" className="nl-reel-rim" />
      <circle cx="30" cy="30" r="20" className="nl-reel-tape" />
      {[0, 120, 240].map((turn) => (
        <rect key={turn} x="27" y="8" width="6" height="14" rx="3" className="nl-reel-hole" transform={`rotate(${turn} 30 30)`} />
      ))}
      <circle cx="30" cy="30" r="5" className="nl-reel-hub" />
    </svg>
  );
}

/** The town outside the studio window: roofs, a few lit windows, and the station's mast. Always the same town. */
function Sky() {
  const town = useMemo(() => {
    let a = 20261226;
    const next = () => {
      a = (a * 1664525 + 1013904223) >>> 0;
      return a / 4294967296;
    };
    const houses: { x: number; w: number; h: number; lit: { x: number; y: number; slow: boolean }[] }[] = [];
    let x = -10;
    while (x < 1610) {
      const w = 46 + next() * 90;
      const h = 40 + next() * 150;
      const lit: { x: number; y: number; slow: boolean }[] = [];
      for (let wy = 14; wy < h - 12; wy += 22) {
        for (let wx = 9; wx < w - 12; wx += 18) {
          if (next() < 0.13) lit.push({ x: wx, y: wy, slow: next() < 0.3 });
        }
      }
      houses.push({ x, w, h, lit });
      x += w + 2 + next() * 10;
    }
    const far: { x: number; w: number; h: number }[] = [];
    for (let fx = -20; fx < 1620; ) {
      const w = 70 + next() * 120;
      far.push({ x: fx, w, h: 150 + next() * 170 });
      fx += w;
    }
    const stars = Array.from({ length: 70 }, () => ({ x: next() * 1600, y: next() * 250, r: 0.6 + next() * 1.3, wait: next() * 6 }));
    return { houses, stars, far };
  }, []);

  return (
    <svg className="nl-sky" viewBox="0 0 1600 420" preserveAspectRatio="xMidYMax slice" aria-hidden="true">
      <defs>
        <radialGradient id="nl-moon-glow">
          <stop offset="0" stopColor="#F3E6C8" stopOpacity="0.35" />
          <stop offset="1" stopColor="#F3E6C8" stopOpacity="0" />
        </radialGradient>
      </defs>
      {town.stars.map((star) => (
        <circle key={`${star.x} ${star.y}`} cx={star.x} cy={star.y} r={star.r} className="nl-star" style={{ animationDelay: `${star.wait}s` }} />
      ))}
      <circle cx="1270" cy="96" r="120" fill="url(#nl-moon-glow)" />
      <circle cx="1270" cy="96" r="34" className="nl-moon" />
      {town.far.map((block) => (
        <rect key={block.x} x={block.x} y={420 - block.h} width={block.w + 1} height={block.h} className="nl-far" />
      ))}
      <g className="nl-mast">
        <path d="M 330 420 L 352 96 L 374 420 M 338 300 L 366 300 M 342 230 L 362 230 M 346 160 L 358 160" />
        <circle cx="352" cy="92" r="5" className="nl-mast-light" />
      </g>
      {town.houses.map((house, i) => (
        <g key={house.x} transform={`translate(${house.x} ${420 - house.h})`}>
          <rect width={house.w} height={house.h} className="nl-house" />
          {house.lit.map((lit, j) => (
            <rect key={`${lit.x} ${lit.y}`} x={lit.x} y={lit.y} width="8" height="11" className={`nl-window ${lit.slow ? 'is-slow' : ''}`} style={{ animationDelay: `${(i * 7 + j * 3) % 11}s` }} />
          ))}
        </g>
      ))}
    </svg>
  );
}

export function createSetResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'nightline-set' ? SetNode : undefined);
}
