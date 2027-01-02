import * as THREE from 'three';
import type { City } from './city';
import { Kit } from './kit';

// The places everybody knows, built by hand from simple shapes. Each model stands around its middle,
// with its front to the south (+z), and x along the long side of the building.

const WHITE = '#f8f3ea';
const CREAM = '#efe4d0';
const COPPER = '#5f9f8d';
const GOLD = '#e9b23c';
const BRICK = '#a4523c';
const GRANITE = '#b59a88';
const DARK = '#3b4a57';
const GLASS = '#8fb2bd';

function columns(k: Kit, paint: string, n: number, wide: number, h: number, r: number, y: number, z: number) {
  for (let i = 0; i < n; i++) {
    const x = -wide / 2 + (wide * i) / (n - 1);
    k.post(paint, r, r * 0.86, h, x, y, z, 10).box(paint, r * 2.5, 0.35, r * 2.5, x, y + h, z);
  }
}

function dome(k: Kit, paint: string, r: number, x: number, y: number, z: number, tall = 1) {
  k.lathe(paint, Array.from({ length: 9 }, (_, i): [number, number] => [Math.cos((i / 8) * Math.PI * 0.5) * r, Math.sin((i / 8) * Math.PI * 0.5) * r * tall]), x, y, z, 20);
}

function windows(k: Kit, n: number, wide: number, y: number, z: number, w: number, h: number) {
  for (let i = 0; i < n; i++) k.box(DARK, w, h, 0.3, -wide / 2 + (wide * i) / Math.max(1, n - 1), y, z);
}

function cathedral(k: Kit) {
  // The steps begin at the square and end at the church's own hill
  k.box('#cfc3b3', 64, 8, 54, 0, -6.8, -4);
  for (let i = 0; i < 10; i++) k.box(i % 2 ? '#cfc3b3' : '#dccfbd', 58, 8, 1.3, 0, -7 - i * 0.62, 23.4 + i * 1.2);
  k.box(WHITE, 26, 14, 48, 0, 1, 0).box(WHITE, 48, 14, 26, 0, 1, 0);
  for (const turn of [0, 1, 2, 3]) {
    const side = new Kit();
    columns(side, WHITE, 6, 19, 11, 1.05, 1.2, 28);
    side.box(CREAM, 24, 1.2, 9, 0, 0, 25.6).box(WHITE, 24, 1.7, 7, 0, 12.6, 26);
    side.gable(WHITE, 7.2, 4.2, 25, 0, 14.3, 26, Math.PI / 2).gable('#6f8f88', 6.6, 4.4, 25.6, 0, 14.4, 22, Math.PI / 2);
    windows(side, 5, 15, 3.4, 24.1, 1.5, 6);
    k.model(side, 0, 0, 0, (turn * Math.PI) / 2);
  }
  k.hip('#6f8f88', 27, 3, 27, 0, 15, 0, 0.7);
  k.box(WHITE, 19, 5, 19, 0, 16, 0).post(WHITE, 7.4, 7.4, 11, 0, 20, 0, 24);
  for (let i = 0; i < 12; i++) {
    const a = (i / 12) * Math.PI * 2;
    k.post(WHITE, 0.6, 0.55, 8, Math.cos(a) * 7.9, 21.4, Math.sin(a) * 7.9, 8).box(DARK, 1.5, 5.6, 0.4, Math.cos(a + 0.26) * 7.3, 22.6, Math.sin(a + 0.26) * 7.3, -a - 0.26 + Math.PI / 2);
  }
  k.post(WHITE, 8.7, 8.7, 1.3, 0, 29.6, 0, 24);
  dome(k, COPPER, 7.9, 0, 30.8, 0, 1.18);
  k.post(WHITE, 1.5, 1.4, 3.4, 0, 39.6, 0, 10);
  dome(k, COPPER, 1.7, 0, 43, 0, 1.1);
  k.post(GOLD, 0.2, 0.14, 4.4, 0, 44.6, 0, 6).box(GOLD, 1.9, 0.3, 0.3, 0, 47.2, 0);
  for (const [x, z] of [[-13, -13], [13, -13], [-13, 13], [13, 13]]) {
    k.box(WHITE, 6.4, 9, 6.4, x, 13, z).post(WHITE, 2.7, 2.7, 4.4, x, 22, z, 12);
    dome(k, COPPER, 3, x, 26.3, z, 1.15);
    k.post(GOLD, 0.14, 0.1, 2.6, x, 29.6, z, 6);
  }
}

/** The great stairs in front of the cathedral lie on the slope that is really there. */
function steps(k: Kit, city: City, church: { x: number; y: number }) {
  for (let d = 34; d < 62; d += 0.85) {
    const y = church.y - d;
    if (city.isRoad(church.x, y - 3)) break;
    for (let x = church.x - 26; x < church.x + 30; x += 4) {
      const high = Math.max(city.ground(x - 2, y), city.ground(x + 2, y));
      k.box(Math.round(d / 0.85) % 2 ? '#e3d6c4' : '#c9bba8', 4, 1.2, 0.86, x, high - 1.12, -y);
    }
  }
}

function uspenski(k: Kit) {
  const roof = '#5b9383';
  k.box('#8f7f74', 44, 4, 31, 0, -3.6, 0);
  k.box(BRICK, 27, 16, 21, 0, 0, 0).hip(roof, 28.4, 4.5, 22.4, 0, 16, 0, 0.55);
  k.box(BRICK, 11, 21, 11, -17, 0, 0).hip(roof, 11.6, 3, 11.6, -17, 21, 0, 0.6);
  for (const z of [-11, 11]) k.gable(BRICK, 1.4, 5, 10, 0, 15.6, z * 0.96, Math.PI / 2);
  windows(k, 5, 20, 5, 10.6, 1.4, 6.5);
  windows(k, 5, 20, 5, -10.6, 1.4, 6.5);
  k.add(new THREE.CylinderGeometry(6, 6, 13, 16, 1, false, 0, Math.PI), BRICK, 13.4, 6.5, 0).add(new THREE.ConeGeometry(6.5, 4, 16), roof, 13.4, 15, 0);
  const onion = (x: number, y: number, z: number, r: number, neck: number) => {
    k.post(BRICK, r * 1.02, r * 1.02, neck, x, y, z, 12).post(CREAM, r * 1.16, r * 1.16, 0.5, x, y + neck, z, 12);
    k.lathe(roof, [[r * 1.15, 0], [r * 0.7, r * 1.3], [r * 0.3, r * 1.9]], x, y + neck + 0.5, z, 12);
    k.lathe(GOLD, [[r * 0.26, 0], [r * 0.5, r * 0.3], [r * 0.58, r * 0.62], [r * 0.42, r * 1], [r * 0.12, r * 1.4], [0.05, r * 1.9]], x, y + neck + 0.4 + r * 1.85, z, 14);
    k.post(GOLD, 0.12, 0.08, r * 1.1, x, y + neck + r * 3.9, z, 5);
  };
  onion(0, 19, 0, 4.4, 7);
  for (const [x, z] of [[-9, -7], [9, -7], [-9, 7], [9, 7]]) onion(x, 17, z, 1.9, 4.4);
  onion(-17, 23.4, 0, 2.5, 5.4);
}

function clockTower(k: Kit) {
  k.box(GRANITE, 9.4, 30, 9.4, 0, 0, 0).box(GRANITE, 8, 9, 8, 0, 30, 0);
  for (const turn of [0, 1, 2, 3]) {
    const face = new Kit();
    face.add(new THREE.CylinderGeometry(2.6, 2.6, 0.4, 24), '#fbf3df', 0, 34.4, 4.2, [Math.PI / 2, 0, 0]);
    face.box('#2f3136', 0.32, 2, 0.2, 0, 34.4, 4.5).box('#2f3136', 1.5, 0.32, 0.2, 0.7, 34.3, 4.5);
    for (const x of [-2.4, 0, 2.4]) face.box(DARK, 1, 17, 0.3, x, 9, 4.7);
    k.model(face, 0, 0, 0, (turn * Math.PI) / 2);
  }
  k.post(COPPER, 5.2, 4.2, 3, 0, 39, 0, 8).post(COPPER, 3.4, 3.2, 4, 0, 42, 0, 8);
  dome(k, COPPER, 3.6, 0, 46, 0, 0.9);
  k.post(COPPER, 0.3, 0.1, 5, 0, 49, 0, 6);
}

/** The station's front: a round arch with two giants on each side of it, who hold lamps. */
function arch(k: Kit) {
  k.box(GRANITE, 28, 21, 7, 0, 0, 0).box('#a88d7c', 30, 1.2, 8, 0, 21, 0);
  k.add(new THREE.CylinderGeometry(9.2, 9.2, 1, 28, 1, false, -Math.PI / 2, Math.PI), DARK, 0, 6.6, 3.4, [Math.PI / 2, 0, 0]).box(DARK, 18.4, 6.8, 1, 0, 0, 3.4);
  for (const x of [-6, -2, 2, 6]) k.box('#cfa96d', 0.35, 14, 0.4, x, 0.4, 3.9);
  k.box('#cfa96d', 18, 0.4, 0.5, 0, 6.6, 3.9);
  for (const x of [-13.4, -10.8, 10.8, 13.4]) {
    k.box('#a4887a', 2.1, 6, 2.4, x, 0, 4.8).box('#ab8f80', 1.7, 4.2, 1.6, x, 6, 4.9);
    k.add(new THREE.SphereGeometry(0.72, 10, 8), '#ab8f80', x, 10.9, 5).bar('#ab8f80', [x - 0.8, 9.4, 5], [x, 8, 6.3], 0.3).bar('#ab8f80', [x + 0.8, 9.4, 5], [x, 8, 6.3], 0.3);
  }
}

function pointed(k: Kit, x: number, z: number, h: number, w: number, tip: number) {
  k.box('#b5644a', w, h, w, x, 0, z);
  for (const s of [-1, 1]) k.box(DARK, 0.9, 7, 0.3, x + s * w * 0.2, h - 10, z + w / 2).box(DARK, 0.9, 7, 0.3, x + s * w * 0.2, h - 10, z - w / 2);
  for (const [a, b] of [[-1, -1], [1, -1], [-1, 1], [1, 1]]) k.add(new THREE.ConeGeometry(0.8, 5, 6), COPPER, x + (a * w) / 2.2, h + 2.5, z + (b * w) / 2.2);
  k.add(new THREE.ConeGeometry(w * 0.56, tip, 8), COPPER, x, h + tip / 2, z);
}

function stjohns(k: Kit) {
  k.box('#b5644a', 40, 19, 20, 4, 0, 0).gable('#55585f', 41, 10, 21, 4, 19, 0);
  k.box('#b5644a', 13, 19, 30, 14, 0, 0).gable('#55585f', 31, 8, 13, 14, 19, 0, Math.PI / 2);
  windows(k, 5, 26, 4, 10.1, 1.8, 11);
  windows(k, 5, 26, 4, -10.1, 1.8, 11);
  pointed(k, -18, -8.4, 40, 7.6, 30);
  pointed(k, -18, 8.4, 40, 7.6, 30);
  k.box('#b5644a', 6, 25, 12, -18, 0, 0).gable('#55585f', 6, 5, 12, -18, 25, 0);
  k.add(new THREE.CylinderGeometry(3, 3, 0.5, 20), GLASS, -21.2, 18, 0, [0, 0, Math.PI / 2]);
}

function parliament(k: Kit, long: number) {
  // The hill falls away in front, so the steps go on into the ground
  k.box('#a99387', long * 0.78, 12.2, 10, 0, -8, 6);
  for (let i = 0; i < 15; i++) k.box('#b7a396', long * 0.62 + i * 1.2, 14, 1.6, 0, -10.4 - i * 0.6, 11 + i * 1.3);
  columns(k, '#c29d8d', 14, long * 0.66, 19, 1.05, 4.4, 3.4);
  k.box('#b98f80', long * 0.8, 4.6, 8, 0, 23.6, 1.6);
}

function wheel(k: Kit) {
  const r = 18;
  k.add(new THREE.TorusGeometry(r, 0.26, 8, 60), '#ffffff', 0, 0, 1).add(new THREE.TorusGeometry(r, 0.26, 8, 60), '#ffffff', 0, 0, -1);
  k.add(new THREE.CylinderGeometry(1, 1, 3.6, 14), '#ffffff', 0, 0, 0, [Math.PI / 2, 0, 0]);
  for (let i = 0; i < 30; i++) {
    const a = (i / 30) * Math.PI * 2;
    k.bar('#f3f3f3', [0, 0, i % 2 ? 1.4 : -1.4], [Math.cos(a) * r, Math.sin(a) * r, i % 2 ? 1 : -1], 0.07, 4);
    k.bar('#ffffff', [Math.cos(a) * r, Math.sin(a) * r, -1], [Math.cos(a) * r, Math.sin(a) * r, 1], 0.09, 4);
  }
}

function wheelLegs(k: Kit) {
  for (const z of [-3.4, 3.4]) for (const x of [-9, 9]) k.bar('#ffffff', [x, 0, z * 1.5], [0, 20.5, z * 0.5], 0.42, 8);
  k.box('#d8dde0', 26, 1, 13, 0, 0, 0).box('#5b7f97', 7, 3, 3, -11, 1, 5);
}

const CABIN = () => new Kit().box('#ffffff', 1.9, 0.5, 1.7, 0, -2.2, 0).box('#7fb1c9', 1.8, 1.2, 1.6, 0, -1.7, 0).box('#ffffff', 1.9, 0.35, 1.7, 0, -0.5, 0).build();

function chapel(k: Kit) {
  const planks: [number, number][] = [[7.2, 0], [8.1, 2], [8.8, 4.5], [9.2, 7], [9.4, 9.6], [9.3, 11.4], [8.7, 11.5], [8.4, 10.6]];
  k.lathe('#c98d50', planks, 0, 0, 0, 40).post('#8a6a4a', 8.4, 8.4, 0.4, 0, 10.2, 0, 30);
  for (let i = 1; i < 6; i++) k.add(new THREE.TorusGeometry([7.75, 8.35, 8.85, 9.18, 9.4][i - 1], 0.05, 4, 40), '#8f5f34', 0, i * 1.85, 0, [Math.PI / 2, 0, 0]);
  k.box('#6d6a68', 6, 3.6, 5, 0, 0, 9.4);
}

function oodi(k: Kit) {
  const n = 44;
  const long = 150;
  // The wooden front rises to both ends and dips over the way in, and the white roof does the same
  const lift = (t: number) => 8.6 + Math.cos(t * Math.PI * 2) * 3.6 + Math.sin(t * Math.PI * 3) * 1.1;
  for (let i = 0; i < n; i++) {
    const t = (i + 0.5) / n;
    const x = -long / 2 + t * long;
    const w = long / n + 0.05;
    const h = lift(t);
    const bend = Math.sin(t * Math.PI) * 6;
    k.box('#c5894d', w, h, 28, x, 0.2, -1 + bend * 0.4).box(GLASS, w, 7, 27, x, h, -1 + bend * 0.2);
    k.box('#fbf8f2', w, 1.3, 34, x, h + 7 + Math.sin(t * Math.PI * 4) * 0.8, bend * 0.4);
    if (i % 2) k.box('#a86f39', 0.25, h, 0.3, x, 0.2, 13.1 + bend * 0.4);
  }
  windows(k, 12, 60, 0.4, 16, 4.2, 3.8);
}

function markethall(k: Kit, long: number, deep: number) {
  const stripes = ['#b2553c', '#e9c47f'];
  for (let i = 0; i < 9; i++) k.box(stripes[i % 2], long - 6, 0.75, deep - 4, 0, i * 0.75, 0);
  k.gable('#5c6067', long - 5, 4.6, deep - 2.6, 0, 6.7, 0).box('#e9c47f', long * 0.72, 1.7, 5, 0, 9.4, 0).gable('#5c6067', long * 0.73, 1.8, 6, 0, 11.1, 0);
  for (const x of [-1, 0, 1]) {
    k.box('#b2553c', 9, 8.6, deep, x * (long / 2 - 6), 0, 0).gable('#5c6067', deep + 0.6, 4.4, 9.8, x * (long / 2 - 6), 8.6, 0, Math.PI / 2);
    for (const s of [-1, 1]) k.box(DARK, 3, 4.4, 0.3, x * (long / 2 - 6), 0.2, (s * deep) / 2);
  }
  windows(k, 14, long - 16, 2, (deep - 4) / 2, 1.7, 3);
  windows(k, 14, long - 16, 2, -(deep - 4) / 2, 1.7, 3);
}

function museum(k: Kit) {
  const stone = '#b7a894';
  const roof = '#a3513d';
  k.box(stone, 62, 12, 17, 0, 0, 10).gable(roof, 63, 9, 19, 0, 12, 10).box(stone, 17, 12, 44, 20, 0, -6).gable(roof, 46, 9, 19, 20, 12, -6, Math.PI / 2);
  k.box(stone, 11, 34, 11, -8, 0, 17).hip(COPPER, 12.4, 6, 12.4, -8, 34, 17, 0.5).post(COPPER, 2.6, 2.2, 4, -8, 40, 17, 8).add(new THREE.ConeGeometry(2.6, 13, 8), COPPER, -8, 50.5, 17);
  windows(k, 9, 52, 3, 18.7, 1.8, 5);
  k.post(stone, 6, 6, 15, -29, 0, 16, 14).add(new THREE.ConeGeometry(6.8, 9, 14), roof, -29, 19.5, 16);
}

function finlandia(k: Kit, long: number) {
  k.box('#f6f1e8', long - 10, 9, 44, 0, 0, 0).box(DARK, long - 14, 2, 44.6, 0, 4.4, 0).box('#f6f1e8', 60, 8, 36, 34, 9, 0);
  k.add(new THREE.BoxGeometry(34, 3, 30), '#f6f1e8', 40, 22, 0, [0, 0, 0.3]).box('#f6f1e8', 26, 12, 28, 44, 12, 0);
}

function ursa(k: Kit) {
  k.post('#e9dcc4', 3, 2.9, 5, 0, -0.6, 0, 16).box(DARK, 1.2, 2.2, 0.4, 0, 0, 2.8);
  dome(k, COPPER, 3.1, 0, 4.4, 0, 0.95);
}

/** A simple standing person of bronze or stone, with the arms held as given: from the shoulder, sideways, up and forwards. */
function figure(k: Kit, paint: string, x: number, y: number, z: number, size: number, arms: [number, number, number][], turn = 0) {
  const f = new Kit();
  f.post(paint, 0.17, 0.12, 0.9, -0.12, 0, 0, 7).post(paint, 0.17, 0.12, 0.9, 0.12, 0, 0.05, 7);
  f.lathe(paint, [[0.24, 0.8], [0.27, 0.95], [0.19, 1.2], [0.27, 1.5], [0.1, 1.62]], 0, 0, 0, 9).add(new THREE.SphereGeometry(0.15, 9, 7), paint, 0, 1.8, 0);
  arms.forEach(([side, up, ahead], i) => {
    const s = i ? 1 : -1;
    f.bar(paint, [s * 0.24, 1.48, 0], [s * (0.24 + side), 1.48 + up, ahead], 0.065);
  });
  const g = f.build().scale(size, size, size).rotateY(turn).translate(x, y, z);
  k.ready(g);
}

const BRONZE = '#5d7f6d';

function amanda(k: Kit) {
  // Wide and deep enough to stand over the real basin, which the map cuts out of the ground
  k.post(GRANITE, 6, 6, 3.6, 0, -3, 0, 32).post('#4e9ab0', 5.5, 5.5, 0.1, 0, 0.56, 0, 32).post(GRANITE, 1.7, 1.5, 1.2, 0, 0.4, 0, 16).post(GRANITE, 0.8, 0.6, 1.6, 0, 1.5, 0, 10);
  figure(k, BRONZE, 0, 3.1, 0, 1.25, [[0.3, -0.35, 0.1], [0.25, 0.3, 0.1]], 0.5);
  for (let i = 0; i < 4; i++) {
    const a = (i / 4) * Math.PI * 2 + 0.78;
    const [x, z] = [Math.cos(a) * 2.5, Math.sin(a) * 2.5];
    k.add(new THREE.ConeGeometry(0.42, 1.5, 9), BRONZE, x, 1.1, z).add(new THREE.SphereGeometry(0.27, 9, 7), BRONZE, x * 1.04, 1.85, z * 1.04).bar('#bfe3ee', [x * 1.1, 1.9, z * 1.1], [x * 0.45, 2.2, z * 0.45], 0.05);
  }
}

function smiths(k: Kit) {
  k.post(GRANITE, 3, 2.8, 1.5, 0, -0.3, 0, 8).box(BRONZE, 0.9, 0.8, 0.5, 0, 1.2, 0);
  for (let i = 0; i < 3; i++) {
    const a = (i / 3) * Math.PI * 2;
    const [x, z] = [Math.sin(a) * 1.7, Math.cos(a) * 1.7];
    figure(k, BRONZE, x, 1.2, z, 1.4, [[0.05, i === 1 ? -0.2 : 0.75, 0.3], [-0.1, i === 1 ? -0.2 : 0.75, 0.3]], a + Math.PI);
    if (i !== 1) k.bar(BRONZE, [x * 0.8, 4.2, z * 0.8], [x * 1.4, 4.7, z * 1.4], 0.07).box(BRONZE, 0.5, 0.35, 0.35, x * 1.4, 4.6, z * 1.4);
  }
}

/** A four-legged animal on a stone. Its long side is x. */
function animal(k: Kit, long: number, high: number, antlers: boolean) {
  k.box(GRANITE, long + 1.4, 1.4, 1.8, 0, -0.3, 0);
  for (const [x, z] of [[-0.4, -0.25], [-0.4, 0.25], [0.35, -0.25], [0.35, 0.25]]) k.post(BRONZE, 0.13, 0.17, high * 0.55, x * long, 1.1, z, 7);
  k.add(new THREE.CapsuleGeometry(high * 0.21, long * 0.66, 5, 10), BRONZE, 0, 1.1 + high * 0.68, 0, [0, 0, Math.PI / 2 - 0.08]);
  k.bar(BRONZE, [long * 0.42, 1.1 + high * 0.72, 0], [long * 0.62, 1.1 + high * (antlers ? 1.02 : 0.6), 0], high * 0.11, 8).add(new THREE.CapsuleGeometry(high * 0.09, high * 0.2, 4, 8), BRONZE, long * 0.72, 1.1 + high * (antlers ? 1 : 0.52), 0, [0, 0, 1.2]);
  if (antlers) for (const s of [-1, 1]) for (const r of [0, 0.25, 0.5]) k.bar(BRONZE, [long * 0.6, 1.1 + high * 1.08, s * 0.1], [long * (0.62 - r * 0.4), 1.1 + high * (1.3 + r * 0.25), s * (0.75 - r * 0.4)], 0.045, 5);
}

function peace(k: Kit) {
  k.post(GRANITE, 1.6, 1.5, 0.8, 0, -0.2, 0, 14).post(GRANITE, 0.75, 0.6, 5.5, 0, 0.6, 0, 12);
  figure(k, BRONZE, 0, 6.1, 0, 1.5, [[0.5, 0.35, 0.1], [0.5, 0.35, 0.1]]);
}

/** Statues have no house of their own: they stand at the place with this name, and nobody rides through them. */
const STATUES: Record<string, { model: (k: Kit) => void; round: number }> = {
  'Havis Amanda': { model: amanda, round: 6 },
  'The Three Smiths': { model: smiths, round: 3 },
  'The Elk': { model: (k) => animal(k, 2.6, 2.2, true), round: 2 },
  'The Fishing Bear': { model: (k) => animal(k, 2.4, 1.5, false), round: 2 },
  'Statue of Peace': { model: peace, round: 1.6 },
};

const MODELS: Record<string, (k: Kit, long: number, deep: number) => void> = { cathedral, uspenski, stjohns, parliament, chapel, oodi, markethall, museum, finlandia, ursa, wheel: wheelLegs };

/** Which way each front looks, radians added to the building's own turn, and how far the model moves towards it. */
const FACING: Record<string, { turn: number; move?: number }> = {
  uspenski: { turn: Math.PI / 2 },
  parliament: { turn: Math.PI, move: 26 },
  museum: { turn: Math.PI },
};

export class Landmarks {
  readonly group = new THREE.Group();
  private wheel: THREE.Group | null = null;
  private readonly cabins: THREE.Mesh[] = [];

  constructor(city: City, material: THREE.Material) {
    const put = (geometry: THREE.BufferGeometry, x: number, y: number, turn: number) => {
      const mesh = new THREE.Mesh(geometry, material);
      mesh.position.set(x, city.ground(x, y), -y);
      mesh.rotation.y = turn;
      mesh.castShadow = mesh.receiveShadow = true;
      this.group.add(mesh);
      return mesh;
    };

    this.statues(city, put);
    const church = city.file.landmarks.find((l) => l.model === 'cathedral');
    if (church) put(this.of((k) => steps(k, city, church)), 0, 0, 0).position.y = 0;
    for (const l of city.file.landmarks) {
      const facing = FACING[l.model] ?? { turn: 0 };
      const turn = l.turn + facing.turn;
      if (l.model === 'station') {
        // The real tower stands at the east end, and the arch looks at the square in the south
        put(this.of(clockTower), 893, 1911, 0.05);
        put(this.of(arch), 835, 1889, 0.05);
        continue;
      }
      const move = facing.move ?? 0;
      const mesh = put(this.of((k) => MODELS[l.model]?.(k, l.long, l.deep)), l.x + Math.sin(turn) * move, l.y - Math.cos(turn) * move, turn);
      if (l.model === 'wheel') this.turnWheel(mesh, material);
    }
  }

  private statues(city: City, put: (geometry: THREE.BufferGeometry, x: number, y: number, turn: number) => void) {
    for (const { name, x, y } of city.file.signs) {
      const statue = STATUES[name];
      if (!statue) continue;
      put(this.of(statue.model), x, y, 0);
      city.block(x, y, statue.round);
    }
  }

  private of(model: (k: Kit) => void) {
    const k = new Kit();
    model(k);
    return k.build();
  }

  private turnWheel(legs: THREE.Mesh, material: THREE.Material) {
    this.wheel = new THREE.Group();
    this.wheel.position.set(0, 20.5, 0);
    const rim = new THREE.Mesh(this.of(wheel), material);
    rim.castShadow = true;
    this.wheel.add(rim);
    const cabin = CABIN();
    for (let i = 0; i < 30; i++) {
      const a = (i / 30) * Math.PI * 2;
      const m = new THREE.Mesh(cabin, material);
      m.position.set(Math.cos(a) * 18, Math.sin(a) * 18, 0);
      m.castShadow = true;
      this.cabins.push(m);
      this.wheel.add(m);
    }
    legs.add(this.wheel);
  }

  move(seconds: number) {
    if (!this.wheel) return;
    this.wheel.rotation.z = (seconds * 0.06) % (Math.PI * 2);
    for (const c of this.cabins) c.rotation.z = -this.wheel.rotation.z;
  }
}
