import * as THREE from 'three';
import { Kit } from './kit';
import { type Glow, lit } from './light';
import { NIGHT, WALL } from './look';
import { type Lamp, OUTSIDE, Plan, WINDOW } from './plan';
import { glowModel, lighter, propModel } from './props';

const FACADE = '#c98468';
const PLINTH = '#8a7078';

/** The pattern of each ground in Game/Catalog.cs, drawn light so that the room's colour tints it. One picture is two metres wide. */
const PATTERNS: Record<string, (g: CanvasRenderingContext2D, n: number) => void> = {
  wood: (g, n) => {
    for (let i = 0; i < 8; i++) {
      for (let j = 0; j < 2; j++) {
        const l = 80 + ((i * 7 + j * 5) % 6) * 2.6;
        g.fillStyle = `hsl(30 18% ${l}%)`;
        g.fillRect(((j * n) / 2 + ((i * 53) % 128)) % n, (i * n) / 8, n / 2 - 1.5, n / 8 - 1.5);
        const over = ((j * n) / 2 + ((i * 53) % 128)) % n + n / 2 - n;
        if (over > 0) g.fillRect(0, (i * n) / 8, over - 1.5, n / 8 - 1.5);
      }
    }
  },
  tiles: (g, n) => {
    for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) {
      g.fillStyle = `hsl(200 10% ${88 + ((i * 3 + j * 5) % 4) * 2.4}%)`;
      g.fillRect((i * n) / 4 + 2, (j * n) / 4 + 2, n / 4 - 3, n / 4 - 3);
    }
  },
  checker: (g, n) => {
    for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) {
      g.fillStyle = (i + j) % 2 ? '#ffffff' : '#8f8890';
      g.fillRect((i * n) / 4 + 1, (j * n) / 4 + 1, n / 4 - 2, n / 4 - 2);
    }
  },
  carpet: (g, n) => {
    g.fillStyle = '#dcd4d4';
    g.fillRect(0, 0, n, n);
    g.fillStyle = '#f6eeea';
    for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) {
      const [x, y] = [((i + 0.5 + (j % 2) * 0.5) * n) / 4, ((j + 0.5) * n) / 4];
      g.beginPath();
      g.moveTo(x, y - 9);
      g.lineTo(x + 6, y);
      g.lineTo(x, y + 9);
      g.lineTo(x - 6, y);
      g.fill();
    }
  },
  stone: (g, n) => {
    for (let i = 0; i < 2; i++) for (let j = 0; j < 2; j++) {
      g.fillStyle = `hsl(30 8% ${84 + ((i + j * 2) % 3) * 4}%)`;
      g.fillRect((i * n) / 2 + 1.5, (j * n) / 2 + 1.5, n / 2 - 3, n / 2 - 3);
    }
    g.fillStyle = '#ffffff22';
    for (let i = 0; i < 90; i++) g.fillRect((i * 71) % n, (i * 113) % n, 3, 2);
  },
  metal: (g, n) => {
    g.fillStyle = '#cfd3da';
    g.fillRect(0, 0, n, n);
    g.fillStyle = '#eef1f5';
    for (let i = 0; i < 8; i++) for (let j = 0; j < 8; j++) {
      g.save();
      g.translate(((i + 0.5) * n) / 8, ((j + 0.5) * n) / 8);
      g.rotate((i + j) % 2 ? 0.8 : -0.8);
      g.fillRect(-9, -2, 18, 4);
      g.restore();
    }
  },
  grass: (g, n) => {
    g.fillStyle = '#c9d2c0';
    g.fillRect(0, 0, n, n);
    for (let i = 0; i < 700; i++) {
      g.fillStyle = i % 3 ? '#dfe8d4' : '#a9b79f';
      g.fillRect((i * 97.3) % n, (i * 57.7) % n, 2, 5);
    }
  },
};

function pattern(ground: string) {
  const n = 256;
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = n;
  const g = canvas.getContext('2d')!;
  g.fillStyle = '#6f6670';
  g.fillRect(0, 0, n, n);
  (PATTERNS[ground] ?? PATTERNS.wood)(g, n);
  const map = new THREE.CanvasTexture(canvas);
  map.colorSpace = THREE.SRGBColorSpace;
  map.wrapS = map.wrapT = THREE.RepeatWrapping;
  map.anisotropy = 8;
  return map;
}

/** What is beyond the hedge: trees, and houses where some are still awake. */
export function neighbours(width: number, depth: number, glow: Glow) {
  const kit = new Kit();
  const awake = new Kit();
  const u = (n: number) => Math.abs(Math.sin(n * 12.9898) * 43758.5453) % 1;
  const [cx, cz] = [width / 2, depth / 2];
  for (let i = 0; i < 26; i++) {
    const a = (i / 26) * Math.PI * 2 + u(i) * 0.12;
    const out = 7 + u(i + 9) * 4;
    const [x, z] = [cx + Math.sin(a) * (width / 2 + out) * 1.12, cz + Math.cos(a) * (depth / 2 + out) * 1.12];
    // In the south they would stand before the camera, so there is a street
    if (z > depth - 2) continue;
    if (i % 3 === 0) {
      const [w, h, d] = [4.4 + u(i + 1) * 2, 2.6 + u(i + 2) * 1.4, 4];
      const turn = Math.round(u(i + 3) * 3) * 0.35 - 0.5;
      kit.box(['#8a6f86', '#a07a78', '#6f7f98'][(i / 3) % 3], w, h, d, x, 0, z, turn).gable(['#5a4668', '#6b4a5c', '#465a78'][(i / 3) % 3], w + 0.5, 1.9, d + 0.7, x, h, z, turn);
      for (let k = 0; k < 3; k++) {
        if (u(i * 5 + k) < 0.35) continue;
        const along = (k - 1) * w * 0.3;
        awake.model(new Kit().box('#ffc987', 0.7, 0.9, d + 0.08, along, h * 0.38, 0), x, 0, z, turn);
      }
    } else {
      for (let k = 0; k < 4; k++) kit.add(new THREE.IcosahedronGeometry(1.1 + u(i + k) * 0.7, 1), ['#3f6a58', '#4a7a5c', '#38604f'][(i + k) % 3], x + (u(i * 3 + k) - 0.5) * 2, 1.2 + k * 0.7, z + (u(i * 7 + k) - 0.5) * 2);
    }
  }
  const street = depth + 1.1;
  kit.box('#6f6c66', width * 3, 0.1, 1.5, cx, -0.06, street + 0.75).box('#3a3a3f', width * 3, 0.04, 5, cx, -0.06, street + 4).box('#6f6c66', width * 3, 0.1, 1.5, cx, -0.06, street + 7.3);
  for (let x = -width; x < width * 2; x += 2.2) kit.box('#a8a097', 1.1, 0.045, 0.12, x, -0.055, street + 4);
  for (let x = -width + 3; x < width * 2; x += 9) {
    kit.bar('#4a4f63', [x, 0, street + 1.2], [x, 2.6, street + 1.2], 0.05).bar('#4a4f63', [x, 2.6, street + 1.2], [x, 2.75, street + 1.8], 0.04);
    awake.box('#ffc987', 0.22, 0.08, 0.34, x, 2.68, street + 1.85);
  }
  const outside = new THREE.Mesh(kit.build(), lit(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 1 }), glow));
  const windows = new THREE.Mesh(awake.build(), new THREE.MeshBasicMaterial({ vertexColors: true, color: new THREE.Color(1.5, 1.4, 1.3) }));
  return [outside, windows];
}

/** Faces with colours, made one by one. */
class Faces {
  private readonly at: number[] = [];
  private readonly out: number[] = [];
  private readonly paint: number[] = [];
  private readonly uv: number[] = [];

  /** A rectangle from a corner along two edges. It looks the way a × b points. */
  add(o: THREE.Vector3Tuple, a: THREE.Vector3Tuple, b: THREE.Vector3Tuple, color: string, shade = 1) {
    const n = new THREE.Vector3(...a).cross(new THREE.Vector3(...b)).normalize();
    const c = new THREE.Color(color).multiplyScalar(shade);
    for (const [i, j] of [[0, 0], [1, 0], [1, 1], [0, 0], [1, 1], [0, 1]]) {
      const p = o.map((v, k) => v + a[k] * i + b[k] * j);
      this.at.push(...p);
      this.out.push(n.x, n.y, n.z);
      this.paint.push(c.r, c.g, c.b);
      this.uv.push(p[0] / 2, p[2] / 2);
    }
  }

  build() {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(this.at, 3));
    g.setAttribute('normal', new THREE.Float32BufferAttribute(this.out, 3));
    g.setAttribute('color', new THREE.Float32BufferAttribute(this.paint, 3));
    g.setAttribute('uv', new THREE.Float32BufferAttribute(this.uv, 2));
    return g;
  }
}

/** One floor of the building, with everything that stands on it. */
export class Floor {
  readonly group = new THREE.Group();
  private readonly leaves: { leaf: THREE.Object3D; door: number; open: number; along: boolean }[] = [];
  private readonly shades: { material: THREE.MeshBasicMaterial; lamp: Lamp; color: THREE.Color }[] = [];
  private readonly locks: { mesh: THREE.Mesh; door: number }[] = [];
  readonly y: number;

  constructor(private readonly plan: Plan, readonly floor: number, glow: Glow) {
    this.y = floor * WALL.storey;
    this.group.position.y = this.y;
    this.group.add(...this.grounds(glow), this.walls(glow), ...this.panes(), this.things(glow));
    this.doors(glow);
    this.lamps();
  }

  /** Swings the doors and lights the lamps. */
  update(dt: number, isOpen: (door: number) => boolean, isUnlocked: (door: number) => boolean, howLit: (lamp: Lamp) => number, warmth: number) {
    for (const d of this.leaves) {
      d.open += ((isOpen(d.door) ? 1 : 0) - d.open) * Math.min(1, dt * 9);
      d.leaf.rotation.y = d.open * 1.5 + (d.along ? 0 : Math.PI / 2);
    }
    for (const l of this.locks) (l.mesh.material as THREE.MeshBasicMaterial).color.set(isUnlocked(l.door) ? '#2fe0a0' : '#ff8a5c');
    for (const s of this.shades) s.material.color.copy(s.color).multiplyScalar(0.1 + howLit(s.lamp) * 2.1 * warmth);
  }

  private grounds(glow: Glow) {
    const { width, depth, rooms, floors } = this.plan.building;
    const meshes: THREE.Mesh[] = [];
    const add = (room: number, ground: string, color: string) => {
      const faces = new Faces();
      let any = false;
      for (let z = 0; z < depth; z++) for (let x = 0; x < width; x++) {
        if (floors[this.floor].rooms[z * width + x] !== room) continue;
        any = true;
        faces.add([x, 0, z + 1], [1, 0, 0], [0, 0, -1], color);
      }
      if (!any) return;
      const gloss = ground === 'stone' || ground === 'checker' || ground === 'tiles' ? 0.5 : ground === 'wood' ? 0.26 : ground === 'metal' ? 0.4 : 0;
      const mesh = new THREE.Mesh(faces.build(), lit(new THREE.MeshStandardMaterial({ map: pattern(ground), vertexColors: true, roughness: gloss ? 0.55 : 0.95 }), glow, { isGround: true, gloss }));
      mesh.receiveShadow = true;
      meshes.push(mesh);
    };
    rooms.forEach((r, i) => r.floor === this.floor && add(i, r.ground, r.groundColor));
    if (this.floor === 0) {
      add(OUTSIDE, 'grass', '#5f8259');
      // What is beyond the garden falls away into the night
      const far = new THREE.Mesh(new THREE.PlaneGeometry(width * 5, depth * 5).rotateX(-Math.PI / 2).translate(width / 2, -0.06, depth / 2), new THREE.MeshStandardMaterial({ color: '#39463f', roughness: 1 }));
      meshes.push(far);
    } else {
      meshes.push(this.slab(glow));
    }
    return meshes;
  }

  /** The edge of an upper floor. */
  private slab(glow: Glow) {
    const faces = new Faces();
    this.eachEdge((x, z, isAlong, a, b) => {
      if ((a === OUTSIDE) === (b === OUTSIDE)) return;
      const [t, h] = [WALL.thick / 2, 0.24];
      const side = a === OUTSIDE ? -1 : 1;
      if (isAlong) faces.add(side < 0 ? [x + 1, -h, z - t] : [x, -h, z + t], [side, 0, 0], [0, h, 0], '#f0d7bb');
      else faces.add(side < 0 ? [x - t, -h, z] : [x + t, -h, z + 1], [0, 0, -side], [0, h, 0], '#f0d7bb');
    });
    return new THREE.Mesh(faces.build(), lit(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.9 }), glow));
  }

  /** Calls for each side of a square between two rooms: first the room to the north or west, then the other. */
  private eachEdge(each: (x: number, z: number, isAlong: boolean, a: number, b: number, edge: number) => void) {
    const { width, depth } = this.plan.building;
    const room = (x: number, z: number) => this.plan.roomAt(this.floor, x + 0.5, z + 0.5);
    for (let z = 1; z < depth; z++) for (let x = 1; x < width; x++) {
      const north = this.plan.north(this.floor, x, z);
      const west = this.plan.west(this.floor, x, z);
      if (north) each(x, z, true, room(x, z - 1), room(x, z), north);
      if (west) each(x, z, false, room(x - 1, z), room(x, z), west);
    }
  }

  private walls(glow: Glow) {
    const { rooms } = this.plan.building;
    const faces = new Faces();
    const t = WALL.thick / 2;
    // A little short of the other face, or the end of an inner wall would flicker in the outer one
    const e = t - 0.015;
    const paint = (r: number) => (r === OUTSIDE ? FACADE : rooms[r].wallColor);

    // A side of a wall, from the skirting up
    const side = (o: THREE.Vector3Tuple, along: THREE.Vector3Tuple, room: number, low: number, high: number) => {
      const color = paint(room);
      const levels: [number, number, string][] = room === OUTSIDE ? [[0, 0.3, PLINTH], [0.3, WALL.height, color]] : [[0, 0.13, '#f3e2cb'], [0.13, 0.62, lighter(color, -0.09)], [0.62, 0.67, '#f3e2cb'], [0.67, WALL.height, color]];
      for (const [a, b, c] of levels) {
        const [from, to] = [Math.max(a, low), Math.min(b, high)];
        if (to > from) faces.add([o[0], from, o[2]], along, [0, to - from, 0], c);
      }
    };

    const block = (x: number, z: number, isAlong: boolean, from: number, long: number, a: number, b: number, low: number, high: number) => {
      const cap = a === OUTSIDE || b === OUTSIDE ? '#f7e3c8' : WALL.cap;
      if (isAlong) {
        side([x + from + long, 0, z - t], [-long, 0, 0], a, low, high);
        side([x + from, 0, z + t], [long, 0, 0], b, low, high);
        faces.add([x + from, high, z + t], [long, 0, 0], [0, 0, -t * 2], cap);
        faces.add([x + from, low, z - t], [0, 0, t * 2], [0, high - low, 0], cap);
        faces.add([x + from + long, low, z + t], [0, 0, -t * 2], [0, high - low, 0], cap);
      } else {
        side([x - t, 0, z + from], [0, 0, long], a, low, high);
        side([x + t, 0, z + from + long], [0, 0, -long], b, low, high);
        faces.add([x - t, high, z + from + long], [t * 2, 0, 0], [0, 0, -long], cap);
        faces.add([x - t, low, z + from + long], [t * 2, 0, 0], [0, high - low, 0], cap);
        faces.add([x + t, low, z + from], [-t * 2, 0, 0], [0, high - low, 0], cap);
      }
    };

    this.eachEdge((x, z, isAlong, a, b, edge) => {
      const door = Plan.doorIn(edge);
      if (edge === 1) block(x, z, isAlong, -e, 1 + e * 2, a, b, 0, WALL.height);
      else if (edge === WINDOW) {
        block(x, z, isAlong, -e, 1 + e * 2, a, b, 0, 0.62);
        block(x, z, isAlong, -e, 0.12 + e, a, b, 0.62, WALL.height);
        block(x, z, isAlong, 0.88, 0.12 + e, a, b, 0.62, WALL.height);
        block(x, z, isAlong, 0.12, 0.76, a, b, WALL.height - 0.1, WALL.height);
      } else if (door >= 0) {
        // Posts at both ends of the opening
        const d = this.plan.building.doors[door];
        const wide = d.kind === 'arch' ? 1 : 0.5;
        const at = isAlong ? x : z;
        const middle = isAlong ? d.x : d.z;
        if (at < middle - wide + 0.1) block(x, z, isAlong, -e, e + 0.09, a, b, 0, WALL.height);
        if (at + 1 > middle + wide - 0.1) block(x, z, isAlong, 0.91, 0.09 + e, a, b, 0, WALL.height);
      }
    });
    const mesh = new THREE.Mesh(faces.build(), lit(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.86 }), glow, { sinksTo: WALL.low }));
    mesh.castShadow = mesh.receiveShadow = true;
    return mesh;
  }

  private panes() {
    const kit = new Kit();
    let any = false;
    this.eachEdge((x, z, isAlong, _a, _b, edge) => {
      if (edge !== WINDOW) return;
      any = true;
      if (isAlong) kit.box('#ffffff', 0.76, 0.83, 0.03, x + 0.5, 0.62, z);
      else kit.box('#ffffff', 0.03, 0.83, 0.76, x, 0.62, z + 0.5);
    });
    return any ? [new THREE.Mesh(kit.build(), new THREE.MeshStandardMaterial({ color: NIGHT.moon, roughness: 0.1, metalness: 0.2, transparent: true, opacity: 0.26, emissive: NIGHT.moon, emissiveIntensity: 0.12, depthWrite: false }))] : [];
  }

  private things(glow: Glow) {
    const kit = new Kit();
    let any = false;
    this.plan.building.props.forEach((p, i) => {
      if (p.floor !== this.floor) return;
      any = true;
      const isTop = this.floor === this.plan.building.floors.length - 1;
      kit.model(propModel(p.kind === 'stairs' && isTop ? 'stairhead' : p.kind, p.color, i + 1), p.x, 0, p.z, (-p.turn * Math.PI) / 2);
    });
    if (this.floor === 0) {
      any = true;
      this.garden(kit);
    }
    const mesh = new THREE.Mesh(any ? kit.build() : new THREE.BufferGeometry(), lit(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.72 }), glow, { gloss: 0.12 }));
    mesh.castShadow = mesh.receiveShadow = true;
    return mesh;
  }

  /** A hedge around the garden, a path to each door, and the bicycle. */
  private garden(kit: Kit) {
    const { width, depth, doors, start } = this.plan.building;
const bush = (x: number, z: number, n: number) => {
      // Many small tufts, so that it looks like leaves and not like stones
      for (let i = 0; i < 5; i++) {
        const [u, v] = [Math.abs(Math.sin(n * 12.9 + i * 78.2) * 43.7) % 1, Math.abs(Math.sin(n * 39.3 + i * 11.1) * 27.3) % 1];
        kit.add(new THREE.IcosahedronGeometry(0.27 + u * 0.14, 0), ['#4f7f4a', '#5d8a4c', '#477252', '#6a9450'][(n + i) % 4], x + (v - 0.5) * 0.9, 0.18 + i * 0.13, z + (u - 0.5) * 0.7, [u * 3, v * 3, u]);
      }
    };
    // Flowers and grass on the lawn
    for (let i = 0; i < width * 5; i++) {
      const [u, v] = [Math.abs(Math.sin(i * 12.9) * 4375.5) % 1, Math.abs(Math.sin(i * 78.2) * 2734.1) % 1];
      const [x, z] = [0.8 + u * (width - 1.6), 0.8 + v * (depth - 1.6)];
      if (this.plan.roomAt(0, x, z) !== OUTSIDE || this.plan.blockAt(0, Math.floor(x), Math.floor(z))) continue;
      if (i % 3) kit.add(new THREE.ConeGeometry(0.05, 0.16 + u * 0.1, 3), '#8fae62', x, 0.08, z, [u - 0.5, i, v - 0.5]).add(new THREE.ConeGeometry(0.04, 0.2, 3), '#7a9c58', x + 0.07, 0.08, z + 0.03, [0.3, i, 0]);
      else kit.bar('#7a9c58', [x, 0, z], [x + 0.02, 0.16, z], 0.01, 4).add(new THREE.IcosahedronGeometry(0.05, 0), ['#fff1de', '#f0a58a', '#e8c46a', '#c9a6e0'][i % 4], x + 0.02, 0.18, z);
    }
    for (let x = 0; x <= width; x++) {
      bush(x, -0.3, x);
      bush(x, depth + 0.3, x + 5);
    }
    for (let z = 1; z < depth; z++) {
      bush(-0.3, z, z + 2);
      bush(width + 0.3, z, z + 7);
    }
    for (const d of doors) {
      if (d.floor !== 0 || (d.from !== OUTSIDE && d.to !== OUTSIDE)) continue;
      const out = d.alongX ? [0, this.plan.roomAt(0, d.x, d.z + 0.5) === OUTSIDE ? 1 : -1] : [this.plan.roomAt(0, d.x + 0.5, d.z) === OUTSIDE ? 1 : -1, 0];
      kit.box('#c9b8a4', d.alongX ? 1.3 : 0.7, 0.07, d.alongX ? 0.7 : 1.3, d.x + out[0] * 0.45, 0, d.z + out[1] * 0.45);
      for (let i = 1; i < 5; i++) kit.add(new THREE.CylinderGeometry(0.34, 0.34, 0.04, 9), '#a89c94', d.x + out[0] * (0.6 + i * 0.85) + (i % 2) * 0.12, 0.015, d.z + out[1] * (0.6 + i * 0.85) + (i % 2) * 0.12);
    }
    kit.model(bicycle(), start.x + (start.x < width / 2 ? -0.95 : 0.95), 0, start.z + 0.2, 0.35);
  }

  private doors(glow: Glow) {
    this.plan.building.doors.forEach((d, i) => {
      if (d.floor !== this.floor || d.kind === 'arch') return;
      const isOut = d.from === OUTSIDE || d.to === OUTSIDE;
      const paint = isOut ? '#3f6f78' : '#a86a42';
      const kit = new Kit().box(paint, 0.82, WALL.height - 0.12, 0.07, 0.41, 0.02, 0).box(lighter(paint, 0.1), 0.56, 0.5, 0.09, 0.41, 0.18, 0).box(lighter(paint, 0.1), 0.56, 0.5, 0.09, 0.41, 0.8, 0);
      for (const z of [-0.07, 0.07]) kit.add(new THREE.SphereGeometry(0.04, 8, 6), '#e2b866', 0.72, 0.74, z);
      const leaf = new THREE.Mesh(kit.build(), lit(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.6 }), glow));
      leaf.castShadow = leaf.receiveShadow = true;
      leaf.position.set(d.alongX ? d.x - 0.41 : d.x, 0, d.alongX ? d.z : d.z + 0.41);
      this.group.add(leaf);
      this.leaves.push({ leaf, door: i, open: 0, along: d.alongX });
      if (d.kind === 'locked') {
        const mesh = new THREE.Mesh(new THREE.SphereGeometry(0.07, 10, 8), new THREE.MeshBasicMaterial());
        mesh.position.set(d.x, WALL.height + 0.14, d.z);
        this.group.add(mesh);
        this.locks.push({ mesh, door: i });
      }
    });
  }

  private lamps() {
    for (const lamp of this.plan.building.lights) {
      if (lamp.floor !== this.floor) continue;
      const kind = this.plan.building.props.find((p) => p.floor === lamp.floor && p.x === lamp.x && p.z === lamp.z && glowModel(p.kind))?.kind ?? 'pendant';
      const material = new THREE.MeshBasicMaterial({ vertexColors: true, side: THREE.DoubleSide, transparent: kind === 'pendant' || kind === 'aquarium', opacity: kind === 'pendant' ? 0.55 : 0.8 });
      const mesh = new THREE.Mesh(glowModel(kind)!.build(), material);
      mesh.position.set(lamp.x, 0, lamp.z);
      this.group.add(mesh);
      this.shades.push({ material, lamp, color: new THREE.Color(lamp.color) });
    }
  }
}

function bicycle() {
  const k = new Kit();
  const frame = '#2fbf8f';
  for (const z of [-0.5, 0.5]) k.add(new THREE.TorusGeometry(0.3, 0.025, 6, 24).rotateY(Math.PI / 2), '#3a3346', 0, 0.33, z).add(new THREE.CylinderGeometry(0.04, 0.04, 0.08, 8), '#c9ced6', 0, 0.33, z, [0, 0, Math.PI / 2]);
  k.bar(frame, [0, 0.33, -0.5], [0, 0.72, -0.24], 0.022).bar(frame, [0, 0.72, -0.24], [0, 0.74, 0.32], 0.022).bar(frame, [0, 0.35, -0.02], [0, 0.72, 0.32], 0.026).bar(frame, [0, 0.35, -0.02], [0, 0.78, -0.26], 0.022).bar(frame, [0, 0.33, 0.5], [0, 0.9, 0.32], 0.022);
  k.bar('#c9ced6', [-0.24, 0.94, 0.26], [0.24, 0.94, 0.26], 0.018).box('#7a4a35', 0.14, 0.06, 0.26, 0, 0.8, -0.28);
  k.lathe('#d2a672', [[0.13, 0], [0.19, 0.22]], 0, 0.72, 0.58, 12).add(new THREE.SphereGeometry(0.05, 8, 6), '#ffe9bd', 0, 0.66, 0.5);
  return k;
}
