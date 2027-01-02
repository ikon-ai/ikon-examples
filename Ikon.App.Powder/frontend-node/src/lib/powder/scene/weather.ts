import * as THREE from 'three';
import type { Air } from '../colors';
import type { Mountain, WeatherKind } from '../mountain';

const BOX = 56;

interface Kind {
  size: number;
  fall: number;
  drift: number;
  colors: (mountain: Mountain) => string[];
  glow: number;
  count: number;
}

const KINDS: Record<Exclude<WeatherKind, 'clear'>, Kind> = {
  snow: { size: 0.055, fall: 1.5, drift: 0.7, colors: () => ['#ffffff'], glow: 0, count: 1 },
  embers: { size: 0.06, fall: -0.9, drift: 1.6, colors: ({ look }) => [look.glow, '#ffc46b'], glow: 5, count: 0.45 },
  petals: { size: 0.13, fall: 1, drift: 1.5, colors: ({ trees, look }) => [trees.color, '#ffffff', look.accent, '#ffd35c'], glow: 0, count: 0.5 },
  fireflies: { size: 0.075, fall: 0, drift: 1.4, colors: () => ['#fff0a0', '#c8ff9a'], glow: 4, count: 0.22 },
};

/** What falls or floats around the eye. It goes round and round in a box that moves with the camera. */
export class Weather {
  readonly mesh: THREE.Points;
  private readonly own = {
    uSize: { value: 600 },
    uFall: { value: 1 },
    uDrift: { value: 1 },
    uWind: { value: 0 },
    uGrain: { value: 0.05 },
    uGlow: { value: 0 },
    uKind: { value: 0 },
    uLight: { value: 1 },
  };

  constructor(air: Air, private readonly most: number) {
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(Float32Array.from({ length: most * 3 }, () => Math.random() * BOX), 3));
    geometry.setAttribute('color', new THREE.BufferAttribute(new Float32Array(most * 3), 3));
    geometry.setAttribute('luck', new THREE.BufferAttribute(Float32Array.from({ length: most }, () => Math.random()), 1));
    this.mesh = new THREE.Points(geometry, new THREE.ShaderMaterial({ transparent: true, depthWrite: false, uniforms: { ...air.uniforms, ...this.own }, vertexShader: VERTEX, fragmentShader: FRAGMENT }));
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 6;
  }

  set(mountain: Mountain) {
    const { kind, amount, wind } = mountain.weather;
    this.mesh.visible = kind !== 'clear' && amount > 0.01;
    if (kind === 'clear') return;
    const k = KINDS[kind];
    this.mesh.geometry.setDrawRange(0, Math.round(this.most * k.count * amount));
    this.own.uFall.value = k.fall;
    this.own.uDrift.value = k.drift;
    this.own.uWind.value = wind * 5;
    this.own.uGrain.value = k.size;
    this.own.uGlow.value = k.glow;
    this.own.uKind.value = kind === 'petals' ? 1 : 0;
    this.own.uLight.value = mountain.look.light;
    const colors = k.colors(mountain).map((c) => new THREE.Color(c));
    const at = this.mesh.geometry.getAttribute('color') as THREE.BufferAttribute;
    for (let i = 0; i < this.most; i++) colors[i % colors.length].toArray(at.array, i * 3);
    at.needsUpdate = true;
  }

  resize(height: number, fov: number) {
    this.own.uSize.value = height / (2 * Math.tan(THREE.MathUtils.degToRad(fov) / 2));
  }

  close() {
    this.mesh.geometry.dispose();
    (this.mesh.material as THREE.Material).dispose();
  }
}

const VERTEX = /* glsl */ `
attribute vec3 color;
attribute float luck;
uniform float uTime;
uniform float uSize;
uniform float uFall;
uniform float uDrift;
uniform float uWind;
uniform float uGrain;
varying vec3 vColor;
varying float vFade;
varying float vTurn;
varying vec3 vWay;
void main() {
  const float box = ${BOX}.0;
  vec3 at = position;
  float t = uTime * (0.7 + 0.6 * luck);
  at.y -= uFall * t;
  at.x += uWind * t + sin(t * 0.9 + luck * 40.0) * uDrift;
  at.z += cos(t * 0.7 + luck * 70.0) * uDrift;
  at.y += sin(t * 0.6 + luck * 90.0) * uDrift * 0.4;
  vec3 corner = cameraPosition - box * 0.5;
  at = corner + mod(at - corner, box);
  vWay = at - cameraPosition;
  float far = length(vWay);
  vFade = smoothstep(box * 0.5, box * 0.3, far) * smoothstep(0.6, 2.5, far);
  vColor = color;
  vTurn = t * (1.0 + luck * 2.0) + luck * 6.0;
  vec4 view = viewMatrix * vec4(at, 1.0);
  gl_Position = projectionMatrix * view;
  gl_PointSize = clamp(uGrain * (0.6 + luck) * uSize / -view.z, 1.5, 64.0);
}`;

const FRAGMENT = /* glsl */ `
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform float uGlow;
uniform float uKind;
uniform float uLight;
varying vec3 vColor;
varying float vFade;
varying float vTurn;
varying vec3 vWay;
void main() {
  vec2 at = gl_PointCoord - 0.5;
  if (uKind > 0.5) {
    float c = cos(vTurn);
    float s = sin(vTurn);
    at = mat2(c, -s, s, c) * at;
    at.x /= max(0.25, abs(sin(vTurn * 1.7)));
    at.y *= 1.6;
  }
  float r = length(at) * 2.0;
  if (r > 1.0) discard;
  float toSun = pow(max(dot(normalize(vWay), uSunDir), 0.0), 6.0);
  vec3 light = uGlow > 0.0 ? vColor * uGlow : vColor * (0.45 + 0.6 * uLight) + uSunColor * toSun * 2.0 * uLight;
  gl_FragColor = vec4(light, vFade * smoothstep(1.0, uKind > 0.5 ? 0.8 : 0.2, r) * 0.9);
}`;
