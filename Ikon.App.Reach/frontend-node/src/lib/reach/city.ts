// The day's timetable as scripts/build_city.py writes it, and where its vehicles are at any second of the day.
// Places are in Web Mercator, 0 to 1 across the world, as the map wants them.

export interface Extra {
  mode: string;
  name: string;
  stops: number[];
  /** The shape it runs along, or -1 for straight lines between the stops. */
  shape: number;
  dist: number[];
  /** Arrival and departure at each stop in seconds after the start. */
  times: number[];
  starts: number[];
}

/** What runs otherwise than in the real timetable (ReachNodes.ToNetwork). */
export interface Network {
  gone: number[];
  extras: Extra[];
}

interface CityFile {
  routes: { mode: string }[];
  stops: { lat: number; lon: number }[];
  patterns: { route: number; stops: number[]; shape: number; dist: number[] }[];
  shapes: number[][];
}

interface Path {
  xy: Float64Array;
  /** Length of the path up to each point, from 0 to 1. */
  along: Float64Array;
}

interface Trip {
  pattern: number;
  path: Path;
  /** Where along the path each stop is, from 0 to 1. */
  at: number[];
  times: Int32Array;
  mode: string;
}

export function mercator(lat: number, lon: number): [number, number] {
  return [(lon + 180) / 360, (1 - Math.asinh(Math.tan((lat * Math.PI) / 180)) / Math.PI) / 2];
}

function measure(xy: Float64Array): Path {
  const n = xy.length / 2;
  const along = new Float64Array(n);
  for (let i = 1; i < n; i++) along[i] = along[i - 1] + Math.hypot(xy[2 * i] - xy[2 * i - 2], xy[2 * i + 1] - xy[2 * i - 1]);
  const total = along[n - 1] || 1;
  for (let i = 0; i < n; i++) along[i] /= total;
  return { xy, along };
}

function place({ xy, along }: Path, at: number, out: Float32Array, o: number, origin: [number, number]): void {
  let lo = 0;
  let hi = along.length - 1;
  while (hi - lo > 1) {
    const mid = (lo + hi) >> 1;
    if (along[mid] <= at) lo = mid;
    else hi = mid;
  }
  const f = Math.min(1, Math.max(0, (at - along[lo]) / (along[hi] - along[lo] || 1)));
  out[o] = xy[2 * lo] + f * (xy[2 * hi] - xy[2 * lo]) - origin[0];
  out[o + 1] = xy[2 * lo + 1] + f * (xy[2 * hi + 1] - xy[2 * lo + 1]) - origin[1];
}

async function unzip(response: Response): Promise<ArrayBuffer> {
  const buffer = await response.arrayBuffer();
  const head = new Uint8Array(buffer, 0, 2);
  // The browser has already unpacked the file when the server sent it as an encoding
  if (head[0] !== 0x1f || head[1] !== 0x8b) return buffer;
  return new Response(new Blob([buffer]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer();
}

async function get(url: string): Promise<Response> {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url} answered ${response.status}`);
  return response;
}

export const RAIL = new Set(['metro', 'train', 'lightrail', 'tram']);

export class City {
  /** Each stop's place in Web Mercator, x and y in turn. */
  readonly stops: Float64Array;
  private readonly paths: Path[];
  private readonly trips: Trip[];
  private running: Trip[];
  private gone = new Set<number>();
  private extras: Trip[] = [];

  private constructor(
    private readonly file: CityFile,
    trips: DataView,
  ) {
    this.stops = Float64Array.from(file.stops.flatMap((s) => mercator(s.lat, s.lon)));
    this.paths = file.shapes.map((shape) => {
      const xy = new Float64Array(shape.length);
      for (let i = 0; i < shape.length; i += 2) [xy[i], xy[i + 1]] = mercator(shape[i + 1], shape[i]);
      return measure(xy);
    });
    const places = file.patterns.map((p) => p.dist.map((d) => d / (p.dist[p.dist.length - 1] || 1)));

    this.trips = [];
    let o = 4;
    for (let left = trips.getInt32(0, true); left > 0; left--) {
      const pattern = trips.getInt32(o, true);
      o += 4;
      const p = file.patterns[pattern];
      const times = new Int32Array(p.stops.length * 2);
      for (let i = 0; i < times.length; i++, o += 4) times[i] = trips.getInt32(o, true);
      this.trips.push({ pattern, path: this.paths[p.shape], at: places[pattern], times, mode: file.routes[p.route].mode });
    }
    this.running = this.trips;
  }

  static async load(): Promise<City> {
    const [file, trips] = await Promise.all([get('/city/network.json').then((r) => r.json() as Promise<CityFile>), get('/city/trips.bin.gz').then(unzip)]);
    return new City(file, new DataView(trips));
  }

  change(network: Network): void {
    this.gone = new Set(network.gone);
    this.extras = network.extras.flatMap((extra) => {
      const path = extra.shape >= 0 ? this.paths[extra.shape] : this.straight(extra.stops);
      const at = extra.shape >= 0 ? extra.dist.map((d) => d / (extra.dist[extra.dist.length - 1] || 1)) : [...path.along];
      return extra.starts.map((start) => ({ pattern: -1, path, at, times: Int32Array.from(extra.times, (t) => t + start), mode: extra.mode }));
    });
    this.running = [...this.trips.filter((t) => !this.gone.has(t.pattern)), ...this.extras];
  }

  /** The new lines, and the rails that nothing runs on, as lon and lat. */
  drawn(network: Network): { added: [number, number][][]; closed: [number, number][][] } {
    const back = new Set(network.extras.map((e) => e.shape));
    const lonLat = (shape: number[]) => Array.from({ length: shape.length / 2 }, (_, i): [number, number] => [shape[2 * i], shape[2 * i + 1]]);
    return {
      added: network.extras.filter((e) => e.shape < 0).map((e) => e.stops.map((s): [number, number] => [this.file.stops[s].lon, this.file.stops[s].lat])),
      closed: network.gone
        .map((g) => this.file.patterns[g])
        .filter((p) => RAIL.has(this.file.routes[p.route].mode) && !back.has(p.shape))
        .map((p) => lonLat(this.file.shapes[p.shape])),
    };
  }

  /** Writes x, y and size of every vehicle on the way at a second of the day, from an origin. Returns how many there are. */
  vehicles(second: number, out: Float32Array, origin: [number, number]): number {
    let count = 0;
    for (const { path, at, times, mode } of this.running) {
      const last = times.length - 2;
      if (second < times[1] || second > times[last] || (count + 1) * 3 > out.length) continue;
      let next = 2;
      while (times[next] < second) next += 2;
      const left = times[next - 1];
      const f = second <= left ? 0 : (second - left) / (times[next] - left || 1);
      const i = next / 2;
      place(path, at[i - 1] + f * (at[i] - at[i - 1]), out, count * 3, origin);
      out[count * 3 + 2] = mode === 'bus' ? 1 : mode === 'tram' || mode === 'ferry' ? 1.4 : 2;
      count++;
    }
    return count;
  }

  private straight(stops: number[]): Path {
    return measure(Float64Array.from(stops.flatMap((s) => [this.stops[2 * s], this.stops[2 * s + 1]])));
  }
}
