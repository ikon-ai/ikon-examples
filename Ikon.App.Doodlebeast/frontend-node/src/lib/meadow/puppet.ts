import { type Beast, type Doing, type Piece } from './types';

/** A cut-out and the sheet of its pieces, which the server cut along the pins. */
export interface Puppet {
  beast: Beast;
  image: HTMLImageElement;
  sheet: HTMLImageElement | null;
  w: number;
  h: number;
  /** `behind` has the limbs that are pinned to the body, which are drawn behind it. `heads` has the heads, which are drawn in front of it with what they carry. */
  behind: number[];
  heads: number[];
}

export function build(beast: Beast, image: HTMLImageElement, sheet: HTMLImageElement | null): Puppet {
  const all = beast.limbs.map((_, i) => i);
  return {
    beast,
    image,
    sheet,
    w: image.naturalWidth,
    h: image.naturalHeight,
    behind: all.filter((i) => beast.limbs[i]!.kind !== 'Head' && beast.limbs[i]!.parent < 0),
    heads: all.filter((i) => beast.limbs[i]!.kind === 'Head'),
  };
}

/** How a creature holds itself at one moment. */
export interface Pose {
  /** Turns of each limb on its pin, in radians. */
  angles: number[];
  lean: number;
  /** How much taller and narrower than itself it is, around 1. */
  stretch: number;
  /** How far off the ground its feet are, in its own heights. */
  jump: number;
  isBlinking: boolean;
  /** How far its mouth is open, from 0 to 1. */
  talk: number;
}

export interface Mood {
  doing: Doing;
  isMoving: boolean;
  /** Whether it has got to where its move ends. */
  isThere: boolean;
  /** Seconds, running on. */
  time: number;
  /** Seconds since it was last poked on this screen, or a large number. */
  poked: number;
  isTalking: boolean;
  /** How high it flies, from 0 to 1. */
  height: number;
}

/** The pose of a creature: what its gait, what it is doing and the moment make of its pins. */
export function poseOf(puppet: Puppet, mood: Mood): Pose {
  const { beast } = puppet;
  const phase = (beast.seed % 97) / 97;
  const t = mood.time + phase * 3;
  const isFast = mood.doing === 'Chase' || mood.doing === 'Flee' || mood.doing === 'Hide';
  const isPlaying = mood.doing === 'Play' || mood.doing === 'Give' || mood.doing === 'Take';
  const isFlying = beast.gait === 'Fly' && (mood.height > 0.03 || mood.isMoving);
  const step = (isFast ? 3.3 : 2.1) * Math.PI * 2;
  const stride = mood.isMoving ? 1 : 0;
  const bounce = mood.poked < 0.5 ? Math.sin((mood.poked / 0.5) * Math.PI) : 0;
  let [lean, stretch, jump] = [0, 1 + Math.sin(t * 2.2) * 0.012, 0];
  const legs = beast.limbs.filter((limb) => limb.kind === 'Leg').length;

  if (isFlying) {
    jump = Math.sin(t * 2.6) * 0.035;
    lean = mood.isMoving ? 0.08 : 0;
  } else if (beast.gait === 'Walk' && legs >= 2) {
    jump = stride * Math.abs(Math.sin(t * step)) * 0.035;
    lean = stride * (isFast ? 0.1 : Math.sin(t * step) * 0.025);
  } else if (mood.isMoving) {
    // Something without legs to walk on hops: up, down, and flat for a moment where it lands
    const hop = (t * (isFast ? 2.6 : 1.7)) % 1;
    jump = Math.sin(Math.min(1, hop / 0.7) * Math.PI) * 0.2;
    stretch = hop < 0.7 ? 1 + Math.sin((hop / 0.7) * Math.PI) * 0.09 : 1 - Math.sin(((hop - 0.7) / 0.3) * Math.PI) * 0.14;
    lean = 0.05;
  }

  if (isPlaying && !mood.isMoving) {
    const hop = (t * 1.9) % 1;
    jump = Math.sin(hop * Math.PI) * (mood.doing === 'Play' ? 0.22 : 0.05);
    lean = Math.sin(t * 5) * (mood.doing === 'Play' ? 0.12 : 0.04);
  }

  if (mood.doing === 'Hide' && mood.isThere) {
    stretch = 0.78 + Math.sin(t * 31) * 0.012;
    jump = 0;
    lean = 0;
  }

  if (mood.doing === 'Startled') {
    jump = Math.max(jump, Math.abs(Math.sin(Math.min(1, mood.time * 1.1) * Math.PI)) * 0.34);
    stretch = 1.08;
  }

  if (mood.doing === 'Arrive') {
    lean = Math.sin(t * 9) * 0.05;
  }

  jump += bounce * 0.16;
  stretch *= 1 - bounce * 0.12;
  let [leg, arm] = [0, 0];

  const angles = beast.limbs.map((limb) => {
    const side = limb.tip.x < limb.joint.x ? 1 : -1;

    switch (limb.kind) {
      case 'Leg': {
        const turn = leg++ % 2 === 0 ? 1 : -1;
        return isFlying ? Math.sin(t * 3 + leg) * 0.12 : stride * Math.sin(t * step) * 0.5 * turn + (mood.doing === 'Startled' ? 0.3 * turn : 0);
      }
      case 'Arm': {
        const turn = arm++ % 2 === 0 ? -1 : 1;
        const up = mood.doing === 'Startled' || mood.doing === 'Flee' || mood.doing === 'Play' || bounce > 0 ? 0.9 * side : 0;
        return up + (up !== 0 ? Math.sin(t * 14) * 0.18 : stride * Math.sin(t * step) * 0.38 * turn + Math.sin(t * 1.7 + arm) * 0.05);
      }
      case 'Wing':
        return side * (isFlying ? 0.25 + Math.sin(t * 26) * 0.5 : Math.sin(t * 2.4) * 0.07 + bounce * 0.5);
      case 'Tail':
        return Math.sin(t * (isPlaying || isFast ? 11 : 3.2)) * (isPlaying ? 0.4 : 0.2);
      case 'Head':
        return Math.sin(t * 1.9) * 0.05 + (mood.doing === 'Seek' && mood.isThere ? Math.sin(t * 4) * 0.16 : 0) + (mood.isTalking ? Math.sin(t * 13) * 0.04 : 0);
      default:
        return 0;
    }
  });

  // Eyes close for a moment every few seconds, each creature in its own time
  const blink = (t + phase * 5) % (2.6 + phase * 2.4);
  return { angles, lean, stretch, jump, isBlinking: blink < 0.13 || (mood.doing === 'Hide' && mood.isThere && blink < 1.4), talk: mood.isTalking ? Math.abs(Math.sin(t * 15)) : 0 };
}

/** Draws the creature with its feet at the origin, one pixel of the cut-out to a unit. */
export function draw(ctx: CanvasRenderingContext2D, puppet: Puppet, pose: Pose): void {
  const { beast, w, h } = puppet;
  ctx.save();
  ctx.rotate(pose.lean);
  ctx.scale(1 / Math.sqrt(pose.stretch), pose.stretch);
  ctx.translate(-w / 2, -h);

  const put = (piece: Piece) => ctx.drawImage(puppet.sheet!, piece.x, piece.y, piece.width, piece.height, piece.left, piece.top, piece.width, piece.height);

  const limb = (i: number) => {
    const { joint, piece } = beast.limbs[i]!;
    ctx.save();
    ctx.translate(joint.x * w, joint.y * h);
    ctx.rotate(pose.angles[i] ?? 0);
    ctx.translate(-joint.x * w, -joint.y * h);

    // What hangs on a head is pinned behind it and turns with it
    beast.limbs.forEach((child, j) => {
      if (child.parent === i) limb(j);
    });
    put(piece);
    features(i);
    beast.limbs.forEach((child, j) => {
      if (child.parent === i) pin(j);
    });
    ctx.restore();
  };

  const pin = (i: number) => {
    const { joint, reach } = beast.limbs[i]!;
    const r = Math.max(2.4, Math.min(5.5, reach * w * 0.4));
    ctx.beginPath();
    ctx.arc(joint.x * w, joint.y * h, r, 0, Math.PI * 2);
    ctx.fillStyle = '#C9A227';
    ctx.fill();
    ctx.lineWidth = r * 0.3;
    ctx.strokeStyle = '#8A6A12';
    ctx.stroke();
    ctx.beginPath();
    ctx.arc(joint.x * w - r * 0.3, joint.y * h - r * 0.3, r * 0.28, 0, Math.PI * 2);
    ctx.fillStyle = 'rgba(255, 255, 255, 0.8)';
    ctx.fill();
  };

  const features = (parent: number) => {
    for (const feature of beast.features) {
      if (feature.parent !== parent) continue;
      const [l, t, fw, fh] = [feature.box.left * w, feature.box.top * h, (feature.box.right - feature.box.left) * w, (feature.box.bottom - feature.box.top) * h];

      if (feature.kind === 'Eye' && pose.isBlinking) {
        ctx.fillStyle = feature.lid;
        ctx.beginPath();
        ctx.ellipse(l + fw / 2, t + fh / 2, fw * 0.56, fh * 0.56, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.strokeStyle = feature.line;
        ctx.lineCap = 'round';
        ctx.lineWidth = Math.max(1.6, fh * 0.14);
        ctx.beginPath();
        ctx.moveTo(l + fw * 0.12, t + fh * 0.5);
        ctx.quadraticCurveTo(l + fw / 2, t + fh * 0.72, l + fw * 0.88, t + fh * 0.5);
        ctx.stroke();
      } else if (feature.kind === 'Mouth' && pose.talk > 0.02) {
        // The mouth is the drawing's own, pulled open and shut
        const open = 1 + pose.talk * 0.55;
        ctx.fillStyle = feature.lid;
        ctx.fillRect(l - 1, t - (fh * (open - 1)) / 2 - 1, fw + 2, fh * open + 2);
        ctx.drawImage(puppet.image, l, t, fw, fh, l, t - (fh * (open - 1)) / 2, fw, fh * open);
      }
    }
  };

  // Without a sheet of pieces the cut-out is the whole puppet
  if (!puppet.sheet || !beast.body) {
    ctx.drawImage(puppet.image, 0, 0);
    features(-1);
    ctx.restore();
    return;
  }

  puppet.behind.forEach(limb);
  put(beast.body);
  features(-1);
  puppet.behind.forEach(pin);
  puppet.heads.forEach(limb);
  puppet.heads.forEach(pin);
  ctx.restore();
}
