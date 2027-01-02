import * as THREE from 'three';
import type { Standing } from '../../../generated/protocol/sky-things';
import { godColor } from '../colors';
import { type Ground, RADIUS, randomFrom } from '../ground';
import type { Solid } from './people';
import { closeShapes, KIND, type Kind, scaleOf, shapeOf } from './shapes';

interface Shown {
  kind: Kind;
  group: THREE.Group;
  /** What the shape was made of. */
  mark: string;
  scale: number;
  want: number;
  home: THREE.Vector3;
  color: number;
  /** Where a hand holds it, or null when it stands. */
  held: THREE.Vector3 | null;
}

/** How much room things take on the ground, in metres. People walk round them. */
const ROOM: Partial<Record<Kind, number>> = { hut: 0.86, fire: 0.62, rock: 0.45, tree: 0.24, bush: 0.42, tower: 0.62, shrine: 0.6, stones: 0.34, lantern: 0.14 };
/** Things that lie flat follow the shape of the ground. */
const FLAT: Kind[] = ['field', 'fire', 'flowers'];

const UP = new THREE.Vector3(0, 1, 0);

/** Puts a thing upright on the round ground, turned some way round. */
export function standOn(object: THREE.Object3D, dir: THREE.Vector3, turn: number) {
  object.quaternion.setFromUnitVectors(UP, dir);
  object.rotateY(turn);
}

/** Everything that stands on the ground. */
export class Things {
  readonly group = new THREE.Group();
  readonly all = new Map<number, Shown>();
  solid: Solid[] = [];
  private isFirst = true;
  private readonly bent = new Map<string, THREE.BufferGeometry>();

  constructor(private readonly ground: Ground, private readonly material: THREE.Material) {}

  set(things: Standing[]) {
    const there = new Set(things.map((t) => t.Id));
    for (const [id, shown] of this.all) {
      if (there.has(id)) continue;
      this.group.remove(shown.group);
      this.all.delete(id);
    }
    for (const t of things) {
      const kind = KIND[t.Kind];
      const color = t.Color >= 0 ? godColor(t.Color) : '#ffd9a0';
      const isMade = kind === 'field' || kind === 'hut' || kind === 'stones' || kind === 'tower' || kind === 'shrine' || kind === 'bush';
      const mark = `${kind}-${t.Look}-${isMade ? (kind === 'bush' ? t.Size > 7 : t.Size) : 0}-${t.Water}-${kind === 'shrine' ? color : ''}`;
      let shown = this.all.get(t.Id);
      if (!shown) {
        shown = { kind, group: new THREE.Group(), mark: '', scale: this.isFirst ? scaleOf(kind, t.Size) : 0.01, want: 1, home: new THREE.Vector3(), color: t.Color, held: null };
        this.all.set(t.Id, shown);
        this.group.add(shown.group);
      }
      if (shown.mark !== mark) {
        shown.mark = mark;
        shown.group.clear();
        const shapes = shapeOf(kind, t.Look, t.Size, t.Water, color);
        for (const [i, g] of shapes.entries()) {
          const mesh = new THREE.Mesh(FLAT.includes(kind) ? this.bend(`${t.Id}-${i}`, g, new THREE.Vector3(t.X, t.Y, t.Z).normalize()) : g, this.material);
          mesh.castShadow = kind !== 'flowers';
          mesh.receiveShadow = true;
          shown.group.add(mesh);
        }
      }
      shown.want = scaleOf(kind, t.Size);
      shown.home.set(t.X, t.Y, t.Z).normalize();
      const random = randomFrom(t.Id * 31);
      // Trees, bushes and rocks are moved a little off the grid. Huts are not, because people have to find the door
      if (kind === 'tree' || kind === 'bush' || kind === 'rock') shown.home.add(new THREE.Vector3(random() - 0.5, random() - 0.5, random() - 0.5).multiplyScalar(0.065)).normalize();
      this.settle(shown, random() * 6.283);
    }
    this.solid = [...this.all.values()].flatMap((s) => (ROOM[s.kind] && !s.held ? [{ dir: s.home, wide: (ROOM[s.kind]! * Math.min(1, s.want)) / RADIUS }] : []));
    this.isFirst = false;
  }

  /** Shows which things are in somebody's hand, and where. */
  lift(held: Map<number, THREE.Vector3>) {
    for (const [id, shown] of this.all) {
      const at = held.get(id) ?? null;
      if (at) shown.held = at;
      else if (shown.held) {
        shown.held = null;
        this.settle(shown, id);
      }
    }
  }

  draw(dt: number) {
    for (const shown of this.all.values()) {
      if (Math.abs(shown.scale - shown.want) > 0.001) {
        shown.scale += (shown.want - shown.scale) * Math.min(1, dt * 3.5);
        shown.group.scale.setScalar(shown.scale);
      }
      if (shown.held) shown.group.position.lerp(shown.held, Math.min(1, dt * 14));
    }
  }

  close() {
    closeShapes();
    this.bent.forEach((g) => g.dispose());
  }

  /** Lays a flat thing on the round and uneven ground. */
  private bend(key: string, shape: THREE.BufferGeometry, home: THREE.Vector3): THREE.BufferGeometry {
    const g = shape.clone();
    const place = g.getAttribute('position');
    const stand = new THREE.Object3D();
    this.ground.at(home, stand.position, -0.02);
    standOn(stand, home, 0);
    stand.updateMatrixWorld();
    const p = new THREE.Vector3();
    const dir = new THREE.Vector3();
    for (let i = 0; i < place.count; i++) {
      p.fromBufferAttribute(place, i);
      const above = p.y;
      stand.localToWorld(p.setY(0));
      this.ground.at(dir.copy(p).normalize(), p, above);
      stand.worldToLocal(p);
      place.setXYZ(i, p.x, p.y, p.z);
    }
    this.bent.get(key)?.dispose();
    this.bent.set(key, g);
    return g;
  }

  private settle(shown: Shown, turn: number) {
    this.ground.at(shown.home, shown.group.position, -0.02);
    // Doors, signs and boats look at the first camera
    const isFacing = shown.kind === 'hut' || shown.kind === 'shrine' || shown.kind === 'bench' || shown.kind === 'boat' || FLAT.includes(shown.kind);
    standOn(shown.group, shown.home, isFacing ? 0 : turn);
    shown.group.scale.setScalar(shown.scale);
  }
}
