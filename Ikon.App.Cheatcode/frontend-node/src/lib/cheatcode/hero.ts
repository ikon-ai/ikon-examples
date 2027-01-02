import * as THREE from 'three';
import { material } from './shapes';
import type { Frame } from './sandbox';

/** The one you play: a small round someone in a red scarf. */
export class Hero {
  readonly group = new THREE.Group();
  private readonly body = new THREE.Group();
  private readonly legs: THREE.Mesh[] = [];
  private readonly arms: THREE.Mesh[] = [];
  private readonly tail: THREE.Mesh;
  private stride = 0;
  private squash = 0;

  constructor() {
    const part = (g: THREE.BufferGeometry, color: string, x: number, y: number, z: number, parent: THREE.Object3D = this.body) => {
      const m = new THREE.Mesh(g, material(color));
      m.position.set(x, y, z);
      m.castShadow = m.receiveShadow = true;
      parent.add(m);
      return m;
    };
    part(new THREE.CapsuleGeometry(0.36, 0.42, 8, 24), '#fff3df', 0, 0.83, 0);
    for (const x of [-0.13, 0.13]) {
      part(new THREE.SphereGeometry(0.055, 14, 12), '#2c2430', x, 1.02, 0.325).scale.y = 1.35;
      part(new THREE.SphereGeometry(0.06, 12, 10), '#ffb3a1', x * 1.75, 0.92, 0.285).scale.set(1, 0.6, 0.4);
      this.legs.push(part(new THREE.CapsuleGeometry(0.1, 0.14, 4, 12), '#3a3344', x * 1.15, 0.2, 0));
      this.arms.push(part(new THREE.CapsuleGeometry(0.075, 0.16, 4, 12), '#fff3df', x * 3.05, 0.72, 0.04));
    }
    const scarf = part(new THREE.TorusGeometry(0.325, 0.095, 12, 30), '#ff5d4a', 0, 0.76, 0);
    scarf.rotation.x = Math.PI / 2;
    this.tail = part(new THREE.BoxGeometry(0.17, 0.46, 0.06), '#ff5d4a', 0.14, 0.6, -0.4);
    this.group.add(this.body);
  }

  land(hard: number) {
    this.squash = Math.max(this.squash, 0.12 + hard * 0.35);
  }

  /** What a cheat did to how the hero looks. */
  look(color: string, opacity: number) {
    this.body.children.forEach((m, i) => {
      if (!(m instanceof THREE.Mesh)) return;
      const own = (m.userData.color ??= `#${(m.material as THREE.MeshStandardMaterial).color.getHexString()}`) as string;
      m.material = material(i === 0 || this.arms.includes(m) ? color : own, 0, opacity);
      m.castShadow = opacity > 0.5;
    });
  }

  move(me: Frame['me'], dt: number) {
    this.stride += me.pace * dt * 1.9;
    this.squash *= Math.exp(-dt * 9);
    const walk = me.ground ? Math.min(1, me.pace / 4) : 0;
    const swing = Math.sin(this.stride) * 0.95 * walk;
    this.legs.forEach((leg, i) => {
      const way = i ? 1 : -1;
      leg.rotation.x = me.ground ? swing * way : 0.5 * way;
      leg.position.z = Math.sin(this.stride) * 0.16 * walk * way * -1;
      leg.position.y = 0.2 + Math.max(0, Math.cos(this.stride) * way) * 0.09 * walk;
    });
    this.arms.forEach((arm, i) => {
      const way = i ? 1 : -1;
      const up = me.ground ? 0.3 : 1.9;
      arm.rotation.z += ((me.wet ? 1.4 : up) * way - arm.rotation.z) * Math.min(1, dt * 14);
      arm.rotation.x = -swing * way * 0.9;
    });
    const stretch = me.ground ? 0 : THREE.MathUtils.clamp(me.vy * 0.009, -0.06, 0.12);
    const tall = 1 - this.squash + stretch + Math.abs(Math.sin(this.stride)) * 0.05 * walk;
    this.body.scale.set(1 / Math.sqrt(tall), tall, 1 / Math.sqrt(tall));
    this.body.rotation.x = Math.min(0.16, me.pace * 0.017);
    this.tail.rotation.x = -0.25 - Math.min(1.1, me.pace * 0.11 + Math.max(0, -me.vy) * 0.05) + Math.sin(performance.now() / 130) * 0.06;
  }
}
