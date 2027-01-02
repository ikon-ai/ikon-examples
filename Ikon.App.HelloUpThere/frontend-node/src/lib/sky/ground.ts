import * as THREE from 'three';

/** From the middle of the world to the sea. The same as Globe.Radius. */
export const RADIUS = 8;
const SEA_BED = 0.34;

export interface Bump {
  x: number;
  y: number;
  z: number;
  wide: number;
  high: number;
}

export interface LandData {
  seed: number;
  bumps: Bump[];
}

/** Numbers from 0 to 1 that are the same every time. */
export function randomFrom(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function hash(x: number, y: number, z: number) {
  let h = (Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(z, 1440662683)) | 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177);
  return ((h ^ (h >>> 16)) >>> 0) / 4294967296;
}

/** Soft noise from 0 to 1 at a point in space. */
export function noise(x: number, y: number, z: number): number {
  const [i, j, k] = [Math.floor(x), Math.floor(y), Math.floor(z)];
  const ease = (t: number) => t * t * (3 - 2 * t);
  const [u, v, w] = [ease(x - i), ease(y - j), ease(z - k)];
  const mix = (a: number, b: number, t: number) => a + (b - a) * t;
  const row = (dy: number, dz: number) => mix(hash(i, j + dy, k + dz), hash(i + 1, j + dy, k + dz), u);
  return mix(mix(row(0, 0), row(1, 0), v), mix(row(0, 1), row(1, 1), v), w);
}

const rough = (x: number, y: number, z: number, scale: number) => noise(x * scale, y * scale, z * scale) * 0.65 + noise(x * scale * 2.3 + 9, y * scale * 2.3, z * scale * 2.3) * 0.35;

/** The shape of the land. The sum of hills is the same as Land.Height; the small unevenness is only for the eye. */
export class Ground {
  constructor(readonly land: LandData) {}

  /** Height above the sea, negative below it. */
  height(x: number, y: number, z: number): number {
    let sum = -SEA_BED;
    for (const b of this.land.bumps) sum += b.high * Math.exp((x * b.x + y * b.y + z * b.z - 1) / (b.wide * b.wide));
    const above = Math.max(0, Math.min(1, (sum - 0.05) * 2.5));
    // Hills are uneven, and the village stands on smooth ground
    const wild = THREE.MathUtils.smoothstep(sum, 0.62, 1.2);
    return sum + (rough(x, y, z, 7) - 0.5) * (0.1 * above + 0.38 * wild) + (rough(x + 4, y, z, 17) - 0.5) * 0.05 * above;
  }

  /** The point on the ground, or on the sea, in a direction. */
  at(dir: THREE.Vector3, out = new THREE.Vector3(), above = 0): THREE.Vector3 {
    return out.copy(dir).multiplyScalar(RADIUS + Math.max(-0.03, this.height(dir.x, dir.y, dir.z)) + above);
  }

  normal(dir: THREE.Vector3, out = new THREE.Vector3()): THREE.Vector3 {
    const side = new THREE.Vector3(0, 1, 0).cross(dir);
    if (side.lengthSq() < 1e-4) side.set(1, 0, 0);
    side.normalize();
    const up = dir.clone().cross(side);
    const e = 0.012;
    const p = (a: number, b: number) => {
      const d = dir.clone().addScaledVector(side, a).addScaledVector(up, b).normalize();
      return d.multiplyScalar(RADIUS + this.height(d.x, d.y, d.z));
    };
    return out.copy(p(e, 0).sub(p(-e, 0))).cross(p(0, e).sub(p(0, -e))).normalize();
  }
}

/** A round ball of even triangles that share their corners. */
export function ball(times: number): { corners: THREE.Vector3[]; index: number[] } {
  const t = (1 + Math.sqrt(5)) / 2;
  const corners = [
    [-1, t, 0], [1, t, 0], [-1, -t, 0], [1, -t, 0], [0, -1, t], [0, 1, t], [0, -1, -t], [0, 1, -t], [t, 0, -1], [t, 0, 1], [-t, 0, -1], [-t, 0, 1],
  ].map((c) => new THREE.Vector3(...(c as [number, number, number])).normalize());
  let index = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
  for (let n = 0; n < times; n++) {
    const middles = new Map<number, number>();
    const middle = (a: number, b: number) => {
      const key = a < b ? a * 1e6 + b : b * 1e6 + a;
      let at = middles.get(key);
      if (at === undefined) {
        at = corners.push(corners[a].clone().add(corners[b]).normalize()) - 1;
        middles.set(key, at);
      }
      return at;
    };
    const finer: number[] = [];
    for (let i = 0; i < index.length; i += 3) {
      const [a, b, c] = [index[i], index[i + 1], index[i + 2]];
      const [ab, bc, ca] = [middle(a, b), middle(b, c), middle(c, a)];
      finer.push(a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca);
    }
    index = finer;
  }
  return { corners, index };
}
