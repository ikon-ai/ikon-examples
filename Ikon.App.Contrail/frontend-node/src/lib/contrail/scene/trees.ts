import * as THREE from 'three';
import { randomFrom } from '../look';
import { HALF, type World } from '../world';
import type { Land } from './land';
import type { Light } from './light';
import { Kit, paintMaterial } from './paint';

const PIECE = 512;
const SEEN = 2600;

/** Trees, in patches that are drawn only near the eye. From farther away the land has the colour of forest. */
export class Trees {
  readonly group = new THREE.Group();
  private readonly shapes: THREE.BufferGeometry[];
  private readonly material: THREE.ShaderMaterial;
  private readonly patches: { x: number; z: number; mesh: THREE.InstancedMesh }[] = [];

  constructor(world: World, land: Land, light: Light, share: number) {
    this.material = paintMaterial(light);
    const spruce = new Kit().add(new THREE.ConeGeometry(2.5, 6, 7), '#24492B', { y: 5 }).add(new THREE.ConeGeometry(1.8, 5, 7), '#2E5A33', { y: 8.4 });
    const birch = new Kit().add(new THREE.CylinderGeometry(0.22, 0.3, 4, 5), '#CFC6B4', { y: 2 }).add(new THREE.IcosahedronGeometry(2.7, 1), '#5C8A35', { y: 6, sy: 1.25 });
    this.shapes = [spruce.build(), birch.build()];
    const random = randomFrom(404);
    const count = Math.round(420 * share);
    for (let z = -HALF; z < HALF; z += PIECE) {
      for (let x = -HALF; x < HALF; x += PIECE) {
        const kinds: THREE.Matrix4[][] = [[], []];
        for (let i = 0; i < count; i++) {
          const [tx, tz] = [x + random() * PIECE, z + random() * PIECE];
          const wood = land.forest(tx, tz);
          const h = world.bed(tx, tz);
          // A few stand alone in the fields
          if (h < 5 || h > 640 || random() > (wood > 0.4 ? wood : 0.05) || world.slope(tx, tz) > 0.8 || this.isKept(world, tx, tz)) continue;
          const size = 0.6 + random() ** 2 * 0.9;
          const isSpruce = random() < (h > 160 ? 0.95 : 0.55);
          kinds[isSpruce ? 0 : 1].push(new THREE.Matrix4().compose(new THREE.Vector3(tx, h - 0.4, tz), new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), random() * 6.3), new THREE.Vector3(size, size * (0.85 + random() * 0.4), size)));
        }
        kinds.forEach((list, k) => {
          if (list.length === 0) return;
          const mesh = new THREE.InstancedMesh(this.shapes[k], this.material, list.length);
          list.forEach((m, i) => mesh.setMatrixAt(i, m));
          mesh.computeBoundingSphere();
          this.patches.push({ x: x + PIECE / 2, z: z + PIECE / 2, mesh });
          this.group.add(mesh);
        });
      }
    }
  }

  see(eye: THREE.Vector3) {
    for (const p of this.patches) p.mesh.visible = Math.hypot(eye.x - p.x, eye.y, eye.z - p.z) < SEEN;
  }

  close() {
    this.patches.forEach((p) => p.mesh.dispose());
    this.shapes.forEach((s) => s.dispose());
    this.material.dispose();
  }

  private isKept(world: World, x: number, z: number) {
    return (
      world.places.some((p) => p.kind !== 'mountain' && p.kind !== 'windmills' && Math.hypot(x - p.x, z - p.z) < p.size * 0.9) ||
      world.airfields.some((a) => {
        const { along, beside } = world.onAirfield(a, x, z);
        return Math.abs(along) < a.length / 2 + 350 && Math.abs(beside) < 120;
      })
    );
  }
}
