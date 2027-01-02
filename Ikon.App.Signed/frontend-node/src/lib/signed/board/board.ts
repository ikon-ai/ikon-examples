import { INKS, PAGE, PIECE_WIDTH, type Pen, type Signature, type Spot, type Sticker, type Stroke } from '../card';
import type { CardStore } from '../store';
import { drawStroke } from '../paint/ink';
import { drawPiece } from '../paint/piece';
import { drawPenAt } from './pens';

const HIGHEST = 700;
const SMOOTH = 7;
/** The next line of the same hand comes within this time, in milliseconds. */
const BETWEEN_LINES = 1800;

/** How much of the board other things cover at its top and bottom, in pixels. */
export interface Edges {
  top: number;
  bottom: number;
}

interface Raster {
  canvas: HTMLCanvasElement;
  scale: number;
}

type Drag = { kind: 'ink'; stroke: Stroke; pointer: number; at: number } | { kind: 'move'; sticker: number; pointer: number; dx: number; dy: number } | { kind: 'size'; sticker: number; pointer: number };

/** The signer's own place on the page, large and flat under their hands, with the neighbours around it. */
export class Board {
  pen: Pen = 'ink';
  color = 0;
  /** What a press does: draw, or take hold of a sticker. */
  tool: 'draw' | 'sticker' = 'draw';
  picked = -1;
  onPick: (index: number) => void = () => {};
  onDraw: () => void = () => {};
  private readonly ctx: CanvasRenderingContext2D;
  private readonly rasters = new Map<string, Raster>();
  private readonly places = new Map<string, Spot>();
  private readonly stop: () => void;
  private view = { x: 0, y: 0, scale: 1 };
  private isPlaced = false;
  private size = { width: 1, height: 1 };
  private edges: Edges = { top: 0, bottom: 0 };
  private drag: Drag | null = null;
  private isStale = true;
  private frame = 0;
  private last = performance.now();
  private lastInk = -BETWEEN_LINES;

  constructor(private readonly canvas: HTMLCanvasElement, private readonly store: CardStore) {
    this.ctx = canvas.getContext('2d')!;
    this.stop = store.listen((change) => {
      if (change.what === 'piece') this.rasters.delete(change.id);
      this.isStale = true;
    });
    this.frame = requestAnimationFrame(this.tick);
  }

  resize(width: number, height: number, edges: Edges) {
    const dpr = Math.min(2, window.devicePixelRatio);
    if (this.size.width !== width || this.size.height !== height) {
      this.canvas.width = Math.round(width * dpr);
      this.canvas.height = Math.round(height * dpr);
      this.rasters.clear();
      this.isPlaced = false;
    }
    this.size = { width, height };
    this.edges = edges;
    this.isStale = true;
  }

  private get mySpot() {
    return this.store.spots.find((s) => s.id === this.store.me);
  }

  /** How far the paper reaches that somebody can write on: some empty room below what is there. */
  private roomOf(s: Signature) {
    return Math.min(HIGHEST, Math.max(330, s.height + 130));
  }

  private readonly tick = (now: number) => {
    this.frame = requestAnimationFrame(this.tick);
    const dt = Math.min(0.1, (now - this.last) / 1000);
    this.last = now;
    this.store.pens.update(dt);
    const isMoving = this.move(dt);
    if (!isMoving && !this.isStale && !this.drag && !this.store.pens.isBusy && this.store.here.length < 2) return;
    this.isStale = false;
    this.draw(now / 1000);
  };

  /** Moves the papers and the view to where they belong. @returns Whether anything moves. */
  private move(dt: number) {
    const soft = this.isPlaced ? 1 - Math.exp(-dt * 9) : 1;
    // While somebody draws, their paper stays where it is, also between two lines
    const isHeld = this.isPlaced && (this.drag !== null || this.last - this.lastInk < BETWEEN_LINES);
    let isMoving = isHeld;
    const seen = new Set<string>();
    for (const spot of this.store.spots) {
      seen.add(spot.id);
      const place = this.places.get(spot.id);
      if (place && isHeld && spot.id === this.store.me) continue;
      if (!place || place.page !== spot.page) {
        this.places.set(spot.id, { ...spot });
        isMoving = true;
        continue;
      }
      for (const key of ['x', 'y', 'width', 'turn'] as const) {
        const way = spot[key] - place[key];
        if (Math.abs(way) > (key === 'turn' ? 0.0005 : 0.2)) isMoving = true;
        place[key] += way * soft;
      }
    }
    for (const id of [...this.places.keys()]) if (!seen.has(id)) this.places.delete(id);

    const me = this.mySpot && this.places.get(this.store.me);
    const mine = this.store.mine;
    if (!me || !mine) return isMoving;
    const { width, height } = this.size;
    const free = height - this.edges.top - this.edges.bottom;
    const isNarrow = width < 700;
    const unit = me.width / PIECE_WIDTH;
    // The whole writing room fits between the edges, and it is as wide as a hand can use
    const wide = isNarrow ? width - 20 : Math.min(680, width * 0.6);
    const scale = Math.min(wide / me.width, Math.max(free / (this.roomOf(mine) * unit), (isNarrow ? 0.62 : 0.8) / unit));
    const x = me.x + me.width / 2;
    const y = me.y + (this.roomOf(mine) * unit) / 2;
    const want = { x: x * scale - width / 2, y: y * scale - this.edges.top - free / 2, scale };
    const go = isHeld ? 0 : soft;
    for (const key of ['x', 'y', 'scale'] as const) {
      const way = want[key] - this.view[key];
      if (Math.abs(way) > (key === 'scale' ? 0.0005 : 0.3)) isMoving = true;
      this.view[key] += way * go;
    }
    this.isPlaced = true;
    return isMoving;
  }

  private raster(s: Signature, scale: number) {
    const known = this.rasters.get(s.id);
    // A little blur while the view moves is cheaper than drawing everything again
    if (known && Math.abs(known.scale / scale - 1) < 0.12) return known.canvas;
    const canvas = document.createElement('canvas');
    canvas.width = Math.ceil(PIECE_WIDTH * scale);
    canvas.height = Math.ceil(HIGHEST * scale);
    const ctx = canvas.getContext('2d')!;
    ctx.scale(scale, scale);
    drawPiece(ctx, s);
    this.rasters.set(s.id, { canvas, scale });
    return canvas;
  }

  private draw(time: number) {
    const { ctx, view, store } = this;
    const dpr = this.canvas.width / this.size.width;
    const me = this.places.get(store.me);
    const page = me?.page ?? 0;
    const inside = store.cover?.inside ?? '#FFF8EA';
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.fillStyle = '#B9A7EA';
    ctx.fillRect(0, 0, this.canvas.width, this.canvas.height);
    ctx.setTransform(view.scale * dpr, 0, 0, view.scale * dpr, -view.x * dpr, -view.y * dpr);
    ctx.save();
    ctx.shadowColor = 'rgba(43, 27, 102, 0.28)';
    ctx.shadowBlur = 30 * dpr;
    ctx.shadowOffsetY = 10 * dpr;
    ctx.fillStyle = inside;
    ctx.fillRect(0, 0, PAGE.width, PAGE.height);
    ctx.restore();

    // Those below make way for the empty room that is only there while somebody writes
    const room = me && store.mine ? (Math.max(0, this.roomOf(store.mine) - store.mine.height) * me.width) / PIECE_WIDTH : 0;

    for (const [id, spot] of this.places) {
      const s = store.signatures.get(id);
      if (spot.page !== page || !s) continue;
      const unit = spot.width / PIECE_WIDTH;
      const isMine = id === store.me;
      ctx.save();
      const isBelow = me && spot.y > me.y && Math.abs(spot.x - me.x) < me.width / 2;
      ctx.translate(spot.x + spot.width / 2, spot.y + (isBelow ? room : 0));
      ctx.rotate(spot.turn);
      ctx.scale(unit, unit);
      ctx.translate(-PIECE_WIDTH / 2, 0);
      if (isMine) {
        // The paper to write on is a little lighter than the page
        ctx.fillStyle = 'rgba(255, 255, 255, 0.72)';
        ctx.strokeStyle = 'rgba(43, 27, 102, 0.16)';
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.roundRect(0, 0, PIECE_WIDTH, this.roomOf(s), 10);
        ctx.fill();
        ctx.stroke();
      } else ctx.globalAlpha = 0.9;
      ctx.drawImage(this.raster(s, Math.min(3, view.scale * unit * dpr)), 0, 0, PIECE_WIDTH, HIGHEST);
      ctx.globalAlpha = 1;

      if (isMine) {
        if (this.drag?.kind === 'ink') drawStroke(ctx, this.drag.stroke);
        const picked = s.stickers[this.picked];
        if (picked && this.tool === 'sticker') this.drawHold(picked);
      } else {
        const part = store.pens.partOf(id);
        if (part) drawStroke(ctx, part);
        if (part || store.here.includes(id)) {
          const [x, y] = part ? part.points.slice(-3) : [PIECE_WIDTH - 60 + Math.sin(time * 0.9 + spot.y) * 9, Math.min(s.height, HIGHEST) - 40 + Math.cos(time * 1.3 + spot.x) * 6];
          drawPenAt(ctx, part?.pen ?? 'ink', INKS[part?.color ?? s.color] ?? INKS[0], x, y);
        }
      }
      ctx.restore();
    }
  }

  private drawHold(t: Sticker) {
    const { ctx } = this;
    ctx.save();
    ctx.strokeStyle = '#2B1B66';
    ctx.lineWidth = 1.6;
    ctx.setLineDash([6, 5]);
    ctx.beginPath();
    ctx.arc(t.x, t.y, t.size * 0.64, 0, Math.PI * 2);
    ctx.stroke();
    ctx.setLineDash([]);
    const [x, y] = this.handle(t);
    ctx.fillStyle = '#2B1B66';
    ctx.beginPath();
    ctx.arc(x, y, 11, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();
  }

  private handle(t: Sticker) {
    return [t.x + Math.cos(t.turn + 0.8) * t.size * 0.64, t.y + Math.sin(t.turn + 0.8) * t.size * 0.64];
  }

  /** From the screen to the units of the signer's own paper. */
  private toPaper(clientX: number, clientY: number) {
    const spot = this.places.get(this.store.me);
    if (!spot) return null;
    const box = this.canvas.getBoundingClientRect();
    const [x, y] = [(clientX - box.left + this.view.x) / this.view.scale - (spot.x + spot.width / 2), (clientY - box.top + this.view.y) / this.view.scale - spot.y];
    const unit = spot.width / PIECE_WIDTH;
    const [cos, sin] = [Math.cos(-spot.turn), Math.sin(-spot.turn)];
    return { x: (x * cos - y * sin) / unit + PIECE_WIDTH / 2, y: (x * sin + y * cos) / unit };
  }

  down(e: PointerEvent) {
    const at = this.toPaper(e.clientX, e.clientY);
    const { mine } = this.store;
    if (!at || !mine || this.drag) return;
    const reach = e.pointerType === 'touch' ? 24 : 10;
    if (this.tool === 'sticker') {
      const held = mine.stickers[this.picked];
      if (held) {
        const [hx, hy] = this.handle(held);
        if (Math.hypot(at.x - hx, at.y - hy) < 16 + reach) {
          this.drag = { kind: 'size', sticker: this.picked, pointer: e.pointerId };
          return this.hold(e);
        }
      }
      // The uppermost of those under the finger
      const hit = mine.stickers.reduce((found, t, i) => (Math.hypot(at.x - t.x, at.y - t.y) < t.size * 0.55 + reach / 2 ? i : found), -1);
      this.pick(hit);
      if (hit >= 0) {
        const t = mine.stickers[hit];
        this.drag = { kind: 'move', sticker: hit, pointer: e.pointerId, dx: t.x - at.x, dy: t.y - at.y };
        this.hold(e);
      }
      return;
    }
    if (at.x < 0 || at.y < 0 || at.x > PIECE_WIDTH || at.y > this.roomOf(mine)) return;
    this.drag = { kind: 'ink', stroke: { pen: this.pen, color: this.color, points: [at.x, at.y, this.pressure(e, 0.4)] }, pointer: e.pointerId, at: e.timeStamp };
    this.hold(e);
    this.onDraw();
  }

  private hold(e: PointerEvent) {
    this.canvas.setPointerCapture(e.pointerId);
    e.preventDefault();
  }

  /** A real pen says how hard it is pressed. For a finger or a mouse, slow lines are thicker, as with ink. */
  private pressure(e: PointerEvent, guess: number) {
    return e.pointerType === 'pen' && e.pressure > 0 ? Math.min(1, e.pressure) : guess;
  }

  moveTo(e: PointerEvent) {
    const { drag } = this;
    const { mine } = this.store;
    if (!drag || !mine || drag.pointer !== e.pointerId) return;
    if (drag.kind === 'ink') {
      const { points } = drag.stroke;
      for (const step of e.getCoalescedEvents?.() ?? [e]) {
        const at = this.toPaper(step.clientX, step.clientY);
        if (!at) continue;
        const x = Math.min(PIECE_WIDTH, Math.max(0, at.x));
        const y = Math.min(HIGHEST, Math.max(0, at.y));
        const [x0, y0, p0] = points.slice(-3);
        const long = Math.hypot(x - x0, y - y0);
        if (long < 1.1) continue;
        const speed = long / Math.max(1, step.timeStamp - drag.at);
        drag.at = step.timeStamp;
        const guess = p0 + (Math.min(0.85, Math.max(0.12, 0.75 - speed * 0.34)) - p0) * 0.28;
        points.push(x, y, this.pressure(step, guess));
      }
      return;
    }
    const at = this.toPaper(e.clientX, e.clientY);
    const t = mine.stickers[drag.sticker];
    if (!at || !t) return;
    const next =
      drag.kind === 'move'
        ? { ...t, x: Math.min(PIECE_WIDTH - 20, Math.max(20, at.x + drag.dx)), y: Math.min(HIGHEST - 20, Math.max(20, at.y + drag.dy)) }
        : { ...t, size: Math.min(200, Math.max(44, Math.hypot(at.x - t.x, at.y - t.y) / 0.64)), turn: Math.atan2(at.y - t.y, at.x - t.x) - 0.8 };
    this.store.change({ stickers: mine.stickers.map((s, i) => (i === drag.sticker ? next : s)) });
  }

  up(e: PointerEvent) {
    const { drag } = this;
    if (!drag || drag.pointer !== e.pointerId) return;
    this.drag = null;
    if (drag.kind === 'ink') {
      this.lastInk = performance.now();
      this.store.addStroke({ ...drag.stroke, points: smooth(drag.stroke.points) });
    }
    this.isStale = true;
  }

  /** The browser took the pointer away, for a gesture of its own. */
  cancel(e: PointerEvent) {
    if (this.drag?.pointer === e.pointerId) this.drag = null;
    this.isStale = true;
  }

  pick(index: number) {
    this.picked = index;
    this.isStale = true;
    this.onPick(index);
  }

  /** Puts a sticker where there is still room, ready to be moved. */
  addSticker(kind: number) {
    const { mine } = this.store;
    if (!mine) return;
    const n = mine.stickers.length;
    const sticker = { kind, x: PIECE_WIDTH - 74 - (n % 4) * 92, y: Math.min(HIGHEST - 60, Math.max(70, mine.height - 40) + Math.floor(n / 4) * 20), size: 92, turn: ((n * 37) % 40) / 100 - 0.2 };
    this.store.change({ stickers: [...mine.stickers, sticker] });
    this.pick(n);
  }

  removeSticker() {
    const { mine } = this.store;
    if (!mine || this.picked < 0) return;
    this.store.change({ stickers: mine.stickers.filter((_, i) => i !== this.picked) });
    this.pick(-1);
  }

  close() {
    cancelAnimationFrame(this.frame);
    this.stop();
  }
}

/** Takes the shaking of a hand on glass out of a line, but keeps its corners. */
function smooth(points: number[]) {
  const count = points.length / 3;
  if (count < 4) return points;
  const out = points.slice(0, 3);
  for (let i = 1; i < count - 1; i++) {
    const [ax, ay, bx, by, cx, cy] = [points[i * 3 - 3], points[i * 3 - 2], points[i * 3], points[i * 3 + 1], points[i * 3 + 3], points[i * 3 + 4]];
    const isCorner = (bx - ax) * (cx - bx) + (by - ay) * (cy - by) < 0 || Math.hypot(cx - ax, cy - ay) > SMOOTH * 6;
    const k = isCorner ? 0 : 0.5;
    out.push(bx + ((ax + cx) / 2 - bx) * k, by + ((ay + cy) / 2 - by) * k, points[i * 3 + 2]);
  }
  out.push(...points.slice(-3));
  return out;
}

