import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

const V = THREE.Vector3;

/** A tube through some points whose thickness changes on the way, closed and round at both ends. */
export function lock(points: THREE.Vector3[], radii: number[], sides = 12, steps = 40): THREE.BufferGeometry {
  const curve = new THREE.CatmullRomCurve3(points);
  const frames = curve.computeFrenetFrames(steps);
  const radiusAt = (u: number) => {
    const k = u * (radii.length - 1);
    const i = Math.min(radii.length - 2, Math.floor(k));
    const s = k - i;
    return radii[i] + (radii[i + 1] - radii[i]) * s * s * (3 - 2 * s);
  };
  const place: number[] = [];
  const uv: number[] = [];
  const index: number[] = [];
  const rows: { at: THREE.Vector3; r: number; k: number; u: number }[] = [];
  const cap = 4;
  for (let i = cap; i > 0; i--) rows.push({ at: curve.getPointAt(0).addScaledVector(frames.tangents[0], -radiusAt(0) * Math.sin(((i / cap) * Math.PI) / 2)), r: radiusAt(0) * Math.cos(((i / cap) * Math.PI) / 2), k: 0, u: 0 });
  for (let i = 0; i <= steps; i++) rows.push({ at: curve.getPointAt(i / steps), r: radiusAt(i / steps), k: i, u: i / steps });
  for (let i = 1; i <= cap; i++) rows.push({ at: curve.getPointAt(1).addScaledVector(frames.tangents[steps], radiusAt(1) * Math.sin(((i / cap) * Math.PI) / 2)), r: radiusAt(1) * Math.cos(((i / cap) * Math.PI) / 2), k: steps, u: 1 });
  rows.forEach(({ at, r, k, u }, row) => {
    for (let s = 0; s <= sides; s++) {
      const a = (s / sides) * Math.PI * 2;
      const p = at.clone().addScaledVector(frames.normals[k], Math.cos(a) * r).addScaledVector(frames.binormals[k], Math.sin(a) * r);
      place.push(p.x, p.y, p.z);
      uv.push(s / sides, u);
      if (row > 0 && s > 0) {
        const [a0, b0] = [(row - 1) * (sides + 1) + s - 1, row * (sides + 1) + s - 1];
        index.push(a0, a0 + 1, b0, a0 + 1, b0 + 1, b0);
      }
    }
  });
  const shape = new THREE.BufferGeometry();
  shape.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
  shape.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2));
  shape.setIndex(index);
  shape.computeVertexNormals();
  weldSeam(shape, sides);
  return shape;
}

/** The first and the last corner of a ring are the same place, so they need the same normal. */
function weldSeam(shape: THREE.BufferGeometry, sides: number) {
  const normal = shape.getAttribute('normal');
  for (let row = 0; row < normal.count / (sides + 1); row++) {
    const [a, b] = [row * (sides + 1), row * (sides + 1) + sides];
    const n = new V(normal.getX(a) + normal.getX(b), normal.getY(a) + normal.getY(b), normal.getZ(a) + normal.getZ(b)).normalize();
    normal.setXYZ(a, n.x, n.y, n.z);
    normal.setXYZ(b, n.x, n.y, n.z);
  }
}

/** Joins shapes into one, each in its own colour. */
export function join(parts: { shape: THREE.BufferGeometry; color?: THREE.ColorRepresentation; at?: THREE.Matrix4 }[]): THREE.BufferGeometry {
  const ready = parts.map(({ shape, color = '#ffffff', at }) => {
    const plain = shape.index ? shape.toNonIndexed() : shape.clone();
    if (at) plain.applyMatrix4(at);
    const c = new THREE.Color(color);
    const count = plain.getAttribute('position').count;
    const colors = new Float32Array(count * 3);
    for (let i = 0; i < count; i++) colors.set([c.r, c.g, c.b], i * 3);
    plain.setAttribute('color', new THREE.BufferAttribute(colors, 3));
    if (!plain.getAttribute('uv')) plain.setAttribute('uv', new THREE.BufferAttribute(new Float32Array(count * 2), 2));
    for (const name of Object.keys(plain.attributes)) if (!['position', 'normal', 'uv', 'color'].includes(name)) plain.deleteAttribute(name);
    shape.dispose();
    return plain;
  });
  const whole = mergeGeometries(ready);
  ready.forEach((shape) => shape.dispose());
  return whole;
}

export const at = (x: number, y: number, z: number, rx = 0, ry = 0, rz = 0, sx = 1, sy = sx, sz = sx) =>
  new THREE.Matrix4().compose(new V(x, y, z), new THREE.Quaternion().setFromEuler(new THREE.Euler(rx, ry, rz)), new V(sx, sy, sz));

/** A smooth skin around blobs that melt into each other. Every place on it has to be seen from the middle. */
export function skin(blobs: { x: number; y: number; z: number; r: number; flat?: number }[], middle: THREE.Vector3, melt: number, color: (p: THREE.Vector3) => THREE.Color): THREE.BufferGeometry {
  const far = (p: THREE.Vector3) => {
    let d = 1e9;
    for (const b of blobs) {
      const one = Math.hypot(p.x - b.x, (p.y - b.y) / (b.flat ?? 1), p.z - b.z) - b.r;
      const h = Math.max(0, Math.min(1, 0.5 + (0.5 * (d - one)) / melt));
      d = d > 1e8 ? one : d * (1 - h) + one * h - melt * h * (1 - h);
    }
    return d;
  };
  const shape = new THREE.SphereGeometry(1, 96, 72);
  const place = shape.getAttribute('position');
  const colors = new Float32Array(place.count * 3);
  const p = new V();
  const way = new V();
  for (let i = 0; i < place.count; i++) {
    way.fromBufferAttribute(place, i).normalize();
    let t = 14;
    for (let k = 0; k < 60; k++) t -= far(p.copy(middle).addScaledVector(way, t)) * 0.7;
    p.copy(middle).addScaledVector(way, t);
    place.setXYZ(i, p.x, p.y, p.z);
    const c = color(p);
    colors.set([c.r, c.g, c.b], i * 3);
  }
  shape.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  shape.computeVertexNormals();
  weldSeam(shape, 96);
  return shape;
}

/** An arm without bones: a tube that is bent anew in every frame. */
export class Noodle {
  readonly mesh: THREE.Mesh<THREE.BufferGeometry, THREE.Material>;
  private static readonly RINGS = 18;
  private static readonly SIDES = 12;

  constructor(material: THREE.Material, private readonly thick: [number, number]) {
    const { RINGS, SIDES } = Noodle;
    const shape = new THREE.BufferGeometry();
    const count = (RINGS + 1) * (SIDES + 1);
    shape.setAttribute('position', new THREE.BufferAttribute(new Float32Array(count * 3), 3).setUsage(THREE.DynamicDrawUsage));
    shape.setAttribute('normal', new THREE.BufferAttribute(new Float32Array(count * 3), 3).setUsage(THREE.DynamicDrawUsage));
    const uv: number[] = [];
    const index: number[] = [];
    for (let i = 0; i <= RINGS; i++)
      for (let s = 0; s <= SIDES; s++) {
        uv.push(s / SIDES, i / RINGS);
        if (i > 0 && s > 0) {
          const [a, b] = [(i - 1) * (SIDES + 1) + s - 1, i * (SIDES + 1) + s - 1];
          index.push(a, a + 1, b, a + 1, b + 1, b);
        }
      }
    shape.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2));
    shape.setIndex(index);
    this.mesh = new THREE.Mesh(shape, material);
    this.mesh.frustumCulled = false;
    this.mesh.castShadow = true;
  }

  /** From the shoulder over the elbow to the hand. Returns the way it comes to the hand. */
  bend(from: THREE.Vector3, over: THREE.Vector3, to: THREE.Vector3): THREE.Vector3 {
    const { RINGS, SIDES } = Noodle;
    const place = this.mesh.geometry.getAttribute('position') as THREE.BufferAttribute;
    const normal = this.mesh.geometry.getAttribute('normal') as THREE.BufferAttribute;
    const p = new V();
    const way = new V();
    const side = new V();
    const up = new V();
    for (let i = 0; i <= RINGS; i++) {
      const u = i / RINGS;
      const [a, b, c] = [(1 - u) * (1 - u), 2 * u * (1 - u), u * u];
      p.set(from.x * a + over.x * b + to.x * c, from.y * a + over.y * b + to.y * c, from.z * a + over.z * b + to.z * c);
      way.subVectors(over, from).multiplyScalar(1 - u).addScaledVector(to, u).addScaledVector(over, -u).normalize();
      side.set(way.z, 0, -way.x);
      if (side.lengthSq() < 0.0004) side.set(1, 0, 0);
      side.normalize();
      up.crossVectors(way, side).normalize();
      const r = this.thick[0] + (this.thick[1] - this.thick[0]) * u;
      for (let s = 0; s <= SIDES; s++) {
        const k = i * (SIDES + 1) + s;
        const turn = (s / SIDES) * Math.PI * 2;
        const [cos, sin] = [Math.cos(turn), Math.sin(turn)];
        const [nx, ny, nz] = [side.x * cos + up.x * sin, side.y * cos + up.y * sin, side.z * cos + up.z * sin];
        place.setXYZ(k, p.x + nx * r, p.y + ny * r, p.z + nz * r);
        normal.setXYZ(k, nx, ny, nz);
      }
    }
    place.needsUpdate = true;
    normal.needsUpdate = true;
    return way;
  }
}

export const ease = (u: number) => {
  const v = Math.max(0, Math.min(1, u));
  return v * v * (3 - 2 * v);
};
export const mix = (a: number, b: number, u: number) => a + (b - a) * u;

/** Frees everything that a part of the picture has made. */
export function dispose(root: THREE.Object3D) {
  root.traverse((one) => {
    if (!(one instanceof THREE.Mesh || one instanceof THREE.Sprite)) return;
    if (one instanceof THREE.Mesh) (one.geometry as THREE.BufferGeometry).dispose();
    for (const material of ([] as THREE.Material[]).concat(one.material as THREE.Material)) {
      for (const value of Object.values(material)) if (value instanceof THREE.Texture) value.dispose();
      material.dispose();
    }
  });
}
