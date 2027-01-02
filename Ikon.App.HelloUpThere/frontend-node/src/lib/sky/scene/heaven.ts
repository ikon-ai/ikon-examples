import * as THREE from 'three';
import { godColor, type Hour } from '../colors';
import { RADIUS, randomFrom } from '../ground';
import { air } from './clay';

const FAR = 90;

export interface LitStar {
  id: number;
  at: THREE.Vector3;
  color: number;
}

/** Everything behind the world: the colours of the air, clouds far off, the sun, the moon and the stars that gods lit. */
export class Heaven {
  readonly group = new THREE.Group();
  private readonly uniforms = {
    uTop: { value: new THREE.Color() },
    uMiddle: { value: new THREE.Color() },
    uLow: { value: new THREE.Color() },
    uSunTint: { value: new THREE.Color() },
    uUp: { value: new THREE.Vector3(0, 1, 0) },
    uTime: air.uTime,
    uNight: air.uNight,
    uSun: air.uSun,
  };
  private readonly rim = { uTint: { value: new THREE.Color() }, uSun: air.uSun };
  private readonly dome: THREE.Mesh;
  private readonly halo: THREE.Mesh;
  private readonly lit: THREE.Points;
  private readonly litUniforms = { uTime: air.uTime, uNight: air.uNight, uSize: { value: 1 } };
  private readonly born = new Map<number, number>();
  private stars: LitStar[] = [];

  constructor() {
    this.dome = new THREE.Mesh(
      new THREE.SphereGeometry(FAR, 48, 32),
      new THREE.ShaderMaterial({ uniforms: this.uniforms, vertexShader: DOME_VERTEX, fragmentShader: DOME, side: THREE.BackSide, depthWrite: false, depthTest: false }),
    );
    this.dome.renderOrder = -10;
    this.halo = new THREE.Mesh(
      new THREE.SphereGeometry(RADIUS * 1.32, 64, 48),
      new THREE.ShaderMaterial({ uniforms: this.rim, vertexShader: HALO_VERTEX, fragmentShader: HALO, side: THREE.BackSide, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }),
    );
    this.halo.renderOrder = -5;
    this.lit = new THREE.Points(
      new THREE.BufferGeometry(),
      new THREE.ShaderMaterial({ uniforms: this.litUniforms, vertexShader: STAR_VERTEX, fragmentShader: STAR, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }),
    );
    this.lit.frustumCulled = false;
    this.lit.renderOrder = -8;
    this.group.add(this.dome, this.halo, this.lit);
  }

  resize(height: number) {
    this.litUniforms.uSize.value = height;
  }

  setStars(stars: LitStar[], isFirst: boolean) {
    this.stars = stars;
    for (const s of stars) if (!this.born.has(s.id)) this.born.set(s.id, isFirst ? -99 : air.uTime.value);
    const random = randomFrom(5);
    const g = this.lit.geometry;
    g.setAttribute('position', new THREE.Float32BufferAttribute(stars.flatMap((s) => s.at.clone().multiplyScalar(FAR * 0.8).toArray()), 3));
    g.setAttribute('color', new THREE.Float32BufferAttribute(stars.flatMap((s) => new THREE.Color(godColor(s.color)).toArray()), 3));
    g.setAttribute('born', new THREE.Float32BufferAttribute(stars.flatMap((s) => [this.born.get(s.id)!, random() * 6.28]), 2));
  }

  get starCount() {
    return this.stars.length;
  }

  follow(hour: Hour, camera: THREE.Camera) {
    this.uniforms.uTop.value.copy(hour.top);
    this.uniforms.uMiddle.value.copy(hour.middle);
    this.uniforms.uLow.value.copy(hour.low);
    this.uniforms.uSunTint.value.copy(hour.sun);
    this.uniforms.uUp.value.set(0, 1, 0).applyQuaternion(camera.quaternion);
    this.rim.uTint.value.copy(hour.middle).lerp(hour.low, 0.35);
    this.dome.position.copy(camera.position);
  }

  close() {
    for (const mesh of [this.dome, this.halo, this.lit]) {
      mesh.geometry.dispose();
      (mesh.material as THREE.Material).dispose();
    }
  }
}

const NOISE = /* glsl */ `
float h3(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float n3(vec3 x) {
  vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(mix(h3(i), h3(i + vec3(1,0,0)), f.x), mix(h3(i + vec3(0,1,0)), h3(i + vec3(1,1,0)), f.x), f.y),
             mix(mix(h3(i + vec3(0,0,1)), h3(i + vec3(1,0,1)), f.x), mix(h3(i + vec3(0,1,1)), h3(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float cloud(vec3 p) { return n3(p) * 0.5 + n3(p * 2.1 + 3.0) * 0.27 + n3(p * 4.3 + 8.0) * 0.15 + n3(p * 8.9) * 0.08; }`;

const DOME_VERTEX = /* glsl */ `
varying vec3 vWay;
void main() { vWay = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`;

const DOME = /* glsl */ `
varying vec3 vWay;
uniform vec3 uTop; uniform vec3 uMiddle; uniform vec3 uLow; uniform vec3 uSunTint; uniform vec3 uUp; uniform vec3 uSun;
uniform float uTime; uniform float uNight;
${NOISE}
void main() {
  vec3 way = normalize(vWay);
  float up = dot(way, uUp) * 1.55;
  vec3 c = mix(uMiddle, uTop, smoothstep(0.02, 0.62, up));
  c = mix(c, uLow, smoothstep(0.08, -0.55, up));
  // Banks of cloud far away, lit from the side of the sun
  vec3 q = way * vec3(2.6, 5.2, 2.6) + vec3(uTime * 0.006, 0.0, 0.0);
  float bank = smoothstep(0.50, 0.74, cloud(q));
  float thick = smoothstep(0.50, 0.80, cloud(q + uSun * 0.22));
  vec3 puff = mix(mix(uLow, vec3(1.0), 0.45), mix(uMiddle, uTop, 0.45), thick);
  c = mix(c, puff, bank * mix(0.62, 0.34, uNight));
  float sun = max(0.0, dot(way, uSun));
  c += uSunTint * (pow(sun, 900.0) * 9.0 + pow(sun, 60.0) * 0.5 + pow(sun, 8.0) * 0.16) * (1.0 - 0.25 * bank);
  // The moon stands across from the sun
  vec3 moonAt = normalize(-uSun + vec3(0.35, 0.5, 0.0));
  float moon = dot(way, moonAt);
  float face = smoothstep(0.9995, 0.99958, moon) * (1.0 - 0.7 * bank);
  c = mix(c, vec3(1.02, 0.97, 0.86) * (0.86 + 0.2 * n3(way * 90.0)), face * uNight);
  c += vec3(0.55, 0.6, 1.0) * pow(max(0.0, moon), 260.0) * 0.16 * uNight;
  // The small stars that were always there
  vec3 g = way * 78.0;
  vec3 cell = floor(g);
  float pick = h3(cell + 0.5);
  float spot = length(fract(g) - 0.5 - (vec3(h3(cell + 1.0), h3(cell + 2.0), h3(cell + 3.0)) - 0.5) * 0.5);
  c += vec3(0.95, 0.93, 1.0) * step(0.955, pick) * smoothstep(0.17, 0.02, spot) * (0.6 + 0.4 * sin(uTime * 1.6 + pick * 900.0)) * uNight * (1.0 - bank) * 1.3;
  gl_FragColor = vec4(c, 1.0);
}`;

const HALO_VERTEX = /* glsl */ `
varying vec3 vNormalIn; varying vec3 vEye; varying vec3 vAt;
void main() { vec4 p = modelMatrix * vec4(position, 1.0); vAt = normalize(p.xyz); vNormalIn = normalize(position); vEye = normalize(cameraPosition - p.xyz); gl_Position = projectionMatrix * viewMatrix * p; }`;

const HALO = /* glsl */ `
varying vec3 vNormalIn; varying vec3 vEye; varying vec3 vAt;
uniform vec3 uTint; uniform vec3 uSun;
void main() {
  float across = clamp(-dot(vNormalIn, vEye), 0.0, 1.0);
  float thick = pow(across, 3.2) * 1.5;
  float lit = 0.25 + 0.75 * smoothstep(-0.5, 0.6, dot(vAt, uSun));
  gl_FragColor = vec4(uTint * thick * lit * 0.85, 1.0);
}`;

const STAR_VERTEX = /* glsl */ `
attribute vec2 born; attribute vec3 color;
varying vec3 vColor; varying float vLoud;
uniform float uTime; uniform float uNight; uniform float uSize;
void main() {
  vColor = color;
  float age = uTime - born.x;
  float flash = 1.0 + 5.0 * exp(-age * 1.4) * step(0.0, age);
  vLoud = (mix(0.5, 1.0, uNight) + 0.18 * sin(uTime * 1.3 + born.y)) * flash;
  gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
  gl_PointSize = uSize * 0.05 * (0.8 + 0.2 * flash);
}`;

const STAR = /* glsl */ `
varying vec3 vColor; varying float vLoud;
void main() {
  vec2 p = gl_PointCoord * 2.0 - 1.0;
  float d = length(p);
  float core = smoothstep(0.15, 0.02, d) * 2.6;
  float glow = pow(max(0.0, 1.0 - d), 3.0) * 0.55;
  float rays = max(0.0, 1.0 - abs(p.x) * 16.0) * max(0.0, 1.0 - abs(p.y)) + max(0.0, 1.0 - abs(p.y) * 16.0) * max(0.0, 1.0 - abs(p.x));
  gl_FragColor = vec4((vColor * (glow + rays * 0.6) + mix(vColor, vec3(1.0), 0.6) * core) * vLoud, 1.0);
}`;
