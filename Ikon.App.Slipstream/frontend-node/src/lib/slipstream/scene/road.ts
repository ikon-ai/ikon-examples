import * as THREE from 'three';
import { FEEL, heightAt, type RoadShape } from '../rules/drive';
import type { Track } from '../track';
import { extend, LAMPLIGHT, type Light } from './light';

const KINDS = { asphalt: 0, planks: 1, stone: 2 };

/** Metres that the walls are high. */
const WALL = 1;

/** The road with its lines and kerbs, the walls, and what holds the road up where it is above the ground. */
export class Roadway {
  readonly group = new THREE.Group();
  /** The parts that lie flat. A mirror picture of the world leaves them out. */
  readonly flat = new THREE.Group();
  private readonly own = {
    uColor: { value: new THREE.Color() },
    uLines: { value: new THREE.Color() },
    uKerb: { value: new THREE.Color() },
    uKerb2: { value: new THREE.Color() },
    uSide: { value: new THREE.Color() },
    uWall: { value: new THREE.Color() },
    uStripe: { value: new THREE.Color() },
    uWet: { value: 0 },
    uKind: { value: 0 },
    uGlow: { value: 0 },
    uLength: { value: 1 },
  };
  private readonly surface = new THREE.MeshStandardMaterial({ roughness: 0.9, metalness: 0 });
  private readonly wall = new THREE.MeshStandardMaterial({ roughness: 0.55, metalness: 0, side: THREE.DoubleSide });
  private readonly under = new THREE.MeshStandardMaterial({ roughness: 0.9, side: THREE.DoubleSide });

  constructor(light: Light) {
    const uniforms = { ...light.uniforms, ...this.own };
    const varyings = 'varying vec4 vRoad; varying vec3 vMore; varying vec3 vWorld;\n';
    const vertexTop = `attribute vec4 aRoad; attribute vec3 aMore;\n${varyings}`;
    const vertex = 'vRoad = aRoad; vMore = aMore; vWorld = (modelMatrix * vec4(transformed, 1.0)).xyz;';
    extend(this.surface, uniforms, { vertexTop, vertex, top: varyings + SURFACE_TOP + LAMPLIGHT, chunks: { color_fragment: SURFACE_COLOR, roughnessmap_fragment: 'roughnessFactor = roadRough;', normal_fragment_maps: SURFACE_NORMAL, emissivemap_fragment: SURFACE_GLOW } });
    extend(this.wall, uniforms, { vertexTop, vertex, top: varyings + WALL_TOP + LAMPLIGHT, chunks: { color_fragment: WALL_COLOR, emissivemap_fragment: WALL_GLOW } });
    this.group.add(this.flat);
  }

  build(track: Track, shape: RoadShape, beside: THREE.Color) {
    this.clear();
    const { road, walls } = track;
    const u = this.own;
    u.uColor.value.set(road.color);
    u.uLines.value.set(road.lines);
    u.uKerb.value.set(road.kerb);
    u.uKerb2.value.set(road.kerb2);
    u.uSide.value.copy(beside);
    u.uWall.value.set(walls.color);
    u.uStripe.value.set(walls.stripe);
    u.uGlow.value = walls.glow;
    u.uWet.value = road.wet;
    u.uKind.value = KINDS[road.kind];
    u.uLength.value = shape.length;
    this.under.color.set(walls.color).lerp(new THREE.Color(track.sky.shade), 0.35);

    const edge = (i: number, side: number) => side * (shape.half[i] + FEEL.shoulder);
    const surface = new THREE.Mesh(
      ribbon(shape, (i) => {
        const h = shape.half[i];
        return [-h - FEEL.shoulder, -h - 1.1, -h, -h * 0.5, 0, h * 0.5, h, h + 1.1, h + FEEL.shoulder].map((d) => [d, 0]);
      }),
      this.surface,
    );
    surface.receiveShadow = true;
    this.flat.add(surface);
    for (const side of [-1, 1]) {
      const wall = new THREE.Mesh(
        ribbon(shape, (i) => [
          [edge(i, side), -0.1],
          [edge(i, side), WALL],
          [edge(i, side) + side * 0.45, WALL],
          [edge(i, side) + side * 0.45, -4.6],
        ]),
        this.wall,
      );
      wall.castShadow = wall.receiveShadow = true;
      this.group.add(wall);
    }
  }

  /** Puts pillars under the road where the ground lies deep below it. */
  support(shape: RoadShape, groundAt: (x: number, z: number) => number) {
    const slab = new THREE.Mesh(ribbon(shape, (i) => [[shape.half[i] + FEEL.shoulder, -1.1], [-shape.half[i] - FEEL.shoulder, -1.1]]), this.under);
    const places: THREE.Matrix4[] = [];
    const every = Math.round(26 / shape.gap);
    for (let i = 0; i + every / 2 < shape.n; i += every) {
      const low = groundAt(shape.x[i], shape.z[i]);
      const high = shape.y[i] - 1;
      if (high - low < 1.4) continue;
      for (const side of [-0.62, 0.62]) {
        const d = side * (shape.half[i] + FEEL.shoulder);
        places.push(new THREE.Matrix4().makeRotationY(shape.heading[i]).setPosition(shape.x[i] - shape.tz[i] * d, low - 1, shape.z[i] + shape.tx[i] * d).scale(new THREE.Vector3(1, high - low + 1, 1)));
      }
    }
    const pillars = new THREE.InstancedMesh(new THREE.CylinderGeometry(0.75, 1, 1, 12).translate(0, 0.5, 0), this.under, Math.max(1, places.length));
    pillars.count = places.length;
    places.forEach((m, k) => pillars.setMatrixAt(k, m));
    pillars.frustumCulled = false;
    pillars.receiveShadow = true;
    this.group.add(slab, pillars);
  }

  close() {
    this.clear();
    [this.surface, this.wall, this.under].forEach((m) => m.dispose());
  }

  private clear() {
    for (const parent of [this.flat, this.group]) {
      for (const child of [...parent.children]) {
        if (!(child instanceof THREE.Mesh)) continue;
        (child.geometry as THREE.BufferGeometry).dispose();
        if (child instanceof THREE.InstancedMesh) child.dispose();
        parent.remove(child);
      }
    }
  }
}

/** A band along the whole road. across gives, for a point of the road, metres to the right and metres above the road. */
function ribbon(shape: RoadShape, across: (i: number) => number[][]): THREE.BufferGeometry {
  const { n, gap, x, z, tx, tz, half, bend, line, turns } = shape;
  const wide = across(0).length;
  const place = new Float32Array((n + 1) * wide * 3);
  // Metres along, metres to the right, half the width, and how sharp the corner is
  const road = new Float32Array((n + 1) * wide * 4);
  // The best line, metres above the road, and -1 or 1 in a corner to the left or right
  const more = new Float32Array((n + 1) * wide * 3);
  const index: number[] = [];
  const corner = new Float32Array(n);
  for (const turn of turns) for (let k = 0; k <= (turn.to - turn.from + n) % n; k++) corner[(turn.from + k) % n] = turn.way;
  // A kerb begins before its corner and ends after it
  const sharp = bend.map((_, i) => Math.max(...[-9, -6, -3, 0, 3, 6, 9].map((k) => Math.abs(bend[(i + k + n) % n]))));
  for (let r = 0; r <= n; r++) {
    const i = r % n;
    across(i).forEach(([d, up], k) => {
      const v = r * wide + k;
      place.set([x[i] - tz[i] * d, heightAt(shape, i, 0, d) + up, z[i] + tx[i] * d], v * 3);
      road.set([r * gap, d, half[i], sharp[i]], v * 4);
      more.set([line[i], up, corner[i]], v * 3);
      if (r < n && k < wide - 1) index.push(v, v + 1, v + wide, v + 1, v + wide + 1, v + wide);
    });
  }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(place, 3));
  geometry.setAttribute('aRoad', new THREE.BufferAttribute(road, 4));
  geometry.setAttribute('aMore', new THREE.BufferAttribute(more, 3));
  geometry.setIndex(index);
  // Hard edges between the faces of a wall
  const hard = wide === 4 ? geometry.toNonIndexed() : geometry;
  hard.computeVertexNormals();
  return hard;
}

const SURFACE_TOP = /* glsl */ `
uniform sampler2D uNoise;
uniform float uTime;
uniform vec3 uColor;
uniform vec3 uLines;
uniform vec3 uKerb;
uniform vec3 uKerb2;
uniform vec3 uSide;
uniform float uWet;
uniform float uKind;
uniform float uLength;
uniform sampler2D uMirror;
uniform mat4 uMirrorMatrix;
uniform float uMirrorOn;
float roadRough;
float puddle;
vec2 ripple;
float band(float at, float middle, float wide, float soft) { return 1.0 - smoothstep(wide - soft, wide + soft, abs(at - middle)); }
`;

const SURFACE_COLOR = /* glsl */ `
{
  float along = vRoad.x;
  float d = vRoad.y;
  float half_ = vRoad.z;
  float off = abs(d);
  vec4 broad = texture2D(uNoise, vWorld.xz * 0.017);
  vec4 fine = texture2D(uNoise, vWorld.xz * 0.11);
  float soft = max(fwidth(d), 0.02);
  float softAlong = max(fwidth(along), 0.02);

  vec3 road = uColor * (0.82 + 0.3 * broad.r);
  roadRough = 0.82 + 0.12 * fine.g;
  if (uKind < 0.5) {
    road *= 0.9 + 0.2 * texture2D(uNoise, vWorld.xz * 0.9).b;
    // Seams where the tar was laid
    road *= 1.0 - 0.16 * band(d, half_ * 0.02, 0.05, soft);
  } else if (uKind < 1.5) {
    float board = d / 1.3;
    float id = floor(board);
    float joint = fract(along / 9.0 + fract(id * 0.37));
    road *= 0.8 + 0.34 * texture2D(uNoise, vec2(d * 0.12 + id * 0.31, along * 0.011)).r + 0.14 * fract(sin(id * 91.7 + floor(along / 9.0 + fract(id * 0.37)) * 17.3) * 43758.5);
    road *= 1.0 - 0.5 * band(fract(board), 0.0, 0.03, soft) - 0.45 * band(joint, 0.0, 0.006, softAlong / 9.0);
    roadRough = 0.42 + 0.2 * fine.g;
  } else {
    vec2 slab = vec2(along / 2.6 + 0.5 * mod(floor(d / 1.9), 2.0), d / 1.9);
    vec2 in_ = abs(fract(slab) - 0.5);
    road *= 0.8 + 0.4 * fract(sin(dot(floor(slab), vec2(12.99, 78.23))) * 43758.5);
    road *= 1.0 - 0.45 * smoothstep(0.455, 0.49, max(in_.x, in_.y));
  }

  // Rubber where everybody drives
  float worn = exp(-pow((d - vMore.x) / 1.9, 2.0)) * (0.3 + 0.35 * smoothstep(0.004, 0.02, vRoad.w));
  road *= 1.0 - worn * (0.55 + 0.45 * fine.r);
  roadRough -= worn * 0.12;

  // Lines: the edges, and short ones in the middle
  float paint = band(off, half_ - 0.42, 0.13, soft);
  paint = max(paint, band(d, 0.0, 0.08, soft) * step(fract(along / 12.0), 0.33) * 0.75);

  // The start: a chequered line, and boxes for the cars behind it
  float back = uLength - along;
  float front = min(along, back);
  vec2 chess = floor(vec2(along + 100.0, d + 100.0) / 0.9);
  float isLine = step(front, 1.35) * step(off, half_ - 0.55);
  float cheq = mod(chess.x + chess.y, 2.0);
  for (int i = 0; i < 8; i++) {
    float at = 9.0 + float(i) * 7.0 - 3.0;
    float side = mod(float(i), 2.0) < 0.5 ? -2.3 : 2.3;
    float in_ = band(d, side, 1.25, soft);
    paint = max(paint, in_ * band(back, at, 0.1, softAlong));
    paint = max(paint, max(band(d, side - 1.25, 0.07, soft), band(d, side + 1.25, 0.07, soft)) * step(at, back) * step(back, at + 1.6));
  }
  road = mix(road, uLines * (0.8 + 0.2 * fine.g), paint * (0.62 + 0.38 * broad.g));
  road = mix(road, mix(vec3(0.03), vec3(0.9), cheq), isLine * 0.92);

  // Kerbs, and what lies between them and the wall
  float isKerb = smoothstep(0.011, 0.014, vRoad.w) * smoothstep(half_ - 0.05, half_ + 0.02, off) * smoothstep(half_ + 1.12, half_ + 1.05, off);
  float stripes = smoothstep(0.5 - softAlong * 0.3, 0.5 + softAlong * 0.3, abs(fract(along / 3.2) - 0.5) * 2.0);
  vec3 side = uSide * (0.75 + 0.45 * fine.g);
  vec3 color = mix(road, side, smoothstep(half_ - soft, half_ + 0.12, off));
  color = mix(color, mix(uKerb, uKerb2, stripes) * (0.85 + 0.2 * fine.g), isKerb);
  if (off > half_ + 0.1) roadRough = 0.86;
  if (isKerb > 0.5) roadRough = 0.5;

  // Water stands in the dips
  puddle = uWet * smoothstep(0.7 - uWet * 0.42, 0.78 - uWet * 0.3, broad.r + 0.12 * fine.r) * (1.0 - 0.5 * isKerb);
  float damp = uWet * (1.0 - 0.35 * puddle);
  color *= 1.0 - 0.45 * damp;
  roadRough = mix(roadRough, mix(0.36, 0.06, puddle), uWet);
  vec2 wave = vWorld.xz * 0.6;
  ripple = (vec2(texture2D(uNoise, wave + uTime * 0.21).g, texture2D(uNoise, wave.yx - uTime * 0.17).g) - 0.5) * uWet;
  diffuseColor.rgb = color;
}`;

const SURFACE_NORMAL = /* glsl */ `
{
  vec2 grain = vec2(texture2D(uNoise, vWorld.xz * 0.5).b, texture2D(uNoise, vWorld.zx * 0.5).b) - 0.5;
  vec2 lean = mix(grain * 0.16, ripple * 0.06, uWet * 0.8);
  normal = normalize(normal + (viewMatrix * vec4(lean.x, 0.0, lean.y, 0.0)).xyz);
}`;

const SURFACE_GLOW = /* glsl */ `
{
  totalEmissiveRadiance += diffuseColor.rgb * lampLight(vWorld, vRoad.x, vRoad.y, vRoad.z + 3.0);
  if (uMirrorOn > 0.0) {
    vec4 at = uMirrorMatrix * vec4(vWorld, 1.0);
    vec2 uv = at.xy / at.w + ripple * mix(0.05, 0.016, puddle);
    // A rough road smears lights downwards
    vec3 seen = vec3(0.0);
    float smear = mix(0.05, 0.008, puddle);
    for (int i = 0; i < 6; i++) seen += min(texture2D(uMirror, uv + vec2(0.0, (float(i) - 2.0) * smear)).rgb, vec3(5.0));
    vec3 toEye = normalize(cameraPosition - vWorld);
    float shallow = 0.05 + 0.95 * pow(1.0 - max(toEye.y, 0.0), 4.0);
    totalEmissiveRadiance += seen / 6.0 * shallow * uMirrorOn * mix(0.55, 1.0, puddle) * smoothstep(0.1, 0.7, uWet);
  }
}`;

const WALL_TOP = /* glsl */ `
uniform vec3 uWall;
uniform vec3 uStripe;
uniform vec3 uKerb2;
uniform float uGlow;
float stripe;
`;

const WALL_COLOR = /* glsl */ `
{
  float along = vRoad.x;
  float up = vMore.y;
  float soft = max(fwidth(up), 0.01);
  float isOut = vMore.z * vRoad.y < -0.01 && vRoad.w > 0.008 ? 1.0 : 0.0;
  stripe = smoothstep(0.42 - soft, 0.42 + soft, up) * smoothstep(0.78 + soft, 0.78 - soft, up);
  // Arrows on the outside of a corner show where the road goes
  float point = fract(along / 2.4 + abs(up - 0.6) * 0.55);
  float arrow = step(0.5, point);
  vec3 color = uWall * (0.92 + 0.08 * step(0.012, fract(along / 4.8)));
  color = mix(color, uStripe, stripe * (1.0 - isOut));
  float board = isOut * step(0.18, up) * step(up, 0.97);
  color = mix(color, mix(uStripe, uKerb2, arrow), board);
  stripe = max(stripe * (1.0 - isOut), board * (1.0 - arrow));
  diffuseColor.rgb = color;
}`;

const WALL_GLOW = /* glsl */ `
totalEmissiveRadiance += uStripe * stripe * uGlow * 2.6 + diffuseColor.rgb * lampLight(vWorld, vRoad.x, vRoad.y, vRoad.z + 3.0) * 0.6;
`;
