import * as THREE from 'three';
import { FEEL, type RoadShape } from '../rules/drive';
import type { Track } from '../track';
import { extend, WORLD, type Light } from './light';
import { softNoise } from './noise';

const KINDS = { grass: 0, sand: 1, rock: 2, snow: 3, water: 4, tiles: 5, checks: 6, planks: 7 };

/** Floors are flat, and the road stands on pillars above them. */
const isFloor = (kind: Track['ground']['kind']) => kind === 'tiles' || kind === 'checks' || kind === 'planks';

const CELLS = 150;
const WATER = -2.3;

/** The land around the road, or the water, or a floor. */
export class Land {
  readonly group = new THREE.Group();
  /** How far a place is from the middle of the road. */
  distance: (x: number, z: number) => number = () => 0;
  heightAt: (x: number, z: number) => number = () => 0;
  /** Metres from the middle of the map to the farthest part of the road. */
  extent = 300;
  /** Things float on water that is deeper than they are. */
  floats = false;
  private readonly own = { uKind: { value: 0 }, uColor: { value: new THREE.Color() }, uColor2: { value: new THREE.Color() } };
  private readonly ground = new THREE.MeshStandardMaterial({ roughness: 0.95 });
  private readonly water = new THREE.MeshStandardMaterial({ roughness: 0.12, metalness: 0.05 });
  private readonly waterOwn = { uColor: { value: new THREE.Color() }, uColor2: { value: new THREE.Color() } };

  constructor(light: Light) {
    const varyings = 'varying vec3 vWorld;\n';
    extend(this.ground, { ...light.uniforms, ...this.own }, { vertexTop: varyings, vertex: WORLD, top: varyings + GROUND_TOP, chunks: { color_fragment: GROUND_COLOR, roughnessmap_fragment: 'roughnessFactor = rough;' } });
    extend(this.water, { ...light.uniforms, ...this.waterOwn }, { vertexTop: varyings, vertex: WORLD, top: varyings + WATER_TOP, chunks: { color_fragment: WATER_COLOR, normal_fragment_maps: WATER_NORMAL } });
  }

  /** The colour of the strip between the road and the wall. */
  beside(track: Track): THREE.Color {
    const { ground, road } = track;
    if (ground.kind === 'water') return shore(track);
    return isFloor(ground.kind) ? new THREE.Color(road.color).lerp(new THREE.Color(ground.color2), 0.25) : new THREE.Color(ground.color2).lerp(new THREE.Color(ground.color), 0.4);
  }

  build(track: Track, shape: RoadShape) {
    this.clear();
    const { ground } = track;
    const { kind } = ground;
    const isWater = kind === 'water';
    this.floats = isWater;
    this.own.uKind.value = isWater ? KINDS.sand : KINDS[kind];
    this.own.uColor.value.set(ground.color);
    this.own.uColor2.value.set(ground.color2);
    if (isWater) {
      this.own.uColor.value.copy(shore(track));
      this.own.uColor2.value.copy(shore(track)).multiplyScalar(0.8);
      this.waterOwn.uColor.value.set(ground.color);
      this.waterOwn.uColor2.value.set(ground.color2);
    }

    // A banked corner leans down on its inside, and the land stays below that edge
    const foot = shape.y.map((y, i) => y - Math.abs(shape.bank[i]) * (shape.half[i] + FEEL.shoulder));
    const floor = Math.min(...foot) - 0.12;
    const near = nearest(shape, foot);
    this.distance = (x, z) => near(x, z).far;
    this.extent = Math.max(...shape.x.map((x, i) => Math.hypot(x, shape.z[i])));
    const rolling = softNoise(track.seed + 3);
    const edge = 7 + FEEL.shoulder + 1;
    this.heightAt = (x, z) => {
      if (isFloor(kind)) return floor;
      const { far, low } = near(x, z);
      const out = Math.max(0, far - edge);
      const hill = (rolling(x / 85, z / 85) - 0.35) * 26 + (rolling(x / 31 + 9, z / 31) - 0.5) * 7;
      if (isWater) {
        // Beaches here, deep water there
        const wide = 4 + 46 * Math.max(0, rolling(x / 120 + 5, z / 120) - 0.42);
        return low - 0.55 - out * (4 / wide) + (rolling(x / 14, z / 14) - 0.5) * Math.min(1.2, out * 0.08);
      }
      const rise = THREE.MathUtils.smoothstep(out, 0, 60);
      const high = Math.max(-1.5, hill) * ground.hills * 1.5 + THREE.MathUtils.smoothstep(far, 130, 420) * ground.hills * 40 * rolling(x / 160, z / 160 + 4);
      return (low - 0.5) * (1 - rise) + high * rise - Math.min(0.4, out * 0.1);
    };

    const half = this.extent + 260;
    const geometry = new THREE.PlaneGeometry(half * 2, half * 2, CELLS, CELLS).rotateX(-Math.PI / 2);
    const place = geometry.attributes.position;
    const cell = (half * 2) / CELLS;
    for (let i = 0; i < place.count; i++) {
      const [x, z] = [place.getX(i), place.getZ(i)];
      let y = this.heightAt(x, z);
      // A cell beside the road could cut through it, so it stays lower
      if (!isFloor(kind) && this.distance(x, z) < edge + cell) y -= 0.7;
      place.setY(i, y);
    }
    geometry.computeVertexNormals();
    const land = new THREE.Mesh(geometry, this.ground);
    land.receiveShadow = true;
    // The rest of the world, as far as the haze
    const rest = new THREE.Mesh(new THREE.RingGeometry(half * 0.98, 3600, 48, 1).rotateX(-Math.PI / 2), isWater ? this.water : this.ground);
    rest.position.y = isWater ? WATER : isFloor(kind) ? floor - 0.01 : -0.6;
    this.group.add(land, rest);
    if (isWater) {
      const water = new THREE.Mesh(new THREE.CircleGeometry(half * 0.99, 48).rotateX(-Math.PI / 2), this.water);
      water.position.y = WATER;
      water.receiveShadow = true;
      this.group.add(water);
    }
  }

  close() {
    this.clear();
    this.ground.dispose();
    this.water.dispose();
  }

  private clear() {
    for (const child of this.group.children) (child as THREE.Mesh).geometry.dispose();
    this.group.clear();
  }
}

const shore = (track: Track) => new THREE.Color('#EBCF9B').lerp(new THREE.Color(track.sky.horizon), 0.25).lerp(new THREE.Color(track.ground.color2), 1 - 0.85 * Math.max(0.35, track.sky.light));

/** Finds the closest point of the road, and how low the road runs near a place. foot is the lower edge of each point. */
function nearest({ n, x, z }: RoadShape, foot: number[]) {
  return (px: number, pz: number) => {
    let far = 1e9;
    for (let i = 0; i < n; i += 3) {
      const d = (x[i] - px) * (x[i] - px) + (z[i] - pz) * (z[i] - pz);
      if (d < far) far = d;
    }
    far = Math.sqrt(far);
    // Between two parts of the road at different heights the land takes the lower one
    let sum = 0;
    let weight = 0;
    for (let i = 0; i < n; i += 3) {
      const d = Math.hypot(x[i] - px, z[i] - pz);
      if (d > far + 24) continue;
      const w = (1 - (d - far) / 24) ** 2;
      sum += foot[i] * w;
      weight += w;
    }
    return { far, low: sum / weight };
  };
}

const GROUND_TOP = /* glsl */ `
uniform sampler2D uNoise;
uniform float uKind;
uniform vec3 uColor;
uniform vec3 uColor2;
float rough;
`;

const GROUND_COLOR = /* glsl */ `
{
  vec2 at = vWorld.xz;
  vec4 broad = texture2D(uNoise, at * 0.006);
  vec4 middle = texture2D(uNoise, at * 0.035);
  vec4 fine = texture2D(uNoise, at * 0.31);
  vec3 color = uColor;
  rough = 0.95;
  if (uKind < 0.5) {
    color = mix(uColor, uColor2, smoothstep(0.35, 0.65, middle.r * 0.6 + broad.r * 0.4)) * (0.72 + 0.5 * fine.g);
  } else if (uKind < 1.5) {
    float dune = sin(at.x * 0.9 + at.y * 0.35 + middle.r * 14.0) * 0.5 + 0.5;
    color = mix(uColor, uColor2, broad.r * 0.7 + dune * 0.18) * (0.9 + 0.2 * fine.g);
    // Wet sand at the water
    float low = smoothstep(-1.4, -2.2, vWorld.y);
    color *= 1.0 - 0.35 * low;
    rough = mix(0.95, 0.4, low);
  } else if (uKind < 2.5) {
    float layer = sin(vWorld.y * 1.3 + middle.r * 9.0) * 0.5 + 0.5;
    color = mix(uColor, uColor2, clamp(broad.r * 0.6 + layer * 0.4, 0.0, 1.0)) * (0.65 + 0.6 * middle.g);
  } else if (uKind < 3.5) {
    color = mix(uColor, uColor2, smoothstep(0.4, 0.7, broad.r)) * (0.95 + 0.08 * fine.g);
    rough = 0.6 + 0.3 * fine.g;
  } else if (uKind < 5.5) {
    vec2 tile = abs(fract(at / 9.0) - 0.5);
    float gap = smoothstep(0.485, 0.495, max(tile.x, tile.y));
    color = mix(mix(uColor, uColor2, step(0.5, fract(dot(floor(at / 9.0), vec2(0.5, 0.5))))), uColor2 * 0.5, gap) * (0.85 + 0.3 * middle.r);
    rough = 0.35 + 0.35 * middle.g;
  } else if (uKind < 6.5) {
    // Two bands that cross, as in a woven cloth
    vec2 band = step(0.5, fract(at / 30.0));
    color = mix(uColor, uColor2, (band.x + band.y) * 0.5) * (0.94 + 0.08 * sin(at.x * 5.0) * sin(at.y * 5.0));
  } else {
    float board = at.x / 7.0;
    color = mix(uColor, uColor2, fract(sin(floor(board) * 91.7) * 43758.5) * 0.7 + 0.3 * texture2D(uNoise, vec2(at.x * 0.05, at.y * 0.004)).r);
    color *= 1.0 - 0.5 * smoothstep(0.48, 0.495, abs(fract(board) - 0.5));
    rough = 0.45;
  }
  diffuseColor.rgb = color;
}`;

const WATER_TOP = /* glsl */ `
uniform sampler2D uNoise;
uniform float uTime;
uniform vec3 uColor;
uniform vec3 uColor2;
`;

const WATER_COLOR = /* glsl */ `
{
  float far = length(vWorld - cameraPosition);
  float deep = texture2D(uNoise, vWorld.xz * 0.0031).r;
  diffuseColor.rgb = mix(uColor, uColor2, smoothstep(0.35, 0.62, deep) * 0.75 + smoothstep(150.0, 900.0, far) * 0.25);
  float foam = texture2D(uNoise, vWorld.xz * 0.05 + uTime * 0.006).g * texture2D(uNoise, vWorld.zx * 0.031 - uTime * 0.005).r;
  diffuseColor.rgb = mix(diffuseColor.rgb, vec3(1.0), smoothstep(0.36, 0.5, foam) * 0.45 * smoothstep(400.0, 60.0, far));
}`;

const WATER_NORMAL = /* glsl */ `
{
  float far = length(vWorld - cameraPosition);
  vec2 a = vec2(texture2D(uNoise, vWorld.xz * 0.045 + uTime * 0.012).g, texture2D(uNoise, vWorld.zx * 0.045 - uTime * 0.010).g) - 0.5;
  vec2 b = vec2(texture2D(uNoise, vWorld.xz * 0.013 - uTime * 0.004).g, texture2D(uNoise, vWorld.zx * 0.013 + uTime * 0.005).g) - 0.5;
  vec2 lean = (a * 0.55 + b * 0.7) * smoothstep(1400.0, 60.0, far);
  normal = normalize(normal + (viewMatrix * vec4(lean.x, 0.0, lean.y, 0.0)).xyz * 0.6);
}`;
