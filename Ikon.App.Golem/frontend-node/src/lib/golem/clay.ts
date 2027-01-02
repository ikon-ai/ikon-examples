/** The clay: turns a list of lumps into meshes. Nothing here draws or knows about a browser, so it runs in a worker. */

export type V = [number, number, number];

export interface Part {
  name: string;
  on: 'body' | 'head' | 'arm' | 'forearm' | 'leg' | 'tail';
  shape: 'ball' | 'roll' | 'box' | 'drum' | 'ring';
  color: string;
  at: V;
  size: V;
  /** Degrees around x, y and z. */
  turn: V;
  points: V[];
  r: number;
  r2: number;
  /** How far it melts into its neighbours. 0 is pressed on, with an edge. */
  soft: number;
  mirror: boolean;
  cut: boolean;
}

export interface Face {
  eyes: { count: number; y: number; gap: number; size: number; color: string };
  mouth: { y: number; width: number };
  brows: { size: number; color: string };
}

interface Lump {
  bone: 0 | 1;
  color: V;
  soft: number;
  cut: boolean;
  centre: V;
  reach: number;
  distance: (x: number, y: number, z: number) => number;
}

/** One mesh. Its points hang between two bones, such as the body and the head. */
export interface Piece {
  key: string;
  limb: 'trunk' | 'arm' | 'leg' | 'tail';
  side: number;
  detail: boolean;
  position: Float32Array;
  normal: Float32Array;
  color: Float32Array;
  weight: Float32Array;
  index: Uint32Array;
}

export interface Spot {
  at: V;
  out: V;
  onHead: boolean;
  color: V;
}

export interface Joints {
  hip: V;
  neck: V;
  arms: { side: number; shoulder: V; elbow: V }[];
  legs: { side: number; hip: V }[];
  tail: V | null;
  top: number;
  width: number;
}

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));

const rgb = (hex: string): V => {
  const n = parseInt(hex.slice(1), 16);
  // Colours blend in linear light, the way they are drawn
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255].map((c) => Math.pow(c / 255, 2.2)) as V;
};

const turned = (turn: V): number[] => {
  const [a, b, c] = turn.map((d) => (d * Math.PI) / 180);
  const [ca, sa, cb, sb, cc, sc] = [Math.cos(a), Math.sin(a), Math.cos(b), Math.sin(b), Math.cos(c), Math.sin(c)];
  // Z then Y then X, as columns, so that multiplying by the rows goes back into the lump's own space
  return [cb * cc, cb * sc, -sb, sa * sb * cc - ca * sc, sa * sb * sc + ca * cc, sa * cb, ca * sb * cc + sa * sc, ca * sb * sc - sa * cc, ca * cb];
};

const flip = (p: V): V => [-p[0], p[1], p[2]];

/** The same part on the other side. */
const mirrored = (part: Part): Part => ({ ...part, at: flip(part.at), points: part.points.map(flip), turn: [part.turn[0], -part.turn[1], -part.turn[2]] });

const lump = (part: Part): Lump => {
  const bone = part.on === 'head' || part.on === 'forearm' ? 1 : 0;
  const base = { bone, color: rgb(part.color), soft: part.soft, cut: part.cut } as const;
  const [ax, ay, az] = part.at;

  if (part.shape === 'roll') {
    const points = part.points.length > 1 ? part.points : [part.at, [ax, ay + 0.01, az] as V];
    const n = points.length - 1;
    const middle = [0, 1, 2].map((i) => (Math.min(...points.map((p) => p[i])) + Math.max(...points.map((p) => p[i]))) / 2) as V;
    const reach = Math.max(...points.map((p) => Math.hypot(p[0] - middle[0], p[1] - middle[1], p[2] - middle[2]))) + Math.max(part.r, part.r2);
    return {
      ...base,
      centre: middle,
      reach,
      distance: (x, y, z) => {
        let best = 1e9;
        for (let i = 0; i < n; i++) {
          const a = points[i];
          const b = points[i + 1];
          const [bx, by, bz] = [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
          const [px, py, pz] = [x - a[0], y - a[1], z - a[2]];
          const h = clamp((px * bx + py * by + pz * bz) / (bx * bx + by * by + bz * bz + 1e-9), 0, 1);
          const d = Math.hypot(px - bx * h, py - by * h, pz - bz * h) - (part.r + (part.r2 - part.r) * ((i + h) / n));
          if (d < best) best = d;
        }
        return best;
      },
    };
  }

  const m = turned(part.turn);
  const [w, h, d] = part.size.map((s) => Math.max(0.012, s / 2));
  const local = (f: (x: number, y: number, z: number) => number) => (x: number, y: number, z: number) => {
    const [px, py, pz] = [x - ax, y - ay, z - az];
    return f(m[0] * px + m[1] * py + m[2] * pz, m[3] * px + m[4] * py + m[5] * pz, m[6] * px + m[7] * py + m[8] * pz);
  };

  if (part.shape === 'ball') {
    return {
      ...base,
      centre: part.at,
      reach: Math.max(w, h, d),
      distance: local((x, y, z) => {
        const k = Math.hypot(x / w, y / h, z / d);
        return k < 1e-4 ? -Math.min(w, h, d) : (k * (k - 1)) / Math.hypot(x / (w * w), y / (h * h), z / (d * d));
      }),
    };
  }

  if (part.shape === 'box') {
    const round = clamp(part.r || 0.05, 0.01, Math.min(w, h, d));
    return {
      ...base,
      centre: part.at,
      reach: Math.hypot(w, h, d),
      distance: local((x, y, z) => {
        const [qx, qy, qz] = [Math.abs(x) - w + round, Math.abs(y) - h + round, Math.abs(z) - d + round];
        return Math.hypot(Math.max(qx, 0), Math.max(qy, 0), Math.max(qz, 0)) + Math.min(Math.max(qx, qy, qz), 0) - round;
      }),
    };
  }

  if (part.shape === 'ring') {
    const thick = Math.max(0.012, part.r2);
    return {
      ...base,
      centre: part.at,
      reach: part.r + thick,
      distance: local((x, y, z) => Math.hypot(Math.hypot(x, z) - part.r, y) - thick),
    };
  }

  // A drum: r at the bottom, r2 at the top
  const round = Math.min(0.03, h * 0.5, Math.max(part.r, part.r2) * 0.4);
  return {
    ...base,
    centre: part.at,
    reach: Math.hypot(h, Math.max(part.r, part.r2)),
    distance: local((x, y, z) => {
      const r = part.r + (part.r2 - part.r) * clamp((y + h) / (2 * h), 0, 1);
      const slope = Math.hypot(1, (part.r2 - part.r) / (2 * h));
      const a = (Math.hypot(x, z) - r) / slope + round;
      const b = Math.abs(y) - h + round;
      return Math.min(Math.max(a, b), 0) + Math.hypot(Math.max(a, 0), Math.max(b, 0)) - round;
    }),
  };
};

/** How far the clay is from a point. Below zero is inside. */
const field = (lumps: Lump[], x: number, y: number, z: number): number => {
  let d = 1e3;
  for (const l of lumps) {
    const far = Math.hypot(x - l.centre[0], y - l.centre[1], z - l.centre[2]) - l.reach;
    const k = Math.max(l.soft, 0.004);
    if (l.cut) {
      if (far > 0.05 + k) continue;
      const cut = -l.distance(x, y, z);
      const h = clamp(0.5 + (0.5 * (cut - d)) / k, 0, 1);
      d = d + (cut - d) * h + k * h * (1 - h);
      continue;
    }
    if (far > d + k) continue;
    const e = l.distance(x, y, z);
    const h = clamp(0.5 + (0.5 * (d - e)) / k, 0, 1);
    d = d + (e - d) * h - k * h * (1 - h);
  }
  return d;
};

/** The colour and the bone at a point of the surface. */
const paint = (lumps: Lump[], x: number, y: number, z: number): { color: V; bone: number } => {
  let d = 1e3;
  let color: V = lumps[0].color;
  let bone: number = lumps[0].bone;
  for (const l of lumps) {
    const e = l.distance(x, y, z);
    if (l.cut) {
      if (-e > d - 0.02) color = l.color;
      continue;
    }
    const k = Math.max(l.soft, 0.004);
    const joint = clamp(0.5 + (0.5 * (d - e)) / Math.max(k, 0.1), 0, 1);
    // Clays of two colours smear only a little where they meet
    const smear = clamp(0.5 + (0.5 * (d - e)) / Math.max(k * 0.09, 0.012), 0, 1);
    color = [0, 1, 2].map((i) => color[i] + (l.color[i] - color[i]) * smear) as V;
    bone += (l.bone - bone) * joint;
    const h = clamp(0.5 + (0.5 * (d - e)) / k, 0, 1);
    d = d + (e - d) * h - k * h * (1 - h);
  }
  return { color, bone };
};

const EDGES = [0, 1, 0, 2, 0, 4, 1, 3, 1, 5, 2, 3, 2, 6, 3, 7, 4, 5, 4, 6, 5, 7, 6, 7];

/** Surface nets: one point in every cell that the surface goes through. */
const mesh = (lumps: Lump[], cell: number): Pick<Piece, 'position' | 'normal' | 'color' | 'weight' | 'index'> => {
  const solid = lumps.filter((l) => !l.cut);
  const low = [0, 1, 2].map((i) => Math.min(...solid.map((l) => l.centre[i] - l.reach)) - cell * 2.5) as V;
  const high = [0, 1, 2].map((i) => Math.max(...solid.map((l) => l.centre[i] + l.reach)) + cell * 2.5) as V;
  // Nothing goes through the table
  low[1] = Math.max(low[1], -cell * 2.5);
  const BLOCK = 4;
  const [nx, ny, nz] = [0, 1, 2].map((i) => Math.ceil((high[i] - low[i]) / cell / BLOCK) * BLOCK + 1);
  const grid = new Float32Array(nx * ny * nz).fill(1);
  const at = (i: number, j: number, k: number) => i + nx * (j + ny * k);
  const value = (x: number, y: number, z: number) => Math.max(field(lumps, x, y, z), -y);
  const wide = cell * BLOCK * 1.8;

  for (let k = 0; k < nz - 1; k += BLOCK) {
    for (let j = 0; j < ny - 1; j += BLOCK) {
      for (let i = 0; i < nx - 1; i += BLOCK) {
        const half = (cell * BLOCK) / 2;
        const middle = value(low[0] + i * cell + half, low[1] + j * cell + half, low[2] + k * cell + half);
        const near = Math.abs(middle) < wide;
        for (let c = k; c <= k + BLOCK; c++) {
          for (let b = j; b <= j + BLOCK; b++) {
            for (let a = i; a <= i + BLOCK; a++) {
              const n = at(a, b, c);
              if (near) grid[n] = value(low[0] + a * cell, low[1] + b * cell, low[2] + c * cell);
              else if (grid[n] === 1) grid[n] = middle < 0 ? -0.999 : 1;
            }
          }
        }
      }
    }
  }

  const spot = new Int32Array(nx * ny * nz).fill(-1);
  const position: number[] = [];
  const corner = new Float32Array(8);
  for (let k = 0; k < nz - 1; k++) {
    for (let j = 0; j < ny - 1; j++) {
      for (let i = 0; i < nx - 1; i++) {
        let inside = 0;
        for (let c = 0; c < 8; c++) {
          corner[c] = grid[at(i + (c & 1), j + ((c >> 1) & 1), k + (c >> 2))];
          if (corner[c] < 0) inside++;
        }
        if (inside === 0 || inside === 8) continue;
        let [x, y, z, n] = [0, 0, 0, 0];
        for (let e = 0; e < 24; e += 2) {
          const [a, b] = [EDGES[e], EDGES[e + 1]];
          if (corner[a] < 0 === corner[b] < 0) continue;
          const t = corner[a] / (corner[a] - corner[b]);
          x += (a & 1) + ((b & 1) - (a & 1)) * t;
          y += ((a >> 1) & 1) + (((b >> 1) & 1) - ((a >> 1) & 1)) * t;
          z += (a >> 2) + ((b >> 2) - (a >> 2)) * t;
          n++;
        }
        spot[at(i, j, k)] = position.length / 3;
        position.push(low[0] + (i + x / n) * cell, low[1] + (j + y / n) * cell, low[2] + (k + z / n) * cell);
      }
    }
  }

  const index: number[] = [];
  const quad = (a: number, b: number, c: number, d: number, out: boolean) => {
    if (a < 0 || b < 0 || c < 0 || d < 0) return;
    if (out) index.push(a, b, c, a, c, d);
    else index.push(a, c, b, a, d, c);
  };
  for (let k = 1; k < nz - 1; k++) {
    for (let j = 1; j < ny - 1; j++) {
      for (let i = 1; i < nx - 1; i++) {
        const here = grid[at(i, j, k)] < 0;
        if (here !== grid[at(i + 1, j, k)] < 0) quad(spot[at(i, j - 1, k - 1)], spot[at(i, j, k - 1)], spot[at(i, j, k)], spot[at(i, j - 1, k)], here);
        if (here !== grid[at(i, j + 1, k)] < 0) quad(spot[at(i - 1, j, k - 1)], spot[at(i - 1, j, k)], spot[at(i, j, k)], spot[at(i, j, k - 1)], here);
        if (here !== grid[at(i, j, k + 1)] < 0) quad(spot[at(i - 1, j - 1, k)], spot[at(i, j - 1, k)], spot[at(i, j, k)], spot[at(i - 1, j, k)], here);
      }
    }
  }

  const count = position.length / 3;
  const normal = new Float32Array(count * 3);
  const color = new Float32Array(count * 3);
  const weight = new Float32Array(count);
  const e = cell * 0.7;
  for (let v = 0; v < count; v++) {
    const [x, y, z] = [position[v * 3], position[v * 3 + 1], position[v * 3 + 2]];
    const n = [value(x + e, y, z) - value(x - e, y, z), value(x, y + e, z) - value(x, y - e, z), value(x, y, z + e) - value(x, y, z - e)];
    const long = Math.hypot(n[0], n[1], n[2]) || 1;
    const p = paint(lumps, x, y, z);
    for (let i = 0; i < 3; i++) {
      normal[v * 3 + i] = n[i] / long;
      color[v * 3 + i] = p.color[i];
    }
    weight[v] = p.bone;
  }
  return { position: new Float32Array(position), normal, color, weight, index: new Uint32Array(index) };
};

interface Group {
  key: string;
  limb: Piece['limb'];
  side: number;
  detail: boolean;
  parts: Part[];
}

const limbOf = (part: Part): Piece['limb'] => (part.on === 'arm' || part.on === 'forearm' ? 'arm' : part.on === 'leg' ? 'leg' : part.on === 'tail' ? 'tail' : 'trunk');

const middleOf = (part: Part): V => (part.shape === 'roll' && part.points.length > 0 ? part.points[0] : part.at);

/** Which parts are moulded together. An arm is a piece of its own, or it would stick to the body when it moves. */
export const groups = (parts: Part[]): Group[] => {
  const found = new Map<string, Group>();
  const put = (part: Part) => {
    const limb = limbOf(part);
    const side = limb === 'arm' || limb === 'leg' ? (middleOf(part)[0] < 0 ? -1 : 1) : 0;
    const detail = part.soft === 0 && !part.cut;
    const key = `${limb}${side}${detail ? 'd' : ''}`;
    const group = found.get(key) ?? { key, limb, side, detail, parts: [] };
    group.parts.push(part);
    found.set(key, group);
  };
  for (const part of parts) {
    put(part);
    if (part.mirror) put(mirrored(part));
  }
  return [...found.values()].filter((g) => g.parts.some((p) => !p.cut));
};

export const mould = (group: Group): Piece => {
  const lumps = group.parts.map(lump);
  const { key, limb, side, detail } = group;
  return { key, limb, side, detail, ...mesh(lumps, detail ? 0.0145 : limb === 'trunk' ? 0.021 : 0.017) };
};

/** Where an eye or the mouth sits: straight back from the front until the clay begins. */
export const spots = (parts: Part[], face: Face): { eyes: Spot[]; mouth: Spot; grid: Float32Array; columns: number; rows: number } => {
  const all = groups(parts);
  const lumps = all.filter((g) => g.limb === 'trunk').flatMap((g) => g.parts.filter((p) => p.soft > 0 || p.cut || g.detail === false).map(lump));
  const find = (x: number, y: number): V => {
    for (let step = 0; step < 12; step++) {
      const px = x * (1 - step / 12);
      let z = 2;
      for (let i = 0; i < 90 && z > -1.5; i++) {
        const d = lumps.length > 0 ? field(lumps, px, y, z) : 1;
        if (d < 0.003) return [px, y, z];
        z -= Math.max(0.004, d * 0.8);
      }
    }
    return [x, y, 0.3];
  };
  const spot = (x: number, y: number): Spot => {
    const at = find(x, y);
    const e = 0.02;
    const n = [0, 1, 2].map((i) => {
      const [a, b] = [[...at], [...at]];
      a[i] += e;
      b[i] -= e;
      return lumps.length > 0 ? field(lumps, a[0], a[1], a[2]) - field(lumps, b[0], b[1], b[2]) : i === 2 ? 1 : 0;
    });
    const long = Math.hypot(n[0], n[1], n[2]) || 1;
    const skin = lumps.length > 0 ? paint(lumps, at[0], at[1], at[2]) : { bone: 0, color: [0.5, 0.3, 0.2] as V };
    return { at, out: [n[0] / long, n[1] / long, n[2] / long], onHead: skin.bone > 0.5, color: skin.color };
  };
  const { count, y, gap, size } = face.eyes;
  const eyes = Array.from({ length: count }, (_, i) => spot((i - (count - 1) / 2) * gap, y + (count === 3 && i === 1 ? size * 0.7 : 0)));
  // The mouth is a sheet that lies on the clay, so it follows a snout as well as a flat face
  const [columns, rows] = [19, 13];
  const [wide, tall] = [face.mouth.width * 1.3, face.mouth.width * 1.1];
  const grid = new Float32Array(columns * rows * 3);
  for (let r = 0; r < rows; r++) {
    for (let c = 0; c < columns; c++) {
      const p = find((c / (columns - 1) - 0.5) * wide, face.mouth.y + (0.5 - r / (rows - 1)) * tall);
      grid.set(p, (r * columns + c) * 3);
    }
  }
  return { eyes, mouth: spot(0, face.mouth.y), grid, columns, rows };
};

/** Where the bones turn. */
export const joints = (parts: Part[]): Joints => {
  const all = groups(parts);
  const lumpsOf = (on: Part['on']) => all.flatMap((g) => g.parts.filter((p) => p.on === on && !p.cut).map((p) => ({ part: p, side: g.side, lump: lump(p) })));
  const body = lumpsOf('body');
  const head = lumpsOf('head');
  const every = all.flatMap((g) => g.parts.filter((p) => !p.cut).map(lump));
  const low = (l: Lump) => l.centre[1] - l.reach;
  const big = head.length > 0 ? head.reduce((a, b) => (b.lump.reach > a.lump.reach ? b : a)) : null;
  const hipY = body.length > 0 ? Math.max(0, Math.min(...body.map((b) => low(b.lump)))) : 0;
  const arms = [1, -1].flatMap((side) => {
    const upper = lumpsOf('arm').find((a) => a.side === side)?.part;
    const lower = lumpsOf('forearm').find((a) => a.side === side)?.part;
    const first = upper ?? lower;
    if (!first) return [];
    const shoulder = middleOf(first);
    return [{ side, shoulder, elbow: lower ? middleOf(lower) : (first.points[first.points.length - 1] ?? shoulder) }];
  });
  const legs = [1, -1].flatMap((side) => {
    const leg = lumpsOf('leg').find((a) => a.side === side)?.part;
    return leg ? [{ side, hip: middleOf(leg) }] : [];
  });
  const tail = lumpsOf('tail')[0]?.part;
  return {
    hip: [0, hipY, 0],
    neck: big ? [big.lump.centre[0], Math.max(hipY, low(big.lump) + big.lump.reach * 0.25), big.lump.centre[2]] : [0, hipY, 0],
    arms,
    legs,
    tail: tail ? middleOf(tail) : null,
    top: every.length > 0 ? Math.max(...every.map((l) => l.centre[1] + l.reach)) : 1,
    width: every.length > 0 ? Math.max(...every.map((l) => Math.abs(l.centre[0]) + l.reach)) * 2 : 1,
  };
};
