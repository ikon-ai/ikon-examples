import * as THREE from 'three';
import { FATE } from '../day';
import { GLOW, Kit, PAINT, sign } from '../kit';
import { AWNINGS, isEdible, type Look, TAU, WALLS } from '../look';
import { rows } from './groups';
import { type Premises, snake, type Spot } from './plan';

/** The room is cut open towards the viewer. It stands between these. */
const ROOM = { left: -6.4, right: 6.2, back: -6.6, front: -0.2, high: 3.1 };
const WIDE = ROOM.right - ROOM.left;
const DEEP = ROOM.front - ROOM.back;

/** The floor and the two walls behind, with a sign over them. */
function shell(kit: Kit, glow: Kit, look: Look, floor: string, boards: boolean) {
  const color = AWNINGS[look.awning];
  const wall = WALLS[look.wall];
  const midX = (ROOM.left + ROOM.right) / 2;
  const midZ = (ROOM.back + ROOM.front) / 2;
  kit.block(WIDE + 0.3, 0.12, DEEP + 0.3, '#8D7B6B', midX, 0, midZ, {}, 0.02);
  const planks = boards ? 13 : 1;
  for (let i = 0; i < planks; i++) kit.block(WIDE - 0.02, 0.04, DEEP / planks - 0.02, i % 2 ? floor : new THREE.Color(floor).multiplyScalar(0.94), midX, 0.11, ROOM.back + (DEEP / planks) * (i + 0.5), {}, 0);
  kit.block(WIDE + 0.2, ROOM.high, 0.18, wall, midX, 0.1, ROOM.back, {}, 0.04).block(0.18, ROOM.high, DEEP, wall, ROOM.left, 0.1, midZ, {}, 0.04);
  kit.block(WIDE + 0.32, 0.12, 0.3, color, midX, ROOM.high + 0.08, ROOM.back).block(0.3, 0.12, DEEP + 0.12, color, ROOM.left, ROOM.high + 0.08, midZ);
  kit.block(WIDE, 0.85, 0.05, color, midX, 0.14, ROOM.back + 0.11, {}, 0.01).block(0.05, 0.85, DEEP - 0.1, color, ROOM.left + 0.11, 0.14, midZ, {}, 0.01);
  // A low part of the right wall, so that nobody walks through it
  kit.block(0.18, 0.62, DEEP, wall, ROOM.right, 0.1, midZ, {}, 0.04).block(0.24, 0.08, DEEP + 0.1, color, ROOM.right, 0.72, midZ);
  for (const x of [-3.4, 0.2, 3.7]) {
    kit.post(0.012, 0.012, 0.75, '#4C4A46', x, 2.75, -3.2, 6).add(new THREE.ConeGeometry(0.3, 0.26, 18, 1, true), color, [x, 2.68, -3.2]);
    glow.ball(0.13, '#ffffff', x, 2.58, -3.2);
  }
}

function plant(kit: Kit, x: number, z: number, size = 1) {
  kit.post(0.24 * size, 0.18 * size, 0.42 * size, '#D98A5B', x, 0.14, z, 14);
  for (let i = 0; i < 7; i++) kit.ball(0.2 * size, i % 2 ? '#5E9145' : '#7FB256', x + Math.cos(i) * 0.17 * size, (0.8 + (i % 3) * 0.2) * size, z + Math.sin(i * 1.7) * 0.17 * size, [0.8, 1.3, 0.8], 8);
}

function windowOn(kit: Kit, glow: Kit, x: number) {
  kit.block(1.5, 1.35, 0.06, '#FFFDF6', x, 1.35, ROOM.back + 0.1, {}, 0.02);
  glow.block(1.3, 1.15, 0.05, '#CFE8EE', x, 1.45, ROOM.back + 0.13, {}, 0.02);
  kit.block(0.05, 1.15, 0.07, '#FFFDF6', x, 1.45, ROOM.back + 0.14, {}, 0).block(1.3, 0.05, 0.07, '#FFFDF6', x, 2, ROOM.back + 0.14, {}, 0);
}

function finish(kit: Kit, glow: Kit, look: Look): THREE.Group {
  const group = new THREE.Group();
  group.add(kit.mesh());
  const lamps = glow.mesh(GLOW);
  lamps.castShadow = false;
  group.add(lamps);
  const board = sign(look.name, 4.6, 0.85, AWNINGS[look.awning], '#FFFDF6');
  board.position.set((ROOM.left + ROOM.right) / 2, ROOM.high + 0.66, ROOM.back + 0.1);
  group.add(board);
  const plate = new Kit().block(4.8, 1, 0.1, AWNINGS[look.awning], (ROOM.left + ROOM.right) / 2, ROOM.high + 0.16, ROOM.back + 0.03).mesh();
  group.add(plate);
  return group;
}

const F = 0.15;

/** A cafe, a bakery or a shop: a counter at the left, tables at the right, and the line out of the door. */
export function shop(look: Look, servers: number, seats: number): Premises {
  const kit = new Kit();
  const glow = new Kit();
  const color = AWNINGS[look.awning];
  shell(kit, glow, look, '#D9B07C', true);
  windowOn(kit, glow, 2.2);
  windowOn(kit, glow, 4.6);
  const open = Math.min(servers, 5);
  const deep = Math.max(2.6, open * 0.95 + 0.7);
  const middle = -3.5;
  const x = -4.05;
  kit.block(0.8, 0.95, deep, color, x, F, middle, {}, 0.05).block(1, 0.09, deep + 0.2, '#FFFDF6', x, F + 0.95, middle);
  const hasFood = isEdible(look.goods);
  if (hasFood) kit.block(0.55, 0.42, 0.95, '#DDF0F2', x, F + 1.04, middle - deep / 2 + 0.55, {}, 0.04);
  else kit.block(0.42, 0.3, 0.42, '#4C4A46', x, F + 1.04, middle - deep / 2 + 0.55, {}, 0.05);
  for (let i = 0; hasFood && i < 4; i++) kit.ball(0.1, ['#D9A05B', '#8A4B32', '#F7B8C4', '#E0A861'][i], x, F + 1.18, middle - deep / 2 + 0.25 + i * 0.2, [1, 0.8, 1], 8);
  for (const y of [1.2, 1.85]) {
    kit.block(0.35, 0.06, deep + 1, '#B9824F', ROOM.left + 0.32, y, middle);
    for (let i = 0; !hasFood && i < 7; i++) kit.block(0.24, 0.26 + ((i * 5) % 4) * 0.06, 0.3, ['#F2B233', '#2C6FB3', '#D9577E', '#A9C96B', '#C68B4E'][(i + (y > 1.5 ? 2 : 0)) % 5], ROOM.left + 0.32, y + 0.06, middle - deep / 2 - 0.25 + i * ((deep + 0.5) / 6), {}, 0.03);
    for (let i = 0; hasFood && i < 9; i++) kit.post(0.09, 0.08, 0.2 + ((i * 7) % 5) * 0.04, ['#FFFFFF', '#F2B233', '#2F8F6B', '#D9577E', '#CFE3EA'][i % 5], ROOM.left + 0.32, y + 0.05, middle - deep / 2 - 0.3 + i * ((deep + 0.6) / 8), 10);
  }
  // A table is for four. Many seats are at more and smaller tables
  const tables = Math.min(12, Math.ceil(Math.max(seats, 0) / 4));
  const columns = tables > 6 ? 4 : 3;
  const at = (t: number) => ({ x: -0.75 + (t % columns) * (6 / columns) + 0.55, z: -5.55 + Math.floor(t / columns) * 1.95 });
  for (let t = 0; t < tables; t++) {
    const { x: tx, z } = at(t);
    kit.post(0.46, 0.46, 0.06, '#FFFDF6', tx, F + 0.6, z, 22).post(0.05, 0.05, 0.6, '#4C4A46', tx, F, z).post(0.22, 0.24, 0.04, '#4C4A46', tx, F, z).post(0.05, 0.04, 0.12, '#D9577E', tx, F + 0.66, z, 10);
    for (let s = 0; s < 4; s++) {
      const a = (s / 4) * TAU + 0.78;
      kit.post(0.18, 0.16, 0.38, '#C68B4E', tx + Math.cos(a) * 0.72, F, z + Math.sin(a) * 0.72, 12);
    }
  }
  if (tables === 0) {
    for (const z of [-5.2, -3.3]) {
      kit.block(3.6, 0.7, 0.8, '#C68B4E', 2.6, F, z).block(3.7, 0.08, 0.9, '#FFFDF6', 2.6, F + 0.7, z);
      for (let i = 0; i < 7; i++) kit.block(0.34, 0.2 + ((i * 5) % 4) * 0.07, 0.34, ['#F2B233', '#2C6FB3', '#D9577E', '#A9C96B'][i % 4], 1.15 + i * 0.48, F + 0.78, z);
    }
  }
  plant(kit, 5.5, -6, 1.15);
  plant(kit, -5.8, -0.8, 0.9);
  const spot = (n: number): Spot => ({ x: x + 0.95, z: middle + (n - (open - 1) / 2) * 0.95, yaw: -Math.PI / 2, y: F });
  const out = snake({ x: -2.1, z: 0.75, yaw: 0 }, 9, 0.62, 0.74, 1);
  const inside = 4;
  return {
    group: finish(kit, glow, look),
    line: (n) => (n < inside ? { x: -2.25, z: -2.35 + n * 0.68, yaw: Math.PI, y: F } : out(n - inside)),
    served: (s) => spot(s % open),
    staff: (s) => ({ x: x - 0.85 - Math.floor(s / open) * 0.6, z: middle + ((s % open) - (open - 1) / 2) * 0.95, yaw: Math.PI / 2, y: F }),
    place: (n) => {
      const t = at(Math.floor(n / 4) % Math.max(1, tables));
      const a = ((n % 4) / 4) * TAU + 0.78;
      return { x: t.x + Math.cos(a) * 0.72, z: t.z + Math.sin(a) * 0.72, yaw: Math.atan2(-Math.cos(a), -Math.sin(a)), y: F };
    },
    rest: 1,
  };
}

/** Where people are treated, one by one: a barber's chairs before mirrors or else couches, and a bench to wait on. */
export function salon(look: Look, servers: number): Premises {
  const kit = new Kit();
  const glow = new Kit();
  const color = AWNINGS[look.awning];
  shell(kit, glow, look, '#E9DFCF', false);
  for (let i = 0; i < 9; i++) for (let k = 0; k < 5; k++) if ((i + k) % 2) kit.block(WIDE / 9, 0.02, DEEP / 5, '#CFC3B2', ROOM.left + (WIDE / 9) * (i + 0.5), 0.145, ROOM.back + (DEEP / 5) * (k + 0.5), {}, 0);
  const isBarber = look.goods === 'Haircut';
  const chairs = Math.min(servers, 6);
  const gap = Math.min(2.3, 9.5 / chairs);
  const at = (n: number) => -0.6 + ((n % chairs) - (chairs - 1) / 2) * gap;
  for (let i = 0; i < chairs; i++) {
    const x = at(i);
    if (!isBarber) {
      const wide = Math.min(0.85, gap * 0.6);
      kit.block(wide, 0.18, 1.9, color, x, F + 0.42, -4.5, {}, 0.07).block(wide * 0.7, 0.12, 0.34, '#FFFDF6', x, F + 0.58, -5.2, {}, 0.05);
      for (const s of [-1, 1]) for (const z of [-5.2, -3.8]) kit.block(0.07, 0.42, 0.07, '#8A5D36', x + s * (wide / 2 - 0.08), F, z);
      kit.block(1.1, 0.08, 0.36, '#B9824F', x, 1.7, ROOM.back + 0.3);
      for (let k = 0; k < 4; k++) kit.block(0.17, 0.12 + (k % 2) * 0.07, 0.24, ['#FFFDF6', color, '#CFE3EA', '#F3E2A6'][k], x - 0.38 + k * 0.25, 1.78, ROOM.back + 0.3, {}, 0.03);
      continue;
    }
    kit.block(1.25, 1.6, 0.08, '#B9824F', x, 1.15, ROOM.back + 0.13, {}, 0.05);
    kit.block(1.08, 1.42, 0.05, '#DDF0F2', x, 1.24, ROOM.back + 0.17, {}, 0.02);
    glow.block(1.08, 0.08, 0.1, '#ffffff', x, 2.8, ROOM.back + 0.2);
    kit.block(1.3, 0.08, 0.42, '#FFFDF6', x, 0.98, ROOM.back + 0.36);
    for (let k = 0; k < 3; k++) kit.post(0.05, 0.05, 0.22, ['#D9577E', '#2C6FB3', '#F2B233'][k], x + 0.3 + k * 0.13, 1.06, ROOM.back + 0.36, 10);
    kit.post(0.34, 0.38, 0.07, '#7A8794', x, F, -4.6, 20).post(0.09, 0.09, 0.32, '#7A8794', x, F, -4.6).block(0.72, 0.16, 0.66, color, x, F + 0.32, -4.6, {}, 0.07).block(0.7, 0.72, 0.14, color, x, F + 0.42, -4.24, { x: 0.1 }, 0.06);
    for (const s of [-0.36, 0.36]) kit.block(0.09, 0.09, 0.5, '#4C4A46', x + s, F + 0.62, -4.62);
  }
  kit.block(4, 0.12, 0.6, '#C68B4E', 2.7, F + 0.36, -1.35);
  for (const x of [1, 2.7, 4.4]) kit.block(0.1, 0.36, 0.5, '#4C4A46', x, F, -1.35);
  // The striped pole at the door
  for (let i = 0; isBarber && i < 6; i++) kit.post(0.13, 0.13, 0.2, ['#E4512A', '#FFFFFF', '#2C6FB3'][i % 3], ROOM.right, 1.3 + i * 0.2, ROOM.front + 0.1, 16);
  if (isBarber) kit.post(0.05, 0.05, 1.3, '#4C4A46', ROOM.right, 0, ROOM.front + 0.1).ball(0.16, '#F2B233', ROOM.right, 2.62, ROOM.front + 0.1);
  plant(kit, 5.5, -6, 1.2);
  const bench = 5;
  const out = snake({ x: 1.1, z: 0.9, yaw: 0 }, 9, 0.62, 0.74, 1);
  return {
    group: finish(kit, glow, look),
    line: (n) => (n < bench ? { x: 1.1 + n * 0.8, z: -1.4, yaw: 0, y: F + 0.1 } : out(n - bench)),
    served: (s) => (isBarber ? { x: at(s), z: -4.62, yaw: Math.PI, y: F + 0.12 } : { x: at(s), z: -3.85, yaw: 0, y: F + 0.55 }),
    servedRest: isBarber ? 1 : 2,
    staff: (s) => ({ x: at(s) + (s < chairs ? 0.62 : 0.2), z: s < chairs ? -4.05 : -2.6, yaw: s < chairs ? Math.PI + 0.7 : 0, y: F }),
    place: (n) => ({ x: 1.1 + (n % bench) * 0.8, z: -1.4, yaw: 0, y: F + 0.1 }),
    rest: 1,
  };
}

/** A room with a stage: a talk, a show, a film. */
export function hall(look: Look, places: number): Premises {
  const kit = new Kit();
  const glow = new Kit();
  shell(kit, glow, look, '#C9A06B', true);
  const room = rows(kit, look, places, F, ROOM.back);
  return {
    group: finish(kit, glow, look),
    line: (n) => ({ x: -3 + (n % 9) * 0.7, z: 0.9 + Math.floor(n / 9) * 0.7, yaw: Math.PI }),
    served: () => ({ x: 0, z: -1, yaw: Math.PI, y: F }),
    ...room,
  };
}

/** A room for a group: a mat for each place when they move, or else a table. */
export function studio(look: Look, places: number): Premises {
  const kit = new Kit();
  const glow = new Kit();
  shell(kit, glow, look, '#E3C08D', true);
  for (const x of [-4.4, -1.6, 1.2, 4]) windowOn(kit, glow, x);
  const shown = Math.min(places, 40);
  const columns = Math.max(3, Math.ceil(Math.sqrt(shown * 1.9)));
  const rows = Math.ceil(shown / columns);
  const gapX = Math.min(1.7, 10.4 / columns);
  const gapZ = Math.min(1.75, 4.4 / rows);
  const at = (n: number) => ({ x: ((n % columns) - (columns - 1) / 2) * gapX - 0.1, z: -1 - (rows - 1 - Math.floor((n % shown) / columns)) * gapZ });
  const hasMats = look.goods === 'Mat';
  for (let n = 0; n < shown; n++) {
    const { x, z } = at(n);
    if (hasMats) kit.block(Math.min(0.72, gapX * 0.8), 0.05, Math.min(1.45, gapZ * 0.86), ['#6A58B8', '#1F8F98', '#D9577E', '#F2B233', '#2C6FB3'][(n * 3) % 5], x, F, z, {}, 0.02);
    else kit.post(0.2, 0.17, 0.4, AWNINGS[look.awning], x, F, z + 0.1, 14).block(0.8, 0.06, 0.42, '#E9CFA1', x, F + 0.58, z - 0.38).block(0.08, 0.58, 0.3, '#4C4A46', x, F, z - 0.38);
  }
  plant(kit, 5.5, -6, 1.3);
  plant(kit, -5.8, -6, 1);
  return {
    group: finish(kit, glow, look),
    line: (n) => ({ x: -3 + (n % 9) * 0.7, z: 0.9 + Math.floor(n / 9) * 0.7, yaw: Math.PI }),
    served: () => ({ x: 0, z: -1, yaw: Math.PI, y: F }),
    staff: (s) => ({ x: -0.1 + s * 1.1, z: -5.75, yaw: 0, y: F }),
    place: (n) => ({ ...at(n), yaw: Math.PI, y: F + (hasMats ? 0.05 : 0) }),
    rest: hasMats ? 0 : 1,
  };
}

const SHELF = { columns: 8, rows: 4 };

/** What one order looks like, on the shelf and on the table. */
function thing(look: Look): THREE.BufferGeometry {
  const kit = new Kit();
  if (look.goods === 'Bicycle') {
    for (const x of [-0.24, 0.24]) kit.add(new THREE.TorusGeometry(0.17, 0.028, 8, 20), '#33302F', [x, 0.18, 0]);
    kit.block(0.34, 0.04, 0.04, '#ffffff', 0, 0.3, 0, { z: 0.35 }).block(0.28, 0.04, 0.04, '#ffffff', 0.08, 0.36, 0).block(0.04, 0.2, 0.04, '#ffffff', -0.08, 0.2, 0).block(0.04, 0.26, 0.04, '#ffffff', 0.22, 0.2, 0).block(0.14, 0.04, 0.07, '#33302F', -0.08, 0.42, 0).block(0.04, 0.04, 0.24, '#33302F', 0.22, 0.46, 0);
  } else if (look.goods === 'Parcel') {
    kit.block(0.46, 0.34, 0.4, '#ffffff', 0, 0, 0, {}, 0.03).block(0.09, 0.345, 0.405, '#F6EAD0', 0, 0, 0, {}, 0);
  } else if (look.goods === 'Papers') {
    for (let i = 0; i < 4; i++) kit.block(0.34, 0.035, 0.44, i === 3 ? '#FFFDF4' : '#ffffff', (i % 2) * 0.03, i * 0.045, 0, {}, 0);
  } else {
    kit.block(0.4, 0.3, 0.3, '#ffffff', 0, 0, 0, {}, 0.08).block(0.16, 0.08, 0.05, '#4C4A46', 0, 0.3, 0);
  }
  return kit.geometry();
}

/** A room where work waits on a shelf until somebody takes it to a table. */
export function workshop(look: Look, servers: number): Premises {
  const kit = new Kit();
  const glow = new Kit();
  const color = AWNINGS[look.awning];
  shell(kit, glow, look, '#C9B79E', false);
  windowOn(kit, glow, 4.6);
  const wide = 6.4;
  const left = -5.7;
  for (let r = 0; r < SHELF.rows; r++) kit.block(wide, 0.07, 0.62, '#B9824F', left + wide / 2, F + 0.12 + r * 0.66, ROOM.back + 0.45);
  for (const x of [0, wide / 2, wide]) kit.block(0.09, 2.6, 0.62, '#A8713E', left + x, F, ROOM.back + 0.45);
  const tables = Math.min(servers, 5);
  const at = (n: number) => -0.4 + ((n % tables) - (tables - 1) / 2) * Math.min(2.6, 10.4 / tables);
  for (let i = 0; i < tables; i++) {
    const x = at(i);
    kit.block(1.75, 0.1, 0.95, '#E9CFA1', x, F + 0.68, -2.6);
    for (const [dx, dz] of [[-0.75, -0.35], [0.75, -0.35], [-0.75, 0.35], [0.75, 0.35]]) kit.block(0.09, 0.68, 0.09, '#8A5D36', x + dx, F, -2.6 + dz);
    // Tape for parcels, and pencils for everything else
    if (look.goods === 'Parcel') kit.add(new THREE.TorusGeometry(0.11, 0.05, 8, 16), color, [x + 0.62, F + 0.84, -2.45], { x: Math.PI / 2 });
    else kit.post(0.08, 0.07, 0.16, color, x + 0.66, F + 0.78, -2.45, 12);
    kit.block(0.2, 0.06, 0.12, '#4C4A46', x - 0.62, F + 0.78, -2.4);
  }
  plant(kit, 5.5, -1, 1);
  const group = finish(kit, glow, look);
  const most = 300;
  const things = new THREE.InstancedMesh(thing(look), PAINT, most);
  things.castShadow = true;
  things.receiveShadow = true;
  things.frustumCulled = false;
  things.setColorAt(0, new THREE.Color());
  group.add(things);
  const spot = new THREE.Object3D();
  const paint = new THREE.Color();
  const paints = look.goods === 'Bicycle' ? ['#E4512A', '#2C6FB3', '#2F8F6B', '#F2B233', '#D9577E'] : look.goods === 'Papers' ? ['#F2B233', '#2C6FB3', '#D9577E', '#2F8F6B'] : ['#C99459', '#B9814A', '#D6A66C'];
  let count = 0;
  const put = (who: number, x: number, y: number, z: number, size: number) => {
    if (count >= most) return;
    spot.position.set(x, y, z);
    spot.scale.setScalar(size);
    spot.rotation.y = ((who % 17) - 8) * 0.02;
    spot.updateMatrix();
    things.setMatrixAt(count, spot.matrix);
    things.setColorAt(count, paint.set(paints[who % paints.length]));
    count++;
  };
  const cells = SHELF.columns * SHELF.rows;
  return {
    group,
    line: (n) => ({ x: 1.6 + (n % 6) * 0.7, z: 0.7 + Math.floor(n / 6) * 0.7, yaw: Math.PI }),
    // Somebody who brings a thing leaves it at the door
    served: () => ({ x: 3.6, z: -1.1, yaw: Math.PI, y: F }),
    staff: (s) => ({ x: at(s) + (s < tables ? 0 : 0.7), z: s < tables ? -3.45 : -1.4, yaw: 0, y: F }),
    place: () => ({ x: 3.6, z: -1.1, yaw: Math.PI, y: F }),
    rest: 0,
    show: (day, minute) => {
      count = 0;
      let waiting = 0;
      let done = 0;
      for (const v of day.visits) {
        if (v.arrives > minute) break;
        if (v.starts > minute) {
          // More than the shelf holds stand on the floor before it, and then outside
          const n = waiting++;
          const lies = (n % SHELF.columns) * (wide / SHELF.columns) + wide / SHELF.columns / 2;
          if (n < cells) put(v.who, left + lies, F + 0.19 + Math.floor(n / SHELF.columns) * 0.66, ROOM.back + 0.47, 1);
          else {
            const extra = n - cells;
            put(v.who, left + 0.35 + (extra % 9) * 0.55, F + Math.floor(extra / 27) * 0.36, ROOM.back + 1.15 + (Math.floor(extra / 9) % 3) * 0.5, 1);
          }
        } else if (v.fate === FATE.served) {
          if (v.ends > minute) put(v.who, at(v.server), F + 0.78, -2.62, 1.15);
          else if (v.ends > 0) {
            const n = done++;
            put(v.who, 4 + (n % 4) * 0.52, F + Math.floor(n / 12) * 0.36, -5.7 + (Math.floor(n / 4) % 3) * 0.5, 1);
          }
        }
      }
      things.count = count;
      things.instanceMatrix.needsUpdate = true;
      if (things.instanceColor) things.instanceColor.needsUpdate = true;
    },
  };
}
