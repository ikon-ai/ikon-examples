import { FLUNG, move, RATE, type Body, type Hands } from './rules/move';
import { turnTo } from './kit';
import type { FighterState, Snapshot } from './snapshot';

/** Steps that a page may be ahead of the last word from the server. */
const FARTHEST = 60;
/** How many steps early the server likes to get the inputs. */
const MARGIN = 3;
/** Steps that the others are shown late, so that there is always a next place to go to. */
const LATE = 5;
/** Steps of the fight that are kept for the replay. */
const KEPT = 60 * 6;
/** Seconds in which a wrong guess is smoothed away. */
const SMOOTH = 0.1;

const NOTHING: Hands = { x: 0, z: 0, buttons: 0 };

/** The arena as it is drawn in one frame. */
export interface Scene {
  /** The step that the attacks are drawn at, with a part of a step. */
  step: number;
  now: Snapshot;
  bossX: number;
  bossZ: number;
  facing: number;
  fighters: FighterState[];
}

/**
 * The fight as this page shows it. The server's word is a moment old when it arrives, so this page's own fighter goes on from it
 * with the same rules up to the present. The attacks follow from their numbers, so they are drawn in the present as well.
 */
export class Fight {
  /** What this fighter did in each step, for the server and for going on again from an older moment. */
  readonly done = new Map<number, Hands>();
  private readonly heard: Snapshot[] = [];
  private own: Body | null = null;
  private before: Body | null = null;
  private ownStep = 0;
  private clock = 0;
  private lead = 5;
  /** Server time in steps, less this page's own. */
  private offset = 0;
  private hasClock = false;
  private isNews = false;
  private slip = { x: 0, y: 0, z: 0 };

  get latest(): Snapshot | null {
    return this.heard.at(-1) ?? null;
  }

  get step() {
    return this.ownStep;
  }

  /** now: this page's clock in seconds. */
  hear(snapshot: Snapshot, seat: number, now: number) {
    const last = this.latest;
    if (last && snapshot.step <= last.step) {
      // A server that has started again counts from the beginning
      if (last.step - snapshot.step < 300) return;
      this.heard.length = 0;
      this.hasClock = false;
      this.done.clear();
    }
    const offset = snapshot.step - now * RATE;
    // The message that took the shortest way tells the time best, and clocks drift apart slowly
    if (!this.hasClock || Math.abs(offset - this.offset) > 40) this.offset = offset;
    else this.offset += offset > this.offset ? (offset - this.offset) * 0.5 : (offset - this.offset) * 0.02;
    this.hasClock = true;
    const mine = snapshot.fighters.find((f) => f.seat === seat);
    if (mine && mine.early !== 0) this.lead = Math.max(2, Math.min(40, this.lead + (MARGIN - mine.early) * 0.06));
    this.heard.push(snapshot);
    while (this.heard[0].step < snapshot.step - KEPT) this.heard.shift();
    this.isNews = true;
  }

  /** Goes on to the present. seat: this page's fighter, or -1. */
  advance(now: number, dt: number, seat: number, hands: Hands) {
    const news = this.latest;
    if (!news) return;
    const wanted = now * RATE + this.offset + this.lead;
    // Never jumps: runs a little faster or slower until it is right
    this.clock = Math.abs(wanted - this.clock) > 30 ? wanted : this.clock + dt * RATE + (wanted - this.clock) * Math.min(1, dt * 4);
    const target = Math.min(Math.ceil(this.clock), news.step + FARTHEST);
    const mine = news.fighters.find((f) => f.seat === seat);
    if (!mine) {
      this.own = null;
      this.ownStep = target;
      return;
    }
    const world = { x: news.boss.x, z: news.boss.z, pillars: news.pillars };
    const go = (input: Hands) => {
      this.before = { ...this.own! };
      move(this.own!, input, world);
      this.ownStep++;
    };

    if (!this.own) {
      this.own = bodyOf(mine);
      this.before = this.own;
      this.ownStep = news.step;
    } else if (this.isNews) {
      const shown = { ...this.own };
      const until = this.ownStep;
      this.own = bodyOf(mine);
      this.ownStep = news.step;
      while (this.ownStep < Math.min(until, target)) go(this.done.get(this.ownStep + 1) ?? NOTHING);
      if (this.ownStep === until) {
        const [x, y, z] = [shown.x - this.own.x, shown.y - this.own.y, shown.z - this.own.z];
        // Whoever is struck flies at once
        const isFar = Math.hypot(this.slip.x + x, this.slip.z + z) > 5;
        this.slip = isFar ? { x: 0, y: 0, z: 0 } : { x: this.slip.x + x, y: this.slip.y + y, z: this.slip.z + z };
      }
    }
    this.isNews = false;
    while (this.ownStep < target) {
      this.done.set(this.ownStep + 1, hands);
      go(hands);
    }
    for (const key of this.done.keys()) {
      if (key > this.ownStep - 200) break;
      this.done.delete(key);
    }
    const keep = Math.exp(-dt / SMOOTH);
    this.slip.x *= keep;
    this.slip.y *= keep;
    this.slip.z *= keep;
  }

  /** The arena now: this page's fighter in the present, and the others a moment ago. */
  scene(seat: number): Scene | null {
    const now = this.latest;
    if (!now) return null;
    const scene = this.at(Math.min(now.step, this.clock - this.lead - LATE));
    scene.step = this.clock;
    scene.now = now;
    const mine = scene.fighters.findIndex((f) => f.seat === seat);
    const state = now.fighters.find((f) => f.seat === seat);
    if (mine >= 0 && state && this.own && this.before) {
      const part = Math.max(0, Math.min(1, 1 - (this.ownStep - this.clock)));
      const mix = (a: number, b: number) => a + (b - a) * part;
      const isThrowing = ((this.done.get(this.ownStep)?.buttons ?? 0) & 2) !== 0;
      scene.fighters[mine] = { ...state, ...this.own, isThrowing, x: mix(this.before.x, this.own.x) + this.slip.x, y: Math.max(0, mix(this.before.y, this.own.y) + this.slip.y), z: mix(this.before.z, this.own.z) + this.slip.z };
    }
    return scene;
  }

  /** The arena as it was at an earlier step. */
  at(step: number): Scene {
    const { heard } = this;
    let i = heard.length - 1;
    while (i > 0 && heard[i].step > step) i--;
    const a = heard[i];
    const b = heard[Math.min(heard.length - 1, i + 1)];
    const part = b.step > a.step ? Math.max(0, Math.min(1, (step - a.step) / (b.step - a.step))) : 0;
    const mix = (from: number, to: number) => from + (to - from) * part;
    const fighters = a.fighters.map((f) => {
      const next = b.fighters.find((o) => o.seat === f.seat);
      return next ? { ...f, x: mix(f.x, next.x), y: mix(f.y, next.y), z: mix(f.z, next.z), vx: mix(f.vx, next.vx), vz: mix(f.vz, next.vz), t: f.mode === next.mode ? mix(f.t, next.t) : f.t } : { ...f };
    });
    return { step, now: a, bossX: mix(a.boss.x, b.boss.x), bossZ: mix(a.boss.z, b.boss.z), facing: a.boss.facing + turnTo(a.boss.facing, b.boss.facing) * part, fighters };
  }

  /** The first step that a replay can show. */
  get oldest() {
    return this.heard[0]?.step ?? 0;
  }
}

const bodyOf = (f: FighterState): Body => ({ x: f.x, y: f.y, z: f.z, vx: f.vx, vy: f.vy, vz: f.vz, dx: f.dx, dz: f.dz, mode: f.mode, t: f.t, cool: f.cool });

export const isDown = (f: Body) => f.mode === FLUNG;
