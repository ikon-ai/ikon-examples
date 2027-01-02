import type { Body } from './rules/move';

/** Reads the arena from the bytes that Rules/Snapshot.cs writes. Change both together. */
export const PREENS = 0;
export const ATTACKS = 2;
export const TAUNTS = 3;
export const POSES = 4;
export const BEATEN = 5;
export const GLOATS = 6;

export type HappeningKind = 'splat' | 'flung' | 'close' | 'helped' | 'yank' | 'returned' | 'pillarBroke' | 'learned' | 'began' | 'won' | 'lost';
const HAPPENINGS: HappeningKind[] = ['splat', 'flung', 'close', 'helped', 'yank', 'returned', 'pillarBroke', 'learned', 'began', 'won', 'lost'];

export interface Boss {
  mode: number;
  modeAt: number;
  x: number;
  z: number;
  facing: number;
  /** 0 to 1. */
  health: number;
}

export interface FighterState extends Body {
  seat: number;
  isAway: boolean;
  isThrowing: boolean;
  isSafe: boolean;
  /** 0 to 1. When it is full the leap is ready. */
  charge: number;
  damage: number;
  /** How many steps too early this one's inputs reach the server. */
  early: number;
}

export interface Attack {
  id: number;
  kind: number;
  side: number;
  start: number;
  warn: number;
  isLocked: boolean;
  target: number;
  x: number;
  z: number;
  x2: number;
  z2: number;
  fromX: number;
  fromZ: number;
  angle: number;
}

export interface Thrown {
  id: number;
  seat: number;
  pillar: number;
  start: number;
  flight: number;
  x: number;
  y: number;
  z: number;
}

export interface Happening {
  id: number;
  kind: HappeningKind;
  seat: number;
  other: number;
  power: number;
  step: number;
}

export interface Snapshot {
  step: number;
  boss: Boss;
  /** A bit for each pillar that stands. */
  pillars: number;
  falls: number;
  mostFalls: number;
  fighters: FighterState[];
  attacks: Attack[];
  thrown: Thrown[];
  happenings: Happening[];
}

export function readSnapshot(step: number, bytes: Uint8Array): Snapshot {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  let at = 0;
  const u8 = () => view.getUint8(at++);
  const i8 = () => view.getInt8(at++);
  const i16 = () => view.getInt16((at += 2) - 2, true);
  const u16 = () => view.getUint16((at += 2) - 2, true);
  const i32 = () => view.getInt32((at += 4) - 4, true);
  const m = () => i16() / 100;
  const angle = () => i16() / 10000;
  const list = <T>(read: () => T) => Array.from({ length: u8() }, read);

  const [mode, modeAt, pillars, falls, mostFalls, health, most] = [u8(), i32(), u8(), u8(), u8(), u16(), u16()];
  const boss = { mode, modeAt, x: m(), z: m(), facing: angle(), health: health / Math.max(1, most) };
  const fighters = list((): FighterState => {
    const [seat, bits] = [u8(), u8()];
    return {
      seat,
      mode: bits & 15,
      isAway: (bits & 16) !== 0,
      isThrowing: (bits & 32) !== 0,
      isSafe: (bits & 64) !== 0,
      x: m(),
      y: m(),
      z: m(),
      vx: m(),
      vy: m(),
      vz: m(),
      dx: i8() / 100,
      dz: i8() / 100,
      t: u8(),
      cool: u8(),
      charge: u8() / 100,
      damage: u16(),
      early: i8(),
    };
  });
  const attacks = list((): Attack => ({ id: i16(), kind: u8(), side: u8(), start: i32(), warn: u8(), isLocked: u8() === 1, target: i8(), x: m(), z: m(), x2: m(), z2: m(), fromX: m(), fromZ: m(), angle: angle() }));
  const thrown = list((): Thrown => ({ id: i16(), seat: u8(), pillar: i8(), start: i32(), flight: u8(), x: m(), y: m(), z: m() }));
  const happenings = list((): Happening => ({ id: i16(), kind: HAPPENINGS[u8()], seat: i8(), other: i8(), power: u8(), step: step - u8() }));
  return { step, boss, pillars, falls, mostFalls, fighters, attacks, thrown, happenings };
}
