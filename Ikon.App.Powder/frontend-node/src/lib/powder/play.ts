import { appMessaging } from '@ikonai/sdk';
import { SlopeGhostMessage } from '../../generated/protocol/slope-ghost';
import { SlopeInputMessage } from '../../generated/protocol/slope-input';
import { SlopeMarksMessage } from '../../generated/protocol/slope-marks';
import { SlopeStartMessage } from '../../generated/protocol/slope-start';
import type { Controls, Wish } from './controls';
import { momentAt, readPath, readRiders, type Mark } from './marks';
import type { Mountain } from './mountain';
import { JUMP, makeSlope, newRide, pilot, play, SPIN_LEFT, SPIN_RIGHT, TICK, type Ride, type Slope } from './rules/slope';
import type { Moment } from './scene/rider';
import { Stage } from './scene/stage';
import type { Sounds } from './sounds';

/** A rider as the server tells of them. */
export interface RiderInfo {
  client: number;
  name: string;
  color: number;
  stage: 'watching' | 'ready' | 'riding';
  ride: number;
  last: { time: number; gates: number; halfTurns: number; longestAir: number } | null;
}

/** What the page shows over the picture, about ten times a second. */
export interface Hud {
  phase: 'show' | 'count' | 'ride' | 'over';
  /** Seconds to the start. */
  countdown: number;
  time: number;
  kmh: number;
  gates: number;
  gatesSeen: number;
  /** The place among the people riding now, or 0 when nobody else is. */
  place: number;
  riding: number;
  /** The last thing worth a word, and a number that tells two of the same apart. */
  cheer: string;
  cheerNo: number;
}

export interface Photo {
  image: Blob;
  air: number;
}

type Messaging = ReturnType<typeof appMessaging>;

const SEND_EVERY = 0.1;
/** Others are drawn this many steps late, so that there is always a next place to move to. */
const LATE = 15;
const BIG_AIR = 0.95;
const ARMS_OUT = 8;
const ME = 'me';
const SHOWN = 'pilot';

export class Play {
  onHud: ((hud: Hud) => void) | null = null;
  onPhoto: ((photo: Photo) => void) | null = null;
  sounds: Sounds | null = null;

  private readonly messaging: Messaging;
  private readonly heard: ReturnType<Messaging['on']>[] = [];
  private mountain: Mountain | null = null;
  private slope: Slope | null = null;
  private riders: RiderInfo[] = [];
  private me = 0;

  private phase: Hud['phase'] = 'show';
  private ride: Ride | null = null;
  private before: Moment | null = null;
  private wish: Wish = { lean: 0, crouch: 0, jump: false, spin: 0, arms: null };
  private startsAt = 0;
  private rideNo = 0;
  private counted = 99;
  private sent = 0;
  private unsent: number[] = [];
  private sentAt = 0;
  private hudAt = 0;
  private cheer = '';
  private cheerNo = 0;
  private streak = 0;
  private bestAir = 0;
  private wantsPhoto = false;
  private overAt = 0;

  private ghosts: { name: string; color: number; isMine: boolean; path: Mark[] }[] = [];
  /** The ghosts as the server sent them last. A ride keeps the ones it began with, or a figure would jump to another rider's path. */
  private heardGhosts: Play['ghosts'] = [];
  private readonly others = new Map<number, { marks: Mark[]; at: number; heard: number }>();
  private slowFrames = 0;
  private frames = 0;

  constructor(client: Parameters<typeof appMessaging>[0], private readonly stage: Stage, private readonly controls: Controls) {
    this.messaging = appMessaging(client);
    this.heard.push(
      this.messaging.on(SlopeStartMessage, ({ Ride, InMs }) => this.begin(Ride, InMs)),
      this.messaging.on(SlopeMarksMessage, ({ Riders }) => this.hearOthers(Riders)),
      this.messaging.on(SlopeGhostMessage, (g) => {
        if (g.Index === 0) this.heardGhosts = [];
        if (g.Mountain === this.mountain?.id) this.heardGhosts.push({ name: g.IsMine ? 'Your best' : g.Name, color: g.Color, isMine: g.IsMine, path: readPath(g.Path) });
      }),
    );
  }

  open(mountain: Mountain) {
    if (this.mountain?.id !== mountain.id) this.ghosts = this.heardGhosts = [];
    this.mountain = mountain;
    this.slope = makeSlope(mountain);
    this.stage.build(this.slope, mountain);
    this.others.clear();
    this.show();
  }

  setPeople(me: number, riders: RiderInfo[]) {
    this.me = me;
    this.riders = riders;
    const mine = riders.find((r) => r.client === me);
    // The server stopped the ride, for example after the page was asleep for long
    if (mine?.stage === 'watching' && (this.phase === 'ride' || this.phase === 'count') && mine.ride >= this.rideNo && !this.ride?.done) this.show();
  }

  /** Back to the film of somebody riding. */
  show() {
    this.phase = 'show';
    this.controls.isOn = false;
    this.stage.leave(ME);
    this.clearGhosts();
    this.startPilot();
    this.tell();
  }

  frame(now: number, dt: number) {
    const { slope, stage } = this;
    if (!slope) return;
    let slow = 1;
    let followed = ME;
    if (this.phase === 'show') {
      followed = this.watch(now);
    } else {
      slow = this.rideOn(now, dt);
    }
    this.moveOthers(now, dt);
    stage.draw(dt, dt * slow, this.phase === 'show' ? 'show' : this.phase === 'over' ? 'finish' : 'ride', followed);
    if (this.wantsPhoto) this.takePhoto();
    if (now - this.hudAt > 0.1) this.tell(now);
    this.watchSpeed(dt);
  }

  close() {
    this.heard.forEach((h) => h.close());
    this.stage.close();
  }

  private begin(ride: number, inMs: number) {
    const { slope, stage } = this;
    if (!slope) return;
    const isMoved = this.phase === 'count' && this.rideNo === ride;
    this.startsAt = performance.now() / 1000 + inMs / 1000;
    if (isMoved) return;
    this.rideNo = ride;
    this.phase = 'count';
    this.counted = 99;
    this.ride = newRide(slope);
    this.before = null;
    this.sent = 0;
    this.unsent = [];
    this.streak = 0;
    this.bestAir = 0;
    this.cheer = '';
    this.controls.isOn = true;
    const mine = this.riders.find((r) => r.client === this.me);
    stage.leave(SHOWN);
    stage.arrive(ME, mine?.color ?? 0, false, '', this.momentOf(this.ride));
    this.clearGhosts();
    this.ghosts = [...this.heardGhosts];
    this.ghosts.forEach((g, i) => stage.arrive(`ghost-${i}`, g.color, true, g.name, g.path[0]));
    stage.lightGate(0);
    stage.cut();
    this.tell();
  }

  private rideOn(now: number, dt: number): number {
    const ride = this.ride!;
    const slope = this.slope!;
    const late = now - this.startsAt;
    this.wish = this.phase === 'over' ? { ...this.wish, lean: 0, crouch: 0, spin: 0, jump: false } : this.controls.read(dt);
    const steps = late < 0 ? 0 : Math.floor(late / TICK);

    if (this.phase === 'count') {
      const left = Math.ceil(-late);
      if (left !== this.counted && left <= 3) {
        this.counted = left;
        this.sounds?.count(left <= 0);
      }
      // A jump pressed before the start is not kept
      if (late >= 0) this.phase = 'ride';
    }

    while (ride.t < steps) {
      this.before = this.momentOf(ride);
      this.oneStep(slope, ride);
    }
    this.moveGhosts(late / TICK);

    const isDue = now - this.sentAt > SEND_EVERY || ride.done;
    if (this.unsent.length > 0 && isDue) this.send(now);

    if (this.phase === 'over' && now - this.overAt > 1) this.controls.isOn = false;
    const moment = this.momentOf(ride);
    this.stage.move(ME, this.before ? between(this.before, moment, late / TICK - steps) : moment);
    this.sounds?.ride(ride.v, Math.abs(ride.edge), ride.air, ride.slow, ride.fallen > 0, late < 0 ? 0.3 : 1);
    return ride.slow;
  }

  private oneStep(slope: Slope, ride: Ride) {
    const { wish } = this;
    const lean = Math.round(wish.lean * 100);
    const crouch = Math.round(wish.crouch * 100);
    const flags = (wish.jump ? JUMP : 0) | (wish.spin > 0 ? SPIN_RIGHT : wish.spin < 0 ? SPIN_LEFT : 0) | (wish.arms?.isOut ? ARMS_OUT : 0);
    wish.jump = false;
    if (!ride.done) {
      const arms = this.armsOf(ride);
      this.unsent.push(lean & 255, crouch, flags, Math.round(arms.left * 250), Math.round(arms.right * 250));
    }
    const wasSpun = ride.spun;
    play(slope, ride, lean, crouch, flags);
    for (const event of ride.events) this.happen(event, ride, wasSpun);
    if (ride.air && ride.flight > BIG_AIR && ride.flight > this.bestAir && ride.flown > ride.flight * 0.52) {
      this.bestAir = ride.flight;
      this.wantsPhoto = true;
    }
  }

  private happen(event: Ride['events'][number], ride: Ride, spun: number) {
    const { sounds, stage } = this;
    const moment = this.momentOf(ride);
    switch (event) {
      case 'gate':
        stage.lightGate(ride.gate);
        sounds?.gate(this.streak++);
        break;
      case 'miss':
        this.streak = 0;
        stage.lightGate(ride.gate);
        sounds?.miss();
        break;
      case 'jump':
        sounds?.jump();
        break;
      case 'land': {
        const turns = Math.round(Math.abs(spun) / Math.PI) * 180;
        this.say(turns > 0 ? `${turns}°` : `${ride.flown.toFixed(1)} s of air`);
        sounds?.land(Math.min(1, ride.flown / 1.8));
        stage.burst(moment, Math.min(1.6, 0.7 + ride.flown * 0.5));
        break;
      }
      case 'touch':
        sounds?.land(0.15);
        stage.burst(moment, 0.4);
        break;
      case 'fall':
      case 'tree':
        this.streak = 0;
        sounds?.land(1);
        stage.burst(moment, 1.5);
        break;
      case 'finish':
        this.phase = 'over';
        this.overAt = performance.now() / 1000;
        sounds?.finish();
        stage.burst(moment, 1.2);
        break;
    }
  }

  private send(now: number) {
    this.messaging.send(SlopeInputMessage, { Ride: this.rideNo, At: this.sent, Inputs: Uint8Array.from(this.unsent) });
    this.sent += this.unsent.length / 5;
    this.unsent = [];
    this.sentAt = now;
  }

  /** Follows a friend who is riding, or else the app's own pilot. */
  private watch(now: number): string {
    const friend = [...this.others.entries()].find(([client, o]) => this.stage.has(`rider-${client}`) && now - o.heard < 1);
    if (friend) return `rider-${friend[0]}`;
    if (!this.stage.has(SHOWN)) this.startPilot();
    const ride = this.ride!;
    const slope = this.slope!;
    const steps = Math.floor((now - this.startsAt) / TICK);
    // After a sleep the film goes on from where it was
    if (steps - ride.t > 30) this.startsAt = now - ride.t * TICK;
    else {
      while (ride.t < steps) {
        this.before = this.momentOf(ride);
        const p = pilot(slope, ride, 5.5);
        play(slope, ride, Math.round(p.lean * 100), Math.round(p.crouch * 100), (p.jump ? JUMP : 0) | (p.spin > 0 ? SPIN_RIGHT : 0));
        const event = ride.events.find((e) => e === 'land' || e === 'touch' || e === 'fall' || e === 'tree');
        if (event) this.stage.burst(this.momentOf(ride), event === 'touch' ? 0.4 : 1);
      }
    }
    if (ride.done && ride.v < 0.5) this.startPilot();
    const moment = this.momentOf(this.ride!);
    this.stage.move(SHOWN, this.before ? between(this.before, moment, (now - this.startsAt) / TICK - steps) : moment);
    this.sounds?.ride(ride.v, Math.abs(ride.edge), ride.air, ride.slow, false, 0.35);
    return SHOWN;
  }

  private startPilot() {
    if (!this.slope) return;
    this.ride = newRide(this.slope);
    // The film opens where there is already speed
    while (this.ride.t < 420) {
      const p = pilot(this.slope, this.ride, 5.5);
      play(this.slope, this.ride, Math.round(p.lean * 100), Math.round(p.crouch * 100), p.jump ? JUMP : 0);
    }
    this.before = null;
    this.startsAt = performance.now() / 1000 - this.ride.t * TICK;
    this.stage.arrive(SHOWN, 0, false, '', this.momentOf(this.ride));
    this.stage.cut();
  }

  private hearOthers(bytes: Uint8Array) {
    const now = performance.now() / 1000;
    for (const { client, mark } of readRiders(bytes)) {
      if (client === this.me) continue;
      const known = this.others.get(client);
      const last = known?.marks.at(-1);
      if (!known || !last || mark.steps < last.steps - 120) {
        this.others.set(client, { marks: [mark], at: mark.steps - LATE, heard: now });
        const info = this.riders.find((r) => r.client === client);
        if (this.phase === 'show') this.stage.leave(SHOWN);
        this.stage.arrive(`rider-${client}`, info?.color ?? 0, false, info?.name ?? '', mark);
        this.stage.cut();
      } else if (mark.steps > last.steps) {
        known.marks.push(mark);
        if (known.marks.length > 40) known.marks.shift();
        known.heard = now;
      }
    }
  }

  private moveOthers(now: number, dt: number) {
    for (const [client, other] of this.others) {
      if (now - other.heard > 4) {
        this.others.delete(client);
        this.stage.leave(`rider-${client}`);
        continue;
      }
      const goal = other.marks.at(-1)!.steps - LATE + (now - other.heard) * 60;
      other.at += dt * 60;
      other.at += (goal - other.at) * Math.min(1, dt * (Math.abs(goal - other.at) > 60 ? 60 : 2));
      this.stage.move(`rider-${client}`, momentAt(other.marks, other.at));
    }
  }

  private moveGhosts(steps: number) {
    this.ghosts.forEach((g, i) => {
      const key = `ghost-${i}`;
      if (!this.stage.has(key) || g.path.length === 0) return;
      if (steps > g.path.at(-1)!.steps + 40) this.stage.leave(key);
      else this.stage.move(key, momentAt(g.path, Math.max(0, steps)));
    });
  }

  private clearGhosts() {
    for (let i = 0; i < 12; i++) this.stage.leave(`ghost-${i}`);
  }

  private armsOf(ride: Ride) {
    const { arms } = this.wish;
    if (arms && this.phase !== 'show') return arms;
    if (ride.air) return Math.abs(ride.spinning) > 1 ? { left: 0.34, right: 0.3 } : { left: 0.56, right: 0.52 };
    const lean = ride.edge * 0.09;
    return { left: 0.3 + lean, right: 0.32 - lean };
  }

  private momentOf(ride: Ride): Moment {
    const arms = this.armsOf(ride);
    return { x: ride.x, y: ride.y, s: ride.s, heading: ride.heading, edge: ride.edge, crouch: ride.crouch, spun: ride.spun, v: ride.v, armLeft: arms.left, armRight: arms.right, air: ride.air, isBig: ride.air && ride.flight > BIG_AIR, fallen: ride.fallen > 0 };
  }

  private takePhoto() {
    this.wantsPhoto = false;
    const air = this.bestAir;
    // Straight after drawing the canvas still holds the picture
    this.stage.canvas.toBlob((image) => image && this.onPhoto?.({ image, air }), 'image/jpeg', 0.92);
  }

  private say(words: string) {
    this.cheer = words;
    this.cheerNo++;
  }

  private tell(now = performance.now() / 1000) {
    this.hudAt = now;
    const { ride } = this;
    const near = [...this.others.values()].filter((o) => now - o.heard < 1);
    this.onHud?.({
      phase: this.phase,
      countdown: Math.max(0, this.startsAt - now),
      time: ride ? (ride.done ? ride.time : ride.t * TICK) : 0,
      kmh: ride ? Math.round(ride.v * 3.6) : 0,
      gates: ride?.gates ?? 0,
      gatesSeen: ride?.gate ?? 0,
      place: near.length > 0 && ride ? 1 + near.filter((o) => o.marks.at(-1)!.s > ride.s).length : 0,
      riding: near.length + 1,
      cheer: this.cheer,
      cheerNo: this.cheerNo,
    });
  }

  // Draws fewer pixels on a machine that stays under about 45 frames a second
  private watchSpeed(dt: number) {
    this.frames++;
    if (dt > 0.022 && dt < 0.2) this.slowFrames++;
    if (this.frames < 90) return;
    if (this.slowFrames > 45) this.stage.ease(this.stage.canvas.clientWidth, this.stage.canvas.clientHeight);
    this.frames = this.slowFrames = 0;
  }
}

/** The screen draws between two steps, so that the picture moves evenly at any frame rate. */
function between(a: Moment, b: Moment, t: number): Moment {
  const mix = (from: number, to: number) => from + (to - from) * t;
  return { ...b, x: mix(a.x, b.x), y: mix(a.y, b.y), s: mix(a.s, b.s), heading: mix(a.heading, b.heading), edge: mix(a.edge, b.edge), spun: a.air && !b.air ? b.spun : mix(a.spun, b.spun) };
}
