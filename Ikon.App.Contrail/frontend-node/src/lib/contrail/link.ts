import { appMessaging } from '@ikonai/sdk';
import * as THREE from 'three';
import { CockpitMessage, type Cockpit } from '../../generated/protocol/cockpit';
import { PlanePoseMessage, type PlanePose } from '../../generated/protocol/plane-pose';
import { SkyPlanesMessage } from '../../generated/protocol/sky-planes';
import { SkyTrailMessage, type SkyTrail } from '../../generated/protocol/sky-trail';
import { SkyWorldMessage, type SkyWorld } from '../../generated/protocol/sky-world';
import { clamp, RAD } from './look';

export const GROUND = 1;
export const TRAIL = 2;
export const WAVE = 4;
export const SEA = 8;
/** From the server: what this pilot draws now is held back until it is checked. The server sends it later. */
export const HELD = 16;
/** From the server: this trail is taken out of the sky. */
export const REFUSED = 32;

/** Another aeroplane, or one's own as others see it. */
export interface Pose {
  x: number;
  y: number;
  z: number;
  turned: THREE.Quaternion;
  speed: number;
  throttle: number;
  flags: number;
}

interface Sample extends Pose {
  time: number;
}

const BYTES = 23;
// Two poses have usually come by then, so that the others glide from one to the next
const DELAY = 190;
const GUESS = 500;
// Farther than an aeroplane flies between two poses: the server has moved it
const JUMP = 140;

export interface Listener {
  onWorld: (world: SkyWorld) => void;
  onCockpit: (cockpit: Cockpit) => void;
  onTrail: (trail: SkyTrail) => void;
}

/** The way to the server and the others in the sky. */
export class Link {
  private readonly samples = new Map<number, Sample[]>();
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly subscriptions: { close: () => void }[];
  private offset = Infinity;

  constructor(client: Parameters<typeof appMessaging>[0], listener: Listener) {
    this.messaging = appMessaging(client);
    this.subscriptions = [
      this.messaging.on(SkyPlanesMessage, (m) => this.read(m.Time, m.Planes)),
      this.messaging.on(SkyWorldMessage, listener.onWorld),
      this.messaging.on(CockpitMessage, listener.onCockpit),
      this.messaging.on(SkyTrailMessage, listener.onTrail),
    ];
  }

  close() {
    this.subscriptions.forEach((s) => s.close());
  }

  send(pose: PlanePose) {
    void this.messaging.send(PlanePoseMessage, pose);
  }

  get pilots() {
    return this.samples.keys();
  }

  private read(time: number, bytes: Uint8Array) {
    // The quickest message so far says how the two clocks compare. The offset may also grow slowly, because the clocks drift apart
    const offset = performance.now() - time;
    this.offset = offset < this.offset ? offset : this.offset + Math.min(2, (offset - this.offset) * 0.01);
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const here = new Set<number>();
    for (let at = 0; at + BYTES <= bytes.byteLength; at += BYTES) {
      const pilot = view.getInt32(at, true);
      here.add(pilot);
      const list = this.samples.get(pilot) ?? [];
      this.samples.set(pilot, list);
      const angle = (k: number) => (view.getInt16(at + k, true) / 100) * RAD;
      const sample: Sample = {
        time: view.getInt32(at + 4, true),
        x: view.getInt16(at + 8, true) / 4,
        y: view.getInt16(at + 10, true) / 4,
        z: view.getInt16(at + 12, true) / 4,
        turned: new THREE.Quaternion().setFromEuler(new THREE.Euler(angle(16), -angle(14), -angle(18), 'YXZ')),
        speed: view.getUint8(at + 20) / 2,
        throttle: view.getUint8(at + 21) / 100,
        flags: view.getUint8(at + 22),
      };
      const last = list.at(-1);
      if (last && last.time >= sample.time) continue;
      if (last && Math.hypot(last.x - sample.x, last.y - sample.y, last.z - sample.z) > JUMP + ((sample.time - last.time) / 1000) * 95) list.length = 0;
      list.push(sample);
      if (list.length > 14) list.shift();
    }
    for (const pilot of this.samples.keys()) if (!here.has(pilot)) this.samples.delete(pilot);
  }

  poseOf(pilot: number): Pose | null {
    const list = this.samples.get(pilot);
    if (!list?.length) return null;
    const now = performance.now() - this.offset - DELAY;
    const next = list.findIndex((s) => s.time > now);
    if (next === 0) return list[0];
    if (next > 0) {
      const a = list[next - 1];
      const b = list[next];
      const t = (now - a.time) / (b.time - a.time);
      const mix = (p: number, q: number) => p + (q - p) * t;
      return { x: mix(a.x, b.x), y: mix(a.y, b.y), z: mix(a.z, b.z), turned: a.turned.clone().slerp(b.turned, t), speed: mix(a.speed, b.speed), throttle: b.throttle, flags: b.flags };
    }
    const last = list[list.length - 1];
    const ahead = new THREE.Vector3(0, 0, -1).applyQuaternion(last.turned).multiplyScalar((clamp(now - last.time, 0, GUESS) / 1000) * last.speed);
    return { ...last, x: last.x + ahead.x, y: last.flags & (GROUND | SEA) ? last.y : last.y + ahead.y, z: last.z + ahead.z };
  }
}
