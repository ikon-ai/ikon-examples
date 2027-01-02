import * as THREE from 'three';
import { GLOW, Kit, sign } from '../kit';
import { AWNINGS, isEdible, type Look, TAU, WALLS } from '../look';
import { type Premises, snake } from './plan';

const spread = (n: number, count: number, gap: number) => (n - (count - 1) / 2) * gap;

/** Stripes of an awning over a counter, sloping towards the customers. */
function awning(kit: Kit, width: number, depth: number, color: string, y: number, z: number, x = 0) {
  const count = Math.max(6, Math.round(width / 0.42));
  const w = width / count;
  for (let i = 0; i < count; i++) {
    const at = x - width / 2 + w * (i + 0.5);
    const paint = i % 2 ? '#FFFDF6' : color;
    kit.block(w * 0.995, 0.07, depth, paint, at, y, z, { x: 0.36 }, 0.01);
    kit.add(new THREE.CylinderGeometry(w / 2, w / 2, 0.06, 12, 1, false, -Math.PI / 2, Math.PI), paint, [at, y - depth * 0.17 - 0.02, z + depth * 0.47], { x: Math.PI / 2 });
  }
}

/** What stands on the roof and says from afar what is sold. */
function emblem(kit: Kit, look: Look, x: number, y: number, z: number) {
  switch (look.goods) {
    case 'IceCream':
      kit.add(new THREE.ConeGeometry(0.42, 1.15, 18), '#D89B4E', [x, y + 0.58, z], { x: Math.PI }).ball(0.52, '#F7B8C4', x, y + 1.35, z, [1, 0.9, 1], 18).ball(0.42, '#FFF3D6', x + 0.06, y + 1.9, z, [1, 0.9, 1], 18).ball(0.12, '#C5303E', x + 0.08, y + 2.32, z);
      break;
    case 'Coffee':
    case 'Drink':
      kit.post(0.5, 0.36, 0.95, '#FFFFFF', x, y + 0.1, z, 24).post(0.45, 0.45, 0.05, look.goods === 'Coffee' ? '#6B3F27' : '#F2B233', x, y + 1.01, z, 24).add(new THREE.TorusGeometry(0.25, 0.075, 10, 20), '#FFFFFF', [x + 0.55, y + 0.6, z]);
      break;
    case 'Bread':
      kit.add(new THREE.CapsuleGeometry(0.34, 0.9, 8, 18), '#D9A05B', [x, y + 0.5, z], { z: Math.PI / 2 });
      for (const at of [-0.4, 0, 0.4]) kit.block(0.1, 0.06, 0.5, '#F1D09A', x + at, y + 0.8, z, { y: 0.5 });
      break;
    case 'Flowers':
      for (let i = 0; i < 6; i++) kit.ball(0.27, '#FFFFFF', x + Math.cos((i / 6) * TAU) * 0.38, y + 0.75 + Math.sin((i / 6) * TAU) * 0.38, z, [1, 1, 0.5]);
      kit.ball(0.27, '#F2B233', x, y + 0.75, z + 0.08, [1, 1, 0.7]).post(0.05, 0.05, 0.5, '#5E9145', x, y, z);
      break;
    case 'Food':
      kit.block(1.15, 0.28, 0.75, '#D9A05B', x, y + 0.1, z, {}, 0.14).block(1.2, 0.1, 0.8, '#7FB256', x, y + 0.38, z).block(1.1, 0.14, 0.72, '#8A4B32', x, y + 0.46, z).add(new THREE.SphereGeometry(0.6, 20, 10, 0, TAU, 0, Math.PI / 2), '#E0A861', [x, y + 0.6, z], {}, [1, 0.72, 0.66]);
      break;
    default:
    // Nothing that would say something else
  }
}

/** Tables outside, for a stand that has seats. */
export function terrace(kit: Kit, color: string, seats: number): (n: number) => { x: number; z: number; yaw: number } {
  const tables = Math.min(6, Math.ceil(seats / 4));
  const middle = (t: number) => ({ x: t % 2 ? 6.4 : -6.4, z: [-0.7, 2.1, -3.2][Math.floor(t / 2)] });
  for (let t = 0; t < tables; t++) {
    const { x, z } = middle(t);
    kit.post(0.52, 0.52, 0.06, '#FFFDF6', x, 0.62, z, 24).post(0.05, 0.05, 0.62, '#4C4A46', x, 0, z).post(0.28, 0.3, 0.05, '#4C4A46', x, 0, z);
    for (let s = 0; s < 4; s++) {
      const a = (s / 4) * TAU + 0.78;
      kit.post(0.2, 0.17, 0.4, color, x + Math.cos(a) * 0.85, 0, z + Math.sin(a) * 0.85, 14);
    }
  }
  return (n) => {
    const at = middle(Math.floor(n / 4) % Math.max(1, tables));
    const a = ((n % 4) / 4) * TAU + 0.78;
    return { x: at.x + Math.cos(a) * 0.85, z: at.z + Math.sin(a) * 0.85, yaw: Math.atan2(-Math.cos(a), -Math.sin(a)) };
  };
}

/** A hut, a stall or a truck: a counter towards the pavement with a line before it. */
export function stand(look: Look, servers: number, seats: number): Premises {
  const group = new THREE.Group();
  const kit = new Kit();
  const glow = new Kit();
  const color = AWNINGS[look.awning];
  const wall = WALLS[look.wall];
  const open = Math.min(servers, 6);
  const width = Math.max(look.premises === 'Truck' ? 6 : 4.4, open * 1.15 + 1.2);
  const front = -1.1;
  if (look.premises === 'Truck') truck(kit, glow, width, color, wall, front);
  else if (look.premises === 'Stall') stall(kit, width, color, front, isEdible(look.goods));
  else kiosk(kit, glow, width, color, wall, front);
  // Nothing stands on a truck's hatch or a stall's cloth
  if (look.premises === 'Kiosk') emblem(kit, look, width / 2 - 1.05, 3.12, front - 1.35);
  for (let i = 0; isEdible(look.goods) && i < 3; i++) kit.post(0.11, 0.09, 0.22, ['#F7B8C4', '#FFF3D6', '#A9C96B'][i], width / 2 - 0.45 - i * 0.28, 1.0, front + 0.05, 12);
  const seat = terrace(kit, color, seats);
  const board = sign(look.name, look.premises === 'Truck' ? 2.7 : width * 0.72, 0.62, color, '#FFFDF6');
  if (look.premises === 'Truck') board.position.set(-width / 2 + 1.55, 2.62, front + 0.02);
  else board.position.set(look.premises === 'Stall' ? 0 : -0.45, look.premises === 'Stall' ? 3.2 : 3.36, front + (look.premises === 'Stall' ? 0.1 : 0.38));
  if (look.premises !== 'Truck') kit.block(width * 0.72 + 0.14, 0.76, 0.08, '#FFFDF6', board.position.x, board.position.y - 0.38, board.position.z - 0.06);
  group.add(board);
  group.add(kit.mesh());
  const lamps = glow.mesh(GLOW);
  lamps.castShadow = false;
  group.add(lamps);
  const shift = look.premises === 'Truck' ? 0.55 : 0;
  const line = snake({ x: shift + spread(open - 1, open, 1.05) + 1, z: 0.55, yaw: 0 }, 11, 0.6, 0.85, 1);
  return {
    group,
    line,
    served: (s) => ({ x: shift + spread(s % open, open, 1.05), z: -0.12, yaw: Math.PI }),
    staff: (s) => ({ x: shift + spread(s % open, open, 1.05) + 0.1, z: front - 0.62 - Math.floor(s / open) * 0.7, yaw: 0, y: 0.22 }),
    place: seat,
    rest: 1,
  };
}

function kiosk(kit: Kit, glow: Kit, width: number, color: string, wall: string, front: number) {
  const back = front - 2.5;
  kit.block(width + 0.5, 0.2, 3.1, '#C9A06B', 0, 0, front - 1.2, {}, 0.04);
  kit.block(width, 2.55, 0.14, wall, 0, 0.2, back);
  for (const side of [-1, 1]) kit.block(0.14, 2.55, 2.5, wall, (side * width) / 2, 0.2, front - 1.25);
  kit.block(width, 0.82, 0.16, color, 0, 0.2, front);
  for (let i = 0; i < width / 0.36; i++) kit.block(0.03, 0.8, 0.02, '#FFFDF6', -width / 2 + 0.2 + i * 0.36, 0.21, front + 0.085, {}, 0);
  kit.block(width + 0.25, 0.1, 0.62, '#E9CFA1', 0, 0.98, front + 0.1);
  kit.block(width, 0.36, 0.16, wall, 0, 2.4, front);
  kit.block(width + 0.5, 0.16, 3.1, '#FFFDF6', 0, 2.76, front - 1.2, {}, 0.07);
  kit.block(width + 0.7, 0.12, 3.3, color, 0, 2.92, front - 1.2, {}, 0.06);
  awning(kit, width + 0.2, 0.95, color, 2.5, front + 0.48);
  for (const x of [-0.8, 0, 0.8]) kit.block(0.6, 0.6, 0.05, ['#F7B8C4', '#FFF3D6', '#CFE3EA'][Math.round(x + 1)], x, 1.4, back + 0.12);
  kit.block(width * 0.8, 0.75, 0.6, '#FFFFFF', 0, 0.2, back + 0.45);
  for (const x of [-width / 2 + 0.35, 0, width / 2 - 0.35]) glow.ball(0.1, '#ffffff', x, 2.3, front - 0.25);
}

function stall(kit: Kit, width: number, color: string, front: number, hasFood: boolean) {
  for (const x of [-1, 1]) for (const z of [0.25, -1.9]) kit.post(0.055, 0.055, 2.5, '#B9824F', (x * width) / 2, 0, front + z, 10);
  const count = Math.round(width / 0.5);
  for (let i = 0; i < count; i++) {
    const x = -width / 2 + (width / count) * (i + 0.5);
    const paint = i % 2 ? '#FFFDF6' : color;
    kit.block(width / count, 0.06, 1.35, paint, x, 2.62, front - 0.28, { x: 0.32 }, 0).block(width / count, 0.06, 1.35, paint, x, 2.62, front - 1.42, { x: -0.32 }, 0).block(width / count, 0.3, 0.04, paint, x, 2.2, front + 0.36, {}, 0.015);
  }
  kit.block(width - 0.2, 0.9, 0.95, '#C68B4E', 0, 0, front - 0.05, {}, 0.04).block(width, 0.09, 1.1, '#E9CFA1', 0, 0.9, front - 0.05);
  for (let i = 0; i < 5; i++) {
    const x = -width / 2 + 0.6 + (i * (width - 1.2)) / 4;
    kit.block(0.62, 0.16, 0.5, '#A8713E', x, 0.98, front - 0.1);
    for (let k = 0; !hasFood && k < 3; k++) kit.block(0.15, 0.16 + ((i + k) % 3) * 0.06, 0.34, ['#2C6FB3', '#D9577E', '#F2B233', '#2F8F6B', '#6A58B8'][(i + k) % 5], x - 0.18 + k * 0.18, 1.1, front - 0.1, {}, 0.02);
    for (let k = 0; hasFood && k < 6; k++) kit.ball(0.1, ['#D9822B', '#7FB256', '#C5303E', '#F2B233', '#8A4B32'][i], x - 0.18 + (k % 3) * 0.18, 1.17, front - 0.2 + Math.floor(k / 3) * 0.2, [1, 1, 1], 8);
  }
}

function truck(kit: Kit, glow: Kit, width: number, color: string, wall: string, front: number) {
  const x0 = -width / 2;
  const depth = 2.3;
  const z = front - depth / 2;
  const hatch = width - 3.1;
  kit.block(width - 1.3, 0.72, depth, color, x0 + 1.3 + (width - 1.3) / 2, 0.42, z, {}, 0.12);
  kit.block(width - 1.3, 0.55, depth, wall, x0 + 1.3 + (width - 1.3) / 2, 2.35, z, {}, 0.16);
  kit.block(0.12, 1.4, depth, wall, width / 2 - 0.06, 1.05, z).block(width - 1.3, 1.4, 0.1, wall, x0 + 1.3 + (width - 1.3) / 2, 1.05, front - depth + 0.05);
  // The side with the name on it, beside the hatch
  kit.block(1.75, 2.3, 0.1, wall, x0 + 2.18, 0.6, front - 0.05);
  kit.block(1.5, 1.25, depth - 0.15, color, x0 + 0.75, 0.42, z, {}, 0.22).block(1.15, 1.05, depth - 0.25, color, x0 + 0.95, 1.5, z, {}, 0.25);
  kit.block(0.06, 0.72, depth - 0.6, '#BFE0E8', x0 + 0.36, 1.68, z, { z: -0.12 }).block(0.6, 0.62, 0.06, '#BFE0E8', x0 + 0.95, 1.7, front - 0.17);
  for (const x of [x0 + 0.95, width / 2 - 1.1]) for (const s of [front - 0.12, front - depth + 0.12]) kit.add(new THREE.CylinderGeometry(0.44, 0.44, 0.3, 24), '#33302F', [x, 0.44, s], { x: Math.PI / 2 }).add(new THREE.CylinderGeometry(0.2, 0.2, 0.32, 16), '#F4EDE0', [x, 0.44, s], { x: Math.PI / 2 });
  kit.block(hatch, 0.09, 0.5, '#E9CFA1', width / 2 - hatch / 2 - 0.1, 1.02, front + 0.12);
  awning(kit, hatch, 1.2, color, 2.62, front + 0.55, width / 2 - hatch / 2 - 0.1);
  for (let i = 0; i < 4; i++) glow.ball(0.075, '#ffffff', width / 2 - 0.5 - (i * (hatch - 0.8)) / 3, 2.3, front + 0.06);
}
