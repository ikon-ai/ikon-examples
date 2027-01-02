import * as THREE from 'three';
import { randomFrom } from '../ground';
import { leaves, lump, merge, part, type Paint } from './clay';

/** What stands on the ground. The order is that of Kind in Rules/World.cs. */
export const KIND = ['tree', 'bush', 'rock', 'field', 'hut', 'fire', 'flowers', 'stones', 'tower', 'bench', 'lantern', 'shrine', 'boat', 'fish'] as const;
export type Kind = (typeof KIND)[number];

/** What a shrine shows. The order is that of Sign in Rules/World.cs. */
export const SIGN = ['word', 'rain', 'tree', 'star', 'fish', 'rock', 'flight', 'sheep'] as const;

const V = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);
const at = (g: THREE.BufferGeometry, x: number, y: number, z: number) => g.translate(x, y, z);
const tube = (top: number, bottom: number, high: number, sides = 8) => new THREE.CylinderGeometry(top, bottom, high, sides);
const dot = (r: number, wide = 10, high = 8) => new THREE.SphereGeometry(r, wide, high);

/** A crown: a dark heart with leaves all over it. */
function crown(x: number, y: number, z: number, size: THREE.Vector3, count: number, leaf: number, low: Paint, high: Paint, random: () => number): THREE.BufferGeometry[] {
  const dark = new THREE.Color(low).multiplyScalar(0.62);
  return [part(lump(1, 2, 0.06, random).scale(size.x * 0.86, size.y * 0.86, size.z * 0.86).translate(x, y, z), dark, low, 0, 0.5), leaves(V(x, y, z), size, count, leaf, low, high, random, 0.5)];
}

const round = () => {
  const r = randomFrom(3);
  return merge([
    part(at(tube(0.05, 0.1, 0.8, 7), 0, 0.36, 0), '#5d4037', '#8a6248'),
    ...crown(0, 1.02, 0, V(0.5, 0.46, 0.5), 380, 0.08, '#2f7a45', '#9ccf57', r),
    ...crown(0.3, 0.84, 0.12, V(0.27, 0.25, 0.27), 140, 0.07, '#2c7144', '#8ac450', r),
    ...crown(-0.28, 0.9, -0.1, V(0.29, 0.26, 0.29), 140, 0.07, '#2f7a45', '#a7d65e', r),
  ]);
};

const poplar = () => {
  const r = randomFrom(8);
  return merge([
    part(at(tube(0.045, 0.08, 0.6, 7), 0, 0.26, 0), '#5d4037', '#8a6248'),
    ...crown(0, 1.12, 0, V(0.26, 0.72, 0.26), 360, 0.075, '#3a7f5b', '#a9cf62', r),
  ]);
};

const blossom = () => {
  const r = randomFrom(21);
  const trunk = at(tube(0.05, 0.1, 0.72, 7).rotateZ(0.12), 0.0, 0.32, 0);
  return merge([
    part(trunk, '#53353f', '#7d5560'),
    part(at(tube(0.03, 0.045, 0.4, 6).rotateZ(-0.7), 0.14, 0.68, 0), '#6b4650'),
    ...crown(-0.12, 0.98, 0.04, V(0.42, 0.33, 0.4), 300, 0.07, '#d9688f', '#ffd3d6', r),
    ...crown(0.3, 0.88, -0.02, V(0.27, 0.23, 0.27), 150, 0.065, '#e07a93', '#ffe3dc', r),
  ]);
};

const pine = () => {
  const r = randomFrom(5);
  const parts = [part(at(tube(0.04, 0.09, 0.5, 7), 0, 0.2, 0), '#5a3c33', '#7d5846')];
  const tiers = 9;
  const spokes = 11;
  for (let i = 0; i < tiers; i++) {
    const t = i / (tiers - 1);
    const wide = 0.52 * (1 - t) ** 0.85 + 0.07;
    const skirt = new THREE.ConeGeometry(wide, 0.36, spokes * 2, 2, true);
    const p = skirt.getAttribute('position');
    const longs = Array.from({ length: spokes }, () => 1 + r() * 0.24);
    for (let k = 0; k < p.count; k++) {
      const out = Math.hypot(p.getX(k), p.getZ(k)) / wide;
      const step = Math.round(((Math.atan2(p.getZ(k), p.getX(k)) + Math.PI) / (Math.PI * 2)) * spokes * 2) % (spokes * 2);
      // Every second point is a branch that sticks out and hangs down
      const reach = 1 + (step % 2 ? longs[(step - 1) / 2] - 1 : -0.42) * out;
      p.setXYZ(k, p.getX(k) * reach, p.getY(k) - (step % 2 ? 0.1 * out * out : -0.03 * out), p.getZ(k) * reach);
    }
    skirt.computeVertexNormals();
    const tip = new THREE.Color('#4b9a78').lerp(new THREE.Color('#9fd0a0'), t * 0.6);
    parts.push(part(at(skirt.rotateY(r() * 6), 0, 0.42 + t * 1.2, 0), tip, '#1d5148', 0, 0.3));
  }
  return merge(parts);
};

const TREES = [round, poplar, blossom, pine];

function bush(): THREE.BufferGeometry {
  const r = randomFrom(12);
  return merge([...crown(0, 0.2, 0, V(0.36, 0.26, 0.34), 120, 0.075, '#3b7440', '#86b84e', r), ...crown(0.24, 0.15, 0.12, V(0.2, 0.17, 0.2), 50, 0.07, '#3b7440', '#7cae49', r)]);
}

/** The berries of a bush, which are there only when it can be picked. */
function berries(): THREE.BufferGeometry {
  const parts: THREE.BufferGeometry[] = [];
  for (let i = 0; i < 17; i++) {
    const a = i * 2.4;
    const up = 0.35 + (i / 17) * 1.0;
    parts.push(part(at(dot(0.04, 6, 5), Math.cos(a) * Math.sin(up) * 0.39, 0.2 + Math.cos(up) * 0.29, Math.sin(a) * Math.sin(up) * 0.37), '#c81f4a', '#ff5a6e', 0.05));
  }
  return merge(parts);
}

const rock = (seed: number) => {
  const r = randomFrom(seed);
  return merge([part(lump(0.34, 2, 0.13, r, 0.8).translate(0, 0.17, 0), '#77687f', '#c4b6bd'), part(lump(0.17, 1, 0.12, r, 0.75).translate(0.32, 0.07, 0.12), '#6d5f76', '#b3a5b0'), part(lump(0.2, 2, 0.05, r, 0.35).translate(-0.05, 0.4, 0), '#7a9a4c', '#a6bf5c')]);
};

function flowers(look: number): THREE.BufferGeometry {
  const r = randomFrom(look + 30);
  const colors = [['#ff8a5c', '#ffd166'], ['#f45b8d', '#ffb3c7'], ['#7a6ff0', '#c5b8ff'], ['#fff3e0', '#ffd34d']][look % 4];
  const parts: THREE.BufferGeometry[] = [];
  for (let i = 0; i < 11; i++) {
    const a = i * 2.4;
    const out = 0.1 + 0.105 * Math.sqrt(i);
    const high = 0.13 + r() * 0.13;
    const [x, z] = [Math.cos(a) * out, Math.sin(a) * out];
    parts.push(part(at(tube(0.008, 0.01, high, 4), x, high / 2, z), '#4b7f3b', '#6fa14b', 0, 1));
    for (let k = 0; k < 5; k++) {
      const b = (k / 5) * 6.283;
      parts.push(part(at(dot(0.034, 6, 4).scale(1, 0.45, 1), x + Math.cos(b) * 0.036, high, z + Math.sin(b) * 0.036), colors[0], colors[1], 0.04, 1));
    }
    parts.push(part(at(dot(0.024, 6, 4), x, high + 0.012, z), '#ffcf4a', '#fff0a8', 0.06, 1));
  }
  return merge(parts);
}

/** The soil of a field, dry or wet. */
function soil(water: number): THREE.BufferGeometry {
  const dry = new THREE.Color('#c79c6a').lerp(new THREE.Color('#5d3f35'), Math.min(1, water / 2.5));
  const parts = [part(at(new THREE.CylinderGeometry(0.66, 0.72, 0.09, 28), 0, 0.02, 0), dry.clone().multiplyScalar(0.8), dry)];
  for (let i = -3; i <= 3; i++) {
    const long = 2 * Math.sqrt(Math.max(0.05, 0.62 ** 2 - (i * 0.17) ** 2));
    parts.push(part(at(new THREE.CapsuleGeometry(0.042, long * 0.9, 3, 7).rotateZ(Math.PI / 2), 0, 0.068, i * 0.17), dry.clone().multiplyScalar(0.72), dry.clone().lerp(new THREE.Color('#ffffff'), 0.1)));
  }
  for (let i = 0; i < 12; i++) {
    const a = (i / 12) * 6.283;
    parts.push(part(at(tube(0.018, 0.022, 0.22, 5), Math.cos(a) * 0.74, 0.1, Math.sin(a) * 0.74), '#7c5a44', '#b48a66'));
  }
  return merge(parts);
}

/** What grows on a field: green first, and golden when it is ripe. */
function crop(size: number): THREE.BufferGeometry {
  const r = randomFrom(4);
  const ripe = Math.max(0, (size - 0.55) / 0.45);
  const low = new THREE.Color('#6fa84a').lerp(new THREE.Color('#d9a441'), ripe);
  const high = new THREE.Color('#b5d964').lerp(new THREE.Color('#ffd977'), ripe);
  const parts: THREE.BufferGeometry[] = [];
  for (let row = -3; row <= 3; row++) {
    const half = Math.sqrt(Math.max(0.03, 0.56 ** 2 - (row * 0.17) ** 2));
    for (let x = -half; x <= half; x += 0.095) {
      const tall = (0.07 + 0.32 * size) * (0.8 + r() * 0.4);
      const stalk = new THREE.ConeGeometry(0.026, tall, 4).translate(x + (r() - 0.5) * 0.03, 0.09 + tall / 2, row * 0.17 + (r() - 0.5) * 0.03);
      parts.push(part(stalk, low, high, 0, 0.9));
      if (ripe > 0.3) parts.push(part(at(dot(0.03, 6, 5).scale(1, 1.9, 1), x, 0.09 + tall, row * 0.17), '#e8b04a', '#ffe39a', 0.03, 0.9));
    }
  }
  return merge(parts);
}

const HOUSES = [['#f6e2c6', '#d9674f'], ['#f3cfae', '#c98a3c'], ['#efe3d8', '#7f6fae'], ['#f7d9c4', '#4f8f8a'], ['#e9dcc0', '#b5576b'], ['#dfe3d3', '#cf7f3e']];

/** One layer of a straw roof, with uneven ends that hang down. */
function straw(wide: number, high: number, random: () => number): THREE.BufferGeometry {
  const g = new THREE.ConeGeometry(wide, high, 72, 2, true).toNonIndexed();
  const p = g.getAttribute('position');
  const ends = Array.from({ length: 73 }, () => random());
  for (let i = 0; i < p.count; i++) {
    const out = Math.hypot(p.getX(i), p.getZ(i)) / wide;
    const end = ends[Math.round(((Math.atan2(p.getX(i), p.getZ(i)) + Math.PI) / (Math.PI * 2)) * 72) % 72];
    const reach = 1 + (end - 0.5) * 0.1 * out;
    p.setXYZ(i, p.getX(i) * reach, p.getY(i) - out ** 3 * (0.03 + end * 0.09), p.getZ(i) * reach);
  }
  g.computeVertexNormals();
  return g;
}

/** A house with a thick round roof of straw. built: 0 to 1. */
function hut(look: number, built: number): THREE.BufferGeometry {
  const r = randomFrom(look * 5 + 1);
  const [wall, door] = HOUSES[(look - 1 + HOUSES.length) % HOUSES.length];
  const parts: THREE.BufferGeometry[] = [];
  const walls = Math.min(1, built / 0.6);
  const body = new THREE.CylinderGeometry(0.47, 0.54, 0.62 * walls, 22, 3);
  const p = body.getAttribute('position');
  for (let i = 0; i < p.count; i++) {
    const n = 1 + 0.03 * Math.sin(p.getY(i) * 9 + Math.atan2(p.getZ(i), p.getX(i)) * 4);
    p.setXYZ(i, p.getX(i) * n, p.getY(i), p.getZ(i) * n);
  }
  body.computeVertexNormals();
  parts.push(part(at(body, 0, 0.31 * walls - 0.03, 0), new THREE.Color(wall).multiplyScalar(0.78), wall));
  // Without a roof it is dark inside
  if (built <= 0.6) parts.push(part(at(new THREE.CylinderGeometry(0.4, 0.4, 0.01, 22), 0, 0.62 * walls - 0.022, 0), '#4a3140', '#6b4a55'));
  for (let i = 0; i < 13; i++) {
    const a = (i / 13) * 6.283;
    parts.push(part(at(lump(0.085, 1, 0.12, r), Math.cos(a) * 0.55, 0.02, Math.sin(a) * 0.55), '#7f7283', '#b9abb0'));
  }
  if (built > 0.35) {
    parts.push(part(at(new THREE.BoxGeometry(0.24, 0.4, 0.06), 0, 0.2, 0.52), new THREE.Color(door).multiplyScalar(0.75), door));
    parts.push(part(at(new THREE.CylinderGeometry(0.12, 0.12, 0.06, 16, 1, false, 0, Math.PI).rotateX(Math.PI / 2).rotateZ(Math.PI / 2), 0, 0.4, 0.52), door));
    parts.push(part(at(dot(0.02, 6, 5), 0.075, 0.22, 0.56), '#ffe08a'));
    for (const a of [1.0, -1.0, 2.5]) {
      const [x, z] = [Math.sin(a) * 0.505, Math.cos(a) * 0.505];
      parts.push(part(new THREE.CylinderGeometry(0.1, 0.1, 0.05, 16).rotateX(Math.PI / 2).rotateY(a).translate(x, 0.36, z), '#8a6248'));
      parts.push(part(new THREE.CylinderGeometry(0.078, 0.078, 0.06, 16).rotateX(Math.PI / 2).rotateY(a).translate(x * 1.01, 0.36, z * 1.01), '#ffcf70', '#ffe3a0', 0.85));
    }
  }
  if (built > 0.6) {
    const high = 0.72 * ((built - 0.6) / 0.4);
    for (let i = 0; i < 4; i++) {
      const t = i / 4;
      parts.push(part(at(straw(0.78 * (1 - t * 0.72), high * 0.62, r), 0, 0.56 + high * (0.27 + t * 0.66), 0), new THREE.Color('#94632c').lerp(new THREE.Color('#b9823c'), t), new THREE.Color('#e3b45c').lerp(new THREE.Color('#f6d684'), t)));
    }
    if (built >= 1) {
      parts.push(part(at(tube(0.07, 0.08, 0.36, 8), 0.3, 0.98, -0.16), '#8f7f8b', '#c9bcc0'));
      parts.push(part(at(lump(0.07, 1, 0.1, r), 0, 0.6 + high * 1.13, 0), door));
    }
  } else {
    // The poles of what will be a roof
    for (let i = 0; i < 6; i++) {
      const a = (i / 6) * 6.283;
      parts.push(part(tube(0.022, 0.026, 0.9, 5).translate(Math.cos(a) * 0.5, 0.42, Math.sin(a) * 0.5), '#8a6248', '#c49a70'));
    }
  }
  return merge(parts);
}

function firewood(): THREE.BufferGeometry {
  const r = randomFrom(2);
  const parts: THREE.BufferGeometry[] = [];
  for (let i = 0; i < 6; i++) parts.push(part(tube(0.045, 0.055, 0.5, 7).translate(0, 0.2, 0).rotateZ(0.75).rotateY((i / 6) * 6.283), '#4c3029', '#8b5c41'));
  for (let i = 0; i < 11; i++) {
    const a = (i / 11) * 6.283;
    parts.push(part(at(lump(0.085, 1, 0.14, r, 0.85), Math.cos(a) * 0.4, 0.03, Math.sin(a) * 0.4), '#6d5f76', '#b9acb4'));
  }
  for (let i = 0; i < 4; i++) {
    const a = 0.5 + i * 1.6;
    parts.push(part(new THREE.CapsuleGeometry(0.085, 0.42, 4, 9).rotateZ(Math.PI / 2).rotateY(-a + Math.PI / 2).translate(Math.cos(a) * 0.86, 0.07, Math.sin(a) * 0.86), '#7b563f', '#b98a63'));
  }
  return merge(parts);
}

function pile(size: number, many: number, wide: number): THREE.BufferGeometry {
  const r = randomFrom(17);
  const parts: THREE.BufferGeometry[] = [];
  let high = 0;
  const count = Math.max(1, Math.ceil(size * many));
  for (let i = 0; i < count; i++) {
    const s = wide * (1 - (i / many) * 0.62);
    parts.push(part(lump(s, 2, 0.07, r, 0.42).rotateY(r() * 6).translate((r() - 0.5) * 0.06, high + s * 0.36, (r() - 0.5) * 0.06), i % 2 ? '#8b7a90' : '#a08a86', i % 2 ? '#d1c2c6' : '#e6d2bf'));
    high += s * 0.68;
  }
  return merge(parts);
}

/** A crooked tower to the sky. */
function tower(size: number): THREE.BufferGeometry {
  const r = randomFrom(23);
  const parts: THREE.BufferGeometry[] = [];
  const floors = Math.max(1, Math.round(size * 7));
  for (let i = 0; i < floors; i++) {
    const wide = 0.42 - i * 0.034;
    const off = Math.sin(i * 1.9) * 0.05;
    for (let k = 0; k < 9; k++) {
      const a = (k / 9) * 6.283 + i * 0.35;
      parts.push(part(lump(0.155 - i * 0.008, 1, 0.1, r, 0.85).translate(Math.cos(a) * wide + off, 0.12 + i * 0.27, Math.sin(a) * wide), i % 2 ? '#9c8380' : '#8a7890', i % 2 ? '#edd6bd' : '#cfc0c8'));
    }
    parts.push(part(at(tube(wide * 0.92, wide, 0.27, 12), off, 0.12 + i * 0.27, 0), '#75657c', '#a4939d'));
  }
  const top = 0.12 + floors * 0.27;
  parts.push(part(at(tube(0.018, 0.022, 0.5, 5), 0, top + 0.12, 0), '#7c5a44'));
  parts.push(part(at(new THREE.ConeGeometry(0.1, 0.28, 3).rotateZ(-Math.PI / 2), 0.15, top + 0.3, 0), '#ff7a59', '#ffb08a', 0.1, 0.8));
  return merge(parts);
}

const bench = () =>
  merge([
    part(at(new THREE.BoxGeometry(0.78, 0.06, 0.26), 0, 0.24, 0), '#a5744d', '#dcae7f'),
    part(at(new THREE.BoxGeometry(0.78, 0.17, 0.05).rotateX(-0.15), 0, 0.46, -0.14), '#a5744d', '#dcae7f'),
    ...[-0.31, 0.31].flatMap((x) => [part(at(tube(0.03, 0.036, 0.25, 6), x, 0.11, 0.08), '#7c5a44'), part(at(tube(0.028, 0.036, 0.55, 6), x, 0.25, -0.12), '#7c5a44')]),
  ]);

const lantern = () =>
  merge([
    part(at(tube(0.026, 0.04, 0.92, 7), 0, 0.45, 0), '#5a4552', '#8a6f78'),
    part(at(tube(0.016, 0.016, 0.24, 5).rotateZ(Math.PI / 2), 0.1, 0.88, 0), '#5a4552'),
    part(at(dot(0.105, 14, 10), 0.2, 0.74, 0), '#ffbe55', '#ffe6a6', 1),
    part(at(new THREE.ConeGeometry(0.1, 0.07, 10), 0.2, 0.86, 0), '#5a4552'),
  ]);

function boat(): THREE.BufferGeometry {
  const hull = new THREE.SphereGeometry(0.5, 20, 10, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2).scale(1.25, 0.62, 0.5);
  return merge([
    part(at(hull, 0, 0.32, 0), '#b04a3f', '#ef8a62'),
    part(at(new THREE.CylinderGeometry(0.5, 0.5, 0.03, 20).scale(1.2, 1, 0.47), 0, 0.31, 0), '#d8a878'),
    part(at(tube(0.022, 0.03, 1.05, 6), 0.05, 0.8, 0), '#8a6248'),
    part(new THREE.ConeGeometry(0.38, 0.8, 3, 1).scale(1, 1, 0.12).translate(-0.15, 0.92, 0), '#fff1da', '#ffffff', 0, 0.12),
  ]);
}

const fish = () =>
  merge([
    part(at(dot(0.13, 12, 8).scale(1.6, 0.75, 0.55), 0, 0.07, 0), '#ffe9c9', '#ff8f5a'),
    part(at(new THREE.ConeGeometry(0.1, 0.16, 4).scale(1, 1, 0.35).rotateZ(-Math.PI / 2), -0.26, 0.07, 0), '#ff7a4d', '#ffb27a'),
    part(at(dot(0.02, 6, 5), 0.13, 0.1, 0.06), '#2c1b3d'),
  ]);

/** What stands on a shrine, so that everybody can see what the day was about. */
function sign(look: number, color: Paint): THREE.BufferGeometry[] {
  const bright = new THREE.Color(color).lerp(new THREE.Color('#ffffff'), 0.4);
  const glow = 0.55;
  const y = 0.86;
  switch (SIGN[look]) {
    case 'rain':
      return [part(at(dot(0.13, 14, 10), 0, y, 0), color, bright, glow), part(at(new THREE.ConeGeometry(0.115, 0.24, 14), 0, y + 0.15, 0), color, bright, glow)];
    case 'tree':
      return [part(at(dot(0.15, 12, 8).scale(0.5, 1, 0.28).rotateZ(-0.5), 0.09, y + 0.06, 0), color, bright, glow), part(at(dot(0.15, 12, 8).scale(0.5, 1, 0.28).rotateZ(0.5), -0.09, y + 0.06, 0), color, bright, glow), part(at(tube(0.015, 0.02, 0.24, 5), 0, y - 0.1, 0), color)];
    case 'star': {
      const star = new THREE.Shape();
      for (let i = 0; i < 10; i++) {
        const a = (i / 10) * 6.283 + Math.PI / 2;
        const s = i % 2 ? 0.085 : 0.2;
        if (i) star.lineTo(Math.cos(a) * s, Math.sin(a) * s);
        else star.moveTo(Math.cos(a) * s, Math.sin(a) * s);
      }
      return [part(at(new THREE.ExtrudeGeometry(star, { depth: 0.06, bevelSize: 0.02, bevelThickness: 0.02, bevelSegments: 2 }), 0, y + 0.06, -0.03), color, bright, glow)];
    }
    case 'fish':
      return [part(at(dot(0.13, 12, 8).scale(0.6, 1.5, 0.5), 0, y + 0.07, 0), color, bright, glow), part(at(new THREE.ConeGeometry(0.1, 0.14, 4).scale(1, 1, 0.35).rotateX(Math.PI), 0, y + 0.3, 0), color, bright, glow)];
    case 'rock':
      return [part(at(lump(0.17, 1, 0.14, randomFrom(6)), 0, y + 0.1, 0), color, bright, glow)];
    case 'flight':
      return [part(at(dot(0.07, 10, 8), 0, y + 0.18, 0), color, bright, glow), ...[-1, 1].map((s) => part(at(dot(0.17, 12, 8).scale(1, 0.26, 0.5).rotateZ(s * 0.5), s * 0.15, y + 0.12, 0), color, bright, glow))];
    case 'sheep':
      return [part(at(lump(0.15, 2, 0.1, randomFrom(3)).scale(1.25, 1, 1), 0, y + 0.1, 0), color, bright, glow), part(at(dot(0.07, 8, 6), 0.19, y + 0.14, 0), '#4b3a50')];
    default:
      // Waves of sound, for something that was said
      return [0.09, 0.16, 0.23].map((s) => part(at(new THREE.TorusGeometry(s, 0.022, 7, 26), 0, y + 0.1, 0), color, bright, glow));
  }
}

function shrine(look: number, color: Paint, built: number): THREE.BufferGeometry {
  const r = randomFrom(41);
  const parts = [part(at(new THREE.CylinderGeometry(0.42, 0.48, 0.12, 9), 0, 0.03, 0), '#8f7f93', '#c7b9c0')];
  if (built > 0.3) parts.push(part(at(new THREE.CylinderGeometry(0.29, 0.33, 0.14, 9), 0, 0.15, 0), '#a08a86', '#e0cdbd'));
  if (built > 0.6) parts.push(part(at(new THREE.CylinderGeometry(0.12, 0.17, 0.52, 8), 0, 0.44, 0), '#a08a86', '#f0dfcb'));
  if (built >= 1) {
    parts.push(...sign(look, color));
    for (let i = 0; i < 7; i++) {
      const a = (i / 7) * 6.283;
      parts.push(part(at(tube(0.022, 0.026, 0.09, 6), Math.cos(a) * 0.36, 0.13, Math.sin(a) * 0.36), '#fff3dc'), part(at(dot(0.02, 6, 5).scale(1, 1.6, 1), Math.cos(a) * 0.36, 0.2, Math.sin(a) * 0.36), '#ffb84d', '#ffe9a8', 1));
      parts.push(...(i % 2 ? [part(at(lump(0.05, 1, 0.1, r), Math.cos(a + 0.4) * 0.46, 0.05, Math.sin(a + 0.4) * 0.46), color, color)] : []));
    }
  }
  return merge(parts);
}

const kept = new Map<string, THREE.BufferGeometry>();

function keep(key: string, make: () => THREE.BufferGeometry): THREE.BufferGeometry {
  let g = kept.get(key);
  if (!g) kept.set(key, (g = make()));
  return g;
}

/** The shape of a thing as it is now. The same shape is made only once. size: 0 to 12, water: 0 to 4. */
export function shapeOf(kind: Kind, look: number, size: number, water: number, color: string): THREE.BufferGeometry[] {
  switch (kind) {
    case 'tree':
      return [keep(`tree-${look % 4}`, TREES[look % 4])];
    case 'bush':
      return size > 7 ? [keep('bush', bush), keep('berries', berries)] : [keep('bush', bush)];
    case 'rock':
      return [keep(`rock-${look % 3}`, () => rock(look % 3))];
    case 'field':
      return size > 0 ? [keep(`soil-${water}`, () => soil(water)), keep(`crop-${size}`, () => crop(size / 12))] : [keep(`soil-${water}`, () => soil(water))];
    case 'hut':
      return [keep(`hut-${look}-${size}`, () => hut(look, size / 12))];
    case 'fire':
      return [keep('fire', firewood)];
    case 'flowers':
      return [keep(`flowers-${look % 4}`, () => flowers(look))];
    case 'stones':
      return [keep(`stones-${size}`, () => pile(size / 12, 7, 0.26))];
    case 'tower':
      return [keep(`tower-${size}`, () => tower(size / 12))];
    case 'bench':
      return [keep('bench', bench)];
    case 'lantern':
      return [keep('lantern', lantern)];
    case 'shrine':
      return [keep(`shrine-${look}-${size}-${color}`, () => shrine(look, color, size / 12))];
    case 'boat':
      return [keep('boat', boat)];
    case 'fish':
      return [keep('fish', fish)];
  }
}

/** Things that grow or rise by getting bigger. The others are made anew for each stage. */
export const scaleOf = (kind: Kind, size: number) => {
  if (kind === 'tree') return 0.16 + (0.98 * size) / 12;
  if (kind === 'bush') return 0.72 + (0.28 * size) / 12;
  if (kind === 'flowers') return 0.35 + (0.65 * size) / 12;
  if (kind === 'rock') return 0.7 + (0.45 * size) / 12;
  if (kind === 'bench' || kind === 'lantern' || kind === 'boat') return 0.45 + (0.55 * size) / 12;
  return 1;
};

export function closeShapes() {
  kept.forEach((g) => g.dispose());
  kept.clear();
}
