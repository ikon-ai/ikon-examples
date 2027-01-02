import * as THREE from 'three';
import { Kit } from './kit';

// A model for each kind in Game/Catalog.cs. Every model stands in the middle of its squares, turned to the south (+z).

const WOOD = '#8d5b3a';
const DARK = '#5b3a2c';
const CREAM = '#f0dcc0';
const BRASS = '#d9a549';
const STEEL = '#9aa7b5';
const IRON = '#4a4f63';
const LEAF = '#3f8a5c';
const STONE = '#b9aea6';
const BOOKS = ['#a8483f', '#d79a45', '#3f7f78', '#5a6fa8', '#e2c79b', '#7a4a6b', '#6f8f4f'];

/** The same for everybody, so that a room looks alike on all screens. */
const some = (n: number) => {
  const v = Math.sin(n * 127.1 + 11.7) * 43758.5453;
  return v - Math.floor(v);
};

const ball = (r: number, detail = 12) => new THREE.SphereGeometry(r, detail, Math.ceil(detail * 0.7));

type Model = (k: Kit, color: string | null, seed: number) => void;

const legs = (k: Kit, paint: string, w: number, d: number, h: number, thick = 0.07) => {
  for (const x of [-1, 1]) for (const z of [-1, 1]) k.box(paint, thick, h, thick, x * (w / 2 - thick), 0, z * (d / 2 - thick));
};

const row = (k: Kit, y: number, from: number, to: number, z: number, seed: number) => {
  for (let x = from, i = 0; x < to - 0.05; i++) {
    const w = 0.05 + some(seed + i) * 0.06;
    k.box(BOOKS[Math.floor(some(seed * 3 + i) * BOOKS.length)], w - 0.008, 0.2 + some(seed + i * 2) * 0.1, 0.2, x + w / 2, y, z);
    x += w;
  }
};

const cushions = (k: Kit, paint: string, w: number) => {
  k.box(DARK, w - 0.16, 0.12, 0.7, 0, 0, 0);
  k.box(paint, w - 0.1, 0.26, 0.78, 0, 0.12, 0.02);
  k.box(paint, w - 0.1, 0.52, 0.2, 0, 0.3, -0.34);
  for (const x of [-1, 1]) k.box(paint, 0.17, 0.42, 0.82, x * (w / 2 - 0.12), 0.12, 0);
  const n = Math.round(w);
  for (let i = 0; i < n; i++) k.box(lighter(paint, 0.12), (w - 0.5) / n - 0.03, 0.1, 0.56, (i - (n - 1) / 2) * ((w - 0.45) / n), 0.38, 0.09);
};

const MODELS: Record<string, Model> = {
  pendant: (k) => k.bar(DARK, [0, 2.35, 0], [0, 3, 0], 0.012),
  lamp: (k) => k.post(BRASS, 0.17, 0.15, 0.04, 0, 0, 0, 16).bar(BRASS, [0, 0, 0], [0, 1.15, 0], 0.02),
  lantern: (k) => {
    k.post(IRON, 0.14, 0.08, 0.16, 0, 0, 0, 8).bar(IRON, [0, 0.1, 0], [0, 1.45, 0], 0.035).post(IRON, 0.13, 0.13, 0.04, 0, 1.42, 0, 6);
    k.post(IRON, 0.19, 0.03, 0.14, 0, 1.75, 0, 6);
  },
  rug: (k, color) => {
    const paint = color ?? '#a8483f';
    k.box(lighter(paint, -0.1), 3.7, 0.016, 2.7).box(CREAM, 3.4, 0.02, 2.4).box(paint, 3.26, 0.024, 2.26);
    for (let i = 0; i < 3; i++) k.add(new THREE.CylinderGeometry(0.42, 0.42, 0.028, 4), CREAM, (i - 1) * 1.02, 0.014, 0).add(new THREE.CylinderGeometry(0.27, 0.27, 0.032, 4), lighter(paint, 0.1), (i - 1) * 1.02, 0.016, 0);
  },
  runner: (k, color) => {
    const paint = color ?? '#b2433f';
    k.box(BRASS, 0.94, 0.016, 4.96).box(paint, 0.8, 0.02, 4.98);
  },
  painting: (k, color, seed) => {
    // It hangs on the wall at the back, a little sketch of a landscape
    const sky = color ?? ['#e8b27a', '#8fb7c9', '#e58f76', '#c9b6dc'][Math.floor(some(seed) * 4)];
    const z = -0.38;
    k.box(BRASS, 1.3, 0.86, 0.06, 0, 0.5, z).box(sky, 1.12, 0.68, 0.02, 0, 0.59, z + 0.035);
    k.box('#4f7f6a', 1.12, 0.22, 0.02, 0, 0.59, z + 0.04).box('#35607a', 1.12, 0.1, 0.02, 0, 0.59, z + 0.045);
    k.add(new THREE.CylinderGeometry(0.1, 0.1, 0.02, 16), CREAM, 0.26, 1.06, z + 0.045, [Math.PI / 2, 0, 0]);
  },
  mirror: (k) => k.box(BRASS, 0.7, 1.05, 0.06, 0, 0.4, -0.38).box('#b9d3e2', 0.56, 0.9, 0.02, 0, 0.475, -0.345),
  bookcase: (k, color, seed) => {
    const paint = color ?? WOOD;
    k.box(paint, 1.92, 1.72, 0.06, 0, 0, -0.4);
    for (const x of [-0.94, 0, 0.94]) k.box(paint, 0.06, 1.72, 0.46, x, 0, -0.2);
    for (let i = 0; i < 5; i++) k.box(paint, 1.92, 0.05, 0.46, 0, i * 0.415, -0.2);
    for (let i = 0; i < 4; i++) {
      row(k, 0.05 + i * 0.415, -0.9, -0.1 - some(seed + i) * 0.25, -0.17, seed + i * 7);
      row(k, 0.05 + i * 0.415, 0.05 + some(seed + i * 5) * 0.2, 0.9, -0.17, seed + i * 11 + 3);
    }
  },
  shelf: (k, color, seed) => {
    for (const x of [-0.9, 0.9]) for (const z of [-0.38, 0.05]) k.box(IRON, 0.05, 1.6, 0.05, x, 0, z);
    for (let i = 0; i < 4; i++) {
      k.box(STEEL, 1.86, 0.04, 0.5, 0, 0.12 + i * 0.47, -0.17);
      for (let j = 0; j < 4; j++) {
        if (some(seed + i * 5 + j) < 0.2) continue;
        const paint = color ?? ['#c98a5c', '#e2c79b', '#7fa08c', '#a8604f'][Math.floor(some(seed + i + j * 9) * 4)];
        const h = 0.14 + some(seed + i * 3 + j) * 0.2;
        if (some(seed * 2 + i + j) < 0.4) k.post(paint, 0.1, 0.1, h, -0.66 + j * 0.44, 0.16 + i * 0.47, -0.17);
        else k.box(paint, 0.32, h, 0.32, -0.66 + j * 0.44, 0.16 + i * 0.47, -0.17);
      }
    }
  },
  wardrobe: (k, color) => {
    const paint = color ?? '#96593a';
    k.box(DARK, 1.7, 0.08, 0.7, 0, 0, -0.1).box(paint, 1.76, 1.6, 0.74, 0, 0.08, -0.1).box(DARK, 1.86, 0.08, 0.84, 0, 1.68, -0.08);
    for (const x of [-0.43, 0.43]) k.box(lighter(paint, 0.08), 0.76, 1.42, 0.03, x, 0.16, 0.275).box(lighter(paint, -0.06), 0.56, 0.5, 0.02, x, 0.28, 0.3).box(lighter(paint, -0.06), 0.56, 0.6, 0.02, x, 0.88, 0.3);
    for (const x of [-0.08, 0.08]) k.add(ball(0.035, 8), BRASS, x, 0.86, 0.33);
  },
  clock: (k) => {
    k.box(DARK, 0.6, 0.2, 0.42, 0, 0, -0.24).box(WOOD, 0.42, 1.05, 0.32, 0, 0.2, -0.26).box(DARK, 0.58, 0.52, 0.42, 0, 1.25, -0.24).gable(DARK, 0.42, 0.16, 0.6, 0, 1.77, -0.24, Math.PI / 2);
    k.box('#2a2036', 0.26, 0.75, 0.02, 0, 0.32, -0.09).post(BRASS, 0.07, 0.07, 0.02, 0, 0.45, -0.07);
    k.add(new THREE.CylinderGeometry(0.2, 0.2, 0.03, 20), CREAM, 0, 1.51, -0.02, [Math.PI / 2, 0, 0]).box(DARK, 0.02, 0.15, 0.02, 0, 1.51, 0).box(DARK, 0.1, 0.02, 0.02, 0.04, 1.51, 0);
  },
  fridge: (k, color) => {
    const paint = color ?? '#d8e2dc';
    k.box(paint, 0.82, 1.62, 0.76, 0, 0.04, -0.08).box(IRON, 0.8, 0.02, 0.02, 0, 1.08, 0.3).box(STEEL, 0.04, 0.34, 0.04, -0.3, 1.18, 0.32).box(STEEL, 0.04, 0.5, 0.04, -0.3, 0.5, 0.32);
    k.box('#e58f76', 0.12, 0.09, 0.01, 0.14, 1.3, 0.305).box('#d9b24a', 0.09, 0.12, 0.01, 0.0, 0.86, 0.305);
  },
  column: (k, color) => {
    const paint = color ?? CREAM;
    k.box(paint, 0.84, 0.16, 0.84).post(paint, 0.36, 0.33, 0.1, 0, 0.16, 0, 20).post(paint, 0.29, 0.26, 1.24, 0, 0.26, 0, 14).post(paint, 0.27, 0.37, 0.1, 0, 1.5, 0, 20).box(paint, 0.78, 0.1, 0.78, 0, 1.6, 0);
  },
  statue: (k, _color, seed) => {
    k.box(STONE, 0.74, 0.1, 0.74).box(lighter(STONE, 0.05), 0.6, 0.5, 0.6, 0, 0.1, 0).box(STONE, 0.7, 0.06, 0.7, 0, 0.6, 0).box(BRASS, 0.24, 0.1, 0.01, 0, 0.32, 0.305);
    const white = '#e6ddd6';
    const kind = Math.floor(some(seed) * 3);
    if (kind === 0) {
      // A bust with a grand moustache
      k.lathe(white, [[0.24, 0], [0.26, 0.1], [0.15, 0.24], [0.09, 0.32], [0.09, 0.4]], 0, 0.66, 0).add(ball(0.17), white, 0, 1.2, 0).box(white, 0.24, 0.05, 0.08, 0, 1.12, 0.15).box(white, 0.05, 0.1, 0.08, 0, 1.16, 0.17);
    } else if (kind === 1) {
      // A goose that looks far away
      k.add(ball(0.24).scale(0.85, 0.8, 1.2), white, 0, 0.92, -0.03).bar(white, [0, 1, 0.16], [0, 1.4, 0.2], 0.06, 8).add(ball(0.1), white, 0, 1.43, 0.23).add(new THREE.ConeGeometry(0.045, 0.16, 8), BRASS, 0, 1.42, 0.37, [Math.PI / 2, 0, 0]);
    } else {
      // Something modern
      k.add(new THREE.TorusGeometry(0.25, 0.085, 10, 24), white, 0, 1.02, 0, [0, 0.5, 0]).add(ball(0.12), white, 0.02, 1.02, 0).post(white, 0.12, 0.08, 0.12, 0, 0.66, 0);
    }
  },
  armour: (k) => {
    k.box(DARK, 0.7, 0.12, 0.6, 0, 0, -0.1);
    for (const x of [-0.12, 0.12]) k.post(STEEL, 0.09, 0.1, 0.55, x, 0.12, -0.1);
    k.lathe(STEEL, [[0.18, 0], [0.24, 0.2], [0.25, 0.4], [0.12, 0.52]], 0, 0.66, -0.1, 12).add(ball(0.15), STEEL, 0, 1.34, -0.1).box(IRON, 0.2, 0.035, 0.05, 0, 1.33, 0.03).add(new THREE.ConeGeometry(0.05, 0.24, 6), '#b2433f', 0, 1.56, -0.12);
    for (const x of [-0.3, 0.3]) k.bar(STEEL, [x, 1.1, -0.1], [x, 0.7, 0.02], 0.07, 8).add(ball(0.11, 8), STEEL, x, 1.12, -0.1);
    // Somebody has given it a feather duster
    k.bar(WOOD, [0.32, 0.2, 0.1], [0.32, 1.2, 0.1], 0.018).add(ball(0.12, 8), '#e58f76', 0.32, 1.3, 0.1);
  },
  crates: (k, color) => {
    const crate = (x: number, y: number, z: number, s: number, turn: number) => {
      const paint = color ?? '#b98352';
      k.model(new Kit().box(paint, s, s, s).box(lighter(paint, -0.12), s + 0.03, 0.08, s + 0.03, 0, 0.02, 0).box(lighter(paint, -0.12), s + 0.03, 0.08, s + 0.03, 0, s - 0.09, 0).box(lighter(paint, -0.12), 0.08, s, s + 0.03).box(lighter(paint, -0.12), s + 0.03, s, 0.08), x, y, z, turn);
    };
    crate(-0.48, 0, 0, 0.8, 0.04);
    crate(0.46, 0, -0.02, 0.82, -0.08);
    crate(-0.4, 0.8, -0.04, 0.68, 0.3);
    crate(0.5, 0.82, 0, 0.5, -0.4);
  },
  screen: (k, color) => {
    const paint = color ?? '#d9826a';
    [-0.62, 0, 0.62].forEach((x, i) => {
      const turn = i % 2 ? -0.3 : 0.3;
      k.model(new Kit().box(DARK, 0.64, 1.6, 0.05).box(paint, 0.54, 1.46, 0.06, 0, 0.07, 0).add(ball(0.13, 8).scale(1, 1, 0.3), CREAM, 0.05, 1.1, 0.02).bar('#3f7f78', [-0.15, 0.2, 0.035], [0.06, 1.05, 0.035], 0.02), x, 0, 0, turn);
    });
  },
  vat: (k, color) => {
    const paint = color ?? '#b87546';
    k.post(paint, 0.88, 0.92, 1.35, 0, 0.12, 0, 28).post(lighter(paint, -0.25), 0.78, 0.78, 0.02, 0, 1.47, 0, 28);
    for (const y of [0.3, 0.8, 1.32]) k.add(new THREE.TorusGeometry(0.93, 0.035, 6, 32), BRASS, 0, y, 0, [Math.PI / 2, 0, 0]);
    for (let i = 0; i < 4; i++) k.box(IRON, 0.14, 0.14, 0.14, Math.cos(i * 1.57 + 0.78) * 0.7, 0, Math.sin(i * 1.57 + 0.78) * 0.7);
    k.bar(STEEL, [0.5, 1.4, -0.4], [0.5, 1.9, -0.4], 0.06).bar(STEEL, [0.5, 1.9, -0.4], [0.05, 1.9, 0], 0.06).bar(WOOD, [-0.5, 1.2, 0.3], [-0.2, 1.95, 0.1], 0.03);
  },
  machine: (k, color) => {
    const paint = color ?? '#6f9aa0';
    k.box(IRON, 1.86, 0.1, 0.84).box(paint, 1.8, 1.05, 0.78, 0, 0.1, 0).box(lighter(paint, 0.12), 0.8, 0.45, 0.6, -0.42, 1.15, -0.04);
    k.add(new THREE.CylinderGeometry(0.29, 0.29, 0.04, 24), CREAM, -0.42, 0.62, 0.4, [Math.PI / 2, 0, 0]).add(new THREE.CylinderGeometry(0.22, 0.22, 0.05, 24), IRON, -0.42, 0.62, 0.41, [Math.PI / 2, 0, 0]);
    for (let i = 0; i < 3; i++) k.add(ball(0.045, 8), ['#d9b24a', '#5fa58a', '#d77a61'][i], 0.28 + i * 0.2, 0.92, 0.4);
    k.box(CREAM, 0.6, 0.24, 0.02, 0.44, 0.5, 0.395).bar(BRASS, [0.55, 1.15, -0.2], [0.55, 1.65, -0.2], 0.07, 8).bar(BRASS, [0.55, 1.65, -0.2], [0, 1.65, -0.2], 0.07, 8);
  },
  tree: (k, color, seed) => {
    k.post('#9a5f45', 0.26, 0.36, 0.36, 0, 0, 0, 12).post(DARK, 0.31, 0.31, 0.02, 0, 0.35, 0, 12).post('#7a543b', 0.07, 0.05, 0.75, 0, 0.35, 0, 7);
    const paint = color ?? LEAF;
    for (let i = 0; i < 6; i++) k.add(new THREE.IcosahedronGeometry(0.33 + some(seed + i) * 0.16, 1), lighter(paint, some(seed + i * 3) * 0.12 - 0.05), Math.cos(i * 2.1) * 0.28, 1.2 + (i % 3) * 0.24, Math.sin(i * 2.1) * 0.28);
  },
  rocket: (k, color) => {
    const paint = color ?? '#e6ddd6';
    k.lathe(paint, [[0.38, 0], [0.55, 0.3], [0.58, 0.9], [0.44, 1.6], [0.2, 2.1], [0, 2.35]], 0, 0.35, 0, 20).post('#d77a61', 0.2, 0.0, 0.5, 0, 2.2, 0, 14).post(IRON, 0.36, 0.28, 0.2, 0, 0.16, 0, 14);
    for (let i = 0; i < 4; i++) k.model(new Kit().box('#d77a61', 0.07, 0.8, 0.42, 0, 0, 0.66), 0, 0, 0, i * 1.571);
    k.add(new THREE.CylinderGeometry(0.17, 0.17, 0.06, 18), BRASS, 0, 1.45, 0.55, [Math.PI / 2, 0, 0]).add(new THREE.CylinderGeometry(0.12, 0.12, 0.08, 18), '#8fc7de', 0, 1.45, 0.56, [Math.PI / 2, 0, 0]);
  },
  lens: (k) => {
    k.post(IRON, 1.25, 1.15, 0.36, 0, 0, 0, 28).post(BRASS, 0.95, 0.95, 0.1, 0, 0.36, 0, 28).post(BRASS, 0.95, 0.7, 0.16, 0, 1.72, 0, 28);
    for (let i = 0; i < 8; i++) k.bar(BRASS, [Math.cos(i * 0.785) * 0.9, 0.4, Math.sin(i * 0.785) * 0.9], [Math.cos(i * 0.785) * 0.9, 1.75, Math.sin(i * 0.785) * 0.9], 0.03);
  },
  lift: (k) => {
    k.box(IRON, 0.98, 0.05, 0.98).box(BRASS, 0.98, 1.75, 0.06, 0, 0, -0.46);
    for (const x of [-0.46, 0.46]) k.box(BRASS, 0.06, 1.75, 0.98, x, 0, 0);
    for (let i = 0; i < 6; i++) k.box('#e2b866', 0.03, 1.55, 0.03, -0.36 + i * 0.145, 0.08, 0.46);
    k.box(IRON, 0.98, 0.1, 0.98, 0, 1.72, 0).add(ball(0.05, 8), '#2fe0a0', 0, 1.78, 0.5);
  },
  stairs: (k) => {
    // It winds round a post, up into the next floor and down from it
    k.post(BRASS, 0.05, 0.05, 3.1, 0, 0, 0, 8);
    for (let i = 0; i < 14; i++) {
      const a = i * 0.52;
      k.model(new Kit().box(WOOD, 0.24, 0.05, 0.46, 0, 0, 0.25).bar(BRASS, [0, 0.05, 0.45], [0, 0.6, 0.45], 0.012), 0, 0.1 + i * 0.215, 0, a);
    }
  },
  stairhead: (k) => {
    // Where the stairs end: a well with a railing round it
    k.box('#2a2036', 0.94, 0.02, 0.94).post(BRASS, 0.05, 0.05, 0.75, 0, 0, 0, 8);
    for (let i = 0; i < 3; i++) k.model(new Kit().box(WOOD, 0.24, 0.05, 0.46, 0, 0, 0.25), 0, 0.03 + i * 0.05, 0, 0.2 + i * 0.52);
    for (const [a, b] of [[[-0.46, -0.46], [0.46, -0.46]], [[-0.46, -0.46], [-0.46, 0.46]], [[0.46, -0.46], [0.46, 0.46]]]) {
      k.bar(BRASS, [a[0], 0.72, a[1]], [b[0], 0.72, b[1]], 0.028);
      for (let i = 0; i < 4; i++) k.bar(BRASS, [a[0] + ((b[0] - a[0]) * i) / 3, 0, a[1] + ((b[1] - a[1]) * i) / 3], [a[0] + ((b[0] - a[0]) * i) / 3, 0.72, a[1] + ((b[1] - a[1]) * i) / 3], 0.016);
    }
  },
  desk: (k, color) => {
    const paint = color ?? WOOD;
    k.box(paint, 1.86, 0.07, 0.86, 0, 0.7, 0);
    for (const x of [-0.65, 0.65]) k.box(lighter(paint, -0.08), 0.48, 0.7, 0.76, x, 0, 0).box(BRASS, 0.14, 0.025, 0.02, x, 0.52, 0.39).box(BRASS, 0.14, 0.025, 0.02, x, 0.3, 0.39);
    k.box('#3f7f78', 0.7, 0.012, 0.46, 0.05, 0.77, 0.08).box(CREAM, 0.22, 0.02, 0.3, 0, 0.78, 0.1, 0.2).box('#a8483f', 0.2, 0.08, 0.28, -0.6, 0.77, -0.1, 0.3).post(CREAM, 0.05, 0.05, 0.1, 0.66, 0.77, 0.15);
    k.bar(BRASS, [0.55, 0.77, -0.25], [0.55, 1.05, -0.25], 0.014).add(new THREE.CapsuleGeometry(0.055, 0.2, 4, 10), '#3f8a5c', 0.55, 1.07, -0.2, [0, 0, Math.PI / 2]);
  },
  table: (k, color, seed) => {
    const paint = color ?? '#a26c45';
    k.box(paint, 1.8, 0.07, 0.86, 0, 0.68, 0);
    legs(k, lighter(paint, -0.1), 1.7, 0.78, 0.68);
    k.lathe('#e8dfd4', [[0.05, 0], [0.12, 0.05], [0.13, 0.08]], -0.4, 0.75, 0.05).post(BOOKS[Math.floor(some(seed) * 7)], 0.08, 0.06, 0.16, 0.35, 0.75, -0.12).box(BOOKS[Math.floor(some(seed + 1) * 7)], 0.3, 0.05, 0.22, 0.05, 0.75, 0.1, some(seed));
    for (const x of [-0.45, 0.45]) k.post(DARK, 0.15, 0.16, 0.42, x, 0, 0.36);
  },
  cafe: (k, color) => {
    k.post(IRON, 0.2, 0.05, 0.05, 0, 0, 0, 14).bar(IRON, [0, 0, 0], [0, 0.68, 0], 0.035).post(color ?? CREAM, 0.36, 0.36, 0.045, 0, 0.68, 0, 24);
    k.post('#e58f76', 0.045, 0.055, 0.08, 0.12, 0.725, 0.06).post('#8fb7c9', 0.03, 0.04, 0.14, -0.1, 0.725, -0.06).add(ball(0.05, 8), '#e58f76', -0.1, 0.92, -0.06);
    for (const [x, z] of [[-0.36, 0.16], [0.36, -0.16]]) k.post('#c97b5a', 0.13, 0.15, 0.42, x, 0, z, 14);
  },
  counter: (k, color) => {
    const paint = color ?? '#6d8f86';
    k.box(DARK, 1.96, 0.08, 0.72, 0, 0, -0.04).box(paint, 2, 0.76, 0.8, 0, 0.08, -0.04).box(CREAM, 2.02, 0.07, 0.92, 0, 0.84, 0);
    for (const x of [-0.66, 0, 0.66]) k.box(lighter(paint, 0.09), 0.58, 0.58, 0.02, x, 0.16, 0.37).add(ball(0.025, 6), BRASS, x + 0.2, 0.6, 0.39);
    k.lathe('#c97b5a', [[0.06, 0], [0.14, 0.09]], -0.55, 0.91, 0).add(ball(0.06, 8), '#d77a61', -0.58, 1.0, 0).add(ball(0.06, 8), '#d9b24a', -0.5, 1.0, 0.03);
  },
  stove: (k) => {
    k.box(IRON, 0.96, 0.86, 0.84, 0, 0, -0.04).box('#2a2a38', 0.94, 0.03, 0.8, 0, 0.86, -0.04).box('#d77a61', 0.56, 0.32, 0.02, 0, 0.26, 0.385).box(STEEL, 0.6, 0.03, 0.05, 0, 0.66, 0.41);
    k.post(STEEL, 0.17, 0.17, 0.2, -0.2, 0.89, -0.16, 16).post('#b2433f', 0.13, 0.15, 0.12, 0.22, 0.89, 0.08, 16);
  },
  sink: (k) => {
    k.box('#cfd9d6', 0.94, 0.8, 0.8, 0, 0, -0.06).box(CREAM, 0.98, 0.06, 0.88, 0, 0.8, -0.03).box('#7f9aa6', 0.62, 0.015, 0.46, 0, 0.855, 0.04).bar(STEEL, [0, 0.86, -0.3], [0, 1.1, -0.3], 0.025).bar(STEEL, [0, 1.1, -0.3], [0, 1.08, -0.08], 0.022);
  },
  sofa: (k, color) => cushions(k, color ?? '#b8604f', 1.94),
  armchair: (k, color) => cushions(k, color ?? '#3f7f78', 0.98),
  bench: (k, color) => {
    const paint = color ?? '#a26c45';
    for (let i = 0; i < 3; i++) k.box(paint, 1.8, 0.05, 0.13, 0, 0.4, -0.16 + i * 0.16);
    for (const x of [-0.72, 0.72]) k.box(IRON, 0.07, 0.4, 0.46, x, 0, 0);
  },
  bed: (k, color) => {
    const paint = color ?? '#c46f8e';
    k.box(WOOD, 1.8, 0.24, 1.92, 0, 0.06, 0).box(CREAM, 1.72, 0.2, 1.84, 0, 0.28, 0.02).box(paint, 1.8, 0.1, 1.3, 0, 0.42, 0.3).box(lighter(paint, 0.12), 1.82, 0.03, 0.26, 0, 0.52, -0.24).box(DARK, 1.88, 0.95, 0.1, 0, 0.06, -0.93);
    for (const x of [-0.43, 0.43]) k.add(new THREE.CapsuleGeometry(0.15, 0.4, 4, 10).scale(1, 0.62, 1), '#fff4e4', x, 0.55, -0.62, [0, 0, Math.PI / 2]);
  },
  bath: (k, color) => {
    const paint = color ?? '#f2ebe2';
    k.add(new THREE.CapsuleGeometry(0.4, 0.95, 6, 20).rotateZ(Math.PI / 2).scale(1, 0.72, 1), paint, 0, 0.36, 0).box('#9fd0dd', 1.4, 0.02, 0.6, 0, 0.6, 0);
    for (let i = 0; i < 7; i++) k.add(ball(0.09 + some(i) * 0.07, 8), '#ffffff', -0.55 + i * 0.17, 0.63, some(i * 3) * 0.3 - 0.15);
    k.bar(BRASS, [0.78, 0.5, 0], [0.78, 0.95, 0], 0.03).bar(BRASS, [0.78, 0.95, 0], [0.6, 0.93, 0], 0.03);
  },
  case: (k, color, seed) => {
    k.box(DARK, 0.76, 0.62, 0.76).box(BRASS, 0.8, 0.05, 0.8, 0, 0.62, 0);
    // The glass is a frame: its panes would hide what is inside
    for (const x of [-0.36, 0.36]) for (const z of [-0.36, 0.36]) k.box(BRASS, 0.025, 0.5, 0.025, x, 0.66, z);
    for (const s of [-0.36, 0.36]) k.box(BRASS, 0.74, 0.025, 0.025, 0, 1.15, s).box(BRASS, 0.025, 0.025, 0.74, s, 1.15, 0);
    k.box('#7d3b46', 0.4, 0.06, 0.4, 0, 0.67, 0);
    const paint = color ?? BOOKS[Math.floor(some(seed) * 7)];
    const kind = Math.floor(some(seed * 7) * 4);
    if (kind === 0) k.lathe(paint, [[0.05, 0], [0.13, 0.08], [0.14, 0.17], [0.05, 0.27], [0.075, 0.33]], 0, 0.73, 0);
    else if (kind === 1) k.add(ball(0.12).scale(1, 1.3, 1), paint, 0, 0.88, 0);
    else if (kind === 2) k.box('#e2c79b', 0.24, 0.14, 0.18, 0, 0.73, 0).gable(paint, 0.27, 0.12, 0.22, 0, 0.87, 0);
    else k.lathe(paint, [[0.12, 0], [0.13, 0.12]], 0, 0.75, 0).add(new THREE.TorusGeometry(0.06, 0.018, 6, 14), paint, 0.15, 0.82, 0);
  },
  plant: (k, color, seed) => {
    k.lathe(color ?? ['#d77a61', '#e2c79b', '#5c7fa8'][Math.floor(some(seed) * 3)], [[0.17, 0], [0.26, 0.3], [0.28, 0.38], [0.2, 0.36]], 0, 0, 0, 14);
    for (let i = 0; i < 11; i++) {
      const a = i * 2.4;
      const lean = 0.35 + some(seed + i) * 0.7;
      const leaf = ball(0.12, 8).scale(0.75, 2.4, 0.18).translate(0, 0.28, 0);
      k.add(leaf, lighter(LEAF, some(seed + i * 2) * 0.16 - 0.06), Math.sin(a) * 0.04, 0.38, Math.cos(a) * 0.04, [lean * Math.cos(a), a * 0.3, -lean * Math.sin(a)]);
    }
  },
  globe: (k) => {
    k.post(WOOD, 0.24, 0.2, 0.06, 0, 0, 0, 16).bar(WOOD, [0, 0, 0], [0, 0.45, 0], 0.035).add(new THREE.TorusGeometry(0.33, 0.022, 6, 28), BRASS, 0, 0.8, 0, [0, 0.6, 0.4]).add(ball(0.29, 18), '#5c93b0', 0, 0.8, 0);
    for (let i = 0; i < 6; i++) k.add(ball(0.1, 7), '#9db36a', Math.sin(i * 1.9) * 0.2, 0.8 + Math.sin(i * 2.7) * 0.15, Math.cos(i * 1.9) * 0.2);
  },
  telescope: (k) => {
    for (let i = 0; i < 3; i++) k.bar(WOOD, [0, 0.8, 0], [Math.sin(i * 2.1) * 0.34, 0, Math.cos(i * 2.1) * 0.34], 0.025);
    k.bar(BRASS, [0, 0.72, 0.3], [0, 1.25, -0.45], 0.085, 14).bar('#3f5f88', [0, 0.87, 0.09], [0, 1.18, -0.35], 0.1, 14).add(ball(0.06, 8), BRASS, 0, 0.84, 0);
  },
  piano: (k, color) => {
    const paint = color ?? '#2f2638';
    const lid = new THREE.Shape();
    lid.moveTo(-0.85, 0.5).lineTo(0.85, 0.5).lineTo(0.85, 0.1).bezierCurveTo(0.8, -0.5, 0.2, -0.3, 0.1, -0.9).bezierCurveTo(-0.2, -1.1, -0.85, -1, -0.85, -0.7);
    k.add(new THREE.ExtrudeGeometry(lid, { depth: 0.28, bevelEnabled: false }).rotateX(Math.PI / 2), paint, 0, 0.92, 0).box(paint, 1.7, 0.16, 0.32, 0, 0.6, 0.62).box(CREAM, 1.46, 0.03, 0.2, 0, 0.76, 0.65);
    for (let i = 0; i < 12; i++) k.box('#1c1626', 0.045, 0.03, 0.12, -0.66 + i * 0.12, 0.785, 0.61);
    for (const [x, z] of [[-0.7, 0.55], [0.7, 0.55], [-0.5, -0.75]]) k.post(paint, 0.05, 0.08, 0.62, x, 0, z);
    k.box(CREAM, 0.44, 0.32, 0.02, 0, 0.93, 0.35);
  },
  barrel: (k, color) => {
    const paint = color ?? '#a26c45';
    k.lathe(paint, [[0.31, 0], [0.4, 0.28], [0.41, 0.46], [0.32, 0.84], [0.3, 0.84], [0.28, 0.8], [0, 0.8]], 0, 0, 0, 18);
    for (const [y, r] of [[0.14, 0.365], [0.68, 0.365]]) k.add(new THREE.TorusGeometry(r, 0.022, 6, 24), IRON, 0, y, 0, [Math.PI / 2, 0, 0]);
  },
  basket: (k, color) => {
    k.lathe(color ?? '#d2a672', [[0.3, 0], [0.4, 0.6], [0.43, 0.62], [0.38, 0.6], [0.35, 0.5], [0, 0.5]], 0, 0, 0, 16);
    for (const y of [0.16, 0.34, 0.52]) k.add(new THREE.TorusGeometry(0.31 + y * 0.16, 0.018, 5, 22), '#a87a4a', 0, y, 0, [Math.PI / 2, 0, 0]);
    k.add(ball(0.24, 8).scale(1, 0.45, 1), '#f2ebe2', -0.06, 0.58, 0).add(ball(0.18, 8).scale(1, 0.5, 1), '#8fb7c9', 0.14, 0.62, 0.08);
  },
  sacks: (k, color) => {
    const paint = color ?? '#c9ab80';
    for (const [x, z, s] of [[-0.2, 0.08, 1], [0.22, -0.08, 0.94], [0, 0.1, 0.8]]) {
      const y = s === 0.8 ? 0.42 : 0;
      k.add(ball(0.3, 10).scale(s, s * 1.05, s * 0.85), paint, x, y + 0.29, z).post(lighter(paint, -0.1), 0.05, 0.11, 0.12, x, y + 0.55 * s, z);
    }
  },
  cake: (k, color) => {
    const paint = color ?? '#f0b8b0';
    k.post(DARK, 0.3, 0.3, 0.5, 0, 0, 0, 16).post(CREAM, 0.42, 0.42, 0.04, 0, 0.5, 0, 24).post(paint, 0.33, 0.33, 0.22, 0, 0.54, 0, 24).post('#fff4e4', 0.24, 0.24, 0.18, 0, 0.76, 0, 24).post(paint, 0.15, 0.15, 0.14, 0, 0.94, 0, 20).add(ball(0.05, 8), '#b2433f', 0, 1.12, 0);
    for (let i = 0; i < 10; i++) k.add(ball(0.04, 6), '#fff4e4', Math.cos(i * 0.628) * 0.32, 0.77, Math.sin(i * 0.628) * 0.32);
  },
  conveyor: (k, color, seed) => {
    k.box(IRON, 2.96, 0.12, 0.7, 0, 0.56, 0).box('#33303f', 2.9, 0.03, 0.56, 0, 0.68, 0);
    for (const x of [-1.3, 0, 1.3]) for (const z of [-0.26, 0.26]) k.box(STEEL, 0.07, 0.56, 0.07, x, 0, z);
    for (let i = 0; i < 6; i++) k.box(color ?? BOOKS[Math.floor(some(seed + i) * 7)], 0.26, 0.18, 0.26, -1.2 + i * 0.48, 0.71, some(seed + i * 2) * 0.12 - 0.06, some(seed + i) - 0.5);
  },
  fountain: (k) => {
    k.lathe(STONE, [[0.96, 0], [0.98, 0.34], [0.84, 0.36], [0.8, 0.12], [0, 0.12]], 0, 0, 0, 28).post('#6fb3cc', 0.82, 0.82, 0.02, 0, 0.26, 0, 28).post(STONE, 0.14, 0.1, 0.6, 0, 0.1, 0, 12).lathe(STONE, [[0.06, 0], [0.4, 0.14], [0.42, 0.18], [0, 0.12]], 0, 0.7, 0, 20).post('#a8dcea', 0.36, 0.36, 0.02, 0, 0.84, 0, 20).add(ball(0.09, 10), '#cfeef5', 0, 0.98, 0);
  },
  aquarium: (k) => {
    k.box(DARK, 1.84, 0.5, 0.7).box(IRON, 1.8, 0.04, 0.66, 0, 1.16, 0);
    for (const x of [-0.88, 0.88]) for (const z of [-0.31, 0.31]) k.box(IRON, 0.03, 0.66, 0.03, x, 0.5, z);
  },
  boat: (k, color) => {
    const paint = color ?? '#b8604f';
    const hull = new THREE.SphereGeometry(1, 20, 8, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2).scale(1.85, 0.75, 0.72);
    // Seen from above, so the inside is its own floor of planks
    k.add(hull, paint, 0, 0.88, 0).add(new THREE.CircleGeometry(1, 32).rotateX(-Math.PI / 2).scale(1.62, 1, 0.6), '#8a5a3c', 0, 0.5, 0).add(new THREE.TorusGeometry(1, 0.05, 6, 32).rotateX(Math.PI / 2).scale(1.85, 1, 0.72), CREAM, 0, 0.88, 0);
    for (const x of [-0.7, 0.1, 0.8]) k.box(WOOD, 0.28, 0.05, 1.16, x, 0.72, 0);
    for (const x of [-0.9, 0.9]) k.box(DARK, 0.16, 0.34, 1.1, x, 0, 0);
    k.bar(CREAM, [-1.1, 0.86, 0.4], [1.2, 1, -0.3], 0.03);
  },
  dinosaur: (k) => {
    // Doris, a long-necked skeleton on a plinth
    const bone = '#efe2c8';
    k.box(DARK, 5.8, 0.16, 1.8).box('#8a7a5c', 5.6, 0.03, 1.6, 0, 0.16, 0);
    const spine: [number, number][] = [[-2.7, 0.45], [-2.2, 0.62], [-1.6, 0.86], [-1, 1.08], [-0.4, 1.2], [0.2, 1.22], [0.8, 1.2], [1.25, 1.36], [1.6, 1.66], [1.95, 1.92], [2.3, 2.02]];
    spine.slice(1).forEach(([x, y], i) => k.bar(bone, [...spine[i], 0] as [number, number, number], [x, y, 0], 0.045));
    spine.forEach(([x, y]) => k.add(ball(0.085, 8), bone, x, y, 0));
    for (let i = 0; i < 7; i++) {
      const x = -0.75 + i * 0.25;
      k.add(new THREE.TorusGeometry(0.34 - Math.abs(i - 3) * 0.035, 0.026, 5, 14, Math.PI * 1.45).rotateZ(Math.PI * 0.775 - Math.PI / 2).rotateY(Math.PI / 2), bone, x, 0.94, 0);
    }
    for (const x of [-0.8, 0.85]) for (const z of [-0.36, 0.36]) k.bar(bone, [x, 1.1, z * 0.5], [x + 0.1, 0.66, z], 0.05).bar(bone, [x + 0.1, 0.66, z], [x - 0.02, 0.2, z], 0.042).box(bone, 0.24, 0.05, 0.15, x + 0.05, 0.18, z);
    k.add(ball(0.17, 10).scale(1.5, 0.8, 0.85), bone, 2.5, 2.02, 0).box(bone, 0.3, 0.04, 0.16, 2.56, 1.86, 0).add(ball(0.035, 6), DARK, 2.5, 2.08, 0.13).box(BRASS, 0.5, 0.05, 0.02, 1.8, 0.06, 0.91);
  },
  trolley: (k) => {
    for (const y of [0.24, 0.66]) k.box(BRASS, 0.8, 0.04, 0.56, 0, y, 0);
    legs(k, BRASS, 0.84, 0.6, 0.86, 0.035);
    k.add(new THREE.SphereGeometry(0.19, 16, 8, 0, Math.PI * 2, 0, Math.PI / 2), '#dfe6ea', -0.14, 0.7, 0).add(ball(0.03, 6), BRASS, -0.14, 0.9, 0).post('#5fa58a', 0.05, 0.03, 0.28, 0.22, 0.7, 0.08).lathe('#f0b8b0', [[0.1, 0], [0.12, 0.1]], 0.1, 0.28, 0);
  },
  bell: (k) => {
    k.box(WOOD, 0.6, 0.72, 0.6).box(DARK, 0.68, 0.05, 0.68, 0, 0.72, 0).lathe(BRASS, [[0.2, 0], [0.18, 0.05], [0.12, 0.16], [0, 0.2]], 0, 0.77, 0).add(ball(0.03, 6), BRASS, 0, 0.99, 0);
  },
};

export function lighter(paint: string, by: number) {
  const c = new THREE.Color(paint);
  const hsl = c.getHSL({ h: 0, s: 0, l: 0 });
  return `#${c.setHSL(hsl.h, hsl.s, Math.min(1, Math.max(0, hsl.l + by))).getHexString()}`;
}

export function propModel(kind: string, color: string | null, seed: number): Kit {
  const kit = new Kit();
  (MODELS[kind] ?? MODELS.crates)(kit, color, seed);
  return kit;
}

/** The part of a lamp that shines, or null. */
export function glowModel(kind: string): Kit | null {
  const kit = new Kit();
  switch (kind) {
    case 'pendant':
      return kit.lathe('#ffffff', [[0.3, 0], [0.24, 0.12], [0.06, 0.24]], 0, 2.12, 0, 18);
    case 'lamp':
      return kit.lathe('#ffffff', [[0.27, 0], [0.16, 0.34], [0, 0.34]], 0, 1.05, 0, 18);
    case 'lantern':
      return kit.post('#ffffff', 0.1, 0.14, 0.3, 0, 1.46, 0, 6);
    case 'aquarium':
      return kit.box('#4fb6c9', 1.74, 0.6, 0.6, 0, 0.52, 0);
    case 'lens':
      return kit.lathe('#ffffff', [[0.3, 0], [0.72, 0.3], [0.8, 0.62], [0.72, 0.95], [0.3, 1.24]], 0, 0.46, 0, 24);
    default:
      return null;
  }
}

const THINGS: Record<string, (k: Kit) => void> = {
  painting: (k) => k.box(BRASS, 0.62, 0.46, 0.05).box('#8fb7c9', 0.5, 0.34, 0.02, 0, 0.06, 0.025).box('#e58f76', 0.5, 0.12, 0.02, 0, 0.06, 0.03).add(new THREE.CylinderGeometry(0.06, 0.06, 0.02, 12), CREAM, 0.12, 0.3, 0.03, [Math.PI / 2, 0, 0]),
  cat: (k) => {
    const fur = '#e09a4f';
    k.add(ball(0.17).scale(0.9, 0.95, 1.25), fur, 0, 0.17, 0).add(ball(0.125), fur, 0, 0.38, 0.16).add(ball(0.06, 8).scale(1.1, 0.7, 0.8), CREAM, 0, 0.34, 0.26);
    for (const x of [-0.07, 0.07]) k.add(new THREE.ConeGeometry(0.045, 0.1, 4), fur, x, 0.51, 0.15).add(ball(0.016, 6), '#2a2036', x * 0.7, 0.4, 0.275);
    k.bar(fur, [0, 0.14, -0.18], [0.14, 0.12, -0.34], 0.04).bar(fur, [0.14, 0.12, -0.34], [0.16, 0.38, -0.36], 0.035);
  },
  book: (k) => k.box('#a8483f', 0.36, 0.1, 0.46).box(CREAM, 0.34, 0.07, 0.44, 0.02, 0.015, 0).box(BRASS, 0.18, 0.012, 0.18, 0, 0.1, 0),
  cake: (k) => k.post(CREAM, 0.26, 0.26, 0.03, 0, 0, 0, 20).post('#f0b8b0', 0.2, 0.2, 0.17, 0, 0.03, 0, 20).post('#fff4e4', 0.13, 0.13, 0.12, 0, 0.2, 0, 18).add(ball(0.04, 8), '#b2433f', 0, 0.35, 0),
  teapot: (k) => k.lathe('#5c7fa8', [[0.09, 0], [0.18, 0.1], [0.17, 0.2], [0.07, 0.28], [0, 0.29]], 0, 0, 0).add(ball(0.03, 8), CREAM, 0, 0.31, 0).bar('#5c7fa8', [0.14, 0.1, 0], [0.29, 0.25, 0], 0.03).add(new THREE.TorusGeometry(0.09, 0.02, 6, 14), '#5c7fa8', -0.18, 0.15, 0),
  statuette: (k) => k.box(DARK, 0.2, 0.06, 0.2).add(ball(0.11).scale(1, 1, 1.3), BRASS, 0, 0.2, 0).bar(BRASS, [0, 0.22, 0.08], [0, 0.42, 0.1], 0.03).add(ball(0.055, 8), BRASS, 0, 0.44, 0.12),
  violin: (k) => k.add(ball(0.14).scale(1, 0.3, 1), '#a5552f', 0, 0.06, 0.14).add(ball(0.11).scale(1, 0.3, 1), '#a5552f', 0, 0.06, -0.06).box(DARK, 0.035, 0.03, 0.42, 0, 0.09, -0.2).box(DARK, 0.06, 0.05, 0.06, 0, 0.08, -0.43),
  letter: (k) => k.box(CREAM, 0.42, 0.025, 0.28).add(new THREE.CylinderGeometry(0.045, 0.045, 0.02, 12), '#b2433f', 0, 0.035, 0),
  egg: (k) => k.post(BRASS, 0.1, 0.06, 0.06).add(ball(0.13).scale(1, 1.32, 1), '#8fc7b4', 0, 0.21, 0).add(new THREE.TorusGeometry(0.128, 0.014, 6, 20), BRASS, 0, 0.21, 0, [Math.PI / 2, 0, 0]),
  plant: (k) => propInto(k, 'plant', 0.62),
  robot: (k) => {
    k.box('#6f9aa0', 0.24, 0.22, 0.18, 0, 0.08, 0).box(CREAM, 0.2, 0.15, 0.16, 0, 0.32, 0).bar(IRON, [0, 0.47, 0], [0, 0.55, 0], 0.01).add(ball(0.025, 6), '#d77a61', 0, 0.56, 0);
    for (const x of [-0.05, 0.05]) k.add(ball(0.022, 6), '#2a2036', x, 0.4, 0.085).box(IRON, 0.07, 0.08, 0.1, x * 1.3, 0, 0);
  },
  hat: (k) => k.post('#3b3350', 0.27, 0.27, 0.025, 0, 0, 0, 22).post('#3b3350', 0.16, 0.175, 0.24, 0, 0.02, 0, 22).post('#b2433f', 0.165, 0.165, 0.05, 0, 0.03, 0, 22),
};

const ITEMS: Record<string, (k: Kit) => void> = {
  mop: (k) => {
    k.post('#5c93b0', 0.13, 0.17, 0.24, 0.16, 0, 0, 16).bar(WOOD, [-0.12, 0.12, 0], [0.06, 1.15, 0], 0.02);
    for (let i = 0; i < 7; i++) k.bar(CREAM, [-0.12, 0.16, 0], [-0.12 + Math.cos(i * 0.9) * 0.13, 0.01, Math.sin(i * 0.9) * 0.13], 0.028);
  },
  clipboard: (k) => k.box(WOOD, 0.3, 0.42, 0.025, 0, 0.02, 0).box('#fff8ec', 0.25, 0.34, 0.012, 0, 0.04, 0.018).box(STEEL, 0.12, 0.05, 0.03, 0, 0.4, 0.015).box('#8b8490', 0.17, 0.015, 0.01, 0, 0.28, 0.026).box('#8b8490', 0.17, 0.015, 0.01, 0, 0.21, 0.026),
  toolbox: (k) => k.box('#c8453b', 0.46, 0.2, 0.24).box(IRON, 0.46, 0.03, 0.24, 0, 0.2, 0).bar(STEEL, [-0.13, 0.23, 0], [-0.13, 0.33, 0], 0.014).bar(STEEL, [0.13, 0.23, 0], [0.13, 0.33, 0], 0.014).bar(STEEL, [-0.13, 0.33, 0], [0.13, 0.33, 0], 0.018),
  flowers: (k) => {
    k.add(new THREE.ConeGeometry(0.14, 0.34, 12, 1, true), '#e8dfd4', 0, 0.17, 0, [Math.PI, 0, 0]);
    for (let i = 0; i < 8; i++) k.add(ball(0.055, 7), ['#e58f76', '#f0d27a', '#c46f8e', '#fff4e4'][i % 4], Math.cos(i * 2.4) * 0.1, 0.38 + (i % 3) * 0.04, Math.sin(i * 2.4) * 0.1);
  },
  parcel: (k) => k.box('#c89a63', 0.4, 0.28, 0.32).box('#5fa58a', 0.41, 0.285, 0.05).box('#5fa58a', 0.05, 0.285, 0.33).box(CREAM, 0.12, 0.01, 0.09, 0.12, 0.285, 0.09),
  tray: (k) => k.post('#dfe6ea', 0.26, 0.28, 0.025, 0, 0, 0, 24).add(new THREE.SphereGeometry(0.2, 18, 8, 0, Math.PI * 2, 0, Math.PI / 2), '#eef2f4', 0, 0.025, 0).add(ball(0.03, 8), BRASS, 0, 0.24, 0),
};

function propInto(k: Kit, kind: string, size: number) {
  k.ready(propModel(kind, null, 1).build().scale(size, size, size));
}

/** What the errand is about. */
export function smallModel(name: string): THREE.BufferGeometry {
  const kit = new Kit();
  (THINGS[name] ?? THINGS.letter)(kit);
  return kit.build();
}

/** Something that a sneaker can carry. */
export function itemModel(name: string): THREE.BufferGeometry {
  const kit = new Kit();
  (ITEMS[name] ?? ITEMS.parcel)(kit);
  return kit.build();
}
