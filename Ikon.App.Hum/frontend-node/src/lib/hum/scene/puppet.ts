import * as THREE from 'three';
import { PLAYERS } from '../players';
import { ball, felt, furry, mesh, pipe, rod, shiny, turned } from './felt';
import { makeInstrument, type Instrument } from './instruments';

interface Figure {
  /** Outline of the body from the floor up, as [radius, height]. */
  outline: [number, number][];
  eyesAt: [height: number, out: number, apart: number];
  eye: number;
  mouthAt: [height: number, out: number];
  shouldersAt: [height: number, out: number];
  extra: (dark: string) => THREE.Object3D[];
}

const FIGURES: Figure[] = [
  {
    // Round as a tomato, with a leaf on top
    outline: [[0, 0.1], [0.44, 0.14], [0.66, 0.6], [0.6, 1.12], [0.34, 1.5], [0, 1.58]],
    eyesAt: [1.2, 0.5, 0.17],
    eye: 0.145,
    mouthAt: [0.98, 0.6],
    shouldersAt: [0.88, 0.56],
    extra: () => [0, 1, 2, 3, 4].map((i) => {
      const leaf = mesh(new THREE.ConeGeometry(0.075, 0.34, 8), felt('#2E8F62'), Math.cos(i * 1.257) * 0.13, 1.6, Math.sin(i * 1.257) * 0.13);
      leaf.rotation.set(Math.sin(i * 1.257) * 1.15, 0, -Math.cos(i * 1.257) * 1.15);
      return leaf;
    }),
  },
  {
    // Tall as a pole, with a woollen hat
    outline: [[0, 0.06], [0.34, 0.1], [0.44, 0.6], [0.35, 1.3], [0.37, 1.9], [0.27, 2.2], [0, 2.28]],
    eyesAt: [1.9, 0.3, 0.13],
    eye: 0.115,
    mouthAt: [1.66, 0.36],
    shouldersAt: [1.28, 0.36],
    extra: () => [mesh(turned([[0.385, 2.02], [0.4, 2.1], [0.36, 2.32], [0.2, 2.52], [0, 2.56]]), felt('#FF8A3D')), mesh(ball(0.1), felt('#FFF3DA'), 0, 2.62, 0), torus(0.37, 0.055, '#FFF3DA', 2.07)],
  },
  {
    // Wide and soft, with two round ears
    outline: [[0, 0.06], [0.5, 0.1], [0.68, 0.45], [0.56, 0.95], [0.5, 1.25], [0.34, 1.56], [0, 1.62]],
    eyesAt: [1.28, 0.42, 0.16],
    eye: 0.125,
    mouthAt: [1.05, 0.52],
    shouldersAt: [0.86, 0.54],
    extra: (dark) => [-1, 1].flatMap((s) => [mesh(ball(0.17), felt('#FFB321'), s * 0.4, 1.52, -0.02), mesh(ball(0.11), felt(dark), s * 0.41, 1.52, 0.09)]),
  },
  {
    // A pear with a proud comb
    outline: [[0, 0.06], [0.42, 0.1], [0.52, 0.5], [0.4, 0.98], [0.38, 1.4], [0.26, 1.72], [0, 1.8]],
    eyesAt: [1.44, 0.32, 0.14],
    eye: 0.125,
    mouthAt: [1.2, 0.38],
    shouldersAt: [0.98, 0.42],
    extra: () => [-2, -1, 0, 1, 2].map((i) => mesh(ball(0.13 - Math.abs(i) * 0.018), felt('#7A2FB0'), 0, 1.86 - i * i * 0.035, -0.02 - i * 0.14)),
  },
  {
    // Slim, with three feathers
    outline: [[0, 0.06], [0.36, 0.1], [0.48, 0.5], [0.33, 0.96], [0.36, 1.3], [0.29, 1.58], [0, 1.68]],
    eyesAt: [1.36, 0.31, 0.135],
    eye: 0.125,
    mouthAt: [1.13, 0.35],
    shouldersAt: [0.9, 0.38],
    extra: () => ['#FFD64F', '#FFF3DA', '#E8432D'].map((color, i) => {
      const feather = mesh(turned([[0, 0], [0.05, 0.12], [0.065, 0.28], [0, 0.5]]), felt(color), (i - 1) * 0.08, 1.62, -0.05);
      feather.rotation.set(-0.35, 0, (1 - i) * 0.42);
      return feather;
    }),
  },
];

function torus(r: number, thick: number, color: string, y: number) {
  const ring = mesh(new THREE.TorusGeometry(r, thick, 12, 40), felt(color), 0, y, 0);
  ring.rotation.x = Math.PI / 2;
  return ring;
}

const UP = new THREE.Vector3(0, 1, 0);
const scratch = new THREE.Vector3();
const elbow = new THREE.Vector3();

/** A soft arm from the shoulder to wherever the hand has to be. */
class Arm {
  readonly group = new THREE.Group();
  readonly hand: THREE.Mesh;
  readonly at = new THREE.Vector3();
  private readonly upper: THREE.Mesh;
  private readonly lower: THREE.Mesh;
  private readonly joint: THREE.Mesh;

  constructor(private readonly shoulder: THREE.Vector3, color: string, private readonly side: number) {
    const cloth = felt(color);
    this.upper = mesh(rod(0.075, 1), cloth);
    this.lower = mesh(rod(0.07, 1), cloth);
    this.joint = mesh(ball(0.075), cloth);
    this.hand = mesh(ball(0.115), felt('#FFF3DA'));
    this.at.copy(shoulder);
    this.group.add(this.upper, this.lower, this.joint, this.hand);
  }

  reach(target: THREE.Vector3, dt: number, quick = 22) {
    this.at.lerp(target, 1 - Math.exp(-dt * quick));
    elbow.addVectors(this.shoulder, this.at).multiplyScalar(0.5);
    const slack = Math.max(0.05, 0.42 - this.shoulder.distanceTo(this.at) * 0.35);
    elbow.x += this.side * slack * 0.8;
    elbow.y -= slack;
    this.joint.position.copy(elbow);
    this.hand.position.copy(this.at);
    stretch(this.upper, this.shoulder, elbow);
    stretch(this.lower, elbow, this.at);
  }
}

function stretch(part: THREE.Mesh, a: THREE.Vector3, b: THREE.Vector3) {
  scratch.subVectors(b, a);
  const long = Math.max(0.001, scratch.length());
  part.position.addVectors(a, b).multiplyScalar(0.5);
  part.quaternion.setFromUnitVectors(UP, scratch.divideScalar(long));
  part.scale.set(1, long, 1);
}

/** What the whole band does now. */
export interface Mind {
  /** Beats since the music began, or a slow breath when there is none. */
  beat: number;
  isPlaying: boolean;
  /** Somebody hums, and everybody listens. */
  isListening: boolean;
  /** Loudness of the hum, 0 to 1. */
  hum: number;
  isCalm: boolean;
}

/** One player of the band: a fur puppet that plays its instrument. */
export class Puppet {
  readonly group = new THREE.Group();
  isOut = false;
  isLead = false;
  private readonly body = new THREE.Group();
  private readonly fur: THREE.InstancedMesh;
  private readonly arms: [Arm, Arm];
  private readonly eyes: { ball: THREE.Object3D; pupil: THREE.Object3D; lid: THREE.Object3D }[] = [];
  private readonly mouth: THREE.Mesh;
  private readonly figure: Figure;
  private readonly tools: THREE.Object3D[] = [];
  private readonly sticks: THREE.Object3D[] = [];
  private readonly targets: [THREE.Vector3, THREE.Vector3] = [new THREE.Vector3(), new THREE.Vector3()];
  private instrument: Instrument;
  private sound = '';
  private squash = 0;
  private speed = 0;
  private strike = [0, 0];
  private spot: (THREE.Vector3 | null)[] = [null, null];
  private shaken = new Map<THREE.Object3D, number>();
  private next = 0;
  private held = 0;
  private lean = 0;
  private sleep = 0;
  private blink = 1 + Math.random() * 3;
  private hop = 0;
  private hopSpeed = 0;
  private yaw = 0;

  constructor(readonly player: number, layers: number) {
    const { color, dark } = PLAYERS[player];
    this.figure = FIGURES[player];
    const { outline, eyesAt, eye, mouthAt, shouldersAt } = this.figure;
    this.fur = furry(turned(outline), color, dark, layers, 0.11);
    this.body.add(this.fur, ...this.figure.extra(dark));

    const skin = felt(new THREE.Color(color).lerp(new THREE.Color(dark), 0.3).getStyle());
    for (const side of [-1, 1]) {
      const white = mesh(ball(eye), shiny('#FFFDF6', 0.2), side * eyesAt[2], eyesAt[0], eyesAt[1] + 0.07);
      const pupil = group0(mesh(ball(eye * 0.56), shiny('#17131F', 0.08), 0, 0, eye * 0.62));
      pupil.scale.z = 0.9;
      const lid = mesh(new THREE.SphereGeometry(eye * 1.1, 24, 12, 0, Math.PI * 2, 0, Math.PI / 2), skin);
      white.add(pupil, lid);
      this.eyes.push({ ball: white, pupil, lid });
      this.body.add(white);
    }
    this.mouth = mesh(pipe([[-0.1, 0.03, 0], [-0.05, -0.025, 0.02], [0.05, -0.025, 0.02], [0.1, 0.03, 0]], 0.022), felt(dark), 0, mouthAt[0], mouthAt[1] + 0.08);
    this.body.add(this.mouth);

    const [high, out] = shouldersAt;
    this.arms = [new Arm(new THREE.Vector3(-out, high, 0.12), color, -1), new Arm(new THREE.Vector3(out, high, 0.12), color, 1)];
    const feet = [-1, 1].map((s) => {
      const foot = mesh(ball(0.17), felt(dark), s * 0.24, 0.09, 0.26);
      foot.scale.set(0.9, 0.6, 1.35);
      return foot;
    });
    this.group.add(this.body, ...this.arms.map((a) => a.group), ...feet);
    this.instrument = makeInstrument(player === 0 ? 'kit' : 'guitar');
  }

  /** The highest point, where names and notes float. */
  get top() {
    return this.figure.outline[this.figure.outline.length - 1][1] + 0.35;
  }

  hold(sound: string) {
    if (sound === this.sound) return;
    this.sound = sound;
    this.tools.forEach((t) => t.removeFromParent());
    this.sticks.forEach((t) => t.removeFromParent());
    this.tools.length = 0;
    this.sticks.length = 0;
    this.instrument = makeInstrument(sound);
    const { group, isAtMouth, way } = this.instrument;
    if (isAtMouth) group.position.set(0, this.figure.mouthAt[0], this.figure.mouthAt[1] + 0.1);
    (isAtMouth ? this.body : this.group).add(group);
    this.tools.push(group);
    this.mouth.visible = !isAtMouth;
    if (way === 'drums' || way === 'mallets') {
      for (const arm of this.arms) {
        const stick = new THREE.Group();
        const wood = mesh(rod(0.016, 0.44), shiny('#E8C48A'), 0, 0, 0.2);
        wood.rotation.x = Math.PI / 2;
        stick.add(wood, mesh(ball(way === 'mallets' ? 0.05 : 0.026), way === 'mallets' ? felt('#E8432D') : shiny('#E8C48A'), 0, 0, 0.42));
        arm.hand.add(stick);
        this.sticks.push(stick);
      }
    }
    this.jump(0.5);
  }

  /** Lifts the hand a moment before the sound. */
  prepare(pitch: number) {
    if (this.instrument.way !== 'drums') return;
    const place = this.instrument.spots?.[pitch];
    if (!place || pitch === 0) return;
    const side = place.x < 0.1 ? (this.strike[0] > 0.55 ? 1 : 0) : 1;
    this.spot[side] = place;
    this.strike[side] = Math.max(this.strike[side], 0.5);
  }

  /** The sound itself. */
  hit(pitch: number, loud: number, seconds: number) {
    this.speed -= 1.5 * loud * (this.player === 0 ? 0.7 : 1);
    const { way } = this.instrument;
    if (way === 'drums') {
      const thing = this.instrument.shaking?.[pitch];
      if (thing) this.shaken.set(thing, loud);
      const side = this.spot[1] && this.spot[1] === this.instrument.spots?.[pitch] ? 1 : 0;
      this.strike[side] = 1;
      return;
    }
    const side = way === 'keys' || way === 'mallets' ? (pitch > 66 ? 1 : 0) : (this.next ^= 1);
    this.strike[side] = 1;
    this.held = Math.max(this.held, seconds);
    // The place on the keys or on the neck
    this.spot[side] = scratch.set(((pitch - 66) / 30) * 0.7, 0, 0).clone();
  }

  jump(high: number) {
    this.hopSpeed = Math.max(this.hopSpeed, 2.6 * high);
  }

  update(dt: number, mind: Mind, time: number, lookAt: THREE.Vector3) {
    const isAwake = !this.isOut || mind.isListening;
    this.sleep += ((isAwake ? 0 : 1) - this.sleep) * (1 - Math.exp(-dt * 4));
    const awake = 1 - this.sleep;
    const swing = mind.isCalm ? 0.35 : 1;

    // A spring: every note presses the body, and it bounces back
    this.speed += (-this.squash * 190 - this.speed * 13) * dt;
    this.squash = THREE.MathUtils.clamp(this.squash + this.speed * dt, -0.16, 0.16);
    this.hopSpeed -= 11 * dt;
    this.hop = Math.max(0, this.hop + this.hopSpeed * dt);
    if (this.hop === 0) {
      if (this.hopSpeed < -1.4) this.speed -= 1.2;
      this.hopSpeed = Math.max(0, this.hopSpeed);
    }
    this.held = Math.max(0, this.held - dt);

    const beat = mind.beat;
    const bob = mind.isPlaying ? Math.abs(Math.sin(beat * Math.PI)) * 0.045 * swing * awake : 0;
    const breath = Math.sin(time * 1.7 + this.player * 1.3) * 0.012;
    const tall = 1 + this.squash * swing + bob + breath - this.sleep * 0.13;
    this.body.scale.set(1 / Math.sqrt(tall), tall, 1 / Math.sqrt(tall));
    this.group.position.y = this.hop * (mind.isCalm ? 0.2 : 1);

    const isBlowing = this.instrument.way === 'blow' && this.held > 0;
    const wantLean = mind.isListening ? 0.13 + mind.hum * 0.05 : isBlowing ? -0.13 : 0;
    this.lean += (wantLean - this.lean) * (1 - Math.exp(-dt * 7));
    const rock = mind.isPlaying ? Math.sin(beat * Math.PI * 0.5 + this.player * 0.9) * 0.05 * swing * awake : 0;
    this.body.rotation.set(this.lean + this.sleep * 0.1, 0, rock + this.sleep * (this.player % 2 ? 0.1 : -0.1));
    const wantYaw = mind.isListening ? 0 : this.isLead ? 0 : -this.group.position.x * 0.055;
    this.yaw += (wantYaw - this.yaw) * (1 - Math.exp(-dt * 5));
    this.group.rotation.y = this.yaw;
    (this.fur.userData.sway as THREE.Vector3).set(-rock * 5, this.speed * -0.25, 0);

    this.body.updateMatrix();
    this.look(dt, mind, time, lookAt, awake);
    this.play(dt, mind, awake, beat);
  }

  private look(dt: number, mind: Mind, time: number, lookAt: THREE.Vector3, awake: number) {
    this.blink -= dt;
    if (this.blink < -0.13) this.blink = 1.6 + Math.random() * 3.6;
    const wide = mind.isListening ? 1.14 : 1;
    const shut = Math.max(this.blink < 0 ? Math.sin((-this.blink / 0.13) * Math.PI) : 0, this.sleep);
    for (const { ball: eye, pupil, lid } of this.eyes) {
      eye.scale.setScalar(eye.scale.x + (wide - eye.scale.x) * (1 - Math.exp(-dt * 9)));
      eye.getWorldPosition(scratch);
      const drift = Math.sin(time * 0.6 + this.player * 2) * 0.12 * awake;
      const dx = lookAt.x - scratch.x;
      const dy = lookAt.y - scratch.y;
      const dz = Math.max(1, lookAt.z - scratch.z);
      pupil.rotation.set(THREE.MathUtils.clamp(-dy / dz, -0.5, 0.5), THREE.MathUtils.clamp(dx / dz, -0.6, 0.6) + drift, 0);
      // Half a ball of felt that turns over the eye
      lid.rotation.x = -0.95 + shut * 2.1;
    }
  }

  private play(dt: number, mind: Mind, awake: number, beat: number) {
    const { way, hands, isAtMouth, group } = this.instrument;
    this.arms.forEach((arm, side) => {
      this.strike[side] = Math.max(0, this.strike[side] - dt * (way === 'strum' ? 5 : 7));
      const strike = this.strike[side];
      const target = this.targets[side].copy(hands[side]);
      const place = this.spot[side];
      if (isAtMouth) {
        // The hands are given from the mouthpiece
        target.y += strike * 0.02;
        target.add(group.position).applyMatrix4(this.body.matrix);
      } else if (way === 'drums') {
        if (place && strike > 0) target.copy(place).add(scratch.set(side ? 0.06 : -0.06, 0.12 + 0.26 * Math.sin(Math.min(1, strike * 1.6) * Math.PI) * (strike < 0.92 ? 1 : 0), -0.36));
        else target.y += mind.isPlaying ? Math.abs(Math.sin(beat * Math.PI)) * 0.05 : 0;
      } else if (way === 'keys' || way === 'mallets') {
        if (place) target.x = THREE.MathUtils.clamp(place.x, side ? 0.02 : -0.62, side ? 0.62 : -0.02);
        target.y += (way === 'mallets' ? 0.2 : 0.12) * (strike > 0 ? Math.sin(strike * Math.PI) : 0.25);
      } else if (side === 1) {
        // The hand that plucks goes down across the strings and comes back
        target.x += Math.sin(strike * Math.PI) * 0.07;
        target.y -= Math.sin(strike * Math.PI * 2) * 0.13;
      } else if (place) {
        // The other one finds the note on the neck
        const along = THREE.MathUtils.clamp(place.x, -0.35, 0.35);
        target.x += way === 'strum' ? -along * 0.5 : 0;
        target.y += way === 'strum' ? -along * 0.24 : -along * 0.7;
      }
      if (this.sleep > 0.01) target.lerp(scratch.set((side ? 1 : -1) * (this.figure.shouldersAt[1] + 0.12), 0.42, 0.3), this.sleep * (isAtMouth ? 0 : 0.9));
      arm.reach(target, dt, awake > 0.5 ? 26 : 8);
      const stick = this.sticks[side];
      if (stick) stick.rotation.set(0.35 - Math.sin(Math.min(1, strike) * Math.PI) * 0.7, side ? -0.25 : 0.25, 0);
    });
    for (const [thing, loud] of this.shaken) {
      const left = loud - dt * 3.2;
      thing.userData.rest ??= thing.rotation.x;
      thing.rotation.x = (thing.userData.rest as number) + (left > 0 ? Math.sin(left * 34) * left * 0.09 : 0);
      if (left <= 0) this.shaken.delete(thing);
      else this.shaken.set(thing, left);
    }
  }
}

function group0(...parts: THREE.Object3D[]) {
  const g = new THREE.Group();
  g.add(...parts);
  return g;
}
