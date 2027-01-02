// Makes public/world/land.bin from public/world/world.json. Run it after moving an island, an airfield or a town:
//   node scripts/make-land.mjs
// The file is a square of heights, seen from above, north at the top: 1025 x 1025 uint16, little-endian,
// one every 16 metres, as (metres above the sea + 60) * 40.
import { readFileSync, writeFileSync } from 'node:fs';

const SIZE = 1025;
const CELL = 16;
const HALF = ((SIZE - 1) * CELL) / 2;
const folder = new URL('../public/world/', import.meta.url);
const world = JSON.parse(readFileSync(new URL('world.json', folder), 'utf8'));

function random(seed) {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const next = random(20);
const grid = Float32Array.from({ length: 256 * 256 }, () => next());
const cell = (i, j) => grid[(j & 255) * 256 + (i & 255)];
const fade = (t) => t * t * t * (t * (t * 6 - 15) + 10);
function noise(x, y) {
  const i = Math.floor(x);
  const j = Math.floor(y);
  const a = fade(x - i);
  const b = fade(y - j);
  return (cell(i, j) * (1 - a) + cell(i + 1, j) * a) * (1 - b) + (cell(i, j + 1) * (1 - a) + cell(i + 1, j + 1) * a) * b;
}
function rough(x, y, octaves) {
  let sum = 0;
  let size = 0.5;
  for (let i = 0; i < octaves; i++) {
    sum += noise(x, y) * size;
    [x, y] = [x * 1.62 + y * 1.18 + 5.3, y * 1.62 - x * 1.18 + 9.1];
    size *= 0.5;
  }
  return sum;
}
const ridges = (x, y) => {
  let sum = 0;
  let size = 0.55;
  let weight = 1;
  for (let i = 0; i < 6; i++) {
    const n = (1 - Math.abs(noise(x, y) * 2 - 1)) ** 2 * weight;
    weight = Math.min(1, n * 1.7);
    sum += n * size;
    [x, y] = [x * 1.66 + y * 1.12 + 3.7, y * 1.66 - x * 1.12 + 1.9];
    size *= 0.48;
  }
  return sum;
};
const smooth = (a, b, x) => {
  const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
  return t * t * (3 - 2 * t);
};

// Small islets and skerries between the islands that have a place in world.json
const islets = [];
while (islets.length < 110) {
  const [x, z] = [(next() - 0.5) * 14600, (next() - 0.5) * 14600];
  const near = world.airfields.some((a) => Math.hypot(a.x - x, a.z - z) < 1500);
  if (!near && noise(x / 1900 + 40, z / 1900) > 0.42) islets.push({ x, z, rx: 40 + next() ** 2 * 260, rz: 40 + next() ** 2 * 170, turn: next() * 180, height: 6 + next() ** 2 * 46 });
}

const mountain = world.places.find((p) => p.kind === 'mountain');

function wild(x, z) {
  // The coasts wind because the place that is looked up is moved a little
  const wx = x + (rough(x / 620, z / 620, 4) - 0.47) * 900 + (rough(x / 150 + 7, z / 150, 3) - 0.44) * 130;
  const wz = z + (rough(x / 620 + 31, z / 620 + 17, 4) - 0.47) * 900 + (rough(x / 150, z / 150 + 23, 3) - 0.44) * 130;
  let height = -55;
  for (const [list, bend] of [[world.islands, 1], [islets, 0.18]]) {
    for (const island of list) {
      const dx = x + (wx - x) * bend - island.x;
      const dz = z + (wz - z) * bend - island.z;
      if (Math.abs(dx) > 4200 || Math.abs(dz) > 4200) continue;
      const a = (island.turn * Math.PI) / 180;
      const far = Math.hypot((dx * Math.cos(a) + dz * Math.sin(a)) / island.rx, (dz * Math.cos(a) - dx * Math.sin(a)) / island.rz);
      // Bays and headlands on the large islands, crumbled edges on the small ones
      const inside = 1 - far - (bend === 1 ? (rough(x / 520 + 60, z / 520 + 8, 4) - 0.36) * 1.15 : (rough(x / 70, z / 70 + 50, 3) - 0.4) * 1.3);
      const hills = 0.35 + 0.95 * rough(x / 430 + 3, z / 430 + 11, 5);
      const own = inside > 0 ? 3 + (island.height - 3) * inside ** 0.85 * hills : Math.max(-55, inside * 120);
      height = Math.max(height, own);
    }
  }
  const peak = Math.hypot(x - mountain.x, z - mountain.z);
  if (peak < 2600 && height > 0) {
    const slope = 1 - peak / 2600;
    height += slope ** 1.75 * mountain.height * (0.42 + 0.72 * ridges(x / 1150 + 9.4, z / 1150 + 2.2)) * smooth(0, 40, height);
  }
  return height;
}

/** Level ground for a runway, with room on both sides and a gentle way up to the land around it. */
function levelled(x, z, height) {
  for (const a of world.airfields) {
    const turn = (a.heading * Math.PI) / 180;
    const along = (x - a.x) * Math.sin(turn) - (z - a.z) * Math.cos(turn);
    const across = (x - a.x) * Math.cos(turn) + (z - a.z) * Math.sin(turn);
    const far = Math.hypot(Math.max(0, Math.abs(along) - a.length / 2 - 60), Math.max(0, Math.abs(across) - 90));
    height = a.height + (height - a.height) * smooth(0, 420, far);
    // Nothing stands in the way of somebody who comes in low
    const cone = Math.abs(along) - a.length / 2;
    const above = height - (a.height + Math.max(0, cone) * 0.045);
    if (cone > 0 && above > 0) height -= above * (1 - smooth(900, 1700, cone)) * (1 - smooth(70 + cone * 0.12, 260 + cone * 0.3, Math.abs(across)));
  }
  for (const p of world.places) {
    const far = Math.hypot(x - p.x, z - p.z);
    if (p.kind === 'town') height += (Math.max(p.height * 0.45, Math.min(height, p.height + 26)) - height) * (height > -8 ? 1 - smooth(p.size * 0.75, p.size * 2, far) : 0);
    if (['lighthouse', 'castle'].includes(p.kind)) height += (p.height - height) * (1 - smooth(p.size * 0.35, p.size * 1.6, far));
    if (p.kind === 'stacks') for (const [dx, dz, r, h] of [[-60, 0, 44, 96], [55, 30, 36, 74]]) height = Math.max(height, h - (Math.max(0, Math.hypot(x - p.x - dx, z - p.z - dz) - r) * 6));
  }
  return height;
}

const data = Buffer.alloc(SIZE * SIZE * 2);
let highest = 0;
let land = 0;
for (let j = 0; j < SIZE; j++) {
  for (let i = 0; i < SIZE; i++) {
    const x = i * CELL - HALF;
    const z = j * CELL - HALF;
    const height = Math.max(-55, levelled(x, z, wild(x, z)));
    highest = Math.max(highest, height);
    if (height > 0) land++;
    data.writeUInt16LE(Math.round((height + 60) * 40), (j * SIZE + i) * 2);
  }
}
writeFileSync(new URL('land.bin', folder), data);
console.log(`Highest ${highest.toFixed(0)} m, land ${((land / SIZE / SIZE) * 100).toFixed(1)} %`);
for (const p of [...world.airfields, ...world.places]) {
  const i = Math.round((p.x + HALF) / CELL);
  const j = Math.round((p.z + HALF) / CELL);
  console.log(p.id, (data.readUInt16LE((j * SIZE + i) * 2) / 40 - 60).toFixed(0));
}
