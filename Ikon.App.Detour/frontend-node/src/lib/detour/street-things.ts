import * as THREE from 'three';
import type { City, Pt } from './city';
import { Kit } from './kit';
import { LEAVES } from './look';

const TILE = 260;

/** Things that stand in their hundreds, in groups by place, so that only the near groups are drawn. */
export class Scattered {
  readonly group = new THREE.Group();
  private readonly tiles: { mesh: THREE.InstancedMesh; x: number; y: number }[] = [];

  constructor(city: City, spots: Pt[], shape: THREE.BufferGeometry, material: THREE.Material, private readonly far: number, private readonly vary: (i: number, o: THREE.Object3D, c: THREE.Color) => void) {
    const byTile = new Map<string, number[]>();
    spots.forEach(([x, y], i) => {
      const key = `${Math.floor(x / TILE)},${Math.floor(y / TILE)}`;
      byTile.set(key, [...(byTile.get(key) ?? []), i]);
    });
    const o = new THREE.Object3D();
    const c = new THREE.Color();
    for (const [key, items] of byTile) {
      const mesh = new THREE.InstancedMesh(shape, material, items.length);
      items.forEach((i, k) => {
        const [x, y] = spots[i];
        o.position.set(x, city.ground(x, y), -y);
        o.rotation.set(0, 0, 0);
        o.scale.setScalar(1);
        c.set('#ffffff');
        this.vary(i, o, c);
        o.updateMatrix();
        mesh.setMatrixAt(k, o.matrix);
        mesh.setColorAt(k, c);
      });
      mesh.castShadow = true;
      mesh.computeBoundingSphere();
      const [tx, ty] = key.split(',').map(Number);
      this.tiles.push({ mesh, x: (tx + 0.5) * TILE, y: (ty + 0.5) * TILE });
      this.group.add(mesh);
    }
  }

  near(x: number, y: number) {
    for (const t of this.tiles) t.mesh.visible = Math.hypot(t.x - x, t.y - y) < this.far + TILE * 0.7;
  }
}

function treeShape() {
  const k = new Kit();
  k.post('#6d5443', 0.17, 0.11, 2.6, 0, 0, 0, 6);
  const leaf = (r: number, x: number, y: number, z: number, shade: string) => {
    const g = new THREE.IcosahedronGeometry(r, 1);
    const p = g.getAttribute('position');
    for (let i = 0; i < p.count; i++) {
      const s = 1 + 0.13 * Math.sin(p.getX(i) * 5 + y) * Math.cos(p.getZ(i) * 4 + x);
      p.setXYZ(i, p.getX(i) * s, p.getY(i) * s * 0.92, p.getZ(i) * s);
    }
    g.computeVertexNormals();
    k.add(g, shade, x, y, z);
  };
  leaf(1.75, 0, 4.4, 0, '#e8e8e8');
  leaf(1.3, 0.75, 3.5, 0.5, '#cfcfcf');
  leaf(1.25, -0.7, 3.7, -0.45, '#d8d8d8');
  leaf(1.05, 0.1, 5.7, 0.1, '#ffffff');
  return k.build();
}

export function trees(city: City, sway: { value: number }): Scattered {
  const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.95, flatShading: true });
  material.onBeforeCompile = (shader) => {
    shader.uniforms.sway = sway;
    shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nuniform float sway;').replace('#include <begin_vertex>', `#include <begin_vertex>
      float much = max(position.y - 2.0, 0.0) * 0.028; float own = instanceMatrix[3].x * 0.31 + instanceMatrix[3].z * 0.17;
      transformed.x += sin(sway * 1.3 + own) * much; transformed.z += cos(sway * 1.07 + own + position.y) * much;`);
  };
  return new Scattered(city, city.trees, treeShape(), material, 620, (i, o, c) => {
    const r = (Math.sin(i * 91.7) * 4371.3) % 1;
    o.scale.setScalar(1.15 + Math.abs(r) * 0.75);
    o.rotation.y = i * 2.4;
    c.set(LEAVES[i % LEAVES.length]).multiplyScalar(1.12 + r * 0.16);
  });
}

export function lamps(city: City, material: THREE.Material): Scattered[] {
  const pole = new Kit().post('#3e4a4d', 0.09, 0.055, 4.4, 0, 0, 0, 6).post('#3e4a4d', 0.16, 0.12, 0.5, 0, 0, 0, 6).post('#3e4a4d', 0.02, 0.26, 0.16, 0, 4.86, 0, 8).build();
  const globe = new Kit().add(new THREE.SphereGeometry(0.2, 8, 6), '#ffffff', 0, 4.65, 0).build();
  const same = () => {};
  const glow = new Scattered(city, city.lamps, globe, new THREE.MeshBasicMaterial({ color: new THREE.Color(3.2, 2.1, 1.05) }), 520, same);
  glow.group.traverse((m) => (m.castShadow = false));
  return [new Scattered(city, city.lamps, pole, material, 420, same), glow];
}

/** What is painted on the streets or laid into them: crossings, lines and the rails of the trams. */
export function markings(city: City): THREE.Group {
  const group = new THREE.Group();
  const pieces = (color: string, shine: number) => {
    const tiles = new Map<string, number[]>();
    const strip = (a: Pt, b: Pt, wide: number, over: number) => {
      const long = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
      const nx = (-(b[1] - a[1]) / long) * (wide / 2);
      const ny = ((b[0] - a[0]) / long) * (wide / 2);
      const key = `${Math.floor(a[0] / TILE)},${Math.floor(a[1] / TILE)}`;
      const out = tiles.get(key) ?? [];
      tiles.set(key, out);
      const put = (x: number, y: number) => out.push(x, city.ground(x, y) + over, -y);
      const corners: Pt[] = [[a[0] - nx, a[1] - ny], [b[0] - nx, b[1] - ny], [b[0] + nx, b[1] + ny], [a[0] + nx, a[1] + ny]];
      for (const k of [0, 1, 2, 0, 2, 3]) put(...corners[k]);
    };
    const finish = () => {
      const material = new THREE.MeshStandardMaterial({ color, roughness: shine ? 0.35 : 0.9, metalness: shine, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 });
      for (const data of tiles.values()) {
        const g = new THREE.BufferGeometry();
        g.setAttribute('position', new THREE.Float32BufferAttribute(data, 3));
        g.computeVertexNormals();
        const mesh = new THREE.Mesh(g, material);
        mesh.receiveShadow = true;
        group.add(mesh);
      }
    };
    return { strip, finish };
  };
  const between = (a: Pt, b: Pt, t: number): Pt => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];

  const paint = pieces('#e9e2d6', 0);
  for (const [a, b] of city.lines('crossings')) {
    const long = Math.hypot(b[0] - a[0], b[1] - a[1]);
    const n = Math.floor(long / 1.05);
    const [nx, ny] = [-(b[1] - a[1]) / long, (b[0] - a[0]) / long];
    for (let i = 0; i < n; i++) {
      const [x, y] = between(a, b, (i + 0.75) / (n + 0.5));
      if (city.isRoad(x, y)) paint.strip([x - nx * 1.4, y - ny * 1.4], [x + nx * 1.4, y + ny * 1.4], 0.5, 0.02);
    }
  }
  for (const line of city.lines('lines')) {
    for (let i = 1; i < line.length; i++) {
      const long = Math.hypot(line[i][0] - line[i - 1][0], line[i][1] - line[i - 1][1]);
      for (let d = 1; d + 2.5 < long; d += 7) paint.strip(between(line[i - 1], line[i], d / long), between(line[i - 1], line[i], (d + 2.5) / long), 0.13, 0.02);
    }
  }
  paint.finish();

  const rails = pieces('#8f8683', 0.3);
  for (const line of city.lines('tracks')) {
    for (let i = 1; i < line.length; i++) {
      const [a, b] = [line[i - 1], line[i]];
      const long = Math.hypot(b[0] - a[0], b[1] - a[1]);
      const parts = Math.max(1, Math.ceil(long / 5));
      const [nx, ny] = [(-(b[1] - a[1]) / long) * 0.5, ((b[0] - a[0]) / long) * 0.5];
      for (let k = 0; k < parts; k++) {
        const p = between(a, b, k / parts);
        const q = between(a, b, (k + 1) / parts);
        for (const s of [-1, 1]) rails.strip([p[0] + nx * s, p[1] + ny * s], [q[0] + nx * s, q[1] + ny * s], 0.08, 0.025);
      }
    }
  }
  rails.finish();
  return group;
}

/** Tents and tables of the market by the harbour. */
export function market(city: City, material: THREE.Material): THREE.Group {
  const group = new THREE.Group();
  const tents = ['#f08a2c', '#f08a2c', '#f5a44a', '#fbf3e4', '#d9502e'];
  const goods = ['#d8432f', '#f1b42f', '#7f9f3f', '#f4f0e6', '#7a4a8c'];
  const k = new Kit();
  for (let row = 0; row < 3; row++) {
    for (let i = 0; i < 9; i++) {
      const x = 1486 + i * 8.6;
      const y = 1513 + row * 9.5;
      if (city.taken(x, y) > 0.05 || (row === 1 && i % 4 === 2)) continue;
      const h = city.ground(x, y);
      const c = tents[(i * 2 + row) % tents.length];
      for (const [a, b] of [[-2, -2], [2, -2], [-2, 2], [2, 2]]) k.post('#d9d5cc', 0.05, 0.05, 2.5, x + a, h, -y + b, 5);
      k.hip(c, 4.7, 1.3, 4.7, x, h + 2.75, -y, 0.02).box(c, 4.7, 0.34, 4.7, x, h + 2.42, -y);
      k.box('#a37c57', 3.4, 0.85, 1, x, h, -y + 1.3);
      for (let g = 0; g < 4; g++) k.box(goods[(g + i + row) % goods.length], 0.68, 0.24, 0.75, x - 1.2 + g * 0.8, h + 0.85, -y + 1.3);
    }
  }
  const mesh = new THREE.Mesh(k.build(), material);
  mesh.castShadow = mesh.receiveShadow = true;
  group.add(mesh);
  return group;
}
