import * as THREE from 'three';
import type { City, Pt } from './city';
import { Kit } from './kit';

const TRAM_SPEED = 7.5;
const TRAM_EVERY = 1150;
const PARTS = 3;
const PART = 8.6;
const FOLK = 70;
const GULLS = 14;
const COATS = ['#c8553d', '#e0a94a', '#567d8c', '#f0e6d2', '#7b8f5a', '#8a5a78', '#33506e'];

interface Way {
  points: Pt[];
  far: number[];
  long: number;
}

export interface TramPart {
  x: number;
  y: number;
  heading: number;
}

/** What moves by itself: trams on their real tracks, people, gulls and boats. Trams follow the clock, so everybody sees them in the same place. */
export class Life {
  readonly group = new THREE.Group();
  readonly trams: TramPart[] = [];
  private readonly ways: Way[];
  private readonly tramMeshes: THREE.Mesh[] = [];
  private readonly folk: { coats: THREE.InstancedMesh; bodies: THREE.InstancedMesh; spots: { x: number; y: number; turn: number; away: number; ax: number; ay: number }[]; near: number[] };
  private readonly wings: { bird: THREE.Group; left: THREE.Mesh; right: THREE.Mesh; phase: number }[] = [];
  private readonly boats: THREE.Object3D[] = [];
  private sorted = -1;

  constructor(private readonly city: City, material: THREE.Material) {
    this.ways = city.lines('trams').map((points) => {
      const far = [0];
      for (let i = 1; i < points.length; i++) far.push(far[i - 1] + Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]));
      return { points, far, long: far[far.length - 1] };
    });

    const middle = tramPart(false).build();
    const end = tramPart(true).build();
    for (const way of this.ways) {
      for (let k = 0; k < Math.floor(way.long / TRAM_EVERY); k++) {
        for (let p = 0; p < PARTS; p++) {
          const mesh = new THREE.Mesh(p === 1 ? middle : end, material);
          mesh.castShadow = mesh.receiveShadow = true;
          this.tramMeshes.push(mesh);
          this.trams.push({ x: 0, y: 0, heading: 0 });
          this.group.add(mesh);
        }
      }
    }
    this.folk = this.people(material);
    this.gulls(material);
    this.harbour(material);
  }

  private people(material: THREE.Material) {
    const coat = new Kit().add(new THREE.CapsuleGeometry(0.2, 0.5, 4, 8), '#ffffff', 0, 1.08, 0).build();
    const body = new Kit()
      .box('#39405a', 0.13, 0.82, 0.16, -0.1, 0, 0).box('#39405a', 0.13, 0.82, 0.16, 0.1, 0, 0)
      .add(new THREE.SphereGeometry(0.135, 9, 7), '#dfae8c', 0, 1.66, 0).add(new THREE.SphereGeometry(0.15, 9, 5, 0, Math.PI * 2, 0, Math.PI * 0.5), '#5a4336', 0, 1.69, 0.02)
      .build();
    const [coats, bodies] = [coat, body].map((shape) => {
      const mesh = new THREE.InstancedMesh(shape, material, FOLK);
      mesh.castShadow = true;
      mesh.frustumCulled = false;
      this.group.add(mesh);
      return mesh;
    });
    const spots: { x: number; y: number; turn: number; away: number; ax: number; ay: number }[] = [];
    const add = (x: number, y: number, i: number) => {
      if (this.city.taken(x, y) < 0.05 && !this.city.isRoad(x, y)) spots.push({ x, y, turn: i * 2.4, away: 0, ax: 0, ay: 0 });
    };
    this.city.file.signs.forEach((s, k) => {
      for (let i = 0; i < 9; i++) add(s.x + Math.cos(i * 2.4 + k) * (6 + i * 4.5), s.y + Math.sin(i * 2.4 + k) * (6 + i * 4.5), i + k);
    });
    this.city.lamps.forEach(([x, y], i) => i % 3 === 0 && add(x + 1.2, y + 0.8, i));
    for (let i = 0; i < 26; i++) add(1484 + (i % 13) * 6.2, 1508 + Math.floor(i / 13) * 10 + (i % 3), i);
    return { coats, bodies, spots, near: [] };
  }

  private gulls(material: THREE.Material) {
    const body = new Kit().add(new THREE.CapsuleGeometry(0.11, 0.4, 3, 7), '#fbf8f2', 0, 0, 0, [Math.PI / 2, 0, 0]).add(new THREE.ConeGeometry(0.035, 0.12, 5), '#f0a531', 0, 0, -0.36, [-Math.PI / 2, 0, 0]).build();
    const wing = (s: number) => new Kit().box('#fbf8f2', 0.42, 0.025, 0.24, s * 0.24, 0, 0).box('#d4d9dd', 0.4, 0.02, 0.17, s * 0.62, 0, 0.03).box('#3a3c44', 0.14, 0.02, 0.1, s * 0.86, 0, 0.06).build();
    const [l, r] = [wing(-1), wing(1)];
    for (let i = 0; i < GULLS; i++) {
      const bird = new THREE.Group();
      const left = new THREE.Mesh(l, material);
      const right = new THREE.Mesh(r, material);
      bird.add(new THREE.Mesh(body, material), left, right);
      bird.scale.setScalar(1.5);
      this.wings.push({ bird, left, right, phase: i * 1.7 });
      this.group.add(bird);
    }
  }

  private harbour(material: THREE.Material) {
    const hull = (paint: string, w: number, h: number, long: number, k: Kit, y = 0) => {
      const s = new THREE.Shape([new THREE.Vector2(-w / 2, long / 2), new THREE.Vector2(w / 2, long / 2), new THREE.Vector2(w / 2, -long * 0.2), new THREE.Vector2(0, -long / 2), new THREE.Vector2(-w / 2, -long * 0.2)]);
      k.add(new THREE.ExtrudeGeometry(s, { depth: h, bevelEnabled: false }), paint, 0, y + h, 0, [Math.PI / 2, 0, 0]);
    };
    const sail = new Kit();
    hull('#fdfaf3', 2.3, 0.9, 7.5, sail, -0.2);
    sail.box('#b58657', 1.4, 0.35, 2.6, 0, 0.7, 0.4).post('#e8e4da', 0.06, 0.04, 9.5, 0, 0.7, -0.6, 5).bar('#e8e4da', [0, 1.7, -0.5], [0, 1.7, 2.7], 0.09);
    const ferry = new Kit();
    hull('#fdfaf3', 9, 3.2, 38, ferry, -0.6);
    hull('#2d6d9b', 9.1, 0.7, 38.2, ferry, 0.3);
    ferry.box('#fdfaf3', 7.4, 2.6, 22, 0, 2.6, 3).box('#49697f', 7.5, 0.9, 21, 0, 3.6, 3).box('#fdfaf3', 5.6, 2.3, 9, 0, 5.2, 0).box('#49697f', 5.7, 0.9, 8.6, 0, 6, 0).post('#f08a2c', 0.9, 0.8, 2.4, 0, 7.5, 3, 10);

    const small = sail.build();
    const big = ferry.build();
    const put = (g: THREE.BufferGeometry, x: number, y: number, turn: number) => {
      const m = new THREE.Mesh(g, material);
      m.position.set(x, 0, -y);
      m.rotation.y = turn;
      m.castShadow = true;
      this.boats.push(m);
      this.group.add(m);
    };
    // Small boats lie along the shores, a boat's length from the quay
    const { city } = this;
    let last: Pt = [0, 0];
    city.layer('water').forEach((shape) =>
      shape.forEach((ring) =>
        ring.forEach((a, i) => {
          const b = ring[(i + 1) % ring.length];
          const long = Math.hypot(b[0] - a[0], b[1] - a[1]);
          if (long < 16 || this.boats.length > 130) return;
          for (let d = 5; d < long - 4; d += 6.5) {
            const [ux, uy] = [(b[0] - a[0]) / long, (b[1] - a[1]) / long];
            const x = a[0] + ux * d;
            const y = a[1] + uy * d;
            const side = city.isWater(x - uy * 6, y + ux * 6) ? 1 : -1;
            const at: Pt = [x - uy * 6.5 * side, y + ux * 6.5 * side];
            const clear = [2, 6, 10].every((o) => city.isWater(x - uy * o * side, y + ux * o * side));
            const inTown = at[0] > 60 && at[1] > 60 && at[0] < city.width - 60 && at[1] < city.height - 60;
            if (!clear || !inTown || Math.hypot(at[0] - last[0], at[1] - last[1]) < 6 || Math.sin(at[0] * 0.021) + Math.cos(at[1] * 0.027) < 0.55) continue;
            last = at;
            put(small, at[0], at[1], Math.atan2(uy, ux) + (side > 0 ? 0 : Math.PI));
          }
        }),
      ),
    );
    for (const [x, y, turn] of [[1640, 1440, 0.2], [1700, 1250, 0.9], [1900, 900, 2.6]]) if (city.isWater(x, y)) put(big, x, y, turn);
  }

  private at(way: Way, d: number): { x: number; y: number; heading: number } {
    let lo = 0;
    let hi = way.far.length - 1;
    while (hi - lo > 1) {
      const m = (lo + hi) >> 1;
      if (way.far[m] <= d) lo = m;
      else hi = m;
    }
    const [a, b] = [way.points[lo], way.points[hi]];
    const t = Math.min(1, Math.max(0, (d - way.far[lo]) / (way.far[hi] - way.far[lo] || 1)));
    return { x: a[0] + (b[0] - a[0]) * t, y: a[1] + (b[1] - a[1]) * t, heading: Math.atan2(b[0] - a[0], b[1] - a[1]) };
  }

  move(seconds: number, dt: number, me: { x: number; y: number }) {
    const { city } = this;
    let n = 0;
    for (const way of this.ways) {
      const count = Math.floor(way.long / TRAM_EVERY);
      for (let k = 0; k < count; k++) {
        const front = ((Date.now() / 1000) * TRAM_SPEED + (k * way.long) / count) % way.long;
        for (let p = 0; p < PARTS; p++, n++) {
          const mesh = this.tramMeshes[n];
          const d = front - p * (PART + 0.35);
          mesh.visible = d > PART && d < way.long - PART;
          const a = this.at(way, Math.max(0, d - PART * 0.32));
          const b = this.at(way, Math.max(0, d + PART * 0.32));
          const x = (a.x + b.x) / 2;
          const y = (a.y + b.y) / 2;
          const heading = Math.atan2(b.x - a.x, b.y - a.y);
          Object.assign(this.trams[n], { x: mesh.visible ? x : -999, y, heading });
          mesh.position.set(x, (city.ground(a.x, a.y) + city.ground(b.x, b.y)) / 2, -y);
          mesh.rotation.set(Math.atan2(city.ground(b.x, b.y) - city.ground(a.x, a.y), PART * 0.64), -heading + (p === PARTS - 1 ? Math.PI : 0), 0, 'YXZ');
          if (p === PARTS - 1) mesh.rotation.x *= -1;
        }
      }
    }

    this.movePeople(seconds, dt, me);
    this.wings.forEach(({ bird, left, right, phase }, i) => {
      const a = seconds * (0.16 + (i % 4) * 0.03) + phase * 2;
      const r = 14 + (i % 5) * 9;
      const x = me.x + Math.cos(a) * r + Math.sin(i) * 22;
      const y = me.y + Math.sin(a) * r + 26 + Math.cos(i * 3) * 18;
      bird.position.set(x, city.ground(x, y) + 13 + (i % 6) * 3.5 + Math.sin(seconds * 0.6 + phase) * 1.4, -y);
      bird.rotation.set(0, a, 0.35, 'YXZ');
      // They flap for a while and then sail
      const flap = Math.max(0, Math.sin(seconds * 0.5 + phase)) * Math.sin(seconds * 11 + phase) * 0.6 + 0.12;
      left.rotation.z = -flap;
      right.rotation.z = flap;
    });
    this.boats.forEach((b, i) => {
      b.position.y = Math.sin(seconds * 0.9 + i * 1.3) * 0.07;
      b.rotation.z = Math.sin(seconds * 0.7 + i) * 0.03;
    });
  }

  private movePeople(seconds: number, dt: number, me: { x: number; y: number }) {
    const { folk } = this;
    if (Math.floor(seconds * 2) !== this.sorted) {
      this.sorted = Math.floor(seconds * 2);
      folk.near = folk.spots
        .map((s, i) => ({ i, d: (s.x - me.x) ** 2 + (s.y - me.y) ** 2 }))
        .sort((a, b) => a.d - b.d)
        .slice(0, FOLK)
        .map((s) => s.i);
    }
    folk.near.forEach((i, k) => {
      const s = folk.spots[i];
      const dx = s.x + s.ax - me.x;
      const dy = s.y + s.ay - me.y;
      const d = Math.hypot(dx, dy) || 1;
      // They step aside for a bicycle and stroll back afterwards
      if (d < 2.6) {
        const nx = s.ax + (dx / d) * dt * 7;
        const ny = s.ay + (dy / d) * dt * 7;
        if (this.city.taken(s.x + nx, s.y + ny) < 0.3) [s.ax, s.ay] = [nx, ny];
        s.away = 1;
      } else if (d > 9) {
        s.ax *= Math.exp(-dt * 0.5);
        s.ay *= Math.exp(-dt * 0.5);
      }
      s.away *= Math.exp(-dt * 4);
      const walk = Math.sin(seconds * 0.35 + i) * 2.2;
      const x = s.x + s.ax + Math.sin(s.turn) * walk;
      const y = s.y + s.ay + Math.cos(s.turn) * walk;
      const going = Math.cos(seconds * 0.35 + i);
      holder.position.set(x, this.city.ground(x, y) + s.away * 0.25 + Math.abs(Math.sin(seconds * 6 + i)) * 0.04 * Math.abs(going), -y);
      holder.rotation.set(0, -s.turn + (going < 0 ? Math.PI : 0), Math.sin(seconds * 6 + i) * 0.05 * Math.abs(going));
      holder.scale.setScalar(this.city.taken(x, y) > 0.3 ? 0 : 0.94 + (i % 5) * 0.04);
      holder.updateMatrix();
      folk.coats.setMatrixAt(k, holder.matrix);
      folk.bodies.setMatrixAt(k, holder.matrix);
      folk.coats.setColorAt(k, tint.set(COATS[i % COATS.length]));
    });
    folk.coats.instanceMatrix.needsUpdate = folk.bodies.instanceMatrix.needsUpdate = true;
    if (folk.coats.instanceColor) folk.coats.instanceColor.needsUpdate = true;
  }
}

const holder = new THREE.Object3D();
const tint = new THREE.Color();

/** One of a tram's three parts, green below and cream above. The ends have a cab. */
function tramPart(isEnd: boolean): Kit {
  const green = '#1f6b4a';
  const cream = '#f3e3b8';
  const k = new Kit();
  k.box('#33363b', 2, 0.4, PART - 1.6, 0, 0.12, 0).box(green, 2.4, 1.25, PART, 0, 0.35, 0).box(cream, 2.4, 0.5, PART, 0, 2.62, 0).box('#33454f', 2.34, 1.05, PART - 0.1, 0, 1.58, 0);
  for (let i = 0; i <= 5; i++) k.box(cream, 2.42, 1.05, 0.14, 0, 1.58, -PART / 2 + 0.1 + ((PART - 0.2) * i) / 5);
  k.box('#8b9196', 1.7, 0.35, PART * 0.6, 0, 3.12, 0);
  if (isEnd) {
    k.box(green, 2.2, 1.1, 0.5, 0, 0.4, -PART / 2 - 0.2).box('#25343d', 2.1, 1.35, 0.4, 0, 1.5, -PART / 2 - 0.12).box(cream, 2.2, 0.35, 0.45, 0, 2.75, -PART / 2 - 0.15);
    for (const x of [-0.75, 0.75]) k.add(new THREE.SphereGeometry(0.13, 8, 6), '#fff3cf', x, 0.95, -PART / 2 - 0.44);
    k.box('#ffb648', 1.3, 0.26, 0.1, 0, 2.8, -PART / 2 - 0.38);
  } else k.bar('#5b5f66', [0, 3.4, 0], [0, 4.3, 1], 0.05).bar('#5b5f66', [0, 4.3, 1], [0, 5.1, 0], 0.05).bar('#5b5f66', [-0.8, 5.1, 0], [0.8, 5.1, 0], 0.05);
  return k;
}
