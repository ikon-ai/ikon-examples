import * as THREE from 'three';
import { type Ground, RADIUS } from '../ground';

const FOV = 34;
const NEAREST = 5.2;
const FARTHEST = 34;
const STEEPEST = 1.25;

/** The camera: it always looks at a place on the ground, from close by with the horizon behind it, or from far away at the whole world. */
export class Lens {
  readonly camera = new THREE.PerspectiveCamera(FOV, 1, 0.3, 240);
  /** Where it looks: how far round, how far up, and 0 far away to 1 close by. */
  private turn = -0.9;
  private rise = 0.5;
  private zoom = 0;
  private want = { turn: 0, rise: 0.5, zoom: 0 };
  private width = 1;
  private height = 1;
  private speed = 3;

  constructor(private readonly ground: Ground) {}

  get closeness() {
    return this.zoom;
  }

  /** The direction from the middle of the world to the place it looks at. */
  get focus(): THREE.Vector3 {
    return toDirection(this.want.turn, this.want.rise);
  }

  resize(width: number, height: number) {
    this.width = width;
    this.height = height;
    this.camera.aspect = width / height;
    this.camera.updateProjectionMatrix();
  }

  /** Starts far away on another side of the world. */
  begin(at: THREE.Vector3, isCalm: boolean) {
    this.flyTo(at, 0.36, 1.5);
    if (isCalm) this.jump();
    else [this.turn, this.rise, this.zoom] = [this.want.turn - 1.5, this.want.rise + 0.25, 0];
  }

  /** speed: about how many times a second it gets most of the way there. */
  flyTo(at: THREE.Vector3, zoom: number | null, speed = 2.2) {
    const turn = Math.atan2(at.x, at.z);
    // The short way round
    this.want.turn = this.turn + Math.atan2(Math.sin(turn - this.turn), Math.cos(turn - this.turn));
    this.want.rise = THREE.MathUtils.clamp(Math.asin(THREE.MathUtils.clamp(at.y, -1, 1)), -STEEPEST, STEEPEST);
    if (zoom !== null) this.want.zoom = zoom;
    this.speed = speed;
  }

  jump() {
    [this.turn, this.rise, this.zoom] = [this.want.turn, this.want.rise, this.want.zoom];
  }

  /** Turns the world with a finger, in pixels. */
  drag(dx: number, dy: number) {
    const far = this.distance(this.zoom);
    const perPixel = (2 * Math.tan((FOV * Math.PI) / 360) * Math.max(1.5, far - RADIUS * (1 - this.zoom) * 0.9)) / this.height / RADIUS;
    this.want.turn -= (dx * perPixel) / Math.max(0.35, Math.cos(this.want.rise));
    this.want.rise = THREE.MathUtils.clamp(this.want.rise + dy * perPixel, -STEEPEST, STEEPEST);
    this.speed = 16;
  }

  closer(by: number) {
    this.want.zoom = THREE.MathUtils.clamp(this.want.zoom + by, 0, 1);
    this.speed = 8;
  }

  draw(dt: number) {
    const soft = 1 - Math.exp(-dt * this.speed);
    this.turn += (this.want.turn - this.turn) * soft;
    this.rise += (this.want.rise - this.rise) * soft;
    this.zoom += (this.want.zoom - this.zoom) * soft;

    const up = toDirection(this.turn, this.rise);
    const north = new THREE.Vector3(0, 1, 0).addScaledVector(up, -up.y).normalize();
    const far = this.distance(this.zoom);
    const near = THREE.MathUtils.smoothstep(this.zoom, 0, 0.55);
    // Never looks from straight above, because only the hats of people would show. Close by it looks along the ground, and from far away it keeps the place in the upper half
    const tilt = 0.62 + near * 0.42;
    const stand = this.ground.at(up).multiplyScalar(0.36 + 0.64 * near).addScaledVector(up, 0.4 * near);
    const { camera } = this;
    camera.position.copy(stand).addScaledVector(up, Math.cos(tilt) * far).addScaledVector(north, -Math.sin(tilt) * far);
    // Never under the ground or in a hill
    const under = camera.position.clone().normalize();
    const floor = this.ground.at(under).length() + 0.9;
    if (camera.position.length() < floor) camera.position.copy(under.multiplyScalar(floor));
    camera.up.copy(up).add(north).normalize();
    camera.lookAt(stand);
    // The middle is a little higher than the page's, because the words are at the bottom
    const lift = Math.min(0.1, 80 / this.height);
    camera.setViewOffset(this.width, this.height, 0, this.height * lift * (0.5 + near * 0.35), this.width, this.height);
    camera.updateMatrixWorld();
  }

  private distance(zoom: number) {
    const narrow = Math.min(1, (this.width / this.height) * 1.12);
    // Seen from the middle of the world when far, and from the ground when near
    const far = FARTHEST / Math.max(0.52, narrow);
    return NEAREST * (far / NEAREST) ** ((1 - zoom) ** 1.15) * (1 + (1 - narrow) * 0.28 * zoom);
  }
}

export const toDirection = (turn: number, rise: number) => new THREE.Vector3(Math.sin(turn) * Math.cos(rise), Math.sin(rise), Math.cos(turn) * Math.cos(rise));
