export const D: number;
export const LINK: number;
export const JOIN: number;
export const MIN_PIECE: number;
export const MOST_PIECES: number;
export const ROOM: [number, number, number];
export const REACH: number;
export const GRAINS: number;
export const FINE: number;
export const FIELD_REACH: number;
export const FIELD_LEVEL: number;
export const GRAB: 1;
export const MOVE: 2;
export const END: 3;
export const PUSH: 4;
export const CUT: 5;
export const TURN: 6;

export interface Lump {
  n: number;
  x: number[];
  y: number[];
  z: number[];
  /** 1 where a hand has just been, cooling to 0. */
  heat: number[];
  /** 0 and 1 are pieces, 2 is a crumb on its way back. */
  piece: number[];
  /** The tick after which a tool last moved each grain, or 0. */
  touched: number[];
  pieces: number;
  sizes: number[];
  /** How many holds there are. */
  held: number;
  /** How far the grain that moved most went in the last settling. */
  moved: number;
  tick: number;
}

export type Tool =
  | { k: 1; id: number; x: number; y: number; z: number; r: number; set: number[] }
  | { k: 2; id: number; x: number; y: number; z: number; roll: number }
  | { k: 3; id: number }
  | { k: 4; id: number; x: number; y: number; z: number; px: number; py: number; pz: number; r: number }
  | { k: 5; id: number; x: number; y: number; z: number; nx: number; ny: number; nz: number }
  | { k: 6; id: number; a: number };

/** A hand as the rules want it. gestures.js makes one from a camera's points, and a mouse or a finger plays one. */
export interface HandLike {
  seen: boolean;
  x: number;
  y: number;
  vx: number;
  vy: number;
  size: number;
  /** How much nearer than at rest, as the logarithm of how much larger it looks. */
  depth: number;
  pinch: boolean;
  grip: boolean;
  chop: boolean;
  open: boolean;
  /** How far it turned since the last picture, counter-clockwise. */
  rolled: number;
  tips: number[][];
}

export interface HandMemory {
  id: number;
  holding: boolean;
  turning: boolean;
  /** Where the hand is in the room. */
  at: [number, number, number];
}

export function blankLump(): Lump;
export function newLump(): Lump;
export function settle(lump: Lump, iterations: number): void;
export function apply(lump: Lump, tools: Tool[]): void;
export function letGo(lump: Lump, first: number, count: number): void;
export function grabSet(lump: Lump, x: number, y: number, z: number, r: number, isThrough?: boolean): number[];
export function frontAt(lump: Lump, x: number, y: number, r: number): { i: number; z: number } | null;
export function packTools(tools: Tool[]): number[];
export function unpackTools(numbers: ArrayLike<number>, first: number): Tool[];
export function pack(lump: Lump): number[];
export function unpack(lump: Lump, numbers: ArrayLike<number>): void;
export function newHandMemory(first: number): HandMemory;
export function handTools(lump: Lump, hand: HandLike | null, mem: HandMemory): Tool[];
