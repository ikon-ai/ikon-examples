// The city as data: what scripts/build_city.py wrote, the height of the ground, and what is under a wheel.
// Metres run east (x) and north (y). In the scene X is east, Y is up and Z is south.

export type Pt = [number, number];
/** An outline and its holes. */
export type Shape = Pt[][];

export interface Landmark {
  model: string;
  x: number;
  y: number;
  turn: number;
  long: number;
  deep: number;
}

export interface PlaceSign {
  id: string;
  name: string;
  kind: string;
  x: number;
  y: number;
}

interface CityFile {
  size: Pt;
  unit: number;
  edge: number;
  ground: { cell: number; cols: number; rows: number };
  buildings: [number, number, number, ...number[][]][];
  names: string[];
  streets: number[][];
  trees: number[];
  lamps: number[];
  landmarks: Landmark[];
  signs: PlaceSign[];
  [layer: string]: unknown;
}

export interface House {
  high: number;
  inset: number;
  seed: number;
  shape: Shape;
}

export enum Under {
  Paving = 0,
  Grass,
  Asphalt,
  RoadSetts,
  Setts,
  Cycle,
}

const isRoad = (u: Under) => u === Under.Asphalt || u === Under.RoadSetts;

export class City {
  readonly width: number;
  readonly height: number;
  readonly houses: House[];
  readonly trees: Pt[];
  readonly lamps: Pt[];
  /** Red: road, green: setts, blue: water. */
  readonly streetMap: HTMLCanvasElement;
  /** Red: buildings, green: grass, blue: cycle path. */
  readonly landMap: HTMLCanvasElement;
  private readonly scale: number;
  private readonly cols: number;
  private readonly rows: number;
  private readonly solid: Uint8Array;
  private readonly wet: Uint8Array;
  private readonly under: Uint8Array;
  private readonly lanes: { name: string; points: Pt[]; box: [number, number, number, number] }[];

  static async load(detail: number): Promise<City> {
    const [file, ground] = await Promise.all([fetch('/city/city.json'), fetch('/city/ground.bin')]);
    if (!file.ok || !ground.ok) throw new Error('The city did not load');
    return new City((await file.json()) as CityFile, new Int16Array(await ground.arrayBuffer()), detail);
  }

  private constructor(readonly file: CityFile, private readonly heights: Int16Array, detail: number) {
    [this.width, this.height] = file.size;
    this.scale = detail;
    this.houses = file.buildings.map(([high, inset, seed, ...rings]) => ({ high: high / 10, inset: inset / 4, seed, shape: rings.map((r) => this.line(r)) }));
    this.trees = this.points(file.trees);
    this.lamps = this.points(file.lamps);
    this.lanes = file.streets.map(([name, ...steps]) => {
      const points = this.line(steps);
      const xs = points.map((p) => p[0]);
      const ys = points.map((p) => p[1]);
      return { name: file.names[name], points, box: [Math.min(...xs), Math.min(...ys), Math.max(...xs), Math.max(...ys)] };
    });

    this.cols = Math.round(this.width * detail);
    this.rows = Math.round(this.height * detail);
    const street = this.paint(this.layer('road'), this.layer('cobble'), this.layer('water'));
    const ground = this.paint(this.houses.map((h) => h.shape), this.layer('green'), this.layer('cycle'));
    const streets = this.read(street);
    const land = this.read(ground);
    // Drawn softer than it is ridden on, or a narrow lane between two houses would close
    this.streetMap = this.soften(this.soften(street));
    this.landMap = this.soften(this.soften(ground));
    const n = this.cols * this.rows;
    this.solid = new Uint8Array(n);
    this.wet = new Uint8Array(n);
    this.under = new Uint8Array(n);
    for (let i = 0; i < n; i++) {
      const road = streets[i * 4] > 127;
      const setts = streets[i * 4 + 1] > 127;
      this.wet[i] = streets[i * 4 + 2];
      this.solid[i] = Math.max(streets[i * 4 + 2], land[i * 4]);
      this.under[i] = road ? (setts ? Under.RoadSetts : Under.Asphalt) : land[i * 4 + 2] > 127 ? Under.Cycle : setts ? Under.Setts : land[i * 4 + 1] > 127 ? Under.Grass : Under.Paving;
    }
  }

  layer(name: string): Shape[] {
    return (this.file[name] as number[][][]).map((rings) => rings.map((r) => this.line(r)));
  }

  lines(name: string): Pt[][] {
    return (this.file[name] as number[][]).map((l) => this.line(l));
  }

  /** The first point and then the steps from it, in the file's unit. */
  private line(steps: number[]): Pt[] {
    const out: Pt[] = [];
    let x = 0;
    let y = 0;
    for (let i = 0; i < steps.length; i += 2) {
      x += steps[i];
      y += steps[i + 1];
      out.push([x * this.file.unit, y * this.file.unit]);
    }
    return out;
  }

  private points(flat: number[]): Pt[] {
    return Array.from({ length: flat.length / 2 }, (_, i) => [flat[i * 2] * this.file.unit, flat[i * 2 + 1] * this.file.unit]);
  }

  /** Three layers in one picture, a colour channel for each. Where a line runs through a pixel, the pixel says how much, which keeps the edges sharp in the scene. */
  private paint(red: Shape[], green: Shape[], blue: Shape[]): HTMLCanvasElement {
    const canvas = document.createElement('canvas');
    canvas.width = this.cols;
    canvas.height = this.rows;
    const g = canvas.getContext('2d')!;
    g.fillStyle = '#000';
    g.fillRect(0, 0, this.cols, this.rows);
    g.globalCompositeOperation = 'lighter';
    [red, green, blue].forEach((shapes, i) => {
      g.fillStyle = ['#f00', '#0f0', '#00f'][i];
      for (const shape of shapes) {
        g.beginPath();
        this.trace(g, shape, this.scale);
        g.fill('evenodd');
      }
    });
    return this.soften(this.soften(canvas));
  }

  /** The scene draws an edge where a layer is half there. Spread over a few pixels, slanting edges come out straight instead of in steps. */
  private soften(canvas: HTMLCanvasElement): HTMLCanvasElement {
    const out = document.createElement('canvas');
    out.width = this.cols;
    out.height = this.rows;
    const g = out.getContext('2d')!;
    g.fillStyle = '#000';
    g.fillRect(0, 0, this.cols, this.rows);
    g.globalCompositeOperation = 'lighter';
    g.globalAlpha = 0.25;
    for (const [x, y] of [[-0.5, -0.5], [0.5, -0.5], [-0.5, 0.5], [0.5, 0.5]]) g.drawImage(canvas, x, y);
    return out;
  }

  trace(g: CanvasRenderingContext2D, shape: Shape, scale: number) {
    for (const ring of shape) {
      ring.forEach(([x, y], i) => (i ? g.lineTo(x * scale, (this.height - y) * scale) : g.moveTo(x * scale, (this.height - y) * scale)));
      g.closePath();
    }
  }

  private read(canvas: HTMLCanvasElement) {
    return canvas.getContext('2d')!.getImageData(0, 0, this.cols, this.rows).data;
  }

  /** Metres over the sea, on the very triangles that are drawn. */
  ground(x: number, y: number): number {
    const { cell, cols, rows } = this.file.ground;
    const fx = Math.min(Math.max(x / cell, 0), cols - 1.001);
    const fy = Math.min(Math.max(y / cell, 0), rows - 1.001);
    const c = Math.floor(fx);
    const r = Math.floor(fy);
    const tx = fx - c;
    const ty = fy - r;
    const a = this.heights[r * cols + c];
    const b = this.heights[r * cols + c + 1];
    const d = this.heights[(r + 1) * cols + c];
    const e = this.heights[(r + 1) * cols + c + 1];
    return (tx + ty < 1 ? a + (b - a) * tx + (d - a) * ty : e + (d - e) * (1 - tx) + (b - e) * (1 - ty)) / 100;
  }

  groundAt(col: number, row: number): number {
    const { cols, rows } = this.file.ground;
    return this.heights[Math.min(row, rows - 1) * cols + Math.min(col, cols - 1)] / 100;
  }

  private sample(grid: Uint8Array, x: number, y: number): number {
    const fx = x * this.scale - 0.5;
    const fy = (this.height - y) * this.scale - 0.5;
    const c = Math.floor(fx);
    const r = Math.floor(fy);
    if (c < 0 || r < 0 || c >= this.cols - 1 || r >= this.rows - 1) return 1;
    const i = r * this.cols + c;
    const tx = fx - c;
    const ty = fy - r;
    return ((grid[i] * (1 - tx) + grid[i + 1] * tx) * (1 - ty) + (grid[i + this.cols] * (1 - tx) + grid[i + this.cols + 1] * tx) * ty) / 255;
  }

  /** How much of the spot is taken by a wall, by water or by the end of the city: 0 free, 1 taken. */
  taken(x: number, y: number): number {
    const { edge } = this.file;
    const out = Math.max(edge - x, edge - y, x - this.width + edge, y - this.height + edge);
    return Math.max(this.sample(this.solid, x, y), Math.min(1, Math.max(0, out / 2)));
  }

  /** Something round that was built here later, such as a fountain. */
  block(x: number, y: number, radius: number) {
    const far = Math.ceil((radius + 1) * this.scale);
    const c0 = Math.round(x * this.scale);
    const r0 = Math.round((this.height - y) * this.scale);
    for (let r = r0 - far; r <= r0 + far; r++) {
      for (let c = c0 - far; c <= c0 + far; c++) {
        const inside = radius + 0.5 - Math.hypot((c + 0.5) / this.scale - x, this.height - (r + 0.5) / this.scale - y);
        if (inside > 0) this.solid[r * this.cols + c] = Math.max(this.solid[r * this.cols + c], Math.min(1, inside) * 255);
      }
    }
  }

  isWater(x: number, y: number): boolean {
    return this.sample(this.wet, x, y) > 0.5;
  }

  what(x: number, y: number): Under {
    const c = Math.floor(x * this.scale);
    const r = Math.floor((this.height - y) * this.scale);
    return c < 0 || r < 0 || c >= this.cols || r >= this.rows ? Under.Paving : this.under[r * this.cols + c];
  }

  isRoad(x: number, y: number): boolean {
    return isRoad(this.what(x, y));
  }

  /** The nearest free spot, for a rider who is put down a little inside something. */
  free(x: number, y: number): Pt {
    for (let far = 0; far < 60; far += 1) {
      for (let k = 0; k < Math.max(1, far * 6); k++) {
        const turn = (k / Math.max(1, far * 6)) * Math.PI * 2;
        const at: Pt = [x + Math.sin(turn) * far, y + Math.cos(turn) * far];
        if (this.taken(at[0], at[1]) < 0.1) return at;
      }
    }
    return [x, y];
  }

  streetAt(x: number, y: number): string {
    let best = 26 * 26;
    let name = '';
    for (const lane of this.lanes) {
      const [x0, y0, x1, y1] = lane.box;
      if (x < x0 - 26 || x > x1 + 26 || y < y0 - 26 || y > y1 + 26) continue;
      for (let i = 1; i < lane.points.length; i++) {
        const [ax, ay] = lane.points[i - 1];
        const [bx, by] = lane.points[i];
        const l = (bx - ax) ** 2 + (by - ay) ** 2 || 1;
        const t = Math.min(1, Math.max(0, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / l));
        const d = (x - ax - (bx - ax) * t) ** 2 + (y - ay - (by - ay) * t) ** 2;
        if (d < best) {
          best = d;
          name = lane.name;
        }
      }
    }
    return name;
  }
}
