import * as THREE from 'three';
import { Kit, PAINT, painted } from './kit';
import { AWNINGS, COATS, type Goods, HAIRS, isEdible, type Look, SKINS, TAU, TROUSERS } from './look';

/** How somebody stands in one picture. */
export interface Pose {
  x: number;
  y: number;
  z: number;
  /** The way they face, 0 is towards the viewer. */
  yaw: number;
  /** 0 is gone and 1 is all there. */
  size: number;
  /** How far through a step they are, and how much they step. */
  step: number;
  stride: number;
  /** -1 to 1 for each arm: down, forward, up. */
  left: number;
  right: number;
  /** 0 stands, 1 sits, 2 lies. */
  rest: number;
  who: number;
  isStaff: boolean;
  hasUmbrella: boolean;
  hasGoods: boolean;
  /** Why they leave with nothing, as an index of ICONS, or -1. */
  sad: number;
}

const MOST = 260;

const shapes = {
  body: () => new Kit().add(new THREE.CapsuleGeometry(0.2, 0.3, 6, 14), '#ffffff', [0, 0.62, 0], {}, [1, 1, 0.82]).add(new THREE.CylinderGeometry(0.17, 0.25, 0.32, 14), '#ffffff', [0, 0.5, 0], {}, [1, 1, 0.85]).geometry(),
  head: () => new Kit().ball(0.215, '#ffffff', 0, 1.13, 0, [1, 1.04, 0.98], 16).geometry(),
  hair: () => new Kit().add(new THREE.SphereGeometry(0.232, 16, 9, 0, TAU, 0, 1.55), '#ffffff', [0, 1.15, -0.015], { x: -0.32 }).geometry(),
  /** The bun, on some. */
  bun: () => new Kit().ball(0.1, '#ffffff', 0, 1.3, -0.17, [1, 1, 1], 10).geometry(),
  eyes: () => new Kit().ball(0.024, '#2A1E1B', -0.075, 1.14, 0.2, [1, 1.3, 0.6], 8).ball(0.024, '#2A1E1B', 0.075, 1.14, 0.2, [1, 1.3, 0.6], 8).geometry(),
  arm: () => new Kit().add(new THREE.CapsuleGeometry(0.058, 0.26, 4, 8), '#ffffff', [0, -0.15, 0]).geometry(),
  leg: () => new Kit().add(new THREE.CapsuleGeometry(0.075, 0.22, 4, 8), '#ffffff', [0, -0.17, 0]).geometry(),
  apron: () => new Kit().block(0.3, 0.4, 0.04, '#FFFDF4', 0, 0.38, 0.175, {}, 0.02).geometry(),
  /** For whoever makes something to eat. */
  cap: () => new Kit().block(0.36, 0.09, 0.3, '#FFFDF4', 0, 1.3, -0.02, {}, 0.04).geometry(),
  umbrella: () => {
    const kit = new Kit().post(0.014, 0.014, 0.85, '#4C4A46', 0.12, 0.85, 0.1, 6);
    return kit.add(new THREE.SphereGeometry(0.52, 12, 5, 0, TAU, 0, 1.05), '#ffffff', [0.12, 1.33, 0.1], {}, [1, 0.8, 1]).geometry();
  },
};

/** What a customer carries away. */
function goodsShape(goods: Goods): THREE.BufferGeometry {
  const kit = new Kit();
  switch (goods) {
    case 'IceCream':
      return kit.add(new THREE.ConeGeometry(0.075, 0.2, 10), '#D89B4E', [0, 0, 0], { x: Math.PI }).ball(0.095, '#F7B8C4', 0, 0.13, 0).ball(0.075, '#FFF3D6', 0.02, 0.24, 0).geometry();
    case 'Coffee':
    case 'Drink':
      return kit.post(0.07, 0.055, 0.19, goods === 'Coffee' ? '#FFFFFF' : '#F2B233', 0, -0.08, 0, 12).post(0.075, 0.075, 0.03, goods === 'Coffee' ? '#8A4B32' : '#FFFFFF', 0, 0.11, 0, 12).geometry();
    case 'Food':
      return kit.block(0.26, 0.09, 0.2, '#F4E7CF', 0, -0.05, 0).ball(0.075, '#D9822B', -0.04, 0.07, 0).ball(0.065, '#7FB256', 0.06, 0.07, 0.02).geometry();
    case 'Bread':
      return kit.add(new THREE.CapsuleGeometry(0.06, 0.36, 4, 10), '#D9A05B', [0, 0.05, 0], { z: 0.5 }).block(0.16, 0.22, 0.1, '#EFE0C4', 0, -0.12, 0).geometry();
    case 'Flowers':
      return kit.add(new THREE.ConeGeometry(0.11, 0.26, 8), '#F4EBDD', [0, 0, 0], { x: Math.PI }).ball(0.08, '#D9577E', -0.05, 0.17, 0).ball(0.08, '#F2B233', 0.06, 0.18, 0.02).ball(0.07, '#6A58B8', 0, 0.23, -0.04).geometry();
    case 'Papers':
      return kit.block(0.24, 0.32, 0.04, '#FFFDF4', 0, -0.12, 0).geometry();
    case 'Parcel':
      return kit.block(0.3, 0.22, 0.24, '#C99459', 0, -0.1, 0).block(0.06, 0.225, 0.245, '#F0DDB8', 0, -0.1, 0).geometry();
    case 'Suitcase':
      return kit.block(0.24, 0.34, 0.13, '#8A4B32', 0, -0.32, 0).block(0.1, 0.05, 0.04, '#4C4A46', 0, 0.02, 0).geometry();
    case 'Mat':
      return kit.add(new THREE.CylinderGeometry(0.075, 0.075, 0.5, 12), '#6A58B8', [0, 0, 0], { z: Math.PI / 2 }).geometry();
    case 'Haircut':
      return kit.ball(0.001, '#ffffff', 0, 0, 0).geometry();
    default:
      return kit.block(0.24, 0.27, 0.12, '#EFE0C4', 0, -0.2, 0, {}, 0.02).block(0.12, 0.08, 0.02, '#C9B28A', 0, 0.06, 0).geometry();
  }
}

/** Why somebody leaves without buying, in the order of FATE from walkedOn on. */
const ICONS: ((c: CanvasRenderingContext2D) => void)[] = [
  // A line of heads
  (c) => [36, 64, 92].forEach((x) => {
    c.beginPath();
    c.arc(x, 48, 9, 0, TAU);
    c.arc(x, 78, 13, Math.PI, TAU);
    c.fill();
  }),
  // A clock
  (c) => {
    c.beginPath();
    c.arc(64, 60, 27, 0, TAU);
    c.moveTo(64, 43);
    c.lineTo(64, 61);
    c.lineTo(76, 68);
    c.stroke();
  },
  // An empty box
  (c) => {
    c.beginPath();
    c.moveTo(38, 56);
    c.lineTo(38, 86);
    c.lineTo(90, 86);
    c.lineTo(90, 56);
    c.moveTo(38, 56);
    c.lineTo(26, 40);
    c.moveTo(90, 56);
    c.lineTo(102, 40);
    c.stroke();
  },
  // A chair with a line through it
  (c) => {
    c.beginPath();
    c.moveTo(48, 32);
    c.lineTo(48, 88);
    c.moveTo(48, 62);
    c.lineTo(78, 62);
    c.lineTo(78, 88);
    c.moveTo(34, 92);
    c.lineTo(94, 30);
    c.stroke();
  },
];

const bubble = (icon: (c: CanvasRenderingContext2D) => void) =>
  painted(128, 160, (c) => {
    c.fillStyle = '#FFFDF6';
    c.beginPath();
    c.arc(64, 62, 58, 0, TAU);
    c.fill();
    c.beginPath();
    c.moveTo(44, 110);
    c.lineTo(64, 156);
    c.lineTo(84, 110);
    c.fill();
    c.strokeStyle = c.fillStyle = '#C23C0B';
    c.lineWidth = 9;
    c.lineCap = c.lineJoin = 'round';
    icon(c);
  });

/** All people of one version, drawn as one small set of shapes that are used again and again. */
export class People {
  readonly group = new THREE.Group();
  private readonly parts: Record<'body' | 'head' | 'hair' | 'bun' | 'eyes' | 'left' | 'right' | 'legL' | 'legR' | 'apron' | 'cap' | 'umbrella' | 'goods', THREE.InstancedMesh>;
  private readonly bubbles: THREE.InstancedMesh[];
  private readonly root = new THREE.Object3D();
  private readonly limb = new THREE.Object3D();
  private readonly whole = new THREE.Matrix4();
  private readonly paint = new THREE.Color();
  private readonly awning: number;
  private readonly wears: 'nothing' | 'apron' | 'cap';
  private readonly counts = new Map<THREE.InstancedMesh, number>();

  constructor(look: Look) {
    const { goods, awning, mode } = look;
    this.awning = awning;
    // Who leads a group, welcomes guests or works at a desk needs no apron
    this.wears = mode === 'Classes' || mode === 'Stays' || goods === 'Papers' ? 'nothing' : isEdible(goods) ? 'cap' : 'apron';
    const make = (geometry: THREE.BufferGeometry, isPainted = true) => {
      const mesh = new THREE.InstancedMesh(geometry, PAINT, MOST);
      mesh.castShadow = true;
      mesh.receiveShadow = true;
      mesh.frustumCulled = false;
      mesh.count = 0;
      if (isPainted) mesh.setColorAt(0, this.paint);
      this.group.add(mesh);
      return mesh;
    };
    this.parts = {
      body: make(shapes.body()),
      head: make(shapes.head()),
      hair: make(shapes.hair()),
      bun: make(shapes.bun()),
      eyes: make(shapes.eyes(), false),
      left: make(shapes.arm()),
      right: make(shapes.arm()),
      legL: make(shapes.leg()),
      legR: make(shapes.leg()),
      apron: make(shapes.apron(), false),
      cap: make(shapes.cap(), false),
      umbrella: make(shapes.umbrella()),
      goods: make(goodsShape(goods), false),
    };
    this.parts.eyes.castShadow = false;
    this.bubbles = ICONS.map((icon) => {
      const mesh = new THREE.InstancedMesh(new THREE.PlaneGeometry(0.72, 0.9).translate(0, 0.45, 0), new THREE.MeshBasicMaterial({ map: bubble(icon), transparent: true, alphaTest: 0.3, toneMapped: false }), MOST);
      mesh.frustumCulled = false;
      mesh.count = 0;
      this.group.add(mesh);
      return mesh;
    });
  }

  draw(poses: Pose[], camera: THREE.Camera) {
    this.counts.clear();
    for (const p of poses) if (p.size > 0.01) this.one(p, camera);
    for (const mesh of [...Object.values(this.parts), ...this.bubbles]) {
      mesh.count = this.counts.get(mesh) ?? 0;
      mesh.instanceMatrix.needsUpdate = true;
      if (mesh.instanceColor) mesh.instanceColor.needsUpdate = true;
    }
  }

  private put(mesh: THREE.InstancedMesh, matrix: THREE.Matrix4, color?: string) {
    const at = this.counts.get(mesh) ?? 0;
    if (at >= MOST) return;
    mesh.setMatrixAt(at, matrix);
    if (color) mesh.setColorAt(at, this.paint.set(color));
    this.counts.set(mesh, at + 1);
  }

  private one(p: Pose, camera: THREE.Camera) {
    const { parts, root } = this;
    const bits = p.who >>> 0;
    const pick = <T,>(from: T[], shift: number) => from[((bits >>> shift) & 255) % from.length];
    const tall = p.size * (0.92 + ((bits >>> 3) & 15) / 90);
    const bob = Math.abs(Math.sin(p.step)) * 0.05 * p.stride;
    root.position.set(p.x, p.y + (p.rest === 1 ? 0.12 : p.rest === 2 ? 0.2 : bob), p.z);
    root.rotation.set(p.rest === 2 ? -Math.PI / 2 : 0, p.yaw, Math.sin(p.step) * 0.045 * p.stride, 'YXZ');
    root.scale.setScalar(tall);
    root.updateMatrix();
    const base = root.matrix;
    const coat = p.isStaff ? AWNINGS[this.awning] : pick(COATS, 8);
    const skin = pick(SKINS, 16);
    const hair = pick(HAIRS, 20);
    this.put(parts.body, base, coat);
    this.put(parts.head, base, skin);
    this.put(parts.eyes, base);
    this.put(parts.hair, base, hair);
    if ((bits >>> 27) & 1) this.put(parts.bun, base, hair);
    if (p.isStaff && this.wears !== 'nothing') this.put(parts.apron, base);
    if (p.isStaff && this.wears === 'cap') this.put(parts.cap, base);
    const swing = Math.sin(p.step) * 0.75 * p.stride;
    const trousers = pick(TROUSERS, 12);
    const sits = p.rest === 1 ? -1.45 : 0;
    this.limbed(parts.legL, -0.095, 0.36, 0, sits + swing, 0, trousers);
    this.limbed(parts.legR, 0.095, 0.36, 0, sits - swing, 0, trousers);
    const raise = (v: number) => (v >= 0 ? -v * 2.9 : 0);
    this.limbed(parts.left, -0.225, 0.8, 0, raise(p.left) - swing * 0.8, -0.16, coat);
    this.limbed(parts.right, 0.225, 0.8, 0, raise(p.hasUmbrella || p.hasGoods ? Math.max(p.right, 0.42) : p.right) + (p.hasGoods || p.hasUmbrella ? 0 : swing * 0.8), 0.16, coat);
    if (p.hasUmbrella) this.put(parts.umbrella, base, pick(COATS, 4));
    if (p.hasGoods) this.limbed(parts.goods, p.hasUmbrella ? -0.25 : 0.25, 0.74, 0.3, 0, 0);
    if (p.sad >= 0) {
      this.limb.position.set(p.x, p.y + 1.45 * tall, p.z);
      this.limb.quaternion.copy(camera.quaternion);
      this.limb.scale.setScalar(p.size * 1.15);
      this.limb.updateMatrix();
      this.put(this.bubbles[p.sad], this.limb.matrix);
    }
  }

  private limbed(mesh: THREE.InstancedMesh, x: number, y: number, z: number, turn: number, out: number, color?: string) {
    this.limb.position.set(x, y, z);
    this.limb.rotation.set(turn, 0, out);
    this.limb.scale.setScalar(1);
    this.limb.updateMatrix();
    this.put(mesh, this.whole.multiplyMatrices(this.root.matrix, this.limb.matrix), color);
  }
}
