import * as THREE from 'three';
import { Line2 } from 'three/examples/jsm/lines/Line2.js';
import { LineGeometry } from 'three/examples/jsm/lines/LineGeometry.js';
import { LineMaterial } from 'three/examples/jsm/lines/LineMaterial.js';
import type { Pt, Site } from './site';

// The viaduct as the server worked it out (World/Viaduct.cs), and the train that runs on it.

export interface LineData {
  /** x, y, height of the rails, metres from the start. */
  rails: [number, number, number, number][];
  spans: { from: number; to: number; depth: number; cable: boolean }[];
  piers: { x: number; y: number; ground: number; top: number; tower: boolean; bad: boolean }[];
  stations: { name: string; x: number; y: number; z: number; heading: number }[];
  /** Where the line can be grabbed: its bends, and the straights a new bend can be pulled out of. */
  bends: { x: number; y: number; z: number; at: Pt }[];
  adds: { x: number; y: number; z: number; index: number }[];
  problems: { x: number; y: number }[];
  inTheWay: number[];
  flood: boolean;
}

const DECK_HALF = 4.6;
const TOWER_LEG = 6;
const GROW_MS = 650;
const LONGEST_WAIT_MS = 3500;
const CAR = 17;
const CARS = 3;

const DECK = new THREE.MeshStandardMaterial({ color: '#33302c', roughness: 0.75, side: THREE.DoubleSide });
const COLUMN = new THREE.MeshStandardMaterial({ color: '#57514a', roughness: 0.9 });
const BAD = new THREE.MeshStandardMaterial({ color: '#e0604a', roughness: 0.8 });
const PLATFORM = new THREE.MeshStandardMaterial({ color: '#f3c969', roughness: 0.7 });
const CABLE = new THREE.LineBasicMaterial({ color: '#33302c' });
// From far away the deck is thinner than a pixel, so a line of fixed width on screen stands in for it
const FAR_LINE = new LineMaterial({ color: '#33302c', linewidth: 4.5 });
const TRAIN = new THREE.MeshStandardMaterial({ color: '#ee7b3c', roughness: 0.5 });

export class Line {
  readonly group = new THREE.Group();
  private readonly far: Line2;
  private readonly growing: { object: THREE.Object3D; from: number; to: number; start: number }[] = [];
  readonly keys = new Set<string>();

  /** With the keys of the line before, whatever is new rises or settles into place. */
  constructor(
    private readonly site: Site,
    readonly data: LineData,
    before: Set<string> | null,
  ) {
    const now = performance.now();
    const length = this.length;
    this.far = new Line2(new LineGeometry().setPositions(data.rails.flatMap(([x, y, z]) => site.toScene(x, y, z + 1).toArray())), FAR_LINE);
    this.group.add(this.far);
    const add = (key: string, object: THREE.Object3D, along: number, drop: number) => {
      this.keys.add(key);
      this.group.add(object);
      if (before && !before.has(key)) {
        const to = object.position.y;
        object.position.y = to + drop;
        object.visible = false;
        this.growing.push({ object, from: to + drop, to, start: now + (along / length) * LONGEST_WAIT_MS });
      }
    };

    for (const span of data.spans) {
      const middle = this.at((span.from + span.to) / 2);
      add(`span:${near(middle.x)}:${near(middle.y)}:${Math.round(middle.z)}:${near(span.to - span.from)}`, this.deck(span.from, span.to, span.depth), span.from, 26);
      if (span.cable) this.group.add(this.cables(span.from, span.to));
    }

    for (const pier of data.piers) {
      const ground = Math.max(pier.ground, 0);
      const top = pier.tower ? pier.top + 44 : pier.top;
      const height = Math.max(top - ground + 1, 1);
      const along = this.nearest(pier.x, pier.y);
      const column = new THREE.Group();
      // A tower holds the cables above the rails, so it stands on two legs with the train between them
      for (const side of pier.tower ? [-TOWER_LEG, TOWER_LEG] : [0]) {
        const leg = new THREE.Mesh(new THREE.BoxGeometry(2.6, height, pier.tower ? 2.2 : 4.4), pier.bad ? BAD : COLUMN);
        leg.position.z = side;
        leg.castShadow = true;
        column.add(leg);
      }
      column.rotation.y = this.at(along).heading;
      column.position.copy(site.toScene(pier.x, pier.y, ground - 1 + height / 2));
      add(`pier:${near(pier.x)}:${near(pier.y)}:${Math.round(top)}`, column, along, -height);
    }

    for (const station of data.stations) {
      for (const [z, thick, color] of [[-0.6, 1, PLATFORM], [5.2, 0.5, PLATFORM]] as const) {
        const slab = new THREE.Mesh(new THREE.BoxGeometry(90, thick, 17), color);
        slab.position.copy(site.toScene(station.x, station.y, station.z + z));
        slab.rotation.y = station.heading;
        slab.castShadow = true;
        add(`station:${near(station.x)}:${near(station.y)}:${z}`, slab, this.nearest(station.x, station.y), 40);
      }
      const label = labelSprite(station.name);
      label.position.copy(site.toScene(station.x, station.y, station.z + 16));
      this.group.add(label);
    }
  }

  get length(): number {
    return this.data.rails[this.data.rails.length - 1][3];
  }

  at(along: number): { x: number; y: number; z: number; heading: number } {
    const { rails } = this.data;
    const step = this.length / (rails.length - 1);
    const i = Math.min(Math.max(Math.floor(along / step), 0), rails.length - 2);
    const [a, b] = [rails[i], rails[i + 1]];
    const t = Math.min(Math.max(along / step - i, 0), 1);
    return { x: a[0] + (b[0] - a[0]) * t, y: a[1] + (b[1] - a[1]) * t, z: a[2] + (b[2] - a[2]) * t, heading: Math.atan2(b[1] - a[1], b[0] - a[0]) };
  }

  showFrom(distance: number) {
    this.far.visible = distance > 2200;
  }

  /** Moves whatever is still arriving. Returns whether anything moved, so shadows are drawn again only then. */
  grow(now: number): boolean {
    let moved = false;
    for (let i = this.growing.length - 1; i >= 0; i--) {
      const { object, from, to, start } = this.growing[i];
      const t = Math.min((now - start) / GROW_MS, 1);
      if (t < 0) continue;
      moved = true;
      object.visible = true;
      object.position.y = to + (from - to) * Math.pow(1 - t, 3);
      if (t >= 1) this.growing.splice(i, 1);
    }
    return moved;
  }

  dispose() {
    this.group.traverse((object) => {
      if (object instanceof THREE.Mesh || object instanceof THREE.LineSegments) object.geometry.dispose();
      if (object instanceof THREE.Sprite) {
        object.material.map?.dispose();
        object.material.dispose();
      }
    });
  }

  private nearest(x: number, y: number): number {
    let best = this.data.rails[0];
    for (const p of this.data.rails) if (Math.hypot(p[0] - x, p[1] - y) < Math.hypot(best[0] - x, best[1] - y)) best = p;
    return best[3];
  }

  // The deck of one span: a trough swept along the line
  private deck(from: number, to: number, depth: number): THREE.Mesh {
    const steps = Math.max(2, Math.ceil((to - from) / 6));
    const positions: number[] = [];
    let last: THREE.Vector3[] | null = null;

    for (let s = 0; s <= steps; s++) {
      const p = this.at(from + ((to - from) * s) / steps);
      const [nx, ny] = [-Math.sin(p.heading), Math.cos(p.heading)];
      const corner = (side: number, z: number) => this.site.toScene(p.x + nx * side, p.y + ny * side, p.z + z);
      const section = [
        corner(DECK_HALF, 0.9), corner(DECK_HALF * 0.55, -0.8 - depth), corner(-DECK_HALF * 0.55, -0.8 - depth),
        corner(-DECK_HALF, 0.9), corner(-DECK_HALF + 0.4, -0.3), corner(DECK_HALF - 0.4, -0.3),
      ];
      if (last) {
        for (let k = 0; k < section.length; k++) {
          const n = (k + 1) % section.length;
          for (const v of [last[k], section[k], section[n], last[k], section[n], last[n]]) positions.push(v.x, v.y, v.z);
        }
      }
      last = section;
    }

    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    geometry.computeVertexNormals();
    const mesh = new THREE.Mesh(geometry, DECK);
    mesh.castShadow = true;
    return mesh;
  }

  private cables(from: number, to: number): THREE.LineSegments {
    const points: THREE.Vector3[] = [];
    for (const [end, direction] of [[from, 1], [to, -1]] as const) {
      const tower = this.at(end);
      for (let k = 1; k <= 8; k++) {
        const p = this.at(end + (direction * (to - from) * k) / 17);
        for (const side of [-1, 1]) {
          const beside = (q: typeof p, metres: number, up: number) => this.site.toScene(q.x - Math.sin(q.heading) * side * metres, q.y + Math.cos(q.heading) * side * metres, q.z + up);
          points.push(beside(tower, TOWER_LEG, 16 + k * 3), beside(p, DECK_HALF, 0.9));
        }
      }
    }
    return new THREE.LineSegments(new THREE.BufferGeometry().setFromPoints(points), CABLE);
  }
}

export class Train {
  readonly group = new THREE.Group();
  along = 200;

  constructor(private readonly site: Site) {
    for (let i = 0; i < CARS; i++) {
      const car = new THREE.Mesh(new THREE.BoxGeometry(CAR - 1, 3.6, 3), TRAIN);
      car.castShadow = true;
      this.group.add(car);
    }
  }

  run(line: Line, metres: number) {
    this.along += metres;
    if (this.along > line.length - 5) this.along = CAR * CARS;
    this.group.children.forEach((car, i) => {
      const p = line.at(this.along - CAR * (i + 0.5));
      car.position.copy(this.site.toScene(p.x, p.y, p.z + 2));
      car.rotation.y = p.heading;
    });
  }
}

// A pier that moved less than two metres is the same pier
function near(metres: number): number {
  return Math.round(metres / 2);
}

function labelSprite(text: string): THREE.Sprite {
  const canvas = document.createElement('canvas');
  const font = '600 30px "Hanken Grotesk", system-ui, sans-serif';
  const g = canvas.getContext('2d')!;
  g.font = font;
  canvas.width = Math.ceil(g.measureText(text).width) + 36;
  canvas.height = 52;
  g.font = font;
  g.fillStyle = '#33302c';
  g.beginPath();
  g.roundRect(0, 0, canvas.width, canvas.height, 26);
  g.fill();
  g.fillStyle = '#fffaf2';
  g.textBaseline = 'middle';
  g.fillText(text, 18, 28);
  const map = new THREE.CanvasTexture(canvas);
  map.colorSpace = THREE.SRGBColorSpace;
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map, depthTest: false, sizeAttenuation: false, toneMapped: false }));
  sprite.scale.set((canvas.width / canvas.height) * 0.023, 0.023, 1);
  sprite.center.set(0.5, -0.75);
  sprite.renderOrder = 10;
  return sprite;
}
