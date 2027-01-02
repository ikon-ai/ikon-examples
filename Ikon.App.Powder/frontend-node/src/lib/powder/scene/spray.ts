import * as THREE from 'three';
import type { Air } from '../colors';
import type { Mountain } from '../mountain';

/** Powder in the air: soft puffs and fine grains. Each one is thrown once, and the graphics card moves it from there. */
export class Spray {
  readonly mesh: THREE.Points;
  private readonly count: number;
  private readonly place: THREE.BufferAttribute;
  private readonly speed: THREE.BufferAttribute;
  private readonly birth: THREE.BufferAttribute;
  private next = 0;
  private readonly own = { uSnow: { value: new THREE.Color() }, uSize: { value: 600 }, uWind: { value: 0 }, uLight: { value: 1 }, uNoise: { value: null as THREE.Texture | null } };

  constructor(private readonly air: Air, noise: THREE.Texture, count: number) {
    this.count = count;
    this.own.uNoise.value = noise;
    const geometry = new THREE.BufferGeometry();
    this.place = new THREE.BufferAttribute(new Float32Array(count * 3), 3).setUsage(THREE.DynamicDrawUsage);
    this.speed = new THREE.BufferAttribute(new Float32Array(count * 3), 3).setUsage(THREE.DynamicDrawUsage);
    // When it was thrown, how long it lasts, its size, and a random number
    this.birth = new THREE.BufferAttribute(new Float32Array(count * 4).fill(-100), 4).setUsage(THREE.DynamicDrawUsage);
    geometry.setAttribute('position', this.place);
    geometry.setAttribute('speed', this.speed);
    geometry.setAttribute('birth', this.birth);
    this.mesh = new THREE.Points(geometry, new THREE.ShaderMaterial({ transparent: true, depthWrite: false, uniforms: { ...air.uniforms, ...this.own }, vertexShader: VERTEX, fragmentShader: FRAGMENT }));
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 5;
  }

  set({ look, weather }: Mountain) {
    this.own.uSnow.value.set(look.snow);
    this.own.uLight.value = look.light;
    this.own.uWind.value = weather.wind * 3;
  }

  /** height: pixels of the picture. Points are sized in pixels. */
  resize(height: number, fov: number) {
    this.own.uSize.value = height / (2 * Math.tan(THREE.MathUtils.degToRad(fov) / 2));
  }

  /** size: metres for a puff, or less than 0.1 for a grain. */
  throw(x: number, y: number, z: number, vx: number, vy: number, vz: number, life: number, size: number) {
    const i = this.next;
    this.next = (i + 1) % this.count;
    this.place.setXYZ(i, x, y, z);
    this.speed.setXYZ(i, vx, vy, vz);
    this.birth.setXYZW(i, this.air.uniforms.uTime.value, life, size, Math.random());
    this.place.needsUpdate = this.speed.needsUpdate = this.birth.needsUpdate = true;
  }

  close() {
    this.mesh.geometry.dispose();
    (this.mesh.material as THREE.Material).dispose();
  }
}

const VERTEX = /* glsl */ `
attribute vec3 speed;
attribute vec4 birth;
uniform float uTime;
uniform float uSize;
uniform float uWind;
varying float vAge;
varying float vGrain;
varying float vRandom;
varying vec3 vWay;
void main() {
  float t = uTime - birth.x;
  vAge = t / birth.y;
  vRandom = birth.w;
  vGrain = birth.z < 0.1 ? 1.0 : 0.0;
  if (vAge < 0.0 || vAge > 1.0) { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); gl_PointSize = 0.0; return; }
  float drag = mix(3.2, 0.7, vGrain);
  vec3 at = position + speed * (1.0 - exp(-drag * t)) / drag;
  at.y -= mix(0.7, 4.4, vGrain) * t * t;
  at.x += uWind * t * mix(0.5, 0.15, vGrain);
  float size = birth.z * mix(1.0 + 3.0 * sqrt(vAge), 1.0, vGrain);
  vec4 view = viewMatrix * vec4(at, 1.0);
  vWay = at - cameraPosition;
  gl_Position = projectionMatrix * view;
  gl_PointSize = clamp(size * uSize / -view.z, 1.0, 512.0);
}`;

const FRAGMENT = /* glsl */ `
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uShade;
uniform vec3 uHorizon;
uniform vec3 uSnow;
uniform float uLight;
uniform sampler2D uNoise;
varying float vAge;
varying float vGrain;
varying float vRandom;
varying vec3 vWay;
void main() {
  vec2 at = gl_PointCoord - 0.5;
  float r = length(at) * 2.0;
  if (r > 1.0) discard;
  float far = length(vWay);
  float toSun = pow(max(dot(vWay / far, uSunDir), 0.0), 3.0);
  if (vGrain > 0.5) {
    vec3 color = mix(uSnow, uSunColor, 0.35) * (0.8 + 3.2 * toSun * step(0.55, vRandom)) * (0.4 + 0.8 * uLight);
    gl_FragColor = vec4(color, smoothstep(1.0, 0.4, r) * (1.0 - vAge * vAge) * 0.85);
    return;
  }
  // A puff is lit from one side, and glows when the sun is behind it
  float n = texture2D(uNoise, gl_PointCoord * 0.33 + vRandom * 7.0).b;
  float body = smoothstep(0.95, 0.25, r + (n - 0.5) * 2.2);
  float side = clamp(0.55 - at.y * 0.9 + (n - 0.5) * 2.0, 0.0, 1.0);
  vec3 color = mix(mix(uShade, uHorizon, 0.25), mix(uSnow, uSunColor, 0.45) * 1.55, side) * (0.35 + 0.8 * uLight);
  color += uSunColor * toSun * 1.25 * uLight * (0.35 + 0.65 * side);
  float fade = smoothstep(0.0, 0.06, vAge) * pow(1.0 - vAge, 1.5) * smoothstep(2.0, 6.5, far);
  gl_FragColor = vec4(color, body * fade * 0.5);
}`;
