import * as THREE from 'three';
import * as K from '../kit';
import type { Look } from '../look';
import { ATTACKS, BEATEN, GLOATS, POSES, PREENS, TAUNTS, type Attack } from '../snapshot';
import type { Scene } from '../fight';
import { HairDo, ROOTS } from './hair';
import { at, dispose, ease, join, lock, mix, Noodle, skin } from './shapes';

const v = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);
const SKIN = '#6A4FD6';
const GOLD = '#F0B64E';
const COLORS = { skin: new THREE.Color(SKIN), belly: new THREE.Color('#B9A3F7'), cheek: new THREE.Color('#F27FB2'), deep: new THREE.Color('#4A33A8') };

/** One of his hands, and where it wants to be. */
interface Hand {
  arm: Noodle;
  group: THREE.Group;
  fingers: THREE.Object3D[];
  /** In his own space. */
  at: THREE.Vector3;
  want: THREE.Vector3;
  /** 0 a fist to 1 open. */
  open: number;
  /** The palm looks down, as in a slap. */
  flat: number;
  /** How fast it goes where it wants, or 0 to be there at once. */
  quick: number;
}

export type Prop = 'comb' | 'mirror' | 'can' | 'perfume';

/** Duke Pomade: enormous, vain, and easily hurt. */
export class Duke {
  readonly group = new THREE.Group();
  readonly hair = new HairDo();
  /** What moves with his body, for the splats that stick to it. */
  readonly body = new THREE.Group();
  /** Where the things he holds are in the world. */
  readonly nozzle = new THREE.Vector3();
  private readonly head = new THREE.Group();
  private readonly hands: [Hand, Hand];
  private readonly eyes: { ball: THREE.Object3D; lid: THREE.Object3D; brow: THREE.Object3D; side: number }[] = [];
  private readonly mouth = new THREE.Group();
  private readonly lips: THREE.Mesh;
  private readonly inside: THREE.Mesh;
  private readonly shoes: THREE.Object3D[] = [];
  private readonly ruff: THREE.Mesh;
  private readonly wears: Record<Look['wears'], THREE.Object3D>;
  private readonly held: Record<Prop, THREE.Object3D>;
  private squash = 1;
  private squashWay = 0;
  private talk = 0;
  private blink = 0;
  private wasX = 0;
  private wasZ = 0;
  private wasY = 0;
  private flinch = 0;

  constructor() {
    const fur = new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.62, sheen: 1, sheenRoughness: 0.45, sheenColor: new THREE.Color('#C9B4FF') });
    const plain = new THREE.MeshPhysicalMaterial({ color: SKIN, roughness: 0.62, sheen: 1, sheenRoughness: 0.45, sheenColor: new THREE.Color('#C9B4FF') });
    const gold = new THREE.MeshStandardMaterial({ color: GOLD, metalness: 1, roughness: 0.22 });
    const white = new THREE.MeshPhysicalMaterial({ color: '#FFFDF7', roughness: 0.75, sheen: 0.6, side: THREE.DoubleSide });
    const add = (to: THREE.Object3D, shape: THREE.BufferGeometry, material: THREE.Material) => {
      const mesh = new THREE.Mesh(shape, material);
      mesh.castShadow = true;
      mesh.receiveShadow = true;
      to.add(mesh);
      return mesh;
    };

    const trunk = belly();
    add(this.body, trunk, fur);
    add(this.head, face(), fur);
    this.ruff = add(this.body, ruff(), white);
    this.ruff.position.y = 5.45;
    add(this.body, join([4.1, 3, 1.9].map((y) => ({ shape: new THREE.SphereGeometry(0.32, 20, 14), at: at(0, y, frontOf(trunk, y)) }))), gold);

    this.face(add, plain, gold);
    this.lips = add(this.mouth, new THREE.TorusGeometry(0.95, 0.24, 14, 40), new THREE.MeshPhysicalMaterial({ color: '#F2477D', roughness: 0.25, clearcoat: 0.8 }));
    this.inside = add(this.mouth, new THREE.SphereGeometry(1, 28, 20), new THREE.MeshStandardMaterial({ color: '#4A1030', roughness: 0.8 }));
    this.mouth.position.set(0, 6.55, 3.22);
    for (const s of [-1, 1]) add(this.mouth, new THREE.ConeGeometry(0.22, 0.85, 16), new THREE.MeshPhysicalMaterial({ color: '#FFF6DC', roughness: 0.3, clearcoat: 0.6 })).position.set(s * 0.72, 0.12, 0.34);
    this.head.add(this.mouth, this.hair.mesh);
    this.body.add(this.head);

    this.wears = adorn(add, gold);
    Object.values(this.wears).forEach((one) => this.head.add(one));
    this.held = tools(add, gold);

    for (const s of [-1, 1]) {
      const shoe = new THREE.Group();
      add(shoe, join([
        { shape: new THREE.CylinderGeometry(0.72, 0.62, 1.7, 24), color: '#FFF4EA', at: at(0, 1.1, -0.1) },
        { shape: new THREE.SphereGeometry(1, 28, 18), color: '#E0316E', at: at(0, 0.32, 0.55, 0, 0, 0, 0.95, 0.62, 1.5) },
        { shape: new THREE.CylinderGeometry(0.4, 0.34, 0.6, 16), color: '#7A1840', at: at(0, -0.02, -0.5) },
        { shape: new THREE.TorusGeometry(0.42, 0.1, 8, 4), color: GOLD, at: at(0, 0.82, 1.02, -0.75, 0, Math.PI / 4) },
      ]), new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.32, clearcoat: 0.6 }));
      shoe.position.set(s * 1.9, 0, 0.7);
      this.shoes.push(shoe);
      this.group.add(shoe);
    }

    this.hands = [this.hand(-1, plain, gold, white, add), this.hand(1, plain, gold, white, add)];
    this.group.add(this.body);
    Object.values(this.held).forEach((one) => {
      one.visible = false;
      this.group.add(one);
    });
  }

  dress(look: Look) {
    this.hair.wear(look);
    for (const [name, one] of Object.entries(this.wears)) one.visible = name === look.wears;
  }

  /** Something hit his hair from a side, in the world. */
  hit(x: number, z: number, power: number) {
    const [sin, cos] = [Math.sin(this.group.rotation.y), Math.cos(this.group.rotation.y)];
    const far = Math.max(0.1, Math.hypot(x, z));
    const [wx, wz] = [(-x / far) * power, (-z / far) * power];
    this.hair.push(wx * cos - wz * sin, wx * sin + wz * cos);
    this.flinch = Math.min(1, this.flinch + power * 0.05);
  }

  /** isTalking: he says something, so his mouth moves. eye: the place he looks at. */
  show(scene: Scene, dt: number, time: number, isTalking: boolean, eye: { x: number; z: number } | null) {
    const { boss } = scene.now;
    const t = scene.step;
    const attack = scene.now.attacks.filter((a) => a.kind !== K.RETURN).at(-1);
    const isBusy = attack && boss.mode === ATTACKS && t < K.strikesAt(attack) + K.lastSteps(attack) ? attack : undefined;
    const [left, right] = this.hands;
    let [x, y, z] = [scene.bossX, 0, scene.bossZ];
    let facing = scene.facing;
    let [lean, tilt, spin] = [0, 0, 0];
    let shut = 0.36;
    let brow = 0;
    let smile = 0;
    let droop = 0;
    const breath = Math.sin(time * 1.9);
    for (const one of Object.values(this.held)) one.visible = false;
    for (const hand of this.hands) {
      hand.open = 0.7;
      hand.flat = 0;
      hand.quick = 9;
    }
    // Hands on his hips, unless he has something better to do
    left.want.set(-4.6, 4 + breath * 0.12, 1.1);
    right.want.set(4.6, 4 + breath * 0.12, 1.1);

    if (isBusy) {
      facing = scene.facing + K.turnTo(scene.facing, attack!.angle) * 0.8;
      const pose = this.act(isBusy, t, time, facing, x, z);
      ({ lean, tilt, spin } = pose);
      [x, y, z] = [pose.x, pose.y, pose.z];
      shut = pose.shut;
      brow = -0.35;
    } else if (boss.mode === PREENS) {
      // He combs the side of his hair and looks at himself
      right.want.set(3.5 + Math.sin(time * 2.6) * 0.3, 11.2 + Math.sin(time * 2.6) * 1.5, 1.8);
      left.want.set(-3.6, 7.8 + breath * 0.2, 4.4);
      left.open = right.open = 0.1;
      this.hold('mirror', left, v(0.15, 0, 0), 0.45, 0.5, 0);
      this.hold('comb', right, v(0, 0, 0), 0, 0, 1.35, 0.55);
      tilt = Math.sin(time * 0.8) * 0.07;
      shut = 0.55;
      smile = 1;
      brow = 0.25;
    } else if (boss.mode === TAUNTS) {
      right.want.set(2.4, 7.4 + Math.sin(time * 7) * 0.5, 6.2);
      right.open = 0.35;
      lean = 0.13 + Math.sin(time * 5) * 0.02;
      brow = -0.5;
      shut = 0.2;
    } else if (boss.mode === POSES) {
      // Out of breath, but still a sight
      right.want.set(3.6, 10.6 + breath * 0.3, -0.6);
      left.want.set(-5.4, 9.4 + Math.sin(time * 5) * 0.4, 1.6);
      tilt = 0.14 + Math.sin(time * 5) * 0.025;
      this.squashWay += Math.sin(time * 9) * dt * 6;
      shut = 0.86;
      smile = 1;
      brow = 0.55;
    } else if (boss.mode === BEATEN) {
      const u = ease((t - boss.modeAt) / 50);
      left.want.set(-1.5, 8.7 + Math.sin(time * 9) * 0.18, 4.1);
      right.want.set(1.5, 8.7 + Math.sin(time * 9 + 1) * 0.18, 4.1);
      y = -1.5 * u;
      lean = 0.16 * u;
      tilt = Math.sin(time * 9) * 0.02;
      droop = u;
      shut = 0.7;
      brow = 0.9;
      smile = -1;
    } else if (boss.mode === GLOATS) {
      const beat = Math.sin(time * 6.5);
      left.want.set(-5.6, 11.4 + beat, 1);
      right.want.set(5.6, 11.4 - beat, 1);
      tilt = beat * 0.12;
      y = Math.abs(Math.sin(time * 6.5)) * 0.9;
      spin = Math.sin(time * 1.6) * 0.4;
      shut = 0.45;
      smile = 1;
      brow = 0.3;
    }

    this.group.position.set(x, y, z);
    this.group.rotation.set(0, facing + spin, 0);
    this.settle(dt, x, y, z);
    this.body.rotation.set(lean - this.flinch * 0.1, 0, tilt);
    this.body.scale.set(1 / Math.sqrt(this.squash), this.squash * (1 + breath * 0.008), 1 / Math.sqrt(this.squash));
    this.head.rotation.set(0, 0, tilt * 0.6);
    this.shoes.forEach((shoe, i) => {
      // They stay on the floor while he leans, and tap when he is pleased
      shoe.position.y = boss.mode === PREENS && i === 1 ? Math.max(0, Math.sin(time * 5)) * 0.25 : boss.mode === BEATEN ? 1.2 : 0;
      shoe.rotation.x = y > 0.4 && boss.mode === ATTACKS ? 0.5 : boss.mode === BEATEN ? -1.1 : 0;
      shoe.position.z = boss.mode === BEATEN ? 3.4 : 0.7;
    });
    this.flinch = Math.max(0, this.flinch - dt * 3);
    this.hair.move(dt, droop);
    this.expression(dt, time, isTalking, shut, brow, smile, eye, facing);
    for (const hand of this.hands) this.reach(hand, dt);
    this.crown();
  }

  close() {
    dispose(this.group);
  }

  /** The pose of an attack. The numbers of the attack say when and where, so everybody sees it strike where it strikes. */
  private act(a: Attack, step: number, time: number, facing: number, bossX: number, bossZ: number) {
    const strike = K.strikesAt(a);
    const t = step - strike;
    const wind = ease((step - a.start) / Math.max(1, a.warn));
    const pose = { x: bossX, y: 0, z: bossZ, lean: -0.1 * wind, tilt: 0, spin: 0, shut: 0.12 };
    const [left, right] = this.hands;
    const local = (wx: number, wy: number, wz: number) => {
      const [dx, dz] = [wx - pose.x, wz - pose.z];
      const [sin, cos] = [Math.sin(facing), Math.cos(facing)];
      return v(dx * cos - dz * sin, wy - pose.y, dx * sin + dz * cos);
    };
    const polar = (angle: number, far: number, high: number) => local(a.fromX + Math.sin(angle) * far, high, a.fromZ + Math.cos(angle) * far);

    switch (a.kind) {
      case K.SLAP: {
        const hits: [Hand, number, number, number][] = [[a.side === K.LEFT ? left : right, a.x, a.z, 0]];
        if (a.side !== 0) hits.push([a.side === K.LEFT ? right : left, a.x2, a.z2, K.secondSlap(a)]);
        for (const [hand, x, z, after] of hits) {
          const s = t - after;
          // It hangs above its place, trembles, and falls in a tenth of a second
          const high = s < -6 ? 12.5 + Math.sin(time * 38) * 0.12 * wind : mix(12.5, 0.45, ease((s + 6) / 6));
          hand.want.copy(s > 16 ? v(hand === left ? -4.6 : 4.6, 4, 1.1) : local(x, high, z));
          hand.flat = 1;
          hand.open = 1;
          hand.quick = s < -8 ? 8 : s > 16 ? 8 : 0;
        }
        pose.lean = t > -6 && t < 18 ? 0.24 : -0.14 * wind;
        break;
      }
      case K.SWEEP: {
        const hand = a.side === K.LEFT ? right : left;
        const angle = K.sweepAngle(a, t);
        hand.want.copy(polar(angle, t < 0 ? 7.6 : K.SWEEP_REACH - 1.2, t < 0 ? 1.1 + (1 - wind) * 3 : 0.9));
        hand.quick = t < 0 ? 8 : 0;
        hand.open = 1;
        hand.flat = 0.4;
        pose.spin = K.turnTo(facing, angle) * (t < 0 ? 0.35 * wind : 0.45);
        pose.lean = 0.16;
        break;
      }
      case K.STOMP:
        pose.y = t < 0 ? 4.4 * Math.sin(Math.min(1, Math.max(0, (t + 34) / 34)) ** 1.5 * Math.PI) : 0;
        left.want.set(-6, 9, 0);
        right.want.set(6, 9, 0);
        if (t >= 0) {
          left.want.set(-5.4, 3, 1);
          right.want.set(5.4, 3, 1);
        }
        break;
      case K.COMB: {
        const u = ease((t + 10) / 14);
        right.want.set(mix(4.4, 1.5, u), mix(12.5, 4.5, u), mix(-3.4, 7, u));
        right.open = t < 0 ? 0.05 : 1;
        right.quick = 14;
        if (t < 0) this.hold('comb', right, v(0, 1.4, 0), 0, 0, 0.5);
        pose.lean = mix(-0.16 * wind, 0.2, u);
        break;
      }
      case K.PERFUME:
        right.want.set(2.2, 8.2, 6);
        right.open = 0.2;
        this.hold('perfume', right, v(0, 0.6, 0), 0, 0, 0);
        left.want.set(0.2, 8.2 + (t > -14 && t < 0 ? Math.sin(time * 30) * 0.3 : 0), 5);
        pose.lean = 0.06;
        break;
      case K.MIRROR:
        left.want.set(-1, 7.6, 6.6);
        left.open = 0.1;
        this.hold('mirror', left, v(0, 0.3, 0), 0, 0, 0, 1.9);
        pose.shut = 0.5;
        break;
      case K.SPRAY: {
        const angle = K.sprayAngle(a, Math.max(0, t));
        pose.spin = K.turnTo(facing, angle);
        right.want.set(1.1, 3.6, 6);
        right.open = 0.15;
        right.quick = 14;
        this.hold('can', right, v(0, 0.2, 0), 0, 0, 0);
        pose.tilt = t > 0 ? Math.sin(time * 40) * 0.012 : 0;
        pose.lean = 0.12;
        break;
      }
      case K.FLOP: {
        // He crouches, jumps, and lies flat on the floor for a moment
        const u = Math.max(0, Math.min(1, (t + 42) / 42));
        pose.x = mix(a.fromX, a.x, ease(u));
        pose.z = mix(a.fromZ, a.z, ease(u));
        pose.y = 12 * Math.sin(u * Math.PI) - (t < -42 ? wind * 1.2 : 0);
        pose.lean = t < 0 ? u * u * 1.45 : mix(1.45, 0, ease((t - 14) / 20));
        if (t >= 0) pose.y = mix(1.6, 0, ease((t - 14) / 20));
        left.want.set(-7, 8, 1);
        right.want.set(7, 8, 1);
        left.open = right.open = 1;
        break;
      }
      case K.CURLERS:
        pose.tilt = Math.sin(time * 26) * 0.16 * wind;
        left.want.set(-3.4, 11.4, 0.8);
        right.want.set(3.4, 11.4, 0.8);
        if (t < 40) this.hair.push(Math.cos(time * 26) * 1.4, Math.sin(time * 17) * 0.6);
        break;
    }
    if (a.kind === K.STOMP && t >= 0 && t < 3) this.squashWay = Math.min(this.squashWay, -5);
    if (a.kind === K.FLOP && t >= 0 && t < 3) this.squashWay = Math.min(this.squashWay, -4);
    return pose;
  }

  private hold(what: Prop, hand: Hand, off: THREE.Vector3, rx: number, ry: number, rz: number, size = 1) {
    const one = this.held[what];
    one.visible = true;
    one.position.copy(hand.at).add(off);
    one.rotation.set(rx, ry, rz);
    one.scale.setScalar(size);
    if (what === 'can' || what === 'perfume') this.group.localToWorld(this.nozzle.copy(one.position).add(v(0, 1.2, 0.8)));
  }

  /** Soft things go on moving for a while. */
  private settle(dt: number, x: number, y: number, z: number) {
    const down = (y - this.wasY) / Math.max(0.004, dt);
    const [sin, cos] = [Math.sin(this.group.rotation.y), Math.cos(this.group.rotation.y)];
    const [dx, dz] = [x - this.wasX, z - this.wasZ];
    if (Math.hypot(dx, dz) < 3) this.hair.push(-(dx * cos - dz * sin) * 3, -(dx * sin + dz * cos) * 3);
    const want = 1 + Math.max(-0.12, Math.min(0.16, down * 0.007));
    const steps = Math.max(1, Math.ceil(dt / 0.012));
    for (let i = 0; i < steps; i++) {
      const s = dt / steps;
      this.squashWay += (want - this.squash) * 240 * s;
      this.squashWay *= Math.exp(-9 * s);
      this.squash += this.squashWay * s;
    }
    this.squash = Math.max(0.62, Math.min(1.3, this.squash));
    [this.wasX, this.wasY, this.wasZ] = [x, y, z];
  }

  private expression(dt: number, time: number, isTalking: boolean, shut: number, brow: number, smile: number, eye: { x: number; z: number } | null, facing: number) {
    this.blink = this.blink > 0 ? this.blink - dt : Math.random() < dt * 0.35 ? 0.16 : 0;
    const lid = Math.min(1, shut + (this.blink > 0 ? 1 : 0) + this.flinch * 0.6);
    const to = eye ? Math.max(-0.6, Math.min(0.6, K.turnTo(facing, Math.atan2(eye.x - this.group.position.x, eye.z - this.group.position.z)))) : 0;
    const down = eye ? Math.min(0.55, 8 / Math.max(6, Math.hypot(eye.x - this.group.position.x, eye.z - this.group.position.z)) * 0.45) : 0.1;
    for (const one of this.eyes) {
      one.ball.rotation.set(mix(one.ball.rotation.x, down, Math.min(1, dt * 9)), mix(one.ball.rotation.y, to, Math.min(1, dt * 9)), 0);
      one.lid.rotation.x = mix(one.lid.rotation.x, -1.25 + lid * 1.55, Math.min(1, dt * 26));
      one.brow.rotation.z = mix(one.brow.rotation.z, one.side * brow * 0.8, Math.min(1, dt * 10));
      one.brow.position.y = mix(one.brow.position.y, 9.72 + Math.max(0, brow) * 0.35 - Math.max(0, -brow) * 0.2, Math.min(1, dt * 10));
    }
    const speak = isTalking ? 0.25 + 0.75 * Math.abs(Math.sin(time * 11) * Math.sin(time * 6.3 + 1)) : smile < 0 ? 0.75 + Math.sin(time * 8) * 0.12 : 0.08;
    this.talk += (speak - this.talk) * Math.min(1, dt * 22);
    const wide = 1 + smile * 0.16 - this.talk * 0.16;
    this.lips.scale.set(wide, 0.3 + this.talk * 0.75, 1);
    this.inside.scale.set(wide * 0.86, (0.3 + this.talk * 0.75) * 0.86, 0.3);
    this.mouth.rotation.z = smile > 0 ? 0.1 : 0;
  }

  private reach(hand: Hand, dt: number) {
    const side = hand === this.hands[0] ? -1 : 1;
    if (hand.quick === 0) hand.at.copy(hand.want);
    else hand.at.lerp(hand.want, 1 - Math.exp(-hand.quick * dt));
    const shoulder = v(side * 3.15, 5.35, 0.5).applyEuler(this.body.rotation).multiply(this.body.scale);
    const over = shoulder.clone().lerp(hand.at, 0.5);
    const far = shoulder.distanceTo(hand.at);
    over.x += side * Math.max(0.6, 3.4 - far * 0.2);
    over.y += Math.max(-0.4, 2.4 - far * 0.2) * (hand.at.y > 6 ? 0.2 : 1);
    const way = hand.arm.bend(shoulder, over, hand.at);
    hand.group.position.copy(hand.at);
    const flat = new THREE.Quaternion().setFromUnitVectors(v(0, 1, 0), v(way.x, 0, way.z).normalize());
    const along = new THREE.Quaternion().setFromUnitVectors(v(0, 1, 0), way);
    hand.group.quaternion.copy(along).slerp(flat, hand.flat);
    hand.group.scale.setScalar(1 + hand.flat * 0.42);
    hand.fingers.forEach((finger, i) => (finger.rotation.x = mix(1.9, 0.12, hand.open) + (i === 3 ? 0 : 0.05 * i)));
  }

  private crown() {
    const top = this.hair.lean(v(0, 0, 0));
    const { crown, bow } = this.wears;
    crown.position.set(top.x, ROOTS + top.y - 0.9, top.z);
    crown.rotation.set(0.05, 0, 0.16 - top.x * 0.14);
    bow.position.set(1.7 + top.x * 0.2, ROOTS + 1.6, 1.9 + top.z * 0.2);
  }

  private hand(side: number, skin_: THREE.Material, gold: THREE.Material, white: THREE.Material, add: (to: THREE.Object3D, shape: THREE.BufferGeometry, material: THREE.Material) => THREE.Mesh): Hand {
    const arm = new Noodle(skin_, [0.78, 0.55]);
    const group = new THREE.Group();
    add(group, new THREE.SphereGeometry(1, 28, 20).scale(1.12, 1.18, 0.62).translate(0, 0.75, 0), skin_);
    add(group, frill(0.98, 1.35, 11), white).position.y = -0.25;
    const fingers: THREE.Object3D[] = [];
    for (let i = 0; i < 4; i++) {
      const finger = new THREE.Group();
      const isThumb = i === 3;
      const x = isThumb ? -side * 1 : -side * (-0.72 + i * 0.7);
      add(finger, new THREE.CapsuleGeometry(isThumb ? 0.33 : 0.36, isThumb ? 0.75 : 1.05, 8, 18).translate(0, 0.7, 0), skin_);
      if (i === 1 || i === 2) {
        add(finger, new THREE.TorusGeometry(0.38, 0.1, 10, 24).rotateX(Math.PI / 2).translate(0, 0.42, 0), gold);
        add(finger, new THREE.OctahedronGeometry(0.3).translate(0, 0.45, -0.46), new THREE.MeshPhysicalMaterial({ color: i === 1 ? '#19D3A2' : '#FF2F6E', roughness: 0.05, clearcoat: 1, emissive: i === 1 ? '#0B6B52' : '#7A1030' }));
      }
      finger.position.set(x, isThumb ? 0.6 : 1.5, 0);
      finger.rotation.z = isThumb ? side * 0.85 : side * (i - 1) * 0.16;
      fingers.push(finger);
      group.add(finger);
    }
    this.group.add(arm.mesh, group);
    return { arm, group, fingers, at: v(side * 4.6, 4, 1), want: v(side * 4.6, 4, 1), open: 0.7, flat: 0, quick: 9 };
  }

  private face(add: (to: THREE.Object3D, shape: THREE.BufferGeometry, material: THREE.Material) => THREE.Mesh, plain: THREE.Material, gold: THREE.Material) {
    const eyeWhite = new THREE.MeshPhysicalMaterial({ color: '#FFFFFF', roughness: 0.12, clearcoat: 1 });
    const shadow = new THREE.MeshPhysicalMaterial({ color: '#19B5A5', roughness: 0.35, sheen: 1, sheenColor: new THREE.Color('#D6FFF5') });
    const dark = new THREE.MeshStandardMaterial({ color: '#26103F', roughness: 0.5 });
    for (const side of [-1, 1]) {
      const socket = new THREE.Group();
      socket.position.set(side * 1.12, 8.45, 2.1);
      socket.rotation.y = side * 0.13;
      const ball = new THREE.Group();
      add(ball, new THREE.SphereGeometry(1.06, 36, 26), eyeWhite);
      add(ball, new THREE.SphereGeometry(1.075, 32, 24, 0, Math.PI * 2, 0, 0.5).rotateX(Math.PI / 2), new THREE.MeshPhysicalMaterial({ color: '#F2A91B', roughness: 0.15, clearcoat: 1 }));
      add(ball, new THREE.SphereGeometry(1.085, 28, 20, 0, Math.PI * 2, 0, 0.27).rotateX(Math.PI / 2), dark);
      add(ball, new THREE.SphereGeometry(0.15, 12, 10).translate(0.24, 0.32, 1.02), new THREE.MeshBasicMaterial({ color: '#FFFFFF' }));
      const lid = new THREE.Group();
      add(lid, new THREE.SphereGeometry(1.15, 36, 18, 0, Math.PI * 2, 0, Math.PI / 2).rotateX(0.2), shadow);
      for (let i = 0; i < 5; i++) {
        const a = (i - 2) * 0.34 + side * 0.12;
        add(lid, lock([v(Math.sin(a) * 1.12, 0.05, Math.cos(a) * 1.12), v(Math.sin(a * 1.2) * 1.5, 0.05, Math.cos(a) * 1.5), v(Math.sin(a * 1.35) * 1.78, 0.42, Math.cos(a) * 1.65)], [0.075, 0.06, 0.01], 6, 8), dark);
      }
      socket.add(ball, lid);
      this.head.add(socket);
      const brow = new THREE.Group();
      add(brow, lock([v(-0.95, -0.12, 0), v(-0.3, 0.2, 0.14), v(0.4, 0.2, 0.14), v(1.05, -0.1, -0.1)], [0.14, 0.27, 0.25, 0.08], 12, 20), this.hair.mesh.material);
      brow.position.set(side * 1.15, 9.72, 3);
      this.head.add(brow);
      this.eyes.push({ ball, lid, brow, side });
    }
    add(this.head, new THREE.SphereGeometry(0.62, 28, 20).scale(1.15, 0.9, 0.95).translate(0, 7.6, 3.42), new THREE.MeshPhysicalMaterial({ color: '#8E6BF0', roughness: 0.4, clearcoat: 0.4 }));
    add(this.head, new THREE.SphereGeometry(0.13, 12, 10).translate(1.62, 6.95, 3.12), dark);
    // Big ears with a pearl in each
    for (const side of [-1, 1]) {
      add(this.head, new THREE.SphereGeometry(0.85, 24, 18).scale(0.45, 1.1, 0.8).translate(side * 3.05, 7.9, 0.2), plain);
      add(this.head, new THREE.SphereGeometry(0.34, 20, 14).translate(side * 3.2, 6.75, 0.35), new THREE.MeshPhysicalMaterial({ color: '#FFF4EA', roughness: 0.2, clearcoat: 1 }));
      add(this.head, new THREE.TorusGeometry(0.18, 0.05, 8, 16).translate(side * 3.18, 7.15, 0.35), gold);
    }
  }
}

function belly() {
  return skin([{ x: 0, y: 3.9, z: 0, r: 4.15, flat: 0.86 }, { x: 0, y: 6.4, z: 0, r: 2.7 }, { x: 0, y: 3, z: 0.7, r: 3.9, flat: 0.75 }], v(0, 4, 0), 1.6, (p) => {
    const front = Math.max(0, Math.min(1, (p.z - 2.1) / 2)) * Math.max(0, 1 - ((p.x / 2.9) ** 2 + ((p.y - 3) / 3) ** 2));
    return COLORS.skin.clone().lerp(COLORS.belly, Math.min(1, front * 1.9)).lerp(COLORS.deep, Math.max(0, 1 - p.y / 2.4) * 0.5);
  });
}

/** How far a shape comes out to the front at some height. */
function frontOf(shape: THREE.BufferGeometry, y: number) {
  const place = shape.getAttribute('position');
  let far = 0;
  for (let i = 0; i < place.count; i++) if (Math.abs(place.getX(i)) < 0.4 && Math.abs(place.getY(i) - y) < 0.4) far = Math.max(far, place.getZ(i));
  return far;
}

function face() {
  return skin(
    [
      { x: 0, y: 8, z: 0, r: 2.75 },
      { x: 1.75, y: 6.75, z: 0.95, r: 1.55 },
      { x: -1.75, y: 6.75, z: 0.95, r: 1.55 },
      { x: 0, y: 6.3, z: 1.75, r: 1.6 },
      { x: 0, y: 9.3, z: -0.1, r: 2.1 },
    ],
    v(0, 7.6, 0.4),
    0.9,
    (p) => {
      const cheek = Math.max(0, 1 - Math.hypot(Math.abs(p.x) - 2.25, p.y - 6.95, (p.z - 2.2) * 0.8) / 1.05);
      return COLORS.skin.clone().lerp(COLORS.cheek, Math.min(0.85, cheek * 1.6)).lerp(COLORS.belly, Math.max(0, 1 - Math.hypot(p.x, p.y - 6, p.z - 3) / 1.9) * 0.5);
    },
  );
}

/** A collar in many folds. */
function frill(inner: number, outer: number, folds: number, deep = 0.17) {
  const [rings, sides] = [6, folds * 12];
  const place: number[] = [];
  const index: number[] = [];
  for (let i = 0; i <= rings; i++)
    for (let s = 0; s <= sides; s++) {
      const a = (s / sides) * Math.PI * 2;
      const u = i / rings;
      const r = inner + (outer - inner) * u;
      const wave = Math.sin(a * folds);
      place.push(Math.sin(a) * r, wave * (outer - inner) * deep * Math.min(1, u * 1.6) - u * u * 0.4, Math.cos(a) * r);
      if (i > 0 && s > 0) {
        const [p, q] = [(i - 1) * (sides + 1) + s - 1, i * (sides + 1) + s - 1];
        index.push(p, q, p + 1, p + 1, q, q + 1);
      }
    }
  const shape = new THREE.BufferGeometry();
  shape.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
  shape.setIndex(index);
  shape.computeVertexNormals();
  return shape;
}

const ruff = () => join([{ shape: frill(3.3, 5, 24, 0.27) }, { shape: frill(3.1, 4.5, 22, 0.27), at: at(0, 0.36, 0, 0, 0.1) }]);

type Add = (to: THREE.Object3D, shape: THREE.BufferGeometry, material: THREE.Material) => THREE.Mesh;

function adorn(add: Add, gold: THREE.Material): Record<Look['wears'], THREE.Object3D> {
  const [crown, sunglasses, moustache, bow] = [new THREE.Group(), new THREE.Group(), new THREE.Group(), new THREE.Group()];
  const gem = (color: string) => new THREE.MeshPhysicalMaterial({ color, roughness: 0.05, clearcoat: 1, emissive: color, emissiveIntensity: 0.25 });
  add(crown, new THREE.CylinderGeometry(1.15, 1, 0.75, 40, 1, true), Object.assign((gold as THREE.MeshStandardMaterial).clone(), { side: THREE.DoubleSide }));
  add(crown, new THREE.TorusGeometry(1.02, 0.12, 10, 40).rotateX(Math.PI / 2).translate(0, -0.36, 0), gold);
  for (let i = 0; i < 7; i++) {
    const a = (i / 7) * Math.PI * 2;
    add(crown, new THREE.ConeGeometry(0.42, 1.1, 4).translate(Math.sin(a) * 1.12, 0.75, Math.cos(a) * 1.12), gold);
    add(crown, new THREE.SphereGeometry(0.17, 14, 10).translate(Math.sin(a) * 1.12, 1.35, Math.cos(a) * 1.12), gem(['#FF2F6E', '#19D3A2', '#35A7FF'][i % 3]));
  }
  for (const s of [-1, 1]) {
    add(sunglasses, new THREE.CylinderGeometry(1.25, 1.25, 0.18, 40).rotateX(Math.PI / 2).scale(1.05, 0.86, 1).translate(s * 1.3, 8.5, 3.35), new THREE.MeshPhysicalMaterial({ color: '#2A0E4F', roughness: 0.05, clearcoat: 1, metalness: 0.4 }));
    add(sunglasses, new THREE.TorusGeometry(1.25, 0.17, 12, 40).scale(1.05, 0.86, 1).translate(s * 1.3, 8.5, 3.38), new THREE.MeshPhysicalMaterial({ color: '#FFD23F', roughness: 0.2, clearcoat: 1 }));
    add(moustache, lock([v(0, 7.05, 3.75), v(s * 1.1, 6.85, 3.8), v(s * 2.2, 7.1, 3.3), v(s * 3.1, 7.9, 2.9), v(s * 2.8, 8.5, 2.9), v(s * 2.3, 8.2, 3.1)], [0.34, 0.42, 0.36, 0.24, 0.1], 14, 40), new THREE.MeshPhysicalMaterial({ color: '#3A1760', roughness: 0.35, clearcoat: 0.6 }));
  }
  const satin = new THREE.MeshPhysicalMaterial({ color: '#FFD23F', roughness: 0.35, sheen: 1 });
  add(bow, new THREE.SphereGeometry(0.5, 20, 14), satin);
  for (const s of [-1, 1]) add(bow, new THREE.ConeGeometry(1.05, 1.9, 24, 1).scale(1, 1, 0.55).rotateZ((s * Math.PI) / 2).translate(s * 1.1, 0, 0), satin);
  bow.rotation.set(0, 0.5, -0.35);
  return { crown, sunglasses, moustache, bow };
}

/** The comb he throws is the comb he holds. */
export function comb(): THREE.BufferGeometry {
  const parts = [{ shape: new THREE.BoxGeometry(5.6, 0.7, 0.42), color: '#FF3F7F', at: at(0, 0.9, 0) }];
  for (let i = 0; i < 13; i++) parts.push({ shape: new THREE.BoxGeometry(0.2, 1.7, 0.3), color: '#FF7FA9', at: at(-2.55 + i * 0.425, -0.2, 0) });
  return join(parts);
}

function tools(add: Add, gold: THREE.Material): Record<Prop, THREE.Object3D> {
  const shiny = new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.25, clearcoat: 0.8 });
  const [combs, mirror, can, perfume] = [new THREE.Group(), new THREE.Group(), new THREE.Group(), new THREE.Group()];
  add(combs, comb(), shiny);
  add(mirror, new THREE.TorusGeometry(1.5, 0.24, 14, 48).translate(0, 2.3, 0), gold);
  add(mirror, new THREE.CylinderGeometry(1.46, 1.46, 0.16, 48).rotateX(Math.PI / 2).translate(0, 2.3, 0), new THREE.MeshPhysicalMaterial({ color: '#E8FBFF', metalness: 1, roughness: 0.03 }));
  add(mirror, lock([v(0, 0.8, 0), v(0, 0, 0), v(0, -1.1, 0)], [0.22, 0.3, 0.36], 14, 16), gold);
  add(can, join([
    { shape: new THREE.CylinderGeometry(0.85, 0.85, 3, 36), color: '#19B5A5' },
    { shape: new THREE.CylinderGeometry(0.87, 0.87, 0.7, 36), color: '#FFF4EA' },
    { shape: new THREE.SphereGeometry(0.85, 30, 16, 0, Math.PI * 2, 0, Math.PI / 2), color: GOLD, at: at(0, 1.5, 0, 0, 0, 0, 1, 0.5, 1) },
    { shape: new THREE.CylinderGeometry(0.28, 0.28, 0.5, 20), color: '#FF3F7F', at: at(0, 2.05, 0) },
  ]), shiny);
  add(perfume, join([
    { shape: new THREE.SphereGeometry(1.15, 32, 22), color: '#FF8FC2', at: at(0, 0, 0, 0, 0, 0, 1, 0.95, 0.8) },
    { shape: new THREE.CylinderGeometry(0.3, 0.4, 0.7, 20), color: GOLD, at: at(0, 1.25, 0) },
    { shape: new THREE.SphereGeometry(0.5, 20, 14), color: '#7A4BD0', at: at(-1.3, 1.5, 0) },
    { shape: new THREE.CylinderGeometry(0.1, 0.1, 1.2, 10), color: GOLD, at: at(-0.6, 1.5, 0, 0, 0, Math.PI / 2) },
  ]), shiny);
  return { comb: combs, mirror, can, perfume };
}

