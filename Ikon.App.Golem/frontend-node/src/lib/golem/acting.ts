/** How a clay figure moves: what it feels, what it does with its hands, and the small things that keep it alive. */

export interface Pose {
  /** Up and down, and how squashed. */
  hop: number;
  squash: number;
  lean: number;
  bow: number;
  twist: number;
  nod: number;
  turn: number;
  tilt: number;
  /** For each side: how far the arm is raised, how far it reaches forward, how much it bends. */
  arm: { raise: number; reach: number; bend: number }[];
  wag: number;
  lid: number;
  lower: number;
  browUp: number;
  browTilt: number;
  smile: number;
  gaze: [number, number];
}

interface Feeling {
  lid: number;
  lower: number;
  browUp: number;
  browTilt: number;
  smile: number;
  nod?: number;
  tilt?: number;
  slump?: number;
}

const FEELINGS: Record<string, Feeling> = {
  calm: { lid: 0.12, lower: 0, browUp: 0, browTilt: 0, smile: 0.25 },
  happy: { lid: 0.05, lower: 0.32, browUp: 0.35, browTilt: 0.1, smile: 1 },
  sad: { lid: 0.3, lower: 0, browUp: 0.1, browTilt: 0.75, smile: -0.8, nod: 0.16, slump: 0.06 },
  angry: { lid: 0.32, lower: 0.12, browUp: -0.45, browTilt: -0.9, smile: -0.6, nod: 0.08 },
  surprised: { lid: -0.15, lower: -0.1, browUp: 1, browTilt: 0.15, smile: 0, nod: -0.08 },
  sly: { lid: 0.42, lower: 0.2, browUp: 0.05, browTilt: -0.4, smile: 0.7, tilt: 0.12 },
  shy: { lid: 0.25, lower: 0.1, browUp: 0.2, browTilt: 0.5, smile: 0.4, nod: 0.14, tilt: -0.14 },
  sleepy: { lid: 0.62, lower: 0.05, browUp: 0.1, browTilt: 0.2, smile: 0, nod: 0.12, slump: 0.04 },
  proud: { lid: 0.3, lower: 0.1, browUp: 0.4, browTilt: -0.1, smile: 0.8, nod: -0.16 },
};

const LENGTH: Record<string, number> = { wave: 2, shrug: 1.5, nod: 1.2, shake: 1.4, jump: 1.3, dance: 3.2, think: 2.6, bow: 1.9, laugh: 1.8, cheer: 1.8, point: 1.7 };

const { sin, cos, PI, min, max, abs } = Math;
const ease = (v: number) => v * v * (3 - 2 * v);
/** Up at the start, down at the end. */
const held = (u: number, edge = 0.2) => ease(min(1, min(u, 1 - u) / edge));

export interface Cue {
  mood: string;
  gesture: string;
  /** A new number plays the gesture again. */
  beat: number;
  talking: boolean;
  open: number;
  listening: boolean;
  making: boolean;
  look: [number, number];
}

export class Actor {
  private beat = -1;
  private began = -10;
  private gesture = '';
  private feeling: Feeling = { ...FEELINGS.calm };
  private blink = 2;
  private glance = { next: 0, x: 0, y: 0 };
  private hands = { next: 0, to: [0, 0, 0, 0], now: [0, 0, 0, 0] };
  private loud = 0;

  at(t: number, dt: number, cue: Cue): Pose {
    if (cue.beat !== this.beat) {
      this.beat = cue.beat;
      this.gesture = cue.gesture;
      this.began = t;
    }
    const goal = FEELINGS[cue.mood] ?? FEELINGS.calm;
    const pull = min(1, dt * 7);
    for (const key of ['lid', 'lower', 'browUp', 'browTilt', 'smile', 'nod', 'tilt', 'slump'] as const) {
      this.feeling[key] = (this.feeling[key] ?? 0) + ((goal[key] ?? 0) - (this.feeling[key] ?? 0)) * pull;
    }
    const f = this.feeling;
    this.loud += ((cue.talking ? cue.open : 0) - this.loud) * min(1, dt * 9);

    if (t > this.glance.next) {
      const away = Math.random() < (cue.talking ? 0.35 : 0.5);
      this.glance = { next: t + 0.9 + Math.random() * 2.6, x: away ? (Math.random() - 0.5) * 1.1 : 0, y: away ? (Math.random() - 0.3) * 0.5 : 0 };
    }
    if (t > this.blink + 0.16) this.blink = t + 1.2 + Math.random() * 3.4;
    const shut = t > this.blink ? 1 : 0;

    if (t > this.hands.next) {
      this.hands.next = t + 0.45 + Math.random() * 0.8;
      this.hands.to = cue.talking ? [0, 1, 2, 3].map((i) => (i % 2 ? Math.random() * 0.9 : Math.random() * 0.45)) : [0, 0, 0, 0];
    }
    this.hands.now = this.hands.now.map((v, i) => v + (this.hands.to[i] - v) * min(1, dt * 6));
    const h = this.hands.now;

    const breath = sin(t * 1.9);
    const pose: Pose = {
      hop: 0,
      squash: 1 + breath * 0.012 - (f.slump ?? 0),
      lean: sin(t * 0.7) * 0.02,
      bow: this.loud * 0.05 + (f.slump ?? 0) * 1.5,
      twist: sin(t * 0.43) * 0.04,
      nod: (f.nod ?? 0) + this.loud * 0.12 - this.glance.y * 0.18,
      turn: this.glance.x * 0.3 + cue.look[0] * 0.28,
      tilt: (f.tilt ?? 0) + sin(t * 0.9) * 0.02 + (cue.listening ? 0.17 : 0),
      arm: [
        { raise: h[0] + breath * 0.03, reach: h[1] * 0.6, bend: h[1] },
        { raise: h[2] + breath * 0.03, reach: h[3] * 0.6, bend: h[3] },
      ],
      wag: sin(t * (cue.mood === 'happy' ? 9 : 2.2)) * (cue.mood === 'happy' ? 0.35 : 0.12),
      lid: shut ? 1 : f.lid - (cue.listening ? 0.12 : 0),
      lower: shut ? 0.25 : f.lower,
      browUp: f.browUp + this.loud * 0.25 + (cue.listening ? 0.35 : 0),
      browTilt: f.browTilt,
      smile: f.smile,
      gaze: [this.glance.x * 0.7 + cue.look[0], this.glance.y + cue.look[1]],
    };

    if (cue.making) this.knead(pose, t);
    else this.act(pose, (t - this.began) / (LENGTH[this.gesture] ?? 1), t);
    return pose;
  }

  /** Being worked by hands that nobody sees. */
  private knead(pose: Pose, t: number) {
    const push = sin(t * 5.2);
    pose.squash = 1 + push * 0.13;
    pose.twist = sin(t * 2.6) * 0.5;
    pose.lean = cos(t * 5.2) * 0.1;
    pose.lid = 0.85;
    pose.smile = 0.2;
  }

  private act(pose: Pose, u: number, t: number) {
    if (u < 0 || u >= 1) return;
    const on = held(u);
    const [right, left] = pose.arm;
    const arms = (raise: number, reach: number, bend: number) => {
      for (const a of pose.arm) {
        a.raise += (raise - a.raise) * on;
        a.reach += (reach - a.reach) * on;
        a.bend += (bend - a.bend) * on;
      }
    };
    const beat = (n: number) => sin(u * n * 2 * PI);
    switch (this.gesture) {
      case 'wave':
        left.raise += (1.7 - left.raise) * on;
        left.bend += (0.7 + beat(4) * 0.55 - left.bend) * on;
        pose.tilt += 0.1 * on;
        break;
      case 'shrug':
        arms(0.55, 0.25, 1.1);
        pose.squash -= 0.03 * on;
        pose.tilt += 0.16 * on;
        pose.browUp += 0.7 * on;
        break;
      case 'nod':
        pose.nod += max(0, beat(2.5)) * 0.32 * on;
        break;
      case 'shake':
        pose.turn += beat(3) * 0.42 * on;
        break;
      case 'jump': {
        const air = max(0, sin(((u - 0.2) / 0.5) * PI)) * (u > 0.2 && u < 0.7 ? 1 : 0);
        pose.hop = air * 0.42;
        pose.squash += (u < 0.2 ? -0.2 * sin((u / 0.2) * PI) : 0) + air * 0.09 - (u > 0.7 && u < 0.85 ? 0.16 * sin(((u - 0.7) / 0.15) * PI) : 0);
        arms(1.2 * air, 0, 0.3);
        break;
      }
      case 'dance':
        pose.twist += beat(4) * 0.35 * on;
        pose.lean += beat(4) * 0.13 * on;
        pose.hop = abs(beat(4)) * 0.07 * on;
        right.raise += (0.9 + beat(4) * 0.7) * on;
        left.raise += (0.9 - beat(4) * 0.7) * on;
        pose.tilt += beat(4) * 0.18 * on;
        break;
      case 'think':
        right.reach += (1.1 - right.reach) * on;
        right.bend += (1.7 - right.bend) * on;
        pose.tilt += 0.16 * on;
        pose.gaze = [0.5 * on, 0.6 * on];
        pose.nod -= 0.08 * on;
        break;
      case 'bow':
        pose.bow += 0.55 * on;
        pose.nod += 0.25 * on;
        arms(0.35, -0.5, 0.2);
        break;
      case 'laugh':
        pose.bow += (-0.08 + abs(sin(t * 15)) * 0.09) * on;
        pose.nod -= 0.2 * on;
        pose.squash += sin(t * 30) * 0.02 * on;
        pose.lower += 0.3 * on;
        break;
      case 'cheer':
        arms(2 + beat(3) * 0.2, 0, 0.2);
        pose.hop = abs(beat(1.5)) * 0.14 * on;
        break;
      case 'point':
        right.raise += (0.9 - right.raise) * on;
        right.reach += (1.2 - right.reach) * on;
        right.bend *= 1 - on;
        pose.nod += 0.05 * on;
        break;
    }
  }
}
