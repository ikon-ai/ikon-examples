import * as THREE from 'three';
import type { Cover, Signature, Spot } from '../card';
import { Book } from './book';
import { Confetti } from './confetti';
import { Envelope } from './envelope';
import { HIGH } from './leaf';
import { LIT } from './paper-material';
import { room, Table } from './table';

/** What the camera looks at: the whole card, one page of the open card, or one signature. */
export type Look = { at: 'card' } | { at: 'page'; isLeft: boolean } | { at: 'signature'; id: string };

/** Pixels of the page that other things cover. */
export interface Covered {
  top: number;
  right: number;
  bottom: number;
  left: number;
}

interface Frame {
  left: number;
  right: number;
  far: number;
  near: number;
  /** Degrees above the table. */
  lift: number;
}

const FOV = 27;

/** The card on its table, and the camera over it. */
export class CardScene {
  readonly book: Book;
  readonly confetti = new Confetti();
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(FOV, 1, 0.1, 60);
  private readonly table: Table;
  private envelope: Envelope | null = null;
  private size = { width: 1, height: 1 };
  private covered: Covered = { top: 0, right: 0, bottom: 0, left: 0 };
  private scale = 1;
  private time = 0;
  private slow = 0;
  private readonly target = new THREE.Vector3();
  private away = 5;
  private lift = 52;
  private isPlaced = false;
  private readonly pointer = new THREE.Vector2();
  look: Look = { at: 'card' };
  /** Something else is on the page, so nothing has to be drawn. */
  isHidden = false;

  constructor(canvas: HTMLCanvasElement, private readonly isLight: boolean, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    this.renderer.toneMapping = THREE.NeutralToneMapping;
    this.renderer.toneMappingExposure = 1;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.table = new Table(isLight);
    this.book = new Book(isLight ? 0.9 : 1.25, Math.min(8, this.renderer.capabilities.getMaxAnisotropy()), isCalm);
    this.scene.background = new THREE.Color('#B9A7EA');
    this.scene.environment = room(this.renderer);
    this.scene.environmentIntensity = 0.42;
    this.scene.add(this.table.group, this.book.group, this.confetti.mesh);
  }

  setCard(cover: Cover, spots: Spot[], signatures: Map<string, Signature>, changed?: string) {
    this.book.setCover(cover);
    this.book.setContent(spots, signatures, changed);
  }

  /** Puts the card into an envelope, or takes the envelope away. */
  wrap(name: string | null) {
    if (name === null) {
      this.envelope?.group.removeFromParent();
      this.envelope?.dispose();
      this.envelope = null;
      this.book.group.visible = true;
      return;
    }
    if (!this.envelope) {
      this.envelope = new Envelope();
      this.scene.add(this.envelope.group);
    }
    this.envelope.setName(name);
  }

  /** @param late Seconds since it was opened, for somebody who comes in the middle. */
  unwrap(late = 0) {
    if (this.envelope && this.envelope.time < 0) this.envelope.time = Math.max(0, late);
  }

  /** Lights up what a line of the song came from. */
  light(slot: number, id: string | null, strength: number, wave: number) {
    const place = id ? this.book.placeOf(id) : null;
    this.book.glows.forEach((glow, i) => {
      const isHere = place !== null && i === place.page + 1;
      glow.lit.value[slot] = isHere ? strength : 0;
      if (isHere) {
        glow.rects.value[slot].copy(place.rect);
        glow.wave.value[slot] = wave;
      }
    });
  }

  /** @param all How strongly everything glows, as in a chorus. @param dim How dark the rest is. */
  mood(all: number, dim: number) {
    this.table.dim(dim);
    for (const glow of this.book.glows) {
      glow.all.value = all;
      glow.dim.value = dim;
      glow.time.value = this.time;
    }
  }

  static get slots() {
    return LIT;
  }

  resize(width: number, height: number, covered: Covered) {
    this.size = { width: Math.max(1, width), height: Math.max(1, height) };
    this.covered = covered;
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, this.isLight ? 2 : 1.75) * this.scale);
    this.renderer.setSize(this.size.width, this.size.height, false);
    this.camera.aspect = this.size.width / this.size.height;
    this.camera.updateProjectionMatrix();
  }

  /** From -1 to 1. The foil shows its light when the eye moves. */
  point(x: number, y: number) {
    this.pointer.set(x, y);
  }

  private get free() {
    const { top, right, bottom, left } = this.covered;
    return { width: Math.max(80, this.size.width - left - right), height: Math.max(80, this.size.height - top - bottom) };
  }

  get isNarrow() {
    return this.free.width < this.free.height * 0.95;
  }

  private wanted(): Frame {
    const half = HIGH / 2;
    if (this.envelope && !this.envelope.isOpen) return { left: -0.62, right: 0.62, far: -half - 0.18, near: half + 0.12, lift: 56 };
    if (this.look.at === 'signature') {
      const place = this.book.placeOf(this.look.id);
      if (place) {
        const [wide, high] = [place.right - place.left, place.near - place.far];
        const room = this.isNarrow ? Math.max(0, 0.62 - wide) / 2 : Math.max(0, 1.12 - wide) / 2;
        const tall = Math.max(0, (this.isNarrow ? 0.5 : 0.62) - high) / 2;
        // Words that stand to the left of the card stay beside it
        const isBeside = this.covered.left > this.covered.right && !this.isNarrow;
        return { left: isBeside ? -1.05 : place.left - room, right: place.right + room, far: place.far - tall, near: place.near + tall, lift: 66 };
      }
    }
    if (this.look.at === 'page' || (this.look.at === 'signature' && this.isNarrow)) {
      const isLeft = this.look.at === 'page' && this.look.isLeft;
      return { left: isLeft ? -1.03 : -0.03, right: isLeft ? 0.03 : 1.03, far: -half - 0.03, near: half + 0.03, lift: 72 };
    }
    if (this.book.target < 0) return { left: -0.56, right: 0.56, far: -half - 0.08, near: half + 0.1, lift: 52 };
    return { left: -1.05, right: 1.05, far: -half - 0.06, near: half + 0.06, lift: 60 };
  }

  /** Moves the camera so that a part of the table fills what is free of the page. */
  private aim(dt: number) {
    const frame = this.wanted();
    const soft = this.isPlaced && !this.isCalm ? 1 - Math.exp(-dt * 2.6) : 1;
    this.isPlaced = true;
    const { width, height } = this.size;
    const free = this.free;
    const lift = THREE.MathUtils.degToRad(frame.lift);
    const tan = Math.tan(THREE.MathUtils.degToRad(FOV / 2));
    const [wide, deep] = [frame.right - frame.left, frame.near - frame.far];
    // What is nearer looks larger, so the near edge decides the width
    const perHeight = (deep * Math.sin(lift)) / (2 * tan * (free.height / height));
    const perWidth = wide / (2 * tan * (free.width / height));
    const away = Math.max(perHeight, perWidth) + (deep / 2) * Math.cos(lift);
    this.away += (away - this.away) * soft;
    this.lift += (frame.lift - this.lift) * soft;
    this.target.lerp(new THREE.Vector3((frame.left + frame.right) / 2, 0, (frame.far + frame.near) / 2), soft);
    const sway = this.isCalm ? 0 : 1;
    const a = THREE.MathUtils.degToRad(this.lift + this.pointer.y * -2.2 * sway + Math.sin(this.time * 0.37) * 0.5 * sway);
    const side = (this.pointer.x * 0.055 + Math.sin(this.time * 0.29) * 0.018) * sway;
    this.camera.position.set(this.target.x + Math.sin(side) * Math.cos(a) * this.away, Math.sin(a) * this.away, this.target.z + Math.cos(side) * Math.cos(a) * this.away);
    this.camera.lookAt(this.target);
    const { top, right, bottom, left } = this.covered;
    this.camera.setViewOffset(width, height, (right - left) / 2, (bottom - top) / 2, width, height);
  }

  frame(dt: number) {
    this.time += dt;
    this.table.update(this.isCalm ? 0 : this.time);
    this.book.update(dt);
    let [y, z] = [0, 0];
    if (this.envelope) {
      const card = this.envelope.update(this.isCalm && this.envelope.time >= 0 ? 9 : dt);
      ({ y, z } = card);
      this.book.group.visible = card.isVisible;
    }
    const open = this.book.openness;
    this.book.group.position.y = y;
    this.book.group.position.z = z;
    this.book.group.rotation.y = !this.envelope ? 0.075 * (1 - open) : 0;
    this.table.tidy(open, this.isNarrow, this.covered.right > this.covered.left);
    this.confetti.update(dt, this.time);
    this.aim(dt);
    this.renderer.render(this.scene, this.camera);
    this.watch(dt);
  }

  /** Draws fewer pixels on a machine that can't keep up. */
  private watch(dt: number) {
    this.slow = dt > 0.028 ? this.slow + dt : Math.max(0, this.slow - dt * 2);
    if (this.slow < 1.5 || this.scale < 0.6) return;
    this.slow = -1;
    this.scale *= 0.82;
    this.resize(this.size.width, this.size.height, this.covered);
  }

  close() {
    this.wrap(null);
    this.book.dispose();
    this.renderer.dispose();
  }
}
