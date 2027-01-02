// What the server sends, read from the bytes that Herd/Wire.cs packs. The numbers of the rounds are those in Herd/Rounds.cs:
// change them in both places.

/** Server steps in a second. */
export const RATE = 20;

export const LOBBY = 0;
export const INTRO = 1;
export const PLAY = 2;
export const RESULT = 3;
export const FINAL = 4;

export const RUN = 0;
export const ROPE = 1;
export const BEAT = 2;
export const MUSTER = 3;

export const GATES = 8;
/** The step at which the herd reaches the first fence, and the steps from one fence to the next. */
export const GATE_FIRST = 80;
export const GATE_APART = 60;

/** Steps from one beat to the next, and which beats count and which are played without the drum. */
export const BEAT_PERIOD = 12;
export const BEAT_FROM = 4;
export const BEAT_UNTIL = 56;
export const BEAT_DARK_FROM = 24;
export const BEAT_DARK_UNTIL = 40;
/** A tap counts when it is this close to the beat, in milliseconds. */
export const BEAT_WINDOW = 100;

/** Per cent of a team that has to hold. */
export const MUSTER_SHARE = 70;

export const TEAM_NAMES = ['Red', 'Gold', 'Blue', 'Green'];
export const SIDE_NAMES = ['Red + Gold', 'Blue + Green'];
export const ROUND_NAMES = ['The Run', 'The Rope', 'The Beat', 'The Muster'];
export const HOW_TO = [
  'Slide up or down. The herd goes where most of you steer.',
  'Red and Gold against Blue and Green. Tap to pull.',
  'Tap on the beat. Keep it going when the drum stops.',
  'Find your colour. Hold your phones at the same time.',
];
export const SPECIES_NAMES = ['Bison', 'Zebra', 'Giraffe', 'Rhino', 'Elephant', 'Ostrich', 'Gazelle', 'Warthog'];

export const sideOf = (team: number) => (team < 2 ? 0 : 1);

export interface State {
  round: number;
  /** The server step that this state is of. */
  tick: number;
  phase: number;
  /** The kind of round, or -1 when none is open. */
  kind: number;
  index: number;
  rounds: number;
  /** Steps left in the phase, or -1 when it waits for the host. */
  left: number;
  length: number;
  here: number;
  awake: number;
  scores: number[];
  gained: number[];
  sizes: number[];
  run?: { x: number; v: number; mean: number; next: number; passed: number; last: number; course: { center: number; half: number }[] };
  rope?: { knot: number; pull: number[]; winner: number };
  beat?: { last: number; mean: number; settled: number; teams: number[] };
  muster?: { held: number[]; kept: number[]; place: number[] };
}

export interface Member {
  place: number;
  team: number;
  species: number;
  isHere: boolean;
  isBot: boolean;
  /** A name that passed the check, or nothing. */
  name: string;
}

const HEADER = 36;

export function readState(round: number, tick: number, data: Uint8Array): State | null {
  if (data.length < HEADER) return null;
  const v = new DataView(data.buffer, data.byteOffset, data.byteLength);
  const four = (at: number) => [0, 1, 2, 3].map((i) => v.getUint16(at + 2 * i, true));
  const left = v.getUint16(4, true);
  const state: State = {
    round,
    tick,
    phase: v.getUint8(0),
    kind: v.getUint8(1) === 255 ? -1 : v.getUint8(1),
    index: v.getUint8(2),
    rounds: v.getUint8(3),
    left: left === 0xffff ? -1 : left,
    length: v.getUint16(6, true),
    here: v.getUint16(8, true),
    awake: v.getUint16(10, true),
    scores: four(12),
    gained: four(20),
    sizes: four(28),
  };
  const at = HEADER;
  if (state.kind === RUN && data.length >= at + 8 + 2 * GATES) {
    state.run = {
      x: v.getInt16(at, true) / 10000,
      v: v.getInt16(at + 2, true) / 1000,
      mean: v.getInt8(at + 4) / 100,
      next: v.getUint8(at + 5),
      passed: v.getUint8(at + 6),
      last: v.getUint8(at + 7),
      course: Array.from({ length: GATES }, (_, i) => ({ center: v.getInt8(at + 8 + 2 * i) / 100, half: v.getUint8(at + 9 + 2 * i) / 200 })),
    };
  } else if (state.kind === ROPE && data.length >= at + 5) {
    state.rope = { knot: v.getInt16(at, true) / 10000, pull: [v.getUint8(at + 2) / 10, v.getUint8(at + 3) / 10], winner: v.getUint8(at + 4) === 255 ? -1 : v.getUint8(at + 4) };
  } else if (state.kind === BEAT && data.length >= at + 7) {
    state.beat = { last: v.getUint8(at), mean: v.getUint8(at + 1), settled: v.getUint8(at + 2), teams: [0, 1, 2, 3].map((i) => v.getUint8(at + 3 + i)) };
  } else if (state.kind === MUSTER && data.length >= at + 12) {
    state.muster = { held: [0, 1, 2, 3].map((i) => v.getUint8(at + 3 * i)), kept: [0, 1, 2, 3].map((i) => v.getUint8(at + 3 * i + 1)), place: [0, 1, 2, 3].map((i) => v.getUint8(at + 3 * i + 2)) };
  }
  return state;
}

export function readRoster(data: Uint8Array): Member[] {
  const v = new DataView(data.buffer, data.byteOffset, data.byteLength);
  const letters = new TextDecoder();
  const herd: Member[] = [];
  let at = 2;
  for (let i = v.getUint16(0, true); i > 0 && at + 6 <= data.length; i--) {
    const long = v.getUint8(at + 5);
    herd.push({ place: v.getUint16(at, true), team: v.getUint8(at + 2), species: v.getUint8(at + 3), isHere: (v.getUint8(at + 4) & 1) !== 0, isBot: (v.getUint8(at + 4) & 2) !== 0, name: letters.decode(data.subarray(at + 6, at + 6 + long)) });
    at += 6 + long;
  }
  return herd;
}

/** A place's points of the last round and in all. */
export function readPoints(points: Uint8Array, place: number): { gained: number; total: number } {
  if (place < 0 || 4 * place + 4 > points.length) return { gained: 0, total: 0 };
  const v = new DataView(points.buffer, points.byteOffset, points.byteLength);
  return { gained: v.getUint16(4 * place, true), total: v.getUint16(4 * place + 2, true) };
}

export function readBest(best: Uint8Array): number[] {
  const v = new DataView(best.buffer, best.byteOffset, best.byteLength);
  return Array.from({ length: best.length >> 1 }, (_, i) => v.getUint16(2 * i, true));
}

/** What an animal without a name of its own is called. The server says the same in Animal.Shown. */
export const shownName = (member: { name: string; species: number; place: number }) => member.name || `${SPECIES_NAMES[member.species]} ${member.place + 1}`;

/** 1 for the team with the most points. Teams with the same points share a place. */
export const placeOf = (scores: number[], team: number) => 1 + scores.filter((s) => s > scores[team]).length;

export const ordinal = (place: number) => ['1st', '2nd', '3rd', '4th'][place - 1] ?? `${place}th`;
