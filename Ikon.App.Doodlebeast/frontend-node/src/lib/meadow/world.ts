import { random } from './types';

/** The colours of the paper world. branding/brand.md says what each is for. */
export const PAPER = '#F4EEDD';
export const INK = '#2B2A33';
const SKY = '#BCDDEA';
const SUN = '#F6C445';
const HILL = '#A9CF86';
const FIELD = '#8CC06A';
const LAWN = '#74AE57';
const BUSH = '#4F9150';
const TAPE = 'rgba(244, 226, 160, 0.72)';

/** Where things are on a screen of a size. Places in the meadow are fractions; this turns them into pixels. */
export interface Layout {
  w: number;
  h: number;
  /** Where the sky's sheet ends. */
  horizon: number;
  top: number;
  bottom: number;
  left: number;
  right: number;
  /** How tall a creature is at the front of the meadow. */
  size: number;
}

export function layoutOf(w: number, h: number): Layout {
  const isTall = h > w;
  const horizon = h * (isTall ? 0.34 : 0.4);
  const size = Math.max(84, Math.min(190, Math.min(w, h) * (isTall ? 0.28 : 0.22)));
  return { w, h, horizon, top: horizon + size * 0.42, bottom: h - Math.max(86, h * 0.13), left: size * 0.5, right: w - size * 0.5, size };
}

/** A place in the meadow on the screen: where its feet are, and how large it is drawn there. */
export function place(layout: Layout, x: number, y: number): { x: number; y: number; scale: number } {
  return { x: layout.left + x * (layout.right - layout.left), y: layout.top + y * (layout.bottom - layout.top), scale: 0.66 + 0.34 * y };
}

type Point = [number, number];

/** A line between two points as a hand tears paper: never straight. */
function torn(points: Point[], rough: number, next: () => number): Point[] {
  const out: Point[] = [];
  for (let i = 0; i < points.length - 1; i++) {
    const [ax, ay] = points[i]!;
    const [bx, by] = points[i + 1]!;
    const steps = Math.max(2, Math.round(Math.hypot(bx - ax, by - ay) / 9));
    for (let s = 0; s < steps; s++) {
      const t = s / steps;
      out.push([ax + (bx - ax) * t + (next() - 0.5) * rough, ay + (by - ay) * t + (next() - 0.5) * rough]);
    }
  }
  out.push(points[points.length - 1]!);
  return out;
}

function trace(ctx: CanvasRenderingContext2D, points: Point[]): void {
  ctx.beginPath();
  points.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y)));
  ctx.closePath();
}

/** A sheet of coloured paper with a torn white edge and a soft shadow under it. */
function sheet(ctx: CanvasRenderingContext2D, points: Point[], colour: string, rim: number, lift = 1): void {
  ctx.save();
  ctx.shadowColor = 'rgba(60, 50, 30, 0.28)';
  ctx.shadowBlur = 14 * lift;
  ctx.shadowOffsetY = 5 * lift;
  trace(ctx, points);
  ctx.fillStyle = '#FBF8EE';
  ctx.fill();
  ctx.restore();
  ctx.save();
  trace(ctx, points);
  ctx.clip();
  ctx.translate(0, rim);
  trace(ctx, points);
  ctx.fillStyle = colour;
  ctx.fill();
  ctx.restore();
}

/** Strokes of a wax crayon over an area: short lines side by side, in patches that each lean their own way, with the paper showing through. */
function crayon(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, colour: string, next: () => number, patches: number, strength = 1): void {
  ctx.save();
  ctx.strokeStyle = colour;
  ctx.lineCap = 'round';
  for (let i = 0; i < patches; i++) {
    const [px, py] = [x + next() * w, y + next() * h];
    const angle = -0.5 + (next() - 0.5) * 0.7;
    const [dx, dy] = [Math.cos(angle), Math.sin(angle)];
    const length = 22 + next() * 26;
    const lines = 5 + Math.floor(next() * 6);
    ctx.globalAlpha = (0.05 + next() * 0.07) * strength;
    ctx.lineWidth = 2.5 + next() * 2;
    for (let line = 0; line < lines; line++) {
      const [sx, sy] = [px - dy * line * 5 + (next() - 0.5) * 6, py + dx * line * 5 + (next() - 0.5) * 6];
      ctx.beginPath();
      ctx.moveTo(sx, sy);
      ctx.lineTo(sx + dx * length * (0.7 + next() * 0.5), sy + dy * length * (0.7 + next() * 0.5));
      ctx.stroke();
    }
  }
  ctx.restore();
}

function tape(ctx: CanvasRenderingContext2D, x: number, y: number, angle: number, length = 62): void {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(angle);
  ctx.shadowColor = 'rgba(60, 50, 30, 0.2)';
  ctx.shadowBlur = 4;
  ctx.shadowOffsetY = 1;
  ctx.fillStyle = TAPE;
  ctx.fillRect(-length / 2, -11, length, 22);
  ctx.shadowColor = 'transparent';
  ctx.fillStyle = 'rgba(255, 255, 255, 0.25)';
  ctx.fillRect(-length / 2, -11, length, 5);
  ctx.restore();
}

function staple(ctx: CanvasRenderingContext2D, x: number, y: number, angle: number): void {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(angle);
  ctx.lineCap = 'round';
  ctx.strokeStyle = 'rgba(40, 40, 50, 0.25)';
  ctx.lineWidth = 3.5;
  ctx.beginPath();
  ctx.moveTo(-9, 2);
  ctx.lineTo(9, 2);
  ctx.stroke();
  ctx.strokeStyle = '#9BA0AA';
  ctx.lineWidth = 2.6;
  ctx.beginPath();
  ctx.moveTo(-9, 0);
  ctx.lineTo(9, 0);
  ctx.stroke();
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.7)';
  ctx.lineWidth = 0.9;
  ctx.beginPath();
  ctx.moveTo(-7, -0.7);
  ctx.lineTo(7, -0.7);
  ctx.stroke();
  ctx.restore();
}

/** Blades of grass drawn with a crayon along a line. */
function grass(ctx: CanvasRenderingContext2D, from: number, to: number, yOf: (x: number) => number, colour: string, next: () => number, every: number, tall: number): void {
  ctx.save();
  ctx.strokeStyle = colour;
  ctx.lineCap = 'round';
  for (let x = from; x < to; x += every * (0.5 + next())) {
    const y = yOf(x);
    const height = tall * (0.5 + next() * 0.8);
    ctx.globalAlpha = 0.55 + next() * 0.4;
    ctx.lineWidth = 2 + next() * 2;
    ctx.beginPath();
    ctx.moveTo(x, y + 3);
    ctx.quadraticCurveTo(x + (next() - 0.5) * 6, y - height * 0.5, x + (next() - 0.5) * 12, y - height);
    ctx.stroke();
  }
  ctx.restore();
}

function hillLine(w: number, base: number, rise: number, waves: number, shift: number): (x: number) => number {
  return (x) => base - rise * (0.5 + 0.5 * Math.sin((x / w) * Math.PI * waves + shift));
}

/** Everything in the world that stands still, painted once for a screen of a size. */
export function paintWorld(layout: Layout, ratio: number): HTMLCanvasElement {
  const { w, h, horizon } = layout;
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(w * ratio);
  canvas.height = Math.round(h * ratio);
  const ctx = canvas.getContext('2d')!;
  ctx.scale(ratio, ratio);
  const next = random(20261225);

  // The desk's sheet of sketching paper, with its grain
  ctx.fillStyle = PAPER;
  ctx.fillRect(0, 0, w, h);
  for (let i = 0; i < (w * h) / 900; i++) {
    ctx.fillStyle = next() > 0.5 ? 'rgba(255, 255, 255, 0.5)' : 'rgba(120, 100, 60, 0.06)';
    ctx.fillRect(next() * w, next() * h, 1 + next() * 2, 1 + next() * 2);
  }

  // The sky is a sheet of blue paper, taped on at its two upper corners
  const m = Math.max(10, w * 0.018);
  const skyBottom = horizon + layout.size * 0.2;
  sheet(ctx, torn([[m, m], [w - m, m * 1.2], [w - m * 0.8, skyBottom], [m * 1.1, skyBottom - 6], [m, m]], 5, next), SKY, 0, 0.8);
  ctx.save();
  ctx.beginPath();
  ctx.rect(m + 6, m + 6, w - m * 2 - 12, skyBottom - m - 12);
  ctx.clip();
  crayon(ctx, m, m, w - m * 2, skyBottom - m, '#FFFFFF', next, (w * skyBottom) / 4200, 1.6);
  crayon(ctx, m, m, w - m * 2, skyBottom - m, '#7FB6CE', next, (w * skyBottom) / 6500, 1.2);
  ctx.restore();

  // The sun is torn out of yellow paper and stapled on
  const sun = { x: w * 0.82, y: m + Math.min(skyBottom * 0.36, 120), r: Math.max(30, Math.min(w, h) * 0.075) };
  ctx.save();
  ctx.strokeStyle = '#E9A93A';
  ctx.lineCap = 'round';
  ctx.lineWidth = 5;
  ctx.globalAlpha = 0.85;
  for (let i = 0; i < 11; i++) {
    const angle = (i / 11) * Math.PI * 2 + 0.2;
    ctx.beginPath();
    ctx.moveTo(sun.x + Math.cos(angle) * sun.r * 1.28, sun.y + Math.sin(angle) * sun.r * 1.28);
    ctx.lineTo(sun.x + Math.cos(angle) * sun.r * (1.6 + next() * 0.2), sun.y + Math.sin(angle) * sun.r * (1.6 + next() * 0.2));
    ctx.stroke();
  }
  ctx.restore();
  const disc: Point[] = Array.from({ length: 30 }, (_, i) => {
    const angle = (i / 30) * Math.PI * 2;
    const r = sun.r * (0.94 + next() * 0.12);
    return [sun.x + Math.cos(angle) * r, sun.y + Math.sin(angle) * r];
  });
  sheet(ctx, disc, SUN, 0, 0.6);
  crayon(ctx, sun.x - sun.r * 0.7, sun.y - sun.r * 0.6, sun.r * 1.2, sun.r * 1.3, '#FFF3B0', next, 7, 3);
  staple(ctx, sun.x - sun.r * 0.1, sun.y - sun.r * 0.62, -0.25);

  // Three sheets of green, each torn along a hill, the nearest one lowest
  const far = hillLine(w, horizon + layout.size * 0.08, layout.size * 0.5, 2.3, 0.6);
  const mid = hillLine(w, horizon + layout.size * 0.36, layout.size * 0.26, 3.1, 2.2);
  const near = hillLine(w, h - Math.max(60, h * 0.1), layout.size * 0.16, 2.2, 4.4);
  const land = (line: (x: number) => number, colour: string, shade: string, count: number, lift: number) => {
    const edge: Point[] = [];
    for (let x = -20; x <= w + 20; x += 24) edge.push([x, line(x)]);
    const points = torn([...edge, [w + 20, h + 30], [-20, h + 30], edge[0]!], 4, next);
    sheet(ctx, points, colour, 4, lift);
    ctx.save();
    trace(ctx, points);
    ctx.clip();
    crayon(ctx, 0, horizon - layout.size * 0.5, w, h, shade, next, count, 1.3);
    crayon(ctx, 0, horizon - layout.size * 0.5, w, h, '#FFFFFF', next, count * 0.5, 1);
    ctx.restore();
  };
  land(far, HILL, '#7FB064', (w * h) / 16000, 0.7);
  grass(ctx, 0, w, (x) => far(x) + 6, '#6FA356', next, 22, 12);
  land(mid, FIELD, '#5E9E4B', (w * h) / 11000, 0.8);
  grass(ctx, 0, w, (x) => mid(x) + 6, '#4E8C3F', next, 15, 16);

  // Tufts, and flowers dotted on with felt-tips, where the creatures walk
  for (let i = 0; i < (w * h) / 26000; i++) {
    const [x, y] = [next() * w, mid(0) + 30 + next() * (h - mid(0) - 40)];
    grass(ctx, x, x + 26, () => y, '#4E8C3F', next, 6, 13);
    if (next() > 0.55) {
      const colour = ['#E8452C', '#F6C445', '#FFFFFF', '#5B6FD6'][Math.floor(next() * 4)]!;
      ctx.fillStyle = colour;
      ctx.globalAlpha = 0.9;
      ctx.beginPath();
      ctx.arc(x + 34 + next() * 30, y - 4 - next() * 16, 3.5 + next() * 2, 0, Math.PI * 2);
      ctx.fill();
      ctx.globalAlpha = 1;
    }
  }

  land(near, LAWN, '#4E8C3F', (w * h) / 26000, 1);
  grass(ctx, 0, w, (x) => near(x) + 6, '#3F7A36', next, 11, 20);

  tape(ctx, m + 20, m + 6, -0.6);
  tape(ctx, w - m - 22, m + 8, 0.55);

  // The light of a desk lamp: warm in the middle, a little darker at the edges
  const glow = ctx.createRadialGradient(w * 0.5, h * 0.4, Math.min(w, h) * 0.2, w * 0.5, h * 0.5, Math.max(w, h) * 0.75);
  glow.addColorStop(0, 'rgba(255, 244, 214, 0.14)');
  glow.addColorStop(1, 'rgba(70, 50, 20, 0.2)');
  ctx.fillStyle = glow;
  ctx.fillRect(0, 0, w, h);
  return canvas;
}

function sprite(w: number, h: number, ratio: number, paint: (ctx: CanvasRenderingContext2D) => void): HTMLCanvasElement {
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(w * ratio);
  canvas.height = Math.round(h * ratio);
  const ctx = canvas.getContext('2d')!;
  ctx.scale(ratio, ratio);
  paint(ctx);
  return canvas;
}

/** A bush of torn dark-green paper to hide behind. Its foot is at the middle of its lower edge. */
export function paintBush(size: number, ratio: number, seed: number): HTMLCanvasElement {
  const next = random(seed);
  const [w, h] = [size * 1.15, size * 0.7];
  return sprite(w + 40, h + 40, ratio, (ctx) => {
    ctx.translate(20, 20);
    const points: Point[] = [];
    for (let i = 0; i <= 14; i++) {
      const t = i / 14;
      const bump = 0.74 + 0.26 * Math.abs(Math.sin(t * Math.PI * 3.5 + seed));
      points.push([w * (0.5 - 0.5 * Math.cos(t * Math.PI)), h - Math.sin(t * Math.PI) * h * bump - 2]);
    }
    const shape = torn([...points, [w, h], [0, h], points[0]!], 5, next);
    sheet(ctx, shape, BUSH, 3, 0.8);
    ctx.save();
    trace(ctx, shape);
    ctx.clip();
    crayon(ctx, 0, 0, w, h, '#2F6B3A', next, 9, 3);
    crayon(ctx, 0, 0, w, h, '#B9E08A', next, 5, 2.4);
    ctx.restore();
    grass(ctx, 4, w - 4, () => h - 2, '#3F7A36', next, 9, 14);
    staple(ctx, w * 0.5, h * 0.36, 0.2);
  });
}

/** A cloud of torn white paper, held by a strip of tape. */
export function paintCloud(size: number, ratio: number, seed: number): HTMLCanvasElement {
  const next = random(seed);
  const [w, h] = [size * 1.7, size * 0.62];
  return sprite(w + 40, h + 44, ratio, (ctx) => {
    ctx.translate(20, 24);
    const points: Point[] = [];
    for (let i = 0; i <= 12; i++) {
      const t = i / 12;
      const bump = 0.66 + 0.34 * Math.abs(Math.sin(t * Math.PI * 3 + seed * 1.7));
      points.push([w * (0.5 - 0.5 * Math.cos(t * Math.PI)), h - Math.sin(t * Math.PI) * h * bump]);
    }
    sheet(ctx, torn([...points, [w * 0.9, h + 2], [w * 0.1, h + 2], points[0]!], 4, next), '#FFFFFF', 0, 0.7);
    tape(ctx, w * (0.3 + next() * 0.4), 3, (next() - 0.5) * 0.7, Math.min(46, size * 0.42));
  });
}

/** The sheet a new creature climbs off: white paper with pale blue lines. */
export function paintPage(size: number, ratio: number): HTMLCanvasElement {
  const next = random(7);
  const [w, h] = [size * 1.5, size * 0.62];
  return sprite(w + 40, h + 40, ratio, (ctx) => {
    ctx.translate(20, 20);
    const lean = w * 0.12;
    sheet(ctx, torn([[lean, 0], [w, 0], [w - lean, h], [0, h], [lean, 0]], 2, next), '#FFFFFF', 0, 0.9);
    ctx.strokeStyle = 'rgba(120, 150, 200, 0.35)';
    ctx.lineWidth = 1;
    for (let i = 1; i < 6; i++) {
      const y = (h * i) / 6;
      ctx.beginPath();
      ctx.moveTo(lean * (1 - i / 6) + 6, y);
      ctx.lineTo(w - lean * (i / 6) - 6, y);
      ctx.stroke();
    }
  });
}

/** A berry of red paper with a leaf, which one creature gives another. */
export function drawBerry(ctx: CanvasRenderingContext2D, x: number, y: number, r: number): void {
  ctx.save();
  ctx.fillStyle = '#FBF8EE';
  ctx.beginPath();
  ctx.arc(x, y, r + 2.5, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = '#E8452C';
  ctx.beginPath();
  ctx.arc(x, y, r, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = 'rgba(255, 255, 255, 0.55)';
  ctx.beginPath();
  ctx.arc(x - r * 0.3, y - r * 0.3, r * 0.28, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = BUSH;
  ctx.beginPath();
  ctx.ellipse(x + r * 0.5, y - r * 1.05, r * 0.6, r * 0.3, -0.5, 0, Math.PI * 2);
  ctx.fill();
  ctx.restore();
}
