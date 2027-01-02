import { GO, heightAt, hold, load, makeTrack, newRace, progress, RATE, sit, step, type Car, type Race, type RoadShape } from './rules/drive';
import type { CarLook } from './scene/cars';
import { turnTo } from './scene/lens';
import type { Track } from './track';

/** Steps that a page may be ahead of the last word from the server. */
const FARTHEST = 90;
/** How many steps early the server likes to get the inputs. */
const MARGIN = 4;
/** Seconds in which a wrong guess is smoothed away. */
const SMOOTH = 0.12;

/** What the driver at this page does. */
export interface Hands {
  hand: number;
  flags: number;
}

/**
 * The race as this page shows it. The server's word is a moment old when it arrives, so the page goes on from it with the
 * same rules up to the present, with what this driver has done since. Without a server it runs a race of computer drivers to watch.
 */
export class Run {
  readonly shape: RoadShape;
  /** The number of the server's race, or 0 for a race of computer drivers to watch. */
  no = 0;
  /** What this driver did in each step, for the server and for driving on again from an older moment. */
  readonly done = new Map<number, Hands>();
  private race: Race;
  private before: Car[] = [];
  private clock = 0;
  private lead = 5;
  /** Server time in steps, less this page's own. */
  private offset = 0;
  private hasClock = false;
  private news: { step: number; cars: Float32Array } | null = null;
  private slips = Array.from({ length: 8 }, () => ({ x: 0, y: 0, z: 0, h: 0 }));

  constructor(readonly track: Track, private readonly laps: number) {
    this.shape = makeTrack(track);
    this.race = newRace(this.shape, laps, 8);
    this.film();
  }

  get step() {
    return this.race.t;
  }

  get cars() {
    return this.race.cars;
  }

  /** Seconds since the start. */
  get time() {
    return (this.clock - GO) / RATE;
  }

  /** A race of computer drivers, some way into it. */
  film() {
    this.no = 0;
    this.race = newRace(this.shape, 999, 8);
    for (let i = 0; i < GO + RATE * 9; i++) step(this.race);
    this.clock = this.race.t;
    this.before = this.race.cars.map((c) => ({ ...c }));
  }

  /** The race is over, and the cars roll on without the server. */
  rollOut() {
    this.news = null;
    this.race.cars.forEach((_, seat) => sit(this.race, seat, true));
    this.no = 0;
  }

  begin(no: number) {
    if (this.no === no) return;
    this.no = no;
    this.race = newRace(this.shape, this.laps, 8);
    this.clock = 0;
    this.before = this.race.cars.map((c) => ({ ...c }));
    this.news = null;
    this.hasClock = false;
    this.done.clear();
    this.slips.forEach((s) => Object.assign(s, { x: 0, y: 0, z: 0, h: 0 }));
  }

  /** now: this page's clock in seconds. early: how many steps early the server got this driver's inputs. */
  hear(at: number, cars: Uint8Array, early: number, now: number, isDriving: boolean) {
    if (this.news && at < this.news.step) return;
    const offset = at - now * RATE;
    // The message that took the shortest way tells the time best, and clocks drift apart slowly
    if (!this.hasClock || Math.abs(offset - this.offset) > 40) this.offset = offset;
    else this.offset += offset > this.offset ? (offset - this.offset) * 0.5 : (offset - this.offset) * 0.02;
    this.hasClock = true;
    if (isDriving && early !== 0) this.lead = Math.max(2, Math.min(45, this.lead + (MARGIN - early) * 0.06));
    if (!isDriving) this.lead = 0;
    // A copy, because numbers must begin at a multiple of four
    this.news = { step: at, cars: new Float32Array(cars.slice().buffer) };
  }

  /** Goes on to the present. seat: this driver's car, or -1. */
  advance(now: number, dt: number, seat: number, hands: Hands | null) {
    const { race } = this;
    if (this.no === 0) {
      this.clock += dt * RATE;
      while (race.t < this.clock) this.go();
      return;
    }
    if (!this.hasClock) return;
    const wanted = now * RATE + this.offset + this.lead;
    // Never jumps: runs a little faster or slower until it is right
    this.clock = Math.abs(wanted - this.clock) > 30 ? wanted : this.clock + dt * RATE + (wanted - this.clock) * Math.min(1, dt * 4);
    let target = Math.ceil(this.clock);

    if (this.news) {
      target = Math.min(target, this.news.step + FARTHEST);
      const shown = race.cars.map((c) => ({ x: c.x, y: c.y, z: c.z, h: c.h }));
      const until = race.t;
      load(race, this.news.step, this.news.cars);
      this.news = null;
      while (race.t < Math.min(until, target)) this.go(seat, this.done.get(race.t + 1) ?? null);
      if (race.t === until) {
        race.cars.forEach((car, i) => {
          const slip = this.slips[i];
          const [x, y, z] = [shown[i].x - car.x, shown[i].y - car.y, shown[i].z - car.z];
          // Somebody who was put back on the road is there at once
          const isFar = Math.hypot(slip.x + x, slip.z + z) > 12;
          Object.assign(slip, isFar ? { x: 0, y: 0, z: 0, h: 0 } : { x: slip.x + x, y: slip.y + y, z: slip.z + z, h: slip.h + turnTo(car.h, shown[i].h) });
        });
      }
    }
    while (race.t < target) {
      if (hands && seat >= 0) this.done.set(race.t + 1, hands);
      this.go(seat, hands);
    }
    for (const key of this.done.keys()) {
      if (key > race.t - 200) break;
      this.done.delete(key);
    }
    const keep = Math.exp(-dt / SMOOTH);
    for (const slip of this.slips) {
      slip.x *= keep;
      slip.y *= keep;
      slip.z *= keep;
      slip.h *= keep;
    }
  }

  /** The cars as they are drawn now, between the last two steps. */
  looks(): CarLook[] {
    const part = Math.max(0, Math.min(1, 1 - (this.race.t - this.clock)));
    return this.race.cars.map((car, i) => {
      const from = this.before[i] ?? car;
      const slip = this.slips[i];
      const jump = Math.hypot(car.x - from.x, car.z - from.z) > 6;
      const mix = (a: number, b: number) => (jump ? b : a + (b - a) * part);
      const { shape } = this;
      const next = (car.i + 1) % shape.n;
      const slope = car.air ? car.vy / Math.max(20, Math.hypot(car.vx, car.vz)) : (shape.y[next] - shape.y[car.i]) / shape.gap;
      const along = Math.cos(car.h - shape.heading[car.i]);
      return {
        x: mix(from.x, car.x) + slip.x,
        y: mix(from.y, car.y) + slip.y,
        z: mix(from.z, car.z) + slip.z,
        heading: from.h + turnTo(from.h, car.h) * (jump ? 1 : part) + slip.h,
        nose: Math.atan(slope) * along,
        // The road's bank raises its right side, and the car leans the other way
        bank: car.air ? 0 : -Math.atan(heightAt(shape, car.i, car.part, car.d + 0.5) - heightAt(shape, car.i, car.part, car.d - 0.5)) * along,
        steer: car.steer,
        speed: Math.hypot(car.vx, car.vz),
        slide: car.slide,
        draft: car.draft,
        hurt: car.hurt,
        spin: car.spin,
        boost: car.boost,
        isBoosting: (car.flags & 16) !== 0,
        isBraking: (car.flags & 2) !== 0,
        isAir: car.air === 1,
      };
    });
  }

  /** The way a car really goes, which in a slide is not the way it points. */
  wayOf(seat: number) {
    const car = this.race.cars[seat];
    return Math.hypot(car.vx, car.vz) > 3 ? Math.atan2(car.vx, car.vz) : car.h;
  }

  /** The seats from the first to the last. */
  order(): number[] {
    const { cars } = this.race;
    return cars.map((_, i) => i).sort((a, b) => (cars[a].done || 1e9) - (cars[b].done || 1e9) || progress(this.shape, cars[b]) - progress(this.shape, cars[a]));
  }

  private go(seat = -1, hands: Hands | null = null) {
    this.before = this.race.cars.map((c) => ({ ...c }));
    if (hands && seat >= 0) {
      if (this.race.cars[seat].auto) sit(this.race, seat, false);
      hold(this.race, seat, hands.hand, hands.flags);
    }
    step(this.race);
  }
}

export { GO, RATE };
