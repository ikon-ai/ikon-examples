import type { HandLike } from './lump';

export interface PicturePoint {
  x: number;
  y: number;
  z?: number;
}

export interface SeenHand extends HandLike {
  roll: number;
  /** The 21 points in the room: x, y and how far each is in front of the wrist. */
  points: number[][];
}

export const FEEL: Record<string, number>;
export function createHand(): { read(points: PicturePoint[] | null, time: number, wide: number, high: number): SeenHand; hand: SeenHand };
export function pairUp(before: (number[] | null)[], found: number[][]): [number, number];
