export interface Body {
  x: number;
  y: number;
  z: number;
  vx: number;
  vy: number;
  vz: number;
  /** The way of the last dodge, or the way down after a leap. */
  dx: number;
  dz: number;
  mode: number;
  /** Steps in this mode. */
  t: number;
  /** Steps until the next dodge. */
  cool: number;
}
export interface Hands {
  x: number;
  z: number;
  buttons: number;
}
export interface Place {
  x: number;
  z: number;
  r: number;
}
export const RATE: number;
export const ARENA: number;
export const BOSS: number;
export const HEAD: number;
export const PILLARS: Place[];
export const PUFFS: Place[];
export const FREE: number;
export const DODGE: number;
export const BOUNCE: number;
export const FLUNG: number;
export const LEAP: number;
export const DODGING: number;
export const THROWING: number;
export const SPECIAL: number;
export const DODGE_STEPS: number;
export const DODGE_REST: number;
export const FLUNG_STEPS: number;
export const JUMP_STEPS: number;
export const LEAP_STEPS: number;
export function move(body: Body, input: Hands, world: { x: number; z: number; pillars: number }): void;
