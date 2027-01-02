import * as THREE from 'three';
import { Kit } from './kit';
import { INK, PAPER, ROOFS, WALLS } from './look';

export function hashOf(text: string): number {
  let hash = 2166136261;
  for (let i = 0; i < text.length; i++) hash = Math.imul(hash ^ text.charCodeAt(i), 16777619);
  return hash >>> 0;
}

const GLASS = '#ffe9a8';
const ball = (r: number) => new THREE.SphereGeometry(r, 14, 10);

/** Rows of windows on the two sides that are seen. */
function windows(kit: Kit, w: number, d: number, from: number, rows: number, across: number, tall = 0.42, frame = '#fffdf6') {
  for (let row = 0; row < rows; row++) {
    const y = from + row * (tall + 0.42);
    for (let i = 0; i < across; i++) {
      const x = ((i + 0.5) / across - 0.5) * (w - 0.3);
      kit.box(frame, 0.42, tall + 0.1, 0.07, x, y - 0.05, d / 2).box(GLASS, 0.3, tall, 0.1, x, y, d / 2);
      const z = ((i + 0.5) / across - 0.5) * (d - 0.3);
      kit.box(frame, 0.07, tall + 0.1, 0.42, w / 2, y - 0.05, z).box(GLASS, 0.1, tall, 0.3, w / 2, y, z);
    }
  }
}

function door(kit: Kit, d: number, x = 0, paint = INK) {
  kit.box('#fffdf6', 0.74, 1.02, 0.08, x, 0, d / 2).box(paint, 0.58, 0.92, 0.12, x, 0, d / 2).add(ball(0.045), '#f2a71b', x + 0.18, 0.46, d / 2 + 0.08);
  kit.box('#d8cfb4', 0.95, 0.09, 0.4, x, 0, d / 2 + 0.2);
}

function awning(kit: Kit, w: number, y: number, d: number, paint: string) {
  const stripes = 6;
  for (let i = 0; i < stripes; i++) {
    const g = new THREE.BoxGeometry(w / stripes, 0.06, 0.75);
    kit.add(g, i % 2 ? '#fffdf6' : paint, ((i + 0.5) / stripes - 0.5) * w, y, d / 2 + 0.33, [0.42, 0, 0]);
  }
}

type Shape = (wall: string, roof: string) => Kit;

const SHAPES: Shape[] = [
  // A town house
  (wall, roof) => {
    const kit = new Kit().box(wall, 2.3, 2.5, 1.9).box('#fffdf6', 2.42, 0.12, 2.02, 0, 2.45).gable(roof, 2.7, 1.15, 2.35, 0, 2.55);
    windows(kit, 2.3, 1.9, 1.45, 1, 2);
    door(kit, 1.9);
    return kit.box('#fbe8c8', 0.3, 0.9, 0.3, -0.6, 2.9, -0.35).box(roof, 0.4, 0.1, 0.4, -0.6, 3.8, -0.35);
  },
  // A shop with an awning
  (wall, roof) => {
    const kit = new Kit().box(wall, 2.7, 1.9, 2).box('#fffdf6', 2.86, 0.28, 2.16, 0, 1.9).box(roof, 1.7, 0.75, 1.3, -0.3, 2.18, -0.2);
    kit.box(GLASS, 0.85, 0.75, 0.1, -0.75, 0.42, 1).box(GLASS, 0.85, 0.75, 0.1, 0.8, 0.42, 1).box(GLASS, 0.1, 0.75, 1.1, 1.35, 0.42, 0);
    awning(kit, 2.6, 1.5, 2, roof);
    door(kit, 2, 0.02);
    return kit;
  },
  // A tall one with a clock
  (wall, roof) => {
    const kit = new Kit().box(wall, 1.6, 3.5, 1.6).box('#fffdf6', 1.76, 0.14, 1.76, 0, 2.2).box('#fffdf6', 1.76, 0.14, 1.76, 0, 3.42).hip(roof, 2, 1.5, 2, 0, 3.55);
    windows(kit, 1.6, 1.6, 1.3, 1, 1, 0.5);
    for (const [x, z, turn] of [[0, 0.82, 0], [0.82, 0, Math.PI / 2]]) {
      kit.add(new THREE.CylinderGeometry(0.42, 0.42, 0.08, 24), '#fffdf6', x, 2.85, z, [Math.PI / 2, 0, -turn]);
      kit.box(INK, turn ? 0.06 : 0.06, 0.3, turn ? 0.06 : 0.06, x * 1.07, 2.85, z * 1.07);
    }
    door(kit, 1.6);
    return kit.add(ball(0.12), '#f2a71b', 0, 5.1, 0);
  },
  // An inn with a flat roof
  (wall, roof) => {
    const kit = new Kit().box(wall, 2.6, 2.9, 1.9).box(roof, 2.78, 0.22, 2.08, 0, 2.9).box('#fffdf6', 0.7, 0.4, 0.7, 0.6, 3.12, -0.3);
    windows(kit, 2.6, 1.9, 1.25, 2, 3, 0.4);
    door(kit, 1.9);
    // Balconies
    for (const x of [-0.77, 0.77]) kit.box('#fffdf6', 0.7, 0.2, 0.28, x, 2, 1.08);
    return kit;
  },
  // A cottage
  (wall, roof) => {
    const kit = new Kit().box(wall, 2.5, 1.35, 2).gable(roof, 2.95, 1.55, 2.6, 0, 1.3);
    windows(kit, 2.5, 2, 0.6, 1, 2, 0.4);
    door(kit, 2);
    kit.box('#fbe8c8', 0.34, 0.95, 0.34, 0.7, 2.1, -0.3);
    for (const x of [-1.05, 1.1]) kit.add(ball(0.26), '#5fae6b', x, 0.2, 1.25).add(ball(0.09), '#ef8fa3', x + 0.12, 0.42, 1.38);
    return kit;
  },
  // A hall with pillars
  (wall, roof) => {
    const kit = new Kit().box('#e8dfc6', 3, 0.22, 2.4).box(wall, 2.5, 1.9, 1.6, 0, 0.2, -0.2);
    kit.box('#fffdf6', 2.9, 0.26, 2.25, 0, 2.1);
    const front = new THREE.Shape([new THREE.Vector2(-1.45, 0), new THREE.Vector2(1.45, 0), new THREE.Vector2(0, 0.85)]);
    kit.add(new THREE.ExtrudeGeometry(front, { depth: 2.2, bevelEnabled: false }).translate(0, 0, -1.1), roof, 0, 2.36, 0);
    for (const x of [-1.15, -0.4, 0.4, 1.15]) kit.post('#fffdf6', 0.15, 0.13, 1.9, x, 0.2, 0.92, 12);
    return kit.box(INK, 0.62, 1.1, 0.1, 0, 0.2, 0.62);
  },
  // A round kiosk
  (wall, roof) => {
    const kit = new Kit().post(wall, 1.05, 1.05, 1.7, 0, 0, 0, 20).post('#fffdf6', 1.15, 1.15, 0.12, 0, 1.6, 0, 20);
    kit.add(new THREE.ConeGeometry(1.5, 1.1, 20), roof, 0, 2.25, 0).add(ball(0.14), '#f2a71b', 0, 2.88, 0);
    for (const a of [-0.5, 0.35, 1.2]) kit.add(new THREE.BoxGeometry(0.6, 0.62, 0.08), GLASS, Math.sin(a) * 1.04, 1.05, Math.cos(a) * 1.04, [0, a, 0]);
    return kit.box('#fffdf6', 1.9, 0.1, 0.5, 0, 0.66, 1.05);
  },
];

/** The same site always has the same house. */
export function makeHouse(shape: string): THREE.BufferGeometry {
  const hash = hashOf(shape);
  return SHAPES[hash % SHAPES.length](WALLS[(hash >>> 4) % WALLS.length], ROOFS[(hash >>> 9) % ROOFS.length]).build();
}

/** Where the runners start from: a tent with a desk and a flag. */
export function makeHome(): THREE.BufferGeometry {
  const kit = new Kit().box('#e8dfc6', 3.7, 0.12, 2.7);
  for (const [x, z] of [[-1.5, -1], [1.5, -1], [-1.5, 1], [1.5, 1]]) kit.post('#fffdf6', 0.07, 0.07, 2.1, x, 0.1, z, 8);
  const strips = 8;
  for (let i = 0; i < strips; i++) {
    const w = 3.5 / strips;
    const x = (i + 0.5) * w - 1.75;
    const paint = i % 2 ? '#fffdf6' : '#13795b';
    for (const side of [-1, 1]) kit.add(new THREE.BoxGeometry(w, 0.07, 1.55), paint, x, 2.55, side * 0.66, [side * 0.58, 0, 0]);
    kit.box(paint, w, 0.3, 0.05, x, 1.85, 1.32);
  }
  kit.box('#c98a4a', 2.3, 0.12, 0.8, 0, 0.95, 0.2).box('#a86f38', 2.1, 0.85, 0.1, 0, 0.1, 0.45);
  kit.box(PAPER, 0.5, 0.16, 0.36, -0.6, 1.07, 0.2, 0.2).box(PAPER, 0.42, 0.1, 0.32, 0.1, 1.07, 0.15, -0.15);
  kit.add(ball(0.13), '#f2a71b', 0.75, 1.15, 0.2);
  kit.post('#fffdf6', 0.05, 0.05, 1.7, -1.5, 2.1, -1, 8).box('#e4472f', 0.95, 0.5, 0.05, -1, 3.2, -1);
  return kit.build();
}

export function makeTrees(places: { x: number; z: number; tall: number }[], ground: (x: number) => number): THREE.BufferGeometry {
  const kit = new Kit();
  places.forEach(({ x, z, tall }, i) => {
    const y = ground(x);
    kit.post('#8a5a3f', 0.09, 0.07, 0.6 * tall, x, y, z, 7);
    if (i % 3 === 0) kit.add(new THREE.ConeGeometry(0.62 * tall, 1.7 * tall, 9), '#2f8f63', x, y + 1.3 * tall, z);
    else kit.add(new THREE.IcosahedronGeometry(0.66 * tall, 1), i % 3 === 1 ? '#4fae6a' : '#79c267', x, y + 1.05 * tall, z);
  });
  return kit.build();
}
