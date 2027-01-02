import { appMessaging } from '@ikonai/sdk';
import { HandsInputMessage } from '../../generated/protocol/hands-input';
import { LumpStateMessage } from '../../generated/protocol/lump-state';
import { personColor, readGrains, type Finish } from './finish';
import type { Sight } from './hands/eyes';
import { createHand, pairUp, type PicturePoint, type SeenHand } from './rules/gestures';
import { apply, CUT, FINE, frontAt, GRAB, GRAINS, handTools, newHandMemory, newLump, pack, packTools, settle, unpack, type HandLike, type Lump, type Tool } from './rules/lump';
import { filmAt, FILMS, pose, seen } from './rules/puppet';
import type { Stage } from './scene/stage';
import type { Sounds } from './sounds';

/** What a mouse or a finger does to the glass. */
export type Mode = 'pull' | 'press' | 'cut';

/** What the page shows about the play, a few times a second. */
export interface Hud {
  /** The first screen's own hands are shaping. */
  isDemo: boolean;
  /** How many of the person's hands the camera sees. */
  hands: number;
  pieces: number;
}

export interface Stats {
  fps: number;
  /** Milliseconds for one picture: the rules, the skin and the drawing. */
  frameMs: number;
  slowestMs: number;
  skinMs: number;
  /** Milliseconds from a camera picture to the glass being drawn where the hand in it is. */
  handToGlassMs: number;
  handToGlassMostMs: number;
  /** Milliseconds the hand finder takes for one picture. */
  finderMs: number;
  sights: number;
}

type Messaging = ReturnType<typeof appMessaging>;

const POSE_BYTES = 1 + 21 * 6;
const SEND_EVERY = 1 / 30;
const MELT = 2.5;
const GLOVE = 0.6;

interface Finger extends HandLike {
  id: number;
  downX: number;
  downY: number;
}

const idle = (): Finger => ({ id: -1, seen: false, x: 0, y: 0, vx: 0, vy: 0, size: 0.24, depth: 0, pinch: false, grip: false, chop: false, open: false, rolled: 0, tips: [], downX: 0, downY: 0 });

/** One person's play at a lump: reads their hands, shapes their own copy of the glass at once, tells the server, and follows what the server decides. */
export class Play {
  onHud: ((hud: Hud) => void) | null = null;
  sounds: Sounds | null = null;
  mode: Mode = 'pull';

  private readonly messaging: Messaging;
  private readonly heard: ReturnType<Messaging['on']>[] = [];
  private readonly fresh = pack(newLump());
  private lump: Lump = newLump();
  private readonly trackers = [createHand(), createHand()];
  private readonly memories = [0, 1, 2, 3].map((slot) => newHandMemory(slot));
  private readonly fingers = [idle(), idle()];
  private readonly judged = { x: [] as number[], y: [] as number[], z: [] as number[], heat: [] as number[], tick: -1, has: false };
  private others: { seat: number; hands: (number[][] | null)[]; holds: boolean[] }[] = [];
  private colors = new Map<number, number>();
  private lumpId = 0;
  private mustAdopt = true;
  private isBench = true;
  private film: { name: string; at: number; isOwn: boolean } | null = { name: 'demo', at: 0, isOwn: true };
  private sight: Sight | null = null;
  private isSightNew = false;
  private cameraOn = false;
  private out: Tool[] = [];
  private cut: Tool | null = null;
  private sentAt = 0;
  /** The number of the last message this page sent, and the last number the server says it has dealt with. */
  private sent = 0;
  private shapedWith = 0;
  private sentHands = false;
  private steps = 0;
  private time = 0;
  private hudAt = 0;
  private lastPieces = 1;
  private wasHolding = false;
  private dirty = true;
  private readonly timing = { fps: 60, frameMs: 0, slowestMs: 0, lag: 0, lagMost: 0, lags: 0, finder: 0, sights: 0, frames: 0 };

  constructor(client: Parameters<typeof appMessaging>[0], private readonly stage: Stage, private me: number) {
    this.messaging = appMessaging(client);
    this.heard.push(this.messaging.on(LumpStateMessage, (state) => this.hear(state.Lump, state.Tick, state.Heard, state.Grains, state.Hands)));
  }

  /** Who is here: this person's seat, and everybody's colour by seat. */
  setPeople(me: number, colors: Map<number, number>) {
    this.me = me;
    this.colors = colors;
  }

  /** Which lump this person is at. Another one is taken over whole when the server next tells of it. */
  setLump(id: number) {
    if (id === this.lumpId) return;
    this.lumpId = id;
    this.mustAdopt = true;
    this.judged.has = false;
    this.others = [];
  }

  setFinish(finish: Finish, isNew: boolean) {
    this.stage.bench.setFinish(finish, isNew);
    this.dirty = true;
  }

  /** Whether the bench is what is shown. Shelves and results take no hands. */
  setBench(isBench: boolean) {
    this.isBench = isBench;
    this.stage.setBenchVisible(isBench);
  }

  get isDemo() {
    return this.film?.isOwn === true;
  }

  /** Ends the first screen's own show, and takes the lump as the server has it. */
  wake() {
    if (!this.isDemo) return;
    this.film = null;
    this.trackers.forEach((t) => t.read(null, this.time + 9, 1, 1));
    this.mustAdopt = true;
    if (this.judged.has) this.adopt();
    else unpack(this.lump, this.fresh);
    this.dirty = true;
  }

  /** Plays a film of made-up hands as if the camera saw them, through everything up to the server. */
  playFilm(name: string): boolean {
    if (!FILMS[name]) return false;
    this.wake();
    this.film = { name, at: this.time, isOwn: false };
    return true;
  }

  setCamera(isOn: boolean) {
    this.cameraOn = isOn;
    this.sight = null;
    if (isOn) this.wake();
    else this.trackers.forEach((t) => t.read(null, this.time + 9, 1, 1));
  }

  see(sight: Sight) {
    this.sight = sight;
    this.isSightNew = true;
    this.timing.finder += (sight.tookMs - this.timing.finder) * 0.1;
    this.timing.sights++;
  }

  down(id: number, px: number, py: number) {
    if (!this.isBench || this.me < 0) return;
    this.wake();
    const finger = this.fingers.find((f) => !f.seen) ?? this.fingers[0];
    const [x, y] = this.stage.toRoom(px, py);
    Object.assign(finger, idle(), { id, seen: true, x, y, downX: x, downY: y, pinch: this.mode === 'pull', open: this.mode === 'press' });
  }

  move(id: number, px: number, py: number) {
    const finger = this.fingers.find((f) => f.seen && f.id === id);
    if (!finger) return;
    [finger.x, finger.y] = this.stage.toRoom(px, py);
  }

  up(id: number) {
    const finger = this.fingers.find((f) => f.seen && f.id === id);
    if (!finger) return;
    finger.seen = false;
    const [dx, dy] = [finger.x - finger.downX, finger.y - finger.downY];
    const long = Math.hypot(dx, dy);
    // A stroke across the glass is a cut along the stroke
    if (this.mode === 'cut' && long > 0.25) this.cut = { k: CUT, id: 2, x: (finger.x + finger.downX) / 2, y: (finger.y + finger.downY) / 2, z: 0, nx: -dy / long, ny: dx / long, nz: 0 };
  }

  /** Whether there is glass under a place on the page. */
  isOnGlass(px: number, py: number) {
    const [x, y] = this.stage.toRoom(px, py);
    return frontAt(this.lump, x, y, 0.12) !== null;
  }

  frame(now: number, dt: number) {
    const began = performance.now();
    this.time = now;
    const { stage, lump } = this;
    const tools: Tool[] = [];
    const drawn: { key: string; points: number[][] | null; color: string; isHolding: boolean }[] = [];
    const mine = personColor(this.colors.get(this.me) ?? this.me);
    let usedSight = false;
    let handsSeen = 0;

    // Somebody without a seat watches: their hands are not read, and their copy of the glass only follows
    const mayShape = this.me >= 0 || this.isDemo;
    if (this.isBench && !mayShape) this.follow(dt, false);
    if (this.isBench && mayShape) {
      const hands = this.readHands(now);
      usedSight = hands.usedSight;
      hands.seen.forEach((hand, slot) => {
        const mem = this.memories[slot];
        tools.push(...handTools(lump, hand, mem));
        if (hand?.seen) handsSeen++;
        const points = hand?.seen ? hand.points.map((p) => [p[0], p[1], mem.at[2] + p[2] * 0.6]) : null;
        // The first screen's hands wear the first two colours, as two friends would
        drawn.push({ key: `me${slot}`, points, color: this.isDemo ? personColor(slot) : mine, isHolding: mem.holding });
      });
      this.fingers.forEach((finger, k) => {
        const mem = this.memories[2 + k];
        if (finger.seen && finger.open) finger.depth = Math.min(0.42, finger.depth + dt * 0.3);
        tools.push(...handTools(lump, this.mode === 'cut' ? null : finger, mem));
        // A mouse or a finger is drawn as a glove too, so that everybody sees who is shaping
        const points = finger.seen && this.mode !== 'cut' ? pose({ x: finger.x, y: finger.y, size: 0.2, pinch: finger.pinch ? 1 : 0, roll: k === 0 ? -0.5 : 0.5, flip: k === 1 }).map((p) => [p[0], p[1], mem.at[2] + 0.05]) : null;
        drawn.push({ key: `me${2 + k}`, points, color: mine, isHolding: mem.holding });
      });
      if (this.cut) {
        tools.push(this.cut);
        this.cut = null;
      }

      apply(lump, tools);
      this.steps += Math.min(3, dt * 60);
      const iterations = Math.floor(this.steps);
      this.steps -= iterations;
      if (iterations > 0) settle(lump, iterations);
      if (this.isDemo) this.meltBack(now, dt);
      else {
        this.follow(dt, tools.length > 0);
        this.tell(now, tools, drawn);
      }

      const holding = this.memories.some((m) => m.holding);
      if (holding && !this.wasHolding && tools.some((t) => t.k === GRAB)) this.sounds?.grab();
      this.wasHolding = holding;
      if (lump.pieces !== this.lastPieces && !this.mustAdopt) {
        if (lump.pieces > this.lastPieces) this.sounds?.cut();
        else this.sounds?.join();
      }
      this.lastPieces = lump.pieces;
    }

    let warmth = 0;
    const middle: [number, number, number] = [0, 0, 0];
    for (let i = 0; i < lump.n; i++) {
      warmth += lump.heat[i] / lump.n;
      middle[0] += lump.x[i] / lump.n;
      middle[1] += lump.y[i] / lump.n;
      middle[2] += lump.z[i] / lump.n;
    }
    if (this.isBench && (this.dirty || tools.length > 0 || lump.moved > 2e-4 || warmth > 0.004)) {
      stage.bench.shape(lump.x, lump.y, lump.z, lump.heat, lump.n);
      this.dirty = false;
    }
    if (this.isBench) {
      for (const d of drawn) stage.hand(d.key, d.points, d.color, d.isHolding);
      for (const other of this.others) other.hands.forEach((points, h) => stage.hand(`p${other.seat}-${h}`, points, personColor(this.colors.get(other.seat) ?? other.seat), other.holds[h]));
    }
    stage.render(dt, warmth, middle);

    const t = this.timing;
    const took = performance.now() - began;
    t.frames++;
    t.fps += (1 / dt - t.fps) * 0.05;
    t.frameMs += (took - t.frameMs) * 0.05;
    t.slowestMs = Math.max(t.slowestMs * 0.999, took);
    if (usedSight && this.sight) {
      const lag = performance.now() - this.sight.time * 1000;
      t.lags++;
      t.lag += (lag - t.lag) / Math.min(t.lags, 60);
      t.lagMost = Math.max(t.lagMost, lag);
    }
    if (now - this.hudAt > 0.2) {
      this.hudAt = now;
      this.onHud?.({ isDemo: this.isDemo, hands: handsSeen, pieces: lump.pieces });
    }
  }

  stats(): Stats {
    const t = this.timing;
    return { fps: t.fps, frameMs: t.frameMs, slowestMs: t.slowestMs, skinMs: this.stage.bench.skinMs, handToGlassMs: t.lag, handToGlassMostMs: t.lagMost, finderMs: t.finder, sights: t.sights };
  }

  /** The lump as numbers that say something about its form, for checks from outside the page. */
  state() {
    const { lump } = this;
    const span = (v: number[]) => [Math.min(...v), Math.max(...v)].map((n) => Math.round(n * 100) / 100);
    return { pieces: lump.pieces, sizes: lump.sizes, x: span(lump.x), y: span(lump.y), z: span(lump.z), film: this.film?.name ?? '', judgedTick: this.judged.tick, lump: this.lumpId };
  }

  close() {
    this.heard.forEach((h) => h.close());
  }

  /** The person's two hands this frame: from a film, from the camera, or none. */
  private readHands(now: number): { seen: (SeenHand | null)[]; usedSight: boolean } {
    const { view } = this.stage;
    if (this.film) {
      const film = FILMS[this.film.name];
      let at = now - this.film.at;
      if (at > film.length) {
        if (!this.film.isOwn) {
          this.film = null;
          return { seen: this.trackers.map((t) => t.read(null, now + 9, 1, 1)), usedSight: false };
        }
        this.film.at = now;
        at = 0;
      }
      const hands = filmAt(this.film.name, at);
      return { seen: this.trackers.map((t, k) => t.read(hands[k] ? seen(hands[k], view.w, view.h) : null, now, view.w, view.h)), usedSight: false };
    }
    if (!this.cameraOn || !this.sight) return { seen: [null, null], usedSight: false };
    if (!this.isSightNew) return { seen: this.trackers.map((t) => t.hand), usedSight: false };
    this.isSightNew = false;
    const { hands, time, aspect } = this.sight;
    // The camera's picture covers the page, a little larger, so that a hand at its edge still reaches the edge of the room
    const high = Math.max(view.h, view.w / aspect) * 1.08;
    const wide = high * aspect;
    const raise = view.cy / high;
    const found = hands.map((points) => {
      // A hand at arm's length fills a third of the picture, which would be as large as the lump. The glove is that hand made
      // smaller about its palm, so that two of them have room to work
      const palm = [0, 5, 9, 13, 17].reduce((sum, k) => [sum[0] + points[k].x / 5, sum[1] + points[k].y / 5], [0, 0]);
      return points.map((p): PicturePoint => ({ x: palm[0] + (p.x - palm[0]) * GLOVE, y: palm[1] + (p.y - palm[1]) * GLOVE - raise, z: (p.z ?? 0) * GLOVE }));
    });
    const palms = found.map((points) => [(0.5 - points[9].x) * wide, (0.5 - points[9].y) * high]);
    const before = this.trackers.map((t) => (t.hand.seen ? [t.hand.x, t.hand.y] : null));
    const which = pairUp(before, palms);
    return { seen: this.trackers.map((t, k) => t.read(which[k] >= 0 ? found[which[k]] : null, time, wide, high)), usedSight: true };
  }

  /** Near the end of the first screen's film the glass runs back into a ball, so that the film can begin again. */
  private meltBack(now: number, dt: number) {
    const left = FILMS.demo.length - (now - this.film!.at);
    if (left > MELT) return;
    const { lump, fresh } = this;
    const k = Math.min(1, dt * 3);
    for (let i = 0; i < lump.n; i++) {
      lump.x[i] += (fresh[i * 5] / FINE - lump.x[i]) * k;
      lump.y[i] += (fresh[i * 5 + 1] / FINE - lump.y[i]) * k;
      lump.z[i] += (fresh[i * 5 + 2] / FINE - lump.z[i]) * k;
    }
    this.dirty = true;
  }

  private hear(id: number, tick: number, heard: number, grains: Uint8Array, hands: Uint8Array) {
    this.shapedWith = heard;
    if (id !== this.lumpId) return;
    if (grains.byteLength === GRAINS * 8 && (tick > this.judged.tick || this.mustAdopt || tick < this.judged.tick - 1000)) {
      readGrains(grains, this.judged);
      this.judged.tick = tick;
      this.judged.has = true;
      if (this.mustAdopt && !this.isDemo) this.adopt();
    }
    const view = new DataView(hands.buffer, hands.byteOffset, hands.byteLength);
    const others: Play['others'] = [];
    for (let at = 0; at + 1 + 2 * POSE_BYTES <= hands.byteLength; at += 1 + 2 * POSE_BYTES) {
      const other = { seat: view.getUint8(at), hands: [] as (number[][] | null)[], holds: [] as boolean[] };
      for (let h = 0; h < 2; h++) {
        const from = at + 1 + h * POSE_BYTES;
        const state = view.getUint8(from);
        other.holds.push(state === 2);
        other.hands.push(state === 0 ? null : Array.from({ length: 21 }, (_, p) => [0, 1, 2].map((a) => view.getInt16(from + 1 + (p * 3 + a) * 2, true) / FINE)));
      }
      others.push(other);
    }
    this.others = others;
  }

  /** Takes the lump as the server has it, whole. */
  private adopt() {
    const { judged } = this;
    const numbers: number[] = [];
    for (let i = 0; i < GRAINS; i++) numbers.push(judged.x[i] * FINE, judged.y[i] * FINE, judged.z[i] * FINE, judged.heat[i] * 255, 0);
    unpack(this.lump, numbers);
    this.memories.forEach((m, slot) => Object.assign(m, newHandMemory(slot)));
    this.mustAdopt = false;
    this.lastPieces = this.lump.pieces;
    this.dirty = true;
  }

  /**
   * Brings this copy of the glass to where the server has it. What this person's own hands have just moved is left alone, because the
   * server is only now hearing of it. What others are shaping is followed closely.
   */
  private follow(dt: number, isShaping: boolean) {
    const { lump, judged } = this;
    if (!judged.has || this.mustAdopt) return;
    // A server that has not yet shaped with everything this page sent shows glass from before. Following it would undo the person's work
    // before their eyes, so only what others are shaping is followed until it has caught up
    const isBehind = this.shapedWith < this.sent;
    const calm = isBehind ? 0 : Math.min(1, dt * (isShaping || lump.held > 0 ? 2 : 10));
    const close = Math.min(1, dt * 14);
    let moved = 0;
    for (let i = 0; i < lump.n; i++) {
      if (lump.touched[i] > 0 && lump.tick - lump.touched[i] < 40) continue;
      const k = judged.heat[i] > 0.6 && !(isBehind && lump.touched[i] > 0) ? close : calm;
      if (k === 0) continue;
      const dx = (judged.x[i] - lump.x[i]) * k;
      const dy = (judged.y[i] - lump.y[i]) * k;
      const dz = (judged.z[i] - lump.z[i]) * k;
      lump.x[i] += dx;
      lump.y[i] += dy;
      lump.z[i] += dz;
      moved = Math.max(moved, Math.abs(dx) + Math.abs(dy) + Math.abs(dz));
      if (judged.heat[i] > lump.heat[i]) lump.heat[i] = judged.heat[i];
    }
    if (moved > 2e-4) this.dirty = true;
  }

  /** Tells the server what the hands did, thirty times a second while they do anything. */
  private tell(now: number, tools: Tool[], drawn: { points: number[][] | null; isHolding: boolean }[]) {
    this.out.push(...tools);
    if (now - this.sentAt < SEND_EVERY) return;
    // The two hands that others see: the camera's, or else the mouse's and the fingers'
    const shown = drawn[0].points || drawn[1].points ? [drawn[0], drawn[1]] : [drawn[2], drawn[3]];
    const hasHands = shown.some((d) => d.points);
    if (this.out.length === 0 && !hasHands && !this.sentHands) return;
    const numbers = packTools(this.out.splice(0, 32));
    const toolBytes = new Uint8Array(numbers.length * 2);
    const toolView = new DataView(toolBytes.buffer);
    numbers.forEach((n, i) => toolView.setInt16(i * 2, Math.max(-32768, Math.min(32767, n)), true));
    const poseBytes = new Uint8Array(2 * POSE_BYTES);
    const poseView = new DataView(poseBytes.buffer);
    shown.forEach((d, h) => {
      if (!d.points) return;
      poseView.setUint8(h * POSE_BYTES, d.isHolding ? 2 : 1);
      d.points.forEach((p, k) => p.forEach((v, a) => poseView.setInt16(h * POSE_BYTES + 1 + (k * 3 + a) * 2, Math.max(-32768, Math.min(32767, Math.round(v * FINE))), true)));
    });
    this.sent++;
    this.messaging.send(HandsInputMessage, { No: this.sent, Tools: toolBytes, Pose: poseBytes });
    this.sentAt = now;
    this.sentHands = hasHands;
  }
}
