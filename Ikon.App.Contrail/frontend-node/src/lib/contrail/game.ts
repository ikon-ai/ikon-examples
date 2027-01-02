import * as THREE from 'three';
import type { Cockpit } from '../../generated/protocol/cockpit';
import type { SkyTrail } from '../../generated/protocol/sky-trail';
import type { SkyWorld } from '../../generated/protocol/sky-world';
import { Flight, type Start } from './flight';
import { Hands } from './hands';
import { GROUND, HELD, Link, REFUSED, SEA, TRAIL, WAVE, type Pose } from './link';
import { clamp, FLIGHT, mix, RAD, smooth, turn } from './look';
import { Sounds } from './sounds';
import type { Stage } from './scene/stage';
import type { World } from './world';

export interface Person {
  id: number;
  name: string;
  color: number;
  isComputer: boolean;
  /** Shown without a name and a trail, because the viewer has hidden this pilot. */
  isHidden: boolean;
}

/** A name over an aeroplane, in pixels from the top left corner. */
export interface Label {
  id: number;
  name: string;
  x: number;
  y: number;
  far: number;
  isComputer: boolean;
}

export interface Hud {
  speed: number;
  height: number;
  heading: number;
  throttle: number;
  fuel: number;
  isOnGround: boolean;
  isTrailOn: boolean;
  target: { name: string; turn: number; far: number } | null;
  labels: Label[];
  held: Hands['held'];
  hasFlown: boolean;
}

const SEND_EVERY = 1 / 15;
const LABELS = 8;

/** One flight: reads the pilot's controls, moves the aeroplane, tells the server where it is, and draws the sky with everybody in it. */
export class Game {
  readonly hands: Hands;
  readonly sounds = new Sounds();
  onHud: (hud: Hud) => void = () => undefined;
  /** Somebody's name, aeroplane or trail was pressed. */
  onPick: (pilot: number) => void = () => undefined;
  private readonly flight: Flight;
  private readonly link: Link;
  private people = new Map<number, Person>();
  private me = 0;
  private cockpit: Cockpit | null = null;
  private weather: SkyWorld | null = null;
  private wind = { x: 0, z: 0 };
  private hour = 6;
  private hourAt = -1;
  private sendIn = 0;
  private drift = new THREE.Vector2();
  private readonly look = new THREE.Vector3();
  private readonly lens = new THREE.Vector3();
  private lean = 0;
  private isFresh = true;
  private shake = 0;
  private isOnAir = false;
  private isShared = true;
  private labels: Label[] = [];
  /** Those whose trail is not shown. */
  private readonly wiped = new Set<number>();

  constructor(client: ConstructorParameters<typeof Link>[0], private readonly stage: Stage, private readonly world: World, private readonly sky: HTMLElement, private readonly isCalm: boolean) {
    this.hands = new Hands(sky, (x, y) => this.press(x, y));
    this.flight = new Flight(world, this.hands, (bump, hard) => {
      this.sounds.bump(bump, hard);
      this.shake = Math.max(this.shake, hard * (bump === 'touch' ? 0.25 : 0.9));
    });
    this.link = new Link(client, {
      onCockpit: (c) => {
        this.cockpit = c;
        this.flight.isOutOfFuel = c.Fuel <= 0;
        this.hour = c.Hour;
        this.hourAt = performance.now();
      },
      onWorld: (w) => this.hearWorld(w),
      onTrail: (t) => this.hearTrail(t),
    });
    stage.light.set(6);
  }

  set(me: number, start: Start, people: Person[], isShared: boolean, isMenuOpen: boolean, isSoundOn: boolean, isOnAir: boolean) {
    this.me = me;
    this.people = new Map(people.map((p) => [p.id, p]));
    this.isShared = isShared;
    this.hands.isBusy = isMenuOpen;
    this.sounds.isOn = isSoundOn;
    if (isOnAir !== this.isOnAir) this.sounds.click();
    this.isOnAir = isOnAir;
    if (start.number !== this.flight.number) {
      this.flight.start(start);
      this.stage.trails.lift(me);
      this.isFresh = true;
    }
  }

  close() {
    this.link.close();
    this.hands.close();
    this.sounds.close();
    this.stage.close();
  }

  frame(now: number, dt: number) {
    const { flight, hands, stage } = this;
    if (flight.number < 0) return;
    hands.frame(dt);
    // Small steps, so that a slow machine flies the same
    const steps = Math.ceil(dt / 0.02);
    for (let i = 0; i < steps; i++) flight.move(dt / steps, this.wind);
    this.tell(dt);

    if (this.hourAt >= 0) stage.light.set(this.hour + (performance.now() - this.hourAt) / 60000);
    const isWaving = performance.now() < hands.waveUntil;
    const own: Pose = { ...flight.place, x: flight.place.x, y: flight.place.y, z: flight.place.z, turned: flight.turned, speed: flight.speed, throttle: flight.throttle, flags: isWaving ? WAVE : 0 };
    stage.planes.show(this.me, own, this.colorOf(this.me), now, dt);
    const isDrawing = this.isDrawing;
    this.trail(this.me, own, now, isDrawing);

    const others: [number, Pose][] = [];
    for (const id of this.link.pilots) {
      if (id === this.me) continue;
      const pose = this.link.poseOf(id);
      if (!pose) continue;
      others.push([id, pose]);
      stage.planes.show(id, pose, this.colorOf(id), now, dt);
      this.trailOf(id, pose, now);
    }
    const here = new Set([this.me, ...others.map(([id]) => id)]);
    stage.planes.keep((id) => here.has(id));
    stage.trails.leave((id) => here.has(id), this.isShared);

    this.moveCamera(now, dt);
    this.moveClouds(dt);
    stage.life.move(now, dt, stage.camera.position, flight.isInSea ? flight.place : null);
    const low = 1 - smooth(10, 160, flight.above);
    const fast = this.isCalm || flight.isOnGround ? 0 : smooth(44, 84, flight.speed) * (0.35 + 0.65 * low);
    stage.draw(now, dt, fast, this.lean * RAD);
    this.sounds.play(flight.throttle, flight.speed, flight.climb, low, this.isOnAir);
    this.onHud(this.hud(others));
  }

  private colorOf(id: number) {
    return this.people.get(id)?.color ?? 0;
  }

  private trail(id: number, pose: Pose, now: number, isOn: boolean) {
    const tail = new THREE.Vector3(0, FLIGHT.legs, 3.4).applyQuaternion(pose.turned);
    this.stage.trails.draw(id, pose.x + tail.x, pose.y + tail.y, pose.z + tail.z, now, isOn, this.colorOf(id));
  }

  /** The trail of somebody else, unless it is hidden. */
  private trailOf(id: number, pose: Pose, now: number) {
    const isHidden = (pose.flags & REFUSED) !== 0 || this.people.get(id)?.isHidden === true;
    if (isHidden && !this.wiped.has(id)) {
      this.wiped.add(id);
      this.stage.trails.wipe(id);
    } else if (!isHidden) this.wiped.delete(id);
    this.trail(id, pose, now, !isHidden && (pose.flags & (TRAIL | HELD)) === TRAIL && (pose.flags & (GROUND | SEA)) === 0);
  }

  private press(x: number, y: number) {
    const box = this.sky.getBoundingClientRect();
    [x, y] = [x - box.left, y - box.top];
    // The aeroplane is just below its name
    const label = this.labels.find((l) => Math.abs(l.x - x) < 60 && y > l.y - 36 && y < l.y + 44);
    const pilot = label?.id ?? this.stage.trails.at(this.stage.camera, x, y, box.width, box.height, performance.now() / 1000);
    if (pilot !== null && pilot !== this.me && this.people.get(pilot)?.isComputer === false) this.onPick(pilot);
  }

  private tell(dt: number) {
    this.sendIn -= dt;
    if (this.sendIn > 0) return;
    this.sendIn = Math.max(0, this.sendIn + SEND_EVERY);
    const f = this.flight;
    this.link.send({
      Placing: f.number,
      X: f.place.x,
      Y: f.place.y,
      Z: f.place.z,
      Yaw: f.yaw,
      Pitch: f.pitch,
      Roll: f.roll,
      Speed: f.speed,
      Climb: f.climb,
      Throttle: f.throttle,
      Flags: (f.isOnGround ? GROUND : 0) | (this.isDrawing ? TRAIL : 0) | (performance.now() < this.hands.waveUntil ? WAVE : 0) | (f.isInSea ? SEA : 0),
    });
  }

  private hearWorld(w: SkyWorld) {
    if (!this.weather || Math.hypot(this.drift.x - w.DriftX, this.drift.y - w.DriftZ) > 400) this.drift.set(w.DriftX, w.DriftZ);
    this.weather = w;
    this.wind = { x: -Math.sin(w.WindFrom * RAD) * w.WindSpeed, z: Math.cos(w.WindFrom * RAD) * w.WindSpeed };
    this.stage.setWeather(w);
    this.stage.life.hear(w, performance.now() / 1000);
  }

  private hearTrail(t: SkyTrail) {
    const { trails } = this.stage;
    if (t.IsFirst) trails.clear();
    if (!t.IsDrawing && this.people.get(t.Pilot)?.isHidden) return;
    const now = performance.now() / 1000;
    const view = new DataView(t.Points.buffer, t.Points.byteOffset, t.Points.byteLength);
    const points = Array.from({ length: Math.floor(t.Points.byteLength / 8) }, (_, i) => ({
      x: view.getInt16(i * 8, true) / 4,
      y: view.getInt16(i * 8 + 2, true) / 4 + (t.IsDrawing ? 0 : FLIGHT.legs),
      z: view.getInt16(i * 8 + 4, true) / 4,
      at: now - (t.IsDrawing ? 0 : view.getUint16(i * 8 + 6, true) / 10),
    }));
    if (points.length > 1) trails.add(points, t.Color, t.IsDrawing ? null : t.Pilot, now);
  }

  private moveClouds(dt: number) {
    if (!this.weather) return;
    // The server sends the drift once a second, and here it flows
    const soft = 1 - Math.exp(-dt * 0.8);
    this.drift.x += (this.weather.DriftX - this.drift.x) * soft;
    this.drift.y += (this.weather.DriftZ - this.drift.y) * soft;
    this.stage.light.uniforms.uDrift.value.copy(this.drift);
  }

  /** The trail begins well above the ground, so that no smoke stands on the runways. */
  private get isDrawing() {
    return this.hands.isTrailOn && !this.flight.isInSea && this.flight.above > 40;
  }

  private moveCamera(now: number, dt: number) {
    const { flight } = this;
    const { camera } = this.stage;
    const way = new THREE.Vector3(0, 0, -1).applyQuaternion(flight.turned);
    const top = new THREE.Vector3(0, 1, 0).applyQuaternion(flight.turned);
    const fast = clamp((flight.speed - 30) / 50);
    // Behind the tail and a little above it. In a loop it goes over the top with the aeroplane
    const up = top.clone().lerp(new THREE.Vector3(0, 1, 0), top.y > 0 ? 0.55 : 0).normalize();
    const isTall = camera.aspect < 0.8;
    const back = (isTall ? 19 : 15.5) + fast * 2.5;
    const want = flight.place.clone().addScaledVector(way, -back).addScaledVector(up, isTall ? 6.2 : 5.1);
    const soft = this.isFresh ? 1 : 1 - Math.exp(-dt * 7.5);
    // The eye moves along with the aeroplane and only lags in its turns
    this.lens.lerp(want.clone().sub(flight.place), soft);
    camera.position.copy(flight.place).add(this.lens);
    const floor = this.world.ground(camera.position.x, camera.position.z) + 1.6;
    camera.position.y = Math.max(camera.position.y, floor);
    this.look.lerp(way, this.isFresh ? 1 : 1 - Math.exp(-dt * 9)).normalize();
    this.lean = mix(this.lean, flight.roll, this.isFresh ? 1 : 1 - Math.exp(-dt * 5));
    const leaning = Math.abs(flight.roll) > 100 ? 0 : this.lean * (this.isCalm ? 0.1 : 0.42);
    const aim = flight.place.clone().addScaledVector(this.look, 40).add(new THREE.Vector3(0, FLIGHT.legs - 1.2, 0));
    camera.up.copy(top.y > 0.1 ? new THREE.Vector3(0, 1, 0) : top);
    camera.lookAt(aim);
    camera.rotateZ(-leaning * RAD);
    this.shake *= Math.exp(-dt * 5);
    if (!this.isCalm) {
      const low = flight.isOnGround ? clamp(flight.speed / 40) * 0.05 : (1 - smooth(8, 70, flight.above)) * fast * 0.05;
      const by = this.shake * 0.5 + low;
      camera.position.y += Math.sin(now * 47) * by;
      camera.position.x += Math.sin(now * 39) * by * 0.6;
    }
    const sees = (isTall ? 74 : 56) + (this.isCalm ? 0 : 9 * fast);
    if (Math.abs(camera.fov - sees) > 0.05) {
      camera.fov = mix(camera.fov, sees, this.isFresh ? 1 : 1 - Math.exp(-dt * 2));
      camera.updateProjectionMatrix();
    }
    this.isFresh = false;
  }

  private hud(others: [number, Pose][]): Hud {
    const { flight, cockpit, hands } = this;
    const { camera } = this.stage;
    const { clientWidth: w, clientHeight: h } = this.sky;
    const shown: { x: number; y: number }[] = [];
    this.labels = others
      .map(([id, p]) => ({ id, p, far: Math.hypot(p.x - flight.place.x, p.y - flight.place.y, p.z - flight.place.z) }))
      .sort((a, b) => a.far - b.far)
      .slice(0, LABELS)
      .flatMap(({ id, p, far }) => {
        const person = this.people.get(id);
        const at = new THREE.Vector3(p.x, p.y + 4 + far * 0.012, p.z).project(camera);
        if (!person || person.isHidden || far > 5000 || at.z > 1 || Math.abs(at.x) > 1 || Math.abs(at.y) > 1) return [];
        const label = { id, name: person.name, isComputer: person.isComputer, far, x: (at.x * 0.5 + 0.5) * w, y: (0.5 - at.y * 0.5) * h };
        // Of two names in one place the nearer one is shown
        if (shown.some((s) => Math.abs(s.x - label.x) < 110 && Math.abs(s.y - label.y) < 24)) return [];
        shown.push(label);
        return [label];
      });
    let target: Hud['target'] = null;
    if (cockpit?.Target) {
      const dx = cockpit.TargetX - flight.place.x;
      const dz = cockpit.TargetZ - flight.place.z;
      target = { name: cockpit.Target, turn: turn(flight.yaw, Math.atan2(dx, -dz) / RAD), far: Math.hypot(dx, dz) };
    }
    return {
      speed: flight.speed * 3.6,
      height: Math.max(0, flight.place.y),
      heading: flight.yaw,
      throttle: hands.throttle,
      fuel: cockpit?.Fuel ?? 1,
      isOnGround: flight.isOnGround,
      isTrailOn: hands.isTrailOn,
      target,
      labels: this.labels,
      held: hands.held,
      hasFlown: hands.hasFlown,
    };
  }
}
