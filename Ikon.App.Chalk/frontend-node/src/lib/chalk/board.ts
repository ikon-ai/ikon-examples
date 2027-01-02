import type { ChalkCue, ChalkPlay } from '../../generated/protocol/chalk-play';
import { BLOCKS } from './blocks';
import type { Moment } from './blocks/block';
import { question } from './blocks/opening';
import type { Numbers } from './formula';
import { type Bounds, CHALK, Pen, type Point, wrap } from './pen';
import { type Knob, type Scene, snap, start, work } from './scene';
import { scratch } from './sounds';

const [DRAW, POINT, TURN] = [0, 1, 2];
const RING_STAYS = 1400;
const INK_STAYS = 7;
const WIPE = 0.45;
const GRAB = 58;

interface Grip {
  knobs: string[];
  at: (v: Numbers) => Point;
  part?: string;
}

interface Ink {
  color: string;
  points: Point[];
  age: number;
  isDone: boolean;
}

interface Hand {
  x: number;
  y: number;
  toX: number;
  toY: number;
  age: number;
}

/** What the board tells the page around it. */
export interface Told {
  knob: (name: string, value: number, isDone: boolean) => void;
  hand: (x: number, y: number) => void;
  ink: (points: Point[], parts: string[], isDone: boolean) => void;
  word: (index: number) => void;
  numbers: (knobs: Numbers) => void;
  /** Where the voice is that this page hears now, in seconds from where its sound began, or null. */
  heard: (playback: string) => number | null;
}

const handColor = (hand: number) => Object.values(CHALK)[1 + (Math.abs(hand * 7) % 5)];

/** The chalk drawing: draws in time with the voice, and lets a hand take hold of it. */
export class Board {
  isStill = false;
  isAsking = false;
  isThinking = false;
  asked = '';
  private readonly ctx: CanvasRenderingContext2D;
  private scene: Scene | null = null;
  private number = -1;
  private shown = new Set<string>();
  private shares = new Map<string, number>();
  private knobs: Numbers = {};
  private targets: Numbers = {};
  private touched: Record<string, number> = {};
  private play: ChalkPlay | null = null;
  private held: ChalkPlay | null = null;
  private ms = 0;
  private waited = 0;
  private word = -1;
  private cueFrom = new Map<ChalkCue, number>();
  private cueDone = new WeakSet<ChalkCue>();
  private memory: Record<string, unknown> = {};
  private grips: Grip[] = [];
  private bounds = new Map<string, Bounds>();
  private grab: { grip: Grip; dx: number; dy: number } | null = null;
  private line: { points: Point[]; sent: number } | null = null;
  private inks = new Map<number, Ink>();
  private hands = new Map<number, Hand>();
  private tip: { x: number; y: number; seen: number } = { x: 0, y: 0, seen: 0 };
  private bits: { x: number; y: number; vx: number; vy: number; turn: number; age: number; color: string }[] = [];
  private wiped: { picture: HTMLCanvasElement; age: number } | null = null;
  private grain: CanvasPattern | null = null;
  private t = 0;
  private last = 0;
  private toldAt = 0;
  private w = 1000;
  private h = 560;
  private scale = 1;

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly isPreview: boolean,
    private readonly tell: Told,
  ) {
    this.ctx = canvas.getContext('2d')!;
    this.grain = this.ctx.createPattern(grain(), 'repeat');
  }

  /** Puts a drawing on the board, with some of its parts there already. */
  show(scene: Scene | null, number: number, shown: string[]) {
    this.shown = new Set(shown);
    if (number === this.number) return;
    if (this.scene && !this.isPreview && this.canvas.width > 0) {
      const picture = document.createElement('canvas');
      [picture.width, picture.height] = [this.canvas.width, this.canvas.height];
      picture.getContext('2d')!.drawImage(this.canvas, 0, 0);
      this.wiped = { picture, age: 0 };
    }
    this.scene = scene;
    this.number = number;
    this.shares = new Map(shown.map((part) => [part, 1]));
    // The question of an opening is on the board already
    const isOpening = scene?.block === 'opening';
    if (this.isPreview || isOpening) this.shares.set('title', 1);
    if (isOpening) this.wiped = null;
    this.knobs = scene ? start(scene) : {};
    this.targets = { ...this.knobs };
    this.touched = {};
    this.memory = {};
    this.inks.clear();
    this.grab = this.line = null;
    this.t = 0;
    this.bounds.clear();
    this.tell.numbers(this.knobs);
    if (this.held?.Board === number) this.say(this.held);
  }

  /** The teacher begins to talk. The words can come before the drawing they are about. */
  say(play: ChalkPlay) {
    if (this.play && play.Run < this.play.Run) return;
    if (play.Board !== this.number) {
      this.held = play;
      return;
    }
    this.held = null;
    this.play = play;
    this.ms = play.Now;
    this.waited = 0;
    this.word = -1;
    this.cueFrom.clear();
  }

  hush(run: number) {
    if (this.play && run >= this.play.Run) {
      this.play = null;
      this.tell.word(-1);
    }
    if (this.held && run >= this.held.Run) this.held = null;
  }

  /** Somebody else, or the app, has moved a number. */
  turned(board: number, name: string, value: number) {
    if (board === this.number && !this.grab?.grip.knobs.includes(name)) this.targets[name] = value;
  }

  /** This person moves a number. */
  turn(name: string, value: number, isDone: boolean) {
    const knob = this.scene?.knobs.find((k) => k.name === name);
    if (!knob) return;
    const next = snap(knob, value);
    const isNew = this.targets[name] !== next;
    this.targets[name] = next;
    this.touched[name] = performance.now();
    if (isNew || isDone) this.tell.knob(name, next, isDone);
  }

  /** This person has let a slider go, where its last move left it. */
  letGo(name: string) {
    this.turn(name, this.targets[name], true);
  }

  handAt(id: number, x: number, y: number) {
    const hand = this.hands.get(id) ?? { x: x * this.w, y: y * this.h, toX: 0, toY: 0, age: 0 };
    this.hands.set(id, Object.assign(hand, { toX: x * this.w, toY: y * this.h, age: 0 }));
  }

  inkFrom(id: number, points: number[], isDone: boolean) {
    let ink = this.inks.get(id);
    if (!ink || ink.isDone) this.inks.set(id, (ink = { color: handColor(id), points: [], age: 0, isDone: false }));
    for (let i = 0; i + 1 < points.length; i += 2) ink.points.push([points[i] * this.w, points[i + 1] * this.h]);
    ink.isDone = isDone;
  }

  cheer() {
    const colors = Object.values(CHALK);
    this.bits = Array.from({ length: this.isStill ? 14 : 46 }, (_, i) => {
      const [turn, fast] = [i * 2.4, 180 + ((i * 53) % 260)];
      return { x: this.w / 2, y: this.h * 0.45, vx: Math.cos(turn) * fast * 1.5, vy: Math.sin(turn) * fast - 160, turn, age: 0, color: colors[i % colors.length] };
    });
  }

  resize() {
    const { clientWidth, clientHeight } = this.canvas;
    if (clientWidth === 0 || clientHeight === 0) return;
    const dots = Math.min(2, window.devicePixelRatio);
    [this.canvas.width, this.canvas.height] = [Math.round(clientWidth * dots), Math.round(clientHeight * dots)];
    // Each drawing gets a sheet of about the same size, wider or taller as the page is
    const shape = clientWidth / clientHeight;
    this.h = shape > 1.25 ? 580 : Math.min(860, 640 / shape);
    this.w = shape > 1.25 ? this.h * shape : 640;
    if (shape <= 1.25 && 640 / shape > 860) this.w = 860 * shape;
    if (this.isPreview) [this.w, this.h] = [this.w * 0.94, this.h * 0.94];
    this.scale = this.canvas.width / this.w;
  }

  private at(e: { clientX: number; clientY: number }): Point {
    const box = this.canvas.getBoundingClientRect();
    return [((e.clientX - box.left) / box.width) * this.w, ((e.clientY - box.top) / box.height) * this.h];
  }

  down(e: PointerEvent) {
    if (!this.scene) return;
    const [x, y] = this.at(e);
    const v = work(this.scene, this.knobs, this.t);
    const near = this.grips.map((grip) => ({ grip, at: grip.at(v) })).sort((a, b) => Math.hypot(a.at[0] - x, a.at[1] - y) - Math.hypot(b.at[0] - x, b.at[1] - y))[0];
    if (near && Math.hypot(near.at[0] - x, near.at[1] - y) < GRAB) this.grab = { grip: near.grip, dx: near.at[0] - x, dy: near.at[1] - y };
    else {
      this.line = { points: [[x, y]], sent: 0 };
      this.inks.set(0, { color: CHALK.yellow, points: this.line.points, age: 0, isDone: false });
    }
  }

  move(e: PointerEvent) {
    const [x, y] = this.at(e);
    this.tell.hand(x / this.w, y / this.h);
    if (this.grab) this.drag([x + this.grab.dx, y + this.grab.dy]);
    else if (this.line) {
      const [px, py] = this.line.points[this.line.points.length - 1];
      if (Math.hypot(x - px, y - py) < 5 || this.line.points.length > 900) return;
      this.line.points.push([x, y]);
      if (this.line.points.length - this.line.sent > 8) this.sendInk([], false);
    }
  }

  up() {
    if (this.grab) for (const name of this.grab.grip.knobs) this.turn(name, this.targets[name], true);
    this.grab = null;
    if (!this.line) return;
    const { points } = this.line;
    let parts: string[];
    const [left, right] = [Math.min(...points.map((q) => q[0])), Math.max(...points.map((q) => q[0]))];
    const [top, bottom] = [Math.min(...points.map((q) => q[1])), Math.max(...points.map((q) => q[1]))];
    if (right - left < 24 && bottom - top < 24) {
      // A tap means the thing under the finger
      const touched = this.partAt((left + right) / 2, (top + bottom) / 2);
      parts = touched ? [touched] : [];
      if (touched) {
        const ring = ringOf(this.bounds.get(touched)!, this.w, this.h);
        points.splice(0, points.length, ...ring);
        this.line.sent = 0;
      } else this.inks.delete(0);
    } else {
      // The ring goes round a thing when it has its middle, and is not much smaller than the thing
      const isRound = (b: Bounds) => inside(left, right, (b.left + b.right) / 2) && inside(top, bottom, (b.top + b.bottom) / 2) && b.right - b.left < (right - left) * 1.6;
      parts = [...this.bounds].filter(([part, b]) => this.isPart(part) && isRound(b)).map(([part]) => part);
      if (parts.length === 0) {
        const touched = this.partAt((left + right) / 2, (top + bottom) / 2);
        if (touched) parts = [touched];
      }
    }
    if (points.length > 1) this.sendInk(parts, true);
    const ink = this.inks.get(0);
    if (ink) ink.isDone = true;
    this.line = null;
  }

  private sendInk(parts: string[], isDone: boolean) {
    const { points, sent } = this.line!;
    this.tell.ink(points.slice(sent).slice(0, 190).map(([x, y]): Point => [x / this.w, y / this.h]), parts, isDone);
    this.line!.sent = points.length;
  }

  private isPart = (name: string) => this.scene?.parts.includes(name) ?? false;

  private partAt(x: number, y: number): string | undefined {
    const size = (b: Bounds) => (b.right - b.left) * (b.bottom - b.top);
    return [...this.bounds].filter(([part, b]) => this.isPart(part) && inside(b.left - 14, b.right + 14, x) && inside(b.top - 14, b.bottom + 14, y)).sort((a, b) => size(a[1]) - size(b[1]))[0]?.[0];
  }

  /** Whether a hand could take hold of something here. */
  isGrip(e: PointerEvent): boolean {
    if (!this.scene) return false;
    const [x, y] = this.at(e);
    const v = work(this.scene, this.knobs, this.t);
    return this.grips.some((grip) => {
      const [gx, gy] = grip.at(v);
      return Math.hypot(gx - x, gy - y) < GRAB;
    });
  }

  /** Finds the numbers that bring the grip closest to the hand. */
  private drag([x, y]: Point) {
    const { grip } = this.grab!;
    const scene = this.scene!;
    for (const name of grip.knobs) {
      const knob = scene.knobs.find((k) => k.name === name)!;
      const count = Math.min(400, Math.round((knob.max - knob.min) / knob.step));
      let [best, nearest] = [this.targets[name], Infinity];
      for (let i = 0; i <= count; i++) {
        const value = snap(knob, knob.min + ((knob.max - knob.min) * i) / count);
        const [gx, gy] = grip.at(work(scene, { ...this.targets, [name]: value }, this.t));
        const far = Math.hypot(gx - x, gy - y);
        if (far < nearest) [best, nearest] = [value, far];
      }
      this.turn(name, best, false);
    }
  }

  /** Draws one moment. */
  frame(now: number) {
    const dt = Math.min(0.05, (now - this.last) / 1000);
    this.last = now;
    this.t += dt;
    this.follow(dt);
    this.ease(dt);
    const { ctx } = this;
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);
    if (this.wiped) this.wipe(dt);
    ctx.setTransform(this.scale, 0, 0, this.scale, 0, 0);
    const pen = new Pen(ctx, this.w, this.h, this.isPreview, (part) => this.shares.get(part) ?? 0);
    if (this.scene) this.draw(pen, this.scene, dt);
    else if (this.asked !== '') this.think(pen);
    if (this.scene && this.isThinking) this.scribble(pen, this.h - 24, this.t);
    this.rings(pen);
    this.drawInks(pen, dt);
    this.rub();
    if (this.isPreview) return;
    if (this.scene) this.handles(pen);
    this.stick(pen, dt);
    this.drawHands(pen, dt);
    this.burst(pen, dt);
    if (now - this.toldAt > 90) {
      this.toldAt = now;
      this.tell.numbers({ ...this.targets });
    }
  }

  /** Moves the time of the lesson along with the voice that is heard here. */
  private follow(dt: number) {
    const { play } = this;
    if (!play) return;
    this.waited += dt;
    const heard = play.Playback === '' ? null : this.tell.heard(play.Playback);
    if (heard !== null) {
      const off = play.From + heard * 1000 - this.ms;
      this.ms += Math.abs(off) > 250 ? off : dt * 1000 + off * 0.12;
    } else if (play.Playback === '' || this.ms > play.From + 400 || this.waited > 1.5) {
      // Nothing is heard here, or the voice has ended. The board goes on by its own clock
      this.ms += dt * 1000;
    }

    for (const cue of play.Cues) {
      if (cue.At > this.ms) continue;
      const share = Math.min(1, (this.ms - cue.At) / Math.max(1, cue.Length));
      if (cue.Act === DRAW) this.shares.set(cue.Target, Math.max(this.shares.get(cue.Target) ?? 0, share));
      if (cue.Act === TURN && !this.cueDone.has(cue)) this.turnBy(cue, share);
    }

    let word = -1;
    while (word + 1 < play.Words.length && play.Words[word + 1].At <= this.ms) word++;
    if (word !== this.word) this.tell.word((this.word = word));
    const end = Math.max(play.Words[play.Words.length - 1]?.At ?? 0, ...play.Cues.map((c) => c.At + c.Length)) + RING_STAYS + 600;
    if (this.ms > end) this.play = null;
  }

  private turnBy(cue: ChalkCue, share: number) {
    const from = this.cueFrom.get(cue) ?? this.targets[cue.Target];
    if (!this.cueFrom.has(cue)) this.cueFrom.set(cue, from);
    // While a learner holds this number, or has just moved it, the teacher does not move it
    const began = performance.now() - (this.ms - cue.At);
    if (this.grab?.grip.knobs.includes(cue.Target) || (this.touched[cue.Target] ?? 0) > began) {
      this.cueDone.add(cue);
      return;
    }
    const soft = share * share * (3 - 2 * share);
    this.targets[cue.Target] = share === 1 ? cue.Value : from + (cue.Value - from) * soft;
    if (share === 1) this.cueDone.add(cue);
  }

  private ease(dt: number) {
    if (!this.scene) return;
    const isSaying = new Set(this.play?.Cues.filter((c) => c.Act === DRAW && c.At + c.Length > this.ms).map((c) => c.Target));
    for (const part of [...this.shown, 'title']) {
      const share = this.shares.get(part) ?? 0;
      if (share < 1 && !isSaying.has(part)) this.shares.set(part, Math.min(1, share + dt * 1.6));
    }
    for (const knob of this.scene.knobs) {
      const [now, to] = [this.knobs[knob.name], this.targets[knob.name]];
      const isSmooth = (knob.max - knob.min) / knob.step > 12;
      this.knobs[knob.name] = !isSmooth ? snap(knob, to) : Math.abs(to - now) < knob.step / 50 ? to : now + (to - now) * (1 - Math.exp(-26 * dt));
    }
  }

  private draw(pen: Pen, scene: Scene, dt: number) {
    this.grips = [];
    const isFree = (name: string) => scene.knobs.some((k) => k.name === name && !k.isFixed);
    const moment: Moment = {
      scene,
      v: work(scene, this.knobs, this.t),
      o: scene.options,
      t: this.t,
      dt,
      memory: this.memory,
      grip: (knobs, at, part) => {
        if (knobs.every(isFree) && (part === undefined || (this.shares.get(part) ?? 0) >= 1)) this.grips.push({ knobs, at, part });
      },
    };
    if (scene.block !== 'opening') this.title(pen, scene.title);
    BLOCKS[scene.block](pen, moment);
    this.bounds = pen.bounds;
  }

  private title(pen: Pen, words: string) {
    const [size, lines] = this.w < 800 ? [36, wrap(words, 26).slice(0, 2)] : [40, [words]];
    pen.part('title', () => lines.forEach((line, i) => pen.text(line, this.w / 2, 38 + i * 42, { size, weight: 700 })));
  }

  /** The question on the board, and a line that goes on being scribbled under it. */
  private think(pen: Pen) {
    this.shares.set('asked', Math.min(1, this.t / 1.1));
    const under = question(pen, 'asked', this.asked);
    if (this.t > 1.1) this.scribble(pen, under + 50, this.t - 1.1);
  }

  private scribble(pen: Pen, y: number, t: number) {
    this.shares.set('scribble', 1);
    const wide = Math.min(300, this.w * 0.5);
    const share = (t % 2.4) / 2.4;
    const points = Array.from({ length: 81 }, (_, i): Point => [this.w / 2 - wide / 2 + (wide * i) / 80, y + Math.sin(i * 0.62) * 13]);
    const [from, to] = [Math.max(0, Math.round((share * 2 - 1) * 80)), Math.min(80, Math.round(share * 2 * 80))];
    if (to - from <= 1) return;
    pen.part('scribble', () => pen.path(points.slice(from, to + 1), { color: 'yellow', width: 6, exact: true }));
    if (share < 0.5) pen.tip = points[to];
  }

  private rings(pen: Pen) {
    for (const cue of this.play?.Cues ?? []) {
      const bounds = this.bounds.get(cue.Target);
      const gone = this.ms - cue.At;
      if (cue.Act !== POINT || !bounds || gone < 0 || gone > cue.Length + RING_STAYS) continue;
      const key = `ring ${cue.Target}`;
      this.shares.set(key, Math.min(1, gone / Math.max(1, Math.min(cue.Length, 800))));
      pen.part(key, () => pen.path(ringOf(bounds, this.w, this.h), { color: 'yellow', width: 5, alpha: Math.min(1, (cue.Length + RING_STAYS - gone) / 400) }));
    }
  }

  private drawInks(pen: Pen, dt: number) {
    this.shares.set('ink', 1);
    for (const [id, ink] of this.inks) {
      if (ink.isDone) ink.age += dt;
      if (ink.age > INK_STAYS) this.inks.delete(id);
      else pen.part('ink', () => pen.path(ink.points, { color: ink.color, width: 6, alpha: Math.min(1, INK_STAYS - ink.age), exact: true }));
    }
    pen.bounds.delete('ink');
  }

  private wipe(dt: number) {
    const wiped = this.wiped!;
    wiped.age += dt;
    const share = wiped.age / WIPE;
    if (share >= 1) {
      this.wiped = null;
      return;
    }
    this.ctx.globalAlpha = (1 - share) ** 2;
    this.ctx.drawImage(wiped.picture, share * 26 * this.scale, 0, this.canvas.width, this.canvas.height);
    this.ctx.globalAlpha = 1;
  }

  /** Lets the stone show through the chalk. */
  private rub() {
    const { ctx } = this;
    if (!this.grain) return;
    ctx.save();
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.globalCompositeOperation = 'destination-out';
    ctx.fillStyle = this.grain;
    ctx.fillRect(0, 0, this.canvas.width, this.canvas.height);
    ctx.restore();
  }

  private handles(pen: Pen) {
    const { ctx } = pen;
    const v = work(this.scene!, this.knobs, this.t);
    for (const grip of this.grips) {
      const [x, y] = grip.at(v);
      const isHeld = this.grab?.grip.knobs.join() === grip.knobs.join();
      const beat = this.isStill ? 0.5 : (Math.sin(this.t * 3.4) + 1) / 2;
      ctx.beginPath();
      ctx.arc(x, y, isHeld ? 27 : 19 + (this.isAsking ? beat * 5 : 0), 0, Math.PI * 2);
      ctx.fillStyle = '#FFFDF6';
      ctx.globalAlpha = isHeld ? 0.35 : this.isAsking ? 0.26 : 0.12;
      ctx.fill();
      ctx.globalAlpha = isHeld || this.isAsking ? 1 : 0.6;
      ctx.lineWidth = 3;
      ctx.strokeStyle = '#FFFDF6';
      ctx.stroke();
      ctx.globalAlpha = 1;
    }
  }

  /** The teacher's piece of chalk, wherever something is being drawn or moved. */
  private stick(pen: Pen, dt: number) {
    let to = pen.tip;
    if (!to && this.play && this.scene) {
      const turning = this.play.Cues.find((c) => c.Act === TURN && c.At <= this.ms && this.ms <= c.At + c.Length);
      const grip = turning && this.grips.find((g) => g.knobs.includes(turning.Target));
      if (grip) to = grip.at(work(this.scene, this.knobs, this.t));
    }
    const { tip } = this;
    if (to) {
      const quick = tip.seen <= 0 ? 1 : 1 - Math.exp(-34 * dt);
      const [dx, dy] = [(to[0] - tip.x) * quick, (to[1] - tip.y) * quick];
      tip.x += dx;
      tip.y += dy;
      tip.seen = Math.min(1, tip.seen + dt * 9);
      scratch(pen.tip && this.scene ? Math.min(1, Math.hypot(dx, dy) / Math.max(dt, 0.001) / 900) : 0);
    } else {
      tip.seen = Math.max(0, tip.seen - dt * 3.5);
      scratch(0);
    }
    if (tip.seen <= 0) return;
    const { ctx } = pen;
    ctx.save();
    ctx.globalAlpha = tip.seen;
    ctx.translate(tip.x, tip.y);
    ctx.rotate(-0.85);
    ctx.fillStyle = 'rgba(20, 24, 45, 0.28)';
    ctx.beginPath();
    ctx.roundRect(5, 3, 84, 19, 8);
    ctx.fill();
    ctx.fillStyle = '#FFFDF6';
    ctx.beginPath();
    ctx.roundRect(0, -9, 84, 18, [4, 8, 8, 4]);
    ctx.fill();
    ctx.fillStyle = '#FF9B85';
    ctx.beginPath();
    ctx.roundRect(34, -9, 50, 18, [0, 8, 8, 0]);
    ctx.fill();
    ctx.fillStyle = 'rgba(35, 40, 63, 0.14)';
    ctx.fillRect(0, 2, 84, 7);
    ctx.restore();
  }

  private drawHands({ ctx }: Pen, dt: number) {
    for (const [id, hand] of this.hands) {
      hand.age += dt;
      if (hand.age > 5) {
        this.hands.delete(id);
        continue;
      }
      const quick = 1 - Math.exp(-16 * dt);
      hand.x += (hand.toX - hand.x) * quick;
      hand.y += (hand.toY - hand.y) * quick;
      ctx.save();
      ctx.translate(hand.x, hand.y);
      ctx.globalAlpha = Math.min(1, 5 - hand.age);
      ctx.fillStyle = handColor(id);
      ctx.strokeStyle = '#23283F';
      ctx.lineWidth = 3;
      ctx.lineJoin = 'round';
      ctx.beginPath();
      // A pointing hand: one finger up, the others folded
      ctx.roundRect(-5, 0, 10, 26, 5);
      ctx.roundRect(-9, 18, 28, 24, 9);
      ctx.stroke();
      ctx.fill();
      ctx.restore();
    }
  }

  private burst({ ctx }: Pen, dt: number) {
    this.bits = this.bits.filter((bit) => (bit.age += dt) < 1.5);
    for (const bit of this.bits) {
      if (!this.isStill) {
        bit.vy += 420 * dt;
        bit.x += bit.vx * dt;
        bit.y += bit.vy * dt;
        bit.turn += dt * 4;
      } else [bit.x, bit.y] = [this.w / 2 + bit.vx * 0.5, this.h * 0.45 + bit.vy * 0.5];
      ctx.save();
      ctx.translate(bit.x, bit.y);
      ctx.rotate(bit.turn);
      ctx.globalAlpha = Math.min(1, (1.5 - bit.age) * 2);
      ctx.fillStyle = bit.color;
      ctx.beginPath();
      ctx.roundRect(-13, -4, 26, 8, 4);
      ctx.fill();
      ctx.restore();
    }
  }
}

const inside = (low: number, high: number, x: number) => x >= low && x <= high;

/** A ring drawn by hand round something, a little more than once round. */
function ringOf(b: Bounds, w: number, h: number): Point[] {
  const [x, y] = [(b.left + b.right) / 2, (b.top + b.bottom) / 2];
  const rx = Math.min(w / 2 - 12, Math.max(30, ((b.right - b.left) / 2) * 1.16 + 16));
  const ry = Math.min(h / 2 - 12, Math.max(30, ((b.bottom - b.top) / 2) * 1.16 + 16));
  return Array.from({ length: 45 }, (_, i): Point => {
    const turn = -2 + (i / 44) * 6.9;
    const loose = 1 + (i / 44) * 0.05;
    return [Math.min(w - 5, Math.max(5, x + Math.cos(turn) * rx * loose)), Math.min(h - 5, Math.max(5, y + Math.sin(turn) * ry * loose))];
  });
}

/** Small holes, as the chalk leaves them between the grains of the stone. */
function grain(): HTMLCanvasElement {
  const tile = document.createElement('canvas');
  tile.width = tile.height = 256;
  const ctx = tile.getContext('2d')!;
  const picture = ctx.createImageData(256, 256);
  let seed = 7;
  const next = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
  for (let i = 3; i < picture.data.length; i += 4) picture.data[i] = next() < 0.24 ? 40 + next() * 140 : next() * 26;
  ctx.putImageData(picture, 0, 0);
  return tile;
}

export const isFree = (knob: Knob) => !knob.isFixed;
