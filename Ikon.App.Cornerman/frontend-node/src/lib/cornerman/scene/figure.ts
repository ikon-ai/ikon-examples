import * as THREE from 'three';
import { CORNERS, type FighterNow } from '../state';
import { DESIGNS, type Design } from './creatures';
import { Face } from './face';
import { fleshy, fleshyShadow, rubber, Wobble } from './flesh';
import { Limb } from './limb';
import { makeExtras } from './extras';
import { type Pose, REST, type Stance } from './poses';
import { band, type Flesh, Shape, skin, smooth } from './sculpt';

const KEYS = Object.keys(REST) as (keyof Pose)[];
const DETAIL = 40;

const [v1, v2, v3, v4] = Array.from({ length: 4 }, () => new THREE.Vector3());
const [m1, m2] = [new THREE.Matrix4(), new THREE.Matrix4()];
const euler = new THREE.Euler();

interface Foot {
  mesh: THREE.Group;
  leg: Limb;
  side: number;
  /** Where it stands in the world, where it steps to, and how far the step is, 0 to 1. */
  at: THREE.Vector3;
  from: THREE.Vector3;
  to: THREE.Vector3;
  step: number;
  now: THREE.Vector3;
}

/** One wrestler: a soft body on two feet that keeps its balance, with arms, a face and flesh that wobbles. */
export class Figure {
  readonly group = new THREE.Group();
  readonly design: Design;
  readonly wobble = new Wobble();
  readonly pose: Pose = { ...REST };
  /** Set while the creature holds a pie. */
  readonly pie = makePie();
  private readonly speed = Object.fromEntries(KEYS.map((k) => [k, 0])) as Record<keyof Pose, number>;
  private readonly hips = new THREE.Group();
  private readonly turn = new THREE.Group();
  private readonly flesh = new THREE.Group();
  private readonly head = new THREE.Group();
  private readonly shape: Shape;
  private readonly face: Face;
  private readonly arms: { limb: Limb; hand: THREE.Group; fingers: THREE.Object3D[]; side: number }[] = [];
  private readonly feet: Foot[] = [];
  private readonly neck: Limb | null = null;
  private readonly cream: THREE.Mesh;
  private readonly middle: THREE.Vector3;
  private readonly before = new THREE.Vector3();
  private readonly pull = new THREE.Vector3();
  private readonly swift = new THREE.Vector3();
  private blink = 2;
  private isPlaced = false;
  private readonly plasters = new THREE.Group();
  private readonly medals = new THREE.Group();

  constructor(readonly kind: string, readonly corner: number) {
    const design = (this.design = DESIGNS[kind] ?? DESIGNS.hippo);
    this.shape = new Shape(design.lumps);
    this.middle = new THREE.Vector3(...design.middle);
    const flesh: Flesh = {
      head: (y) => smooth(design.neck - 0.2, design.neck + 0.26, y),
      soft: (x, y, z) => Math.max(0, 1 - Math.hypot(x - design.belly[0], (y - design.belly[1]) * 1.1, (z - design.belly[2]) * 0.8) / 1.25) + smooth(design.neck, design.neck + 0.3, y) * 0.16,
    };
    const body = new THREE.Mesh(skin(this.shape, this.middle, DETAIL, design.paint, flesh), fleshy(this.wobble));
    const beltHeight = (t: number) => design.belt + 0.1 * (1 - Math.cos(t)) * 0.5;
    const cloth = band(this.shape, beltHeight, 0.27, 0.12, flesh);
    const belt = new THREE.Mesh(cloth, fleshy(this.wobble, { color: CORNERS[corner].color, roughness: 0.36, clearcoat: 0.6, clearcoatRoughness: 0.25, sheen: 1, sheenColor: new THREE.Color(CORNERS[corner].light), sheenRoughness: 0.4 }));
    for (const mesh of [body, belt]) {
      mesh.castShadow = mesh.receiveShadow = true;
      mesh.customDepthMaterial = fleshyShadow(this.wobble);
      mesh.frustumCulled = false;
    }
    this.wobble.uniforms.uPivot.value.set(0, design.neck, 0);
    this.flesh.add(body, belt, this.head);

    const lid = new THREE.Color();
    if (design.long) {
      const head = new Shape(design.long.head);
      design.long.paint(new THREE.Vector3(), new THREE.Vector3(), lid);
      const still: Flesh = { head: () => 0, soft: () => 0.1 };
      const mesh = new THREE.Mesh(skin(head, new THREE.Vector3(), 24, design.long.paint, still), rubber({ vertexColors: true }));
      mesh.castShadow = mesh.receiveShadow = true;
      this.face = new Face(design, head, lid);
      this.head.add(mesh);
      this.neck = new Limb(rubber({ color: design.long.color }), (t) => 0.2 - 0.09 * smooth(0, 0.6, t));
      this.flesh.add(this.neck.mesh);
    } else {
      design.paint(new THREE.Vector3(design.eyes.at[0], design.eyes.at[1] + 0.25, 0), new THREE.Vector3(), lid);
      this.face = new Face(design, this.shape, lid);
    }
    this.head.add(this.face.group, this.plasters);
    makeExtras(design, this.shape, this.middle, flesh, this.wobble, this.head, this.flesh);

    const { arm, leg } = design;
    const armSkin = rubber({ color: arm.color });
    for (const side of [1, -1]) {
      const limb = new Limb(armSkin, (t) => arm.thick * (1.12 - 0.42 * t + 0.1 * Math.sin(t * Math.PI)));
      const { hand, fingers } = makeHand(arm.hand, armSkin, rubber({ color: arm.palm }), side);
      this.arms.push({ limb, hand, fingers, side });
      this.group.add(limb.mesh, hand);
    }
    const legSkin = rubber({ color: leg.color });
    for (const side of [1, -1]) {
      const limb = new Limb(legSkin, (t) => leg.thick * (1.1 - 0.35 * t));
      const mesh = makeFoot(leg.foot, legSkin, rubber({ color: leg.sole }));
      this.feet.push({ mesh, leg: limb, side, at: new THREE.Vector3(), from: new THREE.Vector3(), to: new THREE.Vector3(), step: 1, now: new THREE.Vector3() });
      this.group.add(limb.mesh, mesh);
    }

    const knot = new THREE.Mesh(new THREE.TorusKnotGeometry(0.11, 0.055, 60, 10, 2, 3), belt.material.clone());
    knot.material = rubber({ color: CORNERS[corner].color, roughness: 0.36, clearcoat: 0.6 });
    const back = this.onSkin(0, beltHeight(Math.PI), -1);
    knot.position.set(0, back.y, back.z - 0.08);
    knot.castShadow = true;
    this.cream = makeCream();
    const eyes = design.eyes.at;
    this.cream.position.set(0, eyes[1] - 0.12, (design.long ? 0.3 : this.shape.front(0, eyes[1] - 0.2)) - 0.04);
    this.cream.scale.setScalar(design.long ? 0.62 : 1);
    this.cream.visible = false;
    this.head.add(this.cream);
    this.flesh.add(knot, this.medals);
    this.turn.add(this.flesh);
    this.hips.add(this.turn);
    this.group.add(this.hips, this.pie);
    this.pie.visible = false;
    this.turn.position.y = 0.95;
    this.flesh.position.y = -0.95;
  }

  /** The highest point, where stars and words float. */
  get top() {
    return this.design.long ? 3.0 : this.design.eyes.at[1] + 0.45;
  }

  /** What the creature has kept from its bouts. */
  wear(plasters: number[], medals: number) {
    this.plasters.clear();
    for (const spot of plasters) this.plasters.add(this.makePlaster(spot));
    this.medals.clear();
    for (let i = 0; i < Math.min(5, medals); i++) {
      const turn = 0.42 + i * 0.24;
      const y = this.design.belt + 0.1 * (1 - Math.cos(turn)) * 0.5 - 0.12;
      const at = this.shape.hit(v1.set(0, y, 0), v2.set(Math.sin(turn), 0, Math.cos(turn)), 2.6, v3).clone();
      const medal = new THREE.Mesh(new THREE.CylinderGeometry(0.1, 0.1, 0.035, 28).rotateX(Math.PI / 2), new THREE.MeshPhysicalMaterial({ color: '#FFC83A', metalness: 0.9, roughness: 0.25 }));
      medal.position.set(at.x + Math.sin(turn) * 0.12, y, at.z + Math.cos(turn) * 0.12);
      medal.rotation.y = turn;
      medal.castShadow = true;
      this.medals.add(medal);
    }
  }

  /** Something hits the body from a place in the world. */
  hit(from: THREE.Vector3, power: number) {
    const way = this.flesh.worldToLocal(v1.copy(from)).sub(this.middle);
    way.y = THREE.MathUtils.clamp(way.y, -0.4, 0.2);
    this.wobble.hit(this.shape.hit(this.middle, way.normalize(), 3, v2), power);
  }

  handAt(index: number, to: THREE.Vector3) {
    return this.arms[index].hand.getWorldPosition(to);
  }

  headAt(to: THREE.Vector3) {
    return this.head.localToWorld(to.set(0, this.design.eyes.at[1], this.design.eyes.at[2]));
  }

  /** Goes to a place at once, without walking there. */
  jumpTo() {
    this.isPlaced = false;
  }

  update(dt: number, at: { x: number; y: number; z: number; facing: number }, now: Pick<FighterNow, 'blind'>, stance: Stance, lookAt: THREE.Vector3 | null, time: number) {
    const { group, pose } = this;
    this.settle(dt, stance);
    group.position.set(at.x, at.y, at.z);
    group.rotation.y = at.facing;

    const wide = 1 / Math.sqrt(Math.max(0.3, pose.tall));
    this.hips.position.y = pose.lift;
    this.hips.rotation.set(pose.pitch, pose.twist, pose.roll, 'YXZ');
    this.turn.rotation.x = pose.spin;
    this.flesh.scale.set(wide, pose.tall, wide);

    // The flesh stays behind when the body moves, and swings back when it stops
    v1.set(at.x, at.y + pose.lift, at.z);
    if (!this.isPlaced) this.before.copy(v1);
    v2.subVectors(v1, this.before).divideScalar(Math.max(dt, 0.001));
    this.before.copy(v1);
    this.pull.subVectors(v2, this.swift).divideScalar(Math.max(dt, 0.001)).clampLength(0, 60);
    this.swift.copy(v2);
    this.pull.applyAxisAngle(v3.set(0, 1, 0), -at.facing).multiplyScalar(0.32);
    this.wobble.update(dt, this.pull);
    this.wobble.uniforms.uSwell.value = pose.swell;

    this.turnHead(lookAt, dt, time, stance);
    group.updateMatrixWorld(true);
    m1.copy(group.matrixWorld).invert().multiply(this.flesh.matrixWorld);
    this.moveArms(stance, time, m1);
    this.moveFeet(dt, stance, at.facing, m1, time);
    this.isPlaced = true;

    this.cream.visible = now.blind > 0;
    if (now.blind > 0) {
      const size = (this.design.long ? 0.62 : 1) * (0.55 + 0.45 * Math.min(1, now.blind / 1.2));
      this.cream.scale.set(size, size * 1.08, size * 0.8);
    }
    this.pie.visible = stance.holds === 'pie';
    if (this.pie.visible) {
      const hand = this.arms[1].hand.position;
      this.pie.position.set(hand.x, hand.y + this.design.arm.hand * 0.95, hand.z);
    }
  }

  dispose() {
    this.group.traverse((o) => {
      if (o instanceof THREE.Mesh) {
        (o.geometry as THREE.BufferGeometry).dispose();
        for (const m of Array.isArray(o.material) ? o.material : [o.material]) (m as THREE.Material).dispose();
      }
    });
    this.group.removeFromParent();
  }

  /** Every number of the pose is on a spring of its own, so nothing ever starts or stops at once. */
  private settle(dt: number, { pose: want, quick, damp, isSpinning }: Stance) {
    const { pose, speed } = this;
    const step = Math.min(dt, 0.05) / 3;
    for (const key of KEYS) {
      if (key === 'spin') {
        if (isSpinning) pose.spin = want.spin;
        else pose.spin = 0;
        continue;
      }
      const k = (key === 'lift' && want.lift !== 0) || key === 'open' ? 26 : quick;
      for (let i = 0; i < 3; i++) {
        speed[key] += ((want[key] - pose[key]) * k * k - speed[key] * 2 * damp * k) * step;
        pose[key] += speed[key] * step;
      }
    }
    pose.lift = Math.max(want.lift < 0 ? -0.5 : -0.02, pose.lift);
    pose.tall = THREE.MathUtils.clamp(pose.tall, 0.45, 1.3);
  }

  private turnHead(lookAt: THREE.Vector3 | null, dt: number, time: number, stance: Stance) {
    const { pose, design } = this;
    let [yaw, up] = [0, 0];
    if (lookAt && stance.pose.dizzy < 0.5) {
      v1.copy(lookAt);
      this.group.updateMatrixWorld();
      this.group.worldToLocal(v1);
      yaw = Math.atan2(v1.x, v1.z);
      up = Math.atan2(v1.y - design.eyes.at[1], Math.hypot(v1.x, v1.z));
    }
    // The head turns some of the way, and the eyes do the rest
    const reach = design.long ? 1.5 : 0.85;
    const headYaw = THREE.MathUtils.clamp(yaw * 0.75, -reach, reach);
    this.yaw += (headYaw - this.yaw) * (1 - Math.exp(-dt * 13));
    this.blink -= dt;
    if (this.blink < -0.14) this.blink = 1.4 + Math.random() * 3.4;
    const shut = this.blink < 0 ? Math.sin((-this.blink / 0.14) * Math.PI) : 0;
    euler.set(pose.headX - THREE.MathUtils.clamp(up, -0.4, 0.4) * 0.4, pose.headY + this.yaw, pose.headZ, 'YXZ');
    if (design.long && this.neck) {
      const { from, to } = design.long;
      const bob = Math.sin(time * 3.1 + this.corner) * 0.03;
      this.head.rotation.copy(euler);
      this.head.position.set(to[0] - pose.roll * 0.35 + pose.headZ * 0.2, to[1] + bob - Math.abs(pose.headX) * 0.25, to[2] + pose.headX * 0.5 - pose.pitch * 0.2);
      v1.set(...from);
      v2.set((from[0] + this.head.position.x) / 2 + pose.headZ * 0.3, (from[1] + to[1]) / 2 + 0.05, from[2] + 0.34 - pose.headX * 0.2);
      v3.copy(this.head.position).add(v4.set(0, -0.12, -0.06));
      this.neck.reach(v1, v2, v3);
    } else {
      m2.makeRotationFromEuler(euler);
      this.wobble.uniforms.uTurn.value.setFromMatrix4(m2);
      this.head.rotation.copy(euler);
      this.head.position.set(0, design.neck, 0).sub(v1.set(0, design.neck, 0).applyEuler(euler));
    }
    this.face.update({
      ...pose,
      lidTop: THREE.MathUtils.clamp(Math.max(pose.lidTop, shut), 0, 1),
      lidLow: THREE.MathUtils.clamp(Math.max(pose.lidLow, shut * 0.8), 0, 1),
      open: THREE.MathUtils.clamp(pose.open, 0, 1.1),
      dizzy: THREE.MathUtils.clamp(pose.dizzy, 0, 1),
      lookX: THREE.MathUtils.clamp(pose.lookX + (yaw - this.yaw) * 1.3, -1, 1),
      lookY: THREE.MathUtils.clamp(pose.lookY + up * 1.1, -0.8, 0.8),
    }, dt);
  }
  private yaw = 0;

  private moveArms(stance: Stance, time: number, toRoot: THREE.Matrix4) {
    const { pose, design } = this;
    const { arm } = design;
    this.arms.forEach(({ limb, hand, fingers, side }, i) => {
      const [x, y, z] = i === 0 ? [pose.leftX, pose.leftY, pose.leftZ] : [pose.rightX, pose.rightY, pose.rightZ];
      const from = v1.set(arm.at[0] * side, arm.at[1], arm.at[2]);
      const to = v2.set(from.x + x * side * arm.long, from.y + y * arm.long, from.z + z * arm.long);
      // Never through the own belly
      const inside = this.shape.distance(to.x, to.y, to.z);
      if (inside < arm.hand * 0.85) to.addScaledVector(this.shape.normal(to.x, to.y, to.z, v3), arm.hand * 0.85 - inside);
      const over = v3.addVectors(from, to).multiplyScalar(0.5);
      const slack = Math.max(0.08, arm.long * 1.02 - from.distanceTo(to));
      over.x += side * slack * 0.85;
      over.y -= slack * 0.55;
      over.z -= slack * 0.1;
      from.applyMatrix4(toRoot);
      over.applyMatrix4(toRoot);
      to.applyMatrix4(toRoot);
      limb.reach(from, over, to);
      hand.position.copy(to);
      hand.quaternion.setFromUnitVectors(v4.set(0, 1, 0), over.subVectors(to, over).normalize());
      fingers.forEach((f, k) => (f.rotation.x = 0.35 + (stance.fingers > 0 ? Math.sin(time * 24 + k * 1.7 + i) * 0.75 * stance.fingers : 0)));
    });
  }

  private moveFeet(dt: number, stance: Stance, facing: number, toRoot: THREE.Matrix4, time: number) {
    const { leg } = this.design;
    const { group } = this;
    const speed = Math.hypot(this.swift.x, this.swift.z);
    this.feet.forEach((foot, i) => {
      const other = this.feet[1 - i];
      const hip = v1.set(leg.at[0] * foot.side, leg.at[1], leg.at[2]).applyMatrix4(toRoot);
      if (stance.feet === 'floor' && this.pose.lift < 0.14) {
        // Under the hip, and a little ahead when it walks
        const home = v2.set(leg.at[0] * foot.side * 1.12, 0, 0.1).applyAxisAngle(v3.set(0, 1, 0), facing).add(group.position);
        home.x += this.swift.x * 0.12;
        home.z += this.swift.z * 0.12;
        if (!this.isPlaced) {
          foot.at.copy(home);
          foot.step = 1;
        }
        if (foot.step >= 1 && other.step >= 0.7 && foot.at.distanceTo(home) > 0.24 + speed * 0.05) {
          foot.from.copy(foot.at);
          foot.step = 0;
        }
        if (foot.step < 1) {
          foot.to.copy(home);
          foot.step = Math.min(1, foot.step + dt / Math.max(0.1, 0.24 - speed * 0.02));
          foot.at.lerpVectors(foot.from, foot.to, foot.step);
        }
        const up = Math.sin(foot.step * Math.PI) * (0.15 + speed * 0.02);
        foot.now.set(foot.at.x, group.position.y + leg.foot[1] * 0.8 + up, foot.at.z);
        group.worldToLocal(foot.now);
        foot.mesh.rotation.set(up * 1.2, foot.side * 0.22, 0);
      } else {
        const sit = stance.feet === 'sitting';
        const kick = stance.feet === 'flailing' ? Math.sin(time * 19 + i * Math.PI) * 0.3 : 0;
        v2.set(leg.at[0] * foot.side * (sit ? 1.35 : 1.05), leg.at[1] - (sit ? 0.06 : 0.42), sit ? 0.98 : 0.24 + kick).applyMatrix4(toRoot);
        if (sit) v2.y = Math.max(v2.y, 0.24);
        foot.now.lerp(v2, 1 - Math.exp(-dt * 24));
        foot.at.copy(group.localToWorld(v3.copy(foot.now))).setY(0);
        foot.step = 1;
        foot.mesh.rotation.set(sit ? -1.15 : 0.4 + this.pose.spin, foot.side * (sit ? 0.35 : 0.2), 0);
      }
      foot.mesh.position.copy(foot.now);
      const ankle = v3.copy(foot.now).setZ(foot.now.z - leg.foot[2] * 0.3);
      const knee = v2.addVectors(hip, ankle).multiplyScalar(0.5);
      knee.z += 0.1;
      knee.x += foot.side * 0.06;
      foot.leg.reach(hip, knee, ankle);
    });
  }

  private onSkin(x: number, y: number, z: number) {
    return this.shape.hit(v1.set(0, y, 0), v2.set(x, 0, z).normalize(), 2.6, v3).clone();
  }

  private makePlaster(spot: number): THREE.Group {
    const { design } = this;
    const spots: [number, number][] = [[-0.62, 0.5], [0.7, 0.12], [-0.3, 0.95], [0.5, 0.75], [-0.8, -0.05], [0.12, 1.0]];
    const [side, up] = spots[spot % spots.length];
    const shape = design.long ? new Shape(design.long.head) : this.shape;
    const middle = design.long ? new THREE.Vector3() : new THREE.Vector3(0, design.eyes.at[1] - 0.18, design.eyes.at[2] - 0.4);
    const at = shape.hit(middle, v2.set(side, up, 0.62).normalize(), 2.4, new THREE.Vector3());
    const out = shape.normal(at.x, at.y, at.z, new THREE.Vector3());
    const group = new THREE.Group();
    const cloth = rubber({ color: '#F6C9A0', roughness: 0.8, clearcoat: 0 });
    for (const turn of [0.75, -0.75]) {
      const strip = new THREE.Mesh(new THREE.CapsuleGeometry(0.04, 0.17, 4, 10), cloth);
      strip.scale.z = 0.4;
      strip.rotation.z = turn;
      strip.castShadow = true;
      group.add(strip);
    }
    const pad = new THREE.Mesh(new THREE.BoxGeometry(0.07, 0.07, 0.045), rubber({ color: '#FFF1E0', roughness: 0.9, clearcoat: 0 }));
    pad.rotation.z = 0.75;
    group.add(pad);
    group.position.copy(at).addScaledVector(out, 0.008);
    group.quaternion.setFromUnitVectors(v1.set(0, 0, 1), out);
    group.scale.setScalar(design.long ? 0.7 : 1);
    return group;
  }
}

function makeHand(size: number, back: THREE.Material, palm: THREE.Material, side: number) {
  const hand = new THREE.Group();
  const ball = new THREE.SphereGeometry(1, 22, 16);
  const add = (material: THREE.Material, at: [number, number, number], r: [number, number, number], to: THREE.Object3D = hand) => {
    const mesh = new THREE.Mesh(ball, material);
    mesh.position.set(at[0] * size, at[1] * size, at[2] * size);
    mesh.scale.set(r[0] * size, r[1] * size, r[2] * size);
    mesh.castShadow = mesh.receiveShadow = true;
    to.add(mesh);
    return mesh;
  };
  add(back, [0, 0.25, 0], [0.92, 0.95, 0.72]);
  add(palm, [0, 0.35, 0.34], [0.6, 0.62, 0.42]);
  add(back, [side * -0.78, 0.35, 0.22], [0.34, 0.5, 0.34]).rotation.z = side * 0.7;
  const fingers = [-1, 0, 1].map((i) => {
    const finger = new THREE.Group();
    finger.position.set(i * 0.52 * size, 0.85 * size, 0);
    add(back, [0, 0.3, 0], [0.32, 0.5, 0.34], finger);
    hand.add(finger);
    return finger;
  });
  return { hand, fingers };
}

function makeFoot(size: [number, number, number], skinOf: THREE.Material, sole: THREE.Material) {
  const foot = new THREE.Group();
  const ball = new THREE.SphereGeometry(1, 24, 16);
  const main = new THREE.Mesh(ball, skinOf);
  main.scale.set(size[0], size[1], size[2]);
  main.position.z = size[2] * 0.25;
  foot.add(main);
  for (const i of [-1, 0, 1]) {
    const toe = new THREE.Mesh(ball, i === 0 ? sole : sole);
    toe.scale.setScalar(size[1] * 0.62);
    toe.position.set(i * size[0] * 0.58, size[1] * 0.02, size[2] * (1.12 - Math.abs(i) * 0.14));
    foot.add(toe);
  }
  const pad = new THREE.Mesh(ball, sole);
  pad.scale.set(size[0] * 0.8, size[1] * 0.4, size[2] * 0.8);
  pad.position.set(0, -size[1] * 0.66, size[2] * 0.25);
  foot.add(pad);
  foot.traverse((o) => (o.castShadow = o.receiveShadow = true));
  return foot;
}

/** A cream pie in a tin dish. */
export function makePie(): THREE.Group {
  const pie = new THREE.Group();
  const dish = new THREE.Mesh(new THREE.CylinderGeometry(0.26, 0.18, 0.09, 28), new THREE.MeshPhysicalMaterial({ color: '#C9D2E0', metalness: 0.85, roughness: 0.3 }));
  const cream = new THREE.MeshPhysicalMaterial({ color: '#FFF6E2', roughness: 0.55, clearcoat: 0.3 });
  pie.add(dish);
  for (let i = 0; i < 9; i++) {
    const turn = (i / 9) * Math.PI * 2;
    const puff = new THREE.Mesh(new THREE.SphereGeometry(0.085, 14, 10), cream);
    puff.position.set(Math.cos(turn) * 0.18, 0.08, Math.sin(turn) * 0.18);
    pie.add(puff);
  }
  const top = new THREE.Mesh(new THREE.ConeGeometry(0.17, 0.2, 20), cream);
  top.position.y = 0.15;
  const cherry = new THREE.Mesh(new THREE.SphereGeometry(0.06, 16, 12), rubber({ color: '#E0143C', roughness: 0.2 }));
  cherry.position.y = 0.27;
  pie.add(top, cherry);
  pie.traverse((o) => (o.castShadow = true));
  return pie;
}

function makeCream(): THREE.Mesh {
  const g = new THREE.SphereGeometry(0.42, 40, 28);
  const place = g.getAttribute('position');
  for (let i = 0; i < place.count; i++) {
    const [x, y, z] = [place.getX(i), place.getY(i), place.getZ(i)];
    const turn = Math.atan2(y, x);
    const drip = y < 0 ? 1 + 0.4 * Math.max(0, Math.sin(turn * 9 + 1)) * (-y / 0.42) : 1;
    const lump = 1 + 0.1 * Math.sin(turn * 5) + 0.07 * Math.sin(turn * 11 + z * 9);
    place.setXYZ(i, x * lump, y * lump * drip, z * 0.42 * lump);
  }
  g.computeVertexNormals();
  const mesh = new THREE.Mesh(g, new THREE.MeshPhysicalMaterial({ color: '#FFF6E2', roughness: 0.5, clearcoat: 0.4 }));
  mesh.castShadow = true;
  return mesh;
}
