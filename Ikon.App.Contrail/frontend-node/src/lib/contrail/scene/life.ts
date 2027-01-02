import * as THREE from 'three';
import type { SkyWorld } from '../../../generated/protocol/sky-world';
import { clamp, RAD, randomFrom, smooth } from '../look';
import type { World } from '../world';
import type { Light } from './light';
import { GLOSS, LAMP, Kit, MATTE, paintMaterial } from './paint';

/** Seconds that the whales stay up. The same as Wildlife.StayUp in C#. */
const STAY = 24;

interface Boat {
  mesh: THREE.Object3D;
  x: number;
  z: number;
  far: number;
  pace: number;
  start: number;
}

/** What moves by itself: the lost balloon, the whales, sailing boats, gulls, and the boat that fetches a pilot. */
export class Life {
  readonly group = new THREE.Group();
  private readonly material: THREE.ShaderMaterial;
  private readonly shapes: THREE.BufferGeometry[] = [];
  private readonly balloon: THREE.Mesh;
  private readonly whales: THREE.Mesh[] = [];
  private readonly boats: Boat[] = [];
  private readonly gulls: THREE.InstancedMesh;
  private readonly rescue: THREE.Mesh;
  private news: SkyWorld | null = null;
  private newsAt = 0;
  private rescueAt = -1;

  constructor(world: World, light: Light) {
    this.material = paintMaterial(light);
    this.balloon = this.make(balloon());
    for (let i = 0; i < 3; i++) this.whales.push(this.make(whale()));
    const random = randomFrom(88);
    const sail = [boat('#F4EFE4', '#FFFDF6'), boat('#B8433A', '#F9E7C4')].map((k) => k.build());
    this.shapes.push(...sail);
    for (let i = 0; i < 400 && this.boats.length < 16; i++) {
      const [x, z, far] = [(random() - 0.5) * 12000, (random() - 0.5) * 12000, 180 + random() * 260];
      if (Array.from({ length: 12 }, (_, k) => world.bed(x + Math.sin(k) * far, z + Math.cos(k) * far)).some((h) => h > -4)) continue;
      const mesh = new THREE.Mesh(sail[i % 2], this.material);
      this.group.add(mesh);
      this.boats.push({ mesh, x, z, far, pace: (3 + random() * 2) / far, start: random() * 6.3 });
    }
    const wing = new Kit()
      .add(new THREE.PlaneGeometry(1.5, 0.4).rotateX(-Math.PI / 2), '#FFFFFF', { x: 0.75, rz: 0.25 })
      .add(new THREE.PlaneGeometry(1.5, 0.4).rotateX(-Math.PI / 2), '#FFFFFF', { x: -0.75, rz: -0.25 })
      .add(new THREE.SphereGeometry(0.22, 6, 5), '#FFFFFF', { sz: 2.4 })
      .build();
    this.shapes.push(wing);
    this.gulls = new THREE.InstancedMesh(wing, this.material.clone(), 42);
    this.gulls.material = this.gulls.material as THREE.ShaderMaterial;
    (this.gulls.material as THREE.ShaderMaterial).side = THREE.DoubleSide;
    (this.gulls.material as THREE.ShaderMaterial).uniforms = this.material.uniforms;
    this.gulls.frustumCulled = false;
    this.group.add(this.gulls);
    this.rescue = this.make(rescueBoat());
    this.rescue.visible = false;
  }

  hear(news: SkyWorld, now: number) {
    this.news = news;
    this.newsAt = now;
  }

  /** swimmer: where a pilot floats who waits for the boat, or null. */
  move(now: number, dt: number, eye: THREE.Vector3, swimmer: THREE.Vector3 | null) {
    const n = this.news;
    if (n) {
      const soft = 1 - Math.exp(-dt * 1.2);
      const to = new THREE.Vector3(n.BalloonX, n.BalloonY, n.BalloonZ);
      if (this.balloon.position.distanceTo(to) > 400) this.balloon.position.copy(to);
      this.balloon.position.lerp(to, soft);
      this.balloon.rotation.set(Math.sin(now * 0.7) * 0.03, now * 0.05, Math.cos(now * 0.6) * 0.03);
      const up = n.WhalesUp + (now - this.newsAt);
      const [fx, fz] = [Math.sin(n.WhalesYaw * RAD), -Math.cos(n.WhalesYaw * RAD)];
      this.whales.forEach((w, i) => {
        // Each comes up, breathes and dives again, one after the other
        const t = up - i * 1.7;
        const rise = smooth(0, 4, t) * (1 - smooth(STAY - 5, STAY, t));
        const roll = Math.sin(t * 0.75);
        const on = t * 2.6;
        w.visible = rise > 0.01;
        w.position.set(n.WhalesX + fx * (on - i * 17) - fz * (i - 1) * 21, -5.4 + rise * (4.6 + roll * 1.5), n.WhalesZ + fz * (on - i * 17) + fx * (i - 1) * 21);
        w.rotation.set(Math.cos(t * 0.75) * 0.16 * rise, -n.WhalesYaw * RAD, 0, 'YXZ');
      });
    }
    for (const b of this.boats) {
      const a = b.start + now * b.pace;
      b.mesh.position.set(b.x + Math.sin(a) * b.far, Math.sin(now * 1.1 + b.start) * 0.25, b.z + Math.cos(a) * b.far);
      b.mesh.rotation.set(Math.sin(now * 0.9 + b.start) * 0.03, a - Math.PI / 2, 0.14 + Math.sin(now * 0.7 + b.start) * 0.04);
    }
    const m = new THREE.Matrix4();
    for (let i = 0; i < this.gulls.count; i++) {
      // Three flocks circle low over the water near the eye, in cells of a kilometre
      const flock = i % 3;
      const [cx, cz] = [Math.round(eye.x / 1100 + flock * 0.33) * 1100 + flock * 260, Math.round(eye.z / 1100 - flock * 0.4) * 1100 - flock * 310];
      const a = now * (0.16 + (i % 5) * 0.012) + i * 0.9;
      const r = 34 + ((i * 37) % 60);
      const flap = 1 + Math.sin(now * 9 + i * 2) * 0.55;
      m.compose(new THREE.Vector3(cx + Math.sin(a) * r, 34 + ((i * 13) % 26) + Math.sin(now + i) * 3, cz + Math.cos(a) * r), new THREE.Quaternion().setFromEuler(new THREE.Euler(0, a - Math.PI / 2, 0.3, 'YXZ')), new THREE.Vector3(1.3, 1.3 * flap, 1.3));
      this.gulls.setMatrixAt(i, m);
    }
    this.gulls.instanceMatrix.needsUpdate = true;

    this.rescueAt = swimmer ? (this.rescueAt < 0 ? now : this.rescueAt) : -1;
    this.rescue.visible = !!swimmer;
    if (swimmer) {
      const way = clamp((now - this.rescueAt) / 7);
      const far = 8 + 130 * (1 - way) ** 1.6;
      this.rescue.position.set(swimmer.x + far * 0.8, Math.sin(now * 2) * 0.3, swimmer.z + far * 0.6);
      this.rescue.rotation.set(0.05 * (1 - way), Math.atan2(0.8, 0.6), 0, 'YXZ');
    }
  }

  close() {
    this.shapes.forEach((s) => s.dispose());
    this.material.dispose();
    this.gulls.dispose();
  }

  private make(kit: Kit) {
    const shape = kit.build();
    this.shapes.push(shape);
    const mesh = new THREE.Mesh(shape, this.material);
    this.group.add(mesh);
    return mesh;
  }
}

function balloon() {
  const kit = new Kit();
  // Upright stripes in warm colours
  const line = [[1.3, -13], [3.4, -10], [7.2, -4], [8.8, 1.5], [8.2, 6], [5.4, 9.4], [0.01, 10.8]].map(([r, y]) => new THREE.Vector2(r, y));
  const curve = new THREE.SplineCurve(line).getPoints(18);
  const colors = ['#E2543F', '#FBEFD3', '#F2A93B', '#FBEFD3'];
  for (let i = 0; i < 16; i++) kit.add(new THREE.LatheGeometry(curve, 2, (i / 16) * Math.PI * 2, Math.PI / 8), colors[i % 4], {}, MATTE);
  kit.add(new THREE.CylinderGeometry(1.3, 1.1, 1.7, 10), '#9A6B40', { y: -18.4 });
  for (const [x, z] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) kit.add(new THREE.CylinderGeometry(0.05, 0.05, 5, 4), '#5B4630', { x, y: -15.2, z });
  return kit;
}

function whale() {
  const line = [[0.01, -9], [1.3, -8.4], [2.3, -6], [2.6, -2.5], [2.1, 2], [1.1, 6], [0.4, 8.6], [0.01, 9]].map(([r, z]) => new THREE.Vector2(r, z));
  const kit = new Kit().add(new THREE.LatheGeometry(new THREE.SplineCurve(line).getPoints(20), 18).rotateX(Math.PI / 2), '#3E5168', { sy: 0.86 }, GLOSS);
  kit.add(new THREE.ConeGeometry(0.7, 1.7, 8), '#3E5168', { y: 2.4, z: 2.6, rx: 0.7, sx: 0.4 }, GLOSS);
  for (const s of [-1, 1]) {
    kit.add(new THREE.SphereGeometry(1.6, 10, 8), '#3E5168', { x: s * 1.7, z: 9.3, y: 0.3, sx: 1.2, sy: 0.16, sz: 0.62, ry: -s * 0.5 }, GLOSS);
    kit.add(new THREE.SphereGeometry(1.7, 10, 8), '#50667E', { x: s * 3, y: -0.7, z: -3, sx: 1.2, sy: 0.16, sz: 0.5, ry: s * 0.5, rz: -s * 0.35 }, GLOSS);
  }
  return kit;
}

function boat(hull: string, sail: string) {
  const main = new THREE.Shape([new THREE.Vector2(0, 0), new THREE.Vector2(4.6, 0), new THREE.Vector2(0, 11)]);
  const front = new THREE.Shape([new THREE.Vector2(-0.5, 0), new THREE.Vector2(-3.8, -0.4), new THREE.Vector2(-0.5, 9)]);
  const flat = { depth: 0.08, bevelEnabled: false };
  return new Kit()
    .add(new THREE.SphereGeometry(1.7, 14, 8), hull, { y: 0.3, sx: 0.8, sy: 0.62, sz: 2.9 }, GLOSS)
    .add(new THREE.CylinderGeometry(0.09, 0.09, 13, 5), '#D9C9A8', { y: 7 })
    .add(new THREE.ExtrudeGeometry(main, flat).rotateY(-Math.PI / 2 - 0.25), sail, { y: 1.8 })
    .add(new THREE.ExtrudeGeometry(front, flat).rotateY(-Math.PI / 2 - 0.12), sail, { y: 1.8 });
}

/** The boat that fetches a pilot: broad and orange, with a white deckhouse and tyres along the sides. */
function rescueBoat() {
  const outline = (w: number, long: number) => {
    const s = new THREE.Shape();
    s.moveTo(-w * 0.86, -long * 0.42);
    s.lineTo(w * 0.86, -long * 0.42);
    s.bezierCurveTo(w * 1.06, 0, w * 0.98, long * 0.3, 0, long * 0.58);
    s.bezierCurveTo(-w * 0.98, long * 0.3, -w * 1.06, 0, -w * 0.86, -long * 0.42);
    return s;
  };
  const slab = (w: number, long: number, tall: number) => new THREE.ExtrudeGeometry(outline(w, long), { depth: tall, bevelEnabled: false, curveSegments: 10 }).rotateX(-Math.PI / 2);
  const kit = new Kit()
    .add(slab(2, 11.4, 1.5), '#E8662A', { y: -0.5 }, GLOSS)
    .add(slab(2.12, 11.9, 0.28), '#FFFFFF', { y: 0.95 }, GLOSS)
    .add(slab(1.8, 10.6, 0.06), '#C9A66B', { y: 1.22 })
    .add(new THREE.BoxGeometry(2.5, 1.9, 3), '#FFFFFF', { y: 2.2, z: 0.7 }, GLOSS)
    .add(new THREE.BoxGeometry(2.56, 0.7, 2.5), '#2E4460', { y: 2.55, z: 0.5 }, GLOSS)
    .add(new THREE.BoxGeometry(2.9, 0.18, 3.6), '#E8662A', { y: 3.24, z: 0.6 }, GLOSS)
    .add(new THREE.CylinderGeometry(0.06, 0.06, 2.6, 6), '#FFFFFF', { y: 4.5, z: 1.4 })
    .add(new THREE.SphereGeometry(0.2, 8, 6), '#FFE6A8', { y: 5.8, z: 1.4 }, LAMP)
    .add(new THREE.TorusGeometry(0.42, 0.13, 8, 16), '#E8662A', { x: 1.3, y: 2, z: 1.75, ry: Math.PI / 2 });
  for (const s of [-1, 1]) for (let i = 0; i < 4; i++) kit.add(new THREE.TorusGeometry(0.36, 0.15, 8, 14), '#2B2F3A', { x: s * 2.02, y: 0.45, z: 3.4 - i * 1.7, ry: Math.PI / 2 });
  return kit;
}
