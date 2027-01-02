import * as THREE from 'three';
import { RADIUS } from '../ground';
import { air } from './clay';

const MOST = 1400;

interface Throw {
  at: THREE.Vector3;
  way: THREE.Vector3;
  color: THREE.Color;
  size: number;
  life: number;
  /** How fast it falls to the ground. Below 0 it rises. */
  weight: number;
  /** 0 is a soft puff and 1 a light. */
  light: number;
}

/** Smoke, sparks, splashes and fireflies: many small round pictures that fly for a while. */
export class Effects {
  readonly mesh: THREE.Points;
  private readonly place = new Float32Array(MOST * 3);
  private readonly way = new Float32Array(MOST * 3);
  private readonly color = new Float32Array(MOST * 3);
  private readonly look = new Float32Array(MOST * 4);
  private readonly weight = new Float32Array(MOST);
  private next = 0;
  private readonly uniforms = { uSize: { value: 600 }, uSoft: { value: new THREE.Color('#ffffff') } };

  constructor() {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(this.place, 3).setUsage(THREE.DynamicDrawUsage));
    g.setAttribute('color', new THREE.BufferAttribute(this.color, 3).setUsage(THREE.DynamicDrawUsage));
    g.setAttribute('look', new THREE.BufferAttribute(this.look, 4).setUsage(THREE.DynamicDrawUsage));
    this.mesh = new THREE.Points(
      g,
      new THREE.ShaderMaterial({ uniforms: this.uniforms, vertexShader: VERTEX, fragmentShader: FRAGMENT, transparent: true, depthWrite: false, blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor }),
    );
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 6;
  }

  resize(height: number, fov: number) {
    this.uniforms.uSize.value = height / (2 * Math.tan((fov * Math.PI) / 360));
  }

  throw(t: Throw) {
    const i = this.next;
    this.next = (i + 1) % MOST;
    t.at.toArray(this.place, i * 3);
    t.way.toArray(this.way, i * 3);
    t.color.toArray(this.color, i * 3);
    this.look.set([t.size, 0, t.life, t.light], i * 4);
    this.weight[i] = t.weight;
  }

  /** Something bursts out from a place on the ground. */
  burst(dir: THREE.Vector3, at: THREE.Vector3, color: THREE.ColorRepresentation, count: number, options: { fast?: number; size?: number; life?: number; weight?: number; light?: number; up?: number } = {}) {
    const { fast = 1, size = 0.06, life = 1, weight = 2.4, light = 0, up = 1 } = options;
    const c = new THREE.Color(color);
    for (let i = 0; i < count; i++) {
      const way = new THREE.Vector3(Math.random() - 0.5, Math.random() - 0.5, Math.random() - 0.5).normalize().multiplyScalar(fast * (0.3 + Math.random() * 0.7));
      way.addScaledVector(dir, Math.max(0, -way.dot(dir)) * 1.6 + up * (0.4 + Math.random()));
      this.throw({ at: at.clone().addScaledVector(way, 0.05), way, color: c.clone().offsetHSL((Math.random() - 0.5) * 0.04, 0, (Math.random() - 0.5) * 0.1), size: size * (0.6 + Math.random() * 0.9), life: life * (0.6 + Math.random() * 0.7), weight, light });
    }
  }

  draw(dt: number, soft: THREE.Color) {
    this.uniforms.uSoft.value.copy(soft);
    for (let i = 0; i < MOST; i++) {
      const life = this.look[i * 4 + 2];
      if (life <= 0) continue;
      const age = (this.look[i * 4 + 1] += dt);
      if (age > life) {
        this.look[i * 4 + 2] = 0;
        continue;
      }
      const j = i * 3;
      const far = Math.hypot(this.place[j], this.place[j + 1], this.place[j + 2]);
      const pull = (this.weight[i] * dt) / far;
      const drag = 1 - Math.min(0.9, dt * (this.weight[i] > 1 ? 0.4 : 1.1));
      for (let k = 0; k < 3; k++) {
        this.way[j + k] = (this.way[j + k] - this.place[j + k] * pull) * drag;
        this.place[j + k] += this.way[j + k] * dt;
      }
      if (far < RADIUS - 0.05 && this.weight[i] > 0) this.look[i * 4 + 2] = 0;
    }
    const g = this.mesh.geometry;
    for (const key of ['position', 'color', 'look']) g.getAttribute(key).needsUpdate = true;
  }

  close() {
    this.mesh.geometry.dispose();
    (this.mesh.material as THREE.Material).dispose();
  }
}

const VERTEX = /* glsl */ `
attribute vec4 look; attribute vec3 color;
varying vec3 vColor; varying float vAlpha; varying float vLight;
uniform float uSize;
void main() {
  float t = look.y / max(0.001, look.z);
  vColor = color; vLight = look.w;
  vAlpha = look.z <= 0.0 ? 0.0 : smoothstep(0.0, 0.12, t) * (1.0 - smoothstep(0.45, 1.0, t));
  vec4 p = modelViewMatrix * vec4(position, 1.0);
  gl_Position = projectionMatrix * p;
  gl_PointSize = look.z <= 0.0 ? 0.0 : look.x * (1.0 + (1.0 - vLight) * t * 1.6) * uSize / -p.z * 2.0;
}`;

const FRAGMENT = /* glsl */ `
varying vec3 vColor; varying float vAlpha; varying float vLight;
uniform vec3 uSoft;
void main() {
  float d = length(gl_PointCoord * 2.0 - 1.0);
  float a = mix(smoothstep(1.0, 0.1, d) * 0.6, pow(max(0.0, 1.0 - d), 2.2) * 1.5, vLight) * vAlpha;
  vec3 c = mix(vColor * mix(uSoft, vec3(1.0), 0.45), vColor * 2.4, vLight);
  gl_FragColor = vec4(c * a, a * (1.0 - vLight * 0.85));
}`;

/** The flames of the village fire. */
export class Flames {
  readonly group = new THREE.Group();
  readonly light = new THREE.PointLight('#ff9a4a', 0, 7, 1.6);
  private readonly sheet: THREE.Mesh;

  constructor(place: THREE.Vector3, dir: THREE.Vector3) {
    this.sheet = new THREE.Mesh(new THREE.PlaneGeometry(0.5, 0.66).translate(0, 0.33, 0), new THREE.ShaderMaterial({ uniforms: { uTime: air.uTime, uNight: air.uNight }, vertexShader: FLAME_VERTEX, fragmentShader: FLAME, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide }));
    this.sheet.renderOrder = 5;
    this.group.position.copy(place);
    this.group.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), dir);
    this.light.position.set(0, 0.7, 0);
    this.group.add(this.sheet, this.light);
  }

  draw(time: number, night: number, camera: THREE.Vector3) {
    const local = this.group.worldToLocal(camera.clone());
    this.sheet.rotation.y = Math.atan2(local.x, local.z);
    this.light.intensity = (0.8 + 5.5 * night) * (0.86 + 0.09 * Math.sin(time * 11) + 0.07 * Math.sin(time * 17.3));
  }

  close() {
    this.sheet.geometry.dispose();
    (this.sheet.material as THREE.Material).dispose();
    this.light.dispose();
  }
}

const FLAME_VERTEX = /* glsl */ `varying vec2 vUv; void main() { vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`;

const FLAME = /* glsl */ `
varying vec2 vUv; uniform float uTime; uniform float uNight;
float h(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
float n(vec2 p) { vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void main() {
  vec2 p = vec2(vUv.x * 2.0 - 1.0, vUv.y);
  float wild = n(vec2(p.x * 3.0, p.y * 3.0 - uTime * 2.6)) * 0.6 + n(vec2(p.x * 6.0 + 4.0, p.y * 6.0 - uTime * 4.4)) * 0.4;
  p.x += (wild - 0.5) * 0.75 * p.y;
  float wide = 0.62 * pow(1.0 - p.y, 0.75) * smoothstep(-0.05, 0.16, p.y);
  float body = smoothstep(wide, wide * 0.25, abs(p.x) + (wild - 0.5) * 0.24);
  vec3 c = mix(vec3(1.25, 0.26, 0.04), vec3(1.7, 0.85, 0.2), smoothstep(0.35, 1.0, body) * (1.0 - p.y * 0.7));
  gl_FragColor = vec4(c * body * mix(0.55, 1.1, uNight), 1.0);
}`;

interface Beam {
  mesh: THREE.Mesh;
  until: number;
  who: number;
}

/** A shaft of a god's light on whoever is spoken to, and the soft spots where the gods' hands are. */
export class Beams {
  readonly group = new THREE.Group();
  private readonly beams: Beam[] = [];
  private readonly shape = new THREE.CylinderGeometry(0.34, 0.62, 5, 28, 1, true).translate(0, 2.4, 0);

  shine(who: number, color: string, seconds: number) {
    const material = new THREE.ShaderMaterial({ uniforms: { uTint: { value: new THREE.Color(color) }, uLoud: { value: 0 }, uTime: air.uTime }, vertexShader: BEAM_VERTEX, fragmentShader: BEAM, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide });
    const mesh = new THREE.Mesh(this.shape, material);
    mesh.renderOrder = 7;
    this.beams.push({ mesh, until: air.uTime.value + seconds, who });
    this.group.add(mesh);
  }

  draw(dt: number, placeOf: (who: number) => { place: THREE.Vector3; dir: THREE.Vector3 } | null) {
    for (const b of [...this.beams]) {
      const uniforms = (b.mesh.material as THREE.ShaderMaterial).uniforms;
      const on = air.uTime.value < b.until ? 1 : 0;
      uniforms.uLoud.value += (on - uniforms.uLoud.value) * Math.min(1, dt * (on ? 6 : 2.2));
      const at = placeOf(b.who);
      if (at) {
        b.mesh.position.copy(at.place);
        b.mesh.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), at.dir);
      }
      if (!on && uniforms.uLoud.value < 0.02) {
        this.group.remove(b.mesh);
        (b.mesh.material as THREE.Material).dispose();
        this.beams.splice(this.beams.indexOf(b), 1);
      }
    }
  }

  close() {
    this.shape.dispose();
    this.beams.forEach((b) => (b.mesh.material as THREE.Material).dispose());
  }
}

const BEAM_VERTEX = /* glsl */ `
varying vec2 vUv; varying vec3 vN; varying vec3 vEye;
void main() { vUv = uv; vec4 p = modelMatrix * vec4(position, 1.0); vN = normalize(mat3(modelMatrix) * normal); vEye = normalize(cameraPosition - p.xyz); gl_Position = projectionMatrix * viewMatrix * p; }`;

const BEAM = /* glsl */ `
varying vec2 vUv; varying vec3 vN; varying vec3 vEye;
uniform vec3 uTint; uniform float uLoud; uniform float uTime;
void main() {
  float soft = pow(abs(dot(normalize(vN), normalize(vEye))), 1.6);
  float dust = 0.85 + 0.15 * sin(vUv.x * 40.0 + uTime) * sin(vUv.y * 14.0 - uTime * 1.4);
  gl_FragColor = vec4(uTint * soft * (1.0 - vUv.y) * uLoud * dust * 0.62, 1.0);
}`;
