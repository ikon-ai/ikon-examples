import * as THREE from 'three';
import { Kit } from './kit';
import { type Glow, lit } from './light';
import { itemModel, lighter, smallModel } from './props';

const SKINS = ['#f0c6a4', '#c98d63', '#8a5a3f', '#e3ae85'];
const BUILDS: Record<string, { tall: number; wide: number; deep: number }> = { tall: { tall: 1.16, wide: 0.88, deep: 0.88 }, round: { tall: 0.94, wide: 1.3, deep: 1.32 }, small: { tall: 0.84, wide: 0.92, deep: 0.92 }, broad: { tall: 1.06, wide: 1.24, deep: 1.05 } };

const ball = (r: number, w = 1, h = 1, d = 1) => new THREE.SphereGeometry(r, 14, 10).scale(w, h, d);

export interface Pose {
  speed: number;
  isRunning?: boolean;
  /** Hands up and arms wide, for a cheer. */
  cheer?: number;
  /** Leans in and talks with the hands. */
  talk?: number;
  yawn?: number;
}

/** A little figure put together from round shapes: big head, short legs, and everything told by how it moves. */
export class Figure {
  readonly group = new THREE.Group();
  private readonly body = new THREE.Group();
  private readonly head: THREE.Mesh;
  private readonly arms: THREE.Mesh[];
  private readonly legs: THREE.Mesh[];
  private readonly scarf: THREE.Mesh[] = [];
  private readonly hand = new THREE.Group();
  private readonly held = new THREE.Mesh<THREE.BufferGeometry, THREE.MeshStandardMaterial>();
  private readonly carried = new THREE.Mesh<THREE.BufferGeometry, THREE.MeshStandardMaterial>();
  /** For things that lie about, so that they take their light as people do. */
  readonly material: THREE.MeshStandardMaterial;
  private stride = 0;
  private lean = 0;
  private heldName = '';
  private carriedName = '';

  /** Step is called when a foot comes down. */
  constructor(private readonly kind: { coat: string; shape: string; isGuard: boolean; number: number }, glow: Glow, private readonly onStep: () => void) {
    const { coat, isGuard, number } = kind;
    const build = BUILDS[isGuard ? kind.shape : 'small'] ?? BUILDS.tall;
    this.material = lit(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.78 }), glow, { rim: isGuard ? '#2c3d66' : '#4a78c8' });
    const mesh = (kit: Kit) => {
      const m = new THREE.Mesh(kit.build(), this.material);
      m.castShadow = true;
      return m;
    };
    const skin = SKINS[(number * 3 + 1) % SKINS.length];
    const trousers = isGuard ? '#39334d' : '#413a5e';

    const chest = new Kit().lathe(coat, [[0, 0], [0.19, 0.01], [0.235, 0.1], [0.225, 0.26], [0.17, 0.42], [0.08, 0.48], [0, 0.49]], 0, 0.3, 0, 16);
    if (isGuard) {
      chest.add(new THREE.TorusGeometry(0.228, 0.022, 6, 22), '#39334d', 0, 0.41, 0, [Math.PI / 2, 0, 0]).box('#f0c65a', 0.06, 0.05, 0.02, 0, 0.385, 0.24);
      for (let i = 0; i < 2; i++) chest.add(ball(0.02), '#f0c65a', 0, 0.5 + i * 0.11, 0.222 - i * 0.03);
      chest.add(ball(0.035, 1, 1.2, 0.4), '#f0c65a', 0.1, 0.62, 0.175);
    } else {
      // Stripes on a jumper, and a satchel
      for (const y of [0.42, 0.54, 0.66]) chest.add(new THREE.TorusGeometry(y > 0.6 ? 0.196 : 0.232, 0.016, 6, 22), '#fff1de', 0, y, 0, [Math.PI / 2, 0, 0]);
    }
    const torso = mesh(chest);

    const face = new Kit().add(ball(0.205, 1, 0.98, 0.96), skin).add(ball(0.035), lighter(skin, -0.07), 0, -0.02, 0.2);
    for (const x of [-0.075, 0.075]) face.add(ball(0.024, 1, 1.35, 0.6), '#2a2036', x, 0.035, 0.185).add(ball(0.035, 1, 0.7, 0.4), '#e58f76', x * 1.75, -0.045, 0.165);
    if (isGuard) this.dress(face, coat, number);
    else {
      // A soft beret, a mask of shadow that hides nobody, and hair below it
      face.add(ball(0.222, 1.04, 0.52, 1.04), '#d8503f', 0.015, 0.115, -0.03).add(ball(0.024), '#d8503f', 0.02, 0.245, -0.03).add(ball(0.2, 1.05, 0.8, 0.9), '#54342c', 0, 0.01, -0.06);
      face.add(new THREE.TorusGeometry(0.2, 0.012, 6, 24), '#b83d30', 0.01, 0.075, -0.01, [Math.PI / 2, 0, 0]);
    }
    this.head = mesh(face);
    this.head.position.y = 0.93;

    this.arms = [-1, 1].map((side) => {
      const m = mesh(new Kit().add(new THREE.CapsuleGeometry(0.052, 0.2, 4, 8), coat, 0, -0.13, 0).add(ball(0.06), isGuard ? '#fff1de' : skin, 0, -0.29, 0));
      m.position.set(side * 0.235, 0.7, 0);
      return m;
    });
    this.legs = [-1, 1].map((side) => {
      const m = mesh(new Kit().add(new THREE.CapsuleGeometry(0.065, 0.14, 4, 8), trousers, 0, -0.12, 0).add(ball(0.082, 0.9, 0.62, 1.45), isGuard ? '#2a2036' : '#fff1de', 0, -0.27, 0.035));
      m.position.set(side * 0.1, 0.32, 0);
      return m;
    });
    this.body.add(torso, this.head, ...this.arms, ...this.legs);
    this.body.scale.set(build.wide, build.tall, build.deep);
    // Heads are the same size on everybody
    this.head.scale.set(1 / build.wide, 1 / build.tall, 1 / build.deep);

    this.hand.position.set(0, -0.3, 0.02);
    this.arms[1].add(this.hand);
    if (isGuard) {
      const torch = mesh(new Kit().bar('#4a4f63', [0, 0, -0.06], [0, 0, 0.16], 0.03, 10).add(new THREE.CylinderGeometry(0.055, 0.035, 0.07, 12), '#d9a549', 0, 0, 0.19, [Math.PI / 2, 0, 0]));
      const bulb = new THREE.Mesh(new THREE.CircleGeometry(0.046, 14).translate(0, 0, 0.228), new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffe2a6').multiplyScalar(4) }));
      torch.add(bulb);
      this.hand.add(torch);
    } else {
      this.held.material = this.material;
      this.held.castShadow = true;
      this.held.position.set(0, 0.02, 0.06);
      this.held.visible = false;
      this.hand.add(this.held);
      for (let i = 0; i < 5; i++) {
        const tail = mesh(new Kit().box('#f0c65a', 0.1 - i * 0.004, 0.035, 0.12));
        this.scarf.push(tail);
        this.group.add(tail);
      }
      torso.add(mesh(new Kit().add(new THREE.TorusGeometry(0.12, 0.045, 8, 18), '#f0c65a', 0, 0.77, 0, [Math.PI / 2, 0, 0])));
    }
    this.carried.material = this.material;
    this.carried.castShadow = true;
    this.carried.visible = false;
    this.body.add(this.carried);
    this.group.add(this.body);
  }

  /** What is in the hand, by the name of an item. */
  hold(name: string) {
    if (name === this.heldName) return;
    this.heldName = name;
    this.held.visible = !!name;
    this.held.geometry.dispose();
    if (name) this.held.geometry = itemModel(name).scale(0.72, 0.72, 0.72).translate(0, name === 'mop' ? -0.32 : -0.1, 0);
  }

  /** What the errand is about: under the arm, or over the shoulder when it purrs. */
  carry(name: string) {
    if (name === this.carriedName) return;
    this.carriedName = name;
    this.carried.visible = !!name;
    this.carried.geometry.dispose();
    if (name) this.carried.geometry = smallModel(name).scale(0.8, 0.8, 0.8);
    this.carried.position.set(0, name === 'painting' ? 0.4 : 0.52, -0.26);
    this.carried.rotation.set(name === 'painting' ? -0.12 : 0, name === 'cat' ? Math.PI : Math.PI, 0);
  }

  move(x: number, y: number, z: number, heading: number, dt: number, time: number, pose: Pose) {
    const { speed, isRunning = false, cheer = 0, talk = 0, yawn = 0 } = pose;
    const { group, body, arms, legs, head } = this;
    group.position.set(x, y, z);
    body.rotation.y = heading;
    const isGuard = this.kind.isGuard;
    const before = Math.floor(this.stride);
    // A tiptoe is a big slow lift of the knee, a run is quick
    this.stride += dt * speed * (isGuard ? 1.55 : isRunning ? 0.95 : 1.05);
    if (Math.floor(this.stride) !== before && speed > 0.2) this.onStep();
    const go = Math.min(1, speed / 1.1);
    const swing = Math.sin(this.stride * Math.PI) * go;
    const lift = Math.abs(Math.cos(this.stride * Math.PI)) * go;
    this.lean += ((isRunning ? 0.34 : isGuard ? 0 : go * 0.16) - this.lean) * Math.min(1, dt * 9);
    const breath = Math.sin(time * 2 + this.kind.number) * 0.008;
    body.position.y = (isRunning ? lift * 0.1 : isGuard ? lift * 0.03 : lift * 0.07) + breath + cheer * Math.abs(Math.sin(time * 9)) * 0.22;
    body.rotation.x = this.lean * (isGuard ? 0.3 : 1);
    body.rotation.z = isGuard ? swing * 0.05 : swing * 0.035;
    body.rotation.order = 'YXZ';
    legs[0].rotation.x = -swing * (isRunning ? 1.05 : 0.7);
    legs[1].rotation.x = swing * (isRunning ? 1.05 : 0.7);
    if (isGuard) {
      arms[0].rotation.set(swing * 0.55 - yawn * 2.5, 0, -0.14 - talk * 0.3 + yawn * 0.5);
      arms[1].rotation.set(-1.25 + breath * 4 - talk * 0.2 * (1 + Math.sin(time * 7)), 0, 0.06);
      this.hand.rotation.x = 1.25;
      head.rotation.set(-yawn * 0.5 + talk * Math.sin(time * 6) * 0.07, Math.sin(time * 0.7 + this.kind.number * 2) * 0.16 * (1 - talk), 0);
    } else {
      // Paws up, as somebody tiptoes in an old film
      const paws = isRunning ? 0 : go;
      const isHolding = this.held.visible;
      arms[0].rotation.set(isRunning ? swing * 1.2 : -1.15 * paws + swing * 0.3 - talk * (0.8 + Math.sin(time * 8) * 0.35), 0, -0.2 - cheer * 2.5 - talk * 0.35);
      arms[1].rotation.set(isHolding ? -0.5 : isRunning ? -swing * 1.2 : -1.15 * paws - swing * 0.3 - talk * (0.8 + Math.cos(time * 8) * 0.35), 0, 0.2 + cheer * 2.5 + talk * 0.35);
      this.hand.rotation.x = isHolding ? 0.5 : 0;
      head.rotation.set(-this.lean * 0.7, isRunning ? 0 : Math.sin(this.stride * 1.3) * 0.28 * go + Math.sin(time * 0.9) * 0.14 * (1 - go), 0);
      this.flutter(dt, heading, speed, time);
    }
  }

  /** The scarf follows its wearer, link after link. */
  private flutter(dt: number, heading: number, speed: number, time: number) {
    const [bx, bz] = [-Math.sin(heading), -Math.cos(heading)];
    const { x, y, z } = this.group.position;
    let [px, py, pz] = [bx * 0.13, 0.66 + this.body.position.y, bz * 0.13];
    this.scarf.forEach((link, i) => {
      const drop = Math.max(0.1, 0.92 - speed * 0.16);
      const wave = Math.sin(time * (5 + speed * 1.4) - i * 1.1) * 0.03 * (i + 1) * Math.min(1, 0.2 + speed / 3);
      const to = new THREE.Vector3(px + bx * 0.1 * (1.15 - drop) + bz * wave, py - 0.095 * drop + wave * 0.4, pz + bz * 0.1 * (1.15 - drop) - bx * wave);
      link.position.lerp(to, Math.min(1, dt * (20 - i * 2)));
      link.lookAt(px + x, py + y, pz + z);
      ({ x: px, y: py, z: pz } = link.position);
    });
  }

  private dress(face: Kit, coat: string, number: number) {
    const cap = lighter(coat, -0.1);
    face.lathe(cap, [[0.2, 0], [0.235, 0.09], [0.22, 0.14], [0, 0.17]], 0, 0.1, -0.01, 18).add(new THREE.CylinderGeometry(0.17, 0.17, 0.02, 18), '#2a2036', 0, 0.1, 0.1, [0.18, 0, 0]).add(ball(0.03, 1, 1, 0.5), '#f0c65a', 0, 0.17, 0.215);
    const hair = ['#d9d3cd', '#6b3f2a', '#3a2a36', '#c98a4a'][number % 4];
    face.add(ball(0.196, 1.05, 0.75, 0.9), hair, 0, 0.0, -0.05);
    if (number % 3 === 0) for (const x of [-0.05, 0.05]) face.add(ball(0.05, 1.35, 0.6, 0.6), hair, x, -0.065, 0.195, [0, 0, x * 5]);
    if (number % 3 === 1) face.add(ball(0.05, 1.5, 0.5, 0.5), hair, 0, 0.09, 0.18);
    if (number % 3 === 2) {
      for (const x of [-0.078, 0.078]) face.add(new THREE.TorusGeometry(0.052, 0.009, 6, 16), '#d9a549', x, 0.035, 0.2);
      face.add(ball(0.1), hair, 0, 0.02, -0.24);
    }
  }
}
