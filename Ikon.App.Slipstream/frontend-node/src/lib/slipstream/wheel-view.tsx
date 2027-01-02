import { useEffect, useRef, useState } from 'react';
import { appMessaging } from '@ikonai/sdk';
import { RaceInputMessage } from '../../generated/protocol/race-input';
import { RaceStateMessage } from '../../generated/protocol/race-state';
import type { Game } from './game';
import { AWAY, toFlags, type Pedal } from './hands';
import { FIELDS, GO, makeTrack, newRace, load, progress, RATE, type Race } from './rules/drive';
import { Tilt } from './tilt';
import { CAR_COLORS, isLight, ordinal, type SeatInfo, type Track } from './track';

/** Messages in a second. Each is complete, so a lost one costs a thirtieth of a second. */
const SENDS = 30;

interface Gauge {
  place: number;
  lap: number;
  kmh: number;
  boost: number;
  draft: number;
  time: number;
  isDone: boolean;
}

const START: Gauge = { place: 0, lap: 1, kmh: 0, boost: 0.25, draft: 0, time: -4, isDone: false };

/** A phone as the wheel of a car on the big screen. */
export function WheelView({ client, track, seats, me, phase, race, laps }: { client: ConstructorParameters<typeof Game>[0]; track: Track; seats: SeatInfo[]; me: number; phase: string; race: number; laps: number }) {
  const seat = seats.find((s) => s.client === me);
  const number = seat?.number ?? -1;
  const color = CAR_COLORS[Math.max(0, number)];
  const [gauge, setGauge] = useState(START);
  const [hand, setHand] = useState(0);
  const [down, setDown] = useState<ReadonlySet<Pedal>>(() => new Set());
  const [isTilt, setIsTilt] = useState(false);
  const [canTilt] = useState(() => 'DeviceOrientationEvent' in window);
  const [problem, setProblem] = useState('');
  const handRef = useRef(0);
  const pedalsRef = useRef(new Set<Pedal>());
  const gripRef = useRef<{ id: number; x: number } | null>(null);
  const [tilt] = useState(() => new Tilt());

  useEffect(() => () => tilt.stop(), [tilt]);

  // Hears the race, for the numbers on the phone and the knocks in the hand
  useEffect(() => {
    if (phase !== 'racing' || number < 0) return;
    const messaging = appMessaging(client);
    const state: Race = newRace(makeTrack(track), laps, 8);
    let hurt = 0;
    let boost = false;
    let told = 0;
    const off = messaging.on(RaceStateMessage, ({ Race: no, Step, Cars }) => {
      if (no !== race) return;
      const cars = new Float32Array(Cars.slice().buffer);
      if (cars.length < FIELDS.length * 8) return;
      load(state, Step, cars);
      const car = state.cars[number];
      if (car.hurt > hurt + 0.15) navigator.vibrate?.(Math.round(30 + 140 * car.hurt));
      hurt = car.hurt;
      const isBoosting = (car.flags & 16) !== 0;
      if (isBoosting && !boost) navigator.vibrate?.([25, 20, 45]);
      boost = isBoosting;
      if (performance.now() - told < 90) return;
      told = performance.now();
      const far = (i: number) => (state.cars[i].done ? 1e6 - state.cars[i].done : progress(state.track, state.cars[i]));
      setGauge({ place: 1 + state.cars.filter((_, i) => far(i) > far(number)).length, lap: Math.max(1, Math.min(laps, car.lap)), kmh: Math.round(Math.hypot(car.vx, car.vz) * 4.6), boost: car.boost, draft: car.draft, time: (Step - GO) / RATE, isDone: car.done > 0 });
    });
    return () => {
      off.close();
      setGauge(START);
    };
  }, [client, track, laps, phase, race, number]);

  useEffect(() => {
    if (phase !== 'racing' || number < 0) return;
    const messaging = appMessaging(client);
    let usedAt = performance.now();
    const pedals = pedalsRef.current;
    const timer = setInterval(() => {
      if (tilt.isOn) {
        handRef.current = tilt.hand;
        setHand(tilt.hand);
      }
      const at = Math.round(handRef.current * 100);
      // A phone that lies on the table gives the car back to the computer
      if (pedalsRef.current.size > 0 || (!tilt.isOn && at !== 0)) usedAt = performance.now();
      else if (performance.now() - usedAt > AWAY * 1000) return;
      messaging.send(RaceInputMessage, { Race: race, Step: 0, Inputs: Uint8Array.from([at & 255, toFlags(pedalsRef.current, at)]) });
    }, 1000 / SENDS);
    return () => {
      clearInterval(timer);
      // The pedals leave the page with the race, and a pedal that was held then never hears the finger go
      pedals.clear();
      setDown(new Set());
      gripRef.current = null;
      handRef.current = 0;
      setHand(0);
    };
  }, [client, phase, race, number, tilt]);

  if (!seat || phase !== 'racing') return <div className="slip slip-wheel" style={{ background: seat ? color : undefined }} />;

  const press = (name: Pedal, isDown: boolean) => {
    if (isDown) pedalsRef.current.add(name);
    else pedalsRef.current.delete(name);
    setDown(new Set(pedalsRef.current));
    if (isDown) navigator.vibrate?.(10);
  };
  const pedal = (name: Pedal) => ({
    'data-down': down.has(name),
    onPointerDown: (e: React.PointerEvent) => {
      e.currentTarget.setPointerCapture(e.pointerId);
      press(name, true);
    },
    onPointerUp: () => press(name, false),
    onPointerCancel: () => press(name, false),
    onContextMenu: (e: React.MouseEvent) => e.preventDefault(),
  });
  const turn = (to: number) => {
    handRef.current = to;
    setHand(to);
  };
  const toggleTilt = async () => {
    setProblem('');
    if (isTilt) tilt.stop();
    else if (!(await tilt.start())) {
      setProblem('This phone does not share its tilt. Slide your thumb to steer.');
      return;
    }
    turn(0);
    setIsTilt(!isTilt);
  };

  return (
    <div className="slip slip-wheel" style={{ background: color, color: isLight(number) ? '#0B2523' : '#FFFFFF' }}>
      <header>
        <b>
          {gauge.place > 0 ? ordinal(gauge.place) : ' '}
        </b>
        <span>
          <strong>{seat.name}</strong>
          {gauge.isDone ? 'At the finish' : gauge.time < 0 ? 'Get ready' : gauge.lap === laps ? 'Last lap' : `Lap ${gauge.lap} of ${laps}`}
        </span>
        <span className="slip-wheel-speed">{gauge.kmh}</span>
      </header>
      <div className="slip-wheel-boost" data-tow={gauge.draft > 0.3}>
        <i style={{ transform: `scaleX(${gauge.boost})` }} />
        <span>{gauge.draft > 0.3 ? 'Slipstream' : 'Boost'}</span>
      </div>
      <div
        className="slip-rim-pad"
        aria-label="Slide to steer"
        onPointerDown={(e) => {
          if (isTilt) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          gripRef.current = { id: e.pointerId, x: e.clientX };
        }}
        onPointerMove={(e) => {
          const grip = gripRef.current;
          if (!grip || grip.id !== e.pointerId) return;
          const reach = Math.min(84, e.currentTarget.clientWidth * 0.34);
          const to = Math.max(-1, Math.min(1, (e.clientX - grip.x) / reach));
          if (Math.abs(e.clientX - grip.x) > reach) grip.x = e.clientX - to * reach;
          turn(Math.sign(to) * Math.abs(to) ** 1.3);
        }}
        onPointerUp={() => {
          gripRef.current = null;
          if (!isTilt) turn(0);
        }}
        onPointerCancel={() => {
          gripRef.current = null;
          if (!isTilt) turn(0);
        }}
      >
        <svg viewBox="-60 -60 120 120" style={{ transform: `rotate(${hand * 95}deg)` }} aria-hidden="true">
          <circle r="46" fill="none" stroke="currentColor" strokeWidth="13" />
          <path d="M-42 -6 H42 V8 H12 L7 42 H-7 L-12 8 H-42 Z" fill="currentColor" />
          <rect x="-4" y="-52" width="8" height="12" fill="#FFF6EA" />
        </svg>
        <p>{problem || (isTilt ? 'Tilt the phone to steer' : 'Slide to steer')}</p>
      </div>
      <div className="slip-pedals">
        <button type="button" className="slip-pedal-boost" {...pedal('boost')}>
          Boost
        </button>
        <button type="button" className="slip-pedal-brake" {...pedal('brake')}>
          Brake
        </button>
        <button type="button" className="slip-pedal-gas" {...pedal('gas')}>
          Gas
        </button>
      </div>
      {canTilt && (
        <button type="button" className="slip-wheel-way" onClick={() => void toggleTilt()}>
          {isTilt ? 'Steer with a thumb' : 'Steer by tilting'}
        </button>
      )}
    </div>
  );
}
