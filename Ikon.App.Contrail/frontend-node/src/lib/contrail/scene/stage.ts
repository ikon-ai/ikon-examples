import * as THREE from 'three';
import type { World } from '../world';
import { Clouds } from './clouds';
import { Land } from './land';
import { Life } from './life';
import { Light } from './light';
import { Picture } from './picture';
import { Places } from './places';
import { Planes } from './planes';
import { Sea } from './sea';
import { Sky } from './sky';
import { Trails } from './trails';
import { Trees } from './trees';

/** What a machine can draw well: full on a computer, light on a phone. */
export interface Quality {
  pixels: number;
  samples: number;
  /** The size of the picture of the clouds, as a part of the screen, and the steps through them. */
  clouds: number;
  steps: number;
  trees: number;
}

export const QUALITY: Record<'full' | 'light', Quality> = {
  full: { pixels: 1.5, samples: 4, clouds: 0.5, steps: 88, trees: 1 },
  light: { pixels: 1.3, samples: 2, clouds: 0.36, steps: 56, trees: 0.5 },
};

/** The world with the aeroplanes in it. */
export class Stage {
  readonly camera = new THREE.PerspectiveCamera(60, 1, 0.8, 60000);
  readonly light = new Light();
  readonly planes: Planes;
  readonly trails: Trails;
  readonly life: Life;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly land: Land;
  private readonly sea: Sea;
  private readonly sky: Sky;
  private readonly trees: Trees;
  private readonly places: Places;
  private readonly clouds: Clouds;
  private readonly picture: Picture;
  private readonly size = new THREE.Vector2();
  private scale = 1;
  private slowFor = 0;
  private windFrom = 240;
  private windSpeed = 4;

  constructor(private readonly canvas: HTMLCanvasElement, world: World, private readonly quality: Quality) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    // The picture makes its own film colours at the very end
    this.renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
    this.renderer.toneMapping = THREE.NoToneMapping;
    this.land = new Land(world, this.light);
    this.sea = new Sea(this.light, this.land.map);
    this.sky = new Sky(this.light);
    this.trees = new Trees(world, this.land, this.light, quality.trees);
    this.places = new Places(world, this.light);
    this.life = new Life(world, this.light);
    this.planes = new Planes(this.light, (x, z) => world.ground(x, z));
    this.trails = new Trails(this.light, 14000);
    this.clouds = new Clouds(this.light, quality.clouds, quality.steps);
    this.picture = new Picture(this.renderer, quality.samples);
    this.scene.add(this.land.group, this.sea.mesh, this.trees.group, this.places.group, this.life.group, this.planes.group, this.sky.dome);
  }

  resize(width: number, height: number) {
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, this.quality.pixels) * this.scale);
    this.renderer.setSize(width, height, false);
    this.fit();
  }

  setWeather(w: { WindFrom: number; WindSpeed: number; Clouds: number; ShowerX: number; ShowerZ: number; Rain: number }) {
    const u = this.light.uniforms;
    u.uClouds.value = w.Clouds;
    u.uShower.value.set(w.ShowerX, w.ShowerZ, 1500, w.Rain);
    this.windFrom = w.WindFrom;
    this.windSpeed = w.WindSpeed;
  }

  /** How hard it rains at a place, 0 to 1. */
  rainAt(place: THREE.Vector3) {
    const s = this.light.uniforms.uShower.value;
    return s.w * (1 - THREE.MathUtils.smoothstep(Math.hypot(place.x - s.x, place.z - s.y), s.z * 0.45, s.z * 1.15)) * (place.y < 900 ? 1 : 0);
  }

  /** fast: 0 to 1, how much the edges rush past. */
  draw(now: number, dt: number, fast: number, tilt: number) {
    this.light.uniforms.uTime.value = now % 3600;
    this.land.shadow(this.light.uniforms.uSun.value);
    this.places.move(now, this.windFrom, this.windSpeed);
    this.paint(now, fast, tilt);
    this.watchSpeed(dt);
  }

  close() {
    for (const part of [this.land, this.sea, this.sky, this.trees, this.places, this.life, this.planes, this.trails, this.clouds, this.picture, this.light]) part.close();
    this.renderer.dispose();
  }

  private fit() {
    this.renderer.getDrawingBufferSize(this.size);
    this.picture.resize(this.size.x, this.size.y);
    this.clouds.resize(this.size.x, this.size.y);
    this.camera.aspect = this.size.x / this.size.y;
    this.camera.updateProjectionMatrix();
  }

  private paint(now: number, fast: number, tilt: number) {
    const { renderer, picture, camera } = this;
    camera.updateMatrixWorld();
    this.land.see(camera.position);
    this.trees.see(camera.position);
    this.sea.see(camera.position);
    renderer.setRenderTarget(picture.world);
    renderer.render(this.scene, camera);
    const depth = picture.world.depthTexture!;
    this.clouds.draw(renderer, camera, depth);
    picture.layClouds(this.clouds.target);
    renderer.autoClear = false;
    this.trails.show(renderer, camera, now, depth, this.clouds.target, this.size.x, this.size.y);
    renderer.autoClear = true;
    picture.finish(fast, now % 600, this.rainAt(camera.position), tilt, this.light.uniforms.uNight.value);
  }

  /** Draws fewer pixels on a machine that can't keep up. */
  private watchSpeed(dt: number) {
    this.slowFor = dt > 1 / 38 ? this.slowFor + dt : Math.max(0, this.slowFor - dt * 2);
    if (this.slowFor < 1.6 || this.scale < 0.5) return;
    this.slowFor = 0;
    this.scale *= 0.84;
    this.resize(this.canvas.clientWidth, this.canvas.clientHeight);
  }
}
