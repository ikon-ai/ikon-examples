export type Point = readonly [number, number];

export const CHALK: Record<string, string> = {
  white: '#FFFDF6',
  yellow: '#FFE07A',
  coral: '#FFA08C',
  mint: '#9BEBC6',
  sky: '#94D4FF',
  lilac: '#D5BCFF',
};

export interface Look {
  color?: string;
  width?: number;
  alpha?: number;
  dash?: number[];
  /** Leaves the line exactly where it is, for things that move many times a second. */
  exact?: boolean;
}

export interface Lettering {
  size?: number;
  color?: string;
  align?: CanvasTextAlign;
  weight?: number;
}

interface Mark extends Look {
  points: Point[];
  long: number;
  area?: boolean;
  text?: string;
  size?: number;
  weight?: number;
  align?: CanvasTextAlign;
}

export interface Bounds {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

const FONT = '"Shantell Sans", "Comic Sans MS", sans-serif';
const colorOf = (color?: string) => CHALK[color ?? 'white'] ?? color!;

/** Draws like a hand with chalk. Each part of a drawing can be drawn in full or only up to a share of its length. */
export class Pen {
  /** Where the chalk touches the board now, when something is being drawn. */
  tip: Point | null = null;
  readonly bounds = new Map<string, Bounds>();
  private marks: Mark[] = [];
  private seed = 0;

  constructor(
    readonly ctx: CanvasRenderingContext2D,
    readonly w: number,
    readonly h: number,
    /** Leaves out all words, for a small picture of a drawing. */
    readonly isQuiet: boolean,
    private readonly drawn: (part: string) => number,
  ) {}

  /** Draws a part as far as it has come. */
  part(name: string, draw: () => void) {
    this.marks = [];
    this.seed = 0;
    for (let i = 0; i < name.length; i++) this.seed = (this.seed * 31 + name.charCodeAt(i)) % 997;
    draw();
    const marks = this.marks;
    const share = this.drawn(name);
    if (share <= 0) return;
    this.bounds.set(name, this.boundsOf(marks, this.bounds.get(name)));
    let left = share >= 1 ? Infinity : marks.reduce((sum, m) => sum + m.long, 0) * share;
    let filled = 0;
    for (const mark of marks) {
      if (left <= 0) break;
      if (mark.area) {
        // Colour is rubbed in over the time of the strokes after it
        filled++;
        this.fill(mark, share >= 1 ? 1 : Math.min(1, share * (1 + filled)));
        continue;
      }
      if (mark.text !== undefined) this.write(mark, left);
      else this.stroke(mark, left);
      left -= mark.long;
    }
  }

  isShown = (part: string) => this.drawn(part) > 0;

  path(points: Point[], look: Look = {}) {
    if (points.length < 2) return;
    let long = 0;
    for (let i = 1; i < points.length; i++) long += Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]);
    this.marks.push({ ...look, points: look.exact ? points : this.byHand(points, long), long });
  }

  line = (a: Point, b: Point, look?: Look) => this.path([a, b], look);

  arrow(a: Point, b: Point, look: Look = {}) {
    const long = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (long < 3) return;
    this.path([a, b], look);
    const angle = Math.atan2(b[1] - a[1], b[0] - a[0]);
    const head = Math.min(22, 8 + long * 0.18);
    const wing = (turn: number): Point => [b[0] - head * Math.cos(angle + turn), b[1] - head * Math.sin(angle + turn)];
    this.path([wing(0.5), b, wing(-0.5)], { ...look, dash: undefined });
  }

  circle(x: number, y: number, r: number, look: Look = {}, from = -1.2, to = from + Math.PI * 2) {
    if (r <= 0) return;
    const steps = Math.max(10, Math.ceil((Math.abs(to - from) * Math.max(r, 12)) / 9));
    this.path(Array.from({ length: steps + 1 }, (_, i): Point => [x + r * Math.cos(from + ((to - from) * i) / steps), y + r * Math.sin(from + ((to - from) * i) / steps)]), look);
  }

  box(x: number, y: number, w: number, h: number, look?: Look, turn = 0) {
    this.path(corners(x, y, w, h, turn, true), look);
  }

  /** Colour rubbed in with the side of the chalk. */
  area(points: Point[], look: Look = {}) {
    if (points.length > 2) this.marks.push({ ...look, points, long: 0, area: true });
  }

  disc(x: number, y: number, r: number, look?: Look) {
    this.area(
      Array.from({ length: 28 }, (_, i): Point => [x + r * Math.cos((i * Math.PI) / 14), y + r * Math.sin((i * Math.PI) / 14)]),
      look,
    );
  }

  text(text: string, x: number, y: number, { size = 28, color, align = 'center', weight = 600 }: Lettering = {}) {
    if (this.isQuiet || text === '') return;
    this.ctx.font = `${weight} ${size}px ${FONT}`;
    const wide = this.ctx.measureText(text).width;
    // Words stay on the board, whatever the drawing does
    const left = align === 'center' ? wide / 2 : align === 'right' ? wide : 0;
    const at: Point = [Math.max(left + 4, Math.min(this.w - (wide - left) - 4, x)), Math.max(size * 0.6, Math.min(this.h - size * 0.5, y))];
    this.marks.push({ points: [at, [wide, size]], long: wide * 1.3, text, size, color, align, weight });
  }

  private byHand(points: Point[], long: number): Point[] {
    const n = ++this.seed * 1.7;
    const loose = Math.min(1.7, long / 60);
    const out: Point[] = [];
    let gone = 0;
    for (let i = 0; i < points.length; i++) {
      const a = points[Math.max(0, i - 1)];
      const b = points[i];
      const step = Math.hypot(b[0] - a[0], b[1] - a[1]);
      const pieces = i === 0 ? 1 : Math.max(1, Math.round(step / 34));
      for (let k = i === 0 ? 1 : 1; k <= pieces; k++) {
        const share = k / pieces;
        const s = (gone + step * share) / 47;
        out.push([a[0] + (b[0] - a[0]) * share + loose * Math.sin(s * 1.9 + n), a[1] + (b[1] - a[1]) * share + loose * Math.sin(s * 2.3 + n * 1.6)]);
      }
      gone += step;
    }
    return out;
  }

  private stroke(mark: Mark, left: number) {
    const { ctx } = this;
    ctx.beginPath();
    ctx.moveTo(mark.points[0][0], mark.points[0][1]);
    let gone = 0;
    for (let i = 1; i < mark.points.length; i++) {
      const [a, b] = [mark.points[i - 1], mark.points[i]];
      const step = Math.hypot(b[0] - a[0], b[1] - a[1]);
      if (gone + step > left) {
        const share = (left - gone) / step;
        this.tip = [a[0] + (b[0] - a[0]) * share, a[1] + (b[1] - a[1]) * share];
        ctx.lineTo(this.tip[0], this.tip[1]);
        break;
      }
      gone += step;
      ctx.lineTo(b[0], b[1]);
    }
    const width = mark.width ?? 5;
    ctx.strokeStyle = colorOf(mark.color);
    ctx.lineCap = ctx.lineJoin = 'round';
    ctx.setLineDash(mark.dash ?? []);
    // Dust beside the line, and then the line
    ctx.globalAlpha = 0.13 * (mark.alpha ?? 1);
    ctx.lineWidth = width * 2.6;
    ctx.stroke();
    ctx.globalAlpha = 0.95 * (mark.alpha ?? 1);
    ctx.lineWidth = width;
    ctx.stroke();
    ctx.setLineDash([]);
    ctx.globalAlpha = 1;
  }

  private fill(mark: Mark, share: number) {
    const { ctx } = this;
    ctx.beginPath();
    mark.points.forEach(([x, y], i) => (i ? ctx.lineTo(x, y) : ctx.moveTo(x, y)));
    ctx.closePath();
    ctx.fillStyle = colorOf(mark.color);
    ctx.globalAlpha = (mark.alpha ?? 0.4) * share;
    ctx.fill();
    ctx.globalAlpha = 1;
  }

  private write(mark: Mark, left: number) {
    const { ctx } = this;
    const [x, y] = mark.points[0];
    const [wide, size] = mark.points[1];
    const from = mark.align === 'center' ? x - wide / 2 : mark.align === 'right' ? x - wide : x;
    const share = left / mark.long;
    ctx.save();
    if (share < 1) {
      ctx.beginPath();
      ctx.rect(from - 4, y - size, wide * share + 4, size * 2);
      ctx.clip();
      this.tip = [from + wide * share, y + size * 0.3 * Math.sin(left / 5)];
    }
    ctx.font = `${mark.weight} ${size}px ${FONT}`;
    ctx.textAlign = mark.align!;
    ctx.textBaseline = 'middle';
    ctx.fillStyle = colorOf(mark.color);
    ctx.fillText(mark.text!, x, y);
    ctx.restore();
  }

  private boundsOf(marks: Mark[], before?: Bounds): Bounds {
    const b = before ?? { left: Infinity, top: Infinity, right: -Infinity, bottom: -Infinity };
    for (const mark of marks) {
      const [x, y] = mark.points[0];
      const half = mark.text === undefined ? 0 : mark.points[1][0] / 2;
      const points: Point[] = mark.text === undefined ? mark.points : [[x - half, y - mark.size! / 2], [x + half, y + mark.size! / 2]];
      for (const [px, py] of points) {
        b.left = Math.min(b.left, px);
        b.right = Math.max(b.right, px);
        b.top = Math.min(b.top, py);
        b.bottom = Math.max(b.bottom, py);
      }
    }
    return b;
  }
}

/** The corners of a box around its middle. */
export function corners(x: number, y: number, w: number, h: number, turn = 0, isClosed = false): Point[] {
  const [c, s] = [Math.cos(turn), Math.sin(turn)];
  const points: Point[] = [
    [-w / 2, -h / 2],
    [w / 2, -h / 2],
    [w / 2, h / 2],
    [-w / 2, h / 2],
  ];
  return (isClosed ? [...points, points[0]] : points).map(([px, py]): Point => [x + px * c - py * s, y + px * s + py * c]);
}

/** Splits words over lines of at most so many letters, where a word fits. */
export function wrap(text: string, long: number): string[] {
  const out = [''];
  for (const word of text.split(' ')) {
    const last = out[out.length - 1];
    if (last !== '' && last.length + 1 + word.length > long) out.push(word);
    else out[out.length - 1] = last === '' ? word : `${last} ${word}`;
  }
  return out;
}
