import * as THREE from 'three';
import type { RoadShape } from '../rules/drive';
import type { SeatInfo, Track } from '../track';
import { Cars, type CarLook } from './cars';
import { Dust } from './dust';
import { Ghost } from './ghost';
import { Land } from './land';
import type { Lens } from './lens';
import { Light } from './light';
import { SkidMarks } from './marks';
import { noiseTile } from './noise';
import { Picture } from './picture';
import { Roadway } from './road';
import { Sky } from './sky';
import { Start } from './start';
import { Things } from './things';
import { Weather } from './weather';

/** What a machine can draw well: full on a computer, light on a phone. */
export interface Quality {
  pixels: number;
  shadow: number;
  samples: number;
  dust: number;
  weather: number;
  /** The size of the mirror picture on a wet road, as a part of the screen. */
  mirror: number;
}

export const QUALITY: Record<'full' | 'light', Quality> = {
  full: { pixels: 1.5, shadow: 2048, samples: 4, dust: 1400, weather: 2200, mirror: 0.4 },
  light: { pixels: 1.25, shadow: 1024, samples: 2, dust: 600, weather: 900, mirror: 0.25 },
};

/** One picture of the race. x, y, w and h are parts of the canvas, from its top left corner. */
export interface View {
  lens: Lens;
  x: number;
  y: number;
  w: number;
  h: number;
  /** The car it follows, which needs no name, or -1. */
  seat: number;
}

const SMOKE = new THREE.Color('#D9D6D0');
const SPRAY = new THREE.Color('#A9B8CE');
const WIND = new THREE.Color(0.85, 0.95, 1);
const SPARK = new THREE.Color(7, 3.4, 0.9);

/** The world with the cars in it. */
export class Stage {
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly light = new Light();
  private readonly noise = noiseTile();
  private readonly sky: Sky;
  private readonly road: Roadway;
  private readonly land: Land;
  private readonly things = new Things();
  /** What a camera must not stand behind. */
  readonly scenery = this.things.group;
  private readonly start: Start;
  private readonly cars = new Cars(8);
  private readonly ghost = new Ghost();
  private readonly dust: Dust;
  private readonly marks = new SkidMarks(5000);
  private readonly weather: Weather;
  private readonly picture: Picture;
  private readonly mirror: THREE.WebGLRenderTarget;
  private readonly mirrorEye = new THREE.PerspectiveCamera();
  private readonly sun = new THREE.DirectionalLight();
  private readonly fill = new THREE.HemisphereLight();
  private readonly fog = new THREE.FogExp2(0xffffff, 0.001);
  private readonly owed = new Float32Array(8 * 4);
  private track: Track | null = null;
  private middle = new THREE.Vector3();
  private scale = 1;
  private slowFor = 0;

  constructor(readonly canvas: HTMLCanvasElement, private readonly quality: Quality, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    // The picture makes its own film colours at the very end
    this.renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
    this.renderer.toneMapping = THREE.NoToneMapping;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.renderer.shadowMap.autoUpdate = false;
    this.light.uniforms.uNoise.value = this.noise;
    this.sky = new Sky(this.light, this.renderer);
    this.road = new Roadway(this.light);
    this.land = new Land(this.light);
    this.start = new Start(this.light);
    this.dust = new Dust(quality.dust);
    this.weather = new Weather(this.light, quality.weather);
    this.picture = new Picture(this.renderer, quality.samples);
    this.mirror = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType });
    this.light.uniforms.uMirror.value = this.mirror.texture;

    this.sun.castShadow = true;
    this.sun.shadow.mapSize.setScalar(quality.shadow);
    this.sun.shadow.radius = 1.6;
    this.scene.fog = this.fog;
    this.scene.add(this.sky.dome, this.land.group, this.road.group, this.things.group, this.start.group, this.marks.mesh, this.cars.group, this.ghost.mesh, this.dust.mesh, this.weather.mesh, this.sun, this.sun.target, this.fill);
  }

  build(track: Track, shape: RoadShape) {
    this.track = track;
    const { sky } = track;
    this.light.set(track);
    this.scene.environment = this.sky.build(track);
    this.scene.environmentIntensity = 0.8 + 0.5 * (1 - sky.light);
    this.sun.color.set(sky.sun).lerp(new THREE.Color('#ffffff'), 0.15);
    // A low sun touches the ground at an angle, so it has to be brighter for the same picture
    this.sun.intensity = (3.4 + 60 / (12 + sky.sunHeight)) * sky.light ** 1.3 * 0.8;
    // By night light comes from everywhere, so shadows are soft
    this.sun.shadow.intensity = 0.4 + 0.6 * sky.light ** 1.5;
    this.fill.color.set(sky.top).lerp(new THREE.Color(sky.horizon), 0.65);
    this.fill.groundColor.set(sky.shade);
    this.fill.intensity = 0.5 + 1.5 * (1 - sky.light);
    this.fog.color.set(sky.horizon).multiplyScalar(0.55 + 0.45 * sky.light);
    this.fog.density = 0.0004 + 0.0021 * sky.haze ** 1.4;
    this.road.build(track, shape, this.land.beside(track));
    this.land.build(track, shape);
    this.road.support(shape, this.land.heightAt);
    this.things.build(track, shape, this.land, this.light);
    this.start.build(track, shape, this.land);
    this.weather.set(track);
    this.marks.clear();
    this.dust.clear();
    // The first picture of a track is ready before it is shown
    this.renderer.compile(this.scene, new THREE.PerspectiveCamera());
  }

  resize(width: number, height: number) {
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, this.quality.pixels) * this.scale);
    this.renderer.setSize(width, height, false);
    const size = this.renderer.getDrawingBufferSize(new THREE.Vector2());
    this.picture.resize(size.x, size.y);
  }

  call(seats: SeatInfo[]) {
    this.cars.call(seats);
  }

  paintGhost(color: number) {
    this.ghost.paint(color);
  }

  showGhost(place: { x: number; y: number; z: number; heading: number; steer: number; slide: number } | null, near: CarLook | undefined) {
    this.ghost.show(place, near);
  }

  /** lit: red lamps at the start. excited: how much the crowd cheers, 0 to 1. */
  draw(dt: number, looks: CarLook[], views: View[], lit: number, isGo: boolean, excited: number) {
    if (!this.track || views.length === 0) return;
    const { renderer, scene, light } = this;
    const u = light.uniforms;
    u.uTime.value += dt;
    this.cars.show(looks, dt, u.uNight.value > 0.3);
    looks.forEach((car, i) => {
      u.uCars.value[i].set(car.x, car.y, car.z, car.speed);
      u.uCarWays.value[i].set(Math.sin(car.heading), Math.cos(car.heading));
      this.throwDust(car, i, dt);
    });
    this.dust.move(dt);
    this.start.show(lit, isGo, excited);
    this.shadows(looks, views);

    const { full } = this.picture;
    const fast = views.length === 1 && views[0].seat >= 0 && !this.isCalm ? THREE.MathUtils.smoothstep(looks[views[0].seat].speed + (looks[views[0].seat].isBoosting ? 12 : 0), 36, 78) : 0;
    renderer.shadowMap.needsUpdate = true;
    for (const view of views) {
      const { camera } = view.lens;
      camera.aspect = (view.w * full.width) / (view.h * full.height);
      camera.updateProjectionMatrix();
      camera.updateMatrixWorld();
      this.sky.dome.position.copy(camera.position);
      this.cars.label(camera, view.seat, views.length === 1 ? 0.028 : 0.042);
      this.cars.clear(camera.position, view.seat);
      if (view.seat < 0) this.ghost.mesh.visible = false;
      this.reflect(camera, views.length);
      full.viewport.set(view.x * full.width, (1 - view.y - view.h) * full.height, view.w * full.width, view.h * full.height);
      full.scissor.copy(full.viewport);
      full.scissorTest = true;
      renderer.setRenderTarget(full);
      renderer.clear();
      renderer.render(scene, camera);
    }
    full.viewport.set(0, 0, full.width, full.height);
    full.scissor.set(0, 0, full.width, full.height);
    full.scissorTest = false;
    this.marks.sent();
    this.picture.finish(fast, u.uTime.value, views.length === 1);
    this.watchSpeed(dt);
  }

  close() {
    for (const part of [this.sky, this.road, this.land, this.things, this.start, this.cars, this.ghost, this.dust, this.marks, this.weather, this.picture]) part.close();
    this.noise.dispose();
    this.mirror.dispose();
    this.sun.dispose();
    this.renderer.dispose();
  }

  /** Draws fewer pixels on a machine that can't keep up. */
  private watchSpeed(dt: number) {
    this.slowFor = dt > 1 / 40 ? this.slowFor + dt : Math.max(0, this.slowFor - dt * 2);
    if (this.slowFor < 1.6 || this.scale < 0.55) return;
    this.slowFor = 0;
    this.scale *= 0.84;
    this.resize(this.canvas.clientWidth, this.canvas.clientHeight);
  }

  /** One shadow picture for all views: sharp around a single car, and wide enough for the whole track for several. */
  private shadows(looks: CarLook[], views: View[]) {
    const lead = views[0].lens.camera;
    const wide = views.length === 1 ? 62 : 330;
    if (views.length === 1) {
      const ahead = lead.getWorldDirection(new THREE.Vector3());
      this.middle.copy(lead.position).addScaledVector(ahead.setY(0).normalize(), views[0].seat >= 0 ? 36 : 0);
      if (views[0].seat < 0) {
        const car = looks[this.nearest(looks, lead.position)];
        this.middle.set(car.x, car.y, car.z);
      }
    } else this.middle.set(0, 0, 0);
    // Whole steps of the shadow's own pixels, or its edges would crawl
    const pixel = (wide * 2) / this.quality.shadow;
    const dir = this.light.uniforms.uSunDir.value;
    const eye = new THREE.Matrix4().lookAt(dir, new THREE.Vector3(), new THREE.Vector3(0, 1, 0));
    const back = eye.clone().invert();
    this.middle.applyMatrix4(back);
    this.middle.set(Math.round(this.middle.x / pixel) * pixel, Math.round(this.middle.y / pixel) * pixel, this.middle.z).applyMatrix4(eye);
    this.sun.target.position.copy(this.middle);
    this.sun.position.copy(this.middle).addScaledVector(dir, wide * 2.4);
    const { camera } = this.sun.shadow;
    if (camera.right !== wide) {
      Object.assign(camera, { left: -wide, right: wide, top: wide, bottom: -wide, near: 1, far: wide * 5 });
      camera.updateProjectionMatrix();
      this.sun.shadow.bias = views.length === 1 ? -0.0004 : -0.0012;
      this.sun.shadow.normalBias = views.length === 1 ? 0.05 : 0.3;
    }
  }

  private nearest(looks: CarLook[], place: THREE.Vector3) {
    let best = 0;
    looks.forEach((car, i) => {
      if (place.distanceToSquared(new THREE.Vector3(car.x, car.y, car.z)) < place.distanceToSquared(new THREE.Vector3(looks[best].x, looks[best].y, looks[best].z))) best = i;
    });
    return best;
  }

  /** Draws the world upside down, for the wet road to show. */
  private reflect(camera: THREE.PerspectiveCamera, views: number) {
    const u = this.light.uniforms;
    const isOn = this.track!.road.wet > 0.35 && views <= 2;
    u.uMirrorOn.value = 0;
    if (!isOn) return;
    const { full } = this.picture;
    const wide = Math.max(2, Math.round(full.width * this.quality.mirror));
    const high = Math.max(2, Math.round(full.height * this.quality.mirror));
    if (this.mirror.width !== wide || this.mirror.height !== high) this.mirror.setSize(wide, high);

    // The road is level enough around the camera
    const level = this.roadLevel(camera.position);
    const eye = this.mirrorEye;
    const flip = (v: THREE.Vector3) => v.set(v.x, 2 * level - v.y, v.z);
    const ahead = camera.getWorldDirection(new THREE.Vector3()).add(camera.position);
    const up = new THREE.Vector3(0, 1, 0).applyQuaternion(camera.quaternion);
    eye.position.copy(flip(camera.position.clone()));
    eye.up.set(-up.x, up.y, -up.z);
    eye.lookAt(flip(ahead));
    eye.projectionMatrix.copy(camera.projectionMatrix);
    eye.updateMatrixWorld();
    u.uMirrorMatrix.value.set(0.5, 0, 0, 0.5, 0, 0.5, 0, 0.5, 0, 0, 0.5, 0.5, 0, 0, 0, 1).multiply(eye.projectionMatrix).multiply(eye.matrixWorldInverse);

    const hidden = [this.road.flat, this.land.group, this.marks.mesh, this.weather.mesh].filter((o) => o.visible);
    hidden.forEach((o) => (o.visible = false));
    this.sky.dome.position.copy(eye.position);
    this.renderer.setRenderTarget(this.mirror);
    this.renderer.clear();
    this.renderer.render(this.scene, eye);
    hidden.forEach((o) => (o.visible = true));
    this.sky.dome.position.copy(camera.position);
    u.uMirrorOn.value = 1;
  }

  private roadLevel(place: THREE.Vector3) {
    const cars = this.light.uniforms.uCars.value;
    let best = cars[0];
    for (const car of cars) if (Math.hypot(car.x - place.x, car.z - place.z) < Math.hypot(best.x - place.x, best.z - place.z)) best = car;
    return best.y;
  }

  private throwDust(car: CarLook, seat: number, dt: number) {
    const sin = Math.sin(car.heading);
    const cos = Math.cos(car.heading);
    const rnd = (wide: number) => (Math.random() - 0.5) * wide;
    const isSliding = !car.isAir && (car.slide > 0.35 || car.spin > 0 || (car.isBraking && car.speed > 22));
    const wet = this.track!.road.wet;
    for (const side of [-1, 1]) {
      const x = car.x - sin * 1.28 - cos * 0.86 * side;
      const z = car.z - cos * 1.28 + sin * 0.86 * side;
      this.marks.roll(seat * 2 + (side + 1) / 2, x, car.y + 0.035 - side * 0.86 * Math.sin(car.bank), z, car.heading, isSliding ? Math.min(1, 0.35 + car.slide * 0.6 + car.spin) * (1 - wet * 0.8) : 0);
    }
    const often = (slot: number, rate: number, make: () => void) => {
      const k = seat * 4 + slot;
      this.owed[k] = Math.min(6, this.owed[k] + rate * dt);
      for (; this.owed[k] >= 1; this.owed[k]--) make();
    };
    const share = this.quality.dust / QUALITY.full.dust;
    const [vx, vz] = [sin * car.speed, cos * car.speed];
    const behind = (back: number, wide: number) => ({ x: car.x - sin * back - cos * wide, z: car.z - cos * back + sin * wide });

    if (isSliding && wet < 0.5) {
      often(0, 46 * share * Math.max(car.slide, car.spin > 0 ? 1.3 : 0, 0.4), () => {
        const p = behind(1.4, Math.random() < 0.5 ? -0.86 : 0.86);
        this.dust.add({ ...p, y: car.y + 0.2, vx: vx * 0.24 + rnd(2), vy: 0.5 + Math.random(), vz: vz * 0.24 + rnd(2), life: 0.7 + Math.random() * 0.7, size: 0.4, grow: 4.6, streak: 0, color: SMOKE, alpha: 0.3, fall: -0.3, drag: 1.5 });
      });
    }
    if (wet > 0.35 && car.speed > 12 && !car.isAir) {
      often(1, 60 * share * wet * Math.min(1, car.speed / 45), () => {
        const p = behind(1.6, rnd(1.9));
        this.dust.add({ ...p, y: car.y + 0.15, vx: vx * 0.55 + rnd(3), vy: 1.2 + Math.random() * 2.6, vz: vz * 0.55 + rnd(3), life: 0.35 + Math.random() * 0.45, size: 0.22, grow: 5, streak: 0, color: SPRAY, alpha: 0.17, fall: 4, drag: 1.2 });
      });
    }
    if (car.hurt > 0.25) {
      often(2, 260 * share * car.hurt, () => {
        const a = Math.random() * 6.3;
        this.dust.add({ x: car.x + Math.sin(a), y: car.y + 0.25 + Math.random() * 0.4, z: car.z + Math.cos(a), vx: vx * 0.7 + Math.sin(a) * 6 + rnd(6), vy: 1.5 + Math.random() * 5, vz: vz * 0.7 + Math.cos(a) * 6 + rnd(6), life: 0.25 + Math.random() * 0.45, size: 0.028, grow: 0.5, streak: 0.045, color: SPARK, alpha: 1, fall: 16, drag: 0.6 });
      });
    }
    // The air that a car drags along can be seen, so everybody finds the tow
    if (car.draft > 0.12) {
      often(3, 80 * share * car.draft, () => {
        const a = rnd(3.1);
        const r = 1.1 + Math.random() * 0.7;
        const p = { x: car.x + sin * (6 + Math.random() * 6) - cos * Math.sin(a) * r, z: car.z + cos * (6 + Math.random() * 6) + sin * Math.sin(a) * r };
        this.dust.add({ ...p, y: car.y + 0.25 + Math.cos(a) * r * 0.9, vx: vx * 0.45, vy: 0, vz: vz * 0.45, life: 0.42, size: 0.016, grow: 1, streak: 0.075, color: WIND, alpha: 0.6 * car.draft, fall: 0, drag: 0 });
      });
    }
  }
}
