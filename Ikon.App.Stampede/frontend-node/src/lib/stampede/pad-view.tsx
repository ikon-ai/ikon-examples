import './stampede.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { appMessaging } from '@ikonai/sdk';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { HerdStateMessage } from '../../generated/protocol/herd-state';
import { HerdTallyMessage } from '../../generated/protocol/herd-tally';
import { TEAM_INKS, TEAM_WORDS, stampUrl } from './animals';
import { Clock } from './clock';
import { Hands } from './hands';
import {
  BEAT,
  BEAT_DARK_FROM,
  BEAT_DARK_UNTIL,
  BEAT_FROM,
  BEAT_PERIOD,
  BEAT_UNTIL,
  BEAT_WINDOW,
  FINAL,
  HOW_TO,
  INTRO,
  LOBBY,
  MUSTER,
  MUSTER_SHARE,
  PLAY,
  RATE,
  RESULT,
  ROPE,
  ROUND_NAMES,
  RUN,
  SIDE_NAMES,
  SPECIES_NAMES,
  TEAM_NAMES,
  ordinal,
  placeOf,
  readPoints,
  readState,
  sideOf,
  type State,
} from './wire';

type Asks = typeof DeviceOrientationEvent & { requestPermission?: () => Promise<'granted' | 'denied'> };

/** A short buzz in the hand. A browser allows it only once the person has touched the page. */
const buzz = (ms: number) => {
  if (navigator.userActivation?.hasBeenActive) navigator.vibrate?.(ms);
};

/** Degrees of tipping the phone away or towards oneself that steer all the way. */
const FULL_TILT = 22;

interface Mine {
  place: number;
  team: number;
  species: number;
  name: string;
}

/** A phone in the hall: its person's animal, and the one control of the round that is on. */
const PadNode = memo(function PadNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const mine: Mine = { place: Number(props.place ?? -1), team: Number(props.team ?? 0), species: Number(props.species ?? 0), name: String(props.name ?? '') };
  const openId = String(props.openId ?? '');
  const { client } = context;
  const [state, setState] = useState<State | null>(null);
  const [points, setPoints] = useState({ gained: 0, total: 0 });
  const [clock] = useState(() => new Clock());
  const handsRef = useRef<Hands | null>(null);
  const placeRef = useRef(mine.place);
  const toldRef = useRef<unknown>(null);

  useEffect(() => {
    placeRef.current = mine.place;
  }, [mine.place]);

  useEffect(() => {
    if (!client) return;
    const hands = new Hands(client);
    handsRef.current = hands;
    const messaging = appMessaging(client);
    let last: State | null = null;
    const offs = [
      messaging.on(HerdStateMessage, ({ Round, Tick, Data }) => {
        clock.hear(Tick);
        const next = readState(Round, Tick, Data);
        // Messages can overtake each other, and an older one must not turn the game back
        if (!next || (last && Tick < last.tick && Round === last.round)) return;
        last = next;
        hands.follow(next);
        setState(next);
      }),
      messaging.on(HerdTallyMessage, ({ Points }) => setPoints(readPoints(Points, placeRef.current))),
    ];
    hands.start();
    // A phone that comes out of a pocket says so at once
    const seen = () => hands.tell(true);
    document.addEventListener('visibilitychange', seen);
    return () => {
      offs.forEach((off) => off.close());
      hands.stop();
      document.removeEventListener('visibilitychange', seen);
      handsRef.current = null;
    };
  }, [client, clock]);

  useEffect(() => {
    if (!client || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [client, openId, context]);

  const picture = useMemo(() => stampUrl(mine.species, TEAM_INKS[mine.team]), [mine.species, mine.team]);
  const called = mine.name || `${SPECIES_NAMES[mine.species]} ${mine.place + 1}`;
  const hands = handsRef.current;
  const phase = state?.phase ?? LOBBY;
  const kind = state?.kind ?? -1;
  const playKey = `${state?.round}-${phase}`;

  return (
    <div className="herd-pad" style={{ background: TEAM_INKS[mine.team], color: TEAM_WORDS[mine.team] }}>
      <header>
        <img src={picture} alt="" />
        <div>
          <strong>{called}</strong>
          <span>Team {TEAM_NAMES[mine.team]}</span>
        </div>
      </header>
      <main>
        {!state ? null : phase === LOBBY ? (
          <>
            <div className="herd-seal">
              <img src={picture} alt={SPECIES_NAMES[mine.species]} />
            </div>
            <h1>You are in</h1>
            <p>Watch the big screen. The show starts there.</p>
            <p className="herd-quiet">{state.here} in the herd</p>
          </>
        ) : phase === INTRO ? (
          <>
            <p className="herd-quiet">{state.index + 1 === state.rounds ? 'Last round' : `Round ${state.index + 1} of ${state.rounds}`}</p>
            <h1>{ROUND_NAMES[Math.max(0, kind)]}</h1>
            <p>{HOW_TO[Math.max(0, kind)]}</p>
            <Countdown clock={clock} state={state} />
          </>
        ) : phase === PLAY && hands && kind === RUN ? (
          <Slide key={playKey} hands={hands} ink={TEAM_INKS[mine.team]} />
        ) : phase === PLAY && hands && kind === ROPE ? (
          <Pull key={playKey} hands={hands} state={state} team={mine.team} />
        ) : phase === PLAY && hands && kind === BEAT ? (
          <Drum key={playKey} hands={hands} clock={clock} state={state} />
        ) : phase === PLAY && hands && kind === MUSTER ? (
          <Keep key={playKey} hands={hands} state={state} team={mine.team} />
        ) : phase === RESULT ? (
          <>
            <p className="herd-quiet">{ROUND_NAMES[Math.max(0, kind)]}</p>
            <b className="herd-big">+{points.gained}</b>
            <p>for you, and +{state.gained[mine.team]} for {TEAM_NAMES[mine.team]}</p>
            <h2>
              {TEAM_NAMES[mine.team]} is {ordinal(placeOf(state.scores, mine.team))}
            </h2>
          </>
        ) : phase === FINAL ? (
          <>
            <h1>{finalWords(state.scores, mine.team)}</h1>
            <b className="herd-big">{points.total}</b>
            <p>points from you</p>
            <p className="herd-quiet">What a stampede.</p>
          </>
        ) : null}
      </main>
    </div>
  );
});

/** What a phone says of its team when the show is over. Teams that are level at the top share the win, as on the big screen. */
function finalWords(scores: number[], team: number) {
  const place = placeOf(scores, team);
  if (place > 1) return `${TEAM_NAMES[team]} is ${ordinal(place)}`;
  return scores.filter((score) => score === scores[team]).length > 1 ? `${TEAM_NAMES[team]} shares the win` : `${TEAM_NAMES[team]} wins`;
}

/** The last seconds before a round. The phone counts them itself, because the server only says now and then what time it is. */
function Countdown({ clock, state }: { clock: Clock; state: State }) {
  const [left, setLeft] = useState(4);
  const stateRef = useRef(state);

  useEffect(() => {
    stateRef.current = state;
  }, [state]);

  useEffect(() => {
    const count = () => setLeft(Math.max(1, Math.ceil((stateRef.current.length - clock.at(stateRef.current)) / RATE)));
    count();
    const timer = window.setInterval(count, 100);
    return () => window.clearInterval(timer);
  }, [clock]);

  return <b className="herd-big">{left <= 3 ? left : ''}</b>;
}

/** The run: the thumb slides up and down a track, or the phone is tipped. Letting go steers straight. */
function Slide({ hands, ink }: { hands: Hands; ink: string }) {
  const trackRef = useRef<HTMLDivElement | null>(null);
  const puckRef = useRef<HTMLElement | null>(null);
  const [isTilt, setIsTilt] = useState(false);
  const [canTilt] = useState(() => 'DeviceOrientationEvent' in window && matchMedia('(pointer: coarse)').matches);
  const [problem, setProblem] = useState('');
  const levelRef = useRef<number | null>(null);

  const show = useCallback(
    (steer: number) => {
      hands.steer = steer;
      const track = trackRef.current;
      if (track && puckRef.current) puckRef.current.style.transform = `translateY(${steer * (track.clientHeight / 2 - 68)}px)`;
    },
    [hands],
  );

  const from = (e: React.PointerEvent) => {
    const box = e.currentTarget.getBoundingClientRect();
    const to = Math.max(-1, Math.min(1, ((e.clientY - box.top) / box.height) * 2 - 1));
    // A thumb near the end of the track means all the way
    show(Math.max(-1, Math.min(1, to * 1.25)));
    hands.tell(false);
  };

  useEffect(() => {
    if (!isTilt) return;
    levelRef.current = null;
    const turn = (e: DeviceOrientationEvent) => {
      if (e.beta === null) return;
      // The way the phone is held when tilting starts counts as straight ahead
      levelRef.current ??= e.beta;
      const to = Math.max(-1, Math.min(1, (e.beta - levelRef.current) / FULL_TILT));
      show(Math.abs(to) < 0.08 ? 0 : -to);
    };
    window.addEventListener('deviceorientation', turn);
    return () => {
      window.removeEventListener('deviceorientation', turn);
      show(0);
    };
  }, [isTilt, show]);

  const toggle = async () => {
    setProblem('');
    if (isTilt) {
      setIsTilt(false);
      return;
    }
    const ask = (DeviceOrientationEvent as Asks).requestPermission;
    try {
      if (ask && (await ask.call(DeviceOrientationEvent)) !== 'granted') {
        setProblem('This phone does not share its tilt. Slide your thumb.');
        return;
      }
    } catch {
      // Refused without a question, so steering stays with the thumb
      setProblem('This phone does not share its tilt. Slide your thumb.');
      return;
    }
    setIsTilt(true);
  };

  const release = () => {
    if (isTilt) return;
    show(0);
    hands.tell(true);
  };

  return (
    <>
      <div
        ref={trackRef}
        className="herd-slide"
        role="slider"
        aria-label="Steer the herd up or down"
        aria-valuemin={-100}
        aria-valuemax={100}
        aria-valuenow={0}
        onPointerDown={(e) => {
          if (isTilt) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          from(e);
        }}
        onPointerMove={(e) => {
          if (!isTilt && e.currentTarget.hasPointerCapture(e.pointerId)) from(e);
        }}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
      >
        <span>UP</span>
        <i ref={puckRef} style={{ background: ink }} />
        <span>DOWN</span>
      </div>
      <p>{problem || (isTilt ? 'Tip the phone away from you or towards you' : 'Slide up or down')}</p>
      {canTilt && (
        <button type="button" className="herd-way" onClick={() => void toggle()}>
          {isTilt ? 'Steer with a thumb' : 'Steer by tilting'}
        </button>
      )}
    </>
  );
}

/** The rope: every tap pulls. */
function Pull({ hands, state, team }: { hands: Hands; state: State; team: number }) {
  const [taps, setTaps] = useState(0);
  const [isDown, setIsDown] = useState(false);
  const side = sideOf(team);
  const knot = state.rope?.knot ?? 0;
  // The knot from this side's view: to the left is winning
  const ours = side === 0 ? -knot : knot;

  return (
    <>
      <p>
        {SIDE_NAMES[side]} pull. {ours > 0.15 ? 'You are ahead!' : ours < -0.15 ? 'Pull harder!' : 'It is even.'}
      </p>
      <button
        type="button"
        className="herd-press"
        data-down={isDown}
        onPointerDown={() => {
          hands.tap();
          setTaps(hands.taps);
          setIsDown(true);
          buzz(8);
        }}
        onPointerUp={() => setIsDown(false)}
        onPointerCancel={() => setIsDown(false)}
        onPointerLeave={() => setIsDown(false)}
        onContextMenu={(e) => e.preventDefault()}
      >
        Pull
      </button>
      <div className="herd-meter herd-rope" aria-label="Where the knot is">
        <u style={{ left: `${50 - ours * 50}%` }} />
      </div>
      <div className="herd-ends">
        <span>Your line</span>
        <span>Their line</span>
      </div>
      <p className="herd-quiet">{taps} pulls</p>
    </>
  );
}

/** The beat: a ring closes on the drum with every beat, and a tap is measured against this phone's own picture of it. */
function Drum({ hands, clock, state }: { hands: Hands; clock: Clock; state: State }) {
  const ringRef = useRef<HTMLElement | null>(null);
  const stateRef = useRef(state);
  const [said, setSaid] = useState('');
  const [isDown, setIsDown] = useState(false);
  const [on, setOn] = useState(0);

  useEffect(() => {
    stateRef.current = state;
  }, [state]);

  useEffect(() => {
    let frame = 0;
    let shaken = -1;
    const tick = () => {
      frame = requestAnimationFrame(tick);
      const at = clock.at(stateRef.current);
      const beat = Math.floor(at / BEAT_PERIOD);
      const since = at / BEAT_PERIOD - beat;
      const isDark = beat >= BEAT_DARK_FROM && beat < BEAT_DARK_UNTIL;
      const ring = ringRef.current;
      if (!ring) return;
      // The ring is widest just after a beat and closes on the button for the next one
      ring.style.opacity = isDark || beat >= BEAT_UNTIL ? '0' : String(0.25 + 0.75 * since);
      ring.style.transform = `scale(${1.32 - 0.32 * since})`;
      if (beat !== shaken && !isDark && beat < BEAT_UNTIL) {
        shaken = beat;
        buzz(12);
      }
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [clock]);

  const at = clock.at(state);
  const beat = Math.floor(at / BEAT_PERIOD);
  const isDark = beat >= BEAT_DARK_FROM && beat < BEAT_DARK_UNTIL;

  const tap = () => {
    const now = clock.at(stateRef.current);
    const number = Math.round(now / BEAT_PERIOD);
    const off = ((now - number * BEAT_PERIOD) * 1000) / RATE;
    hands.beat(number, off);
    setIsDown(true);
    if (number < BEAT_FROM || number >= BEAT_UNTIL) return;
    const isOn = Math.abs(off) <= BEAT_WINDOW;
    setSaid(isOn ? 'On it!' : off < 0 ? 'Too early' : 'Too late');
    if (isOn) setOn((n) => n + 1);
  };

  return (
    <>
      <p>{beat < BEAT_FROM ? 'Find the beat' : isDark ? 'The drum has stopped. Keep the beat!' : beat >= BEAT_UNTIL ? 'And rest' : 'Tap when the ring closes'}</p>
      <button type="button" className="herd-press" data-down={isDown} onPointerDown={tap} onPointerUp={() => setIsDown(false)} onPointerCancel={() => setIsDown(false)} onPointerLeave={() => setIsDown(false)} onContextMenu={(e) => e.preventDefault()}>
        <i ref={ringRef} />
        Tap
      </button>
      <h2>{said || ' '}</h2>
      <p className="herd-quiet">{on} on the beat</p>
    </>
  );
}

/** The muster: the phone shows its team's colour, and holding it counts. */
function Keep({ hands, state, team }: { hands: Hands; state: State; team: number }) {
  const [isDown, setIsDown] = useState(false);
  const muster = state.muster;
  const place = muster?.place[team] ?? 0;
  const held = muster?.held[team] ?? 0;

  const set = (to: boolean) => {
    setIsDown(to);
    hands.hold = to;
    hands.tell(true);
  };

  // The control goes away with the round, and a finger that is still down then never says that it let go
  useEffect(
    () => () => {
      hands.hold = false;
    },
    [hands],
  );

  return (
    <>
      <h1>{TEAM_NAMES[team]}</h1>
      <p>{place > 0 ? `Together! ${TEAM_NAMES[team]} is ${ordinal(place)}.` : 'Show this colour. Find the others. Then all hold.'}</p>
      <button
        type="button"
        className="herd-press"
        data-down={isDown}
        onPointerDown={(e) => {
          e.currentTarget.setPointerCapture(e.pointerId);
          set(true);
        }}
        onPointerUp={() => set(false)}
        onPointerCancel={() => set(false)}
        onLostPointerCapture={() => isDown && set(false)}
        onContextMenu={(e) => e.preventDefault()}
      >
        Hold
      </button>
      <div className="herd-meter" aria-label={`${held} per cent of ${TEAM_NAMES[team]} hold`}>
        <i style={{ width: `${Math.min(100, held)}%` }} />
        <u style={{ left: `${MUSTER_SHARE}%` }} />
      </div>
      <p className="herd-quiet">
        {held}% of {TEAM_NAMES[team]} hold. {MUSTER_SHARE}% for two seconds does it.
      </p>
    </>
  );
}

export function createPadResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'stampede-pad' ? PadNode : undefined);
}
