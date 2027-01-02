import { BONES, JOINTS, L_HIP, L_SHOULDER, NOSE, R_HIP, R_SHOULDER, SEEN_ENOUGH, type Body } from './body/joints';

export const CHALK = '#EAF2FF';
export const LIME = '#B8F25A';
export const CORAL = '#FF6A55';
export const MIST = '#8FA3C4';
export const INK = '#0B1320';

/** An angle to draw at a joint. */
export interface DrawnAngle {
  a: number;
  at: number;
  c: number;
  /** Degrees as the rules measured them, or null when they could not. */
  value: number | null;
  isWarned: boolean;
}

/** What is drawn on a body besides its bones. */
export interface Look {
  angles: DrawnAngle[];
  /** The joints a fault is marking right now. */
  marks: Set<number>;
}

/** Where a body is on the canvas: for each joint x and y in pixels, and how far it is from the camera. */
export interface Placed {
  xy: Float32Array;
  depth: Float32Array;
  seen: Float32Array;
  /** Pixels for one metre of the body. */
  scale: number;
}

export const newPlaced = (): Placed => ({ xy: new Float32Array(JOINTS * 2), depth: new Float32Array(JOINTS), seen: new Float32Array(JOINTS), scale: 100 });

export interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

/** Remembers where the floor is under a body, so that it does not jump from frame to frame. */
export interface Ground {
  lowest: number | null;
}

/**
 * Puts a body that is measured from the middle of its hips onto a canvas, standing on a floor line.
 * @param isLying The movement is done on the floor, so the body is wide and not tall.
 * @param tall Metres of room the movement needs upward.
 * @param wide Metres of room it needs sideways.
 */
export function place(body: Body, box: Box, isLying: boolean, tall: number, wide: number, ground: Ground, into: Placed): number {
  const scale = isLying ? Math.min((box.w * 0.84) / 1.9, (box.h * 0.5) / 0.8) : Math.min((box.h * 0.86) / tall, (box.w * 0.92) / wide);
  let lowest = -Infinity;
  for (let j = 0; j < JOINTS; j++) if (body.seen[j] >= SEEN_ENOUGH) lowest = Math.max(lowest, body.at[j * 3 + 1]);
  if (!Number.isFinite(lowest)) lowest = ground.lowest ?? 0.9;
  ground.lowest = ground.lowest == null ? lowest : ground.lowest + (lowest - ground.lowest) * 0.2;
  const floor = box.y + box.h * (isLying ? 0.74 : 0.9);
  const middle = box.x + box.w / 2;
  for (let j = 0; j < JOINTS; j++) {
    into.xy[j * 2] = middle + body.at[j * 3] * scale;
    into.xy[j * 2 + 1] = floor - (ground.lowest - body.at[j * 3 + 1]) * scale;
    into.depth[j] = body.at[j * 3 + 2];
    into.seen[j] = body.seen[j];
  }
  into.scale = scale;
  return floor;
}

/** Draws bodies, their angles and the floor they stand on. */
export class Painter {
  private readonly g: CanvasRenderingContext2D;
  private ratio = 1;
  private labels: Box[] = [];
  width = 0;
  height = 0;

  constructor(private readonly canvas: HTMLCanvasElement) {
    const g = canvas.getContext('2d');
    if (!g) throw new Error('No 2D canvas');
    this.g = g;
  }

  /** Fits the canvas to its place on the page. Returns whether its size changed. */
  fit(): boolean {
    // Above twice the pixels the picture gets no better and a phone gets slower
    const ratio = Math.min(2, window.devicePixelRatio || 1);
    const [w, h] = [this.canvas.clientWidth, this.canvas.clientHeight];
    if (w === this.width && h === this.height && ratio === this.ratio) return false;
    [this.width, this.height, this.ratio] = [w, h, ratio];
    this.canvas.width = Math.max(1, Math.round(w * ratio));
    this.canvas.height = Math.max(1, Math.round(h * ratio));
    return true;
  }

  clear() {
    this.g.setTransform(this.ratio, 0, 0, this.ratio, 0, 0);
    this.g.clearRect(0, 0, this.width, this.height);
    this.labels = [];
  }

  /** The room of a sample or a replay: squared paper, and a floor with a measure on it. */
  room(box: Box, floor: number) {
    const g = this.g;
    const step = Math.max(24, Math.round(box.h / 18));
    g.lineWidth = 1;
    for (let x = box.x + ((box.w / 2) % step); x < box.x + box.w; x += step) {
      g.strokeStyle = 'rgba(143,163,196,0.07)';
      g.beginPath();
      g.moveTo(Math.round(x) + 0.5, box.y);
      g.lineTo(Math.round(x) + 0.5, floor);
      g.stroke();
    }
    for (let y = floor - step; y > box.y; y -= step) {
      g.strokeStyle = 'rgba(143,163,196,0.07)';
      g.beginPath();
      g.moveTo(box.x, Math.round(y) + 0.5);
      g.lineTo(box.x + box.w, Math.round(y) + 0.5);
      g.stroke();
    }
    const fade = g.createLinearGradient(box.x, 0, box.x + box.w, 0);
    fade.addColorStop(0, 'rgba(143,163,196,0)');
    fade.addColorStop(0.3, 'rgba(143,163,196,0.55)');
    fade.addColorStop(0.7, 'rgba(143,163,196,0.55)');
    fade.addColorStop(1, 'rgba(143,163,196,0)');
    g.strokeStyle = fade;
    g.lineWidth = 1.5;
    g.beginPath();
    g.moveTo(box.x, floor + 0.5);
    g.lineTo(box.x + box.w, floor + 0.5);
    g.stroke();
    g.lineWidth = 1;
    for (let x = box.x + ((box.w / 2) % (step / 2)); x < box.x + box.w; x += step / 2) {
      const far = Math.min(1, Math.abs(x - (box.x + box.w / 2)) / (box.w * 0.36));
      g.strokeStyle = `rgba(143,163,196,${0.4 * (1 - far)})`;
      g.beginPath();
      g.moveTo(Math.round(x) + 0.5, floor);
      g.lineTo(Math.round(x) + 0.5, floor + 6);
      g.stroke();
    }
  }

  /** A soft shadow where a body stands. */
  shadow(placed: Placed, floor: number) {
    let [left, right] = [Infinity, -Infinity];
    for (let j = 0; j < JOINTS; j++) {
      left = Math.min(left, placed.xy[j * 2]);
      right = Math.max(right, placed.xy[j * 2]);
    }
    const g = this.g;
    const [cx, rx] = [(left + right) / 2, Math.max(30, (right - left) / 2 + 12)];
    const glow = g.createRadialGradient(cx, floor, 0, cx, floor, rx);
    glow.addColorStop(0, 'rgba(184,242,90,0.16)');
    glow.addColorStop(1, 'rgba(184,242,90,0)');
    g.fillStyle = glow;
    g.beginPath();
    g.ellipse(cx, floor, rx, Math.max(6, rx * 0.12), 0, 0, Math.PI * 2);
    g.fill();
  }

  /**
   * A body: bones, joints, a head, the angles and the marks of faults.
   * @param weight How heavy the lines are: 1 on the big canvas, less in a small replay.
   * @param now Seconds, for the marks that pulse.
   * @param isOnPicture The body is drawn on the camera's picture.
   */
  body(placed: Placed, look: Look, weight: number, now: number, isOnPicture = false) {
    const g = this.g;
    const { xy, depth, seen } = placed;
    const isSeen = (j: number) => seen[j] >= SEEN_ENOUGH;
    const line = Math.max(2, Math.min(5, placed.scale / 70)) * weight;

    // The far side first and fainter, so that the body reads as a body
    const bones = BONES.filter(([a, b]) => isSeen(a) && isSeen(b)).sort((p, q) => depth[q[0]] + depth[q[1]] - depth[p[0]] - depth[p[1]]);
    g.lineCap = 'round';
    g.lineJoin = 'round';
    for (const pass of [0, 1]) {
      for (const [a, b] of bones) {
        const far = Math.max(0, Math.min(1, (depth[a] + depth[b]) / 2 / 0.25));
        const isMarked = look.marks.has(a) && look.marks.has(b);
        g.globalAlpha = (pass === 0 ? 0.16 : 1) * (1 - 0.45 * far);
        g.strokeStyle = isMarked ? CORAL : CHALK;
        g.lineWidth = pass === 0 ? line * 3.4 : line;
        g.beginPath();
        g.moveTo(xy[a * 2], xy[a * 2 + 1]);
        g.lineTo(xy[b * 2], xy[b * 2 + 1]);
        g.stroke();
      }
    }
    g.globalAlpha = 1;

    if (isSeen(L_SHOULDER) && isSeen(R_SHOULDER) && isSeen(L_HIP) && isSeen(R_HIP)) {
      const [sx, sy] = [(xy[L_SHOULDER * 2] + xy[R_SHOULDER * 2]) / 2, (xy[L_SHOULDER * 2 + 1] + xy[R_SHOULDER * 2 + 1]) / 2];
      const [hx, hy] = [(xy[L_HIP * 2] + xy[R_HIP * 2]) / 2, (xy[L_HIP * 2 + 1] + xy[R_HIP * 2 + 1]) / 2];
      g.strokeStyle = CHALK;
      g.globalAlpha = 0.55;
      g.lineWidth = line * 0.7;
      g.setLineDash([line * 1.5, line * 2.5]);
      g.beginPath();
      g.moveTo(sx, sy);
      g.lineTo(hx, hy);
      g.stroke();
      g.setLineDash([]);
      g.globalAlpha = 1;

      if (isSeen(NOSE)) {
        // On the camera's picture the real head is there to see, so the drawn one is only a small ring at the nose
        const head = Math.max(6, Math.hypot(sx - hx, sy - hy) * (isOnPicture ? 0.09 : 0.21));
        const [nx, ny] = [xy[NOSE * 2], xy[NOSE * 2 + 1]];
        g.lineWidth = line;
        g.beginPath();
        g.moveTo(sx, sy);
        const away = Math.hypot(nx - sx, ny - sy) || 1;
        g.lineTo(nx - ((nx - sx) / away) * head, ny - ((ny - sy) / away) * head);
        g.stroke();
        g.fillStyle = 'rgba(11,19,32,0.55)';
        g.beginPath();
        g.arc(nx, ny, head, 0, Math.PI * 2);
        g.fill();
        g.stroke();
      }
    }

    for (const angle of look.angles) this.angle(placed, angle, weight);

    const ring = Math.max(3.5, line * 1.5);
    for (let j = 1; j < JOINTS; j++) {
      if (!isSeen(j)) continue;
      const isMarked = look.marks.has(j);
      const [x, y] = [xy[j * 2], xy[j * 2 + 1]];
      if (isMarked) {
        const beat = 0.5 + 0.5 * Math.sin(now * 7);
        g.strokeStyle = CORAL;
        g.globalAlpha = 0.55 - 0.4 * beat;
        g.lineWidth = 2;
        g.beginPath();
        g.arc(x, y, ring * (2 + beat * 1.6), 0, Math.PI * 2);
        g.stroke();
        g.globalAlpha = 1;
      }
      g.fillStyle = isMarked ? CORAL : INK;
      g.strokeStyle = isMarked ? CORAL : CHALK;
      g.lineWidth = Math.max(1.5, line * 0.6);
      g.beginPath();
      g.arc(x, y, ring, 0, Math.PI * 2);
      g.fill();
      g.stroke();
    }
  }

  /** How far a movement has gone, as a bar with a line where a rep counts and one where it is a full rep. */
  gauge(box: Box, share: number, counts: number, isMoving: boolean) {
    const g = this.g;
    const filled = Math.max(0, Math.min(1.08, share));
    g.fillStyle = 'rgba(143,163,196,0.16)';
    this.rounded(box.x, box.y, box.w, box.h, box.w / 2);
    g.fill();
    const top = box.y + box.h * (1 - filled / 1.08);
    g.fillStyle = share >= 1 ? LIME : share >= counts ? '#DDF7A8' : isMoving ? CHALK : MIST;
    g.save();
    this.rounded(box.x, box.y, box.w, box.h, box.w / 2);
    g.clip();
    g.fillRect(box.x, top, box.w, box.y + box.h - top);
    g.restore();
    for (const [at, color] of [
      [counts, CHALK],
      [1, LIME],
    ] as const) {
      const y = box.y + box.h * (1 - at / 1.08);
      g.strokeStyle = color;
      g.lineWidth = 2;
      g.beginPath();
      g.moveTo(box.x - 5, y);
      g.lineTo(box.x + box.w + 5, y);
      g.stroke();
    }
  }

  private angle(placed: Placed, angle: DrawnAngle, weight: number) {
    const { xy, seen } = placed;
    if (angle.value == null || seen[angle.a] < SEEN_ENOUGH || seen[angle.at] < SEEN_ENOUGH || seen[angle.c] < SEEN_ENOUGH) return;
    const g = this.g;
    const [vx, vy] = [xy[angle.at * 2], xy[angle.at * 2 + 1]];
    const [ax, ay] = [xy[angle.a * 2] - vx, xy[angle.a * 2 + 1] - vy];
    const [cx, cy] = [xy[angle.c * 2] - vx, xy[angle.c * 2 + 1] - vy];
    const reach = Math.min(Math.hypot(ax, ay), Math.hypot(cx, cy));
    if (reach < 12) return;
    const radius = Math.max(13, Math.min(40, reach * 0.36)) * Math.max(0.8, weight);
    const from = Math.atan2(ay, ax);
    let sweep = Math.atan2(cy, cx) - from;
    if (sweep > Math.PI) sweep -= Math.PI * 2;
    if (sweep < -Math.PI) sweep += Math.PI * 2;
    const color = angle.isWarned ? CORAL : LIME;
    g.fillStyle = color;
    g.globalAlpha = 0.16;
    g.beginPath();
    g.moveTo(vx, vy);
    g.arc(vx, vy, radius, from, from + sweep, sweep < 0);
    g.closePath();
    g.fill();
    g.globalAlpha = 1;
    g.strokeStyle = color;
    g.lineWidth = Math.max(1.5, 2 * weight);
    g.beginPath();
    g.arc(vx, vy, radius, from, from + sweep, sweep < 0);
    g.stroke();

    // Marks every 30 degrees, as on a protractor
    const marks = Math.floor(Math.abs(sweep) / (Math.PI / 6));
    g.lineWidth = 1;
    for (let i = 1; i <= marks; i++) {
      const at = from + Math.sign(sweep) * i * (Math.PI / 6);
      g.beginPath();
      g.moveTo(vx + Math.cos(at) * (radius - 4), vy + Math.sin(at) * (radius - 4));
      g.lineTo(vx + Math.cos(at) * radius, vy + Math.sin(at) * radius);
      g.stroke();
    }

    const size = Math.max(11, Math.min(22, placed.scale / 14)) * Math.max(0.8, weight);
    const middle = from + sweep / 2;
    const text = `${Math.round(angle.value)}°`;
    g.font = `600 ${size}px "JetBrains Mono", ui-monospace, monospace`;
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    const wide = g.measureText(text).width + size * 0.7;

    // A number never lies on another: it moves outward, and where there is no room it is left out. The arc is still there
    for (let step = 0; step < 3; step++) {
      const [tx, ty] = [vx + Math.cos(middle) * (radius + size * (1.35 + step * 1.2)), vy + Math.sin(middle) * (radius + size * (0.95 + step * 1.2))];
      const box: Box = { x: tx - wide / 2, y: ty - size * 0.72, w: wide, h: size * 1.44 };
      if (this.labels.some((taken) => box.x < taken.x + taken.w + 3 && taken.x < box.x + box.w + 3 && box.y < taken.y + taken.h + 3 && taken.y < box.y + box.h + 3)) continue;
      this.labels.push(box);
      g.fillStyle = 'rgba(11,19,32,0.78)';
      this.rounded(box.x, box.y, box.w, box.h, size * 0.4);
      g.fill();
      g.fillStyle = color;
      g.fillText(text, tx, ty + 0.5);
      break;
    }
  }

  private rounded(x: number, y: number, w: number, h: number, r: number) {
    const g = this.g;
    g.beginPath();
    g.roundRect(x, y, w, h, Math.min(r, w / 2, h / 2));
  }
}
