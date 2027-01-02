import * as THREE from 'three';
import { PAGE, pagesFor, type Cover, type Signature, type Spot } from '../card';
import { drawCover, drawPage } from '../paint/page';
import { HIGH, Leaf } from './leaf';
import { newGlow, paperMaterial, type Glow } from './paper-material';

const PAGE_THICK = 0.0045;
const COVER_THICK = 0.011;
const TURN_SECONDS = 1.35;
const NEXT_AFTER = 0.26;

/** A printed side of a leaf, drawn on a canvas. */
class Print {
  readonly glow: Glow;
  readonly map: THREE.CanvasTexture;
  readonly metal: THREE.CanvasTexture;
  isStale = true;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly metalCtx: CanvasRenderingContext2D;

  constructor(scale: number, sharp: number, paper: string) {
    const make = (k: number) => {
      const canvas = document.createElement('canvas');
      canvas.width = PAGE.width * k;
      canvas.height = PAGE.height * k;
      const ctx = canvas.getContext('2d')!;
      ctx.scale(k, k);
      return ctx;
    };
    this.ctx = make(scale);
    this.metalCtx = make(scale / 2);
    this.map = new THREE.CanvasTexture(this.ctx.canvas);
    this.map.colorSpace = THREE.SRGBColorSpace;
    this.metal = new THREE.CanvasTexture(this.metalCtx.canvas);
    this.map.anisotropy = sharp;
    this.glow = newGlow(paper);
  }

  draw(paint: (ctx: CanvasRenderingContext2D, metal: CanvasRenderingContext2D) => void) {
    paint(this.ctx, this.metalCtx);
    this.map.needsUpdate = this.metal.needsUpdate = true;
    this.isStale = false;
  }

  dispose() {
    this.map.dispose();
    this.metal.dispose();
  }
}

/** The card itself: a cover, the leaves inside it, and the page at the back that they are bound to. */
export class Book {
  readonly group = new THREE.Group();
  private leaves: Leaf[] = [];
  private base = new Leaf(COVER_THICK, 0);
  private prints: Print[] = [];
  private pages = 0;
  private cover: Cover | null = null;
  private spots: Spot[] = [];
  private signatures = new Map<string, Signature>();
  private wait = 0;
  /** The spread that is open, from 0. Closed is -1. */
  target = -1;
  onTurn: (isCover: boolean) => void = () => {};

  constructor(private readonly scale: number, private readonly sharp: number, private readonly isCalm: boolean) {}

  get spreads() {
    return this.pages / 2;
  }

  get openness() {
    return this.leaves[0]?.turn ?? 0;
  }

  get isResting() {
    return this.leaves.every((l, i) => l.turn === (i <= this.target ? 1 : 0));
  }

  setCover(cover: Cover) {
    const isOther = this.cover?.inside !== cover.inside;
    this.cover = cover;
    if (isOther && this.pages) this.build(this.pages);
    else if (this.prints[0]) this.prints[0].isStale = true;
  }

  setContent(spots: Spot[], signatures: Map<string, Signature>, changed?: string) {
    const pages = pagesFor(spots);
    const touched = changed ? spots.find((s) => s.id === changed)?.page : undefined;
    this.spots = spots;
    this.signatures = signatures;
    if (pages !== this.pages) this.build(pages);
    else this.prints.forEach((p, i) => (p.isStale ||= i > 0 && (touched === undefined || i === touched + 1)));
  }

  /** Print 0 is the front, and print p + 1 is page p. */
  private build(pages: number) {
    if (!this.cover) return;
    const turns = this.leaves.map((l) => l.turn);
    this.dispose();
    this.pages = pages;
    const { inside } = this.cover;
    this.prints = Array.from({ length: pages + 1 }, () => new Print(this.scale, this.sharp, inside));
    this.leaves = Array.from({ length: pages / 2 }, (_, k) => {
      const leaf = new Leaf(k === 0 ? COVER_THICK : PAGE_THICK, k === 0 ? 0.55 : 1);
      leaf.turn = turns[k] ?? (k <= this.target ? 1 : 0);
      this.addSide(leaf, leaf.front, this.prints[k === 0 ? 0 : 2 * k]);
      this.addSide(leaf, leaf.back, this.prints[2 * k + 1]);
      this.group.add(leaf.group);
      return leaf;
    });
    this.base = new Leaf(COVER_THICK, 0);
    this.addSide(this.base, this.base.front, this.prints[pages]);
    this.group.add(this.base.group);
  }

  private addSide(leaf: Leaf, geometry: THREE.BufferGeometry, print: Print) {
    const mesh = new THREE.Mesh(geometry, paperMaterial(print.map, print.metal, print.glow, THREE.FrontSide));
    // Both sides throw a shadow, or light would leak through a leaf that stands up
    mesh.castShadow = mesh.receiveShadow = true;
    mesh.frustumCulled = false;
    leaf.group.add(mesh);
  }

  glowOf(page: number): Glow | undefined {
    return this.prints[page + 1]?.glow;
  }

  get glows() {
    return this.prints.map((p) => p.glow);
  }

  update(dt: number) {
    if (!this.cover) return;
    this.wait -= dt;
    this.leaves.forEach((leaf, k) => {
      const want = k <= this.target ? 1 : 0;
      if (leaf.turn === want) return;
      if (leaf.turn === 0 || leaf.turn === 1) {
        // Leaves go one after the other: the outermost first
        const isNext = want === 1 ? this.leaves.slice(0, k).every((l) => l.turn > 0) : this.leaves.slice(k + 1).every((l) => l.turn < 1);
        if (!isNext || this.wait > 0) return;
        this.wait = NEXT_AFTER;
        this.onTurn(k === 0);
      }
      const step = this.isCalm ? 1 : dt / (k === 0 ? TURN_SECONDS * 1.25 : TURN_SECONDS);
      leaf.turn = Math.min(1, Math.max(0, leaf.turn + (want ? step : -step)));
    });
    const open = this.openness;
    this.base.shape(COVER_THICK / 2 + 0.001, 0, open);
    const count = this.leaves.length;
    this.leaves.forEach((leaf, k) => leaf.shape(COVER_THICK + (count - k) * PAGE_THICK + (k === 0 ? 0.006 : 0), COVER_THICK / 2 + 0.002 + k * PAGE_THICK, open));
    // The spine moves to the middle when the card opens
    this.group.position.x = -0.5 * (1 - open * open * (3 - 2 * open));
    this.paintOne();
  }

  /** Draws one stale side at a time, the ones that can be seen first, so that no frame takes long. */
  private paintOne() {
    const first = 2 * Math.max(0, this.target);
    const order = [0, first + 1, first + 2, first + 3, first, first + 4];
    const next = order.find((i) => this.prints[i]?.isStale) ?? this.prints.findIndex((p) => p.isStale);
    const print = this.prints[next];
    if (!print) return;
    print.draw((ctx, metal) => (next === 0 ? drawCover(ctx, metal, this.cover!) : drawPage(ctx, metal, next - 1, this.cover!.inside, this.spots, this.signatures)));
  }

  /** Where a signature lies on the table, relative to the spine: left, right, far and near. */
  placeOf(id: string) {
    const spot = this.spots.find((s) => s.id === id);
    const s = this.signatures.get(id);
    if (!spot || !s) return null;
    const isLeft = spot.page % 2 === 0;
    const high = (s.height * spot.width) / 460;
    const x = spot.x / PAGE.width - (isLeft ? 1 : 0);
    const z = (spot.y / PAGE.height - 0.5) * HIGH;
    return {
      page: spot.page,
      left: x,
      right: x + spot.width / PAGE.width,
      far: z,
      near: z + (high / PAGE.height) * HIGH,
      rect: new THREE.Vector4(spot.x / PAGE.width, 1 - (spot.y + high) / PAGE.height, (spot.x + spot.width) / PAGE.width, 1 - spot.y / PAGE.height),
    };
  }

  dispose() {
    for (const leaf of [...this.leaves, this.base]) {
      leaf.group.traverse((o) => o instanceof THREE.Mesh && (o.material as THREE.Material).dispose());
      leaf.group.removeFromParent();
      leaf.dispose();
    }
    this.prints.forEach((p) => p.dispose());
  }
}
