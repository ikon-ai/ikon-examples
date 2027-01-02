import * as THREE from 'three';

const RINGS = 16;
const SIDES = 14;

const [a, b, along, side, up, point] = Array.from({ length: 6 }, () => new THREE.Vector3());

/** A soft tube that bends from one place to another, for arms, legs and long necks. */
export class Limb {
  readonly mesh: THREE.Mesh;
  private readonly place: THREE.BufferAttribute;
  private readonly normal: THREE.BufferAttribute;

  /** thick: the radius at 0 (the body) to 1 (the hand). */
  constructor(material: THREE.Material, private readonly thick: (t: number) => number) {
    const g = new THREE.BufferGeometry();
    const count = (RINGS + 1) * (SIDES + 1);
    this.place = new THREE.BufferAttribute(new Float32Array(count * 3), 3);
    this.normal = new THREE.BufferAttribute(new Float32Array(count * 3), 3);
    g.setAttribute('position', this.place);
    g.setAttribute('normal', this.normal);
    const index: number[] = [];
    for (let i = 0; i < RINGS; i++) {
      for (let j = 0; j < SIDES; j++) {
        const n = i * (SIDES + 1) + j;
        index.push(n, n + 1, n + SIDES + 1, n + SIDES + 1, n + 1, n + SIDES + 2);
      }
    }
    g.setIndex(index);
    this.mesh = new THREE.Mesh(g, material);
    this.mesh.castShadow = this.mesh.receiveShadow = true;
    this.mesh.frustumCulled = false;
  }

  /** Bends the tube from one place over another to a third. */
  reach(from: THREE.Vector3, over: THREE.Vector3, to: THREE.Vector3, fat = 1) {
    side.set(0, 0, 0);
    for (let i = 0; i <= RINGS; i++) {
      const t = i / RINGS;
      const s = 1 - t;
      point.set(0, 0, 0).addScaledVector(from, s * s).addScaledVector(over, 2 * s * t).addScaledVector(to, t * t);
      a.subVectors(over, from).multiplyScalar(s);
      b.subVectors(to, over).multiplyScalar(t);
      along.addVectors(a, b).normalize();
      if (i === 0) side.set(Math.abs(along.y) > 0.9 ? 1 : 0, Math.abs(along.y) > 0.9 ? 0 : 1, 0);
      side.addScaledVector(along, -side.dot(along)).normalize();
      up.crossVectors(along, side);
      const r = this.thick(t) * fat;
      for (let j = 0; j <= SIDES; j++) {
        const turn = (j / SIDES) * Math.PI * 2;
        const [c, n] = [Math.cos(turn), Math.sin(turn)];
        const k = i * (SIDES + 1) + j;
        const [nx, ny, nz] = [side.x * c + up.x * n, side.y * c + up.y * n, side.z * c + up.z * n];
        this.normal.setXYZ(k, nx, ny, nz);
        this.place.setXYZ(k, point.x + nx * r, point.y + ny * r, point.z + nz * r);
      }
    }
    this.place.needsUpdate = this.normal.needsUpdate = true;
  }
}
