export interface Airfield {
  id: string;
  name: string;
  x: number;
  z: number;
  height: number;
  heading: number;
  length: number;
  width: number;
  surface: 'asphalt' | 'grass' | 'gravel';
}

export interface Place {
  id: string;
  name: string;
  kind: 'town' | 'lighthouse' | 'mountain' | 'windmills' | 'castle' | 'stacks';
  x: number;
  z: number;
  height: number;
  size: number;
}

/** From the middle of the world to its edge, in metres. */
export const HALF = 8192;
export const CELL = 16;
export const SIZE = 1025;

/** The archipelago, from the same two files that the server reads (World.cs). x is east, z is south and y is up. */
export class World {
  private constructor(readonly airfields: Airfield[], readonly places: Place[], private readonly heights: Uint16Array) {}

  static async load(): Promise<World> {
    const get = async (file: string) => {
      const answer = await fetch(`/world/${file}`);
      if (!answer.ok) throw new Error(`/world/${file} came back with ${answer.status}`);
      return answer;
    };
    const [file, land] = await Promise.all([get('world.json').then((r) => r.json()), get('land.bin').then((r) => r.arrayBuffer())]);
    return new World(file.airfields, file.places, new Uint16Array(land));
  }

  /** The height at a corner of the grid, also below the sea. */
  corner(i: number, j: number) {
    if (i < 0 || j < 0 || i >= SIZE || j >= SIZE) return -55;
    return this.heights[j * SIZE + i] / 40 - 60;
  }

  /** The height of the ground, also below the sea. */
  bed(x: number, z: number) {
    const i = (x + HALF) / CELL;
    const j = (z + HALF) / CELL;
    const a = Math.floor(i);
    const b = Math.floor(j);
    const u = i - a;
    const v = j - b;
    return (this.corner(a, b) * (1 - u) + this.corner(a + 1, b) * u) * (1 - v) + (this.corner(a, b + 1) * (1 - u) + this.corner(a + 1, b + 1) * u) * v;
  }

  /** The height of the ground, or 0 over the sea. */
  ground(x: number, z: number) {
    return Math.max(0, this.bed(x, z));
  }

  slope(x: number, z: number) {
    return Math.hypot(this.bed(x + 10, z) - this.bed(x - 10, z), this.bed(x, z + 10) - this.bed(x, z - 10)) / 20;
  }

  /** Along a runway from its middle, and to its right, for its own heading. */
  onAirfield(a: Airfield, x: number, z: number) {
    const t = (a.heading * Math.PI) / 180;
    return { along: (x - a.x) * Math.sin(t) - (z - a.z) * Math.cos(t), beside: (x - a.x) * Math.cos(t) + (z - a.z) * Math.sin(t) };
  }

  runwayAt(x: number, z: number, margin = 6) {
    return this.airfields.find((a) => {
      const { along, beside } = this.onAirfield(a, x, z);
      return Math.abs(along) < a.length / 2 + margin && Math.abs(beside) < a.width / 2 + margin;
    });
  }
}
