import type { Build } from './look';

export type Mood = 'Calm' | 'Amused' | 'Proud' | 'Offended' | 'Nervous' | 'Sad' | 'Thinking' | 'Listening' | 'Shocked';

/** A pose: angles in degrees, lengths in the figure's units, and the rest from 0 to 1. */
export interface Pose {
  /** Up in the middle is worry (positive), down in the middle is anger. */
  brow: number;
  browLift: number;
  eyes: number;
  /** Positive is a smile. */
  smile: number;
  tilt: number;
  lean: number;
  sink: number;
  blush: number;
  sweat: number;
  /** Elbow and hand of the arm on the left of the page and of the other one. */
  leftElbowX: number;
  leftElbowY: number;
  leftHandX: number;
  leftHandY: number;
  rightElbowX: number;
  rightElbowY: number;
  rightHandX: number;
  rightHandY: number;
}

interface Face {
  brow: number;
  browLift: number;
  eyes: number;
  smile: number;
  tilt: number;
  lean?: number;
  sink?: number;
  blush?: number;
  sweat?: number;
}

const FACES: Record<Mood, Face> = {
  Calm: { brow: 0, browLift: 0, eyes: 1, smile: 0.25, tilt: 0 },
  Amused: { brow: -4, browLift: 0.4, eyes: 0.8, smile: 1, tilt: 5, blush: 0.4 },
  Proud: { brow: -6, browLift: 0.7, eyes: 0.6, smile: 0.7, tilt: -5, sink: -4 },
  Offended: { brow: -20, browLift: -0.4, eyes: 0.75, smile: -0.8, tilt: -4, sink: -3, blush: 0.5 },
  Nervous: { brow: 18, browLift: 0.5, eyes: 1.12, smile: -0.35, tilt: 3, sink: 4, sweat: 1, blush: 0.6 },
  Sad: { brow: 22, browLift: 0.2, eyes: 0.75, smile: -1, tilt: 8, sink: 6 },
  Thinking: { brow: -8, browLift: 0.6, eyes: 0.8, smile: -0.15, tilt: 7 },
  Listening: { brow: 4, browLift: 0.6, eyes: 1.08, smile: 0.1, tilt: -7, lean: 3 },
  Shocked: { brow: 14, browLift: 1.3, eyes: 1.45, smile: -0.5, tilt: 0, sink: -5, sweat: 1, blush: 1 },
};

/** Elbow x, elbow y, hand x, hand y of each arm. An x is a distance from the middle of the body, outwards. */
type Arms = [left: number[], right: number[]];

function armsOf(mood: Mood, b: Build): Arms {
  const s = b.shoulder;
  const rest = [s + 12, b.shoulderY + 82, s - 6, 336];
  const chin = b.headY + b.ry + 4;
  switch (mood) {
    case 'Amused':
      return [rest, [s + 26, b.shoulderY + 74, s + 34, b.shoulderY + 18]];
    case 'Proud':
      return [[s + 16, b.shoulderY + 84, 20, b.shoulderY + 52], rest];
    case 'Offended':
      return [[s + 38, b.shoulderY + 70, s - 12, b.shoulderY + 118], [s + 38, b.shoulderY + 70, s - 12, b.shoulderY + 118]];
    case 'Nervous':
      return [[s + 14, b.shoulderY + 88, 13, b.shoulderY + 58], [s + 14, b.shoulderY + 88, 11, b.shoulderY + 66]];
    case 'Sad':
      return [[s + 4, b.shoulderY + 92, s - 14, 350], [s + 4, b.shoulderY + 92, s - 14, 350]];
    case 'Thinking':
      return [[s + 10, b.shoulderY + 90, -16, b.shoulderY + 86], [s + 8, b.shoulderY + 86, 16, chin]];
    case 'Listening':
      return [rest, [s + 32, b.shoulderY + 40, b.rx + 10, b.headY + 6]];
    case 'Shocked':
      return [[s + 34, b.shoulderY + 44, b.rx + 16, b.headY + 18], [s + 34, b.shoulderY + 44, b.rx + 16, b.headY + 18]];
    default:
      return [rest, rest];
  }
}

export function poseOf(mood: Mood, b: Build): Pose {
  const face = FACES[mood];
  const [left, right] = armsOf(mood, b);
  return {
    lean: 0,
    sink: 0,
    blush: 0,
    sweat: 0,
    ...face,
    leftElbowX: b.headX - left[0],
    leftElbowY: left[1],
    leftHandX: b.headX - left[2],
    leftHandY: left[3],
    rightElbowX: b.headX + right[0],
    rightElbowY: right[1],
    rightHandX: b.headX + right[2],
    rightHandY: right[3],
  };
}

/** Moves a pose a part of the way to another one. */
export function ease(pose: Pose, to: Pose, part: number): void {
  for (const key of Object.keys(to) as (keyof Pose)[]) pose[key] += (to[key] - pose[key]) * part;
}
