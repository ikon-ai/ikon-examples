import * as THREE from 'three';
import { type Day, FATE } from '../day';
import { GLOW, Kit, PAINT, sign } from '../kit';
import { AWNINGS, type Look, TAU, WALLS } from '../look';
import { hut } from './groups';
import type { Premises, Spot } from './plan';

/** Which places somebody has at a time of the day. */
function taken(day: Day, minute: number, places: number): Uint8Array {
  const has = new Uint8Array(places);
  for (const v of day.visits) if (v.fate === FATE.served && v.place >= 0 && v.place < places && v.arrives <= minute && v.leaves > minute) has[v.place] = 1;
  return has;
}

/** Grows and shrinks things that come and go. */
class Growing {
  private readonly sizes: Float32Array;
  constructor(count: number) {
    this.sizes = new Float32Array(count);
  }
  step(n: number, wanted: number, dt: number) {
    this.sizes[n] += (wanted - this.sizes[n]) * (1 - Math.exp(-dt * 7));
    return this.sizes[n];
  }
}

function tent(kind: number, color: string): THREE.BufferGeometry {
  const kit = new Kit();
  if (kind === 0) {
    const shape = new THREE.Shape([new THREE.Vector2(-0.85, 0), new THREE.Vector2(0.85, 0), new THREE.Vector2(0, 1.15)]);
    kit.add(new THREE.ExtrudeGeometry(shape, { depth: 1.7, bevelEnabled: true, bevelSize: 0.03, bevelThickness: 0.03, bevelSegments: 2 }), color, [0, 0, -0.85]);
    kit.add(new THREE.ConeGeometry(0.42, 0.85, 3), '#4C4A46', [0, 0.36, 0.86], { y: Math.PI / 2 }, [0.12, 1, 0.9]);
  } else if (kind === 1) {
    kit.add(new THREE.SphereGeometry(1, 20, 10, 0, TAU, 0, Math.PI / 2), color, [0, 0, 0], {}, [0.95, 0.95, 0.95]);
    kit.add(new THREE.SphereGeometry(0.42, 14, 8, 0, TAU, 0, Math.PI / 2), '#FFFDF6', [0, 0, 0.62], {}, [0.9, 1.25, 0.9]);
  } else {
    kit.block(2, 1.05, 1.15, '#FFFDF6', 0, 0.28, 0, {}, 0.3).block(2.02, 0.26, 1.17, color, 0, 0.55, 0, {}, 0.1).block(0.5, 0.36, 0.04, '#BFE0E8', 0.35, 0.86, 0.58);
    for (const z of [-0.5, 0.5]) kit.add(new THREE.CylinderGeometry(0.22, 0.22, 0.14, 16), '#33302F', [-0.1, 0.22, z], { x: Math.PI / 2 });
  }
  return kit.geometry();
}

/** A pitch for each place: on a campsite with a tent or a caravan when it is taken, or with a cabin whose window is lit then. */
export function camp(look: Look, places: number): Premises {
  const group = new THREE.Group();
  const kit = new Kit();
  const glow = new Kit();
  const color = AWNINGS[look.awning];
  const shown = Math.min(Math.max(places, 1), 40);
  const size = Math.min(1, Math.sqrt(16 / shown));
  const spots: Spot[] = [];
  const perRow = Math.ceil(Math.sqrt(shown * 2.1));
  const rows = Math.ceil(shown / perRow);
  for (let n = 0; n < shown; n++) {
    const row = Math.floor(n / perRow);
    const inRow = Math.min(perRow, shown - row * perRow);
    const z = -1.25 - row * (5.6 / Math.max(rows, 2));
    const half = Math.min(6.9, Math.sqrt(Math.max(4, 82 - (z - 1) * (z - 1))) - 0.9);
    spots.push({ x: inRow === 1 ? 0 : -half + (n % perRow) * ((2 * half) / (inRow - 1)), z, yaw: Math.sin(n * 7) * 0.4 });
  }
  for (const s of spots) kit.add(new THREE.CylinderGeometry(1.12 * size, 1.16 * size, 0.05, 28), '#D8C79C', [s.x, 0.03, s.z]).post(0.035, 0.035, 0.42, '#8A5D36', s.x + 1.15 * size, 0, s.z + 0.5 * size, 6);
  // The hut where guests say hello
  kit.block(1.8, 1.5, 1.4, WALLS[look.wall], 5.4, 0, 6.6, { y: -0.5 }).add(new THREE.ConeGeometry(1.6, 0.95, 4), color, [5.4, 1.95, 6.6], { y: Math.PI / 4 - 0.5 });
  glow.block(0.5, 0.5, 0.06, '#ffffff', 4.9, 0.7, 7.12, { y: -0.5 });
  // A fire for the evening
  for (let i = 0; i < 7; i++) kit.ball(0.12, '#9A968C', -4.7 + Math.cos((i / 7) * TAU) * 0.42, 0.06, 6.9 + Math.sin((i / 7) * TAU) * 0.42, [1, 0.7, 1], 6);
  kit.post(0.06, 0.06, 0.7, '#6B4A33', -4.7, 0.1, 6.9, 6, { z: 1.4 }).post(0.06, 0.06, 0.7, '#6B4A33', -4.7, 0.1, 6.9, 6, { z: 1.4, y: 1.4 });
  const flame = new THREE.Mesh(new THREE.ConeGeometry(0.2, 0.55, 8).translate(0, 0.3, 0), GLOW);
  flame.position.set(-4.7, 0.05, 6.9);
  group.add(kit.mesh(), glow.mesh(GLOW), flame);
  const board = sign(look.name, 2.6, 0.55, color, '#FFFDF6');
  board.position.set(5.5, 2.75, 6.7);
  board.rotation.y = -0.15;
  group.add(board, new Kit().post(0.05, 0.05, 2.6, '#8A5D36', 5.5, 0, 6.55, 8).mesh());
  const isCabins = look.premises === 'Cabins';
  if (isCabins) {
    const huts = new Kit();
    for (const s of spots) hut(huts, s.x, s.z, size, color, '#C68B4E');
    group.add(huts.mesh());
  }
  const lit = spots.map((s) => {
    const pane = new THREE.Mesh(new THREE.BoxGeometry(0.42, 0.34, 0.05), new THREE.MeshStandardMaterial({ color: '#FFE3A8', emissive: '#FFB650', emissiveIntensity: 0.7 }));
    pane.position.set(s.x + 0.32 * size, 0.63 * size, s.z + 0.72 * size);
    pane.visible = false;
    if (isCabins) group.add(pane);
    return pane;
  });
  const tents = isCabins ? lit : spots.map((s, n) => {
    const mesh = new THREE.Mesh(tent(n % 5 === 4 ? 2 : (n * 7) % 2, AWNINGS[(n * 3 + look.awning) % AWNINGS.length]), PAINT);
    mesh.castShadow = mesh.receiveShadow = true;
    mesh.position.set(s.x, 0.05, s.z);
    mesh.rotation.y = s.yaw;
    group.add(mesh);
    return mesh;
  });
  const growing = new Growing(shown);
  let last = 0;
  return {
    group,
    line: (n) => ({ x: 3.6 - n * 0.6, z: 5.2, yaw: Math.PI / 2 }),
    served: () => ({ x: 4, z: 5.4, yaw: 0.6 }),
    staff: (s) => ({ x: 4 - s * 0.7, z: 6.6, yaw: -0.3 }),
    place: (n) => {
      const s = spots[n % shown];
      return { x: s.x - 0.75 * size, z: s.z + 1 * size, yaw: 0.3 };
    },
    rest: 0,
    show: (day, minute, dark, now) => {
      const has = taken(day, minute, shown);
      const dt = Math.min(0.1, now - last);
      last = now;
      tents.forEach((t, n) => {
        const s = growing.step(n, has[n], dt);
        t.visible = s > 0.02;
        t.scale.set(size * s, size * s * (1 + Math.sin(s * Math.PI) * 0.15), size * s);
      });
      const burns = dark * (0.85 + Math.sin(now * 13) * 0.12 + Math.sin(now * 7.3) * 0.1);
      flame.scale.set(1, Math.max(0.01, burns), 1);
    },
  };
}

/** A hotel or a lighthouse. A window is lit for each room that is taken. */
export function house(look: Look, places: number): Premises {
  const group = new THREE.Group();
  const kit = new Kit();
  const color = AWNINGS[look.awning];
  const wall = WALLS[look.wall];
  const isTower = look.premises === 'Lighthouse';
  const rooms = Math.min(Math.max(places, 1), 32);
  const windows: Spot[] = [];
  let door: Spot = { x: 0, z: -0.6, yaw: Math.PI };
  let lens: THREE.Mesh | null = null;
  if (isTower) {
    const height = 7.4;
    const x = 0;
    const z = -3.6;
    const bands = 6;
    for (let i = 0; i < bands; i++) {
      const r = (y: number) => 1.7 - (y / height) * 0.75;
      const y0 = (i / bands) * height;
      kit.post(r(y0 + height / bands), r(y0), height / bands, i % 2 ? '#FFFDF6' : color, x, y0, z, 40);
    }
    kit.post(1.35, 1.2, 0.18, '#4C4A46', x, height, z, 32).post(0.72, 0.72, 1.15, '#BFE0E8', x, height + 0.18, z, 20).add(new THREE.ConeGeometry(1, 0.8, 24), color, [x, height + 1.72, z]).ball(0.13, '#F2B233', x, height + 2.2, z);
    for (let i = 0; i < 14; i++) kit.post(0.025, 0.025, 0.5, '#4C4A46', x + Math.cos((i / 14) * TAU) * 1.22, height + 0.18, z + Math.sin((i / 14) * TAU) * 1.22, 6);
    kit.add(new THREE.TorusGeometry(1.22, 0.03, 6, 40), '#4C4A46', [x, height + 0.68, z], { x: Math.PI / 2 });
    kit.block(3, 1.7, 2.4, wall, 3.1, 0, -3.1, {}, 0.05).add(new THREE.CylinderGeometry(1.45, 1.45, 3.3, 3), color, [3.1, 2.15, -3.1], { z: Math.PI / 2, x: Math.PI / 2 }, [0.72, 1, 1]);
    lens = new THREE.Mesh(new THREE.SphereGeometry(0.4, 16, 12), GLOW);
    lens.position.set(x, height + 0.72, z);
    group.add(lens);
    door = { x: 3, z: -1.7, yaw: Math.PI };
    kit.block(0.62, 1.15, 0.08, '#8A5D36', 3, 0, -1.88);
    for (let n = 0; n < rooms; n++) {
      const level = 1.3 + ((n % 8) / Math.max(1, Math.min(rooms, 8) - 0.5)) * 4.6;
      windows.push({ x: x + (n >= 8 ? 0.7 : 0) * (n % 2 ? 1 : -1), y: level, z: z + (1.7 - (level / height) * 0.75) - 0.02, yaw: 0 });
    }
  } else {
    const perFloor = Math.max(2, Math.ceil(Math.sqrt(rooms * 1.7)));
    const floors = Math.ceil(rooms / perFloor);
    const wide = Math.min(11.5, perFloor * 1.35 + 0.8);
    const high = floors * 1.45 + 1.5;
    const front = -1.5;
    kit.block(wide, high, 3.6, wall, 0, 0, front - 1.8, {}, 0.06).block(wide + 0.3, 0.16, 3.9, '#FFFDF6', 0, high, front - 1.8);
    kit.add(new THREE.CylinderGeometry(2.35, 2.35, wide + 0.4, 3), color, [0, high + 0.75, front - 1.8], { x: Math.PI / 2, z: Math.PI / 2 }, [0.62, 1, 1]);
    kit.block(wide + 0.1, 0.35, 0.08, color, 0, 0, front + 0.02).block(0.8, 1.2, 0.1, '#8A5D36', 0, 0.02, front + 0.04).block(1.3, 0.1, 0.7, color, 0, 1.34, front + 0.36);
    for (const x of [-1, 1]) kit.post(0.24, 0.18, 0.4, '#D98A5B', x, 0, front + 0.4).ball(0.33, '#6FA04B', x, 0.65, front + 0.4);
    door = { x: 0, z: front + 0.25, yaw: Math.PI };
    for (let n = 0; n < rooms; n++) {
      const floor = Math.floor(n / perFloor);
      windows.push({ x: ((n % perFloor) - (perFloor - 1) / 2) * ((wide - 0.6) / perFloor), y: 1.85 + floor * 1.45, z: front + 0.03, yaw: 0 });
    }
    const board = sign(look.name, Math.min(3.6, wide * 0.8), 0.6, color, '#FFFDF6');
    board.position.set(0, 1.62, front + 0.75);
    group.add(board);
  }
  const lit = windows.map((w) => {
    kit.block(0.72, 0.88, 0.07, '#FFFDF6', w.x, w.y! - 0.44, w.z, {}, 0.02);
    const pane = new THREE.Mesh(new THREE.BoxGeometry(0.56, 0.72, 0.05), new THREE.MeshStandardMaterial({ color: '#7F98A3', emissive: '#FFB650', emissiveIntensity: 0, roughness: 0.25 }));
    pane.position.set(w.x, w.y!, w.z + 0.03);
    group.add(pane);
    return pane;
  });
  if (isTower) {
    const board = sign(look.name, 2.4, 0.5, color, '#FFFDF6');
    board.position.set(3.1, 1.45, -1.84);
    group.add(board);
  }
  group.add(kit.mesh());
  const growing = new Growing(rooms);
  const [empty, warm] = [new THREE.Color('#7F98A3'), new THREE.Color('#FFE3A8')];
  let last = 0;
  return {
    group,
    line: (n) => ({ x: door.x - n * 0.6, z: 1.4, yaw: Math.PI / 2 }),
    served: () => door,
    staff: (s) => ({ x: door.x + 0.95 + s * 0.6, z: door.z + 0.5, yaw: 0.2 }),
    place: () => door,
    rest: 0,
    isIndoors: true,
    show: (day, minute, dark, now) => {
      const has = taken(day, minute, rooms);
      const dt = Math.min(0.1, now - last);
      last = now;
      lit.forEach((pane, n) => {
        const on = growing.step(n, has[n], dt);
        pane.material.color.lerpColors(empty, warm, on);
        pane.material.emissiveIntensity = on * (0.25 + dark * 1.6);
      });
      if (lens) lens.scale.setScalar(1 + dark * 0.2 * (1 + Math.sin(now * 2)));
    },
  };
}
