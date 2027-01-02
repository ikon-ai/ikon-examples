import type { PicturePoint } from './gestures';

export interface PuppetHand {
  x: number;
  y: number;
  size?: number;
  roll?: number;
  pinch?: number;
  curl?: number;
  edge?: number;
  flip?: boolean;
}

export const FILMS: Record<string, { length: number; hands: [number, PuppetHand][][] }>;
export function pose(hand: PuppetHand): number[][];
export function seen(hand: PuppetHand, wide: number, high: number): PicturePoint[];
export function filmAt(name: string, seconds: number): (PuppetHand | null)[];
