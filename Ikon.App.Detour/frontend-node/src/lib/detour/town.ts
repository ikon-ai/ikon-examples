import * as THREE from 'three';
import { sky, thickenAir, TO_SUN } from './air';
import type { City } from './city';
import { ground, quays, water } from './ground';
import { houses } from './houses';
import { Landmarks } from './landmarks';
import { Life } from './life';
import { LIGHT, SUN } from './look';
import { lamps, market, markings, type Scattered, trees } from './street-things';

const SHADOW = 105; // metres from the middle to the edge of what casts shadows

/** The city as a scene, with its light. */
export class Town {
  readonly scene = new THREE.Scene();
  readonly life: Life;
  readonly material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.78 });
  private readonly sun = new THREE.DirectionalLight(SUN.color, SUN.strength);
  private readonly sky = sky();
  private readonly water;
  private readonly landmarks: Landmarks;
  private readonly scattered: Scattered[];
  private readonly sway = { value: 0 };
  private readonly texel: number;

  constructor(readonly city: City, shadowSize: number) {
    thickenAir();
    const { scene, sun, material } = this;
    scene.fog = new THREE.Fog('#ffffff', 1, 2);
    scene.add(new THREE.HemisphereLight(LIGHT.above, LIGHT.below, LIGHT.strength), sun, sun.target, this.sky);

    sun.castShadow = true;
    sun.shadow.mapSize.setScalar(shadowSize);
    Object.assign(sun.shadow.camera, { left: -SHADOW, right: SHADOW, top: SHADOW, bottom: -SHADOW, near: 10, far: 620 });
    sun.shadow.bias = -0.0006;
    sun.shadow.normalBias = 0.12;
    sun.shadow.radius = shadowSize > 2000 ? 2 : 1.1;
    this.texel = (SHADOW * 2) / shadowSize;

    this.water = water(city);
    this.landmarks = new Landmarks(city, material);
    this.life = new Life(city, material);
    this.scattered = [trees(city, this.sway), ...lamps(city, material)];
    scene.add(ground(city), quays(city, material), this.water, houses(city), markings(city), market(city, material), this.landmarks.group, this.life.group, ...this.scattered.map((s) => s.group));
    // Nothing of the city itself moves, so its places are worked out once
    scene.updateMatrixWorld(true);
  }

  /** Moves the light and everything that lives, around where the rider is. */
  move(seconds: number, dt: number, me: { x: number; y: number; heading: number; alt: number }, camera: THREE.Camera) {
    this.life.move(seconds, dt, me);
    this.landmarks.move(seconds);
    this.sway.value = seconds;
    this.water.material.uniforms.time.value = seconds;
    (this.sky.material as THREE.ShaderMaterial).uniforms.time.value = seconds;
    this.sky.position.copy(camera.position);
    this.scattered.forEach((s) => s.near(me.x, me.y));

    // Most of the shadow's picture is spent ahead of the rider. It moves in steps of its own dots, so that edges do not crawl
    const { target } = this.sun;
    target.position.set(me.x + Math.sin(me.heading) * SHADOW * 0.55, me.alt, -me.y - Math.cos(me.heading) * SHADOW * 0.55);
    this.side.crossVectors(this.up, TO_SUN).normalize();
    this.over.crossVectors(TO_SUN, this.side);
    for (const axis of [this.side, this.over]) {
      const d = target.position.dot(axis);
      target.position.addScaledVector(axis, Math.round(d / this.texel) * this.texel - d);
    }
    this.sun.position.copy(target.position).addScaledVector(TO_SUN, 330);
    target.updateMatrixWorld();
  }

  private readonly up = new THREE.Vector3(0, 1, 0);
  private readonly side = new THREE.Vector3();
  private readonly over = new THREE.Vector3();
}
