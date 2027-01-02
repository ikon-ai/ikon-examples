import { type City, mercator } from './city';

/** How far a person gets (ReachNodes.ToAnswer). Seconds to each stop are base64 of 16 bits each. */
export interface Answer {
  lat: number;
  lon: number;
  start: number;
  limit: number;
  today: string;
  now: string | null;
  metresPerSecond: number;
  longestWalk: number;
  moving: boolean;
}

const UNREACHED = 0xffff;
const EARTH = 40_075_016.7;
const CELL_METRES = 70;
const EDGE_CELLS = 3;

function unpack(packed: string): Uint16Array {
  const bytes = Uint8Array.from(atob(packed), (c) => c.charCodeAt(0));
  return new Uint16Array(bytes.buffer);
}

/** Seconds to every place of the region: the walk from the start, or from each stop after the ride there. */
export class Field {
  readonly west: number;
  readonly north: number;
  readonly width: number;
  readonly height: number;
  /** The size of a cell in Web Mercator. */
  readonly cell: number;
  /** Two numbers a cell: seconds today, and with the changes. Past the limit they keep growing for a few cells, so the edge is smooth. */
  readonly seconds: Float32Array;
  private metres = 1;

  constructor(private readonly city: City) {
    const { stops } = city;
    let [west, north, east, south] = [1, 1, 0, 0];
    for (let i = 0; i < stops.length; i += 2) {
      west = Math.min(west, stops[i]);
      east = Math.max(east, stops[i]);
      north = Math.min(north, stops[i + 1]);
      south = Math.max(south, stops[i + 1]);
    }
    this.metres = EARTH * Math.cos((60.2 * Math.PI) / 180);
    this.cell = CELL_METRES / this.metres;
    const margin = 2000 / this.metres;
    this.west = west - margin;
    this.north = north - margin;
    this.width = Math.ceil((east - west + 2 * margin) / this.cell);
    this.height = Math.ceil((south - north + 2 * margin) / this.cell);
    this.seconds = new Float32Array(this.width * this.height * 2);
  }

  fill(answer: Answer): void {
    // Only a little past the limit, so the graphics card can blend a cell within reach into one that is not
    this.seconds.fill(answer.limit + (EDGE_CELLS * CELL_METRES) / answer.metresPerSecond);
    const today = unpack(answer.today);
    this.spread(answer, today, 0);
    if (answer.now) this.spread(answer, unpack(answer.now), 1);
    else for (let i = 0; i < this.seconds.length; i += 2) this.seconds[i + 1] = this.seconds[i];
  }

  /** Seconds to a place with the changes. */
  at(lat: number, lon: number): number {
    const [x, y] = mercator(lat, lon);
    const i = Math.floor((x - this.west) / this.cell);
    const j = Math.floor((y - this.north) / this.cell);
    return i < 0 || j < 0 || i >= this.width || j >= this.height ? Infinity : this.seconds[2 * (j * this.width + i) + 1];
  }

  private spread(answer: Answer, reached: Uint16Array, channel: 0 | 1): void {
    const { stops } = this.city;
    const [x, y] = mercator(answer.lat, answer.lon);
    this.disc(x, y, 0, answer.limit, Infinity, answer.metresPerSecond, channel);
    for (let i = 0; i < reached.length; i++) {
      if (reached[i] !== UNREACHED) this.disc(stops[2 * i], stops[2 * i + 1], reached[i], answer.limit, answer.longestWalk, answer.metresPerSecond, channel);
    }
  }

  private disc(x: number, y: number, from: number, limit: number, longest: number, speed: number, channel: 0 | 1): void {
    const { width, height, seconds } = this;
    const radius = Math.min((limit - from) * speed, longest);
    const edge = radius + EDGE_CELLS * CELL_METRES;
    const cx = (x - this.west) / this.cell - 0.5;
    const cy = (y - this.north) / this.cell - 0.5;
    const r = edge / CELL_METRES;
    for (let j = Math.max(0, Math.ceil(cy - r)); j <= Math.min(height - 1, Math.floor(cy + r)); j++) {
      for (let i = Math.max(0, Math.ceil(cx - r)); i <= Math.min(width - 1, Math.floor(cx + r)); i++) {
        const metres = Math.hypot(i - cx, j - cy) * CELL_METRES;
        if (metres > edge) continue;
        // Past the longest walk nobody walks on, so the time jumps to over the limit there
        const time = metres <= radius ? from + metres / speed : Math.max(from + metres / speed, limit + (metres - radius) / speed);
        const o = 2 * (j * width + i) + channel;
        if (time < seconds[o]) seconds[o] = time;
      }
    }
  }
}
