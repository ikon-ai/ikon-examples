import * as THREE from 'three';
import { Kit } from './kit';
import { FURS, INK, SCARVES } from './look';

const ball = (r: number, w = 1, h = 1, d = 1) => new THREE.SphereGeometry(r, 18, 14).scale(w, h, d);
const PINK = '#f0a9a0';

/** What a hare is doing when it isn't running. */
export type Mood = 'wait' | 'read' | 'look' | 'cheer' | 'sit' | 'no';

const ease = (from: number, to: number, rate: number) => from + (to - from) * Math.min(1, rate);

/** A runner: a hare on two long feet, with a scarf and a satchel. */
export class Hare {
  readonly group = new THREE.Group();
  mood: Mood = 'wait';
  private readonly body = new THREE.Group();
  private readonly head = new THREE.Group();
  private readonly ears: THREE.Group[] = [];
  private readonly tips: THREE.Mesh[] = [];
  private readonly legs: THREE.Group[] = [];
  private readonly arms: THREE.Group[] = [];
  private readonly tail: THREE.Mesh[] = [];
  private readonly slip: THREE.Mesh;
  private readonly glass: THREE.Mesh;
  private stride = 0;
  private lean = 0;
  private crouch = 0;
  private flop = 0;
  private flopSpeed = 0;
  private heading = 0;

  constructor(private readonly number: number, private readonly onStep: () => void) {
    const fur = FURS[number % FURS.length];
    const scarf = SCARVES[number % SCARVES.length];
    const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.85 });
    const mesh = (kit: Kit) => {
      const m = new THREE.Mesh(kit.build(), material);
      m.castShadow = true;
      return m;
    };

    const torso = new Kit().add(ball(0.36, 1, 1.22, 0.95), fur, 0, 0.78, 0).add(ball(0.27, 0.95, 1.2, 0.6), '#fffaf0', 0, 0.76, 0.17).add(ball(0.15), '#fffaf0', 0, 0.55, -0.36);
    torso.add(new THREE.TorusGeometry(0.21, 0.085, 10, 22), scarf, 0, 1.13, 0.02, [Math.PI / 2 - 0.1, 0, 0]);
    // The satchel and its strap
    torso.box(scarf, 0.15, 0.32, 0.4, 0.4, 0.5, -0.02).box('#fffaf0', 0.17, 0.05, 0.42, 0.4, 0.68, -0.02);
    torso.add(new THREE.TorusGeometry(0.405, 0.022, 6, 30).scale(1, 1.16, 1), scarf, 0, 0.82, 0, [0.12, 0, -0.72]);
    this.body.add(mesh(torso));

    const face = new Kit().add(ball(0.33, 1, 0.95, 0.98), fur).add(ball(0.17, 1.25, 0.8, 0.8), '#fffaf0', 0, -0.1, 0.24).add(ball(0.05, 1.2, 0.8, 0.8), '#e07a72', 0, -0.02, 0.385);
    for (const side of [-1, 1]) {
      face.add(ball(0.058, 0.9, 1.3, 0.6), INK, side * 0.145, 0.07, 0.285).add(ball(0.018), '#ffffff', side * 0.13, 0.11, 0.325);
      face.add(ball(0.065, 1, 0.6, 0.4), PINK, side * 0.235, -0.055, 0.235);
    }
    face.box('#ffffff', 0.09, 0.09, 0.03, 0, -0.235, 0.345);
    this.head.add(mesh(face));
    this.head.position.set(0, 1.42, 0.05);
    for (const side of [-1, 1]) {
      const ear = new THREE.Group();
      ear.position.set(side * 0.13, 0.24, -0.04);
      const low = mesh(new Kit().add(new THREE.CapsuleGeometry(0.09, 0.3, 6, 12).scale(1, 1, 0.55), fur, 0, 0.17, 0).add(new THREE.CapsuleGeometry(0.045, 0.24, 6, 10).scale(1, 1, 0.4), PINK, 0, 0.18, 0.032));
      const tip = mesh(new Kit().add(new THREE.CapsuleGeometry(0.086, 0.26, 6, 12).scale(1, 1, 0.55), fur, 0, 0.13, 0).add(new THREE.CapsuleGeometry(0.042, 0.2, 6, 10).scale(1, 1, 0.4), PINK, 0, 0.1, 0.03).add(ball(0.066, 1, 1, 0.6), '#5a4740', 0, 0.3, 0));
      tip.position.y = 0.32;
      ear.add(low, tip);
      this.ears.push(ear);
      this.tips.push(tip);
      this.head.add(ear);
    }
    this.body.add(this.head);

    for (const side of [-1, 1]) {
      const arm = new THREE.Group();
      arm.position.set(side * 0.31, 1.0, 0.05);
      arm.add(mesh(new Kit().add(new THREE.CapsuleGeometry(0.075, 0.24, 6, 10), fur, 0, -0.17, 0).add(ball(0.09), '#fffaf0', 0, -0.35, 0)));
      this.arms.push(arm);
      this.body.add(arm);

      const leg = new THREE.Group();
      leg.position.set(side * 0.17, 0.46, 0);
      leg.add(mesh(new Kit().add(new THREE.CapsuleGeometry(0.1, 0.2, 6, 10), fur, 0, -0.17, 0).add(ball(0.14, 0.85, 0.55, 2.1), '#fffaf0', 0, -0.38, 0.13)));
      this.legs.push(leg);
      this.group.add(leg);
    }

    for (let i = 0; i < 4; i++) {
      const link = mesh(new Kit().box(i === 3 ? '#fffaf0' : scarf, 0.17 - i * 0.008, 0.05, 0.2));
      this.tail.push(link);
      this.group.add(link);
    }

    this.slip = mesh(new Kit().box('#ffffff', 0.4, 0.5, 0.02).box('#b9c6c4', 0.28, 0.035, 0.03, 0, 0.36).box('#b9c6c4', 0.28, 0.035, 0.03, 0, 0.26).box('#b9c6c4', 0.18, 0.035, 0.03, -0.05, 0.16));
    this.slip.position.set(0.26, -0.52, 0.12);
    this.slip.rotation.set(-0.6, 0.25, 0);
    this.arms[0].add(this.slip);
    this.glass = mesh(new Kit().add(new THREE.CylinderGeometry(0.06, 0.05, 0.3, 12), INK, 0, 0, 0.1, [Math.PI / 2, 0, 0]).add(new THREE.CylinderGeometry(0.09, 0.07, 0.24, 12), '#f2a71b', 0, 0, 0.34, [Math.PI / 2, 0, 0]));
    this.glass.position.set(0.14, 0.07, 0.3);
    this.head.add(this.glass);
    this.group.add(this.body);
  }

  get at() {
    return this.group.position;
  }

  /** Moves everything that hangs and swings. Speed is in metres a second, 0 when it stands. */
  move(heading: number, speed: number, dt: number, time: number, isStill: boolean) {
    const { body, head, legs, arms } = this;
    const go = Math.min(1, speed / 3);
    const t = time + this.number * 1.7;
    const before = Math.floor(this.stride);
    this.stride += dt * Math.min(7.5, 1.4 + speed * 0.62) * (speed > 0.1 ? 1 : 0);
    if (speed > 0.1 && Math.floor(this.stride) !== before) this.onStep();

    const turn = Math.atan2(Math.sin(heading - this.heading), Math.cos(heading - this.heading));
    this.heading += turn * Math.min(1, dt * 11);
    this.group.rotation.y = this.heading;

    const swing = Math.sin(this.stride * Math.PI) * go;
    const hop = Math.abs(Math.sin(this.stride * Math.PI)) * go;
    const sits = this.mood === 'sit' && go < 0.1 ? 1 : 0;
    const cheers = this.mood === 'cheer' && go < 0.1 && !isStill ? 1 : 0;
    const jump = cheers * Math.abs(Math.sin(t * 5.2)) * 0.6;
    this.crouch = ease(this.crouch, sits, dt * 8);
    this.lean = ease(this.lean, go * 0.42, dt * 9);

    const breath = isStill ? 0 : Math.sin(t * 2.4) * 0.012 * (1 - go);
    body.position.y = hop * 0.24 + jump + breath - this.crouch * 0.3;
    body.rotation.x = this.lean;
    body.scale.set(1 - breath, 1 + breath + (hop - 0.4) * 0.06 * go, 1 - breath);
    this.legs.forEach((leg, i) => {
      const side = i ? 1 : -1;
      leg.position.y = 0.46 + hop * 0.2 + jump - this.crouch * 0.28;
      leg.rotation.x = side * swing * 1.15 - this.crouch * 1.35;
    });
    // A foot that taps when there is nothing to do
    if (this.mood === 'wait' && go < 0.1 && !isStill) legs[1].rotation.x = -Math.max(0, Math.sin(t * 7)) * 0.22 * (Math.sin(t * 0.8) > 0.2 ? 1 : 0);

    const reads = this.mood === 'read' && go < 0.1;
    const looks = this.mood === 'look' && go < 0.1;
    this.slip.visible = reads;
    this.glass.visible = looks;
    arms[0].rotation.set(reads ? -1.05 : swing * 1.25 - cheers * 2.7, 0, reads ? 0.35 : -0.18 - cheers * 0.3);
    arms[1].rotation.set(reads ? -0.95 : looks ? -2.1 : -swing * 1.25 - cheers * 2.7, 0, reads ? -0.4 : looks ? -0.55 : 0.18 + cheers * 0.3);
    legs.forEach((leg) => (leg.rotation.z = 0));

    const no = this.mood === 'no' && !isStill ? Math.sin(t * 11) * 0.42 : 0;
    head.rotation.set(-this.lean * 0.85 + (reads ? 0.32 + Math.sin(t * 3) * 0.03 : 0), no + (looks ? Math.sin(t * 1.6) * 0.75 : reads ? Math.sin(t * 4.4) * 0.16 : Math.sin(t * 0.7) * 0.16 * (1 - go)), 0);

    // The ears follow every movement a little late
    const pull = go * 1.05 + hop * 0.35 - jump * 0.9 + (looks ? -0.25 : 0) + this.crouch * 0.5;
    this.flopSpeed += ((pull - this.flop) * 95 - this.flopSpeed * 9) * Math.min(dt, 0.03);
    this.flop += this.flopSpeed * Math.min(dt, 0.03);
    this.ears.forEach((ear, i) => {
      const side = i ? 1 : -1;
      ear.rotation.set(-this.flop * 0.75 + (isStill ? 0 : Math.sin(t * 1.3 + i * 2) * 0.05), looks ? Math.sin(t * 2.3 + i) * 0.5 : 0, -side * (0.13 + go * 0.05));
      this.tips[i].rotation.x = -this.flop * 0.8 + (this.number + i) % 3 * 0.12;
      if (this.number % 2 === 1 && i === 1 && !looks) this.tips[i].rotation.x += 1.1 * (1 - go);
    });

    this.wave(speed, dt, isStill ? 0 : t);
  }

  /** The end of the scarf follows, link after link. */
  private wave(speed: number, dt: number, t: number) {
    let [px, py, pz] = [-0.08, 1.12 + this.body.position.y, -0.2 + this.lean * 0.3];
    const drop = Math.max(0.05, 0.95 - speed * 0.17);
    this.tail.forEach((link, i) => {
      const wave = Math.sin(t * (4 + speed) - i * 1.1) * 0.04 * (i + 1) * Math.min(1, 0.15 + speed / 3);
      const to = new THREE.Vector3(px + wave, py - 0.16 * drop + wave * 0.5, pz - 0.17 * (1.1 - drop) - 0.03);
      link.position.lerp(to, Math.min(1, dt * 22));
      link.rotation.x = Math.atan2(py - link.position.y, link.position.z - pz + 0.0001) + Math.PI;
      ({ x: px, y: py, z: pz } = link.position);
    });
  }
}
