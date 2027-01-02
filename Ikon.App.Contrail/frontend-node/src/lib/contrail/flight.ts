import * as THREE from 'three';
import type { Hands } from './hands';
import { clamp, FLIGHT, mix, RAD } from './look';
import type { World } from './world';

export interface Start {
  number: number;
  x: number;
  y: number;
  z: number;
  yaw: number;
  speed: number;
  isOnGround: boolean;
}

export type Bump = 'touch' | 'bounce' | 'splash' | 'skim' | 'hill';

const UP = new THREE.Vector3(0, 1, 0);
const EDGE = 7700;

/** One's own aeroplane. It wants to fly: it levels itself, it never stalls hard, and nothing breaks it. */
export class Flight {
  /** Where the wheels are. */
  readonly place = new THREE.Vector3();
  readonly turned = new THREE.Quaternion();
  speed = 45;
  climb = 0;
  /** Degrees: 0 is north, and it grows clockwise. */
  yaw = 0;
  pitch = 0;
  roll = 0;
  isOnGround = false;
  isInSea = false;
  isOutOfFuel = false;
  /** Which placing by the server this flight follows. */
  number = -1;
  /** Metres to the ground or the sea. */
  above = 100;
  throttle = 0.6;
  /** Extra speed upwards after a bounce, which falls away. */
  private hop = 0;
  private readonly way = new THREE.Vector3();
  private readonly right = new THREE.Vector3();
  private readonly top = new THREE.Vector3();
  private readonly step = new THREE.Quaternion();

  constructor(private readonly world: World, private readonly hands: Hands, private readonly onBump: (bump: Bump, hard: number) => void) {}

  start(at: Start) {
    this.number = at.number;
    this.place.set(at.x, at.y, at.z);
    this.turned.setFromAxisAngle(UP, -at.yaw * RAD);
    this.speed = at.speed;
    this.isOnGround = at.isOnGround;
    this.isInSea = false;
    this.hop = 0;
    this.hands.throttle = at.isOnGround ? 0 : 0.6;
    this.measure();
  }

  /** wind: metres a second to the east and to the south. */
  move(dt: number, wind: { x: number; z: number }) {
    this.throttle = this.isOutOfFuel ? 0 : this.hands.throttle;
    if (this.isInSea) this.float(dt);
    else if (this.isOnGround) this.taxi(dt);
    else this.fly(dt, wind);
    this.measure();
  }

  private measure() {
    this.way.set(0, 0, -1).applyQuaternion(this.turned);
    this.right.set(1, 0, 0).applyQuaternion(this.turned);
    this.top.set(0, 1, 0).applyQuaternion(this.turned);
    this.pitch = Math.asin(clamp(this.way.y, -1, 1)) / RAD;
    // Upside down in a loop the nose still shows the heading of the flight
    if (Math.abs(this.way.y) < 0.98) this.yaw = (Math.atan2(this.way.x, -this.way.z) / RAD + 360) % 360;
    this.roll = Math.atan2(-this.right.y, this.top.y) / RAD;
    this.above = this.place.y - this.world.ground(this.place.x, this.place.z);
  }

  private spin(axis: THREE.Vector3, angle: number, isOwn: boolean) {
    this.step.setFromAxisAngle(axis, angle);
    if (isOwn) this.turned.multiply(this.step);
    else this.turned.premultiply(this.step);
  }

  private fly(dt: number, wind: { x: number; z: number }) {
    const { stick } = this.hands;
    let x = stick.x;
    let y = stick.y;
    const isIdle = Math.abs(x) < 0.05 && Math.abs(y) < 0.05;

    // Beyond the last islands the aeroplane comes around by itself
    const out = Math.max(Math.abs(this.place.x), Math.abs(this.place.z));
    if (out > EDGE) {
      const home = Math.atan2(-this.place.x, this.place.z) / RAD;
      const way = ((((home - this.yaw + 180) % 360) + 360) % 360) - 180;
      x = mix(x, clamp(way / 40, -1, 1), clamp((out - EDGE) / 250));
    }
    // Hands off does not mean into the hill
    if (this.throttle > 0.35 && y > -0.1) {
      const ahead = [1.5, 3, 5].reduce((high, s) => Math.max(high, this.world.ground(this.place.x + this.way.x * this.speed * s, this.place.z + this.way.z * this.speed * s) + 22 - this.place.y - this.climb * s * 0.4), 0);
      if (isIdle || ahead > 25) y = Math.max(y, clamp(ahead / 40));
    }

    const wants = x * FLIGHT.bank;
    const isOver = this.top.y < 0.25;
    // A pull through a loop is left alone, and what is upside down afterwards rolls back
    const calm = isOver && Math.abs(y) > 0.4 ? 0 : 1;
    this.spin(new THREE.Vector3(0, 0, -1), clamp((wants - this.roll) * 3, -115, 115) * RAD * calm * dt, true);

    const slow = clamp((30 - this.speed) / 10);
    const level = Math.abs(y) < 0.08 && !isOver ? -this.pitch * 0.75 : 0;
    const grip = clamp(this.speed / 34, 0.55, 1.1);
    this.spin(new THREE.Vector3(1, 0, 0), (y * FLIGHT.pitchRate * grip + level - slow * (6 + Math.max(0, this.pitch) * 1.4)) * RAD * dt, true);

    const bank = clamp(isOver ? 0 : this.roll, -75, 75) * RAD;
    this.spin(UP, (-9.81 * Math.tan(bank) * 1.25 * Math.max(0, 1 - this.way.y * this.way.y) * dt) / Math.max(30, this.speed), false);
    this.turned.normalize();
    this.measure();

    const wantsSpeed = mix(FLIGHT.slowest, FLIGHT.fastest, this.throttle);
    this.speed += ((wantsSpeed - this.speed) * 0.3 - 9.81 * this.way.y * 0.72) * dt;
    this.speed = clamp(this.speed, 18, 92);

    let climb = this.way.y * this.speed - Math.max(0, 31 - this.speed) * 0.22;
    // The air under the wings makes every landing softer
    if (climb < 0 && this.above < 9) climb *= mix(0.42, 1, this.above / 9);
    if (this.hop > 0) {
      climb += this.hop;
      this.hop -= 9.81 * dt;
    }
    this.climb = climb;
    this.place.x += (this.way.x * this.speed + wind.x * 0.3) * dt;
    this.place.z += (this.way.z * this.speed + wind.z * 0.3) * dt;
    this.place.y = Math.min(2900, this.place.y + climb * dt);
    this.meet();
  }

  private meet() {
    const bed = this.world.bed(this.place.x, this.place.z);
    const ground = Math.max(0, bed);
    if (this.place.y > ground) return;
    const sink = -this.climb;

    if (bed < 0.15) {
      this.place.y = 0;
      if (this.speed > 34 && sink < 5) {
        this.hop = 3 + sink * 0.3;
        this.speed *= 0.86;
        this.level(3);
        this.onBump('skim', clamp(sink / 5, 0.3, 1));
      } else {
        this.isInSea = true;
        this.onBump('splash', 1);
      }
      return;
    }

    const ahead = this.world.ground(this.place.x + this.way.x * 14, this.place.z + this.way.z * 14) - ground;
    this.place.y = ground + 0.05;
    if (ahead > 4.2 && !this.world.runwayAt(this.place.x, this.place.z, 30)) {
      this.hop = 9 + ahead * 0.5;
      this.speed = Math.max(30, this.speed * 0.75);
      this.level(24);
      this.onBump('hill', 1);
    } else if (sink > 6) {
      this.hop = Math.min(6, sink * 0.45);
      this.speed *= 0.92;
      this.level(2);
      this.onBump('bounce', clamp(sink / 14, 0.4, 1));
    } else {
      this.isOnGround = true;
      this.onBump('touch', clamp(sink / 6, 0.15, 1));
    }
  }

  private level(pitch: number) {
    this.turned.setFromEuler(new THREE.Euler(pitch * RAD, -this.yaw * RAD, 0, 'YXZ'));
  }

  private taxi(dt: number) {
    const { stick } = this.hands;
    const isRunway = !!this.world.runwayAt(this.place.x, this.place.z);
    const push = this.throttle > 0.12 ? this.throttle * 11 - this.speed * 0.09 : -7.5;
    this.speed = Math.max(0, this.speed + (push - (isRunway ? 0 : 1.6)) * dt);
    const yaw = this.yaw + stick.x * dt * 48 * clamp(this.speed / 8) * mix(1, 0.35, clamp(this.speed / 40));
    const [sx, sz] = [Math.sin(yaw * RAD), -Math.cos(yaw * RAD)];
    this.place.x += sx * this.speed * dt;
    this.place.z += sz * this.speed * dt;
    const bed = this.world.bed(this.place.x, this.place.z);
    if (bed < 0) {
      this.isOnGround = false;
      this.isInSea = true;
      this.onBump('splash', clamp(this.speed / 20, 0.3, 1));
      return;
    }
    const before = this.place.y;
    this.place.y = bed;
    this.climb = 0;
    const slope = Math.atan2(this.world.ground(this.place.x + sx * 5, this.place.z + sz * 5) - this.world.ground(this.place.x - sx * 5, this.place.z - sz * 5), 10);
    this.yaw = yaw;
    const soft = 1 - Math.exp(-dt * 7);
    this.turned.slerp(this.step.setFromEuler(new THREE.Euler(slope, -yaw * RAD, 0, 'YXZ')), soft);

    if (this.speed > 27 && (stick.y > 0.15 || this.speed > 38 || bed < before - 1.2)) {
      this.isOnGround = false;
      this.place.y += 0.3;
      this.hop = 1.6;
      this.level(6);
    }
  }

  private float(dt: number) {
    this.speed = Math.max(0, this.speed - this.speed * 2.2 * dt - dt);
    const t = performance.now() / 1000;
    this.place.x += Math.sin(this.yaw * RAD) * this.speed * dt;
    this.place.z -= Math.cos(this.yaw * RAD) * this.speed * dt;
    this.place.y = Math.sin(t * 1.5) * 0.22 - 0.35;
    this.climb = 0;
    this.turned.slerp(this.step.setFromEuler(new THREE.Euler((-5 + Math.sin(t * 1.3) * 3) * RAD, -this.yaw * RAD, Math.sin(t) * 5 * RAD, 'YXZ')), 1 - Math.exp(-dt * 3));
  }
}
