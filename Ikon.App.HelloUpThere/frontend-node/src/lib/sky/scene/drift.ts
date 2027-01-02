import * as THREE from 'three';
import type { Drifter, Grazer } from '../../../generated/protocol/sky-beat';
import { godColor } from '../colors';
import { type Ground, RADIUS, randomFrom } from '../ground';
import { type Solid, walkAround } from './people';
import { air, lump, merge, part } from './clay';

/** How high the clouds are above the sea. */
export const CLOUD_HEIGHT = 2.9;
const PUFFS = 9;
const DROPS = 70;
const UP = new THREE.Vector3(0, 1, 0);

interface CloudShown {
  group: THREE.Group;
  want: THREE.Vector3;
  dir: THREE.Vector3;
  dark: number;
  rains: boolean;
  tint: THREE.Color;
  material: THREE.ShaderMaterial;
  rain: THREE.LineSegments;
  size: number;
  isLeaving: boolean;
}

/** Clouds of cotton, with the rain that falls from some of them. */
export class Clouds {
  readonly group = new THREE.Group();
  readonly all = new Map<number, CloudShown>();
  private readonly puffs: THREE.BufferGeometry[];
  private readonly drops: THREE.BufferGeometry;
  private readonly water = new THREE.ShaderMaterial({ uniforms: { uTime: air.uTime }, vertexShader: RAIN_VERTEX, fragmentShader: RAIN, transparent: true, depthWrite: false });
  private readonly cast = new THREE.MeshBasicMaterial({ colorWrite: false, depthWrite: false });
  private readonly front = new THREE.MeshBasicMaterial({ colorWrite: false, transparent: true, polygonOffset: true, polygonOffsetFactor: 1.5, polygonOffsetUnits: 6 });

  constructor() {
    this.puffs = [1, 2, 3].map((seed) => {
      const random = randomFrom(seed * 77);
      const parts: THREE.BufferGeometry[] = [];
      for (let i = 0; i < PUFFS; i++) {
        const a = i * 2.4;
        const out = 0.16 * i ** 0.75;
        const r = 0.46 - 0.03 * i + random() * 0.09;
        parts.push(new THREE.IcosahedronGeometry(r, 5).translate(Math.cos(a) * out * 1.75, r * 0.52 - 0.16 + random() * 0.09, Math.sin(a) * out));
      }
      return merge(parts);
    });
    const random = randomFrom(9);
    const place: number[] = [];
    const seeds: number[] = [];
    for (let i = 0; i < DROPS; i++) {
      const a = random() * 6.283;
      const out = Math.sqrt(random());
      const [x, z, s] = [Math.cos(a) * out * 1.05, Math.sin(a) * out * 0.8, random()];
      place.push(x, 0, z, x, 1, z);
      seeds.push(s, 0, s, 1);
    }
    this.drops = new THREE.BufferGeometry();
    this.drops.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
    this.drops.setAttribute('seed', new THREE.Float32BufferAttribute(seeds, 2));
  }

  set(drifters: Drifter[]) {
    const there = new Set(drifters.map((d) => d.Id));
    this.all.forEach((c, id) => (c.isLeaving = !there.has(id)));
    for (const d of drifters) {
      let cloud = this.all.get(d.Id);
      if (!cloud) {
        cloud = this.make(d);
        this.all.set(d.Id, cloud);
      }
      cloud.want.set(d.X, d.Y, d.Z).normalize();
      cloud.rains = d.Rains;
      if (d.Color >= 0) cloud.tint.set(godColor(d.Color));
    }
  }

  draw(dt: number, sun: THREE.Color, soft: THREE.Color, camera: THREE.Vector3, focus: THREE.Vector3) {
    const line = new THREE.Line3(camera, focus);
    const nearest = new THREE.Vector3();
    for (const [id, c] of this.all) {
      c.dir.lerp(c.want, Math.min(1, dt * 7)).normalize();
      c.group.position.copy(c.dir).multiplyScalar(RADIUS + CLOUD_HEIGHT + 0.08 * Math.sin(air.uTime.value * 0.6 + id));
      c.group.quaternion.setFromUnitVectors(UP, c.dir);
      c.dark += ((c.rains ? 1 : 0) - c.dark) * Math.min(1, dt * 1.6);
      c.size += ((c.isLeaving ? 0 : 1) - c.size) * Math.min(1, dt * 2.6);
      c.group.scale.setScalar(Math.max(0.001, c.size) * (0.86 + (id % 4) * 0.08));
      c.material.uniforms.uDark.value = c.dark;
      // A cloud between the eye and what it looks at lets the view through
      const off = line.closestPointToPoint(c.group.position, true, nearest).distanceTo(c.group.position);
      c.material.uniforms.uClear.value = 1 - THREE.MathUtils.smoothstep(off, 1.1, 2.6);
      c.material.uniforms.uSunColor.value.copy(sun);
      c.material.uniforms.uSoft.value.copy(soft);
      c.rain.visible = c.rains && c.size > 0.5;
      if (c.isLeaving && c.size < 0.02) {
        this.group.remove(c.group);
        c.material.dispose();
        this.all.delete(id);
      }
    }
  }

  close() {
    [...this.puffs, this.drops, this.water, this.cast, this.front].forEach((x) => x.dispose());
    this.all.forEach((c) => c.material.dispose());
  }

  private make(d: Drifter): CloudShown {
    const material = new THREE.ShaderMaterial({
      uniforms: { uSun: air.uSun, uSunColor: { value: new THREE.Color() }, uSoft: { value: new THREE.Color() }, uDark: { value: 0 }, uClear: { value: 0 }, uTint: { value: new THREE.Color('#ffffff') }, uOwn: { value: d.Color >= 0 ? 0.42 : 0 } },
      vertexShader: PUFF_VERTEX,
      fragmentShader: PUFF,
      transparent: true,
    });
    const mesh = new THREE.Mesh(this.puffs[d.Id % this.puffs.length], material);
    mesh.renderOrder = 4;
    // Marks the front of the cloud first, so that nobody sees the balls inside it
    const front = new THREE.Mesh(mesh.geometry, this.front);
    front.renderOrder = 3.5;
    const rain = new THREE.LineSegments(this.drops, this.water);
    rain.scale.y = CLOUD_HEIGHT;
    rain.renderOrder = 3;
    // The soft shape throws no shadow, so a plain one that nobody sees does it
    const shade = new THREE.Mesh(mesh.geometry, this.cast);
    shade.castShadow = true;
    const group = new THREE.Group();
    group.add(front, mesh, rain, shade);
    this.group.add(group);
    const dir = new THREE.Vector3(d.X, d.Y, d.Z).normalize();
    return { group, want: dir.clone(), dir, dark: 0, rains: false, tint: material.uniforms.uTint.value as THREE.Color, material, rain, size: 0.02, isLeaving: false };
  }
}

/** The sheep, which hop from place to place. */
export class Flock {
  readonly group = new THREE.Group();
  readonly all = new Map<number, { group: THREE.Group; want: THREE.Vector3; dir: THREE.Vector3; face: THREE.Vector3; held: boolean; high: number }>();
  private readonly shape: THREE.BufferGeometry;

  constructor(private readonly material: THREE.Material, private readonly ground: Ground) {
    const r = randomFrom(6);
    const ball = (s: number, x: number, y: number, z: number) => new THREE.SphereGeometry(s, 10, 8).translate(x, y, z);
    this.shape = merge([
      ...Array.from({ length: 11 }, (_, i) => part(lump(0.105, 1, 0.08, r).translate(Math.cos(i * 2.4) * 0.09, 0.22 + 0.06 * Math.sin(i * 1.7), -0.03 + Math.sin(i * 2.4) * 0.14), '#e2d3cc', '#fffaf2')),
      part(ball(0.068, 0, 0.26, 0.2).scale(1, 1, 1), '#4b3a50', '#6d5670'),
      ...[-1, 1].flatMap((s) => [
        part(new THREE.SphereGeometry(0.03, 7, 5).scale(1.5, 0.6, 0.8).translate(s * 0.08, 0.285, 0.18), '#4b3a50'),
        part(ball(0.011, s * 0.032, 0.275, 0.258), '#ffffff', '#ffffff', 0.2),
        ...[-0.1, 0.08].map((z) => part(new THREE.CylinderGeometry(0.018, 0.016, 0.14, 6).translate(s * 0.065, 0.06, z), '#4b3a50')),
      ]),
    ]);
  }

  set(grazers: Grazer[]) {
    for (const g of grazers) {
      let sheep = this.all.get(g.Id);
      if (!sheep) {
        const mesh = new THREE.Mesh(this.shape, this.material);
        mesh.castShadow = mesh.receiveShadow = true;
        const group = new THREE.Group();
        group.add(mesh);
        const dir = new THREE.Vector3(g.X, g.Y, g.Z).normalize();
        sheep = { group, want: dir.clone(), dir, face: new THREE.Vector3(1, 0, 0), held: false, high: 0 };
        this.all.set(g.Id, sheep);
        this.group.add(group);
      }
      sheep.want.set(g.X, g.Y, g.Z).normalize();
      sheep.held = g.Held;
    }
  }

  draw(time: number, dt: number, solid: Solid[]) {
    for (const [id, s] of this.all) {
      const before = s.dir.clone();
      const goal = s.want.clone();
      if (!s.held) walkAround(goal, solid);
      s.dir.lerp(goal, Math.min(1, dt * (s.held ? 12 : 5))).normalize();
      const went = before.angleTo(s.dir) * RADIUS;
      if (went > 0.0008) s.face.lerp(s.dir.clone().sub(before).normalize(), Math.min(1, dt * 6));
      s.face.addScaledVector(s.dir, -s.face.dot(s.dir)).normalize();
      s.group.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(s.dir, s.face), s.dir, s.face));
      s.high += ((s.held ? 1.5 : went > 0.0008 ? 0.09 * Math.abs(Math.sin(time * 9 + id)) : 0) - s.high) * Math.min(1, dt * 9);
      this.ground.at(s.dir, s.group.position, s.high);
      s.group.rotateZ(s.held ? 0.25 * Math.sin(time * 9) : 0);
    }
  }

  close() {
    this.shape.dispose();
  }
}

const PUFF_VERTEX = /* glsl */ `
varying vec3 vN; varying vec3 vEye; varying float vUp;
void main() {
  vec4 p = modelMatrix * vec4(position, 1.0);
  vN = normalize(mat3(modelMatrix) * normal);
  vEye = normalize(cameraPosition - p.xyz);
  vUp = position.y;
  gl_Position = projectionMatrix * viewMatrix * p;
}`;

const PUFF = /* glsl */ `
varying vec3 vN; varying vec3 vEye; varying float vUp;
uniform vec3 uSun; uniform vec3 uSunColor; uniform vec3 uSoft; uniform vec3 uTint; uniform float uDark; uniform float uOwn; uniform float uClear;
void main() {
  vec3 n = normalize(vN);
  float wrap = smoothstep(-0.55, 0.9, dot(n, uSun));
  vec3 base = mix(mix(vec3(1.0), vec3(0.62, 0.76, 1.0), uDark), uTint, uOwn * (1.0 - 0.55 * uDark));
  vec3 c = base * (uSoft * mix(0.75, 0.42, uDark) + uSunColor * wrap * mix(0.86, 0.36, uDark));
  c *= mix(0.86, 1.06, smoothstep(-0.2, 0.55, vUp));
  c += base * uSunColor * pow(1.0 - abs(dot(n, vEye)), 2.0) * 0.18;
  float a = smoothstep(0.04, 0.5, abs(dot(n, vEye)));
  gl_FragColor = vec4(c, a * mix(0.95, 0.42, uClear));
}`;

const RAIN_VERTEX = /* glsl */ `
attribute vec2 seed;
varying float vFade;
uniform float uTime;
void main() {
  float fall = fract(seed.x * 7.0 - uTime * (0.75 + seed.x * 0.35));
  float y = -fall - (1.0 - seed.y) * 0.085;
  vFade = smoothstep(0.0, 0.12, fall) * smoothstep(1.0, 0.93, fall) * seed.y;
  gl_Position = projectionMatrix * modelViewMatrix * vec4(position.x, y, position.z, 1.0);
}`;

const RAIN = /* glsl */ `
varying float vFade;
void main() { gl_FragColor = vec4(0.80, 0.93, 1.0, vFade * 0.75); }`;
