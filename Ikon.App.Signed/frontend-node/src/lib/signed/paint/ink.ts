import { INKS, type Stroke } from '../card';

type Ctx = CanvasRenderingContext2D;

const WIDTHS = { ink: 4.4, ballpoint: 2.5, felt: 9, crayon: 9.5, gold: 5.6 };

let grain: HTMLCanvasElement | null = null;
const crayons = new Map<string, CanvasPattern>();

/** Specks where the wax of a crayon doesn't reach the paper. */
function grainMask() {
  if (grain) return grain;
  grain = document.createElement('canvas');
  grain.width = grain.height = 128;
  const g = grain.getContext('2d')!;
  const data = g.createImageData(128, 128);
  for (let i = 0; i < 128 * 128; i++) {
    const wave = Math.sin((i % 128) * 0.9) * Math.sin(Math.floor(i / 128) * 1.1) * 0.12;
    data.data[i * 4 + 3] = Math.random() + wave > 0.3 ? 235 : 40;
  }
  g.putImageData(data, 0, 0);
  return grain;
}

function crayon(ctx: Ctx, color: string) {
  let pattern = crayons.get(color);
  if (!pattern) {
    const tile = document.createElement('canvas');
    tile.width = tile.height = 128;
    const g = tile.getContext('2d')!;
    g.drawImage(grainMask(), 0, 0);
    g.globalCompositeOperation = 'source-in';
    g.fillStyle = color;
    g.fillRect(0, 0, 128, 128);
    pattern = ctx.createPattern(tile, 'repeat')!;
    crayons.set(color, pattern);
  }
  return pattern;
}

function gold(ctx: Ctx, points: number[]) {
  const shine = ctx.createLinearGradient(points[0], points[1] - 60, points[0] + 160, points[1] + 60);
  ['#A9761A', '#E9BE55', '#B9852A', '#F3D585', '#A9761A', '#DDAF45'].forEach((c, i) => shine.addColorStop(i / 5, c));
  return shine;
}

/** One closed shape along the points, as wide as the pen was pressed. */
function ribbon(ctx: Ctx, p: number[], width: number, from: number) {
  const count = p.length / 3;
  const half = (i: number) => (width / 2) * (0.45 + 0.85 * p[i * 3 + 2]);
  const begin = Math.max(0, from - 1);
  ctx.beginPath();
  for (let i = begin; i < count; i++) {
    const [x, y, r] = [p[i * 3], p[i * 3 + 1], half(i)];
    ctx.moveTo(x + r, y);
    ctx.arc(x, y, r, 0, Math.PI * 2);
    if (i === begin) continue;
    const [x0, y0, r0] = [p[i * 3 - 3], p[i * 3 - 2], half(i - 1)];
    const long = Math.hypot(x - x0, y - y0);
    if (long < 0.01) continue;
    const [nx, ny] = [-(y - y0) / long, (x - x0) / long];
    ctx.moveTo(x0 + nx * r0, y0 + ny * r0);
    ctx.lineTo(x0 - nx * r0, y0 - ny * r0);
    ctx.lineTo(x - nx * r, y - ny * r);
    ctx.lineTo(x + nx * r, y + ny * r);
    ctx.closePath();
  }
  ctx.fill('nonzero');
}

function thread(ctx: Ctx, p: number[], width: number) {
  ctx.lineWidth = width;
  ctx.lineCap = ctx.lineJoin = 'round';
  ctx.beginPath();
  ctx.moveTo(p[0], p[1]);
  for (let i = 3; i < p.length - 3; i += 3) ctx.quadraticCurveTo(p[i], p[i + 1], (p[i] + p[i + 3]) / 2, (p[i + 1] + p[i + 4]) / 2);
  ctx.lineTo(p[p.length - 3] + 0.01, p[p.length - 2]);
  ctx.stroke();
}

/**
 * Draws a line of a pen.
 * @param from The first point that is not drawn yet. Pens that shine through can only be drawn whole, see `isWhole`.
 */
export function drawStroke(ctx: Ctx, stroke: Stroke, from = 0) {
  const { points, pen } = stroke;
  if (points.length < 3) return;
  const color = INKS[stroke.color] ?? INKS[0];
  ctx.save();
  switch (pen) {
    case 'felt':
      ctx.globalCompositeOperation = 'multiply';
      ctx.globalAlpha = 0.86;
      ctx.strokeStyle = color;
      thread(ctx, points, WIDTHS.felt);
      break;
    case 'crayon':
      ctx.strokeStyle = crayon(ctx, color);
      thread(ctx, points, WIDTHS.crayon);
      break;
    case 'ballpoint':
      ctx.globalAlpha = 0.92;
      ctx.strokeStyle = color;
      thread(ctx, points, WIDTHS.ballpoint);
      break;
    default:
      ctx.fillStyle = pen === 'gold' ? gold(ctx, points) : color;
      ribbon(ctx, points, WIDTHS[pen], from);
  }
  ctx.restore();
}

/** Whether a longer line of this pen has to be drawn from its beginning again. */
export const isWhole = (stroke: Stroke) => stroke.pen === 'felt' || stroke.pen === 'crayon' || stroke.pen === 'ballpoint' || stroke.pen === 'gold';

/** Where the card is metal, for the light in the 3D view. */
export function drawMetal(ctx: Ctx, stroke: Stroke) {
  if (stroke.pen !== 'gold' || stroke.points.length < 3) return;
  ctx.fillStyle = '#fff';
  ribbon(ctx, stroke.points, WIDTHS.gold, 0);
}
