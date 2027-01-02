import * as THREE from 'three';
import { HAIR_COLORS, type Look } from '../look';
import { lock } from './shapes';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

const v = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);

/** The height at which his hair begins, and what a leap hangs on to. */
export const ROOTS = 10;

function build(kind: Look['hair']): { shape: THREE.BufferGeometry; top: THREE.Vector3 } {
  const locks: THREE.BufferGeometry[] = [];
  let top: THREE.Vector3;
  if (kind === 'swirl') {
    // One thick lock that winds up to a point, like ice cream
    const points: THREE.Vector3[] = [];
    for (let i = 0; i <= 60; i++) {
      const u = i / 60;
      const r = 2.15 * (1 - u) ** 0.85 + 0.02;
      const a = u * Math.PI * 8.2;
      points.push(v(Math.cos(a) * r, u ** 0.95 * 6.4, Math.sin(a) * r));
    }
    points.push(v(0.5, 7, 0.2), v(1.2, 7.1, 0.5));
    locks.push(lock(points, [1.25, 1.2, 1.02, 0.8, 0.55, 0.3, 0.1], 18, 260));
    locks.push(lock([v(2.6, 0.4, 0.8), v(3.3, 0.2, 1.4), v(3.5, -0.9, 1.7), v(3, -1.5, 1.9), v(2.7, -1, 1.9)], [0.6, 0.55, 0.4, 0.12]), lock([v(-2.6, 0.4, 0.8), v(-3.3, 0.2, 1.4), v(-3.5, -0.9, 1.7), v(-3, -1.5, 1.9), v(-2.7, -1, 1.9)], [0.6, 0.55, 0.4, 0.12]));
    top = v(0, 6.6, 0);
  } else if (kind === 'beehive') {
    for (let i = 0; i < 7; i++) {
      const r = [2.5, 2.7, 2.5, 2.15, 1.7, 1.15, 0.5][i];
      const ring = Array.from({ length: 13 }, (_, k) => v(Math.cos((k / 12) * Math.PI * 2 + i) * r, 0.2 + i * 1.02 + Math.sin((k / 12) * Math.PI * 2) * 0.22, Math.sin((k / 12) * Math.PI * 2 + i) * r));
      locks.push(lock(ring, [0.78, 0.78], 16, 70));
    }
    const core = new THREE.SphereGeometry(2.4, 24, 18);
    core.scale(1, 1.6, 1).translate(0, 2.8, 0);
    locks.push(core.toNonIndexed());
    for (const s of [-1, 1]) locks.push(lock([v(2.4 * s, 0.2, 1.3), v(3.2 * s, -0.6, 1.9), v(3.1 * s, -2, 2), v(3.6 * s, -2.7, 2)], [0.42, 0.36, 0.26, 0.06]));
    top = v(0, 7.1, 0);
  } else if (kind === 'mohawk') {
    for (let i = 0; i < 11; i++) {
      const a = -0.75 + (i / 10) * 2.5;
      const [y, z] = [Math.cos(a) * 1.9 - 0.7, Math.sin(-a) * 2.5];
      const long = 4.4 + Math.sin((i / 10) * Math.PI) * 2;
      for (const side of [-0.24, 0.24]) locks.push(lock([v(side, y, z), v(side * 1.6, y + Math.cos(a) * long * 0.5 + 0.8, z * 1.35), v(side * 0.4, y + Math.cos(a) * long + 0.8, z * 2 - 0.7)], [0.62, 0.5, 0.05], 12, 18));
    }
    top = v(0, 6.9, -0.3);
  } else if (kind === 'curls') {
    const count = 54;
    for (let i = 0; i < count; i++) {
      const y = 1 - (i / (count - 1)) * 1.25;
      const a = i * 2.39996;
      const r = Math.sqrt(Math.max(0, 1 - y * y));
      const c = v(Math.cos(a) * r * 3, 2.1 + y * 3, Math.sin(a) * r * 2.7 - 0.2);
      if (c.z > 1.6 && c.y < 1.2) continue;
      const out = v(Math.cos(a) * r, y, Math.sin(a) * r).normalize();
      const side = Math.abs(out.y) > 0.9 ? v(1, 0, 0) : v(0, 1, 0).cross(out).normalize();
      const up = out.clone().cross(side);
      const roll = Array.from({ length: 12 }, (_, k) => {
        const t = (k / 11) * Math.PI * 3.1;
        const w = 0.92 * (1 - k / 15);
        return c.clone().addScaledVector(side, Math.cos(t) * w).addScaledVector(up, Math.sin(t) * w).addScaledVector(out, k * 0.07);
      });
      locks.push(lock(roll, [0.42, 0.4, 0.34, 0.14], 9, 26));
    }
    const core = new THREE.SphereGeometry(2.6, 24, 18);
    core.translate(0, 2.1, -0.2);
    locks.push(core.toNonIndexed());
    top = v(0, 6.2, 0);
  } else {
    // A fountain that rises from the middle and falls to all sides
    for (let i = 0; i < 30; i++) {
      const a = (i / 30) * Math.PI * 2 + (i % 3) * 0.1;
      const far = 2.6 + (i % 3) * 0.75;
      const high = 5.6 + ((i * 7) % 5) * 0.35;
      const [s, c] = [Math.sin(a), Math.cos(a)];
      const drop = c > 0.55 ? 2.6 : 0.2;
      locks.push(lock([v(s * 0.35, 0, c * 0.35), v(s * 0.5, high * 0.62, c * 0.5), v(s * far * 0.55, high, c * far * 0.5), v(s * far, high * 0.66 + drop * 0.4, c * far * 0.85), v(s * (far + 0.3), drop, c * (far + 0.2) * 0.85)], [0.55, 0.42, 0.5, 0.42, 0.06], 10, 30));
    }
    locks.push(lock([v(0, -0.5, 0), v(0, 1, 0), v(0, 2.6, 0)], [1.5, 1.2, 0.6], 20, 12));
    top = v(0, 6.3, 0);
  }
  const plain = locks.map((l) => (l.index ? l.toNonIndexed() : l));
  const shape = mergeGeometries(plain);
  [...locks, ...plain].forEach((l) => l.dispose());
  return { shape, top };
}

/** His pride. It bends when he moves and when it is hit. */
export class HairDo {
  readonly mesh: THREE.Mesh<THREE.BufferGeometry, THREE.MeshPhysicalMaterial>;
  readonly top = new THREE.Vector3();
  private readonly uniforms = { uBend: { value: new THREE.Vector3() }, uTo: { value: new THREE.Color() } };
  private kind = '';
  private at = new THREE.Vector2();
  private way = new THREE.Vector2();
  private droop = 0;

  constructor() {
    const material = new THREE.MeshPhysicalMaterial({ roughness: 0.42, sheen: 0.8, sheenRoughness: 0.35, clearcoat: 0.25, clearcoatRoughness: 0.4 });
    material.onBeforeCompile = (shader) => {
      Object.assign(shader.uniforms, this.uniforms);
      shader.vertexShader = `uniform vec3 uBend; varying float vHigh;\n${shader.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>\n${BEND}`)}`;
      shader.fragmentShader = `uniform vec3 uTo; varying float vHigh;\n${shader.fragmentShader.replace(
        '#include <color_fragment>',
        `#include <color_fragment>
        float strand = 0.5 + 0.5 * sin(vUv.x * 50.0 + sin(vUv.y * 9.0) * 1.2);
        diffuseColor.rgb = mix(diffuseColor.rgb, uTo, clamp(vHigh * 0.1, 0.0, 0.75) + strand * 0.2);
        diffuseColor.rgb *= 0.86 + 0.2 * strand;`,
      )}`;
    };
    // The strands need the place on the lock
    material.defines = { ...material.defines, USE_UV: '' };
    this.mesh = new THREE.Mesh(new THREE.BufferGeometry(), material);
    this.mesh.castShadow = true;
    this.mesh.receiveShadow = true;
    this.mesh.position.set(0, ROOTS, -0.35);
  }

  wear(look: Look) {
    if (this.kind !== look.hair) {
      this.kind = look.hair;
      this.mesh.geometry.dispose();
      const { shape, top } = build(look.hair);
      this.mesh.geometry = shape;
      this.top.copy(top);
    }
    const [from, to] = HAIR_COLORS[look.color];
    this.mesh.material.color.set(from);
    this.mesh.material.sheenColor.set(to);
    this.uniforms.uTo.value.set(to);
  }

  /** x and z: how hard it is pushed, seen by him. */
  push(x: number, z: number) {
    this.way.x += x;
    this.way.y += z;
  }

  /** droop: 0 proud to 1 when he is beaten. */
  move(dt: number, droop: number) {
    const steps = Math.max(1, Math.ceil(dt / 0.012));
    for (let i = 0; i < steps; i++) {
      const s = dt / steps;
      this.way.addScaledVector(this.at, -95 * s).multiplyScalar(Math.exp(-4.2 * s));
      this.at.addScaledVector(this.way, s);
    }
    this.at.clampLength(0, 2.6);
    this.droop += (droop - this.droop) * Math.min(1, dt * 3);
    this.uniforms.uBend.value.set(this.at.x, this.at.y, this.droop);
  }

  /** How far the top is away from its place, for what sits on it. */
  lean(to: THREE.Vector3) {
    const h = this.top.y / 6.5;
    const { x, y, z } = this.uniforms.uBend.value;
    return to.set(x * h * h + z * h * h * 3.4, this.top.y * (1 - z * 0.52), y * h * h);
  }
}

const BEND = /* glsl */ `
float h = max(0.0, position.y) / 6.5;
vHigh = position.y;
transformed.x += uBend.x * h * h + uBend.z * h * h * 3.4;
transformed.z += uBend.y * h * h;
transformed.y *= 1.0 - uBend.z * 0.52;`;
