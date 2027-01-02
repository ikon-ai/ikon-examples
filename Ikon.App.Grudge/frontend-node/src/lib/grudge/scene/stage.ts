import * as THREE from 'three';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import * as K from '../kit';
import type { Scene } from '../fight';
import type { Look, Person } from '../look';
import { FLUNG, LEAP, PUFFS } from '../rules/move';
import { BEATEN, POSES, type Attack, type FighterState, type Happening } from '../snapshot';
import { Dust } from './dust';
import { Duke } from './duke';
import { People } from './people';
import { Picture } from './picture';
import { Room } from './room';
import { Things } from './things';
import { Warnings } from './warnings';

/** What a machine can draw well: full on a computer, light on a phone. */
export interface Quality {
  pixels: number;
  shadow: number;
  samples: number;
  dust: number;
}

export const QUALITY: Record<'full' | 'light', Quality> = {
  full: { pixels: 1.5, shadow: 2048, samples: 4, dust: 1100 },
  light: { pixels: 1.25, shadow: 1024, samples: 2, dust: 450 },
};

/** Which way the camera looks at it all. */
export type Shot = 'fight' | 'replay' | 'card';

const CREAM = new THREE.Color('#FFF6E4');
const POWDER = new THREE.Color('#FBD0BC');
const STAR = new THREE.Color(4, 3, 1);
const MOTE = new THREE.Color(1, 0.95, 0.8);
const TEAR = new THREE.Color('#BFEFFF');

/** The arena with everybody in it, drawn. */
export class Stage {
  readonly camera = new THREE.PerspectiveCamera(55, 1, 0.3, 420);
  /** The way the camera looks, for whoever steers. */
  yaw = Math.PI + 0.55;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly sun = new THREE.DirectionalLight('#FFF0D2', 3.1);
  private readonly picture: Picture;
  private readonly room = new Room();
  private readonly duke = new Duke();
  private readonly people = new People();
  private readonly warnings = new Warnings();
  private readonly dust: Dust;
  private readonly things: Things;
  private readonly eye = new THREE.Vector3();
  private readonly aim = new THREE.Vector3(0, 6, 0);
  /** Which way he faces, for a camera that follows it slowly. */
  private front = 0;
  private isPlaced = false;
  private shake = 0;
  private kick = 0;
  private time = 0;
  private drawn: (() => void) | null = null;
  private scale = 1;
  private frames: number[] = [];
  private wasUsual = 0;
  private isSettled = false;
  private struck = new Set<string>();
  private wasMode = new Map<number, number>();

  constructor(readonly canvas: HTMLCanvasElement, private readonly quality: Quality, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    // The picture makes its own film colours at the very end
    this.renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
    this.renderer.toneMapping = THREE.NoToneMapping;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.picture = new Picture(this.renderer, quality.samples);
    this.dust = new Dust(quality.dust);
    this.things = new Things(this.dust, this.duke);

    const bake = new THREE.PMREMGenerator(this.renderer);
    this.scene.environment = bake.fromScene(new RoomEnvironment(), 0.04).texture;
    this.scene.environmentIntensity = 0.42;
    bake.dispose();
    this.scene.background = new THREE.Color('#BFE8DC');
    this.sun.position.set(34, 52, 30);
    this.sun.castShadow = true;
    this.sun.shadow.mapSize.setScalar(quality.shadow);
    this.sun.shadow.radius = 2.2;
    this.sun.shadow.bias = -0.0005;
    this.sun.shadow.normalBias = 0.06;
    Object.assign(this.sun.shadow.camera, { left: -29, right: 29, top: 29, bottom: -29, near: 10, far: 130 });
    const fill = new THREE.HemisphereLight('#D6F6FF', '#E79A8B', 0.85);
    // Light from behind, so that he stands out from the wall
    const back = new THREE.DirectionalLight('#FFB6E0', 1.1);
    back.position.set(-30, 26, -34);
    this.scene.add(this.sun, this.sun.target, fill, back, this.room.group, this.duke.group, this.people.group, this.warnings.mesh, this.things.group, this.dust.mesh);
  }

  dress(look: Look) {
    this.duke.dress(look);
    this.things.wash();
  }

  call(people: Person[]) {
    this.people.call(people);
  }

  resize(width: number, height: number) {
    if (width === 0 || height === 0) return;
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, this.quality.pixels) * this.scale);
    this.renderer.setSize(width, height, false);
    const size = this.renderer.getDrawingBufferSize(new THREE.Vector2());
    this.picture.resize(size.x, size.y);
    this.camera.aspect = width / height;
    // On a tall screen he has to fit in from side to side
    this.camera.fov = this.camera.aspect < 0.8 ? 70 : 60;
    this.camera.updateProjectionMatrix();
  }

  /** Looks from somewhere else at once, without flying there. */
  cut() {
    this.isPlaced = false;
  }

  /** me: this page's seat, or -1. isTalking: he says something. */
  draw(scene: Scene, me: number, dt: number, shot: Shot, isTalking: boolean) {
    this.time += dt;
    const { time } = this;
    const mine = scene.fighters.find((f) => f.seat === me);
    const boss = { x: scene.bossX, z: scene.bossZ };
    const watched = mine ?? nearest(scene.fighters, boss);
    this.room.show(dt, scene.now.pillars, time, this.eye, boss);
    this.duke.show(scene, dt, time, isTalking, watched ?? null);
    this.people.show(scene.fighters, boss, me, dt, time, scene.now.boss.mode === BEATEN);
    this.warnings.show(scene.now.attacks, scene.step, scene.now.pillars, time);
    this.things.show(scene, dt, time);
    this.strike(scene, mine);
    this.air(scene, dt);
    this.dust.move(dt);
    this.film(boss, scene.facing, mine, dt, shot);

    this.renderer.setRenderTarget(this.picture.full);
    this.renderer.clear();
    this.renderer.render(this.scene, this.camera);
    this.picture.finish(time);
    this.drawn?.();
    this.drawn = null;
    this.watchSpeed(dt);
  }

  /** Something has happened: cream flies, and the camera feels it. */
  tell(h: Happening, scene: Scene, me: number) {
    const f = scene.fighters.find((one) => one.seat === h.seat);
    const isMine = h.seat === me;
    const { bossX: bx, bossZ: bz, facing } = scene;
    if (h.kind === 'splat' || h.kind === 'yank') {
      const [x, z] = f ? [f.x - bx, f.z - bz] : [0, 1];
      this.duke.hit(x, z, h.kind === 'yank' ? 13 : h.power > 24 ? 8 : 4.5);
      const [sin, cos] = [Math.sin(facing), Math.cos(facing)];
      if (h.kind === 'splat') this.things.splat(x * cos - z * sin, x * sin + z * cos, h.seat);
      const far = Math.max(1, Math.hypot(x, z));
      const place = new THREE.Vector3(bx + (x / far) * 2.4, 11 + Math.random() * 2, bz + (z / far) * 2.4);
      this.burst(place, h.kind === 'yank' ? 26 : 13, 7, h.kind === 'yank' ? STAR : CREAM, h.kind === 'yank' ? 0.12 : 0.3);
      if (h.kind === 'yank' && isMine) this.bump(0.35);
    } else if (h.kind === 'flung' && f) {
      this.burst(new THREE.Vector3(f.x, f.y + 1, f.z), 22, 8, POWDER, 0.42);
      this.burst(new THREE.Vector3(f.x, f.y + 1.4, f.z), 12, 9, STAR, 0.1);
      if (isMine) this.bump(1);
    } else if (h.kind === 'close' && f) {
      this.burst(new THREE.Vector3(f.x, f.y + 1, f.z), 10, 5, STAR, 0.09);
      if (isMine) this.kick = 1;
    } else if (h.kind === 'helped') {
      const other = scene.fighters.find((one) => one.seat === h.other);
      if (other) this.burst(new THREE.Vector3(other.x, 1.6, other.z), 16, 4, STAR, 0.1);
    } else if (h.kind === 'won') {
      this.burst(new THREE.Vector3(bx, 11, bz), 90, 15, CREAM, 0.6);
      this.bump(0.9);
    }
  }

  /** The picture as it is now, for a card. */
  async photo(title: string, below: string): Promise<Blob | null> {
    // The canvas can only be read right after it was drawn
    await new Promise<void>((done) => (this.drawn = done));
    const from = this.canvas;
    const sheet = document.createElement('canvas');
    [sheet.width, sheet.height] = [1280, 960];
    const c = sheet.getContext('2d')!;
    const part = Math.max(1280 / from.width, 960 / from.height);
    c.drawImage(from, (1280 - from.width * part) / 2, (960 - from.height * part) / 2, from.width * part, from.height * part);
    c.textAlign = 'center';
    c.lineJoin = 'round';
    c.strokeStyle = '#2B1B4D';
    c.fillStyle = '#FFF9F0';
    for (const [text, y, size] of [[title, 122, 92], [below, 900, 44]] as const) {
      c.font = `800 ${size}px "Bricolage Grotesque", sans-serif`;
      c.lineWidth = size / 4;
      c.strokeText(text, 640, y, 1200);
      c.fillText(text, 640, y, 1200);
    }
    return new Promise((done) => sheet.toBlob(done, 'image/jpeg', 0.92));
  }

  close() {
    for (const part of [this.things, this.room, this.duke, this.people, this.warnings, this.dust, this.picture]) part.close();
    this.scene.environment?.dispose();
    this.sun.dispose();
    this.renderer.dispose();
  }

  private bump(power: number) {
    if (!this.isCalm) this.shake = Math.min(1.2, this.shake + power);
  }

  private burst(from: THREE.Vector3, count: number, speed: number, color: THREE.Color, size: number) {
    const share = Math.ceil(count * (this.quality.dust / QUALITY.full.dust));
    for (let i = 0; i < share; i++) {
      const way = new THREE.Vector3(Math.random() - 0.5, Math.random() * 0.7 - 0.1, Math.random() - 0.5).normalize().multiplyScalar(speed * (0.4 + Math.random() * 0.8));
      const isSpark = color === STAR;
      this.dust.add({ x: from.x, y: from.y, z: from.z, vx: way.x, vy: way.y + 2, vz: way.z, life: 0.45 + Math.random() * 0.5, size: size * (0.5 + Math.random()), grow: isSpark ? 0.4 : 1.6, streak: isSpark ? 0.06 : 0, color, alpha: isSpark ? 1 : 0.95, fall: isSpark ? 9 : 14, drag: 1.4 });
    }
  }

  /** What a strike does to the floor and to the camera, once for each. */
  private strike(scene: Scene, mine: FighterState | undefined) {
    const { attacks } = scene.now;
    const once = (key: string, isNow: boolean, make: () => void) => {
      if (!isNow || this.struck.has(key)) return;
      this.struck.add(key);
      if (this.struck.size > 60) this.struck.delete(this.struck.values().next().value!);
      make();
    };
    const land = (x: number, z: number, wide: number, power: number) => {
      const far = mine ? Math.hypot(mine.x - x, mine.z - z) : 12;
      this.bump(power * Math.max(0.15, 1 - far / 26));
      for (let i = 0; i < 22; i++) {
        const w = (i / 22) * 6.3;
        this.dust.add({ x: x + Math.sin(w) * wide * 0.8, y: 0.3, z: z + Math.cos(w) * wide * 0.8, vx: Math.sin(w) * 7, vy: 2.4 + Math.random() * 2, vz: Math.cos(w) * 7, life: 0.65, size: 0.6, grow: 3, streak: 0, color: POWDER, alpha: 0.7, fall: 4, drag: 3 });
      }
    };
    const is = (a: Attack, after: number) => {
      const t = scene.step - K.strikesAt(a) - after;
      return t >= 0 && t < 12;
    };
    for (const a of attacks) {
      if (a.kind === K.SLAP) {
        once(`${a.id}`, is(a, 0), () => land(a.x, a.z, 2.6, 0.55));
        if (a.side !== 0) once(`${a.id} again`, is(a, K.secondSlap(a)), () => land(a.x2, a.z2, 2.4, 0.5));
      } else if (a.kind === K.STOMP) once(`${a.id}`, is(a, 0), () => land(a.fromX, a.fromZ, 5, 0.9));
      else if (a.kind === K.FLOP) once(`${a.id}`, is(a, 0), () => land(a.x, a.z, 5.4, 1.1));
      else if (a.kind === K.CURLERS) {
        for (let i = 0; i < K.CURLER_COUNT; i++) {
          const [x, z] = K.curlerSpot(a.id, i);
          once(`${a.id} ${i}`, is(a, i * K.CURLER_EVERY), () => land(a.x + x, a.z + z, 1.1, 0.12));
        }
      }
    }
  }

  /** Motes in the sun, dust at the feet, sweat and tears. */
  private air(scene: Scene, dt: number) {
    const { boss } = scene.now;
    const often = (rate: number) => Math.random() < rate * dt;
    if (often(14)) this.dust.add({ x: (Math.random() - 0.5) * 44, y: 2 + Math.random() * 16, z: (Math.random() - 0.5) * 44, vx: 0.4, vy: -0.15, vz: 0.2, life: 5, size: 0.055, grow: 1, streak: 0, color: MOTE, alpha: 0.8, fall: 0, drag: 0 });
    for (const f of scene.fighters) {
      const speed = Math.hypot(f.vx, f.vz);
      if (f.y < 0.2 && speed > 5 && often(speed > 10 ? 46 : 11)) this.dust.add({ x: f.x, y: 0.2, z: f.z, vx: -f.vx * 0.15, vy: 0.9, vz: -f.vz * 0.15, life: 0.5, size: 0.24, grow: 2.6, streak: 0, color: POWDER, alpha: 0.5, fall: 0, drag: 2 });
      if (f.mode === FLUNG && f.y > 0.4 && often(40)) this.dust.add({ x: f.x, y: f.y + 0.9, z: f.z, vx: 0, vy: 0, vz: 0, life: 0.4, size: 0.34, grow: 1.6, streak: 0, color: POWDER, alpha: 0.6, fall: 0, drag: 0 });
      const was = this.wasMode.get(f.seat);
      if (f.mode === 2 && was !== 2 && was !== LEAP) this.room.bounce(PUFFS.findIndex((p) => Math.hypot(p.x - f.x, p.z - f.z) < p.r + 1.5));
      this.wasMode.set(f.seat, f.mode);
    }
    if (boss.mode === POSES && often(22)) {
      const w = Math.random() * 6.3;
      this.dust.add({ x: scene.bossX + Math.sin(w) * 3, y: 9.5, z: scene.bossZ + Math.cos(w) * 3, vx: Math.sin(w) * 3, vy: 5, vz: Math.cos(w) * 3, life: 0.8, size: 0.17, grow: 0.9, streak: 0, color: TEAR, alpha: 1, fall: 14, drag: 0 });
    }
    if (boss.mode === BEATEN) {
      const [sin, cos] = [Math.sin(scene.facing), Math.cos(scene.facing)];
      for (const s of [-1, 1]) for (let i = 0; i < 2; i++) this.dust.add({ x: scene.bossX + cos * s * 1.6 + sin * 3.2, y: 7.4, z: scene.bossZ - sin * s * 1.6 + cos * 3.2, vx: cos * s * (5 + Math.random() * 2) + sin * 3, vy: 6 + Math.random() * 2, vz: -sin * s * (5 + Math.random() * 2) + cos * 3, life: 1.1, size: 0.16, grow: 0.8, streak: 0, color: TEAR, alpha: 1, fall: 15, drag: 0 });
    }
  }

  private film(boss: { x: number; z: number }, facing: number, mine: FighterState | undefined, dt: number, shot: Shot) {
    const isTall = this.camera.aspect < 0.8;
    const eye = new THREE.Vector3();
    const aim = new THREE.Vector3();
    let quick: number;
    if (shot === 'fight' && mine) {
      const [dx, dz] = [mine.x - boss.x, mine.z - boss.z];
      const far = Math.hypot(dx, dz);
      const isUp = mine.mode === LEAP;
      const [ox, oz] = isUp ? [mine.dx, mine.dz] : far > 0.5 ? [dx / far, dz / far] : [Math.sin(this.yaw + Math.PI), Math.cos(this.yaw + Math.PI)];
      const back = (isTall ? 14 : 12.5) + Math.max(0, 15 - far) * 0.55 + (isUp ? 6 : 0);
      eye.set(mine.x + ox * back, (isTall ? 9 : 7.8) + Math.max(0, far - 11, Math.hypot(mine.x, mine.z) - 9) * 0.55 + mine.y * 0.35 + (isUp ? 4 : 0), mine.z + oz * back);
      aim.set(boss.x + dx * 0.3, 4.9, boss.z + dz * 0.3);
      if (isUp) aim.y = 11;
      quick = 9;
    } else if (shot === 'fight') {
      eye.set(Math.sin(0.55 + Math.sin(this.time * 0.1) * 0.5) * 30, 10, Math.cos(0.55 + Math.sin(this.time * 0.1) * 0.5) * 30);
      aim.set(0, 7, 0);
      quick = 2;
    } else {
      // Close, low and slow, as in a film
      const turn = Math.atan2(Math.sin(facing - this.front), Math.cos(facing - this.front));
      this.front = this.isPlaced ? this.front + turn * Math.min(1, dt * 1.6) : facing;
      const a = this.front + (shot === 'replay' ? 0.55 : this.isCalm ? 0 : Math.sin(this.time * 0.2) * 0.35);
      const back = (shot === 'card' ? 21 : 23) * (isTall ? 1.35 : 1);
      eye.set(boss.x + Math.sin(a) * back, shot === 'card' ? 8 : 5, boss.z + Math.cos(a) * back);
      aim.set(boss.x, 7.4, boss.z);
      quick = 5;
    }
    const part = this.isPlaced ? 1 - Math.exp(-quick * dt) : 1;
    this.isPlaced = true;
    this.eye.lerp(eye, part);
    this.aim.lerp(aim, part);
    this.camera.position.copy(this.eye);
    this.camera.lookAt(this.aim);
    this.yaw = Math.atan2(this.aim.x - this.eye.x, this.aim.z - this.eye.z);
    this.shake = Math.max(0, this.shake - dt * 2.6);
    this.kick = Math.max(0, this.kick - dt * 3);
    const wide = this.shake * this.shake;
    if (wide > 0) {
      this.camera.position.y += Math.sin(this.time * 71) * 0.45 * wide;
      this.camera.rotateZ(Math.sin(this.time * 53) * 0.022 * wide);
      this.camera.rotateX(Math.sin(this.time * 67) * 0.016 * wide);
    }
    const zoom = 1 + (this.isCalm ? 0 : Math.sin(this.kick * Math.PI) * 0.05);
    if (this.camera.zoom !== zoom) {
      this.camera.zoom = zoom;
      this.camera.updateProjectionMatrix();
    }
  }

  /** Draws fewer pixels on a machine that can't keep up. Where that changes nothing, the screen itself is slow, and all pixels come back. */
  private watchSpeed(dt: number) {
    if (this.isSettled || document.hidden) return;
    this.frames.push(dt);
    if (this.frames.length < 90) return;
    const usual = this.frames.sort((a, b) => a - b)[45];
    this.frames = [];
    if (this.wasUsual > 0 && usual > this.wasUsual * 0.92) {
      this.scale = Math.min(1, this.scale / 0.8);
      this.isSettled = true;
    } else if (usual > 1 / 45 && this.scale > 0.55) {
      this.scale *= 0.8;
      this.wasUsual = usual;
    } else {
      this.wasUsual = 0;
      return;
    }
    this.resize(this.canvas.clientWidth, this.canvas.clientHeight);
  }
}

const nearest = (fighters: FighterState[], boss: { x: number; z: number }) => fighters.filter((f) => !f.isAway).sort((a, b) => Math.hypot(a.x - boss.x, a.z - boss.z) - Math.hypot(b.x - boss.x, b.z - boss.z))[0];

