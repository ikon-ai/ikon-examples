import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

const color = new THREE.Color();
const euler = new THREE.Euler();
const quaternion = new THREE.Quaternion();
const matrix = new THREE.Matrix4();
const one = new THREE.Vector3(1, 1, 1);
const place = new THREE.Vector3();

type Turn = [number, number, number];

/** Puts simple coloured shapes together into one geometry, so that a whole model is drawn at once. */
export class Kit {
  private readonly parts: THREE.BufferGeometry[] = [];

  add(shape: THREE.BufferGeometry, paint: string, x = 0, y = 0, z = 0, turn: Turn = [0, 0, 0]): this {
    const g = shape.index ? shape.toNonIndexed() : shape;
    for (const name of Object.keys(g.attributes)) if (name !== 'position' && name !== 'normal') g.deleteAttribute(name);
    g.applyMatrix4(matrix.compose(place.set(x, y, z), quaternion.setFromEuler(euler.set(...turn)), one));
    color.set(paint);
    const n = g.getAttribute('position').count;
    const colors = new Float32Array(n * 3);
    for (let i = 0; i < n; i++) color.toArray(colors, i * 3);
    g.setAttribute('color', new THREE.BufferAttribute(colors, 3));
    this.parts.push(g);
    return this;
  }

  /** A finished model, in its own colours. */
  model(kit: Kit, x = 0, y = 0, z = 0, turn = 0): this {
    return this.ready(kit.build().rotateY(turn).translate(x, y, z));
  }

  /** Something that has its colours and its place already. */
  ready(shape: THREE.BufferGeometry): this {
    this.parts.push(shape);
    return this;
  }

  /** A box that stands on y. */
  box(paint: string, w: number, h: number, d: number, x = 0, y = 0, z = 0, turn = 0): this {
    return this.add(new THREE.BoxGeometry(w, h, d), paint, x, y + h / 2, z, [0, turn, 0]);
  }

  /** A round post that stands on y. */
  post(paint: string, low: number, high: number, h: number, x = 0, y = 0, z = 0, sides = 10): this {
    return this.add(new THREE.CylinderGeometry(high, low, h, sides), paint, x, y + h / 2, z);
  }

  /** A turned shape: pairs of radius and height from the bottom up. */
  lathe(paint: string, profile: [number, number][], x = 0, y = 0, z = 0, sides = 20): this {
    return this.add(new THREE.LatheGeometry(profile.map(([r, h]) => new THREE.Vector2(Math.max(r, 0.001), h)), sides), paint, x, y, z);
  }

  /** A tube between two points. */
  bar(paint: string, from: Turn, to: Turn, thick: number, sides = 6): this {
    const a = new THREE.Vector3(...from);
    const b = new THREE.Vector3(...to);
    const g = new THREE.CylinderGeometry(thick, thick, a.distanceTo(b), sides);
    g.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), b.clone().sub(a).normalize()));
    return this.add(g, paint, (a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2);
  }

  /** A roof with two slopes over a box, its ridge along x. */
  gable(paint: string, w: number, h: number, d: number, x = 0, y = 0, z = 0, turn = 0): this {
    const s = new THREE.Shape([new THREE.Vector2(-d / 2, 0), new THREE.Vector2(d / 2, 0), new THREE.Vector2(0, h)]);
    const g = new THREE.ExtrudeGeometry(s, { depth: w, bevelEnabled: false }).translate(0, 0, -w / 2).rotateY(Math.PI / 2);
    return this.add(g, paint, x, y, z, [0, turn, 0]);
  }

  /** A roof that slopes to a point or to a flat top. */
  hip(paint: string, w: number, h: number, d: number, x = 0, y = 0, z = 0, top = 0): this {
    const g = new THREE.CylinderGeometry(top * Math.SQRT1_2, Math.SQRT1_2, 1, 4, 1).rotateY(Math.PI / 4).toNonIndexed();
    g.computeVertexNormals();
    return this.add(g.scale(w, h, d), paint, x, y + h / 2, z);
  }

  build(): THREE.BufferGeometry {
    const g = mergeGeometries(this.parts);
    this.parts.forEach((p) => p.dispose());
    return g;
  }
}
