import type { Mountain } from '../mountain';

export interface Gate {
  s: number;
  x: number;
  half: number;
}

export interface Jump extends Gate {
  long: number;
  high: number;
}

export interface TreeSpot {
  s: number;
  x: number;
  /** Stands where a rider can hit it. */
  near: boolean;
  size: number;
  turn: number;
  shade: number;
}

export interface Slope {
  length: number;
  end: number;
  center(s: number): number;
  half(s: number): number;
  terrain(x: number, s: number): number;
  ground(x: number, s: number): number;
  rampOf(jump: Jump, x: number, s: number): number;
  line(s: number): number;
  gates: Gate[];
  jumps: Jump[];
  trees: TreeSpot[];
}

export type RideEvent = 'gate' | 'miss' | 'jump' | 'land' | 'touch' | 'fall' | 'tree' | 'finish';

export interface Ride {
  /** Steps since the start, 60 a second. */
  t: number;
  x: number;
  s: number;
  y: number;
  v: number;
  vy: number;
  heading: number;
  edge: number;
  crouch: number;
  air: boolean;
  vx: number;
  vs: number;
  flown: number;
  flight: number;
  /** 1, or less in the middle of a big jump. */
  slow: number;
  spun: number;
  spinning: number;
  boost: number;
  fallen: number;
  gate: number;
  gates: number;
  longest: number;
  /** Half turns in the best landed jump. */
  spins: number;
  falls: number;
  done: boolean;
  time: number;
  events: RideEvent[];
}

export interface Hands {
  lean: number;
  crouch: number;
  jump: boolean;
  spin: number;
}

export const TICK: number;
export const EDGE: number;
export const RUNOUT: number;
export const LONGEST_SECONDS: number;
export function randomFrom(seed: number): () => number;
export function makeSlope(mountain: Mountain): Slope;
export const JUMP: number;
export const SPIN_RIGHT: number;
export const SPIN_LEFT: number;
export function newRide(slope: Slope): Ride;
export function step(slope: Slope, ride: Ride, lean: number, crouch: number, jump: boolean, spin: number): void;
export function play(slope: Slope, ride: Ride, lean: number, crouch: number, flags: number): void;
export function pilot(slope: Slope, ride: Ride, sway?: number): Hands;
