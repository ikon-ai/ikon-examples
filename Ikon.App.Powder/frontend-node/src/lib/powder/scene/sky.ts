import * as THREE from 'three';
import { AIR, type Air } from '../colors';
import type { Mountain, PeakKind } from '../mountain';
import { randomFrom, type Slope } from '../rules/slope';

const RINGS = 52;
const SPOKES = 460;
const PEAKS: Record<PeakKind, number> = { alps: 0, volcano: 1, domes: 2, spires: 3 };

/** The sky, the clouds in the valley and the mountains far away. */
export class Sky {
  readonly group = new THREE.Group();
  private readonly dome: THREE.Mesh;
  private readonly clouds: THREE.Mesh;
  private readonly peaks: THREE.Mesh;
  private readonly own = {
    uNoise: { value: null as THREE.Texture | null },
    uSky: { value: new THREE.Color() },
    uClouds: { value: 0 },
    uStars: { value: 0 },
    uAurora: { value: 0 },
    uLight: { value: 1 },
    uSnow: { value: new THREE.Color() },
    uGlow: { value: new THREE.Color() },
    uGlowAmount: { value: 0 },
    uKind: { value: 0 },
  };

  constructor(air: Air, noise: THREE.Texture) {
    this.own.uNoise.value = noise;
    const uniforms = { ...air.uniforms, ...this.own };
    this.dome = new THREE.Mesh(new THREE.SphereGeometry(9000, 48, 32), new THREE.ShaderMaterial({ side: THREE.BackSide, depthWrite: false, uniforms, vertexShader: DOME_VERTEX, fragmentShader: DOME }));
    this.clouds = new THREE.Mesh(new THREE.PlaneGeometry(17000, 17000).rotateX(-Math.PI / 2), new THREE.ShaderMaterial({ transparent: true, depthWrite: false, uniforms, vertexShader: FAR_VERTEX, fragmentShader: CLOUDS }));
    this.peaks = new THREE.Mesh(new THREE.BufferGeometry(), new THREE.ShaderMaterial({ side: THREE.DoubleSide, uniforms, vertexShader: FAR_VERTEX, fragmentShader: PEAK }));
    this.dome.renderOrder = -10;
    this.clouds.renderOrder = 1;
    for (const mesh of [this.dome, this.peaks, this.clouds]) {
      mesh.frustumCulled = false;
      this.group.add(mesh);
    }
  }

  build(slope: Slope, mountain: Mountain) {
    const { look } = mountain;
    const u = this.own;
    u.uSky.value.set(look.sky);
    u.uSnow.value.set(look.snow);
    u.uGlow.value.set(look.glow);
    u.uGlowAmount.value = look.glowAmount;
    u.uClouds.value = look.clouds;
    u.uStars.value = look.stars;
    u.uAurora.value = look.aurora;
    u.uLight.value = look.light;
    u.uKind.value = PEAKS[look.peaks];
    const low = slope.terrain(slope.center(slope.end), slope.end);
    this.clouds.position.set(slope.center(slope.end), low - 95, -slope.length / 2);
    this.clouds.visible = look.clouds > 0.02;
    this.peaks.geometry.dispose();
    this.peaks.geometry = peakShape(mountain, low - 260);
    this.peaks.position.set(slope.center(slope.length / 2), 0, -slope.length / 2);
  }

  follow(eye: THREE.Vector3) {
    this.dome.position.copy(eye);
  }

  close() {
    for (const mesh of [this.dome, this.clouds, this.peaks]) {
      mesh.geometry.dispose();
      (mesh.material as THREE.Material).dispose();
    }
  }
}

function peakShape(mountain: Mountain, base: number): THREE.BufferGeometry {
  const random = randomFrom(mountain.seed + 5);
  const kind = mountain.look.peaks;
  const size = 64;
  const grid = Float32Array.from({ length: size * size }, () => random());
  const noise = (x: number, y: number) => {
    const i = Math.floor(x);
    const j = Math.floor(y);
    const a = (x - i) * (x - i) * (3 - 2 * (x - i));
    const b = (y - j) * (y - j) * (3 - 2 * (y - j));
    const at = (u: number, v: number) => grid[(((v % size) + size) % size) * size + (((u % size) + size) % size)];
    return (at(i, j) * (1 - a) + at(i + 1, j) * a) * (1 - b) + (at(i, j + 1) * (1 - a) + at(i + 1, j + 1) * a) * b;
  };
  const ridged = (x: number, y: number) => {
    let total = 0;
    let loud = 0.55;
    let rough = 1;
    let before = 1;
    for (let o = 0; o < 7; o++) {
      const n = 1 - Math.abs(noise(x * rough + o * 17, y * rough + o * 9) * 2 - 1);
      total += n * n * loud * before;
      before = n;
      loud *= 0.52;
      rough *= 2.07;
    }
    return total;
  };
  const side = THREE.MathUtils.degToRad(mountain.look.sunSide);
  // The volcano stands beside the sun or the moon, straight ahead on the way down
  const ahead = side > 0 ? -0.16 : 0.16;
  const cone = new THREE.Vector2(Math.sin(ahead) * 4300, -Math.cos(ahead) * 4300);
  const height = (x: number, z: number, out: number) => {
    const rise = THREE.MathUtils.smoothstep(out, 0.02, 0.45) * (1 - THREE.MathUtils.smoothstep(out, 0.75, 1) * 0.6);
    const far = ridged(x / 1500 + 20, z / 1500 + 20);
    if (kind === 'domes') return rise * (520 * noise(x / 900 + 3, z / 900) ** 1.5 + 380 * noise(x / 520, z / 520 + 9));
    if (kind === 'spires') return rise * (200 + 2100 * Math.max(0, noise(x / 330, z / 330) - 0.55) ** 1.1 + 420 * far);
    const angle = Math.atan2(x, -z) - side;
    // Lower towards the sun, so that the light reaches the slope
    const gap = 1 - 0.45 * Math.exp(-angle * angle * 7);
    const alps = rise * gap * (120 + 1500 * far ** 1.25);
    if (kind === 'alps') return alps;
    const d = Math.hypot(x - cone.x, z - cone.y);
    const rim = 1750 * Math.exp(-d / 1050) - (d < 190 ? (190 - d) * 1.6 : 0) + 60 * noise(x / 160, z / 160) * Math.exp(-d / 1600);
    return Math.max(alps * 0.45, rim);
  };
  const place = new Float32Array((RINGS + 1) * (SPOKES + 1) * 3);
  const index: number[] = [];
  for (let r = 0; r <= RINGS; r++) {
    const out = r / RINGS;
    const radius = 2300 + 5600 * out ** 1.4;
    for (let k = 0; k <= SPOKES; k++) {
      const a = ((k % SPOKES) / SPOKES) * Math.PI * 2;
      const x = Math.sin(a) * radius;
      const z = -Math.cos(a) * radius;
      place.set([x, base + height(x, z, out), z], (r * (SPOKES + 1) + k) * 3);
      if (r < RINGS && k < SPOKES) {
        const i = r * (SPOKES + 1) + k;
        index.push(i, i + SPOKES + 1, i + 1, i + 1, i + SPOKES + 1, i + SPOKES + 2);
      }
    }
  }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(place, 3));
  geometry.setIndex(index);
  geometry.computeVertexNormals();
  return geometry;
}

const DOME_VERTEX = /* glsl */ `
varying vec3 vDir;
void main() { vDir = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`;

const FAR_VERTEX = /* glsl */ `
varying vec3 vAir;
varying vec3 vPlace;
varying vec3 vUp;
void main() {
  vec4 world = modelMatrix * vec4(position, 1.0);
  vPlace = world.xyz;
  vUp = normal;
  vAir = world.xyz - cameraPosition;
  gl_Position = projectionMatrix * viewMatrix * world;
}`;

const OWN = /* glsl */ `
uniform sampler2D uNoise;
uniform vec3 uSky;
uniform vec3 uSnow;
uniform vec3 uGlow;
uniform float uGlowAmount;
uniform float uClouds;
uniform float uStars;
uniform float uAurora;
uniform float uLight;
uniform float uKind;
`;

const DOME = /* glsl */ `
varying vec3 vDir;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uHorizon;
uniform vec3 uShade;
uniform float uTime;
${OWN}
float hash(vec3 p) { p = fract(p * vec3(443.897, 441.423, 437.195)); p += dot(p, p.yzx + 19.19); return fract((p.x + p.y) * p.z); }
void main() {
  vec3 dir = normalize(vDir);
  float up = max(dir.y, 0.0);
  float toSun = max(dot(dir, uSunDir), 0.0);
  vec3 color = mix(uHorizon, uSky, pow(smoothstep(-0.02, 0.62, dir.y), 0.62));
  color += uSunColor * (pow(toSun, 4.0) * 0.22 + pow(toSun, 32.0) * 0.5) * uLight * (1.0 - up * 0.6);

  if (uStars > 0.01 && dir.y > 0.0) {
    for (int i = 0; i < 2; i++) {
      vec3 cell = dir * (i == 0 ? 130.0 : 260.0);
      vec3 id = floor(cell);
      float h = hash(id);
      float bright = smoothstep(i == 0 ? 0.988 : 0.984, 1.0, h);
      float twinkle = 0.75 + 0.25 * sin(uTime * (1.0 + h * 3.0) + h * 100.0);
      color += vec3(0.85, 0.9, 1.0) * bright * smoothstep(0.42, 0.0, length(fract(cell) - 0.5)) * uStars * twinkle * (i == 0 ? 3.4 : 1.6) * smoothstep(0.0, 0.25, dir.y);
    }
  }

  if (uAurora > 0.01 && dir.y > 0.02) {
    vec3 lights = vec3(0.0);
    for (int i = 0; i < 14; i++) {
      float h = 0.55 + float(i) * 0.055;
      vec2 at = dir.xz / (dir.y + 0.12) * h;
      float wave = texture2D(uNoise, at * 0.035 + vec2(uTime * 0.0016, 0.0)).b - 0.5;
      float band = smoothstep(0.055, 0.0, abs(wave + 0.07 * sin(at.x * 0.7 + uTime * 0.05)));
      float ray = 0.45 + 0.55 * texture2D(uNoise, vec2(at.x * 0.22 + wave * 2.0, uTime * 0.004)).a;
      lights += mix(vec3(0.12, 1.0, 0.55), vec3(0.62, 0.22, 1.0), float(i) / 13.0) * band * ray * (1.0 - float(i) / 16.0);
    }
    color += lights * 0.17 * uAurora * smoothstep(0.02, 0.2, dir.y);
  }

  if (uClouds > 0.01 && dir.y > 0.01) {
    vec2 at = dir.xz / (dir.y + 0.16);
    float n = texture2D(uNoise, at * vec2(0.05, 0.085) + uTime * 0.0006).b * 0.65 + texture2D(uNoise, at * vec2(0.13, 0.24) - uTime * 0.0009).a * 0.35;
    float thick = smoothstep(0.62 - uClouds * 0.24, 0.8, n) * smoothstep(0.01, 0.14, dir.y);
    vec3 lit = mix(mix(uShade, uHorizon, 0.45), uSunColor * 1.25, 0.25 + 0.6 * pow(toSun, 3.0)) * (0.5 + 0.55 * uLight);
    color = mix(color, lit, thick * 0.72 * uClouds);
  }

  float disc = smoothstep(0.99955, 0.99985, dot(dir, uSunDir));
  color += uSunColor * (disc * 26.0 * uLight + pow(toSun, 700.0) * 3.0 * uLight);
  gl_FragColor = vec4(color, 1.0);
}`;

const CLOUDS = /* glsl */ `
varying vec3 vPlace;
varying vec3 vUp;
${AIR}
${OWN}
float puff(vec2 at) {
  return texture2D(uNoise, at * 0.00042 + uTime * 0.00012).b * 0.6 + texture2D(uNoise, at * 0.0013 - uTime * 0.0002).a * 0.28 + texture2D(uNoise, at * 0.0052).b * 0.12;
}
void main() {
  float n = puff(vPlace.xz);
  float toward = puff(vPlace.xz + uSunDir.xz * 260.0);
  float thick = smoothstep(0.52 - uClouds * 0.3, 0.62, n);
  float lit = clamp(0.62 + (n - toward) * 3.4, 0.0, 1.25);
  vec3 color = mix(mix(uShade, uHorizon, 0.35) * 0.9, mix(uSunColor, vec3(1.0), 0.35) * 1.12, lit) * (0.35 + 0.7 * uLight);
  color = throughAir(color, vAir);
  gl_FragColor = vec4(color, thick * smoothstep(8400.0, 5200.0, length(vAir)) * smoothstep(120.0, 420.0, length(vAir)));
}`;

const PEAK = /* glsl */ `
varying vec3 vPlace;
varying vec3 vUp;
${AIR}
${OWN}
void main() {
  vec3 up = normalize(vUp);
  if (up.y < 0.0) up = -up;
  vec2 detail = texture2D(uNoise, vPlace.xz * 0.0021).rg - 0.5 + (texture2D(uNoise, vPlace.xz * 0.0009).rg - 0.5);
  up = normalize(up + vec3(-detail.x, 0.0, -detail.y) * 0.9);
  float rock = smoothstep(0.74, 0.56, up.y + (texture2D(uNoise, vPlace.xz * 0.004).b - 0.5) * 0.3);
  if (uKind > 1.5 && uKind < 2.5) rock = 0.0;
  if (uKind > 0.5 && uKind < 1.5) rock = max(rock, 0.72);
  vec3 ground = mix(uSnow, mix(uShade, vec3(0.16, 0.13, 0.17), 0.62) * 0.55, rock);
  float sun = max(dot(up, normalize(uSunDir + vec3(0.0, 0.12, 0.0))), 0.0);
  vec3 color = ground * (uSunColor * sun * 2.1 * uLight + mix(uShade, uSky, 0.4) * 0.62);
  if (uKind > 0.5 && uKind < 1.5) {
    float n = abs(texture2D(uNoise, vPlace.xz * vec2(0.0017, 0.0017)).b - 0.5);
    float high = smoothstep(200.0, 1100.0, vPlace.y + 700.0);
    color += uGlow * uGlowAmount * (smoothstep(0.03, 0.0, n) * 3.2 * high + smoothstep(0.12, 0.0, n) * 0.25 * high);
  }
  // Clear air: far mountains fade more slowly than the haze on the slope
  gl_FragColor = vec4(mix(color, throughAir(color, vAir * 0.42), 0.92), 1.0);
}`;
