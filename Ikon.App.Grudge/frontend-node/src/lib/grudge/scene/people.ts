import * as THREE from 'three';
import { COATS, type Person } from '../look';
import { BOUNCE, DODGE, DODGE_REST, DODGE_STEPS, FLUNG, JUMP_STEPS, LEAP } from '../rules/move';
import type { FighterState } from '../snapshot';
import { turnTo } from '../kit';
import { at, dispose, join } from './shapes';

const MOST = 16;
const FACES = ['#F6C9A4', '#8A5636', '#E8AE85', '#C98A5E', '#FFDCC2', '#6E4128', '#DDA37A', '#A86B45'];
const v = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);

interface Pose {
  yaw: number;
  stride: number;
  throwing: number;
  wasThrow: boolean;
  squash: number;
  wasMode: number;
}

/** Everybody in the arena: small people in raincoats, because he makes a mess. */
export class People {
  readonly group = new THREE.Group();
  private readonly parts: Record<'coat' | 'hood' | 'face' | 'boot' | 'arm' | 'hand', THREE.InstancedMesh>;
  private readonly poses = new Map<number, Pose>();
  private readonly labels = new Map<number, { sprite: THREE.Sprite; name: string }>();
  private readonly ring: THREE.Mesh<THREE.RingGeometry, THREE.MeshBasicMaterial>;
  private names = new Map<number, string>();

  constructor() {
    const rain = new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.32, clearcoat: 0.55, clearcoatRoughness: 0.3 });
    const make = (shape: THREE.BufferGeometry, count: number, material: THREE.Material = rain) => {
      const mesh = new THREE.InstancedMesh(shape, material, count);
      mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
      mesh.castShadow = true;
      mesh.receiveShadow = true;
      mesh.frustumCulled = false;
      this.group.add(mesh);
      return mesh;
    };
    const coat = new THREE.LatheGeometry([[0, 0.52], [0.5, 0.52], [0.56, 0.56], [0.52, 0.72], [0.4, 1.05], [0.29, 1.3], [0.12, 1.42], [0, 1.44]].map(([x, y]) => new THREE.Vector2(x, y)), 28);
    const hood = new THREE.SphereGeometry(0.42, 28, 22, 0, Math.PI * 2, 0, Math.PI * 0.72).rotateX(-0.62);
    this.parts = {
      coat: make(join([{ shape: coat }, ...[0, 1].map((i) => ({ shape: new THREE.SphereGeometry(0.05, 10, 8), color: '#3A2A66', at: at(0, 1.12 - i * 0.24, 0.39 + i * 0.09) }))]), MOST),
      hood: make(join([{ shape: hood }, { shape: new THREE.ConeGeometry(0.16, 0.34, 14), at: at(0, 0.42, -0.16, -0.5) }]), MOST),
      face: make(join([
        { shape: new THREE.SphereGeometry(0.36, 24, 18) },
        ...[-1, 1].map((s) => ({ shape: new THREE.SphereGeometry(0.058, 12, 10), color: '#22123F', at: at(s * 0.13, 0.04, 0.33, 0, 0, 0, 1, 1.4, 0.6) })),
        { shape: new THREE.SphereGeometry(0.05, 10, 8), color: '#F08A8A', at: at(0, -0.04, 0.37) },
      ]), MOST),
      boot: make(join([{ shape: new THREE.CylinderGeometry(0.14, 0.15, 0.46, 16), color: '#FFFFFF', at: at(0, 0.23, 0) }, { shape: new THREE.SphereGeometry(0.17, 16, 12), color: '#FFFFFF', at: at(0, 0.08, 0.08, 0, 0, 0, 1, 0.75, 1.45) }]), MOST * 2),
      arm: make(join([{ shape: new THREE.CapsuleGeometry(0.115, 0.42, 6, 14), at: at(0, -0.24, 0) }]), MOST * 2),
      hand: make(join([{ shape: new THREE.SphereGeometry(0.13, 14, 10) }]), MOST * 2),
    };
    this.ring = new THREE.Mesh(new THREE.RingGeometry(0.72, 0.9, 48).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: '#FFFFFF', transparent: true, opacity: 0.9, depthWrite: false }));
    this.ring.renderOrder = 2;
    this.group.add(this.ring);
  }

  call(people: Person[]) {
    this.names = new Map(people.map((p) => [p.seat, p.name]));
    for (const [seat, label] of this.labels) {
      if (this.names.get(seat) === label.name) continue;
      this.group.remove(label.sprite);
      label.sprite.material.map?.dispose();
      label.sprite.material.dispose();
      this.labels.delete(seat);
    }
  }

  /** me: this page's seat, which needs no name but gets a ring. */
  show(fighters: FighterState[], boss: { x: number; z: number }, me: number, dt: number, time: number, isWon: boolean) {
    const root = new THREE.Matrix4();
    const place = new THREE.Matrix4();
    const color = new THREE.Color();
    const set = (part: THREE.InstancedMesh, i: number, local: THREE.Matrix4) => part.setMatrixAt(i, place.multiplyMatrices(root, local));
    let k = 0;
    this.ring.visible = false;
    for (const label of this.labels.values()) label.sprite.visible = false;

    for (const f of fighters) {
      let pose = this.poses.get(f.seat);
      if (!pose) this.poses.set(f.seat, (pose = { yaw: Math.atan2(boss.x - f.x, boss.z - f.z), stride: 0, throwing: 0, wasThrow: false, squash: 0, wasMode: 0 }));
      const speed = Math.hypot(f.vx, f.vz);
      const toBoss = Math.atan2(boss.x - f.x, boss.z - f.z);
      const want = f.mode === DODGE ? Math.atan2(f.dx, f.dz) : speed > 1.5 && !f.isThrowing ? Math.atan2(f.vx, f.vz) : toBoss;
      pose.yaw += turnTo(pose.yaw, want) * Math.min(1, dt * (f.mode === DODGE ? 40 : 14));
      pose.stride += speed * dt * 2.1;
      pose.throwing = f.isThrowing ? (pose.throwing + dt / 0.417) % 1 : Math.max(0, pose.throwing - dt * 3);
      if (pose.wasMode !== f.mode && (f.mode === 0 || f.mode === BOUNCE)) pose.squash = 1;
      pose.wasMode = f.mode;
      pose.squash = Math.max(0, pose.squash - dt * 3.4);

      const hop = f.mode === 0 ? Math.abs(Math.sin(pose.stride)) * Math.min(1, speed / 8) * 0.13 : 0;
      const cheer = isWon && f.mode === 0 ? Math.abs(Math.sin(time * 8 + f.seat)) * 0.7 : 0;
      const roll = f.mode === DODGE ? (f.t / DODGE_STEPS) * Math.PI * 2 : 0;
      const tumble = f.mode === FLUNG ? (f.y > 0.15 ? f.t * 0.19 : -Math.PI / 2) : 0;
      const isHanging = f.mode === LEAP && f.t > JUMP_STEPS;
      const squash = 1 - Math.sin(pose.squash * Math.PI) * 0.22;
      const high = f.mode === DODGE ? Math.sin((f.t / DODGE_STEPS) * Math.PI) * 0.35 : f.mode === FLUNG && f.y <= 0.15 ? 0.35 : 0;
      // Whoever hangs on to the hair hangs outside of it
      const [ox, oz] = isHanging ? [f.dx * 2.5, f.dz * 2.5] : [0, 0];
      const middle = 0.85;
      root
        .makeTranslation(f.x + ox, f.y + hop + cheer + high + (isHanging ? -1.4 : 0), f.z + oz)
        .multiply(at(0, middle, 0, 0, isHanging ? Math.atan2(-f.dx, -f.dz) : pose.yaw))
        .multiply(at(0, 0, 0, roll + tumble + (f.mode === 0 ? Math.min(0.24, speed * 0.028) : 0), 0, isHanging ? Math.sin(time * 14) * 0.35 : 0))
        .multiply(at(0, -middle, 0, 0, 0, 0, 1.12 / Math.sqrt(squash), 1.12 * squash, 1.12 / Math.sqrt(squash)));

      color.set(COATS[f.seat]);
      if (f.isAway) color.lerp(new THREE.Color('#B9B0C4'), 0.7);
      else if (f.isSafe && Math.sin(time * 28) > 0) color.lerp(new THREE.Color('#FFFFFF'), 0.6);
      const swing = Math.sin(pose.stride);
      const run = f.mode === 0 ? Math.min(1, speed / 7) : 0;
      set(this.parts.coat, k, at(0, 0, 0));
      this.parts.coat.setColorAt(k, color);
      set(this.parts.hood, k, at(0, 1.62, 0, f.isAway ? 0.5 : -0.12));
      this.parts.hood.setColorAt(k, color);
      set(this.parts.face, k, at(0, 1.6, 0.06, f.isAway ? 0.5 : -0.12));
      this.parts.face.setColorAt(k, new THREE.Color(FACES[f.seat % FACES.length]));
      for (const s of [-1, 1]) {
        const i = k * 2 + (s + 1) / 2;
        const flail = f.mode === FLUNG && f.y > 0.15 ? Math.sin(f.t * 0.6 + s) * 1.2 : 0;
        set(this.parts.boot, i, at(s * 0.2, Math.max(0, swing * s) * 0.22 * run + (f.y > 0.2 ? 0.1 : 0), swing * s * 0.34 * run, -swing * s * 0.9 * run + flail, 0, 0));
        this.parts.boot.setColorAt(i, new THREE.Color('#5A3FB0'));
        let lift = -swing * s * 1.1 * run + flail;
        let out = 0.42;
        if (s === 1 && (f.isThrowing || pose.throwing > 0.02)) lift = pose.throwing < 0.35 ? -2.6 + pose.throwing : -2.4 + (pose.throwing - 0.35) * 3.2;
        else if (isHanging || cheer > 0 || f.mode === BOUNCE) [lift, out] = [-2.9, 0.35];
        else if (f.mode === FLUNG) out = 1.5;
        const arm = at(s * 0.31, 1.26, 0, lift, 0, s * out);
        set(this.parts.arm, i, arm);
        this.parts.arm.setColorAt(i, color);
        set(this.parts.hand, i, arm.clone().multiply(at(0, -0.6, 0)));
        this.parts.hand.setColorAt(i, new THREE.Color(FACES[f.seat % FACES.length]));
      }
      if (f.seat === me) this.mark(f);
      else this.label(f);
      k++;
    }
    for (const [name, part] of Object.entries(this.parts)) {
      part.count = name === 'boot' || name === 'arm' || name === 'hand' ? k * 2 : k;
      part.instanceMatrix.needsUpdate = true;
      if (part.instanceColor) part.instanceColor.needsUpdate = true;
    }
  }

  close() {
    dispose(this.group);
    Object.values(this.parts).forEach((p) => p.dispose());
  }

  /** The ring under this page's fighter. It closes when the next dodge is ready. */
  private mark(f: FighterState) {
    this.ring.visible = f.mode !== LEAP;
    const ready = 1 - f.cool / DODGE_REST;
    this.ring.position.set(f.x, 0.07, f.z);
    this.ring.scale.setScalar(0.55 + 0.45 * ready + (f.y > 0 ? f.y * 0.06 : 0));
    this.ring.material.opacity = ready >= 1 ? 0.95 : 0.4;
    this.ring.material.color.set(f.charge >= 1 ? '#FFD23F' : '#FFFFFF');
  }

  private label(f: FighterState) {
    const name = this.names.get(f.seat);
    if (!name) return;
    let label = this.labels.get(f.seat);
    if (!label) {
      const sheet = document.createElement('canvas');
      [sheet.width, sheet.height] = [320, 72];
      const c = sheet.getContext('2d')!;
      c.font = '800 38px "Bricolage Grotesque", sans-serif';
      c.textAlign = 'center';
      c.lineWidth = 10;
      c.lineJoin = 'round';
      c.strokeStyle = '#2B1B4D';
      c.strokeText(name, 160, 50, 300);
      c.fillStyle = COATS[f.seat];
      c.fillText(name, 160, 50, 300);
      const map = new THREE.CanvasTexture(sheet);
      map.colorSpace = THREE.SRGBColorSpace;
      const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map, transparent: true, depthWrite: false, sizeAttenuation: false }));
      sprite.scale.set(0.16, 0.036, 1);
      sprite.renderOrder = 6;
      label = { sprite, name };
      this.labels.set(f.seat, label);
      this.group.add(sprite);
    }
    label.sprite.visible = true;
    label.sprite.position.copy(v(f.x, f.y + 2.75, f.z));
  }
}
