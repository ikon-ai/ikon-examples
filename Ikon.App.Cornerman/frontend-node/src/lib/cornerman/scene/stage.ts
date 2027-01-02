import * as THREE from 'three';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/examples/jsm/postprocessing/UnrealBloomPass.js';
import { type CornerInfo, type CueName, MOVES, type Moment } from '../state';
import { Arena, POSTS } from './arena';
import { Bits, makeHalo } from './bits';
import { Figure, makePie } from './figure';
import { REST, type Stance, stanceOf } from './poses';

export interface Quality {
  pixels: number;
  shadow: number;
  samples: number;
  isLight: boolean;
}

/** What a machine can draw well. */
export const QUALITY: Record<'full' | 'light', Quality> = {
  full: { pixels: 1.5, shadow: 2048, samples: 4, isLight: false },
  light: { pixels: 1.35, shadow: 1024, samples: 2, isLight: true },
};

interface Pie {
  mesh: THREE.Group;
  from: THREE.Vector3;
  to: THREE.Vector3;
  /** 0 when it leaves the hand, 1 at the face, and more when it has missed. Below 0 there is none. */
  t: number;
  took: number;
  hasHit: boolean;
}

interface Body {
  figure: Figure;
  halo: THREE.Group;
  pie: Pie;
  x: number;
  z: number;
  facing: number;
  /** Seconds that the mouth still moves. */
  talks: number;
  /** Seconds that the creature still looks at its coach. */
  listens: number;
}

const [v1, v2, v3] = Array.from({ length: 3 }, () => new THREE.Vector3());

/** The picture: the hall, the two fighters and the camera that looks at them, which is called the eye here. */
export class Stage {
  /** Frames a second, as an average. */
  rate = 60;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly composer: EffectComposer;
  private readonly bloom: UnrealBloomPass;
  private readonly scene = new THREE.Scene();
  private readonly eye = new THREE.PerspectiveCamera(36, 1, 0.1, 120);
  private readonly arena: Arena;
  private readonly bits: Bits;
  private readonly bodies: (Body | null)[] = [null, null];
  private readonly look = new THREE.Vector3(0, 1.1, 0);
  private readonly seat = new THREE.Vector3(-4, 4, 9);
  private side = 0;
  private turn = 0;
  private shake = 0;
  private punch = 0;
  private wasPhase = '';
  private time = 0;
  private scale = 1;
  private slowFor = 0;
  /** Parts of the picture that are covered at the top and at the bottom. */
  private covered = { top: 0, bottom: 0 };

  constructor(readonly canvas: HTMLCanvasElement, private readonly quality: Quality, private readonly isCalm: boolean) {
    const renderer = (this.renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' }));
    renderer.toneMapping = THREE.NeutralToneMapping;
    renderer.toneMappingExposure = 1;
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFShadowMap;
    const room = new THREE.PMREMGenerator(renderer);
    this.scene.environment = room.fromScene(new RoomEnvironment(), 0.04).texture;
    this.scene.environmentIntensity = 0.24;
    room.dispose();
    this.scene.fog = new THREE.Fog('#4A1030', 11, 34);
    this.arena = new Arena(quality.isLight, isCalm);
    this.bits = new Bits(isCalm);
    this.scene.add(this.arena.group, this.bits.group);
    this.light();
    const target = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType, samples: quality.samples });
    this.composer = new EffectComposer(renderer, target);
    this.composer.addPass(new RenderPass(this.scene, this.eye));
    this.bloom = new UnrealBloomPass(new THREE.Vector2(4, 4), 0.28, 0.5, 1.25);
    this.composer.addPass(this.bloom);
    this.composer.addPass(new OutputPass());
  }

  /** side: the corner whose coach looks. */
  set(corners: CornerInfo[], side: number) {
    this.side = side;
    corners.forEach((corner, who) => {
      let body = this.bodies[who];
      if (body?.figure.kind !== corner.kind) {
        if (body) {
          this.scene.remove(body.halo, body.pie.mesh);
          body.figure.dispose();
        }
        const figure = new Figure(corner.kind, who);
        const pie: Pie = { mesh: makePie(), from: new THREE.Vector3(), to: new THREE.Vector3(), t: -1, took: 0.4, hasHit: false };
        pie.mesh.visible = false;
        body = this.bodies[who] = { figure, halo: makeHalo(), pie, x: who ? 1.75 : -1.75, z: who ? -0.5 : 0.5, facing: 0, talks: 0, listens: 0 };
        this.scene.add(figure.group, body.halo, pie.mesh);
      }
      body.figure.wear(corner.plasters, corner.medals);
    });
  }

  resize(width: number, height: number, covered = this.covered) {
    this.covered = covered;
    if (!width || !height) return;
    const pixels = Math.min(window.devicePixelRatio, this.quality.pixels) * this.scale;
    this.renderer.setPixelRatio(pixels);
    this.renderer.setSize(width, height, false);
    this.composer.setPixelRatio(pixels);
    this.composer.setSize(width, height);
    this.eye.aspect = width / height;
    this.eye.fov = width < height ? 47 : 34;
    // The middle of the picture is the middle of what the buttons leave free
    this.eye.setViewOffset(width, height, 0, ((covered.bottom - covered.top) / 2) * height, width, height);
    this.eye.updateProjectionMatrix();
  }

  hears(who: number) {
    const body = this.bodies[who];
    if (body) body.listens = 0.7;
  }

  talks(who: number, seconds: number) {
    const body = this.bodies[who];
    if (!body) return;
    body.talks = seconds;
    body.listens = Math.max(body.listens, Math.min(1.3, seconds));
  }

  /** Something has happened in the ring. */
  cue(name: CueName, who: number, power: number) {
    const [me, you] = [this.bodies[who], this.bodies[1 - who]];
    if (!me || !you) return;
    const between = v3.set((me.x + you.x) / 2, 1.15, (me.z + you.z) / 2);
    switch (name) {
      case 'hit':
        you.figure.hit(v1.set(me.x, 1.1, me.z), Math.min(1.3, 0.5 + power));
        me.figure.hit(v1.set(you.x, 1.0, you.z), 0.5);
        this.bits.burst('star', between, 6 + power * 10, 5, 0.17, 1);
        this.bits.burst('puff', between, 5, 2.4, 0.5, 0.6);
        this.jolt(0.35 + power * 0.5);
        break;
      case 'clash':
        for (const [a, b] of [[me, you], [you, me]]) a.figure.hit(v1.set(b.x, 1.1, b.z), 1.2);
        this.bits.burst('star', between, 16, 6, 0.2, 1);
        this.jolt(0.9);
        break;
      case 'blocked':
        me.figure.hit(v1.set(you.x, 1.1, you.z), 0.7);
        this.bits.burst('puff', between, 7, 3, 0.5, 0.6);
        this.jolt(0.3);
        break;
      case 'splat':
        you.pie.hasHit = true;
        me.pie.hasHit = true;
        me.pie.t = -1;
        you.figure.hit(v1.set(me.x, 1.6, me.z), 0.6);
        this.bits.burst('cream', you.figure.headAt(v1), 26, 5, 0.16, 1);
        this.jolt(0.35);
        break;
      case 'ropes':
        this.arena.bump(me.x, me.z, power);
        me.figure.hit(v1.set(me.x * 2, 1, me.z * 2), 0.6);
        break;
      case 'evaded':
        this.bits.burst('puff', v1.set(me.x, 0.15, me.z), 6, 2.6, 0.4, 0.4);
        break;
      case 'behind':
        this.bits.burst('star', v1.set(me.x, 2.4, me.z), 6, 3, 0.15, 1);
        break;
      case 'dizzy':
        this.bits.burst('puff', v1.set(me.x, 0.1, me.z), 14, 4, 0.8, 0.3);
        this.bits.burst('star', v1.set(me.x, 2, me.z), 14, 5, 0.2, 1);
        me.figure.hit(v1.set(me.x, -1, me.z), 1.2);
        this.jolt(1.1);
        break;
      case 'roundEnd':
        this.bits.rain(this.isCalm ? 10 : 70);
        break;
      case 'boutEnd':
        this.bits.rain(this.isCalm ? 20 : 170);
        break;
    }
  }

  hearts(who: number) {
    const body = this.bodies[who];
    if (body) this.bits.burst('heart', v1.set(body.x, body.figure.top, body.z), 5, 1.6, 0.13, 1);
  }

  /** now: the newest moment. then: the one the places are taken from, a little earlier. */
  frame(dt: number, now: Moment, then: Moment, sinceNow: number) {
    this.time += dt;
    const { phase } = now;
    const isCut = phase !== this.wasPhase;
    const isCorner = phase === 'corner';
    if (isCut && (isCorner || this.wasPhase === 'corner')) this.bodies.forEach((b) => b?.figure.jumpTo());
    this.wasPhase = phase;
    this.arena.stools.forEach((stool, who) => {
      stool.visible = isCorner;
      stool.position.set(POSTS[who].x * 0.68, 0, POSTS[who].z * 0.68);
    });

    this.bodies.forEach((body, who) => {
      if (!body) return;
      const f = { ...now.fighters[who], age: now.fighters[who].age + sinceNow * now.pace };
      const place = then.fighters[who];
      const move = MOVES[f.move] ?? 'stand';
      let stance = stanceOf(f, move, phase, this.time, who, this.isCalm);
      if (isCorner) {
        stance = this.resting(f.breath, who);
        [body.x, body.z] = [POSTS[who].x * 0.68, POSTS[who].z * 0.68];
        body.facing = Math.atan2(-body.x, -body.z);
      } else if (phase === 'over') {
        // Both turn to the picture, side by side in the middle, and the winner stands in front
        const [beside, back] = now.winner === who ? [-1.35, 0.3] : [1.45, -0.5];
        const k = 1 - Math.exp(-dt * 3);
        const face = this.home + 0.35;
        body.x += (Math.cos(face) * beside + Math.sin(face) * back - body.x) * k;
        body.z += (-Math.sin(face) * beside + Math.cos(face) * back - body.z) * k;
        body.facing += Math.atan2(Math.sin(face - body.facing), Math.cos(face - body.facing)) * k;
      } else {
        const k = isCut ? 1 : 1 - Math.exp(-dt * 26);
        body.x += (place.x - body.x) * k;
        body.z += (place.z - body.z) * k;
        body.facing += Math.atan2(Math.sin(place.facing - body.facing), Math.cos(place.facing - body.facing)) * k;
      }
      const other = this.bodies[1 - who];
      body.talks -= dt;
      body.listens -= dt;
      if (body.talks > 0) stance.pose.open = 0.2 + Math.abs(Math.sin(this.time * 13)) * 0.6;
      const isHelpless = move === 'fly' || move === 'reel' || move === 'giggle';
      // Over the shoulder to the coach, and otherwise at the other one
      let lookAt = other ? v2.set(other.x, 1.6, other.z).clone() : null;
      if (isCorner && who === this.side) lookAt = this.eye.position.clone();
      else if (body.listens > 0 && !isHelpless) {
        lookAt = who === this.side ? this.eye.position.clone() : POSTS[who].clone().multiplyScalar(1.6).setY(2);
        stance.pose.brow = Math.max(stance.pose.brow, 0.8);
      }
      const isWinner = (phase === 'over' || phase === 'roundOver') && now.winner === who;
      if (isWinner) lookAt = this.eye.position.clone();
      body.figure.update(dt, { x: body.x, y: isCorner ? 0.12 : 0, z: body.z, facing: body.facing }, f, stance, lookAt, this.time + who * 3);

      body.halo.visible = move === 'sit' || (move === 'reel' && f.age < 0.7);
      if (body.halo.visible) {
        body.figure.headAt(v1);
        body.halo.position.set(v1.x, v1.y + 0.55, v1.z);
        body.halo.rotation.set(0.15, this.time * 3.2, 0.1);
      }
      this.throwPie(body, other, move === 'pie' && phase === 'fight' ? f.age - f.windup : -1, f.strike, dt);
    });
    this.arena.update(dt, [now.fighters[0].cheer + (now.winner === 0 ? 0.8 : 0.12), now.fighters[1].cheer + (now.winner === 1 ? 0.8 : 0.12)], this.bodies.flatMap((b) => (b ? [b] : [])), this.eye.position);
    this.moveEye(dt, now, isCut);
    this.bits.update(dt, this.eye);
    this.composer.render(dt);
    this.keepUp(dt);
  }

  /** Where the eye stands when nothing pulls it: at the own corner. */
  private get home() {
    return this.side ? Math.PI - 0.62 : -0.62;
  }

  /** The eye is with one fighter in its corner, and the bars at the top are away. */
  get isInCorner() {
    return this.wasPhase === 'corner';
  }

  /** Where the head of a fighter is on the page, from 0 to 1. */
  above(who: number, to: { x: number; y: number }) {
    const body = this.bodies[who];
    if (!body) return to;
    v1.set(body.x, body.figure.top + Math.max(0, body.figure.pose.lift), body.z).project(this.eye);
    to.x = (v1.x + 1) / 2;
    to.y = (1 - v1.y) / 2;
    return to;
  }

  close() {
    this.composer.dispose();
    this.scene.traverse((o) => {
      if (o instanceof THREE.Mesh || o instanceof THREE.Points) {
        (o.geometry as THREE.BufferGeometry).dispose();
        for (const m of [o.material].flat() as THREE.Material[]) m.dispose();
      }
    });
    this.scene.environment?.dispose();
    this.renderer.dispose();
  }

  private resting(breath: number, who: number): Stance {
    const t = this.time + who;
    const pant = Math.sin(t * (this.bodies[who]!.talks > 0 ? 3 : 5.5));
    return {
      pose: { ...REST, pitch: 0.12 + pant * 0.02, tall: 0.9 + pant * 0.02, swell: pant * 0.045, leftX: 0.12, leftY: -0.55, leftZ: 0.62, rightX: 0.12, rightY: -0.55, rightZ: 0.62, open: 0.3 + pant * 0.12, tongue: 1, smile: breath > 50 ? 0.4 : 0, brow: 0.6, tilt: -0.25, lidTop: 0.18 },
      feet: 'floor', quick: 9, damp: 0.6, fingers: 0, holds: null,
    };
  }

  private throwPie(body: Body, other: Body | null, late: number, strike: number, dt: number) {
    const { pie } = body;
    if (late >= 0 && late < strike && pie.t < 0 && !pie.hasHit && other) {
      body.figure.handAt(1, pie.from);
      other.figure.headAt(pie.to);
      pie.t = 0;
      pie.took = Math.max(0.2, strike);
    }
    if (late < 0) pie.hasHit = false;
    pie.mesh.visible = pie.t >= 0;
    if (pie.t < 0) return;
    pie.t += dt / pie.took;
    if (pie.t > 2.6) {
      pie.t = -1;
      pie.hasHit = true;
      return;
    }
    pie.mesh.position.lerpVectors(pie.from, pie.to, Math.min(pie.t, 1));
    if (pie.t > 1) pie.mesh.position.addScaledVector(v1.subVectors(pie.to, pie.from), pie.t - 1);
    pie.mesh.position.y += Math.sin(Math.min(1, pie.t) * Math.PI) * 0.35 - Math.max(0, pie.t - 1) ** 2 * 1.4;
    pie.mesh.rotation.set(1.35, Math.atan2(pie.to.x - pie.from.x, pie.to.z - pie.from.z), 0, 'YXZ');
  }

  private jolt(power: number) {
    if (this.isCalm) return;
    this.shake = Math.max(this.shake, power);
    this.punch = Math.max(this.punch, power);
  }

  private moveEye(dt: number, now: Moment, isCut: boolean) {
    const [a, b] = this.bodies;
    if (!a || !b) return;
    const isTall = this.eye.aspect < 1;
    const { home } = this;
    const own = this.side ? b : a;
    const gap = Math.hypot(a.x - b.x, a.z - b.z);
    const want = v1;
    const at = v2;
    let quick = 2.6;
    if (now.phase === 'corner') {
      const out = Math.hypot(own.x, own.z);
      const [nx, nz] = [-own.x / out, -own.z / out];
      const far = isTall ? 5.8 : 5.1;
      at.set(own.x, (own.figure.design.long ? 1.8 : 1.45) + (isTall ? 0.35 : 0.12), own.z);
      want.set(own.x + nx * far + nz * 0.7, 2.05, own.z + nz * far - nx * 0.7);
      quick = 5;
    } else if (now.phase === 'over') {
      const turn = this.home + 0.35 + (this.isCalm ? 0 : Math.sin(this.time * 0.25) * 0.3);
      const far = isTall ? 12 : 9.4;
      at.set(0, isTall ? 0.9 : 1.1, 0);
      want.set(Math.sin(turn) * far, 2.6, Math.cos(turn) * far);
    } else {
      // Side on to the two, from the side of the own corner
      const across = Math.atan2(b.x - a.x, b.z - a.z) - Math.PI / 2;
      const off = Math.atan2(Math.sin((across - home) * 2), Math.cos((across - home) * 2)) / 2;
      this.turn += (THREE.MathUtils.clamp(off, -1.35, 1.35) - this.turn) * (1 - Math.exp(-dt * 1.5));
      const angle = home + this.turn + (now.phase === 'entrance' && !this.isCalm ? Math.min(1, now.left / 4) ** 2 * 0.9 : 0);
      const far = (isTall ? 12.6 : 9.6) + Math.max(0, gap - 2.2) * (isTall ? 2.6 : 0.7);
      at.set((a.x + b.x) / 2, 1.15, (a.z + b.z) / 2);
      want.set(at.x * 0.7 + Math.sin(angle) * far, isTall ? 5.2 : 4.1, at.z * 0.7 + Math.cos(angle) * far);
      at.addScaledVector(v3.set(own.x - at.x, 0, own.z - at.z), 0.12);
    }
    const k = isCut && (now.phase === 'corner' || now.phase === 'fight') ? 1 : 1 - Math.exp(-dt * quick);
    this.seat.lerp(want, k);
    this.look.lerp(at, isCut && k === 1 ? 1 : 1 - Math.exp(-dt * quick * 1.6));
    this.shake *= Math.exp(-dt * 7);
    this.punch *= Math.exp(-dt * 5);
    const rattle = this.shake * 0.16;
    this.eye.position.copy(this.seat).lerp(this.look, Math.min(0.14, this.punch * 0.11));
    this.eye.position.x += Math.sin(this.time * 61) * rattle;
    this.eye.position.y += Math.sin(this.time * 73) * rattle;
    this.eye.lookAt(this.look);
  }

  private light() {
    const main = new THREE.SpotLight('#FFF0D8', 175, 34, 0.62, 0.75, 1.75);
    main.position.set(-1.6, 11, 3.2);
    main.castShadow = true;
    main.shadow.mapSize.setScalar(this.quality.shadow);
    main.shadow.camera.near = 5;
    main.shadow.camera.far = 16;
    main.shadow.bias = -0.0004;
    main.shadow.normalBias = 0.03;
    main.shadow.radius = 5;
    const blue = new THREE.SpotLight('#7FA8FF', 110, 30, 0.7, 0.9, 1.7);
    blue.position.set(-9, 6.5, -7);
    const pink = new THREE.SpotLight('#FF8FB4', 110, 30, 0.7, 0.9, 1.7);
    pink.position.set(9, 6.5, 7);
    const crowd = new THREE.PointLight('#FF9FA8', 60, 30, 1.6);
    crowd.position.set(0, 8.5, 0);
    this.scene.add(new THREE.HemisphereLight('#FFD7DE', '#8E3450', 0.55));
    for (const light of [main, blue, pink]) this.scene.add(light, light.target);
    this.scene.add(crowd);
  }

  /** Draws fewer pixels on a computer that can't keep up. */
  private keepUp(dt: number) {
    this.rate += (1 / Math.max(dt, 0.001) - this.rate) * 0.03;
    this.slowFor = this.rate < 45 ? this.slowFor + dt : 0;
    if (this.slowFor > 2 && this.scale > 0.6) {
      this.scale *= 0.85;
      this.slowFor = 0;
      this.resize(this.canvas.clientWidth, this.canvas.clientHeight);
    }
  }
}
