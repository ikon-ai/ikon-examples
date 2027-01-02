import * as THREE from 'three';

/** A soft lump of a body: an ellipsoid that melts into the others. */
export interface Lump {
  at: [number, number, number];
  size: [number, number, number];
  /** How softly it melts into the others, in metres. */
  melt?: number;
  /** Also on the other side of the body. */
  twin?: boolean;
}

export type Vec = [number, number, number];

/** A shape made of lumps, as a distance field: negative inside. */
export class Shape {
  private readonly lumps: Lump[];

  constructor(lumps: Lump[]) {
    this.lumps = lumps.flatMap((l) => (l.twin ? [l, { ...l, at: [-l.at[0], l.at[1], l.at[2]] as Vec }] : [l]));
  }

  distance(x: number, y: number, z: number): number {
    let sum = 0;
    let first = true;
    for (const { at, size, melt = 0.18 } of this.lumps) {
      const [px, py, pz] = [x - at[0], y - at[1], z - at[2]];
      const a = Math.hypot(px / size[0], py / size[1], pz / size[2]);
      const b = Math.hypot(px / size[0] ** 2, py / size[1] ** 2, pz / size[2] ** 2);
      const d = b < 1e-6 ? -Math.min(...size) : (a * (a - 1)) / b;
      if (first) {
        sum = d;
        first = false;
        continue;
      }
      const h = Math.max(melt - Math.abs(sum - d), 0) / melt;
      sum = Math.min(sum, d) - (h * h * h * melt) / 6;
    }
    return sum;
  }

  normal(x: number, y: number, z: number, to: THREE.Vector3): THREE.Vector3 {
    const e = 0.012;
    return to
      .set(this.distance(x + e, y, z) - this.distance(x - e, y, z), this.distance(x, y + e, z) - this.distance(x, y - e, z), this.distance(x, y, z + e) - this.distance(x, y, z - e))
      .normalize();
  }

  /** The outermost place of the skin on a ray that starts at from. */
  hit(from: THREE.Vector3, way: THREE.Vector3, far = 3, to = new THREE.Vector3()): THREE.Vector3 {
    let t = far;
    for (let i = 0; i < 70; i++) {
      const d = this.distance(from.x + way.x * t, from.y + way.y * t, from.z + way.z * t);
      if (d < 0.002) break;
      t -= d * 0.8;
      if (t < 0) {
        t = 0;
        break;
      }
    }
    return to.copy(from).addScaledVector(way, t);
  }

  /** How far forward the skin is at a place of the face. */
  front(x: number, y: number): number {
    return this.hit(new THREE.Vector3(x, y, -0.5), new THREE.Vector3(0, 0, 1), 3.2).z;
  }
}

/** What the corners of a soft shape know: how much they move with the head, and how much they wobble. */
export interface Flesh {
  /** 0 below the neck to 1 on the head. */
  head: (y: number, z: number) => number;
  /** 0 firm to 1 for the softest part of the belly. */
  soft: (x: number, y: number, z: number) => number;
}

export type Paint = (at: THREE.Vector3, normal: THREE.Vector3, to: THREE.Color) => void;

/** Pulls a ball over a shape like a skin. */
export function skin(shape: Shape, middle: THREE.Vector3, detail: number, paint: Paint, flesh: Flesh): THREE.BufferGeometry {
  const ball = welded(detail);
  const place = ball.getAttribute('position');
  const count = place.count;
  const normals = new Float32Array(count * 3);
  const colors = new Float32Array(count * 3);
  const heads = new Float32Array(count);
  const softs = new Float32Array(count);
  const [way, at, normal, color] = [new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3(), new THREE.Color()];
  for (let i = 0; i < count; i++) {
    way.fromBufferAttribute(place, i).normalize();
    shape.hit(middle, way, 3, at);
    shape.normal(at.x, at.y, at.z, normal);
    paint(at, normal, color);
    place.setXYZ(i, at.x, at.y, at.z);
    normal.toArray(normals, i * 3);
    color.toArray(colors, i * 3);
    heads[i] = flesh.head(at.y, at.z);
    softs[i] = flesh.soft(at.x, at.y, at.z);
  }
  ball.setAttribute('normal', new THREE.BufferAttribute(normals, 3));
  ball.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  ball.setAttribute('aAt', ball.getAttribute('position'));
  ball.setAttribute('aOut', ball.getAttribute('normal'));
  ball.setAttribute('aHead', new THREE.BufferAttribute(heads, 1));
  ball.setAttribute('aSoft', new THREE.BufferAttribute(softs, 1));
  return ball;
}

/** A thick satin band around a body, at a height that may dip in front. */
export function band(shape: Shape, height: (turn: number) => number, wide: number, thick: number, flesh: Flesh): THREE.BufferGeometry {
  const around = 96;
  const across = 12;
  const [places, normals, heads, softs, colors, ats, outs, index]: number[][] = [[], [], [], [], [], [], [], []];
  const [from, way, at, out] = [new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3()];
  for (let i = 0; i <= around; i++) {
    const turn = (i / around) * Math.PI * 2;
    way.set(Math.sin(turn), 0, Math.cos(turn));
    for (let j = 0; j <= across; j++) {
      const s = (j / across) * Math.PI * 2;
      const up = Math.cos(s) * wide * 0.5;
      const y = height(turn) + Math.sign(up) * Math.abs(up) ** 0.8 * (wide * 0.5) ** 0.2;
      from.set(0, y, 0);
      shape.hit(from, way, 2.6, at);
      shape.normal(at.x, at.y, at.z, out);
      ats.push(at.x, at.y, at.z);
      outs.push(out.x, out.y, out.z);
      const lift = Math.sin(s) * thick * 0.5 + thick * 0.3 + 0.012 * Math.sin(turn * 38) * Math.sin(s);
      at.addScaledVector(way, lift);
      out.copy(way).multiplyScalar(Math.sin(s) + 0.25).setY(Math.cos(s) * 0.9).normalize();
      places.push(at.x, at.y, at.z);
      normals.push(out.x, out.y, out.z);
      heads.push(flesh.head(y, at.z));
      softs.push(flesh.soft(at.x, y, at.z));
      colors.push(1, 1, 1);
      if (i < around && j < across) {
        const a = i * (across + 1) + j;
        const b = a + across + 1;
        index.push(a, a + 1, b, b, a + 1, b + 1);
      }
    }
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(places, 3));
  g.setAttribute('normal', new THREE.Float32BufferAttribute(normals, 3));
  g.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
  g.setAttribute('aAt', new THREE.Float32BufferAttribute(ats, 3));
  g.setAttribute('aOut', new THREE.Float32BufferAttribute(outs, 3));
  g.setAttribute('aHead', new THREE.Float32BufferAttribute(heads, 1));
  g.setAttribute('aSoft', new THREE.Float32BufferAttribute(softs, 1));
  g.setIndex(index);
  return g;
}

const balls = new Map<number, THREE.BufferGeometry>();

/** A ball of even triangles that share their corners. */
function welded(detail: number): THREE.BufferGeometry {
  let ball = balls.get(detail);
  if (!ball) {
    const raw = new THREE.IcosahedronGeometry(1, detail).getAttribute('position');
    const known = new Map<string, number>();
    const [places, index]: number[][] = [[], []];
    for (let i = 0; i < raw.count; i++) {
      const [x, y, z] = [raw.getX(i), raw.getY(i), raw.getZ(i)];
      const key = `${Math.round(x * 2e4)} ${Math.round(y * 2e4)} ${Math.round(z * 2e4)}`;
      let n = known.get(key);
      if (n === undefined) {
        n = places.length / 3;
        known.set(key, n);
        places.push(x, y, z);
      }
      index.push(n);
    }
    ball = new THREE.BufferGeometry();
    ball.setAttribute('position', new THREE.Float32BufferAttribute(places, 3));
    ball.setIndex(index);
    balls.set(detail, ball);
  }
  return ball.clone();
}

/** 0 at from to 1 at to, softly. from may be the higher one. */
export const smooth = (from: number, to: number, x: number) => {
  const t = Math.min(1, Math.max(0, (x - from) / (to - from)));
  return t * t * (3 - 2 * t);
};
