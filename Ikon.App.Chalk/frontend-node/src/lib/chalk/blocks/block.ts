import type { Numbers } from '../formula';
import type { Pen, Point } from '../pen';
import type { Scene } from '../scene';

/** What a drawing knows at one moment. */
export interface Moment {
  scene: Scene;
  /** The knobs' numbers, and everything that is worked out from them. */
  v: Numbers;
  /** The words of the drawing, by name. */
  o: Record<string, string>;
  /** Seconds since the drawing came to the board, and since the last moment. */
  t: number;
  dt: number;
  /** What the drawing remembers from one moment to the next, such as where its particles are. */
  memory: Record<string, unknown>;
  /**
   * A place where a hand can take hold of one or two knobs.
   * `at` says where it is for any numbers, and the board works out the numbers for where the hand is.
   */
  grip: (knobs: string[], at: (v: Numbers) => Point, part?: string) => void;
}

export type Block = (p: Pen, m: Moment) => void;

/** Keeps something between two moments. */
export function keep<T>(m: Moment, name: string, make: () => T): T {
  return (m.memory[name] ??= make()) as T;
}

/** Moves a kept number towards another one, so that nothing jumps. */
export function ease(m: Moment, name: string, to: number, quick = 8): number {
  const from = (m.memory[name] as number | undefined) ?? to;
  const now = from + (to - from) * (1 - Math.exp(-quick * m.dt));
  m.memory[name] = now;
  return now;
}

export const clamp = (x: number, low: number, high: number) => Math.min(high, Math.max(low, x));
