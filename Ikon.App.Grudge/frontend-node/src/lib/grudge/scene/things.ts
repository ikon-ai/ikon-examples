import * as THREE from 'three';
import * as K from '../kit';
import { COATS } from '../look';
import { BOSS, PILLARS, RATE } from '../rules/move';
import type { Scene } from '../fight';
import type { Attack, Thrown } from '../snapshot';
import type { Dust } from './dust';
import { comb, type Duke } from './duke';
import { at, dispose, join } from './shapes';

const MOST_BALLS = 72;
const MOST_CURLERS = 18;
const MOST_SPLATS = 90;
const CREAM = new THREE.Color('#FFF3DC');
const PERFUME = new THREE.Color('#FF8FCB');
const LACQUER = new THREE.Color('#D9FFF6');
const POWDER = new THREE.Color('#FBD0BC');

/** Everything that flies: cream puffs, his comb, his curlers, perfume and hairspray. */
export class Things {
  readonly group = new THREE.Group();
  private readonly balls: THREE.InstancedMesh;
  private readonly curlers: THREE.InstancedMesh;
  private readonly splats: THREE.InstancedMesh;
  private readonly comb: THREE.Mesh;
  private readonly wave: THREE.Mesh;
  private readonly jet: THREE.Mesh<THREE.BufferGeometry, THREE.MeshBasicMaterial>;
  private readonly cloud: THREE.InstancedMesh;
  private nextSplat = 0;
  private owed = 0;

  constructor(private readonly dust: Dust, private readonly duke: Duke) {
    const many = (shape: THREE.BufferGeometry, material: THREE.Material, count: number) => {
      const mesh = new THREE.InstancedMesh(shape, material, count);
      mesh.frustumCulled = false;
      mesh.castShadow = true;
      mesh.count = 0;
      return mesh;
    };
    const cream = new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.55, sheen: 0.6 });
    this.balls = many(join([
      { shape: new THREE.SphereGeometry(0.4, 20, 14), color: '#FFF3DC', at: at(0, 0.12, 0, 0, 0, 0, 1, 0.85, 1) },
      { shape: new THREE.SphereGeometry(0.42, 20, 12), color: '#E3A15A', at: at(0, -0.1, 0, 0, 0, 0, 1, 0.55, 1) },
      { shape: new THREE.SphereGeometry(0.17, 14, 10), color: '#FFFFFF', at: at(0, 0.5, 0) },
    ]), cream, MOST_BALLS);
    this.curlers = many(join([
      { shape: new THREE.CylinderGeometry(0.75, 0.75, 2.3, 24, 1, true), color: '#FF5FA2', at: at(0, 0, 0, 0, 0, Math.PI / 2) },
      ...[-0.8, 0, 0.8].map((x) => ({ shape: new THREE.TorusGeometry(0.78, 0.13, 8, 24), color: '#FFD23F', at: at(x, 0, 0, 0, Math.PI / 2) })),
    ]), new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.3, clearcoat: 0.6, side: THREE.DoubleSide }), MOST_CURLERS);
    this.splats = many(splat(), new THREE.MeshPhysicalMaterial({ roughness: 0.4, clearcoat: 0.5 }), MOST_SPLATS);
    for (let i = 0; i < MOST_SPLATS; i++) this.splats.setColorAt(i, CREAM);
    this.splats.castShadow = false;
    duke.body.add(this.splats);
    this.comb = new THREE.Mesh(comb(), new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.25, clearcoat: 0.8 }));
    this.comb.castShadow = true;
    this.wave = new THREE.Mesh(new THREE.TorusGeometry(1, 0.052, 10, 160).rotateX(Math.PI / 2), new THREE.MeshPhysicalMaterial({ color: '#FFC9B0', roughness: 1, sheen: 1 }));
    this.wave.castShadow = true;
    const cone = new THREE.CylinderGeometry(1.75, 0.18, 17, 24, 1, true).rotateX(Math.PI / 2).translate(0, 0, 8.5);
    this.jet = new THREE.Mesh(cone, new THREE.MeshBasicMaterial({ color: '#E6FFFA', transparent: true, opacity: 0.42, depthWrite: false, side: THREE.DoubleSide }));
    this.cloud = many(new THREE.SphereGeometry(1, 20, 14), new THREE.MeshPhysicalMaterial({ color: '#FF9BD0', transparent: true, opacity: 0.4, roughness: 1, depthWrite: false }), 22);
    this.cloud.castShadow = false;
    this.group.add(this.balls, this.curlers, this.comb, this.wave, this.jet, this.cloud);
  }

  show(scene: Scene, dt: number, time: number) {
    const { step } = scene;
    const { attacks, thrown } = scene.now;
    const place = new THREE.Matrix4();
    const spin = new THREE.Quaternion();
    const one = new THREE.Vector3(1, 1, 1);
    let n = 0;
    const ball = (p: THREE.Vector3, turn: number, size = 1) => {
      if (n >= MOST_BALLS) return;
      this.balls.setMatrixAt(n++, place.compose(p, spin.setFromEuler(new THREE.Euler(turn, turn * 0.6, 0)), one.setScalar(size)));
    };
    for (const t of thrown) {
      const u = (step - t.start) / t.flight;
      if (u >= 0 && u < 1) ball(wayOf(t, scene, u), step * 0.3 + t.id, 1.25);
    }

    let c = 0;
    this.comb.visible = this.wave.visible = this.jet.visible = false;
    this.cloud.count = 0;
    this.owed = Math.min(8, this.owed + dt * 90);
    const puffs = Math.floor(this.owed);
    this.owed -= puffs;
    for (const a of attacks) {
      const t = step - K.strikesAt(a);
      if (a.kind === K.RETURN && t < 0) {
        const u = (step - a.start) / a.warn;
        ball(new THREE.Vector3(a.fromX + (a.x - a.fromX) * u, 7.5 * (1 - u) + 5 * Math.sin(u * Math.PI) + 0.5, a.fromZ + (a.z - a.fromZ) * u), step * 0.5, 2.1);
      }
      if (a.kind === K.CURLERS) {
        for (let i = 0; i < K.CURLER_COUNT && c < MOST_CURLERS; i++) {
          const late = t - i * K.CURLER_EVERY;
          if (late < -34 || late > 26) continue;
          const [x, z] = K.curlerSpot(a.id, i);
          const high = late < 0 ? (-late / 34) ** 0.8 * 26 : Math.abs(Math.sin((late / 26) * Math.PI)) * 1.6;
          this.curlers.setMatrixAt(c++, place.compose(new THREE.Vector3(a.x + x + (late > 0 ? late * 0.05 : 0), high + 0.75, a.z + z), spin.setFromEuler(new THREE.Euler(late * 0.12, i * 1.3, late > 0 ? 0 : late * 0.09)), one.setScalar(late > 18 ? (26 - late) / 8 : 1)));
        }
      }
      if (t < 0) continue;
      if (a.kind === K.COMB && t <= K.lastSteps(a)) {
        const reach = K.combReach(a, t);
        this.comb.visible = true;
        this.comb.position.set(a.fromX + Math.sin(a.angle) * reach, 1.3, a.fromZ + Math.cos(a.angle) * reach);
        this.comb.rotation.set(Math.PI / 2, 0, -t * 0.42);
        this.comb.scale.setScalar(0.72);
      }
      if (a.kind === K.STOMP && t <= K.lastSteps(a)) this.ring(a, t, puffs);
      if (a.kind === K.PERFUME && t <= K.lastSteps(a) + 30) this.smell(a, t, time, puffs);
      if (a.kind === K.SPRAY && t <= K.lastSteps(a)) this.spray(a, t, puffs);
    }
    this.balls.count = n;
    this.curlers.count = c;
    for (const mesh of [this.balls, this.curlers, this.cloud]) mesh.instanceMatrix.needsUpdate = true;
  }

  /** Cream that sticks to him. x and z: the way to whoever threw it, seen by him. */
  splat(x: number, z: number, seat: number) {
    const angle = Math.atan2(x, z) + (Math.random() - 0.5) * 1.5;
    const y = 7 + Math.random() * 7.4;
    const r = y > 9.8 ? 2.9 - (y - 9.8) * 0.4 : 2.85;
    const out = new THREE.Vector3(Math.sin(angle), 0.12, Math.cos(angle)).normalize();
    const turn = new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 0, 1), out);
    const size = 0.5 + Math.random() * 0.55;
    this.splats.setMatrixAt(this.nextSplat, new THREE.Matrix4().compose(new THREE.Vector3(out.x * r, y, out.z * r), turn, new THREE.Vector3(size, size, size)));
    this.splats.setColorAt(this.nextSplat, CREAM.clone().lerp(new THREE.Color(COATS[seat] ?? '#ffffff'), 0.28));
    this.nextSplat = (this.nextSplat + 1) % MOST_SPLATS;
    this.splats.count = Math.min(MOST_SPLATS, this.splats.count + 1);
    this.splats.instanceMatrix.needsUpdate = true;
    this.splats.instanceColor!.needsUpdate = true;
  }

  /** He has washed. */
  wash() {
    this.splats.count = 0;
    this.nextSplat = 0;
  }

  close() {
    this.duke.body.remove(this.splats);
    dispose(this.splats);
    dispose(this.group);
  }

  /** A roll of powder that runs outwards. */
  private ring(a: Attack, t: number, puffs: number) {
    const r = K.ringRadius(t);
    if (r > 23) return;
    this.wave.visible = true;
    this.wave.position.set(a.fromX, 0.12, a.fromZ);
    this.wave.scale.set(r, 13, r);
    for (let i = 0; i < puffs * 2; i++) {
      const w = Math.random() * 6.3;
      this.dust.add({ x: a.fromX + Math.sin(w) * r, y: 0.5, z: a.fromZ + Math.cos(w) * r, vx: Math.sin(w) * 5, vy: 1.6 + Math.random() * 1.6, vz: Math.cos(w) * 5, life: 0.5, size: 0.4, grow: 2.6, streak: 0, color: POWDER, alpha: 0.5, fall: 3, drag: 2 });
    }
  }

  private smell(a: Attack, t: number, time: number, puffs: number) {
    const grown = Math.min(1, t / 16) * (t > K.CLOUD_STEPS ? Math.max(0, 1 - (t - K.CLOUD_STEPS) / 30) : 1);
    const place = new THREE.Matrix4();
    for (let i = 0; i < 11; i++) {
      const w = i * 2.4;
      const far = i === 0 ? 0 : (0.5 + (i % 3) * 0.28) * 3.2;
      const size = (1.25 + (i % 4) * 0.32 + Math.sin(time * 2 + i) * 0.14) * grown;
      this.cloud.setMatrixAt(this.cloud.count++, place.makeScale(size, size * 0.9, size).setPosition(a.x + Math.sin(w + time * 0.3) * far, 1.1 + (i % 3) * 0.55, a.z + Math.cos(w + time * 0.3) * far));
    }
    for (let i = 0; i < puffs; i++) {
      const w = Math.random() * 6.3;
      const far = Math.sqrt(Math.random()) * 3.8;
      this.dust.add({ x: a.x + Math.sin(w) * far, y: 0.4 + Math.random() * 2.4, z: a.z + Math.cos(w) * far, vx: 0, vy: 0.5, vz: 0, life: 1, size: 0.8, grow: 1.8, streak: 0, color: PERFUME, alpha: 0.2, fall: 0, drag: 0 });
    }
  }

  private spray(a: Attack, t: number, puffs: number) {
    const angle = K.sprayAngle(a, t);
    const from = this.duke.nozzle;
    // A lipstick in the way stops the jet
    let long = 22 - BOSS;
    for (const p of PILLARS) {
      const [dx, dz] = [p.x - a.fromX, p.z - a.fromZ];
      if (Math.abs(K.turnTo(angle, Math.atan2(dx, dz))) < 0.13) long = Math.min(long, Math.hypot(dx, dz) - BOSS - 1.4);
    }
    const to = new THREE.Vector3(a.fromX + Math.sin(angle) * (BOSS + long), 0.8, a.fromZ + Math.cos(angle) * (BOSS + long));
    this.jet.visible = true;
    this.jet.position.copy(from);
    this.jet.lookAt(to);
    this.jet.scale.z = from.distanceTo(to) / 17;
    this.jet.material.opacity = 0.34 + 0.1 * Math.sin(t * 1.7);
    const way = to.clone().sub(from).normalize();
    for (let i = 0; i < puffs * 2; i++) {
      const u = Math.random();
      const rnd = () => (Math.random() - 0.5) * 2.4 * u;
      const p = from.clone().lerp(to, u);
      this.dust.add({ x: p.x + rnd(), y: p.y + rnd() * 0.6, z: p.z + rnd(), vx: way.x * 26, vy: way.y * 26, vz: way.z * 26, life: 0.24, size: 0.05 + u * 0.05, grow: 2, streak: 0.05, color: LACQUER, alpha: 0.7, fall: 0, drag: 0 });
    }
  }
}

/** Where something thrown is on its way to his hair. */
export function wayOf(t: Thrown, scene: Scene, u: number): THREE.Vector3 {
  const from = new THREE.Vector3(t.x, t.y + 1.7, t.z);
  const p = PILLARS[t.pillar];
  const far = Math.max(1, Math.hypot(t.x - scene.bossX, t.z - scene.bossZ));
  const to = p ? new THREE.Vector3(p.x, 3 + (t.id % 3), p.z) : new THREE.Vector3(scene.bossX + ((t.x - scene.bossX) / far) * 2.2, 9 + (t.id % 6) * 0.8, scene.bossZ + ((t.z - scene.bossZ) / far) * 2.2);
  const high = (t.flight / RATE) * 4.6;
  const out = from.lerp(to, u);
  out.y += Math.sin(u * Math.PI) * high;
  return out;
}

/** A blob with drops that run down. */
function splat() {
  const parts: { shape: THREE.BufferGeometry; at: THREE.Matrix4 }[] = [{ shape: new THREE.SphereGeometry(1, 18, 12), at: at(0, 0, 0, 0, 0, 0, 0.8, 0.75, 0.34) }];
  for (let i = 0; i < 7; i++) {
    const a = (i / 7) * Math.PI * 2 + (i % 2) * 0.3;
    const r = 0.72 + (i % 3) * 0.16;
    parts.push({ shape: new THREE.SphereGeometry(1, 10, 8), at: at(Math.sin(a) * r, Math.cos(a) * r, -0.05, 0, 0, 0, 0.2 + (i % 3) * 0.07, 0.2 + (i % 3) * 0.07, 0.17) });
  }
  parts.push({ shape: new THREE.CapsuleGeometry(1, 3, 6, 10), at: at(0.25, -0.95, 0, 0, 0, 0, 0.15, 0.2, 0.15) }, { shape: new THREE.CapsuleGeometry(1, 2, 6, 10), at: at(-0.3, -0.8, 0, 0, 0, 0, 0.12, 0.2, 0.12) });
  const shape = join(parts);
  shape.deleteAttribute('color');
  return shape;
}
