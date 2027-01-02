import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';

// Everything is in centimetres: x to the right, y up, z out of the open front. A room's own (x, y) is (x, z) here.

export interface PieceData {
  id: string;
  kind: string;
  x: number;
  y: number;
  turn: number;
  color?: string | null;
  bottom: number;
  on?: string | null;
  /** Width, height and depth. */
  size: [number, number, number];
  hangs: boolean;
  bad: boolean;
}

export interface RoomData {
  wall: string;
  floor: string;
  pieces: PieceData[];
}

export interface ShellData {
  width: number;
  depth: number;
  height: number;
  windowLeft: number;
  windowRight: number;
  windowSill: number;
  windowTop: number;
  doorBack: number;
  doorFront: number;
  doorHeight: number;
}

export interface HouseData {
  shell: ShellData;
  outside: string;
  evening: boolean;
  rooms: RoomData[];
}

export const WALL = 14;
export const SLAB = 20;
export const ROOF = 210;
const EAVES = 34;

const CLOTH = ['carpet', 'carpetBlue', 'fur'];
const WOOD = ['wood', 'woodDark'];
const COLORS: Record<string, string> = {
  wood: '#c4946a',
  woodDark: '#8a6047',
  carpet: '#c9877a',
  carpetBlue: '#8fa9b5',
  carpetDarker: '#efe3d6',
  carpetWhite: '#f6f1ea',
  metal: '#a8a39c',
  metalLight: '#dcd7d0',
  metalMedium: '#77726d',
  metalDark: '#3d3a3a',
  plant: '#6f8c5f',
  fur: '#b98a62',
  lamp: '#fff0d2',
  glass: '#cfe0e2',
  _defaultMat: '#efe9e1',
};

const loader = new GLTFLoader();
const models = new Map<string, Promise<THREE.Group>>();

function model(kind: string): Promise<THREE.Group> {
  let known = models.get(kind);
  if (!known) {
    known = loader.loadAsync(`/furniture/${kind}.glb`).then((gltf) => gltf.scene);
    // A model that did not load is asked for again the next time a room needs it
    known.catch(() => models.delete(kind));
    models.set(kind, known);
  }
  return known;
}

/** Where a room's back left corner is. */
export function origin(shell: ShellData, room: number): THREE.Vector3 {
  const right = room % 2 === 1;
  return new THREE.Vector3(right ? WALL / 2 : -WALL / 2 - shell.width, room < 2 ? shell.height + SLAB : 0, -shell.depth / 2);
}

/** A model whose materials are its own and named, so that they can be dyed. */
export class PieceView {
  readonly group = new THREE.Group();
  private readonly materials: THREE.MeshStandardMaterial[] = [];
  private data: PieceData;
  private from: { position: THREE.Vector3; turn: number; start: number } | null = null;
  private gone = false;

  constructor(
    data: PieceData,
    readonly room: number,
    private readonly corner: THREE.Vector3,
    private readonly changed: () => void,
  ) {
    this.data = data;
    this.group.userData['piece'] = this;
    this.place(this.at(data));
    this.group.rotation.y = this.angle(data);
    model(data.kind)
      .then((scene) => {
        if (this.gone) return;
        this.build(scene);
        this.paint();
        this.from = { position: this.at(this.data).add(new THREE.Vector3(0, this.data.hangs ? 0 : 70, 0)), turn: this.angle(this.data), start: performance.now() };
        changed();
      })
      .catch((error: unknown) => console.error(`The ${data.kind} did not load`, error));
  }

  get piece() {
    return this.data;
  }

  /** Lamps are lit in the evening. */
  get isLamp() {
    return this.data.kind.startsWith('lamp') || this.data.kind === 'ceilingFan';
  }

  update(data: PieceData, moveAtOnce: boolean) {
    const moved = data.x !== this.data.x || data.y !== this.data.y || data.bottom !== this.data.bottom || data.turn !== this.data.turn;
    this.data = data;
    if (moved && !moveAtOnce) this.from = { position: this.group.position.clone(), turn: this.group.rotation.y, start: performance.now() };
    else if (moved) this.settle();
    this.paint();
  }

  /** Moves the piece with the finger, before the server has said where the piece stands. */
  hold(x: number, y: number) {
    this.from = null;
    this.group.position.x = this.corner.x + x;
    this.group.position.z = this.corner.z + y;
  }

  /** Glides back when the finger left the piece somewhere else than the server puts it. */
  release() {
    if (this.from || this.group.position.distanceTo(this.at(this.data)) < 0.01) return;
    this.from = { position: this.group.position.clone(), turn: this.group.rotation.y, start: performance.now() };
  }

  get held(): { x: number; y: number } {
    return { x: this.group.position.x - this.corner.x, y: this.group.position.z - this.corner.z };
  }

  /** Moves towards its place; true while it is on its way. */
  tick(now: number): boolean {
    if (!this.from) return false;
    const t = Math.min(1, Math.max(0, (now - this.from.start) / 480));
    const eased = 1 - Math.pow(1 - t, 3);
    this.place(this.from.position.clone().lerp(this.at(this.data), eased));
    let turn = this.angle(this.data) - this.from.turn;
    turn = Math.atan2(Math.sin(turn), Math.cos(turn));
    this.group.rotation.y = this.from.turn + turn * eased;
    if (t === 1) this.settle();
    return true;
  }

  light(evening: boolean) {
    for (const m of this.materials) {
      if (m.name !== 'lamp') continue;
      m.emissive.set('#ffc66e');
      m.emissiveIntensity = evening && this.isLamp ? 1.5 : 0;
    }
  }

  dispose() {
    this.gone = true;
    this.materials.forEach((m) => m.dispose());
  }

  private settle() {
    this.from = null;
    this.place(this.at(this.data));
    this.group.rotation.y = this.angle(this.data);
    this.changed();
  }

  private place(p: THREE.Vector3) {
    this.group.position.copy(p);
  }

  private at(d: PieceData) {
    return this.corner.clone().add(new THREE.Vector3(d.x, d.bottom, d.y));
  }

  private angle(d: PieceData) {
    return (-d.turn * Math.PI) / 180;
  }

  private build(source: THREE.Group) {
    const scene = source.clone(true);
    const own = new Map<THREE.Material, THREE.MeshStandardMaterial>();
    scene.traverse((o) => {
      if (!(o instanceof THREE.Mesh)) return;
      const old = o.material as THREE.MeshStandardMaterial;
      let material = own.get(old);
      if (!material) {
        const glass = old.name === 'glass';
        material = new THREE.MeshStandardMaterial({ name: old.name, roughness: glass ? 0.15 : old.name.startsWith('metal') ? 0.45 : 0.85, transparent: glass, opacity: glass ? 0.45 : 1, side: THREE.DoubleSide });
        own.set(old, material);
        this.materials.push(material);
      }
      o.material = material;
      o.castShadow = old.name !== 'glass' && old.name !== 'lamp';
      o.receiveShadow = true;
    });

    // The kit's models stand on their corner and are a little too chunky, so each is centred and stretched to its real size
    const box = new THREE.Box3().setFromObject(scene);
    const size = box.getSize(new THREE.Vector3());
    const center = box.getCenter(new THREE.Vector3());
    const [w, h, d] = this.data.size;
    const holder = new THREE.Group();
    scene.position.set(-center.x, -box.min.y, -center.z);
    holder.add(scene);
    holder.scale.set(w / size.x, h / size.y, d / size.z);
    this.group.add(holder);
  }

  private paint() {
    const names = this.materials.map((m) => m.name);
    const dyed = CLOTH.some((n) => names.includes(n)) ? CLOTH : WOOD;
    for (const m of this.materials) {
      m.color.set(COLORS[m.name] ?? COLORS['_defaultMat']);
      if (this.data.color && dyed.includes(m.name)) {
        m.color.set(this.data.color);
        if (m.name === 'woodDark') m.color.multiplyScalar(0.72);
      }
      if (m.name !== 'lamp') {
        m.emissive.set('#c8321e');
        m.emissiveIntensity = this.data.bad ? 0.28 : 0;
      }
    }
  }
}

function box(w: number, h: number, d: number, x: number, y: number, z: number, material: THREE.Material): THREE.Mesh {
  const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), material);
  mesh.position.set(x, y, z);
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  return mesh;
}

/** A wall with one hole in it, lying in the x-y plane and `thick` deep towards -z. */
function wall(w: number, h: number, hole: [number, number, number, number], thick: number, material: THREE.Material): THREE.Mesh {
  const shape = new THREE.Shape([new THREE.Vector2(0, 0), new THREE.Vector2(w, 0), new THREE.Vector2(w, h), new THREE.Vector2(0, h)]);
  const [x0, y0, x1, y1] = hole;
  shape.holes.push(new THREE.Path([new THREE.Vector2(x0, y0), new THREE.Vector2(x0, y1), new THREE.Vector2(x1, y1), new THREE.Vector2(x1, y0)]));
  const geometry = new THREE.ExtrudeGeometry(shape, { depth: thick, bevelEnabled: false });
  geometry.translate(0, 0, -thick);
  const mesh = new THREE.Mesh(geometry, material);
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  return mesh;
}

/** The boards of a floor, as a texture that takes the floor's colour. */
function boards(): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = 512;
  canvas.height = 512;
  const c = canvas.getContext('2d')!;
  let seed = 7;
  const random = () => ((seed = (seed * 16807) % 2147483647) / 2147483647);
  for (let row = 0; row < 8; row++) {
    for (let x = -random() * 200; x < 512; ) {
      const length = 170 + random() * 160;
      const shade = 226 + random() * 29;
      c.fillStyle = `rgb(${shade},${shade},${shade})`;
      c.fillRect(x, row * 64, length, 64);
      c.fillStyle = 'rgba(60,40,30,0.32)';
      c.fillRect(x, row * 64, 1.6, 64);
      x += length;
    }
    c.fillStyle = 'rgba(60,40,30,0.32)';
    c.fillRect(0, row * 64, 512, 1.6);
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.repeat.set(1 / 150, 1 / 150);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  return texture;
}

/** Walls, floors, windows, doors and the roof. Only their colours ever change. */
export class ShellView {
  readonly group = new THREE.Group();
  readonly floors: THREE.Mesh[] = [];
  private readonly walls: THREE.MeshStandardMaterial[] = [];
  private readonly boards: THREE.MeshStandardMaterial[] = [];
  private readonly outside = new THREE.MeshStandardMaterial({ roughness: 0.9 });
  private readonly sky = new THREE.MeshBasicMaterial();

  constructor(readonly shell: ShellData) {
    const { width, depth, height } = shell;
    const trim = new THREE.MeshStandardMaterial({ color: '#fbf6ef', roughness: 0.8 });
    const roof = new THREE.MeshStandardMaterial({ color: '#5a4a48', roughness: 0.9 });
    const texture = boards();
    const full = width * 2 + WALL;
    const tall = height * 2 + SLAB;
    const back = -depth / 2;

    for (let room = 0; room < 4; room++) {
      const corner = origin(shell, room);
      const right = room % 2 === 1;
      const paint = new THREE.MeshStandardMaterial({ roughness: 0.95 });
      const floor = new THREE.MeshStandardMaterial({ roughness: 0.75, map: texture });
      this.walls.push(paint);
      this.boards.push(floor);

      const behind = wall(width, height, [shell.windowLeft, shell.windowSill, shell.windowRight, shell.windowTop], WALL, paint);
      behind.position.copy(corner);
      const side = box(1.5, height, depth, corner.x + (right ? width - 0.75 : 0.75), corner.y + height / 2, 0, paint);
      side.castShadow = false;
      this.group.add(behind, side, this.window(corner, trim));

      const between = wall(depth, height, [depth - shell.doorFront, 0.5, depth - shell.doorBack, shell.doorHeight], WALL / 2, paint);
      between.rotation.y = Math.PI / 2;
      between.position.set(right ? WALL / 2 : 0, corner.y, depth / 2);
      this.group.add(between);

      const ground = new THREE.Mesh(new THREE.ShapeGeometry(new THREE.Shape([new THREE.Vector2(0, 0), new THREE.Vector2(width, 0), new THREE.Vector2(width, depth), new THREE.Vector2(0, depth)])), floor);
      ground.rotation.x = -Math.PI / 2;
      ground.position.set(corner.x, corner.y + 0.2, depth / 2);
      ground.receiveShadow = true;
      ground.userData['room'] = room;
      this.floors.push(ground);
      this.group.add(ground);

      for (const [x, w] of [[corner.x, shell.windowLeft], [corner.x + shell.windowLeft, shell.windowRight - shell.windowLeft], [corner.x + shell.windowRight, width - shell.windowRight]]) {
        this.group.add(box(w, 9, 1.6, x + w / 2, corner.y + 4.5, back + 0.8, trim));
      }
      this.group.add(box(1.6, 9, depth, corner.x + (right ? width - 2.2 : 2.2), corner.y + 4.5, 0, trim));
    }

    for (const x of [-1, 1]) this.group.add(box(WALL, tall, depth + WALL, x * (width + WALL), tall / 2, -WALL / 2, this.outside));
    // Behind the back wall, so that the outside colour shows from the side and round the windows
    for (const y of [-SLAB / 2, height + SLAB / 2, tall + SLAB / 2]) this.group.add(box(full + WALL * 2, SLAB, depth + WALL, 0, y, -WALL / 2, y > height * 1.5 || y < 0 ? this.outside : trim));
    for (const x of [-1, 0, 1]) this.group.add(box(x ? WALL + 2 : WALL + 1, tall, 3, x * (width + WALL), tall / 2, depth / 2 + 1, trim));
    this.group.add(box(full + WALL * 2 + 2, SLAB + 1, 3, 0, height + SLAB / 2, depth / 2 + 1.5, trim));

    const top = tall + SLAB;
    const half = full / 2 + WALL;
    const gable = new THREE.Mesh(new THREE.ExtrudeGeometry(new THREE.Shape([new THREE.Vector2(-half, 0), new THREE.Vector2(half, 0), new THREE.Vector2(0, ROOF)]), { depth: depth + WALL, bevelEnabled: false }), this.outside);
    gable.position.set(0, top, back - WALL);
    gable.castShadow = true;
    this.group.add(gable);
    const slope = Math.atan2(ROOF, half);
    const length = Math.hypot(half, ROOF) + EAVES;
    for (const s of [-1, 1]) {
      const sheet = box(length, 12, depth + WALL + EAVES, 0, 0, 0, roof);
      sheet.rotation.z = -s * slope;
      sheet.position.set((s * (length / 2)) * Math.cos(slope), top + ROOF - (length / 2) * Math.sin(slope) + 7, -WALL / 2);
      this.group.add(sheet);
    }
    const round = new THREE.Mesh(new THREE.CylinderGeometry(42, 42, 5, 40), trim);
    round.rotation.x = Math.PI / 2;
    round.position.set(0, top + 88, depth / 2 + 1);
    const pane = new THREE.Mesh(new THREE.CylinderGeometry(34, 34, 6, 40), this.sky);
    pane.rotation.x = Math.PI / 2;
    pane.position.copy(round.position).add(new THREE.Vector3(0, 0, 0.6));
    this.group.add(round, pane, box(3, 70, 3, 0, top + 88, depth / 2 + 4, trim), box(70, 3, 3, 0, top + 88, depth / 2 + 4, trim));
    const chimney = box(52, 150, 52, width * 0.55, top + ROOF * 0.72, -60, this.outside);
    this.group.add(chimney, box(62, 12, 62, chimney.position.x, chimney.position.y + 80, -60, trim));
  }

  color(data: HouseData) {
    data.rooms.forEach((room, i) => {
      this.walls[i].color.set(room.wall);
      this.boards[i].color.set(room.floor);
    });
    this.outside.color.set(data.outside);
    this.sky.color.set(data.evening ? '#33466b' : '#dcecf0');
  }

  private window(corner: THREE.Vector3, trim: THREE.Material): THREE.Group {
    const { windowLeft, windowRight, windowSill, windowTop } = this.shell;
    const w = windowRight - windowLeft;
    const h = windowTop - windowSill;
    const group = new THREE.Group();
    const pane = new THREE.Mesh(new THREE.PlaneGeometry(w, h), this.sky);
    pane.position.set(w / 2, h / 2, -WALL + 2);
    group.add(pane);
    for (const x of [0, w / 2, w]) group.add(box(5, h + 5, 5, x, h / 2, -WALL / 2, trim));
    for (const y of [0, h * 0.62, h]) group.add(box(w + 5, 5, 5, w / 2, y, -WALL / 2, trim));
    group.add(box(w + 22, 4, 16, w / 2, -2, 2, trim));
    group.position.set(corner.x + windowLeft, corner.y + windowSill, corner.z);
    return group;
  }
}
