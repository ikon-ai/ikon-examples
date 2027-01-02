import * as THREE from 'three';
import { clamp, smooth } from '../look';
import { CELL, HALF, SIZE, type World } from '../world';
import { AIR, type Light } from './light';
import { softNoise } from './noise';

const PIECE = 64;
const PIECES = (SIZE - 1) / PIECE;
// Metres between the corners, the farther away the more
const STEPS = [1, 2, 4];
const DARK = 256;

interface Piece {
  x: number;
  z: number;
  i: number;
  j: number;
  mesh: THREE.Mesh;
  shapes: (THREE.BufferGeometry | undefined)[];
}

/** The islands. */
export class Land {
  readonly group = new THREE.Group();
  /** Slopes in red and green, the depth of the shallows in blue, and forest in alpha. */
  readonly map: THREE.DataTexture;
  private readonly dark: THREE.DataTexture;
  private readonly material: THREE.ShaderMaterial;
  private readonly pieces: Piece[] = [];
  private readonly lines: THREE.BufferAttribute[];
  private readonly heights = new Float32Array(DARK * DARK);
  private readonly shaded = new THREE.Vector3();

  constructor(private readonly world: World, light: Light) {
    this.map = this.makeMap();
    this.dark = new THREE.DataTexture(new Uint16Array(DARK * DARK), DARK, DARK, THREE.RedFormat, THREE.HalfFloatType);
    this.dark.magFilter = this.dark.minFilter = THREE.LinearFilter;
    light.uniforms.uDark.value = this.dark;
    for (let j = 0; j < DARK; j++) for (let i = 0; i < DARK; i++) this.heights[j * DARK + i] = world.ground(((i + 0.5) / DARK - 0.5) * HALF * 2, ((j + 0.5) / DARK - 0.5) * HALF * 2);

    const towns = world.places.filter((p) => p.kind === 'town');
    this.material = new THREE.ShaderMaterial({
      uniforms: {
        ...light.uniforms,
        uMap: { value: this.map },
        uTowns: { value: towns.map((t) => new THREE.Vector3(t.x, t.z, t.size)) },
        uFields: { value: world.airfields.map((a) => new THREE.Vector4(a.x, a.z, Math.sin((a.heading * Math.PI) / 180), -Math.cos((a.heading * Math.PI) / 180))) },
        uLong: { value: world.airfields.map((a) => a.length / 2) },
      },
      vertexShader: /* glsl */ `varying vec3 vPlace; void main() { vPlace = position; gl_Position = projectionMatrix * viewMatrix * vec4(position, 1.0); }`,
      fragmentShader: LAND,
    });
    this.lines = STEPS.map((step) => grid(PIECE / step));
    for (let j = 0; j < PIECES; j++) {
      for (let i = 0; i < PIECES; i++) {
        let high = -99;
        for (let b = 0; b <= PIECE; b += 4) for (let a = 0; a <= PIECE; a += 4) high = Math.max(high, world.corner(i * PIECE + a, j * PIECE + b));
        if (high < -0.5) continue;
        const mesh = new THREE.Mesh(undefined, this.material);
        this.pieces.push({ x: (i + 0.5) * PIECE * CELL - HALF, z: (j + 0.5) * PIECE * CELL - HALF, i, j, mesh, shapes: [] });
        this.group.add(mesh);
      }
    }
  }

  /** Is there forest at a point, 0 to 1. */
  forest(x: number, z: number) {
    const i = Math.round((x + HALF) / CELL);
    const j = Math.round((z + HALF) / CELL);
    return i < 0 || j < 0 || i >= SIZE || j >= SIZE ? 0 : (this.map.image.data as Uint8Array)[(j * SIZE + i) * 4 + 3] / 255;
  }

  see(eye: THREE.Vector3) {
    for (const p of this.pieces) {
      const far = Math.hypot(Math.max(0, Math.abs(eye.x - p.x) - 512), Math.max(0, Math.abs(eye.z - p.z) - 512), eye.y * 0.6);
      const level = far < 1500 ? 0 : far < 4200 ? 1 : 2;
      p.mesh.geometry = p.shapes[level] ??= this.shape(p, level);
    }
  }

  /** Lets the hills throw their shadows again when the sun has moved. */
  shadow(sun: THREE.Vector3) {
    if (sun.angleTo(this.shaded) < 0.008) return;
    this.shaded.copy(sun);
    const flat = Math.hypot(sun.x, sun.z);
    const main = Math.max(Math.abs(sun.x), Math.abs(sun.z));
    const isWide = Math.abs(sun.x) > Math.abs(sun.z);
    // One row after the other, away from the sun: each takes the shadow of the one before and lets it sink
    const toward = Math.sign(isWide ? sun.x : sun.z) || 1;
    const lean = (isWide ? sun.z : sun.x) / main;
    const sinks = ((sun.y / flat) * (HALF * 2)) / DARK * (flat / main);
    const out = this.dark.image.data as Uint16Array;
    const row = new Float32Array(DARK);
    const before = new Float32Array(DARK);
    for (let n = 0; n < DARK; n++) {
      const a = toward > 0 ? DARK - 1 - n : n;
      for (let b = 0; b < DARK; b++) {
        const from = clamp(b + lean, 0, DARK - 1.001);
        const k = Math.floor(from);
        const shadow = n === 0 ? 0 : before[k] + (before[k + 1] - before[k]) * (from - k) - sinks;
        const at = isWide ? b * DARK + a : a * DARK + b;
        row[b] = Math.max(this.heights[at], shadow);
        out[at] = THREE.DataUtils.toHalfFloat(Math.max(-20, shadow));
      }
      before.set(row);
    }
    this.dark.needsUpdate = true;
  }

  close() {
    this.pieces.forEach((p) => p.shapes.forEach((s) => s?.dispose()));
    this.material.dispose();
    this.map.dispose();
    this.dark.dispose();
  }

  private makeMap() {
    const data = new Uint8Array(SIZE * SIZE * 4);
    const woods = softNoise(71, 32);
    const edges = softNoise(72, 64);
    const { world } = this;
    const towns = world.places.filter((p) => p.kind === 'town' || p.kind === 'castle' || p.kind === 'lighthouse');
    for (let j = 0; j < SIZE; j++) {
      for (let i = 0; i < SIZE; i++) {
        const h = world.corner(i, j);
        const sx = (world.corner(i + 1, j) - world.corner(i - 1, j)) / (2 * CELL);
        const sz = (world.corner(i, j + 1) - world.corner(i, j - 1)) / (2 * CELL);
        const long = Math.hypot(sx, sz, 1);
        const k = (j * SIZE + i) * 4;
        data[k] = 127.5 + (127 * -sx) / long;
        data[k + 1] = 127.5 + (127 * -sz) / long;
        data[k + 2] = clamp((h + 30) / 34) * 255;
        if (h < 4) continue;
        const x = i * CELL - HALF;
        const z = j * CELL - HALF;
        let wood = smooth(0.48, 0.6, woods(i / 26, j / 26) * 0.7 + edges(i / 7, j / 7) * 0.3 + clamp(Math.hypot(sx, sz) - 0.12, 0, 0.35) * 0.6);
        wood *= smooth(5, 12, h) * (1 - smooth(560, 720, h)) * (1 - smooth(0.75, 1.05, Math.hypot(sx, sz)));
        for (const t of towns) wood *= smooth(t.size * 0.8, t.size * 1.25, Math.hypot(x - t.x, z - t.z));
        for (const a of world.airfields) {
          const { along, beside } = world.onAirfield(a, x, z);
          wood *= Math.max(smooth(a.length / 2 + 250, a.length / 2 + 520, Math.abs(along)), smooth(110, 190, Math.abs(beside)));
        }
        data[k + 3] = wood * 255;
      }
    }
    const map = new THREE.DataTexture(data, SIZE, SIZE);
    map.magFilter = THREE.LinearFilter;
    map.minFilter = THREE.LinearMipmapLinearFilter;
    map.generateMipmaps = true;
    map.anisotropy = 4;
    map.needsUpdate = true;
    return map;
  }

  private shape(p: Piece, level: number) {
    const step = STEPS[level];
    const n = PIECE / step;
    const wide = n + 3;
    const places = new Float32Array(wide * wide * 3);
    for (let b = 0; b < wide; b++) {
      for (let a = 0; a < wide; a++) {
        // The outermost ring hangs down, so that no gap shows beside a coarser neighbour
        const ca = clamp(a - 1, 0, n);
        const cb = clamp(b - 1, 0, n);
        const i = p.i * PIECE + ca * step;
        const j = p.j * PIECE + cb * step;
        const isEdge = a === 0 || b === 0 || a === wide - 1 || b === wide - 1;
        places.set([i * CELL - HALF, this.world.corner(i, j) - (isEdge ? 12 * step : 0), j * CELL - HALF], (b * wide + a) * 3);
      }
    }
    const shape = new THREE.BufferGeometry();
    shape.setAttribute('position', new THREE.BufferAttribute(places, 3));
    shape.setIndex(this.lines[level]);
    shape.computeBoundingSphere();
    return shape;
  }
}

function grid(n: number) {
  const wide = n + 3;
  const lines: number[] = [];
  for (let b = 0; b < wide - 1; b++) {
    for (let a = 0; a < wide - 1; a++) {
      const k = b * wide + a;
      if ((a + b) % 2) lines.push(k, k + wide, k + 1, k + 1, k + wide, k + wide + 1);
      else lines.push(k, k + wide, k + wide + 1, k, k + wide + 1, k + 1);
    }
  }
  return new THREE.BufferAttribute(new Uint16Array(lines), 1);
}

const LAND = /* glsl */ `
${AIR}
uniform sampler2D uMap;
uniform vec3 uTowns[3];
uniform vec4 uFields[3];
uniform float uLong[3];
varying vec3 vPlace;

vec2 hash2(vec2 p) { return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453); }

// Farmland: fields of different crops, with hedges between them
vec4 farm(vec2 p) {
  p = mat2(0.82, -0.57, 0.57, 0.82) * p / vec2(165.0, 120.0);
  vec2 cell = floor(p);
  vec2 f = p - cell;
  float near = 9.0, next = 9.0;
  vec2 id = cell;
  for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
    vec2 o = vec2(float(i), float(j));
    vec2 at = o + 0.2 + 0.6 * hash2(cell + o) - f;
    float d = max(abs(at.x), abs(at.y));
    if (d < near) { next = near; near = d; id = cell + o; }
    else if (d < next) next = d;
  }
  float kind = hash2(id + 7.0).x;
  vec3 c = kind < 0.3 ? vec3(0.19, 0.29, 0.07) : kind < 0.52 ? vec3(0.42, 0.35, 0.1) : kind < 0.68 ? vec3(0.27, 0.34, 0.09) : kind < 0.82 ? vec3(0.31, 0.21, 0.12) : vec3(0.13, 0.25, 0.08);
  float rows = 0.5 + 0.5 * sin((kind < 0.5 ? p.x * 165.0 : p.y * 120.0) * 1.1);
  float close = 1.0 - smoothstep(250.0, 900.0, length(vPlace - cameraPosition));
  return vec4(c * (1.0 - 0.18 * rows * close), smoothstep(0.075, 0.03, next - near));
}

void main() {
  vec2 p = vPlace.xz;
  vec4 m = texture2D(uMap, (p / 16.0 + 512.5) / 1025.0);
  vec2 slope = (m.rg * 2.0 - 1.0);
  float far = length(vPlace - cameraPosition);
  float close = 1.0 - smoothstep(300.0, 1600.0, far);
  float broad = texture2D(uNoise, p / 1900.0).r;
  float middle = texture2D(uNoise, p / 230.0).g;
  float fine = mix(0.5, texture2D(uNoise, p / 21.0).g, close);
  float h = vPlace.y;
  float steep = length(slope) + (fine - 0.5) * 0.1;

  vec3 grass = mix(vec3(0.14, 0.22, 0.055), vec3(0.3, 0.33, 0.1), broad * 0.75 + middle * 0.35 - 0.1);
  float isFarm = (1.0 - smoothstep(0.1, 0.17, length(slope))) * smoothstep(9.0, 15.0, h) * (1.0 - smoothstep(130.0, 190.0, h)) * smoothstep(0.42, 0.5, texture2D(uNoise, p / 3600.0 + 0.2).a);
  float paved = 0.0;
  for (int i = 0; i < 3; i++) {
    float to = length(p - uTowns[i].xy) + (middle - 0.5) * 90.0;
    paved = max(paved, 1.0 - smoothstep(uTowns[i].z * 0.62, uTowns[i].z * 0.95, to));
    vec2 d = p - uFields[i].xy;
    float along = abs(dot(d, uFields[i].zw));
    float beside = abs(dot(d, vec2(-uFields[i].w, uFields[i].z)));
    // Mown grass around a runway
    float mown = (1.0 - smoothstep(uLong[i] + 60.0, uLong[i] + 110.0, along)) * (1.0 - smoothstep(85.0, 120.0, beside));
    isFarm *= 1.0 - mown;
    grass = mix(grass, vec3(0.21, 0.31, 0.085) * (0.9 + 0.2 * step(0.5, fract(beside / 14.0))), mown * 0.85);
  }
  vec4 field = farm(p);
  isFarm *= 1.0 - paved;
  vec3 c = mix(grass, field.rgb, isFarm);
  c = mix(c, vec3(0.055, 0.11, 0.035), field.a * isFarm * 0.8);
  vec3 wood = mix(vec3(0.03, 0.082, 0.035), vec3(0.075, 0.13, 0.04), middle);
  c = mix(c, wood * (0.6 + 0.8 * fine), smoothstep(0.3, 0.6, m.a));
  c = mix(c, vec3(0.42, 0.35, 0.25) * (0.75 + 0.4 * middle), paved * 0.62);
  // Bare rock where it is steep, high meadows, and snow on the top
  vec3 rock = mix(vec3(0.2, 0.17, 0.15), vec3(0.37, 0.32, 0.27), texture2D(uNoise, vec2(p.x + p.y, h * 3.0) / 260.0).r) * (0.75 + 0.5 * fine);
  c = mix(c, vec3(0.3, 0.27, 0.13), smoothstep(520.0, 760.0, h + broad * 140.0) * 0.8);
  c = mix(c, rock, smoothstep(0.5, 0.68, steep + smoothstep(600.0, 1000.0, h) * 0.16));
  c = mix(c, vec3(0.86, 0.9, 0.97), smoothstep(840.0, 960.0, h + (broad - 0.5) * 320.0 + (middle - 0.5) * 120.0) * (1.0 - smoothstep(0.62, 0.8, steep)));
  // Beaches, wet beside the water
  vec3 sand = mix(vec3(0.58, 0.45, 0.29), vec3(0.75, 0.64, 0.45), middle);
  float beach = 1.0 - smoothstep(3.0, 6.0, h + (middle - 0.5) * 4.0);
  c = mix(c, sand, beach * (1.0 - smoothstep(0.32, 0.5, steep)));
  c *= mix(0.55, 1.0, smoothstep(0.0, 1.4, h));
  c *= 0.86 + 0.28 * fine;

  vec3 n = normalize(vec3(slope.x + (fine - 0.5) * 0.16, sqrt(max(0.02, 1.0 - dot(slope, slope))), slope.y + (middle - 0.5) * 0.12));
  vec3 l = lit(c, n, vPlace);
  l += vec3(1.0, 0.55, 0.2) * uNight * paved * 0.05;
  gl_FragColor = vec4(throughAir(l, vPlace), 1.0);
}`;
