import * as THREE from 'three';
import type { Walker } from '../../../generated/protocol/sky-beat';
import { type Ground, RADIUS, randomFrom } from '../ground';
import { lump, merge, part } from './clay';

/** The order is that of Doing in Rules/World.cs. */
export const DOING = ['idle', 'sleep', 'eat', 'pick', 'farm', 'fish', 'chop', 'build', 'chat', 'play', 'rest', 'pray', 'dance', 'sing', 'give', 'shelter', 'plant', 'stack', 'gaze', 'guard', 'tell', 'held', 'tumble'] as const;
type Doing = (typeof DOING)[number];

/** The order is that of Carry in Rules/World.cs. */
const CARRY = ['none', 'basket', 'wood', 'fish', 'stone', 'seedling'] as const;

export interface PersonData {
  id: number;
  name: string;
  isChild: boolean;
  figure: { skin: string; hair: string; cloth: string; second: string; hat: string; tall: number; round: number };
}

const at = (g: THREE.BufferGeometry, x: number, y: number, z: number) => g.translate(x, y, z);
const dot = (r: number, wide = 14, high = 10) => new THREE.SphereGeometry(r, wide, high);
const SCALE = 1.12;

/** Something that nobody can walk through. wide: in radians. */
export interface Solid {
  dir: THREE.Vector3;
  wide: number;
}

const UP = new THREE.Vector3(0, 1, 0);

/** Moves a place out of the things that stand there. The rules move people from place to place and don't know how wide a house is. */
export function walkAround(at: THREE.Vector3, solid: Solid[]) {
  for (const s of solid) {
    const near = at.angleTo(s.dir);
    if (near >= s.wide) continue;
    const out = at.clone().addScaledVector(s.dir, -at.dot(s.dir));
    // Whoever is right inside comes out by the door
    if (out.lengthSq() < 1e-3) out.set(0, 0, 1).applyQuaternion(new THREE.Quaternion().setFromUnitVectors(UP, s.dir));
    at.copy(s.dir).multiplyScalar(Math.cos(s.wide)).addScaledVector(out.normalize(), Math.sin(s.wide));
  }
}

/** One small person, made of a body, a head, two arms and two legs. */
class Figure {
  readonly root = new THREE.Group();
  readonly head = new THREE.Group();
  readonly place = new THREE.Vector3();
  readonly dir = new THREE.Vector3(0, 0, 1);
  doing: Doing = 'idle';
  moves = false;
  with = 0;
  mood = 0;
  wet = false;
  isSpeaking = false;
  /** Words hang over them, so they are out of the house for as long. */
  isSpoken = false;
  visible = true;
  private readonly body = new THREE.Group();
  private readonly arms: THREE.Group[] = [];
  private readonly legs: THREE.Group[] = [];
  private readonly mouth: THREE.Mesh;
  private readonly lids: THREE.Mesh[] = [];
  private readonly load = new THREE.Group();
  private readonly want = new THREE.Vector3();
  private readonly goal = new THREE.Vector3();
  private readonly face = new THREE.Vector3(0, 0, 1);
  private high = 0;
  private stride = 0;
  private carries = 0;
  private hasPlace = false;
  private readonly offset: number;
  private readonly made: THREE.BufferGeometry[] = [];

  constructor(readonly data: PersonData, private readonly material: THREE.Material, private readonly ground: Ground) {
    const f = data.figure;
    this.offset = data.id * 1.7;
    const w = f.round;
    const add = (to: THREE.Object3D, parts: THREE.BufferGeometry[]) => {
      const g = merge(parts);
      this.made.push(g);
      const mesh = new THREE.Mesh(g, material);
      mesh.castShadow = mesh.receiveShadow = true;
      to.add(mesh);
      return mesh;
    };

    const dark = new THREE.Color(f.cloth).multiplyScalar(0.66);
    const coat = new THREE.LatheGeometry([[0.001, 0.13], [0.135 * w, 0.135], [0.15 * w, 0.17], [0.125 * w, 0.28], [0.088 * w, 0.37], [0.045, 0.41], [0.001, 0.415]].map(([x, y]) => new THREE.Vector2(x, y)), 18);
    add(this.body, [
      part(coat, dark, f.cloth),
      part(new THREE.TorusGeometry(0.128 * w, 0.014, 6, 20).rotateX(Math.PI / 2).translate(0, 0.27, 0), f.second),
      part(new THREE.TorusGeometry(0.052, 0.02, 7, 16).rotateX(Math.PI / 2).translate(0, 0.402, 0), f.second),
      ...[0.3, 0.345].map((y) => part(at(dot(0.011, 6, 5), 0, y, 0.105 * w), '#fff3df')),
    ]);

    const skinDark = new THREE.Color(f.skin).multiplyScalar(0.86);
    const face: THREE.BufferGeometry[] = [
      part(at(dot(0.142, 20, 15).scale(1, 0.96, 0.96), 0, 0.13, 0), skinDark, f.skin),
      part(at(dot(0.02, 8, 6), 0, 0.117, 0.142), new THREE.Color(f.skin).lerp(new THREE.Color('#ff7a6b'), 0.3)),
      ...[-1, 1].flatMap((s) => [
        part(at(dot(0.0195, 9, 7).scale(1, 1.3, 0.6), s * 0.052, 0.142, 0.128), '#2c1b3d'),
        part(at(dot(0.0075, 5, 4), s * 0.052 + 0.008, 0.155, 0.143), '#ffffff', '#ffffff', 0.2),
        part(at(dot(0.026, 8, 6).scale(1, 0.62, 0.4), s * 0.088, 0.1, 0.112), new THREE.Color(f.skin).lerp(new THREE.Color('#ff6b6b'), 0.42)),
        part(at(dot(0.027, 8, 6), s * 0.14, 0.13, 0), f.skin),
      ]),
      ...hairOf(f.hair, f.hat, f.second, data.id),
    ];
    add(this.head, face);
    this.mouth = new THREE.Mesh(part(dot(0.03, 10, 6).scale(1, 0.5, 0.4), '#7a2b3a', '#a8404c'), material);
    this.mouth.position.set(0, 0.075, 0.127);
    this.made.push(this.mouth.geometry);
    this.head.add(this.mouth);
    for (const s of [-1, 1]) {
      const lid = new THREE.Mesh(part(dot(0.031, 9, 7).scale(1, 1.15, 0.6), f.skin), material);
      lid.position.set(s * 0.052, 0.143, 0.131);
      this.made.push(lid.geometry);
      this.lids.push(lid);
      this.head.add(lid);
    }
    this.head.position.y = 0.405;

    for (const s of [-1, 1]) {
      const arm = new THREE.Group();
      add(arm, [part(at(new THREE.CapsuleGeometry(0.032, 0.12, 4, 9), 0, -0.075, 0), dark, f.cloth), part(at(dot(0.034, 9, 7), 0, -0.168, 0), f.skin)]);
      arm.position.set(s * 0.098 * Math.max(0.9, w), 0.365, 0);
      this.arms.push(arm);
      const leg = new THREE.Group();
      add(leg, [part(at(tube(0.036, 0.034, 0.15), 0, -0.07, 0), new THREE.Color(f.second).multiplyScalar(0.7), f.second), part(at(dot(0.044, 9, 7).scale(1, 0.62, 1.4), 0, -0.145, 0.018), '#4a3140', '#6b4a55')]);
      leg.position.set(s * 0.055 * w, 0.165, 0);
      this.legs.push(leg);
    }
    this.load.position.set(0, 0.3, 0.17);
    this.body.add(this.head, ...this.arms, this.load);
    this.root.add(this.body, ...this.legs);
    this.root.scale.setScalar(f.tall * SCALE);
  }

  set(walker: Walker) {
    this.want.set(walker.X, walker.Y, walker.Z).normalize();
    this.doing = DOING[walker.Doing] ?? 'idle';
    this.moves = walker.Moves;
    this.with = walker.With;
    this.mood = walker.Mood;
    this.wet = walker.Wet;
    if (walker.Holds !== this.carries) this.carry(walker.Holds);
    if (!this.hasPlace || this.want.angleTo(this.dir) > 0.5) this.dir.copy(this.want);
    this.hasPlace = true;
  }

  /** Follows the hand of this window at once, and not only when the server says so. */
  hold(dir: THREE.Vector3) {
    this.want.copy(dir);
    this.doing = 'held';
  }

  get heldNow() {
    return this.doing === 'held';
  }

  /** lookAt: the camera, for whoever looks up. other: the place of whoever they are busy with. */
  draw(time: number, dt: number, camera: THREE.Vector3, other: THREE.Vector3 | null, rite: number, fire: THREE.Vector3, solid: Solid[]) {
    const t = time + this.offset;
    const before = this.dir.clone();
    this.goal.copy(this.want);
    if (!this.heldNow) walkAround(this.goal, solid);
    this.dir.lerp(this.goal, Math.min(1, dt * (this.heldNow ? 12 : 5))).normalize();
    const went = before.angleTo(this.dir) * RADIUS;

    // Which way they look
    const goal = new THREE.Vector3();
    if (went > 0.0009) goal.copy(this.dir).sub(before);
    else if (other) goal.copy(other).sub(this.dir.clone().multiplyScalar(other.length()));
    else if (this.doing === 'pray' || this.doing === 'gaze' || this.heldNow || this.isSpeaking) goal.copy(camera).normalize().sub(this.dir);
    else if (this.doing === 'dance' || this.doing === 'eat') goal.copy(fire).sub(this.dir);
    goal.addScaledVector(this.dir, -goal.dot(this.dir));
    if (goal.lengthSq() > 1e-7) this.face.lerp(goal.normalize(), Math.min(1, dt * 7));
    this.face.addScaledVector(this.dir, -this.face.dot(this.dir)).normalize();

    const up = this.dir;
    const basis = new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(up, this.face), up, this.face);
    this.root.quaternion.setFromRotationMatrix(basis);

    const air = this.heldNow ? 1.5 : 0;
    this.high += (air - this.high) * Math.min(1, dt * (this.heldNow ? 9 : 7));
    this.ground.at(this.dir, this.place, this.high);
    this.root.position.copy(this.place);

    this.stride += went * 15;
    const isWalking = this.moves && !this.heldNow;
    const swing = isWalking ? Math.sin(this.stride) * 0.75 : 0;
    const p: Pose = { armL: -swing * 0.8, armR: swing * 0.8, spreadL: 0.12, spreadR: 0.12, legL: swing, legR: -swing, lean: isWalking ? 0.08 : 0, hop: isWalking ? Math.abs(Math.cos(this.stride)) * 0.03 : 0, down: 0, nod: 0, turn: 0, roll: 0 };
    if (!isWalking) this.act(p, t, rite);
    if (this.isSpeaking) p.nod -= 0.06 + 0.07 * Math.sin(t * 9);
    if (this.carries) p.armL = p.armR = -1.25;

    const soft = Math.min(1, dt * 13);
    const ease = (from: number, to: number) => from + (to - from) * soft;
    const [l, r] = this.arms;
    l.rotation.set(ease(l.rotation.x, p.armL), 0, ease(l.rotation.z, -p.spreadL));
    r.rotation.set(ease(r.rotation.x, p.armR), 0, ease(r.rotation.z, p.spreadR));
    this.legs[0].rotation.x = ease(this.legs[0].rotation.x, p.legL);
    this.legs[1].rotation.x = ease(this.legs[1].rotation.x, p.legR);
    this.body.rotation.x = ease(this.body.rotation.x, p.lean);
    this.body.rotation.z = ease(this.body.rotation.z, p.roll);
    this.body.rotation.y = ease(this.body.rotation.y, p.turn);
    this.body.position.y = ease(this.body.position.y, p.hop - p.down);
    this.legs.forEach((leg) => (leg.position.y = 0.165 + p.hop - p.down * 0.7));
    this.head.rotation.x = ease(this.head.rotation.x, p.nod);
    const isAsleep = this.doing === 'sleep' && !this.moves && !this.isSpoken;
    const blink = isAsleep || Math.sin(t * 0.9) > 0.988 || Math.sin(t * 2.3) > 0.996;
    this.lids.forEach((lid) => (lid.visible = blink));
    this.mouth.scale.set(1, this.isSpeaking ? 0.6 + 1.7 * Math.abs(Math.sin(t * 11) * Math.sin(t * 6.3)) : this.mood > 0.25 ? 0.7 : 0.4, 1);

    // Whoever sleeps is in the house
    this.visible = !isAsleep;
    this.root.visible = this.visible;
  }

  close() {
    this.made.forEach((g) => g.dispose());
  }

  private act(p: Pose, t: number, rite: number) {
    switch (this.doing) {
      case 'pray': {
        const wave = Math.sin(t * 6);
        p.nod = -0.62;
        p.lean = -0.1;
        if (this.isSpeaking) [p.armL, p.armR, p.spreadL, p.spreadR] = [-2.7, -2.7, 0.35 + 0.18 * wave, 0.35 - 0.18 * wave];
        else [p.armR, p.spreadR, p.hop] = [-2.95, 0.25 + 0.42 * wave, 0.02 * Math.max(0, wave)];
        break;
      }
      case 'gaze':
      case 'guard':
        p.nod = this.doing === 'gaze' ? -0.6 : 0;
        p.turn = Math.sin(t * 0.5) * 0.35;
        break;
      case 'rest':
      case 'shelter':
        [p.down, p.legL, p.legR, p.lean] = [0.1, -1.45, -1.45, -0.06 + 0.02 * Math.sin(t)];
        break;
      case 'eat':
        [p.down, p.legL, p.legR, p.armR] = [0.1, -1.45, -1.45, -1.5 - 0.5 * Math.max(0, Math.sin(t * 4))];
        break;
      case 'pick':
      case 'plant':
      case 'stack':
        [p.lean, p.armL, p.armR, p.down] = [0.62, -1.2 + 0.4 * Math.sin(t * 5), -1.2 - 0.4 * Math.sin(t * 5), 0.03];
        break;
      case 'farm':
      case 'chop':
      case 'build': {
        const hit = Math.max(0, Math.sin(t * 5.2));
        [p.lean, p.armL, p.armR] = [0.35 - 0.3 * hit, -0.6 - 2 * hit, -0.6 - 2 * hit];
        break;
      }
      case 'fish':
        [p.armL, p.armR, p.lean] = [-1.35, -1.35 + 0.08 * Math.sin(t * 2), -0.05];
        break;
      case 'chat':
      case 'tell':
      case 'give':
        p.armR = this.isSpeaking || Math.sin(t * 0.7) > 0.3 ? -0.9 - 0.45 * Math.sin(t * 5) : 0;
        p.nod = 0.09 * Math.sin(t * 3.1);
        break;
      case 'play':
        [p.hop, p.armL, p.armR, p.turn] = [0.16 * Math.abs(Math.sin(t * 5.5)), -2.6, -2.6, Math.sin(t * 1.3) * 1.4];
        break;
      case 'sing':
        [p.armL, p.armR, p.nod, p.roll] = [-0.9 + 0.2 * Math.sin(t * 2), -0.9 - 0.2 * Math.sin(t * 2), -0.3, 0.12 * Math.sin(t * 2)];
        break;
      case 'dance':
        this.celebrate(p, t, rite);
        break;
      case 'held':
        [p.armL, p.armR, p.spreadL, p.spreadR, p.legL, p.legR, p.nod] = [-2.4, -2.4, 0.7 + 0.5 * Math.sin(t * 13), 0.7 - 0.5 * Math.sin(t * 13), 0.7 * Math.sin(t * 10), -0.7 * Math.sin(t * 10), -0.3];
        break;
      case 'tumble':
        [p.down, p.legL, p.legR, p.armR, p.roll] = [0.11, -1.5, -1.3, -2.2, 0.16 * Math.sin(t * 9)];
        break;
      default:
        p.nod = 0.05 * Math.sin(t * 0.8);
        p.turn = 0.25 * Math.sin(t * 0.37);
    }
  }

  /** The order is that of Rite in Rules/World.cs. */
  private celebrate(p: Pose, t: number, rite: number) {
    const beat = Math.sin((t - this.offset) * 6.4);
    const hop = Math.abs(beat);
    switch (rite) {
      case 1:
        [p.armL, p.armR, p.nod, p.hop, p.spreadL, p.spreadR] = [-2.95, -2.95, -0.55, 0.05 * hop, 0.2 + 0.2 * beat, 0.2 + 0.2 * beat];
        break;
      case 2:
        [p.legR, p.hop, p.armL, p.armR, p.roll] = [-1.3, 0.17 * hop, -1.6, -1.6, 0.08 * beat];
        break;
      case 3:
        [p.down, p.legL, p.legR, p.nod] = [0.1, -1.45, -1.45, -0.6];
        break;
      case 4:
        [p.armL, p.armR, p.nod, p.roll] = [-0.8, -0.8, -0.35, 0.16 * beat];
        break;
      case 5:
        [p.legL, p.legR, p.armL, p.armR, p.hop, p.turn] = [0.6 * beat, -0.6 * beat, -1.5, -1.5, 0.05 * hop, 1.5];
        break;
      default:
        [p.hop, p.armL, p.armR, p.roll, p.turn] = [0.13 * hop, -2.3 + 0.7 * beat, -2.3 - 0.7 * beat, 0.16 * beat, 0.5 * Math.sin((t - this.offset) * 3.2)];
    }
  }

  private carry(what: number) {
    this.carries = what;
    this.load.children.forEach((c) => (c as THREE.Mesh).geometry.dispose());
    this.load.clear();
    const r = randomFrom(what + this.data.id);
    const parts = {
      none: [],
      basket: [part(new THREE.CylinderGeometry(0.1, 0.075, 0.09, 12), '#8f6238', '#dba968'), ...[0, 1, 2, 3].map((i) => part(at(dot(0.042, 8, 6), Math.cos(i * 1.6) * 0.045, 0.055, Math.sin(i * 1.6) * 0.045), i % 2 ? '#e8503f' : '#ffb63d', i % 2 ? '#ff8a6b' : '#ffe08a'))],
      wood: [0, 1, 2].map((i) => part(new THREE.CylinderGeometry(0.03, 0.03, 0.3, 7).rotateZ(Math.PI / 2).translate(0, i === 2 ? 0.05 : 0, i === 1 ? 0.06 : i === 2 ? 0.03 : 0), '#7b563f', '#c49a70')),
      fish: [part(dot(0.09, 10, 7).scale(1.6, 0.8, 0.5), '#ffe9c9', '#ff8f5a')],
      stone: [part(lump(0.09, 1, 0.12, r), '#8b7a90', '#d1c2c6')],
      seedling: [part(new THREE.CylinderGeometry(0.05, 0.04, 0.07, 9), '#b8674a'), part(at(new THREE.ConeGeometry(0.06, 0.16, 6), 0, 0.11, 0), '#5a9a48', '#a8d65e')],
    }[CARRY[what] ?? 'none'];
    if (!parts.length) return;
    const mesh = new THREE.Mesh(merge(parts), this.material);
    mesh.castShadow = true;
    this.load.add(mesh);
  }
}

interface Pose {
  armL: number;
  armR: number;
  spreadL: number;
  spreadR: number;
  legL: number;
  legR: number;
  lean: number;
  hop: number;
  down: number;
  nod: number;
  turn: number;
  roll: number;
}

const tube = (top: number, bottom: number, high: number) => new THREE.CylinderGeometry(top, bottom, high, 9);

function hairOf(hair: string, hat: string, second: string, id: number): THREE.BufferGeometry[] {
  const light = new THREE.Color(hair).lerp(new THREE.Color('#ffffff'), 0.16);
  const cap = () => part(new THREE.SphereGeometry(0.153, 20, 10, 0, Math.PI * 2, 0, Math.PI * 0.52).rotateX(-0.38).translate(0, 0.137, -0.008), hair, light);
  const back = () => part(at(dot(0.12, 14, 10).scale(1.08, 1.15, 0.7), 0, 0.085, -0.075), hair, light);
  switch (hat) {
    case 'straw':
      return [cap(), part(at(new THREE.CylinderGeometry(0.235, 0.25, 0.02, 24), 0, 0.212, -0.01), '#d99f45', '#f7d27c'), part(at(new THREE.SphereGeometry(0.125, 18, 8, 0, 6.283, 0, 1.6), 0, 0.21, -0.01), '#e0aa50', '#ffe09a'), part(new THREE.TorusGeometry(0.124, 0.015, 6, 20).rotateX(1.57).translate(0, 0.228, -0.01), '#d9534a')];
    case 'cap':
      return [cap(), part(new THREE.SphereGeometry(0.16, 18, 9, 0, 6.283, 0, 1.45).rotateX(-0.22).translate(0, 0.15, -0.006), second, new THREE.Color(second).lerp(new THREE.Color('#ffffff'), 0.2)), part(at(new THREE.CylinderGeometry(0.1, 0.1, 0.018, 16).scale(1, 1, 1.1), 0, 0.182, 0.115), second)];
    case 'scarf':
      return [cap(), part(new THREE.SphereGeometry(0.162, 18, 10, 0, 6.283, 0, 1.62).rotateX(-0.5).translate(0, 0.135, -0.01), second, new THREE.Color(second).lerp(new THREE.Color('#ffffff'), 0.25)), part(at(dot(0.045, 8, 6), 0, 0.07, -0.155), second)];
    case 'hood':
      return [back(), part(new THREE.SphereGeometry(0.172, 20, 12, 0, 6.283, 0, 1.85).rotateX(-0.72).translate(0, 0.13, -0.014), second, new THREE.Color(second).lerp(new THREE.Color('#ffffff'), 0.2)), part(at(new THREE.ConeGeometry(0.06, 0.13, 10).rotateX(-1.1), 0, 0.27, -0.12), second)];
    case 'bun':
      return [cap(), back(), part(at(dot(0.066, 12, 9), 0, 0.292, -0.05), hair, light)];
    case 'flower':
      return [cap(), back(), part(at(dot(0.09, 12, 9).scale(0.7, 1.5, 0.7), -0.1, 0.0, -0.05), hair, light), part(at(dot(0.09, 12, 9).scale(0.7, 1.5, 0.7), 0.1, 0.0, -0.05), hair, light), ...[0, 1, 2, 3, 4].map((i) => part(at(dot(0.026, 7, 5), 0.115 + Math.cos(i * 1.256) * 0.03, 0.225 + Math.sin(i * 1.256) * 0.03, 0.06), '#fff6ea')), part(at(dot(0.02, 7, 5), 0.118, 0.225, 0.078), '#ffc23d')];
    default: {
      const r = randomFrom(id);
      return [cap(), back(), ...Array.from({ length: 9 }, (_, i) => part(new THREE.ConeGeometry(0.042, 0.11, 6).rotateX(-0.5 + r() * 0.7).rotateZ((r() - 0.5) * 1.2).translate((r() - 0.5) * 0.17, 0.262 + r() * 0.02, -0.05 + (i / 9) * 0.12), hair, light))];
    }
  }
}

/** The twelve. */
export class People {
  readonly group = new THREE.Group();
  readonly all = new Map<number, Figure>();

  constructor(people: PersonData[], material: THREE.Material, ground: Ground) {
    for (const data of people) {
      const figure = new Figure(data, material, ground);
      this.all.set(data.id, figure);
      this.group.add(figure.root);
    }
  }

  set(walkers: Walker[]) {
    for (const w of walkers) this.all.get(w.Id)?.set(w);
  }

  draw(time: number, dt: number, camera: THREE.Vector3, rite: number, fire: THREE.Vector3, solid: Solid[]) {
    for (const f of this.all.values()) f.draw(time, dt, camera, f.with ? (this.all.get(f.with)?.place ?? null) : null, rite, fire, solid);
  }

  /** Just over somebody's head. */
  top(id: number, out: THREE.Vector3): THREE.Vector3 | null {
    const f = this.all.get(id);
    return f ? out.copy(f.place).addScaledVector(f.dir, 0.8 * f.data.figure.tall * SCALE) : null;
  }

  close() {
    this.all.forEach((f) => f.close());
  }
}
