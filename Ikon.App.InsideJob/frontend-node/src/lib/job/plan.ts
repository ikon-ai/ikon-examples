import { WALK } from './look';

export interface Spot {
  floor: number;
  x: number;
  z: number;
}

export interface Room {
  name: string;
  floor: number;
  ground: string;
  groundColor: string;
  wallColor: string;
  isLit: boolean;
  lampColor: string;
}

export interface Door {
  floor: number;
  x: number;
  z: number;
  alongX: boolean;
  kind: 'arch' | 'door' | 'locked';
  from: number;
  to: number;
}

export interface Prop {
  kind: string;
  floor: number;
  x: number;
  z: number;
  turn: number;
  w: number;
  d: number;
  room: number;
  color: string | null;
}

export interface Lamp {
  floor: number;
  x: number;
  z: number;
  reach: number;
  room: number;
  color: string;
}

export interface Use {
  kind: 'goal' | 'item' | 'switch' | 'lock' | 'stairs' | 'lift' | 'hide' | 'leave';
  spot: Spot;
  target: number;
  name: string;
}

export interface GuardLook {
  name: string;
  floor: number;
  shape: string;
  coat: string;
  route: Spot[];
}

/** What JobNodes.ToJson writes. */
export interface Building {
  id: string;
  name: string;
  errand: 'return' | 'fetch';
  thing: string;
  width: number;
  depth: number;
  garden: number;
  start: Spot;
  floors: { rooms: number[]; north: number[]; west: number[] }[];
  rooms: Room[];
  doors: Door[];
  props: Prop[];
  lights: Lamp[];
  uses: Use[];
  guards: GuardLook[];
}

export const OUTSIDE = -1;
export const WINDOW = 2;
const DOOR = 10;

/** Props that nobody sees over, as in Game/Catalog.cs. */
const TALL = new Set(['bookcase', 'shelf', 'wardrobe', 'clock', 'fridge', 'column', 'statue', 'armour', 'crates', 'screen', 'vat', 'machine', 'tree', 'rocket', 'lens', 'lift']);
const FLAT = new Set(['pendant', 'rug', 'runner', 'painting', 'mirror']);

/** The building's squares and walls, for walking and seeing in the browser. The server checks all of it again. */
export class Plan {
  private readonly blocks: Uint8Array[];

  constructor(readonly building: Building) {
    const { width, depth } = building;
    this.blocks = building.floors.map(() => new Uint8Array(width * depth));
    for (const p of building.props) {
      if (FLAT.has(p.kind)) continue;
      for (let z = Math.round(p.z - p.d / 2); z < p.z + p.d / 2 - 0.1; z++) {
        for (let x = Math.round(p.x - p.w / 2); x < p.x + p.w / 2 - 0.1; x++) {
          if (x >= 0 && z >= 0 && x < width && z < depth) this.blocks[p.floor][z * width + x] = TALL.has(p.kind) ? 2 : 1;
        }
      }
    }
  }

  roomAt(floor: number, x: number, z: number): number {
    const { width, depth, floors } = this.building;
    const [i, k] = [Math.floor(x), Math.floor(z)];
    return i < 0 || k < 0 || i >= width || k >= depth ? OUTSIDE : floors[floor].rooms[k * width + i];
  }

  blockAt(floor: number, x: number, z: number): number {
    const { width, depth } = this.building;
    return x < 0 || z < 0 || x >= width || z >= depth ? 2 : this.blocks[floor][z * width + x];
  }

  north(floor: number, x: number, z: number): number {
    const { width, depth, floors } = this.building;
    return x < 0 || x >= width || z <= 0 || z >= depth ? 1 : floors[floor].north[z * width + x];
  }

  west(floor: number, x: number, z: number): number {
    const { width, depth, floors } = this.building;
    return z < 0 || z >= depth || x <= 0 || x >= width ? 1 : floors[floor].west[z * (width + 1) + x];
  }

  /** The number of the door in an edge, or -1. */
  static doorIn(edge: number): number {
    return edge >= DOOR ? edge - DOOR : -1;
  }

  /** How far a line gets from a spot before a wall, a closed door or something tall. The tall thing itself is lit. */
  reach(floor: number, x0: number, z0: number, dx: number, dz: number, far: number, isOpen: (door: number) => boolean): number {
    let x = Math.floor(x0);
    let z = Math.floor(z0);
    const [stepX, stepZ] = [Math.sign(dx), Math.sign(dz)];
    const acrossX = dx === 0 ? Infinity : Math.abs(1 / dx);
    const acrossZ = dz === 0 ? Infinity : Math.abs(1 / dz);
    let nextX = dx === 0 ? Infinity : (dx > 0 ? x + 1 - x0 : x0 - x) * acrossX;
    let nextZ = dz === 0 ? Infinity : (dz > 0 ? z + 1 - z0 : z0 - z) * acrossZ;
    for (;;) {
      const isAcross = nextX < nextZ;
      const at = isAcross ? nextX : nextZ;
      if (at >= far) return far;
      const edge = isAcross ? this.west(floor, stepX > 0 ? x + 1 : x, z) : this.north(floor, x, stepZ > 0 ? z + 1 : z);
      if (edge === 1 || edge === WINDOW) return at;
      if (edge >= DOOR && this.building.doors[edge - DOOR].kind !== 'arch' && !isOpen(edge - DOOR)) return at;
      if (isAcross) {
        x += stepX;
        nextX += acrossX;
      } else {
        z += stepZ;
        nextZ += acrossZ;
      }
      if (this.blockAt(floor, x, z) === 2) return Math.min(far, at + 0.45);
    }
  }

  sees(floor: number, x0: number, z0: number, x1: number, z1: number, isOpen: (door: number) => boolean): boolean {
    const far = Math.hypot(x1 - x0, z1 - z0);
    return far < 0.01 || this.reach(floor, x0, z0, (x1 - x0) / far, (z1 - z0) / far, far, isOpen) >= far - 0.02;
  }

  /** Moves a round body, and lets it slide along what is in the way. */
  walk(at: Spot, dx: number, dz: number, isUnlocked: (door: number) => boolean): Spot {
    let { x, z } = at;
    // Small steps, so that nobody runs through a wall when a picture is late
    const steps = Math.max(1, Math.ceil(Math.hypot(dx, dz) / 0.12));
    for (let i = 0; i < steps; i++) {
      x += dx / steps;
      z += dz / steps;
      [x, z] = this.push(at.floor, x, z, isUnlocked);
    }
    return this.isFree(at.floor, x, z) ? { floor: at.floor, x, z } : at;
  }

  private isFree(floor: number, x: number, z: number): boolean {
    return this.blockAt(floor, Math.floor(x), Math.floor(z)) === 0 && (floor === 0 || this.roomAt(floor, x, z) !== OUTSIDE);
  }

  /** Pushes a body out of the walls and props around it. */
  private push(floor: number, x: number, z: number, isUnlocked: (door: number) => boolean): [number, number] {
    const isShut = (edge: number) => edge > 0 && (edge < DOOR || !isUnlocked(edge - DOOR));
    const out = (x0: number, z0: number, x1: number, z1: number, wide: number) => {
      const nx = Math.min(x1, Math.max(x0, x));
      const nz = Math.min(z1, Math.max(z0, z));
      const far = Math.hypot(x - nx, z - nz);
      if (far >= wide || far < 1e-6) return;
      x = nx + ((x - nx) / far) * wide;
      z = nz + ((z - nz) / far) * wide;
    };
    const [i, k] = [Math.floor(x), Math.floor(z)];
    const wall = WALK.radius + 0.08;
    for (let b = k - 1; b <= k + 1; b++) {
      for (let a = i - 1; a <= i + 1; a++) {
        if (this.blockAt(floor, a, b) > 0 || (floor > 0 && this.roomAt(floor, a, b) === OUTSIDE)) out(a, b, a + 1, b + 1, WALK.radius);
        if (isShut(this.north(floor, a, b))) out(a, b, a + 1, b, wall);
        if (isShut(this.west(floor, a, b))) out(a, b, a, b + 1, wall);
      }
    }
    return [x, z];
  }
}
