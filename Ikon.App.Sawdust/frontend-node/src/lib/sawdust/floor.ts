import * as THREE from 'three';
import { box, buildPiece, paint, PAINTS, rod } from './pieces';

/** A piece as [id, product, paint]. */
type PieceData = [number, number, number];

export interface FloorData {
  speed: number;
  /** The colour in the paint booth. */
  paint: number;
  /** In the order of Material in Factory.cs. */
  stock: number[];
  stations: { down: string | null; done: number; at: PieceData | null; waiting: PieceData[] }[];
}

interface Moving {
  look: string;
  group: THREE.Group;
  /** Where on the line it is, and where it is going, in metres from the start. */
  at: number;
  to: number;
  isLeaving: boolean;
}

interface Machine {
  group: THREE.Group;
  label: HTMLDivElement;
  /** Moves the machine's parts; the turn grows only while it works. */
  work: (turn: number, done: number) => void;
  turn: number;
}

const FLOOR = '#efe9df';
const STEEL = '#8d9696';
const DARK = '#3d4244';
const BODY = '#f7f3ec';
const BELT = 0.42;
const PITCH = 0.95;
const NAMES = ['Saw', 'Lathe', 'Press', 'Paint', 'Pack'];

// The line is a U: out along the back, round the right end and home along the front
const LINE = [new THREE.Vector2(-8.6, -2.7), new THREE.Vector2(6.6, -2.7), new THREE.Vector2(6.6, 2.7), new THREE.Vector2(-8.2, 2.7)];
const LEGS = LINE.slice(1).map((p, i) => p.distanceTo(LINE[i]));
const LENGTH = LEGS.reduce((a, b) => a + b);
// Metres along the line at which each station stands
const STATIONS = [2.2, 7.6, 13, 24.4, 30.6];

function pointAt(metres: number): THREE.Vector2 {
  let left = Math.max(0, Math.min(LENGTH, metres));
  for (let i = 0; i < LEGS.length; i++) {
    if (left <= LEGS[i]) return LINE[i].clone().lerp(LINE[i + 1], left / LEGS[i]);
    left -= LEGS[i];
  }
  return LINE[LINE.length - 1].clone();
}

/** The workshop in 3D. It draws what the server says and moves pieces between two of its messages. */
export class Floor {
  private readonly renderer = new THREE.WebGLRenderer({ antialias: true });
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.OrthographicCamera();
  private readonly pieces = new Map<number, Moving>();
  private readonly machines: Machine[];
  private readonly shelf = new THREE.Group();
  private readonly booth = new THREE.MeshStandardMaterial({ color: PAINTS[0], roughness: 0.6 });
  private readonly resize: ResizeObserver;
  private readonly isCalm = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  private data: FloorData | null = null;
  private stock = '';
  private frame = 0;
  private last = performance.now();

  constructor(private readonly host: HTMLElement) {
    const { renderer, scene } = this;
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFShadowMap;
    renderer.domElement.style.display = 'block';
    host.prepend(renderer.domElement);

    scene.background = new THREE.Color(FLOOR);
    scene.add(new THREE.HemisphereLight('#ffffff', '#d8c6ab', 1.9));
    const sun = new THREE.DirectionalLight('#fff0da', 2.4);
    sun.position.set(-9, 16, 8);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -13, right: 13, top: 11, bottom: -11, near: 1, far: 45 });
    sun.shadow.normalBias = 0.03;
    sun.shadow.radius = 4;
    scene.add(sun);

    const ground = new THREE.Mesh(new THREE.PlaneGeometry(200, 200), new THREE.ShadowMaterial({ opacity: 0.17 }));
    ground.rotation.x = -Math.PI / 2;
    ground.receiveShadow = true;
    scene.add(ground, this.shelf);

    this.buildBelt();
    this.machines = STATIONS.map((metres, i) => this.buildMachine(i, pointAt(metres)));
    this.resize = new ResizeObserver(() => this.fit());
    this.resize.observe(host);
    this.fit();
    this.frame = requestAnimationFrame(this.draw);
  }

  show(data: FloorData): void {
    const isFirst = this.data === null;
    this.data = data;
    this.booth.color.set(PAINTS[data.paint]);
    const seen = new Set<number>();

    data.stations.forEach((station, s) => {
      if (station.at) this.place(station.at, station.done >= 1 ? s + 1 : s, STATIONS[s], isFirst);
      if (station.at) seen.add(station.at[0]);
      station.waiting.forEach((piece, i) => {
        seen.add(piece[0]);
        this.place(piece, s, STATIONS[s] - (i + 1) * PITCH - 0.45, isFirst);
      });
      const label = this.machines[s].label;
      label.textContent = station.down ? `${NAMES[s]}, back ${station.down}` : NAMES[s];
      label.classList.toggle('is-down', station.down !== null);
    });

    // A piece the server no longer names has been packed and rolls off the end
    for (const [id, piece] of this.pieces) {
      if (seen.has(id) || piece.isLeaving) continue;
      const [product, color] = piece.look.split(',').map(Number);
      this.place([id, product, color], 5, LENGTH, false);
      piece.isLeaving = true;
    }

    const stock = data.stock.join();
    if (stock !== this.stock) {
      this.stock = stock;
      this.fillShelf(data.stock);
    }
    this.aimLabels();
  }

  close(): void {
    cancelAnimationFrame(this.frame);
    this.resize.disconnect();
    this.renderer.dispose();
    this.renderer.domElement.remove();
    this.machines.forEach((m) => m.label.remove());
  }

  private place([id, product, color]: PieceData, step: number, to: number, isAtOnce: boolean): void {
    const look = `${product},${color},${step}`;
    let piece = this.pieces.get(id);
    if (!piece) {
      piece = { look: '', group: new THREE.Group(), at: isAtOnce ? to : Math.max(0, to - 2), to, isLeaving: false };
      this.pieces.set(id, piece);
      this.scene.add(piece.group);
    }
    if (piece.look !== look) {
      piece.look = look;
      piece.group.clear();
      piece.group.add(buildPiece(product, color, step));
    }
    piece.to = to;
  }

  private buildBelt(): void {
    LEGS.forEach((length, i) => {
      const middle = LINE[i].clone().lerp(LINE[i + 1], 0.5);
      const isAcross = LINE[i].x === LINE[i + 1].x;
      const belt = box(length + 0.9, 0.12, 0.9, DARK, middle.x, BELT - 0.12, middle.y);
      const rail = box(length + 0.9, 0.12, 1.04, '#cfc4b3', middle.x, BELT - 0.24, middle.y);
      if (isAcross) belt.rotation.y = rail.rotation.y = Math.PI / 2;
      this.scene.add(belt, rail);
    });
    for (let metres = 0.6; metres < LENGTH; metres += 2.6) {
      const p = pointAt(metres);
      this.scene.add(box(0.12, BELT - 0.2, 0.8, '#b9ad9b', p.x, 0, p.y));
    }
  }

  private buildMachine(index: number, at: THREE.Vector2): Machine {
    const group = new THREE.Group();
    group.position.set(at.x, 0, at.y);
    this.scene.add(group);
    let work: Machine['work'];

    // A portal over the belt, open to the front and above so that the piece can be seen
    const portal = (w: number, h: number, back: string) => {
      group.add(box(w, h, 0.22, back, 0, 0, -0.72), box(w, 0.2, 0.7, BODY, 0, h - 0.02, -0.45));
    };

    if (index === 0) {
      group.add(box(1.5, 1.1, 0.5, BODY, 0, 0, -0.85), box(0.24, 0.24, 0.9, STEEL, 0, 1.1, -0.6));
      const blade = new THREE.Mesh(new THREE.CylinderGeometry(0.42, 0.42, 0.04, 14), paint(STEEL));
      blade.rotation.x = Math.PI / 2;
      blade.castShadow = true;
      group.add(blade);
      work = (turn, done) => {
        blade.rotation.y = turn * 9;
        blade.position.set(-0.45 + done * 0.9, 1.02, -0.1);
      };
    } else if (index === 1) {
      group.add(box(1.9, 1.0, 0.5, BODY, 0, 0, -0.85), box(0.4, 0.5, 0.5, STEEL, -0.75, 1.0, -0.85), box(0.3, 0.4, 0.4, STEEL, 0.75, 1.0, -0.85));
      const leg = new THREE.Mesh(new THREE.BoxGeometry(1.15, 0.12, 0.12), paint('#dcb888'));
      leg.castShadow = true;
      const tool = box(0.12, 0.34, 0.12, DARK);
      group.add(leg, tool);
      work = (turn, done) => {
        leg.rotation.x = turn * 12;
        leg.position.set(0, 1.25, -0.85);
        tool.position.set(-0.5 + ((done * 4) % 1), 1.2, -0.62);
      };
    } else if (index === 2) {
      portal(1.6, 2.0, BODY);
      const ram = box(0.9, 0.3, 0.8, STEEL);
      const stem = rod(0.12, 0.9, DARK);
      group.add(ram, stem);
      work = (turn) => {
        const y = 1.32 + Math.cos(turn * 2.2) * 0.17;
        ram.position.y = y + 0.15;
        stem.position.y = y + 0.6;
      };
    } else if (index === 3) {
      portal(2.2, 1.75, BODY);
      const lid = box(1.8, 0.16, 0.5, BODY, 0, 1.94, -0.45);
      lid.material = this.booth;
      const back = box(1.9, 1.3, 0.06, BODY, 0, 0.3, -0.6);
      back.material = this.booth;
      const nozzle = box(0.18, 0.2, 0.5, DARK);
      group.add(lid, back, nozzle);
      work = (turn) => nozzle.position.set(Math.sin(turn * 1.8) * 0.65, 1.45, -0.15);
    } else {
      group.add(box(1.5, 0.95, 0.5, BODY, 0, 0, -0.85));
      const arm = box(0.16, 0.16, 1.1, STEEL);
      group.add(rod(0.16, 1.5, STEEL, 0.5, 0, -0.85), arm);
      work = (turn) => arm.position.set(0.5 - Math.abs(Math.sin(turn * 1.6)) * 0.6, 1.4, -0.35);
    }

    work(0, 0);
    const label = document.createElement('div');
    label.className = 'sawdust-label';
    label.textContent = NAMES[index];
    this.host.appendChild(label);
    return { group, label, work, turn: 0 };
  }

  // The stock stands inside the U, near the saw. Boards and legs in stacks, paint in one can for 4 litres
  private fillShelf(stock: number[]): void {
    this.shelf.clear();
    const boards = Math.min(45, Math.ceil(stock[0] / 10));
    for (let i = 0; i < boards; i++) this.shelf.add(box(1.5, 0.08, 0.42, '#dcb888', -6.6 + Math.floor(i / 15) * 0.02, (i % 15) * 0.085, -0.75 + Math.floor(i / 15) * 0.5));
    const bundles = Math.min(24, Math.ceil(stock[1] / 40));
    for (let i = 0; i < bundles; i++) this.shelf.add(box(0.7, 0.18, 0.32, '#cda370', -4.6 + Math.floor(i / 12) * 0.8, Math.floor((i % 12) / 3) * 0.19, -0.6 + (i % 3) * 0.4));
    PAINTS.forEach((color, c) => {
      const cans = Math.min(8, Math.ceil(stock[2 + c] / 40));
      for (let i = 0; i < cans; i++) {
        const [x, z] = [-1.6 + c * 0.75, i < 4 ? -0.35 : 0.2];
        this.shelf.add(rod(0.2, 0.26, '#e9e4db', x, (i % 4) * 0.3, z), rod(0.205, 0.12, color, x, (i % 4) * 0.3 + 0.07, z));
      }
    });
  }

  private fit(): void {
    const { clientWidth: w, clientHeight: h } = this.host;
    if (w === 0 || h === 0) return;
    this.renderer.setSize(w, h);
    // The whole line in view, with room above it for the clock
    const aspect = w / h;
    const half = Math.max(9.6 / aspect, 5.9);
    const camera = this.camera;
    camera.position.set(-4, 17, 24);
    camera.lookAt(-0.9, 0.2, 0);
    Object.assign(camera, { left: -half * aspect, right: half * aspect, top: half * 1.12, bottom: -half * 0.88, near: 1, far: 90 });
    camera.updateProjectionMatrix();
    camera.updateMatrixWorld();
    this.aimLabels();
  }

  private aimLabels(): void {
    const { clientWidth: w, clientHeight: h } = this.host;
    this.machines.forEach(({ group, label }, i) => {
      const isBack = group.position.z < 0;
      const p = new THREE.Vector3(group.position.x, isBack ? [1.7, 1.7, 2.3][i] : 0, group.position.z + (isBack ? -0.9 : 1.1)).project(this.camera);
      label.style.transform = `translate(${((p.x + 1) / 2) * w}px, ${((1 - p.y) / 2) * h}px) translate(-50%, ${isBack ? '-100%' : '0'})`;
    });
  }

  private readonly draw = (now: number): void => {
    this.frame = requestAnimationFrame(this.draw);
    const seconds = Math.min(0.1, (now - this.last) / 1000);
    this.last = now;
    const data = this.data;
    const pace = data && data.speed > 1 ? 2.2 : 1;

    data?.stations.forEach((station, s) => {
      const machine = this.machines[s];
      const isWorking = data.speed > 0 && !station.down && station.at !== null && station.done < 1;
      if (isWorking && !this.isCalm) machine.turn += seconds * pace;
      machine.work(machine.turn, station.done);
    });

    for (const [id, piece] of this.pieces) {
      piece.at += (piece.to - piece.at) * (this.isCalm ? 1 : 1 - Math.exp(-seconds * 3.2 * pace));
      const p = pointAt(piece.at);
      piece.group.position.set(p.x, BELT, p.y);
      if (piece.isLeaving && piece.to - piece.at < 0.15) {
        this.scene.remove(piece.group);
        this.pieces.delete(id);
      }
    }
    this.renderer.render(this.scene, this.camera);
  };
}
