import { appMessaging } from '@ikonai/sdk';
import { RaceGhostMessage } from '../../generated/protocol/race-ghost';
import { RaceInputMessage } from '../../generated/protocol/race-input';
import { RaceStateMessage } from '../../generated/protocol/race-state';
import { Controls } from './hands';
import { GO, Run, type Hands } from './run';
import { ChaseLens, TvLens } from './scene/lens';
import type { Stage, View } from './scene/stage';
import { Sounds } from './sounds';
import type { SeatInfo, Track } from './track';

/** Two bytes for each step of the last ones. */
const REPEATS = 14;
/** Bytes of one mark of a ghost's path, and how many there are in a second. Marks.cs writes them. */
const MARK = 18;
const MARKS_PER_SECOND = 10;

export type Screen = 'own' | 'stage' | 'wheel';

/** One picture on the page, for the words on top of it. */
export interface TileHud {
  /** The car it follows, or -1 for the television cameras. */
  seat: number;
  x: number;
  y: number;
  w: number;
  h: number;
  place: number;
  lap: number;
  boost: number;
  draft: number;
  kmh: number;
  isBoosting: boolean;
  isDone: boolean;
}

export interface Hud {
  tiles: TileHud[];
  /** Seconds since the start, below 0 before it. */
  time: number;
  order: number[];
  /** Where the cars are on the map: x and z for each seat. */
  dots: number[];
  /** Seconds to the ghost: above 0 it is ahead. Null without one. */
  ghost: number | null;
  isUsed: boolean;
}

/** How the screen is shared by a number of people. Each row holds as many as it says. */
export function tilesFor(count: number, isTall: boolean): { x: number; y: number; w: number; h: number }[] {
  if (count <= 1) return [{ x: 0, y: 0, w: 1, h: 1 }];
  const across = isTall ? (count > 3 ? 2 : 1) : count <= 4 ? 2 : count <= 6 ? 3 : 4;
  const down = Math.ceil(count / across);
  return Array.from({ length: across * down }, (_, i) => ({ x: (i % across) / across, y: Math.floor(i / across) / down, w: 1 / across, h: 1 / down }));
}

/** Runs the race on a page: hears the server, tells it what the driver does, and shows it all. */
export class Game {
  onHud: (hud: Hud) => void = () => undefined;
  readonly controls = new Controls();
  readonly sounds = new Sounds();
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly heard: { close(): void }[];
  private readonly tv: TvLens;
  private readonly lenses = new Map<number, ChaseLens>();
  private run: Run | null = null;
  private seats: SeatInfo[] = [];
  private phase = 'open';
  private raceNo = 0;
  private me = 0;
  private screen: Screen = 'own';
  private sentStep = 0;
  private toldHud = 0;
  private wasTime = -99;
  private wasLit = 0;
  private wasLap = 0;
  private wasDone = false;
  private path: DataView | null = null;
  private pathOf = '';
  private ghostTime = 0;
  private cheer = 0;
  /** The race worth watching: the car, whoever is closest to it, and until when. */
  private watched = { seat: 0, next: 1, until: 0 };

  constructor(client: Parameters<typeof appMessaging>[0], private readonly stage: Stage, private readonly isCalm: boolean) {
    this.tv = new TvLens(stage.scenery);
    this.messaging = appMessaging(client);
    this.heard = [
      this.messaging.on(RaceStateMessage, ({ Race, Step, Cars, Early }) => {
        if (Race !== this.raceNo || this.phase !== 'racing' || !this.run) return;
        const mine = this.mySeat;
        this.run.hear(Step, Cars, mine >= 0 ? (Early[mine] << 24) >> 24 : 0, performance.now() / 1000, mine >= 0);
      }),
      this.messaging.on(RaceGhostMessage, ({ Track: of, Color, Time, Path }) => {
        const bytes = Path.slice();
        this.path = new DataView(bytes.buffer);
        this.pathOf = of;
        this.ghostTime = Time;
        this.stage.paintGhost(Color);
      }),
    ];
  }

  get mySeat() {
    return this.seats.find((s) => s.client === this.me && s.driver === 'screen')?.number ?? -1;
  }

  open(track: Track, laps: number) {
    this.run = new Run(track, laps);
    this.stage.build(track, this.run.shape);
    this.tv.cut();
    this.lenses.clear();
    this.raceNo = 0;
  }

  set(seats: SeatInfo[], me: number, screen: Screen, phase: string, race: number, isMenuOpen: boolean) {
    this.seats = seats;
    this.me = me;
    this.screen = screen;
    this.stage.call(seats);
    this.controls.isOff = phase !== 'racing' || isMenuOpen;
    const { run } = this;
    if (!run) return;
    if (phase === 'racing' && race !== this.raceNo) {
      this.raceNo = race;
      run.begin(race);
      this.sentStep = 0;
      this.wasTime = -99;
      this.wasLap = 0;
      this.wasDone = false;
      this.lenses.forEach((lens) => lens.cut());
      this.tv.cut();
      this.controls.release();
    } else if (phase !== 'racing' && this.phase === 'racing') {
      if (phase === 'over') run.rollOut();
      else run.film();
      this.tv.cut();
    }
    this.phase = phase;
  }

  frame(now: number, dt: number) {
    const { run, stage } = this;
    if (!run) return;
    const isRacing = this.phase === 'racing';
    const mine = isRacing ? this.mySeat : -1;
    const own = mine >= 0 ? run.cars[mine] : null;
    const hands = own && !own.done ? this.controls.read(dt, Math.hypot(own.vx, own.vz)) : null;
    run.advance(now, dt, mine, hands);
    if (hands && isRacing) this.send(run, hands);

    const looks = run.looks();
    const order = run.order();
    const time = isRacing ? run.time : 1;
    const { cars } = run;
    const watched = this.watch(looks, order, now);

    // The seats are taken from the back of the grid, so the first to join has the first tile
    const driven = isRacing ? this.seats.filter((s) => (this.screen === 'stage' ? s.driver === 'wheel' : false) || s.number === mine).map((s) => s.number).reverse() : [];
    const places = tilesFor(driven.length, stage.canvas.clientWidth < stage.canvas.clientHeight);
    const views: View[] = places.map((place, i) => {
      const seat = driven[i] ?? -1;
      // Who is at the finish has nothing to steer, and sees the rest of the race
      if (seat < 0 || (cars[seat].done > 0 && time > cars[seat].done + 2.5)) return { ...place, lens: this.tv, seat: -1 };
      let lens = this.lenses.get(seat);
      if (!lens) this.lenses.set(seat, (lens = new ChaseLens(this.isCalm)));
      lens.follow(looks[seat], run.wayOf(seat), dt);
      return { ...place, lens, seat };
    });
    if (views.some((v) => v.lens === this.tv)) this.tv.follow(run.shape, looks, cars.map((c) => c.i), watched.seat, watched.next, now, dt);

    const ghost = this.haunt(run, mine, looks);
    const lit = isRacing && time < 0 ? Math.max(0, Math.min(5, Math.floor(run.step / (GO / 6)))) : 0;
    const isGo = isRacing && time >= 0 && time < 2.5;
    const isNearLine = Math.min(cars[order[0]].i, run.shape.n - cars[order[0]].i) * run.shape.gap < 160;
    this.cheer = isNearLine || isGo ? 1 : 0.15;
    stage.draw(dt, looks, views, lit, isGo, this.cheer);
    this.listen(looks, views, time, lit);
    this.mark(own, time);
    if (now - this.toldHud < 1 / 15) return;
    this.toldHud = now;
    this.onHud({
      tiles: views.map((v) => ({ seat: v.seat, x: v.x, y: v.y, w: v.w, h: v.h, ...this.numbers(run, v.seat, order) })),
      time,
      order,
      dots: cars.flatMap((c) => [c.x, c.z]),
      ghost,
      isUsed: this.controls.isUsed && !!own && !own.auto,
    });
  }

  close() {
    this.heard.forEach((one) => one.close());
    this.controls.close();
    this.sounds.close();
    this.stage.close();
  }

  private send(run: Run, hands: Hands) {
    if (run.step - this.sentStep < 2) return;
    this.sentStep = run.step;
    const bytes: number[] = [];
    for (let at = run.step - REPEATS + 1; at <= run.step; at++) {
      const did = run.done.get(at) ?? (bytes.length > 0 ? hands : null);
      if (did) bytes.push(did.hand & 255, did.flags);
    }
    this.messaging.send(RaceInputMessage, { Race: this.raceNo, Step: run.step, Inputs: Uint8Array.from(bytes) });
  }

  private numbers(run: Run, seat: number, order: number[]) {
    const car = run.cars[Math.max(0, seat)];
    return {
      place: order.indexOf(seat) + 1,
      lap: Math.max(1, Math.min(3, car.lap)),
      boost: car.boost,
      draft: car.draft,
      kmh: Math.round(Math.hypot(car.vx, car.vz) * 4.6),
      isBoosting: (car.flags & 16) !== 0,
      isDone: car.done > 0,
    };
  }

  /** Finds the closest fight, and stays with it for a while. */
  private watch(looks: { x: number; z: number }[], order: number[], now: number) {
    if (now < this.watched.until) return this.watched;
    let best = { seat: order[0], next: order[1], until: now + 5 };
    let closest = 1e9;
    for (let i = 0; i < order.length - 1; i++) {
      const [a, b] = [order[i], order[i + 1]];
      const isPerson = this.seats[a]?.driver !== 'computer' || this.seats[b]?.driver !== 'computer';
      // People and the front of the race are worth more than the rest
      const far = Math.hypot(looks[a].x - looks[b].x, looks[a].z - looks[b].z) + i * 5 - (isPerson ? 18 : 0) + (a === this.watched.seat ? 9 : 0);
      if (far < closest) {
        closest = far;
        best = { seat: a, next: b, until: now + 5 };
      }
    }
    this.watched = best;
    return best;
  }

  /** Shows the best lap beside the driver's own. Returns the seconds between them. */
  private haunt(run: Run, mine: number, looks: ReturnType<Run['looks']>): number | null {
    const car = mine >= 0 ? run.cars[mine] : null;
    const { path } = this;
    if (!car || !path || this.pathOf !== run.track.id || car.lap < 1 || car.done > 0 || !this.controls.isUsed) {
      this.stage.showGhost(null, undefined);
      return null;
    }
    const last = path.byteLength / MARK - 1;
    const time = run.time - car.since;
    const at = Math.max(0, time * MARKS_PER_SECOND);
    const i = Math.floor(at);
    if (i >= last) this.stage.showGhost(null, undefined);
    else {
      const part = at - i;
      const mix = (offset: number) => path.getFloat32(i * MARK + offset, true) * (1 - part) + path.getFloat32((i + 1) * MARK + offset, true) * part;
      this.stage.showGhost({ x: mix(0), y: mix(4), z: mix(8), heading: path.getFloat32(i * MARK + 12, true), steer: 0, slide: 0 }, looks[mine]);
    }
    // When the ghost was where the car is now
    let best = 1e9;
    let when = 0;
    for (let k = Math.max(0, i - 40); k <= Math.min(last, i + 40); k++) {
      const far = (path.getFloat32(k * MARK, true) - car.x) ** 2 + (path.getFloat32(k * MARK + 8, true) - car.z) ** 2;
      if (far < best) {
        best = far;
        when = k;
      }
    }
    return time - (when / last) * this.ghostTime;
  }

  private listen(looks: ReturnType<Run['looks']>, views: View[], time: number, lit: number) {
    const { camera } = views[0].lens;
    const e = camera.matrixWorld.elements;
    const followed = views.filter((v) => v.seat >= 0).map((v) => v.seat);
    const heard = looks
      .map((car, seat) => {
        const [dx, dy, dz] = [car.x - camera.position.x, car.y - camera.position.y, car.z - camera.position.z];
        const far = Math.hypot(dx, dy, dz);
        const isOwn = followed.includes(seat);
        // Several people share the loudspeakers of the big screen
        const near = isOwn ? 1 / Math.sqrt(followed.length) : 1 / (1 + (far / 14) ** 1.7);
        return { car, near, side: followed.length === 1 && far > 1 ? (dx * e[0] + dy * e[1] + dz * e[2]) / far : 0, isOwn };
      })
      .sort((a, b) => Number(b.isOwn) - Number(a.isOwn) || b.near - a.near);
    this.sounds.play(heard, this.cheer, this.phase === 'racing' ? 1 : 0.4);
    if (this.phase === 'racing') {
      const before = this.wasTime < 0 ? this.wasLit : 0;
      if (lit > before && time < 0) this.sounds.lamp(false);
      if (time >= 0 && time < 1 && this.wasTime < 0 && this.wasTime > -1) this.sounds.lamp(true);
    }
    this.wasLit = lit;
    this.wasTime = time;
  }

  private mark(own: { lap: number; done: number } | null, time: number) {
    if (!own || time < 0) return;
    if (own.done > 0 && !this.wasDone) {
      this.wasDone = true;
      this.sounds.finish();
    } else if (own.lap > this.wasLap && this.wasLap > 0 && !own.done) this.sounds.lap();
    this.wasLap = Math.max(this.wasLap, own.lap);
  }
}
