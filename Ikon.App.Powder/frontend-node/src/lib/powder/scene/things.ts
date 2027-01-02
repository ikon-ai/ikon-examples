import * as THREE from 'three';
import type { Air } from '../colors';
import type { Mountain } from '../mountain';
import type { Jump, Slope } from '../rules/slope';

/** What people have put on the slope: gates, jumps, poles along the edge and the finish. */
export class Things {
  readonly group = new THREE.Group();
  private readonly materials: THREE.Material[] = [];
  private flags: { mesh: THREE.Mesh; rest: Float32Array }[] = [];
  private gateCloth: THREE.MeshStandardMaterial[] = [];

  constructor(private readonly air: Air) {}

  build(slope: Slope, mountain: Mountain) {
    this.clear();
    const accent = new THREE.Color(mountain.look.accent);
    const snow = new THREE.Color(mountain.look.snow);
    const pole = this.paint(new THREE.Color('#2a3052'), 0.5);
    const glow = 0.12 + (1 - mountain.look.light) * 0.9;

    for (const gate of slope.gates) {
      const cloth = this.paint(accent, 0.7, glow);
      this.gateCloth.push(cloth);
      for (const side of [-1, 1]) {
        const x = gate.x + side * gate.half;
        const y = slope.terrain(x, gate.s);
        for (const across of [0, side * 0.95]) this.stick(pole, x + across, y, gate.s, 2.6, 0.036);
        const flag = new THREE.Mesh(new THREE.PlaneGeometry(0.93, 1.3, 8, 3), cloth);
        flag.position.set(x + side * 0.475, y + 1.85, -gate.s);
        flag.castShadow = true;
        this.group.add(flag);
        this.flags.push({ mesh: flag, rest: Float32Array.from(flag.geometry.getAttribute('position').array) });
      }
      // A line of colour in the snow, because poles alone are thin from far away
      const line = Array.from({ length: 9 }, (_, i) => gate.x + (i / 4 - 1) * gate.half).map((x) => new THREE.Vector3(x, slope.terrain(x, gate.s) + 0.01, -gate.s));
      this.group.add(new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(line), 16, 0.06, 5), cloth));
    }

    const ramp = this.paint(snow.clone().multiplyScalar(0.97), 0.85);
    const line = this.paint(accent, 0.7, glow);
    for (const jump of slope.jumps) this.jump(slope, jump, ramp, line);

    // Poles along the edges give the eye something to pass
    const poles: THREE.Matrix4[] = [];
    for (let s = 20; s < slope.length; s += 24) {
      for (const side of [-1, 1]) {
        const x = slope.center(s) + side * (slope.half(s) + 0.8);
        poles.push(new THREE.Matrix4().makeTranslation(x, slope.terrain(x, s) + 0.6, -s));
      }
    }
    const row = new THREE.InstancedMesh(new THREE.CylinderGeometry(0.035, 0.035, 1.5, 6), line, poles.length);
    poles.forEach((m, i) => row.setMatrixAt(i, m));
    row.castShadow = true;
    row.computeBoundingSphere();
    this.group.add(row);
    this.finish(slope, accent, glow);
  }

  /** Lights up the gate that comes next, so that it is found among the trees. */
  light(next: number) {
    this.gateCloth.forEach((c, i) => (c.emissiveIntensity = i === next ? 1.1 : (c.userData.glow as number)));
  }

  move(time: number, wind: number) {
    for (const { mesh, rest } of this.flags) {
      const place = mesh.geometry.getAttribute('position') as THREE.BufferAttribute;
      for (let i = 0; i < place.count; i++) {
        const x = rest[i * 3];
        const loose = 1 - Math.abs(x) / 0.47;
        place.setZ(i, loose * (0.1 * Math.sin(time * 9 + x * 6 + mesh.position.z) + 0.09 * wind));
      }
      place.needsUpdate = true;
    }
  }

  close() {
    this.clear();
  }

  private paint(color: THREE.Color, roughness: number, glow = 0) {
    const m = this.air.into(new THREE.MeshStandardMaterial({ color, roughness, side: THREE.DoubleSide, emissive: color, emissiveIntensity: glow }));
    m.userData.glow = glow;
    this.materials.push(m);
    return m;
  }

  private stick(material: THREE.Material, x: number, y: number, s: number, high: number, thick: number) {
    const mesh = new THREE.Mesh(new THREE.CylinderGeometry(thick, thick, high, 6), material);
    mesh.position.set(x, y + high / 2, -s);
    mesh.castShadow = true;
    this.group.add(mesh);
  }

  private jump(slope: Slope, jump: Jump, snow: THREE.Material, line: THREE.Material) {
    const across = 24;
    const along = 22;
    const wide = jump.half + 0.75;
    const place: number[] = [];
    const index: number[] = [];
    const at = (u: number, t: number, isLow: boolean) => {
      const x = jump.x + u * wide;
      const s = jump.s - jump.long + t * jump.long;
      return [x, slope.terrain(x, s) + (isLow ? -0.3 : slope.rampOf(jump, x, Math.min(s, jump.s)) + 0.015), -s];
    };
    for (let j = 0; j <= along; j++) for (let i = 0; i <= across; i++) place.push(...at((i / across) * 2 - 1, j / along, false));
    for (let j = 0; j < along; j++) {
      for (let i = 0; i < across; i++) {
        const a = j * (across + 1) + i;
        index.push(a, a + 1, a + across + 1, a + across + 1, a + 1, a + across + 2);
      }
    }
    // The face under the lip
    const face = place.length / 3;
    for (const isLow of [false, true]) for (let i = 0; i <= across; i++) place.push(...at((i / across) * 2 - 1, 1, isLow));
    for (let i = 0; i < across; i++) index.push(face + i, face + i + 1, face + across + 1 + i, face + across + 1 + i, face + i + 1, face + across + 2 + i);
    const shape = new THREE.BufferGeometry();
    shape.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
    shape.setIndex(index);
    shape.computeVertexNormals();
    const mesh = new THREE.Mesh(shape, snow);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    this.group.add(mesh);

    // Painted lines, so that the lip can be seen from above
    for (const [t, thick] of [[0.985, 0.075], [0.55, 0.045]] as const) {
      const points = Array.from({ length: 17 }, (_, i) => {
        const [x, y, z] = at(((i / 16) * 2 - 1) * (jump.half / wide), t, false);
        return new THREE.Vector3(x, y + 0.02, z);
      });
      const band = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(points), 24, thick, 5), line);
      this.group.add(band);
    }
    for (const side of [-1, 1]) {
      const x = jump.x + side * (jump.half + 0.9);
      this.stick(line, x, slope.terrain(x, jump.s), jump.s, jump.high + 1.7, 0.05);
    }
  }

  private finish(slope: Slope, accent: THREE.Color, glow: number) {
    const s = slope.length;
    const half = slope.half(s) * 0.72;
    const middle = slope.center(s);
    const cloth = this.paint(accent, 0.7, glow);
    const y = slope.terrain(middle, s);
    const points: THREE.Vector3[] = [];
    for (let i = 0; i <= 26; i++) {
      const a = (i / 26) * Math.PI;
      points.push(new THREE.Vector3(middle - Math.cos(a) * half, y - 0.6 + Math.sin(a) ** 0.62 * 7.2, -s));
    }
    const arch = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(points), 70, 0.62, 12), cloth);
    arch.castShadow = true;
    this.group.add(arch);
    // A line on the snow in light and dark squares
    const squares = 28;
    for (let i = 0; i < squares; i++) {
      const x = middle - half + ((i + 0.5) / squares) * half * 2;
      const tile = new THREE.Mesh(new THREE.PlaneGeometry((half * 2) / squares, 0.8).rotateX(-Math.PI / 2), i % 2 ? cloth : this.materials[0]);
      tile.position.set(x, slope.terrain(x, s) + 0.05, -s);
      this.group.add(tile);
    }
  }

  private clear() {
    for (const child of [...this.group.children]) {
      this.group.remove(child);
      (child as THREE.Mesh).geometry.dispose();
    }
    this.materials.splice(0).forEach((m) => m.dispose());
    this.flags = [];
    this.gateCloth = [];
  }
}
