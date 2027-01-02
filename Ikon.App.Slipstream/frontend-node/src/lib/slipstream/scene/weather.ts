import * as THREE from 'three';
import { randomFrom, type Track } from '../track';
import type { Light } from './light';

const BOX = 46;
/** For each kind: how fast it falls, how far it drifts, its size, how long it is drawn, its colour and how much it shines. */
const KINDS: Record<Exclude<Track['weather']['kind'], 'clear'>, { fall: number; drift: number; size: number; long: number; color: string; shine: number }> = {
  rain: { fall: 30, drift: 0.2, size: 0.012, long: 0.75, color: '#BFD4F2', shine: 0.5 },
  snow: { fall: 2.6, drift: 1.4, size: 0.05, long: 0, color: '#FFFFFF', shine: 1 },
  petals: { fall: 1.3, drift: 2.2, size: 0.09, long: 0, color: '#FFB3C7', shine: 1 },
  embers: { fall: -1.8, drift: 1.8, size: 0.045, long: 0, color: '#FF8A2A', shine: 5 },
  fireflies: { fall: 0.05, drift: 2.4, size: 0.05, long: 0, color: '#E6FF7A', shine: 4 },
};

/** What falls or floats in the air around the camera. */
export class Weather {
  readonly mesh: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>;
  private readonly own = { uFall: { value: 0 }, uDrift: { value: 0 }, uSize: { value: 0 }, uLong: { value: 0 }, uColor: { value: new THREE.Color() }, uShine: { value: 1 } };

  constructor(light: Light, private readonly most: number) {
    const random = randomFrom(5);
    const shape = new THREE.InstancedBufferGeometry();
    shape.setAttribute('position', new THREE.Float32BufferAttribute([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0], 3));
    shape.setIndex([0, 1, 2, 0, 2, 3]);
    shape.setAttribute('aSeed', new THREE.InstancedBufferAttribute(Float32Array.from({ length: most * 3 }, random), 3));
    this.mesh = new THREE.Mesh(shape, new THREE.ShaderMaterial({ transparent: true, depthWrite: false, uniforms: { ...light.uniforms, ...this.own }, vertexShader: VERTEX, fragmentShader: FRAGMENT }));
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 6;
  }

  set({ weather }: Track) {
    this.mesh.visible = weather.kind !== 'clear' && weather.amount > 0.02;
    if (weather.kind === 'clear') return;
    const kind = KINDS[weather.kind];
    const u = this.own;
    u.uFall.value = kind.fall;
    u.uDrift.value = kind.drift;
    u.uSize.value = kind.size;
    u.uLong.value = kind.long;
    u.uColor.value.set(kind.color);
    u.uShine.value = kind.shine;
    this.mesh.geometry.instanceCount = Math.round(this.most * weather.amount);
  }

  close() {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}

const VERTEX = /* glsl */ `
attribute vec3 aSeed;
uniform float uTime;
uniform float uFall;
uniform float uDrift;
uniform float uSize;
uniform float uLong;
varying vec2 vAt;
varying float vAlpha;
void main() {
  vAt = position.xy;
  vec3 at = aSeed * ${BOX.toFixed(1)};
  at.y -= uTime * uFall * (0.8 + 0.4 * aSeed.x);
  at.xz += uDrift * vec2(sin(uTime * (0.5 + aSeed.y) + aSeed.z * 30.0), cos(uTime * (0.4 + aSeed.x) + aSeed.y * 30.0));
  // The box goes along with the camera, and what leaves it on one side comes back on the other
  vec3 place = cameraPosition + mod(at - cameraPosition, ${BOX.toFixed(1)}) - ${(BOX / 2).toFixed(1)};
  vec4 view = viewMatrix * vec4(place, 1.0);
  float far = -view.z;
  vAlpha = smoothstep(${(BOX / 2).toFixed(1)}, ${(BOX / 3).toFixed(1)}, length(view.xyz)) * smoothstep(0.6, 2.5, far);
  float size = uSize * max(1.0, far * 0.045);
  if (uLong > 0.0) {
    vec3 up = (viewMatrix * vec4(0.03, 1.0, 0.02, 0.0)).xyz;
    vec2 side = normalize(vec2(-up.y, up.x) + 0.0001);
    view.xyz += up * position.y * uLong * 0.5;
    view.xy += side * position.x * size;
  } else {
    view.xy += position.xy * size;
  }
  gl_Position = projectionMatrix * view;
}`;

const FRAGMENT = /* glsl */ `
uniform vec3 uColor;
uniform float uShine;
uniform float uLong;
varying vec2 vAt;
varying float vAlpha;
void main() {
  float r = uLong > 0.0 ? max(abs(vAt.x), vAt.y * vAt.y) : length(vAt);
  float a = smoothstep(1.0, 0.3, r) * vAlpha * (uLong > 0.0 ? 0.42 : 0.85);
  gl_FragColor = vec4(uColor * uShine, a);
}`;
