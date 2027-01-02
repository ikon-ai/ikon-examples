export type PartKind = 'Body' | 'Head' | 'Leg' | 'Arm' | 'Wing' | 'Tail' | 'Eye' | 'Mouth';
export type Gait = 'Hop' | 'Walk' | 'Fly';
export type Doing = 'Arrive' | 'Wander' | 'Rest' | 'Play' | 'Chase' | 'Flee' | 'Hide' | 'Seek' | 'Give' | 'Take' | 'Startled';
export type Voice = 'Squeaky' | 'Growly' | 'Singing' | 'Whispery' | 'Booming' | 'Croaky';

/** In fractions of the cut-out. */
export interface Area {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

export interface Spot {
  x: number;
  y: number;
}

/** A piece of the creature on the sheet of pieces: where it is there, and where it belongs in the cut-out, in pixels. */
export interface Piece {
  x: number;
  y: number;
  width: number;
  height: number;
  left: number;
  top: number;
}

/** A part that turns on a pin. */
export interface Limb {
  kind: PartKind;
  piece: Piece;
  joint: Spot;
  tip: Spot;
  reach: number;
  parent: number;
}

export interface Feature {
  kind: PartKind;
  box: Area;
  lid: string;
  line: string;
  parent: number;
}

export interface Beast {
  id: string;
  url: string;
  /** The sheet of the puppet's pieces. Empty for a creature without limbs, whose cut-out is all of it. */
  partsUrl: string;
  body: Piece | null;
  width: number;
  height: number;
  facing: 'Left' | 'Right' | 'Front';
  name: string;
  voice: Voice;
  gait: Gait;
  limbs: Limb[];
  features: Feature[];
  seed: number;
}

/** One stretch of a creature's life, between two moments on the meadow's clock. Places are x, y and height. */
export interface Move {
  id: string;
  doing: Doing;
  from: [number, number, number];
  to: [number, number, number];
  start: number;
  end: number;
  with: string | null;
}

export interface Said {
  id: string;
  text: string;
  at: number;
  until: number;
}

export interface Scene {
  now: number;
  moves: Move[];
  said: Said[];
}

export interface World {
  hides: [number, number][];
  sheet: [number, number];
  arriveTime: number;
}

/** The same numbers every time from the same seed. */
export function random(seed: number): () => number {
  let state = seed >>> 0;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
