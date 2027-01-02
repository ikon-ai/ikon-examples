import { drawFrame, drawFrames, makeCanvas, type Frame, type Painting } from './painting';

const FRAME_SECONDS = 0.14;
const SEA_MARGIN = 26;
const NIGHT = [44, 52, 104];
const GRAVITY = 420;
const DROP_FROM = 70;

interface Actor {
  id: string;
  painting: Painting;
  source: string;
  frames: Frame[];
  homeX: number;
  homeY: number;
  x: number;
  y: number;
  facing: 1 | -1;
  goalX: number;
  goalY: number;
  rest: number;
  phase: number;
  /** How high above its place it still is while it drops in. */
  lift: number;
  speed: number;
}

export interface PlacedThing {
  id: string;
  x: number;
  y: number;
}

/** Draws the sea, the island and everything on it, in the island's own pixels, and enlarges the result. */
export class IslandScene {
  private readonly screen: CanvasRenderingContext2D;
  private readonly actors = new Map<string, Actor>();
  private readonly calm = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  private readonly halo = makeHalo();
  private scene: [HTMLCanvasElement, CanvasRenderingContext2D] = makeCanvas(1, 1);
  private light: [HTMLCanvasElement, CanvasRenderingContext2D] = makeCanvas(1, 1);
  private ground: Painting | null = null;
  private groundPicture: HTMLCanvasElement | null = null;
  private shallows: HTMLCanvasElement[] = [];
  private chosen: string | null = null;
  private night = 0;
  private nightGoal = 0;
  private scale = 1;
  private left = 0;
  private top = 0;
  private last = performance.now();
  private request = 0;
  private started = false;
  private dragged: { id: string; x: number; y: number } | null = null;

  constructor(private readonly canvas: HTMLCanvasElement) {
    const screen = canvas.getContext('2d');
    if (!screen) throw new Error('This browser cannot draw on a canvas');
    this.screen = screen;
    const loop = () => {
      this.request = requestAnimationFrame(loop);
      this.draw();
    };
    loop();
  }

  setGround(ground: Painting): void {
    this.ground = ground;
    this.groundPicture = drawFrame(ground, ground.frames[0]).picture;
    this.shallows = makeShallows(ground);
    this.resize();
  }

  setNight(night: boolean): void {
    this.nightGoal = night ? 1 : 0;
  }

  setChosen(id: string | null): void {
    this.chosen = id;
  }

  setThings(things: PlacedThing[], sourceOf: (id: string) => string | undefined): void {
    const there = new Set<string>();

    for (const thing of things) {
      const source = sourceOf(thing.id);
      if (!source) continue;
      there.add(thing.id);
      const known = this.actors.get(thing.id);

      if (known) {
        if (known.homeX !== thing.x || known.homeY !== thing.y) {
          [known.homeX, known.homeY, known.x, known.y] = [thing.x, thing.y, thing.x, thing.y];
          [known.goalX, known.goalY] = [thing.x, thing.y];
        }

        if (known.source !== source) {
          known.source = source;
          known.painting = JSON.parse(source) as Painting;
          known.frames = drawFrames(known.painting);
          known.lift = this.calm ? 0 : 14;
          known.speed = 0;
        }
        continue;
      }

      const painting = JSON.parse(source) as Painting;
      this.actors.set(thing.id, {
        id: thing.id, painting, source, frames: drawFrames(painting),
        homeX: thing.x, homeY: thing.y, x: thing.x, y: thing.y, goalX: thing.x, goalY: thing.y,
        facing: 1, rest: 1 + Math.random() * 3, phase: Math.random() * 8, lift: this.started && !this.calm ? DROP_FROM : 0, speed: 0,
      });
    }

    for (const id of [...this.actors.keys()]) if (!there.has(id)) this.actors.delete(id);
    this.started = true;
  }

  /** The thing under a point of the page: the front one whose own pixels are there, else one close by. */
  thingAt(clientX: number, clientY: number): string | null {
    const [x, y] = this.pointAt(clientX, clientY);
    const reach = Math.ceil((14 * window.devicePixelRatio) / this.scale / 2);
    let near: string | null = null;

    for (const actor of [...this.sorted()].reverse()) {
      const left = Math.round(actor.x - actor.painting.width / 2);
      const top = Math.round(actor.y - actor.painting.height + 1);
      const column = actor.facing === 1 ? x - left : left + actor.painting.width - 1 - x;
      const inside = column >= 0 && column < actor.painting.width && y >= top && y < top + actor.painting.height;
      if (inside && actor.painting.frames[0][(y - top) * actor.painting.width + column] !== '.') return actor.id;
      if (!near && x >= left - reach && x < left + actor.painting.width + reach && y >= top - reach && y < top + actor.painting.height + reach) near = actor.id;
    }

    return near;
  }

  /** The point of the island's picture under a point of the page. */
  pointAt(clientX: number, clientY: number): [number, number] {
    const box = this.canvas.getBoundingClientRect();
    const ratio = this.canvas.width / box.width;
    return [Math.floor(((clientX - box.left) * ratio) / this.scale) - this.left, Math.floor(((clientY - box.top) * ratio) / this.scale) - this.top];
  }

  placeOf(id: string): [number, number] {
    const actor = this.actors.get(id);
    return actor ? [actor.x, actor.y] : [0, 0];
  }

  drag(id: string | null, x = 0, y = 0): void {
    this.dragged = id === null ? null : { id, x, y };
  }

  resize(): void {
    const { clientWidth, clientHeight } = this.canvas;
    if (!this.ground || clientWidth === 0 || clientHeight === 0) return;
    const ratio = window.devicePixelRatio || 1;
    this.canvas.width = Math.round(clientWidth * ratio);
    this.canvas.height = Math.round(clientHeight * ratio);
    // What is asked and answered covers the bottom of the page, so the island keeps clear of it
    const free = this.canvas.height - Math.min(130 * ratio, this.canvas.height * 0.25);
    this.scale = Math.max(1, Math.floor(Math.min(this.canvas.width / (this.ground.width - 6), free / (this.ground.height + 14))));
    const width = Math.ceil(this.canvas.width / this.scale);
    const height = Math.ceil(this.canvas.height / this.scale);
    this.left = Math.floor((width - this.ground.width) / 2);
    this.top = Math.floor((free / this.scale - this.ground.height) / 2) + 6;
    this.scene = makeCanvas(width, height);
    this.light = makeCanvas(width, height);
  }

  dispose(): void {
    cancelAnimationFrame(this.request);
  }

  private sorted(): Actor[] {
    return [...this.actors.values()].sort((a, b) => Number(a.painting.lives === 'flies') - Number(b.painting.lives === 'flies') || a.y - b.y);
  }

  private draw(): void {
    const now = performance.now();
    const delta = Math.min((now - this.last) / 1000, 0.1);
    this.last = now;
    if (!this.ground || !this.groundPicture) return;

    const time = this.calm ? 0 : now / 1000;
    const [canvas, context] = this.scene;
    this.night += Math.max(-delta / 1.6, Math.min(delta / 1.6, this.nightGoal - this.night));

    context.setTransform(1, 0, 0, 1, 0, 0);
    this.drawSea(context, canvas.width, canvas.height, time);
    context.setTransform(1, 0, 0, 1, this.left, this.top);
    context.drawImage(this.shallows[Math.floor(time * 1.6) % this.shallows.length], -SEA_MARGIN, -SEA_MARGIN);
    context.drawImage(this.groundPicture, 0, 0);

    const actors = this.sorted();
    for (const actor of actors) this.step(actor, delta);
    for (const actor of actors) this.drawActor(context, actor, time);
    if (this.night > 0) this.drawNight(context, canvas, actors, time);

    this.screen.imageSmoothingEnabled = false;
    this.screen.drawImage(canvas, 0, 0, canvas.width * this.scale, canvas.height * this.scale);
  }

  private drawSea(context: CanvasRenderingContext2D, width: number, height: number, time: number): void {
    context.fillStyle = '#3f93bd';
    context.fillRect(0, 0, width, height);
    context.fillStyle = '#5aabcd';

    // Short waves that drift, and come and go
    for (let y = 3; y < height; y += 7) {
      for (let n = 0; n < width / 34 + 1; n++) {
        const seed = Math.sin(y * 12.9 + n * 78.2) * 43758.5;
        const chance = seed - Math.floor(seed);
        const swell = Math.sin(time * (0.5 + chance * 0.5) + chance * 40);
        if (swell < 0.15) continue;
        const x = Math.floor((n * 34 + chance * 60 + time * 2.4) % (width + 30)) - 15;
        context.fillRect(x, y + (chance > 0.5 ? 1 : 0), 2 + Math.round(swell * 5), 1);
      }
    }
  }

  private step(actor: Actor, delta: number): void {
    if (actor.lift > 0) {
      actor.speed += GRAVITY * delta;
      actor.lift = Math.max(0, actor.lift - actor.speed * delta);
    }

    const { lives } = actor.painting;
    if (this.calm || lives === 'land' || lives === 'water' || this.dragged?.id === actor.id || this.chosen === actor.id) return;

    if (actor.rest > 0) {
      actor.rest -= delta;
      return;
    }

    const [dx, dy] = [actor.goalX - actor.x, actor.goalY - actor.y];
    const away = Math.hypot(dx, dy);
    const pace = (lives === 'flies' ? 16 : lives === 'swims' ? 7 : 8) * delta;

    if (away <= pace) {
      const roam = lives === 'flies' ? 80 : lives === 'swims' ? 60 : 30;
      actor.goalX = actor.homeX + (Math.random() * 2 - 1) * roam;
      actor.goalY = actor.homeY + (Math.random() * 2 - 1) * roam * (lives === 'walks' ? 0.6 : 0.3);
      actor.rest = lives === 'walks' ? 1 + Math.random() * 4 : 0;
      return;
    }

    const x = actor.x + (dx / away) * pace;
    const y = actor.y + (dy / away) * pace;

    if (!this.mayBe(actor, x, y)) {
      [actor.goalX, actor.goalY] = [actor.homeX, actor.homeY];
      actor.rest = 0.5;
      return;
    }

    if (Math.abs(dx) > 2) actor.facing = dx > 0 ? 1 : -1;
    [actor.x, actor.y] = [x, y];
  }

  private mayBe(actor: Actor, x: number, y: number): boolean {
    if (!this.ground || actor.painting.lives === 'flies') return true;
    const side = Math.floor(actor.painting.width / 3);
    const wantsSea = actor.painting.lives === 'swims';
    return [x - side, x, x + side].every((at) => (wantsSea ? this.letterAt(at, y) === '.' && this.letterAt(at, y - 6) === '.' : /[efgj-n]/.test(this.letterAt(at, y))));
  }

  private letterAt(x: number, y: number): string {
    const ground = this.ground;
    const [column, row] = [Math.round(x), Math.round(y)];
    return !ground || column < 0 || row < 0 || column >= ground.width || row >= ground.height ? '.' : ground.frames[0][row * ground.width + column];
  }

  private drawActor(context: CanvasRenderingContext2D, actor: Actor, time: number): void {
    const { width, height, lives } = actor.painting;
    const held = this.dragged?.id === actor.id ? this.dragged : null;
    const [x, y] = held ? [held.x, held.y] : [actor.x, actor.y];
    const floats = lives === 'water' || lives === 'swims';
    const left = Math.round(x - width / 2);
    const bob = floats ? Math.round(Math.sin(time * 1.4 + actor.phase)) : 0;
    const top = Math.round(y - height + 1 - actor.lift) + bob - (held ? 4 : 0);

    // A shadow on the ground, or the foam where the sea meets the thing
    context.fillStyle = floats ? '#a8dfe6' : 'rgba(24, 24, 40, 0.22)';
    const wide = lives === 'flies' ? width * 0.45 : width * 0.84;
    const shadowY = Math.round(lives === 'flies' ? y + 34 : y);
    context.fillRect(Math.round(x - wide / 2), shadowY - 1, Math.round(wide), floats ? 2 : 3);
    context.fillRect(Math.round(x - wide / 2) + 2, shadowY - 2, Math.round(wide) - 4, floats ? 4 : 5);

    const frame = this.frameOf(actor, time);
    context.save();
    context.translate(actor.facing === 1 ? left : left + width, top);
    context.scale(actor.facing, 1);

    if (this.chosen === actor.id) {
      context.filter = 'brightness(0) invert(1)';
      for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) context.drawImage(frame.picture, dx, dy);
      context.filter = 'none';
    }

    context.drawImage(frame.picture, 0, 0);
    context.restore();
  }

  private frameOf(actor: Actor, time: number): Frame {
    const still = actor.painting.lives === 'walks' && (actor.rest > 0 || this.chosen === actor.id);
    return actor.frames[still ? 0 : Math.floor(time / FRAME_SECONDS + actor.phase) % actor.frames.length];
  }

  // Night is one dark colour over everything, thinned out around every lamp and fire
  private drawNight(context: CanvasRenderingContext2D, scene: HTMLCanvasElement, actors: Actor[], time: number): void {
    const [canvas, light] = this.light;
    const [red, green, blue] = NIGHT.map((channel) => Math.round(255 + (channel - 255) * this.night));
    light.setTransform(1, 0, 0, 1, 0, 0);
    light.globalCompositeOperation = 'source-over';
    light.globalAlpha = 1;
    light.fillStyle = `rgb(${red}, ${green}, ${blue})`;
    light.fillRect(0, 0, canvas.width, canvas.height);
    light.globalCompositeOperation = 'lighter';
    light.setTransform(1, 0, 0, 1, this.left, this.top);

    const lit = actors.filter((actor) => this.frameOf(actor, time).lamps.length > 0);

    for (const actor of lit) {
      const [x, y] = this.dragged?.id === actor.id ? [this.dragged.x, this.dragged.y] : [actor.x, actor.y];
      const flicker = 1 + Math.sin(time * 9 + actor.phase) * 0.04;

      for (const [lampX, lampY, strength] of this.frameOf(actor, time).lamps) {
        const reach = (26 + strength * 30) * flicker;
        const column = actor.facing === 1 ? lampX : actor.painting.width - lampX;
        light.globalAlpha = this.night * strength * 0.8;
        light.drawImage(this.halo, x - actor.painting.width / 2 + column - reach, y - actor.painting.height + lampY - actor.lift - reach, reach * 2, reach * 2);
      }
    }

    context.setTransform(1, 0, 0, 1, 0, 0);
    context.globalCompositeOperation = 'multiply';
    context.drawImage(canvas, 0, 0, scene.width, scene.height);
    context.globalCompositeOperation = 'source-over';
    context.setTransform(1, 0, 0, 1, this.left, this.top);
    context.globalAlpha = this.night;

    for (const actor of lit) {
      const { glow } = this.frameOf(actor, time);
      if (!glow || this.dragged?.id === actor.id) continue;
      const bob = actor.painting.lives === 'water' || actor.painting.lives === 'swims' ? Math.round(Math.sin(time * 1.4 + actor.phase)) : 0;
      context.save();
      context.translate(Math.round(actor.x - actor.painting.width / 2) + (actor.facing === 1 ? 0 : actor.painting.width), Math.round(actor.y - actor.painting.height + 1 - actor.lift) + bob);
      context.scale(actor.facing, 1);
      context.drawImage(glow, 0, 0);
      context.restore();
    }

    context.globalAlpha = 1;
  }
}

function makeHalo(): HTMLCanvasElement {
  const [canvas, context] = makeCanvas(64, 64);
  const gradient = context.createRadialGradient(32, 32, 0, 32, 32, 32);
  gradient.addColorStop(0, 'rgba(255, 205, 130, 1)');
  gradient.addColorStop(0.4, 'rgba(235, 150, 80, 0.45)');
  gradient.addColorStop(1, 'rgba(200, 100, 60, 0)');
  context.fillStyle = gradient;
  context.fillRect(0, 0, 64, 64);
  return canvas;
}

/** The light water around the coast, in four pictures whose foam moves out and back. */
function makeShallows(ground: Painting): HTMLCanvasElement[] {
  const width = ground.width + SEA_MARGIN * 2;
  const height = ground.height + SEA_MARGIN * 2;
  const away = new Int16Array(width * height).fill(99);
  const queue: number[] = [];

  for (let y = 0; y < ground.height; y++) {
    for (let x = 0; x < ground.width; x++) {
      if (ground.frames[0][y * ground.width + x] === '.') continue;
      const i = (y + SEA_MARGIN) * width + x + SEA_MARGIN;
      away[i] = 0;
      queue.push(i);
    }
  }

  for (const i of queue) {
    if (away[i] >= SEA_MARGIN) continue;
    for (const next of [i - 1, i + 1, i - width, i + width]) {
      if (next < 0 || next >= away.length || away[next] <= away[i] + 1) continue;
      away[next] = away[i] + 1;
      queue.push(next);
    }
  }

  return [0, 1, 2, 1].map((foam) => {
    const [canvas, context] = makeCanvas(width, height);

    for (let y = 0; y < height; y++) {
      for (let x = 0; x < width; x++) {
        const far = away[y * width + x] + Math.sin(x * 0.21) * 1.6 + Math.sin(y * 0.17 + x * 0.05) * 1.6;
        if (far > 16 || away[y * width + x] === 0) continue;
        const odd = (x + y) % 2 === 0;
        const edge = Math.abs(far - 2.5 - foam) < 0.8;
        if (!edge && far > 13 && odd) continue;
        context.fillStyle = edge ? '#e4f6f2' : far < 7 || (far < 9 && odd) ? '#6fc3d6' : '#54aac9';
        context.fillRect(x, y, 1, 1);
      }
    }

    return canvas;
  });
}
