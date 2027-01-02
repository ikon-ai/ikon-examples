import * as THREE from 'three';
import { GLOW, Kit, sign } from '../kit';
import { AWNINGS, type Look, WALLS } from '../look';
import type { Premises, Spot } from './plan';

/** Rows and columns for a group, wider than deep. */
function grid(places: number, wide: number, deep: number, gap: number, most = 40): { shown: number; at: (n: number) => { x: number; z: number }; gapX: number; gapZ: number; rows: number } {
  const shown = Math.min(Math.max(places, 1), most);
  const columns = Math.min(shown, Math.max(4, Math.ceil(Math.sqrt((shown * wide) / deep))));
  const rows = Math.ceil(shown / columns);
  const gapX = Math.min(gap, wide / columns);
  const gapZ = Math.min(1.2, deep / rows);
  return { shown, rows, gapX, gapZ, at: (n) => ({ x: ((n % columns) - (columns - 1) / 2) * gapX, z: (Math.floor((n % shown) / columns) - (rows - 1) / 2) * gapZ }) };
}

const DECK = 0.62;

/** A boat at a jetty. Its water is Ground 'Water'. */
export function boat(look: Look, places: number): Premises {
  const group = new THREE.Group();
  const kit = new Kit();
  const glow = new Kit();
  const color = AWNINGS[look.awning];
  const middle = -3.7;
  const hull = (size: number) => {
    const s = new THREE.Shape();
    s.moveTo(-6.3 * size, -2 * size);
    s.lineTo(3.1 * size, -2.1 * size);
    s.quadraticCurveTo(5.6 * size, -1.7 * size, 7 * size, 0);
    s.quadraticCurveTo(5.6 * size, 1.7 * size, 3.1 * size, 2.1 * size);
    s.lineTo(-6.3 * size, 2 * size);
    s.closePath();
    return s;
  };
  const layer = (size: number, y: number, height: number, paint: string) => kit.add(new THREE.ExtrudeGeometry(hull(size), { depth: height, bevelEnabled: false, curveSegments: 14 }), paint, [0, y, middle], { x: -Math.PI / 2 });
  layer(0.95, 0, 0.3, '#5B4A42');
  layer(1, 0.26, 0.2, color);
  layer(1, 0.46, 0.14, '#FFFDF6');
  layer(0.95, 0.5, DECK - 0.5, '#D9B07C');
  for (let i = -5; i <= 5; i++) kit.block(10.4, 0.012, 0.025, '#A97F4E', -0.8, DECK, middle + i * 0.34, {}, 0);
  // A low rail, with a gap where the jetty is
  const rail = (x0: number, x1: number, z: number) => {
    const count = Math.max(1, Math.round((x1 - x0) / 0.9));
    for (let i = 0; i <= count; i++) kit.post(0.03, 0.03, 0.5, '#FFFDF6', x0 + ((x1 - x0) * i) / count, DECK, z, 8);
    kit.block(x1 - x0, 0.05, 0.05, '#FFFDF6', (x0 + x1) / 2, DECK + 0.48, z, {}, 0.02);
  };
  rail(-6, 3, middle - 1.93);
  rail(-6, -0.7, middle + 1.93);
  rail(0.7, 3, middle + 1.93);
  // The cabin, with the name on it
  kit.block(2.5, 1.65, 2.7, WALLS[look.wall], -4.4, DECK, middle - 0.35, {}, 0.05).block(2.8, 0.14, 3, color, -4.4, DECK + 1.65, middle - 0.35, {}, 0.05);
  kit.post(0.13, 0.13, 0.75, '#4C4A46', -5, DECK + 1.7, middle - 1, 14).post(0.19, 0.19, 0.08, '#4C4A46', -5, DECK + 2.45, middle - 1, 14);
  kit.block(0.06, 1.25, 0.75, '#8A5D36', -3.13, DECK, middle - 0.35);
  glow.block(0.62, 0.5, 0.05, '#ffffff', -4.95, DECK + 0.45, middle + 1.01).block(0.62, 0.5, 0.05, '#ffffff', -3.95, DECK + 0.45, middle + 1.01);
  const board = sign(look.name, 2.4, 0.5, color, '#FFFDF6');
  board.position.set(-4.4, DECK + 1.33, middle + 1.03);
  group.add(board);
  // The wheel, before the bow
  kit.block(0.5, 0.8, 0.7, WALLS[look.wall], 4.2, DECK, middle, {}, 0.08).add(new THREE.TorusGeometry(0.27, 0.045, 8, 24), '#8A5D36', [3.88, DECK + 0.95, middle], { y: Math.PI / 2 });
  kit.post(0.03, 0.03, 1.5, '#FFFDF6', 5.5, DECK, middle, 8).block(0.6, 0.34, 0.03, color, 5.8, DECK + 1.12, middle, {}, 0);
  // The jetty
  for (let i = 0; i < 6; i++) kit.block(1.35, 0.08, 0.27, i % 2 ? '#C68B4E' : '#B9824F', 0, 0.3, 0.45 - i * 0.3, {}, 0.02);
  for (const x of [-0.72, 0.72]) for (const z of [0.4, -0.9]) kit.post(0.09, 0.09, 0.75, '#7A5439', x, 0, z, 10);
  // Benches: two rows that look at each other, and more behind when there are many
  const seats = grid(places, 5.6, 2.9, 0.95);
  const isPair = seats.rows === 2;
  const z = (n: number) => (isPair ? (seats.at(n).z < 0 ? -1.15 : 1.05) : seats.at(n).z) + middle;
  for (let n = 0; n < seats.shown; n++) kit.block(seats.gapX * 1.01, 0.09, 0.42, '#B9824F', seats.at(n).x + 0.35, DECK + 0.32, z(n), {}, 0.02).block(0.07, 0.33, 0.34, '#8A5D36', seats.at(n).x + 0.35, DECK, z(n), {}, 0);
  group.add(kit.mesh(), glow.mesh(GLOW));
  return {
    group,
    line: (n) => ({ x: 0.2 + (n % 9) * 0.7, z: 0.95 + Math.floor(n / 9) * 0.7, yaw: Math.PI }),
    served: () => ({ x: 0, z: -1.4, yaw: Math.PI, y: DECK }),
    staff: (s) => ({ x: 3.4 - (s % 3) * 0.1, z: middle + (s === 0 ? 0 : (s % 2 ? 0.75 : -0.75) * Math.ceil(s / 2)), yaw: Math.PI / 2, y: DECK }),
    place: (n) => ({ x: seats.at(n).x + 0.35, z: z(n) + 0.04, yaw: isPair && z(n) > middle ? Math.PI : 0, y: DECK - 0.04 }),
    rest: 1,
    isOpenAir: true,
  };
}

/** No house: a sign to meet at, and somebody who shows the way. */
export function outdoors(look: Look, places: number): Premises {
  const group = new THREE.Group();
  const kit = new Kit();
  const color = AWNINGS[look.awning];
  for (const x of [-1.9, 1.9]) kit.post(0.07, 0.08, 2.5, '#8A5D36', x, 0, -6.1, 10);
  kit.block(4.3, 0.9, 0.12, color, 0, 1.6, -6.1);
  const board = sign(look.name, 3.9, 0.7, color, '#FFFDF6');
  board.position.set(0, 2.05, -6.03);
  group.add(board);
  // The flag that everybody follows
  kit.post(0.03, 0.03, 2.2, '#8A5D36', 0.45, 0, -4.9, 8).block(0.7, 0.42, 0.03, color, 0.82, 1.75, -4.9, {}, 0);
  for (const x of [-3.2, 3.2]) kit.add(new THREE.CylinderGeometry(0.2, 0.2, 1.7, 12), '#A8713E', [x, 0.22, -5.5], { z: Math.PI / 2, y: x * 0.12 });
  group.add(kit.mesh());
  // Half circles around whoever leads
  const shown = Math.min(Math.max(places, 1), 60);
  const spots: Spot[] = [];
  for (let row = 0; spots.length < shown; row++) {
    const far = 1.5 + row * 0.75;
    const count = Math.min(shown - spots.length, Math.floor((far * 2.5) / 0.68));
    for (let i = 0; i < count; i++) {
      const a = count === 1 ? 0 : (i / (count - 1) - 0.5) * 2.5;
      spots.push({ x: Math.sin(a) * far, z: -4.9 + Math.cos(a) * far, yaw: Math.PI + a });
    }
  }
  return {
    group,
    line: (n) => ({ x: -5.6 + (n % 5) * 0.65, z: 0.9 + Math.floor(n / 5) * 0.7, yaw: Math.PI }),
    served: () => ({ x: 0, z: -3, yaw: Math.PI }),
    staff: (s) => ({ x: (s % 2 ? -1 : 1) * Math.ceil(s / 2) * 0.8, z: -4.9, yaw: 0 }),
    place: (n) => spots[n % shown],
    rest: 0,
    isOpenAir: true,
  };
}

/** What stands in a hall: a low stage with a curtain, and benches in rows before it. */
export function rows(kit: Kit, look: Look, places: number, floor: number, back: number): Pick<Premises, 'place' | 'staff' | 'rest'> {
  const color = AWNINGS[look.awning];
  kit.block(8.4, 0.28, 1.5, '#A8713E', -0.1, floor, back + 1, {}, 0.03);
  for (const side of [-1, 1]) for (let i = 0; i < 5; i++) kit.post(0.17, 0.2, 2.3, i % 2 ? color : new THREE.Color(color).multiplyScalar(0.82).getStyle(), -0.1 + side * (2.9 + i * 0.3), floor + 0.28, back + 0.45, 12);
  const seats = grid(places, 9.6, 3.5, 0.9, 60);
  const middle = -2.45;
  for (let n = 0; n < seats.shown; n++) {
    const { x, z } = seats.at(n);
    kit.block(seats.gapX * 1.01, 0.08, 0.36, '#C68B4E', x, floor + 0.32, middle + z, {}, 0.02).block(seats.gapX * 1.01, 0.3, 0.05, '#C68B4E', x, floor + 0.45, middle + z + 0.2, {}, 0.02).block(0.06, 0.32, 0.3, '#4C4A46', x, floor, middle + z, {}, 0);
  }
  return {
    place: (n) => ({ x: seats.at(n).x, z: middle + seats.at(n).z, yaw: Math.PI, y: floor }),
    staff: (s) => ({ x: -0.1 + (s % 2 ? -1 : 1) * Math.ceil(s / 2) * 0.9, z: back + 1.1, yaw: 0, y: floor + 0.28 }),
    rest: 1,
  };
}

/** A wooden hut to sleep in, and its window. */
export function hut(kit: Kit, x: number, z: number, size: number, color: string, wall: string) {
  kit.block(1.55 * size, 1.05 * size, 1.4 * size, wall, x, 0.05, z, {}, 0.04);
  kit.add(new THREE.CylinderGeometry(0.98 * size, 0.98 * size, 1.75 * size, 3), color, [x, 1.36 * size, z], { x: Math.PI / 2, z: Math.PI / 2 }, [0.62, 1, 1]);
  kit.block(0.36 * size, 0.72 * size, 0.05, '#8A5D36', x - 0.36 * size, 0.05, z + 0.71 * size);
  kit.block(0.5 * size, 0.42 * size, 0.04, '#7F98A3', x + 0.32 * size, 0.42 * size, z + 0.7 * size);
}
