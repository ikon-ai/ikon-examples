import * as THREE from 'three';

type Kind = 'star' | 'confetti' | 'puff' | 'cream' | 'heart';

interface Bit {
  kind: Kind;
  at: THREE.Vector3;
  speed: THREE.Vector3;
  turn: THREE.Euler;
  spin: number;
  size: number;
  age: number;
  life: number;
}

const PARTY = ['#FFC83A', '#FF6FA3', '#2456E6', '#F0442E', '#FFF6E8', '#6FD6C4'].map((c) => new THREE.Color(c));

const LOOKS: Record<Kind, { geometry: () => THREE.BufferGeometry; material: () => THREE.Material; most: number; falls: number; drags: number; life: number }> = {
  star: { geometry: () => flat(5, 0.5), material: () => new THREE.MeshBasicMaterial({ color: new THREE.Color(1.7, 1.25, 0.35), side: THREE.DoubleSide }), most: 60, falls: 6, drags: 2.4, life: 0.75 },
  confetti: { geometry: () => new THREE.PlaneGeometry(0.11, 0.17), material: () => new THREE.MeshStandardMaterial({ side: THREE.DoubleSide, roughness: 0.6 }), most: 320, falls: 3.2, drags: 1.7, life: 5 },
  puff: { geometry: () => new THREE.SphereGeometry(0.5, 12, 9), material: () => new THREE.MeshStandardMaterial({ color: '#FFF1E2', roughness: 1, transparent: true, opacity: 0.5, depthWrite: false }), most: 60, falls: -0.4, drags: 3.5, life: 0.7 },
  cream: { geometry: () => new THREE.SphereGeometry(0.5, 12, 9), material: () => new THREE.MeshPhysicalMaterial({ color: '#FFF6E2', roughness: 0.45, clearcoat: 0.4 }), most: 80, falls: 11, drags: 0.6, life: 1.1 },
  heart: { geometry: heart, material: () => new THREE.MeshBasicMaterial({ color: new THREE.Color(1.5, 0.35, 0.6), side: THREE.DoubleSide }), most: 30, falls: -1.4, drags: 1.6, life: 1.3 },
};

/** Everything small that flies around for a moment. */
export class Bits {
  readonly group = new THREE.Group();
  private readonly bits: Bit[] = [];
  private readonly meshes = {} as Record<Kind, THREE.InstancedMesh>;
  private readonly matrix = new THREE.Matrix4();
  private readonly quaternion = new THREE.Quaternion();
  private readonly size = new THREE.Vector3();

  constructor(private readonly isCalm: boolean) {
    for (const kind of Object.keys(LOOKS) as Kind[]) {
      const look = LOOKS[kind];
      const mesh = new THREE.InstancedMesh(look.geometry(), look.material(), look.most);
      if (kind === 'confetti') for (let i = 0; i < look.most; i++) mesh.setColorAt(i, PARTY[i % PARTY.length]);
      mesh.count = 0;
      mesh.frustumCulled = false;
      mesh.castShadow = kind === 'cream';
      this.meshes[kind] = mesh;
      this.group.add(mesh);
    }
  }

  burst(kind: Kind, at: THREE.Vector3, many: number, speed: number, size: number, up = 0.5) {
    const count = this.isCalm ? Math.ceil(many / 4) : many;
    for (let i = 0; i < count; i++) {
      if (this.bits.filter((b) => b.kind === kind).length >= LOOKS[kind].most) return;
      const way = new THREE.Vector3(Math.random() - 0.5, Math.random() * up, Math.random() - 0.5).normalize();
      this.bits.push({
        kind, at: at.clone().addScaledVector(way, 0.15), speed: way.multiplyScalar(speed * (0.5 + Math.random() * 0.7)),
        turn: new THREE.Euler(Math.random() * 6, Math.random() * 6, Math.random() * 6), spin: (Math.random() - 0.5) * 12,
        size: size * (0.6 + Math.random() * 0.7), age: 0, life: LOOKS[kind].life * (0.7 + Math.random() * 0.5),
      });
    }
  }

  /** Paper rain from the roof. */
  rain(many: number) {
    for (let i = 0; i < many; i++) this.burst('confetti', new THREE.Vector3((Math.random() - 0.5) * 9, 6.5 + Math.random() * 2.5, (Math.random() - 0.5) * 9), 1, 1, 1);
  }

  update(dt: number, eye: THREE.Camera) {
    const counts: Record<Kind, number> = { star: 0, confetti: 0, puff: 0, cream: 0, heart: 0 };
    for (let i = this.bits.length - 1; i >= 0; i--) {
      const bit = this.bits[i];
      const look = LOOKS[bit.kind];
      bit.age += dt;
      if (bit.age > bit.life) {
        this.bits.splice(i, 1);
        continue;
      }
      bit.speed.y -= look.falls * dt;
      bit.speed.multiplyScalar(Math.exp(-look.drags * dt));
      bit.at.addScaledVector(bit.speed, dt);
      if (bit.at.y < 0.03 && look.falls > 0) {
        bit.at.y = 0.03;
        bit.speed.multiplyScalar(0.2);
      }
      const t = bit.age / bit.life;
      const grown = bit.kind === 'puff' ? 0.4 + t * 1.3 : Math.min(1, bit.age * 14);
      const left = bit.kind === 'puff' ? Math.min(1, (1 - t) * 2) : Math.min(1, (1 - t) * 4);
      this.size.setScalar(bit.size * grown * left);
      if (bit.kind === 'star' || bit.kind === 'heart') {
        this.quaternion.copy(eye.quaternion).multiply(new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 0, 1), bit.kind === 'heart' ? Math.sin(bit.age * 5) * 0.3 : bit.age * bit.spin * 0.5));
      } else {
        if (bit.at.y > 0.04) bit.turn.x += bit.spin * dt;
        this.quaternion.setFromEuler(bit.turn);
      }
      this.meshes[bit.kind].setMatrixAt(counts[bit.kind]++, this.matrix.compose(bit.at, this.quaternion, this.size));
    }
    for (const kind of Object.keys(counts) as Kind[]) {
      this.meshes[kind].count = counts[kind];
      this.meshes[kind].instanceMatrix.needsUpdate = true;
    }
  }
}

/** Three stars that go around a dizzy head. */
export function makeHalo() {
  const halo = new THREE.Group();
  const g = new THREE.ExtrudeGeometry(starShape(5, 0.45), { depth: 0.05, bevelEnabled: true, bevelSize: 0.03, bevelThickness: 0.03, bevelSegments: 2 });
  for (let i = 0; i < 4; i++) {
    const star = new THREE.Mesh(g, new THREE.MeshPhysicalMaterial({ color: '#FFC83A', emissive: '#C07400', emissiveIntensity: 0.7, roughness: 0.3, clearcoat: 1 }));
    star.scale.setScalar(0.17);
    star.position.set(Math.sin((i / 4) * Math.PI * 2) * 0.72, 0, Math.cos((i / 4) * Math.PI * 2) * 0.72);
    halo.add(star);
  }
  return halo;
}

function starShape(points: number, inner: number) {
  const shape = new THREE.Shape();
  for (let i = 0; i < points * 2; i++) {
    const [turn, r] = [(i / points) * Math.PI, i % 2 ? inner : 1];
    if (i) shape.lineTo(Math.sin(turn) * r, Math.cos(turn) * r);
    else shape.moveTo(Math.sin(turn) * r, Math.cos(turn) * r);
  }
  shape.closePath();
  return shape;
}

const flat = (points: number, inner: number) => new THREE.ShapeGeometry(starShape(points, inner));

function heart() {
  const shape = new THREE.Shape();
  shape.moveTo(0, -0.9);
  shape.bezierCurveTo(-1.5, 0.2, -0.8, 1.2, 0, 0.45);
  shape.bezierCurveTo(0.8, 1.2, 1.5, 0.2, 0, -0.9);
  return new THREE.ShapeGeometry(shape);
}
