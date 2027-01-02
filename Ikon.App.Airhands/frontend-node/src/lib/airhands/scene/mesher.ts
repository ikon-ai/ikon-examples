import { edgeTable, triTable } from 'three/addons/objects/MarchingCubes.js';
import { FIELD_LEVEL, FIELD_REACH } from '../rules/lump';

/** The skin of a lump, as triangles. The arrays are reused, and only the first `count` corners are valid. */
export interface Skin {
  positions: Float32Array;
  normals: Float32Array;
  /** How hot the glass is at each corner, 0 to 1. */
  heats: Float32Array;
  count: number;
}

// The two corners of each of a cube's twelve edges, as steps in x, y and z, in the order of three's tables
const EDGES = [
  [0, 0, 0, 1, 0, 0], [1, 0, 0, 1, 1, 0], [0, 1, 0, 1, 1, 0], [0, 0, 0, 0, 1, 0],
  [0, 0, 1, 1, 0, 1], [1, 0, 1, 1, 1, 1], [0, 1, 1, 1, 1, 1], [0, 0, 1, 0, 1, 1],
  [0, 0, 0, 0, 0, 1], [1, 0, 0, 1, 0, 1], [1, 1, 0, 1, 1, 1], [0, 1, 0, 0, 1, 1],
];

/**
 * Draws a skin around grains of glass: every grain adds to a field around it, and the skin is where the field has a certain level.
 * rules/lump.js measures the volume from the same field.
 */
export class Mesher {
  private field = new Float32Array(0);
  private warm = new Float32Array(0);
  private skin: Skin = { positions: new Float32Array(3 * 30000), normals: new Float32Array(3 * 30000), heats: new Float32Array(30000), count: 0 };
  private readonly edgeX = new Float32Array(12);
  private readonly edgeY = new Float32Array(12);
  private readonly edgeZ = new Float32Array(12);
  private readonly edgeNX = new Float32Array(12);
  private readonly edgeNY = new Float32Array(12);
  private readonly edgeNZ = new Float32Array(12);
  private readonly edgeH = new Float32Array(12);

  /** @param budget The most cells the field may have. A lump that is drawn out gets larger cells instead of more. */
  constructor(private readonly budget: number) {}

  build(x: ArrayLike<number>, y: ArrayLike<number>, z: ArrayLike<number>, heat: ArrayLike<number>, n: number): Skin {
    const h = FIELD_REACH;
    let [x0, y0, z0, x1, y1, z1] = [1e9, 1e9, 1e9, -1e9, -1e9, -1e9];
    for (let i = 0; i < n; i++) {
      if (x[i] < x0) x0 = x[i];
      if (x[i] > x1) x1 = x[i];
      if (y[i] < y0) y0 = y[i];
      if (y[i] > y1) y1 = y[i];
      if (z[i] < z0) z0 = z[i];
      if (z[i] > z1) z1 = z[i];
    }
    let cell = 0.042;
    const size = () => (Math.ceil((x1 - x0 + 2 * h) / cell) + 4) * (Math.ceil((y1 - y0 + 2 * h) / cell) + 4) * (Math.ceil((z1 - z0 + 2 * h) / cell) + 4);
    while (size() > this.budget) cell *= 1.08;
    // Two empty cells around everything, so that the slope of the field can be read at every corner
    const ox = x0 - h - 2 * cell;
    const oy = y0 - h - 2 * cell;
    const oz = z0 - h - 2 * cell;
    const nx = Math.ceil((x1 - x0 + 2 * h) / cell) + 4;
    const ny = Math.ceil((y1 - y0 + 2 * h) / cell) + 4;
    const nz = Math.ceil((z1 - z0 + 2 * h) / cell) + 4;
    const total = nx * ny * nz;
    if (this.field.length < total) {
      this.field = new Float32Array(total);
      this.warm = new Float32Array(total);
    } else {
      this.field.fill(0, 0, total);
      this.warm.fill(0, 0, total);
    }
    const { field, warm } = this;
    const reach = Math.ceil(h / cell);
    const h2 = h * h;
    for (let i = 0; i < n; i++) {
      const cx = Math.round((x[i] - ox) / cell);
      const cy = Math.round((y[i] - oy) / cell);
      const cz = Math.round((z[i] - oz) / cell);
      const hot = heat[i];
      for (let gz = Math.max(0, cz - reach); gz <= Math.min(nz - 1, cz + reach); gz++) {
        const dz = oz + gz * cell - z[i];
        for (let gy = Math.max(0, cy - reach); gy <= Math.min(ny - 1, cy + reach); gy++) {
          const dy = oy + gy * cell - y[i];
          const dyz = dy * dy + dz * dz;
          if (dyz >= h2) continue;
          const row = (gz * ny + gy) * nx;
          for (let gx = Math.max(0, cx - reach); gx <= Math.min(nx - 1, cx + reach); gx++) {
            const dx = ox + gx * cell - x[i];
            const q = (dx * dx + dyz) / h2;
            if (q >= 1) continue;
            const w = (1 - q) * (1 - q) * (1 - q);
            field[row + gx] += w;
            warm[row + gx] += w * hot;
          }
        }
      }
    }

    let { positions, normals, heats } = this.skin;
    let count = 0;
    const level = FIELD_LEVEL;
    const zd = nx * ny;
    const { edgeX, edgeY, edgeZ, edgeNX, edgeNY, edgeNZ, edgeH } = this;
    for (let gz = 1; gz < nz - 2; gz++) {
      for (let gy = 1; gy < ny - 2; gy++) {
        let q = (gz * ny + gy) * nx + 1;
        for (let gx = 1; gx < nx - 2; gx++, q++) {
          const f0 = field[q];
          const f1 = field[q + 1];
          const f2 = field[q + nx];
          const f3 = field[q + nx + 1];
          const f4 = field[q + zd];
          const f5 = field[q + zd + 1];
          const f6 = field[q + zd + nx];
          const f7 = field[q + zd + nx + 1];
          let cube = 0;
          if (f0 < level) cube |= 1;
          if (f1 < level) cube |= 2;
          if (f2 < level) cube |= 8;
          if (f3 < level) cube |= 4;
          if (f4 < level) cube |= 16;
          if (f5 < level) cube |= 32;
          if (f6 < level) cube |= 128;
          if (f7 < level) cube |= 64;
          const bits = edgeTable[cube];
          if (bits === 0) continue;
          for (let e = 0; e < 12; e++) {
            if (!(bits & (1 << e))) continue;
            const edge = EDGES[e];
            const a = q + edge[0] + edge[1] * nx + edge[2] * zd;
            const b = q + edge[3] + edge[4] * nx + edge[5] * zd;
            const fa = field[a];
            const fb = field[b];
            const t = (level - fa) / (fb - fa);
            edgeX[e] = ox + (gx + edge[0] + (edge[3] - edge[0]) * t) * cell;
            edgeY[e] = oy + (gy + edge[1] + (edge[4] - edge[1]) * t) * cell;
            edgeZ[e] = oz + (gz + edge[2] + (edge[5] - edge[2]) * t) * cell;
            // The skin faces the way the field falls
            const ax = field[a - 1] - field[a + 1];
            const ay = field[a - nx] - field[a + nx];
            const az = field[a - zd] - field[a + zd];
            const bx = field[b - 1] - field[b + 1];
            const by = field[b - nx] - field[b + nx];
            const bz = field[b - zd] - field[b + zd];
            const mx = ax + (bx - ax) * t;
            const my = ay + (by - ay) * t;
            const mz = az + (bz - az) * t;
            const long = Math.sqrt(mx * mx + my * my + mz * mz) || 1;
            edgeNX[e] = mx / long;
            edgeNY[e] = my / long;
            edgeNZ[e] = mz / long;
            edgeH[e] = (warm[a] + (warm[b] - warm[a]) * t) / level;
          }
          if (count + 15 > heats.length) {
            const grow = <T extends Float32Array>(old: T, per: number) => {
              const next = new Float32Array(old.length * 2);
              next.set(old.subarray(0, count * per));
              return next;
            };
            positions = grow(positions, 3);
            normals = grow(normals, 3);
            heats = grow(heats, 1);
          }
          for (let k = cube << 4; triTable[k] !== -1; k++) {
            const e = triTable[k];
            positions[count * 3] = edgeX[e];
            positions[count * 3 + 1] = edgeY[e];
            positions[count * 3 + 2] = edgeZ[e];
            normals[count * 3] = edgeNX[e];
            normals[count * 3 + 1] = edgeNY[e];
            normals[count * 3 + 2] = edgeNZ[e];
            heats[count] = edgeH[e] > 1 ? 1 : edgeH[e];
            count++;
          }
        }
      }
    }
    this.skin = { positions, normals, heats, count };
    return this.skin;
  }
}
