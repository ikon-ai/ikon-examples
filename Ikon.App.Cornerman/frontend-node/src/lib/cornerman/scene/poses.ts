import type { FighterNow, MoveName, PhaseName } from '../state';
import type { Look } from './face';

/** A hand, measured from its shoulder in arm lengths: out to the side, up, and forward. */
export type Hand = [number, number, number];

/** How a creature holds itself at one moment. */
export interface Pose extends Look {
  /** Leans forward, to its left, and turns at the hips, in radians. */
  pitch: number;
  roll: number;
  twist: number;
  /** Turns over completely, forward, in radians. */
  spin: number;
  lift: number;
  /** 1 as it stands, less when it crouches. */
  tall: number;
  swell: number;
  leftX: number; leftY: number; leftZ: number;
  rightX: number; rightY: number; rightZ: number;
  headX: number; headY: number; headZ: number;
}

export type Feet = 'floor' | 'tucked' | 'sitting' | 'flailing';

export interface Stance {
  pose: Pose;
  feet: Feet;
  /** How quickly it gets there, about this many times a second, and how much it bounces: 1 is none. */
  quick: number;
  damp: number;
  /** Fingers that wiggle, 0 to 1. */
  fingers: number;
  holds: 'pie' | null;
  /** Follows without a spring, because it turns all the time. */
  isSpinning?: boolean;
}

export const REST: Pose = {
  pitch: 0.06, roll: 0, twist: 0, spin: 0, lift: 0, tall: 1, swell: 0,
  leftX: 0.35, leftY: -0.12, leftZ: 0.72, rightX: 0.35, rightY: -0.12, rightZ: 0.72,
  headX: 0, headY: 0, headZ: 0,
  open: 0.05, smile: 0.4, wide: 1, tongue: 0, lookX: 0, lookY: 0, lidTop: 0.12, lidLow: 0.05, brow: 0.35, tilt: 0.1, dizzy: 0,
};

const hands = (left: Hand, right: Hand = left) => ({ leftX: left[0], leftY: left[1], leftZ: left[2], rightX: right[0], rightY: right[1], rightZ: right[2] });
const ease = (t: number) => { const k = Math.min(1, Math.max(0, t)); return k * k * (3 - 2 * k); };

/** How somebody feels, from the numbers the server sends. */
function mood(f: FighterNow): Partial<Pose> {
  if (f.sulk > 0) return { smile: -0.9, tilt: 0.7, lidTop: 0.5, brow: 0.1, headX: 0.18, lookX: 0.6, lookY: -0.4, ...hands([-0.1, -0.28, 0.5]) };
  if (f.breath < 22) return { open: 0.55, tongue: 1, smile: -0.1, tilt: -0.5, lidTop: 0.4, brow: 0.5, headX: 0.12 };
  if (f.nerve < 42) return { smile: -0.65, tilt: -0.9, brow: 0.75, lidTop: 0.02, open: 0.18, wide: 0.7, ...hands([0.1, 0.18, 0.55]) };
  if (f.balance < 35) return { smile: -0.35, tilt: -0.6, brow: 0.6, lidTop: 0.25, open: 0.2 };
  return f.nerve > 82 ? { smile: 0.95, brow: 0.55, lidLow: 0.3, open: 0.22 } : {};
}

/** The pose for what a fighter does now. t is the time in seconds, and who shifts it so that two never move alike. */
export function stanceOf(f: FighterNow, move: MoveName, phase: PhaseName, t: number, who: number, isCalm: boolean): Stance {
  const { age, windup, strike } = f;
  const before = windup > 0.2 ? Math.min(1, age / windup) : 1;
  const isWinding = age < windup;
  const after = Math.max(0, age - windup);
  const hit = Math.min(1, after / Math.max(0.05, strike));
  const beat = t * 5.2 + who * 2;
  const bounce = isCalm ? 0.3 : 1;
  const base: Pose = { ...REST, ...mood(f) };
  const make = (pose: Partial<Pose>, rest: Partial<Omit<Stance, 'pose'>> = {}): Stance => ({ pose: { ...base, ...pose }, feet: 'floor', quick: 9, damp: 0.55, fingers: 0, holds: null, ...rest });
  const shiver = isCalm ? 0 : Math.sin(t * 46) * 0.035 * before;

  switch (move) {
    case 'circle':
      return make({ pitch: 0.24, tall: 0.88 + Math.sin(t * 17) * 0.03, roll: f.side * 0.2, ...hands([0.25, -0.25, 0.55]), open: 0.1, smile: 0.6, lidTop: 0.3, tilt: 0.5 });
    case 'away':
      return make({ pitch: -0.12, tall: 0.96 + Math.sin(t * 8) * 0.03, ...hands([0.2, 0.05, 0.75]), open: 0.6, tongue: 0.8, smile: 0, brow: 0.6, tilt: -0.4, swell: Math.sin(t * 8) * 0.05 });
    case 'duck':
      return make({ tall: 0.56, pitch: 0.34, headX: 0.35, ...hands([-0.05, 0.62, 0.28]), lidTop: 0.95, lidLow: 0.7, smile: -0.5, brow: 0.2, tilt: -0.7 }, { quick: 20, damp: 0.6 });
    case 'jump': {
      const k = Math.min(1, age / Math.max(0.5, windup + strike));
      return make({ lift: Math.max(0, 1.5 * 4 * k * (1 - k)) + (k < 0.98 ? 0.12 : 0), tall: 1.12, pitch: -0.06, ...hands([0.75, 0.7, 0.1]), open: 0.8, smile: 0.7, brow: 0.95, lidTop: 0, tilt: -0.3 }, { feet: 'tucked', quick: 22, damp: 0.75 });
    }
    case 'dodge':
      return make({ roll: f.side * 0.55, tall: 0.92, twist: f.side * -0.3, ...hands([0.75, 0.42, 0.15]), open: 0.4, wide: 0.6, brow: 0.9, lidTop: 0, tilt: -0.5 }, { quick: 18, damp: 0.5 });
    case 'brace':
      return make({ tall: 0.82, pitch: 0.16, swell: 0.09, ...hands([-0.28, 0.02, 0.6]), smile: -0.6, wide: 1.2, open: 0.02, tilt: 0.95, lidTop: 0.45, lidLow: 0.35, brow: 0.05 }, { quick: 18 });
    case 'coil':
      return make({ tall: 0.8 + Math.sin(t * 12) * 0.018, pitch: 0.28, ...hands([0.25, -0.35, 0.35]), lidTop: 0.42, tilt: 0.7, smile: 0.25, open: 0, roll: shiver, headY: Math.sin(t * 2.4) * 0.12 }, { quick: 12 });

    case 'belly':
      return isWinding
        ? make({ pitch: -0.42 * ease(before * 1.5), swell: 0.2 * ease(before * 1.3), tall: 1 - 0.1 * before, roll: shiver, ...hands([0.6, 0.2, -0.55]), open: 0, smile: -0.2, wide: 0.6, tilt: 0.9, brow: 0.1, lidTop: 0.3 }, { quick: 8 })
        : make({ pitch: -0.3, swell: 0.26 * (1 - hit * 0.6), tall: 1.05, ...hands([0.9, 0.3, -0.5]), open: 0.95, smile: 0.1, tilt: 0.8, brow: 0.2, lidTop: 0.1 }, { quick: 18, damp: 0.45 });
    case 'grab':
      return isWinding
        ? make({ pitch: 0.14, tall: 1.06, ...hands([0.95, 0.55 + Math.sin(t * 9) * 0.06, 0.25]), open: 0.45, smile: 0.7, tilt: 0.8, brow: 0.25, lidTop: 0.15, roll: Math.sin(t * 9) * 0.07 }, { fingers: 0.35 })
        : make({ pitch: 0.42, ...hands([-0.12, 0.05, 1]), open: 0.7, smile: 0.2, tilt: 0.9 }, { quick: 22 });
    case 'tickle':
      return isWinding
        ? make({ pitch: 0.2, tall: 0.94, ...hands([0.2, 0.22, 0.85]), open: 0.2, smile: 1, tilt: 0.45, brow: 0.6, lidTop: 0.35, lidLow: 0.3, headZ: 0.16 }, { fingers: 1 })
        : make({ pitch: 0.36, ...hands([-0.05, -0.1 + Math.sin(t * 38) * 0.18, 1], [-0.05, -0.1 - Math.sin(t * 38) * 0.18, 1]), open: 0.6, smile: 1, lidLow: 0.6, lidTop: 0.2 }, { quick: 22, fingers: 1 });
    case 'pie':
      return isWinding
        ? make({ pitch: -0.18, twist: -0.55 * ease(before * 1.4), ...hands([0.2, 0.25, 0.9], [0.55, 0.78, -0.28]), open: 0.25, smile: 0.85, tilt: 0.55, lidTop: 0.25, brow: 0.45 }, { holds: 'pie' })
        : make({ pitch: 0.34, twist: 0.6, ...hands([0.45, -0.3, 0], [-0.1, 0.35, 1.05]), open: 0.6, smile: 0.6 }, { quick: 22 });
    case 'roll':
      return isWinding
        ? make({ tall: 0.68 - 0.08 * before, pitch: 0.4 * before, swell: 0.06, roll: shiver, ...hands([0, -0.35, 0.45]), headX: 0.5, open: 0, smile: -0.1, tilt: 0.95, lidTop: 0.4 }, { quick: 9 })
        : make({ tall: 0.72, spin: after * 13, pitch: 0, headX: 0.7, ...hands([-0.1, -0.5, 0.5]), lidTop: 1, lidLow: 1, open: 0 }, { feet: 'tucked', quick: 20, isSpinning: true });

    case 'reel':
      return make({ pitch: -0.12 + Math.sin(t * 7) * 0.22, roll: Math.sin(t * 5.3) * 0.26, tall: 0.96, ...hands([0.8, 0.25 + Math.sin(t * 13) * 0.55, Math.cos(t * 13) * 0.5], [0.8, 0.25 - Math.sin(t * 13) * 0.55, -Math.cos(t * 13) * 0.5]), open: 0.5, smile: -0.6, wide: 0.7, brow: 0.95, tilt: -0.8, lidTop: 0, headZ: Math.sin(t * 6) * 0.3, dizzy: age < 0.7 ? 1 : 0 }, { quick: 11, damp: 0.5 });
    case 'giggle':
      return make({ pitch: 0.12 + Math.sin(t * 24) * 0.05, tall: 0.92 + Math.sin(t * 27) * 0.035, roll: Math.sin(t * 5) * 0.2, ...hands([-0.15, -0.4, 0.4]), open: 0.95, smile: 1, lidTop: 0.95, lidLow: 1, brow: 0.8, tilt: -0.4, headX: -0.25 }, { quick: 16 });
    case 'fly': {
      const k = Math.min(1, age / Math.max(0.4, strike * 0.72));
      return k < 1
        ? make({ lift: 0.25 + 5.2 * k * (1 - k), spin: -Math.PI * 2 * ease(k), tall: 1.05, ...hands([0.9, 0.4, 0.2]), open: 1, smile: -0.3, brow: 1, lidTop: 0, tilt: -0.9 }, { feet: 'flailing', quick: 20, isSpinning: true })
        : make({ spin: -Math.PI * 2, tall: 0.62, pitch: -0.2, ...hands([0.9, -0.2, 0.2]), dizzy: 1, open: 0.5, smile: -0.4 }, { feet: 'sitting', quick: 14, damp: 0.35, isSpinning: true });
    }
    case 'sit':
      return make({ lift: -0.3, tall: 0.9 + Math.sin(t * 2.2) * 0.02, pitch: -0.16 + Math.sin(t * 1.9) * 0.08, roll: Math.sin(t * 1.4) * 0.14, ...hands([0.6, -0.62, 0.35]), headX: 0.1, headZ: Math.sin(t * 1.6) * 0.35, open: 0.4, tongue: 1, smile: 0.5, brow: 0.7, tilt: -0.6, dizzy: 1, lidTop: 0.1 }, { feet: 'sitting', quick: 7, damp: 0.4 });
    case 'cheer': {
      const hop = Math.abs(Math.sin(t * 5.4));
      return make({ lift: hop * 0.5 * bounce, tall: 0.92 + hop * 0.14, ...hands([0.35, 0.95, 0.05 + Math.sin(t * 11) * 0.12]), open: 0.9, smile: 1, lidLow: 0.75, lidTop: 0.1, brow: 0.9, tilt: -0.1, headX: -0.18, roll: Math.sin(t * 5.4) * 0.12 }, { quick: 14, feet: hop > 0.3 && !isCalm ? 'tucked' : 'floor' });
    }
    default:
      // On its toes, ready for anything
      return make({ tall: 0.97 + Math.sin(beat) * 0.028 * bounce, roll: Math.sin(beat * 0.5) * 0.06 * bounce, twist: Math.sin(beat * 0.5) * 0.08,
        ...(f.sulk > 0 || f.nerve < 42 ? {} : { leftY: -0.1 + Math.sin(beat) * 0.07, rightY: -0.1 - Math.sin(beat) * 0.07 }), lookY: phase === 'entrance' ? 0.1 : 0, swell: f.breath < 40 ? Math.sin(t * 9) * 0.045 : Math.sin(t * 2.6) * 0.012 });
  }
}
