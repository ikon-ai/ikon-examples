import type { Moment } from './scene/rider';

// The bytes that Marks.cs writes
const SIZE = 23;
export const STEPS_PER_MARK = 8;

export interface Mark extends Moment {
  steps: number;
  done: boolean;
}

function read(view: DataView, at: number): Mark {
  const flags = view.getUint8(at + 21);
  return {
    steps: view.getUint16(at, true),
    x: view.getFloat32(at + 2, true),
    y: view.getFloat32(at + 6, true),
    s: view.getFloat32(at + 10, true),
    heading: view.getInt8(at + 14) / 80,
    edge: view.getInt8(at + 15) / 100,
    crouch: view.getUint8(at + 16) / 200,
    spun: view.getInt16(at + 17, true) / 100,
    armLeft: view.getUint8(at + 19) / 250,
    armRight: view.getUint8(at + 20) / 250,
    air: (flags & 1) !== 0,
    fallen: (flags & 2) !== 0,
    done: (flags & 4) !== 0,
    v: view.getUint8(at + 22) / 5,
    isBig: false,
  };
}

const viewOf = (bytes: Uint8Array) => new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);

export function readPath(bytes: Uint8Array): Mark[] {
  const view = viewOf(bytes);
  return Array.from({ length: Math.floor(bytes.byteLength / SIZE) }, (_, i) => read(view, i * SIZE));
}

export function readRiders(bytes: Uint8Array): { client: number; mark: Mark }[] {
  const view = viewOf(bytes);
  const wide = SIZE + 4;
  return Array.from({ length: Math.floor(bytes.byteLength / wide) }, (_, i) => ({ client: view.getInt32(i * wide, true), mark: read(view, i * wide + 4) }));
}

const mix = (a: number, b: number, t: number) => a + (b - a) * t;

/** Where somebody was between two marks. Marks are in order of their steps. */
export function momentAt(marks: Mark[], steps: number): Mark {
  let low = 0;
  let high = marks.length - 1;
  while (low < high - 1) {
    const middle = (low + high) >> 1;
    if (marks[middle].steps <= steps) low = middle;
    else high = middle;
  }
  const a = marks[low];
  const b = marks[high];
  const t = b.steps === a.steps ? 1 : Math.min(1, Math.max(0, (steps - a.steps) / (b.steps - a.steps)));
  // After a landing the turns start from nothing again
  const spun = a.air && !b.air ? a.spun : mix(a.spun, b.spun, t);
  return {
    ...(t < 0.5 ? a : b),
    x: mix(a.x, b.x, t),
    y: mix(a.y, b.y, t),
    s: mix(a.s, b.s, t),
    heading: mix(a.heading, b.heading, t),
    edge: mix(a.edge, b.edge, t),
    crouch: mix(a.crouch, b.crouch, t),
    spun,
    v: mix(a.v, b.v, t),
    armLeft: mix(a.armLeft, b.armLeft, t),
    armRight: mix(a.armRight, b.armRight, t),
  };
}
