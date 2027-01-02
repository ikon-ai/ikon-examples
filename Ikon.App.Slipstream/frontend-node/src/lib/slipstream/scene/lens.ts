import * as THREE from 'three';
import { heightAt, type RoadShape } from '../rules/drive';
import { randomFrom } from '../track';
import type { CarLook } from './cars';

/** A camera for one view. */
export abstract class Lens {
  readonly camera = new THREE.PerspectiveCamera(60, 1, 0.3, 5000);

  /** Forgets where it was, before it shows something else. */
  abstract cut(): void;
}

/** Flies behind a car. Its picture widens with speed. */
export class ChaseLens extends Lens {
  private heading = 0;
  private wide = 0;
  private shake = 0;
  private isFresh = true;

  constructor(private readonly isCalm: boolean) {
    super();
  }

  cut() {
    this.isFresh = true;
  }

  follow(car: CarLook, way: number, dt: number) {
    // Looks half where the nose points and half where the car goes, so a slide shows its side
    const slip = turnTo(car.heading, way) * Math.min(1, car.speed / 15);
    const want = car.heading + slip * (car.spin > 0 ? 1 : 0.5);
    const fast = Math.min(1.35, car.speed / 60);
    const wide = fast * 0.75 + (car.isBoosting ? 0.35 : 0) + car.draft * 0.12;
    if (this.isFresh) {
      this.heading = want;
      this.wide = wide;
      this.isFresh = false;
    }
    this.heading += turnTo(this.heading, want) * Math.min(1, dt * (car.spin > 0 ? 1.6 : 6.5));
    this.wide += (wide - this.wide) * Math.min(1, dt * 3.2);
    this.shake = Math.max(this.shake * Math.exp(-dt * 7), this.isCalm ? 0 : car.hurt);
    const { camera } = this;
    const isTall = camera.aspect < 1;
    const back = (isTall ? 7.8 : 6.6) - this.wide * 0.55;
    const up = (isTall ? 3.2 : 2.45) - this.wide * 0.18;
    const time = performance.now() / 1000;
    const rumble = this.isCalm ? 0 : this.shake * 0.16 + Math.max(0, fast - 0.8) * 0.016;
    camera.position.set(car.x - Math.sin(this.heading) * back + Math.sin(time * 61) * rumble, car.y + up + Math.sin(time * 73) * rumble, car.z - Math.cos(this.heading) * back + Math.cos(time * 67) * rumble);
    camera.lookAt(car.x + Math.sin(this.heading) * 7, car.y + 0.95 - car.nose * 3, car.z + Math.cos(this.heading) * 7);
    if (!this.isCalm) camera.rotateZ(car.steer * 0.028 * fast + car.bank * 0.35);
    camera.fov = (isTall ? 66 : 56) + (this.isCalm ? 5 : 21 * this.wide);
    camera.updateProjectionMatrix();
  }
}

/** The cameras of a television crew: on posts beside the road, in the air and on the cars. It cuts between them. */
export class TvLens extends Lens {
  private readonly random = randomFrom(77);
  private until = 0;
  private kind: 'post' | 'air' | 'nose' | 'low' = 'post';
  private post = new THREE.Vector3();
  private side = 1;
  private zoom = 50;
  private aim = new THREE.Vector3();
  private car = -1;
  private isFresh = true;
  private readonly ray = new THREE.Raycaster();

  /** scenery: what a post must not stand behind. */
  constructor(private readonly scenery: THREE.Object3D) {
    super();
  }

  /** The car it looks at now, or -1. */
  get follows() {
    return this.car;
  }

  cut() {
    this.until = 0;
  }

  /** wanted: the car worth watching. next: whoever is just ahead of or behind it. */
  follow(shape: RoadShape, looks: CarLook[], points: number[], wanted: number, next: number, time: number, dt: number) {
    const { camera } = this;
    const gone = this.car >= 0 && this.kind !== 'air' && this.kind !== 'nose' && this.post.distanceTo(at(looks[this.car])) > 95;
    if (time > this.until || gone || this.car < 0) this.choose(shape, looks, points, wanted, time);
    const car = looks[this.car];
    const other = looks[next === this.car ? wanted : next] ?? car;
    const close = Math.hypot(other.x - car.x, other.z - car.z) < 22 ? 0.35 : 0;
    const aim = at(car).lerp(at(other), close);
    aim.y += 0.6;
    if (this.isFresh) this.aim.copy(aim);
    this.aim.lerp(aim, Math.min(1, dt * 11));

    if (this.kind === 'nose') {
      // On the car, looking back at whoever hunts it
      const back = this.side;
      const h = car.heading;
      camera.position.set(car.x + Math.sin(h) * 2.9 * back - Math.cos(h) * 0.9, car.y + 1.15, car.z + Math.cos(h) * 2.9 * back + Math.sin(h) * 0.9);
      camera.lookAt(car.x - Math.sin(h) * 9 * back, car.y + 0.5, car.z - Math.cos(h) * 9 * back);
      this.zoom = 68;
    } else if (this.kind === 'air') {
      const h = car.heading + this.side * 0.9;
      const place = new THREE.Vector3(car.x - Math.sin(h) * 17, car.y + 9.5, car.z - Math.cos(h) * 17);
      if (this.isFresh) camera.position.copy(place);
      camera.position.lerp(place, Math.min(1, dt * 2.4));
      camera.lookAt(this.aim);
      this.zoom = 44;
    } else {
      camera.position.copy(this.post);
      camera.lookAt(this.aim);
      const far = this.post.distanceTo(this.aim);
      const zoom = THREE.MathUtils.clamp(THREE.MathUtils.radToDeg(2 * Math.atan(6.2 / far)), 9, 62);
      this.zoom = this.isFresh ? zoom : this.zoom + (zoom - this.zoom) * Math.min(1, dt * 3);
    }
    this.isFresh = false;
    camera.fov = camera.aspect < 1 ? Math.min(80, this.zoom / Math.max(0.55, camera.aspect)) : this.zoom;
    camera.updateProjectionMatrix();
  }

  private choose(shape: RoadShape, looks: CarLook[], points: number[], wanted: number, time: number) {
    this.car = wanted;
    this.isFresh = true;
    const luck = this.random();
    this.kind = luck < 0.42 ? 'post' : luck < 0.62 ? 'low' : luck < 0.84 ? 'air' : 'nose';
    this.side = this.random() < 0.5 ? -1 : 1;
    this.until = time + (this.kind === 'nose' ? 3.5 : 5.5) + this.random() * 2;
    if (this.kind !== 'post' && this.kind !== 'low') return;
    // Ahead of the car, so that it comes towards the camera and goes past
    const i = (points[wanted] + Math.round((38 + looks[wanted].speed * 0.7) / shape.gap)) % shape.n;
    const bend = shape.bend[i];
    // Outside of a corner there is more to see
    const side = Math.abs(bend) > 0.006 ? -Math.sign(bend) : this.side;
    const d = side * (shape.half[i] + (this.kind === 'low' ? 1.9 : 5.4));
    this.post.set(shape.x[i] - shape.tz[i] * d, heightAt(shape, i, 0, d) + (this.kind === 'low' ? 0.55 : 4 + 3 * this.random()), shape.z[i] + shape.tx[i] * d);
    if (this.isBlocked(at(looks[wanted])) || this.isBlocked(new THREE.Vector3(shape.x[i], shape.y[i], shape.z[i]))) this.kind = 'air';
  }

  private isBlocked(car: THREE.Vector3) {
    const way = car.setY(car.y + 0.8).sub(this.post);
    this.ray.set(this.post, way.clone().normalize());
    this.ray.far = way.length();
    return this.ray.intersectObject(this.scenery, true).length > 0;
  }
}

const at = (car: CarLook) => new THREE.Vector3(car.x, car.y, car.z);

export function turnTo(from: number, to: number) {
  const d = (to - from) % (2 * Math.PI);
  return d > Math.PI ? d - 2 * Math.PI : d < -Math.PI ? d + 2 * Math.PI : d;
}
