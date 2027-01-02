import { ARENA, BOSS, RATE } from './rules/move';
import type { Attack } from './snapshot';

/** Where and when the attacks strike, for drawing them. Rules/Kit.cs decides with the same numbers. */
export const SLAP = 0;
export const SWEEP = 1;
export const STOMP = 2;
export const COMB = 3;
export const PERFUME = 4;
export const MIRROR = 5;
export const SPRAY = 6;
export const FLOP = 7;
export const CURLERS = 8;
export const RETURN = 9;

export const LEFT = 1;
export const STAY = 4;

export const SLAP_RADIUS = 3.2;
export const SECOND_RADIUS = 2.8;
export const SWEEP_REACH = 9.6;
export const SWEEP_STEPS = 34;
export const SWEEP_BACK = 50;
export const SWEEP_TURN = 2.7;
export const CLOUD_RADIUS = 4.2;
export const CLOUD_STEPS = 260;
export const MIRROR_STEPS = 180;
export const FAR_AWAY = 12;
export const SPRAY_STEPS = 160;
export const SPRAY_TURN = 3.3;
export const FLOP_RADIUS = 5.8;
export const CURLER_RADIUS = 1.9;
export const CURLER_EVERY = 9;
export const CURLER_COUNT = 9;
export const RETURN_RADIUS = 1.9;
export const COMB_LENGTH = 25;
const COMB_SPEED = 27;
const COMB_TURN = Math.trunc((COMB_LENGTH / COMB_SPEED) * RATE);
const RING_SPEED = 15;

export const strikesAt = (a: Attack) => a.start + a.warn;
export const secondSlap = (a: Attack) => (a.side === STAY ? 58 : 34);
const way = (a: Attack) => (a.side === LEFT ? -1 : 1);
const clamp = (v: number, low: number, high: number) => Math.max(low, Math.min(high, v));

/** Steps after the first strike until nothing is left of it. */
export function lastSteps(a: Attack): number {
  switch (a.kind) {
    case SLAP:
      return a.side === 0 ? 24 : secondSlap(a) + 20;
    case SWEEP:
      return SWEEP_BACK + SWEEP_STEPS;
    case STOMP:
      return ((ARENA * 2 - BOSS) / RING_SPEED) * RATE;
    case COMB:
      return COMB_TURN * 2;
    case PERFUME:
      return CLOUD_STEPS;
    case MIRROR:
      return MIRROR_STEPS;
    case SPRAY:
      return SPRAY_STEPS;
    case CURLERS:
      return CURLER_COUNT * CURLER_EVERY + 6;
    default:
      return 24;
  }
}

export const ringRadius = (t: number) => BOSS + (RING_SPEED * t) / RATE;

export function sweepAngle(a: Attack, t: number) {
  const along = t <= SWEEP_STEPS ? Math.max(0, t) : clamp(SWEEP_BACK + SWEEP_STEPS - t, 0, SWEEP_STEPS);
  return a.angle + way(a) * SWEEP_TURN * (0.5 - along / SWEEP_STEPS);
}

export const sprayAngle = (a: Attack, t: number) => a.angle + way(a) * SPRAY_TURN * (0.5 - clamp(t, 0, SPRAY_STEPS) / SPRAY_STEPS);

export function combReach(a: Attack, t: number) {
  const out = (COMB_SPEED * Math.min(t, COMB_TURN * 2 - t)) / RATE;
  return Math.max(0, a.x2 > 0 ? Math.min(out, a.x2) : out);
}

export function curlerSpot(id: number, i: number): [number, number] {
  const turn = id * 1.7 + i * 2.399963;
  const far = i === 0 ? 0 : 1.6 + 2.4 * Math.sqrt(i);
  return [Math.sin(turn) * far, Math.cos(turn) * far];
}

/** The way from one angle to another, the short way around. */
export function turnTo(from: number, to: number) {
  const turn = (to - from) % (Math.PI * 2);
  return turn > Math.PI ? turn - Math.PI * 2 : turn < -Math.PI ? turn + Math.PI * 2 : turn;
}
