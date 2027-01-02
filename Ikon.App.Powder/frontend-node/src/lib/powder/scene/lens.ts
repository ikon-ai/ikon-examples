import * as THREE from 'three';
import type { Slope } from '../rules/slope';
import type { Moment } from './rider';

/** ride: behind the rider. show: a film of somebody else's ride. finish: around the rider after the finish. */
export type Shot = 'ride' | 'show' | 'finish';

/** Where the eye is around the rider: turned from behind (radians), metres away, metres up, and seconds it holds. */
interface Angle {
  turn: number;
  far: number;
  high: number;
  seconds: number;
}

const FILM: Angle[] = [
  { turn: 0.35, far: 6.8, high: 1.9, seconds: 9 },
  { turn: 2.55, far: 6.2, high: 1.1, seconds: 6 },
  { turn: -0.55, far: 5.4, high: 0.9, seconds: 7 },
  { turn: -1.75, far: 7.5, high: 1.7, seconds: 6 },
  { turn: 0.1, far: 13, high: 5.2, seconds: 7 },
];

/** The eye on the mountain. */
export class Lens {
  readonly camera = new THREE.PerspectiveCamera(60, 1, 0.12, 16000);
  private readonly at = new THREE.Vector3();
  private readonly target = new THREE.Vector3();
  private heading = 0;
  private side = 0;
  private film = 0;
  private filmFor = 0;
  private isCut = true;
  private fov = 60;
  private narrow = 1;
  private width = 1;
  private height = 1;

  resize(width: number, height: number) {
    this.width = width;
    this.height = height;
    this.camera.aspect = width / height;
    // A tall picture shows more sky and snow, so that both sides of the run still fit
    this.fov = THREE.MathUtils.clamp((2 * Math.atan(Math.tan(0.47) / this.camera.aspect) * 180) / Math.PI, 56, 78);
    this.narrow = this.camera.aspect < 0.8 ? 1.12 : 1;
    this.camera.fov = this.fov;
    this.camera.updateProjectionMatrix();
  }

  cut() {
    this.isCut = true;
  }

  follow(slope: Slope, m: Moment, shot: Shot, dt: number) {
    const follow = (rate: number) => (this.isCut ? 1 : 1 - Math.exp(-dt * rate));
    this.heading += (m.heading * 0.72 - this.heading) * follow(3.2);

    let angle: Angle = { turn: 0, far: 5.4 + m.v * 0.045, high: 2.15, seconds: 0 };
    if (shot === 'show') {
      this.filmFor += dt;
      if (this.filmFor > FILM[this.film].seconds) {
        this.film = (this.film + 1) % FILM.length;
        this.filmFor = 0;
        this.isCut = true;
      }
      angle = { ...FILM[this.film], turn: FILM[this.film].turn + this.filmFor * 0.035 };
    } else {
      this.film = 0;
      this.filmFor = 0;
      if (shot === 'finish') angle = { turn: 2.6, far: 5.6, high: 1.3, seconds: 0 };
    }

    // A big jump is seen a little from the side and from below
    const flying = m.air && m.isBig ? 1 : 0;
    this.side += (flying - this.side) * follow(flying ? 3.4 : 2.2);
    const turn = this.heading + angle.turn + (shot === 'ride' ? this.side * 0.95 : 0);
    const far = (angle.far + this.side * 1.2) * this.narrow;
    const high = angle.high - (shot === 'ride' ? this.side * 1.5 : 0);

    const want = new THREE.Vector3(m.x - Math.sin(turn) * far, 0, -m.s + Math.cos(turn) * far);
    const floor = slope.ground(want.x, -want.z);
    // Down the slope the eye keeps the rider's height rather than the ground's
    want.y = Math.max(floor + 0.75, THREE.MathUtils.lerp(floor, m.y, 0.75) + high);
    const looksAhead = shot === 'ride' ? 5.5 : 0.6;
    const aim = new THREE.Vector3(m.x + Math.sin(this.heading) * looksAhead * (1 - this.side), m.y + (shot === 'ride' ? 0.95 - looksAhead * 0.1 * (1 - this.side) : 1.05), -m.s - Math.cos(this.heading) * looksAhead * (1 - this.side));

    // The eye travels with the rider, and only its place around the rider is smoothed
    const from = new THREE.Vector3(m.x, m.y, -m.s);
    this.at.lerp(want.sub(from), follow(shot === 'finish' ? 1.6 : 7));
    this.target.lerp(aim.sub(from), follow(8));
    this.isCut = false;

    const { camera } = this;
    camera.position.copy(from).add(this.at);
    camera.position.y = Math.max(camera.position.y, slope.ground(camera.position.x, -camera.position.z) + 0.55);
    camera.up.set(shot === 'ride' ? m.edge * 0.075 : 0, 1, 0);
    camera.lookAt(from.add(this.target));
    const fov = this.fov + (shot === 'ride' ? THREE.MathUtils.smoothstep(m.v, 10, 36) * 13 : 0);
    camera.fov += (fov - camera.fov) * follow(4);
    // The buttons at the bottom need room, so the rider moves up in the film
    const { width, height } = this;
    const isWide = width > height * 1.2;
    if (shot === 'show') camera.setViewOffset(width, height, 0, height * 0.11, width, height);
    // The result stands on the left of a wide picture and at the top of a tall one
    else if (shot === 'finish') camera.setViewOffset(width, height, isWide ? width * -0.14 : 0, height * (isWide ? 0.05 : -0.17), width, height);
    else camera.clearViewOffset();
    camera.updateProjectionMatrix();
  }
}
