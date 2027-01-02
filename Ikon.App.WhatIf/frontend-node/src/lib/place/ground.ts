import * as THREE from 'three';
import { GLOW, Kit, PAINT, painted } from './kit';
import { type Ground, PLATE, randomFrom, TAU } from './look';

/** Where people walk: a band across the plate, from edge to edge. */
export const WALK = { from: 0.2, to: 5.6, lane: 4.8, edge: 8.1 };

const R = PLATE.radius;

interface Paint {
  base: string;
  walk: string;
  side: string;
  soil: string;
}

const PAINTS: Record<Ground, Paint> = {
  Street: { base: '#CFC8BC', walk: '#E6DFD2', side: '#B8B0A3', soil: '#8D7B6B' },
  Beach: { base: '#F3DDA8', walk: '#D9B07C', side: '#E9CB8E', soil: '#C99C62' },
  Park: { base: '#9CC46A', walk: '#EAD9B4', side: '#86AF58', soil: '#8A6547' },
  Forest: { base: '#7FA45C', walk: '#CDB48A', side: '#6B8F4B', soil: '#6F5038' },
  Harbour: { base: '#C9BBA5', walk: '#D8C3A0', side: '#A9957C', soil: '#7C6A58' },
  Square: { base: '#D9CBB6', walk: '#E9DECB', side: '#BCAB92', soil: '#8D7B6B' },
  Island: { base: '#A9AE9E', walk: '#C9C4B2', side: '#8E9388', soil: '#71766F' },
  Mountain: { base: '#93B56F', walk: '#CFC3A6', side: '#7F9F5E', soil: '#77695C' },
  Water: { base: '#9CC46A', walk: '#EAD9B4', side: '#86AF58', soil: '#8A6547' },
};

const speckle = (c: CanvasRenderingContext2D, colors: string[], count: number, size: number, random: () => number) => {
  for (let i = 0; i < count; i++) {
    c.fillStyle = colors[Math.floor(random() * colors.length)];
    c.globalAlpha = 0.25 + random() * 0.4;
    c.beginPath();
    c.ellipse(random() * 1024, random() * 1024, size * (0.5 + random()), size * (0.3 + random() * 0.6), random() * 3, 0, TAU);
    c.fill();
  }
  c.globalAlpha = 1;
};

/** Paints the top of the plate, seen from above. A unit of the world is 51.2 pixels. */
function paintTop(c: CanvasRenderingContext2D, ground: Ground) {
  const p = PAINTS[ground];
  const random = randomFrom(ground.length * 31 + 7);
  const z = (v: number) => ((v + R) / (2 * R)) * 1024;
  const x = z;
  c.fillStyle = p.base;
  c.fillRect(0, 0, 1024, 1024);
  if (ground === 'Beach') speckle(c, ['#E3C688', '#FFF1CB', '#D9B878'], 2200, 4, random);
  else if (ground === 'Island') speckle(c, ['#90968A', '#C2C6B8', '#7F9A5C'], 1500, 9, random);
  else if (ground === 'Park' || ground === 'Forest' || ground === 'Mountain' || ground === 'Water') speckle(c, ['#7FAE52', '#B3D480', '#6C9A48', '#A8CB74'], 2600, 6, random);
  // The band where people walk
  const top = z(WALK.from);
  const deep = z(WALK.to) - top;
  c.fillStyle = p.walk;
  if (ground === 'Beach' || ground === 'Harbour') {
    c.fillRect(0, top, 1024, deep);
    for (let i = 0; i < 48; i++) {
      c.fillStyle = i % 3 === 0 ? 'rgba(120,80,40,.16)' : i % 3 === 1 ? 'rgba(255,240,210,.18)' : 'rgba(90,60,30,.06)';
      c.fillRect(i * 22, top, 20, deep);
      c.fillStyle = 'rgba(80,50,25,.35)';
      c.fillRect(i * 22 + 20, top, 2, deep);
    }
  } else if (ground === 'Street' || ground === 'Square') {
    c.fillRect(0, top, 1024, deep);
    c.strokeStyle = 'rgba(90,75,60,.2)';
    c.lineWidth = 2;
    for (let row = 0, y = top; y < top + deep; row++, y += 34) {
      for (let at = row % 2 ? -34 : 0; at < 1024; at += 68) c.strokeRect(at, y, 68, 34);
    }
    if (ground === 'Street') {
      // The street itself, in front of the pavement
      c.fillStyle = '#6E6C70';
      c.fillRect(0, z(WALK.to) + 8, 1024, 1024);
      c.fillStyle = '#F6F0E2';
      c.fillRect(0, z(WALK.to), 1024, 9);
      for (let at = 10; at < 1024; at += 92) c.fillRect(at, z(8.1), 50, 7);
    } else {
      for (let y = 0; y < top; y += 26) for (let at = 0; at < 1024; at += 26) {
        c.fillStyle = `rgba(120,95,70,${0.05 + random() * 0.13})`;
        c.beginPath();
        c.roundRect(at + (y % 52 ? 13 : 0), y, 23, 23, 7);
        c.fill();
      }
    }
  } else {
    // A trodden path has soft edges
    for (let i = 0; i < 420; i++) {
      c.globalAlpha = 0.5;
      c.beginPath();
      c.ellipse(random() * 1024, top + deep * (0.06 + random() * 0.88), 46, 22, 0, 0, TAU);
      c.fill();
    }
    c.globalAlpha = 1;
  }
  // A soft shade under where the building stands
  const shade = c.createRadialGradient(x(0), z(-3), 60, x(0), z(-3), 330);
  shade.addColorStop(0, 'rgba(60,40,30,.22)');
  shade.addColorStop(1, 'rgba(60,40,30,0)');
  c.fillStyle = shade;
  c.fillRect(0, 0, 1024, 1024);
}

function tree(kit: Kit, x: number, z: number, size: number, kind: 'round' | 'fir' | 'palm', random: () => number) {
  if (kind === 'fir') {
    kit.post(0.1 * size, 0.14 * size, 0.7 * size, '#6B4A33', x, 0, z, 8);
    for (let i = 0; i < 4; i++) kit.add(new THREE.ConeGeometry((0.95 - i * 0.2) * size, 0.95 * size, 9), ['#3F6F4A', '#4A7D50', '#558A57', '#62975E'][i], [x, (0.95 + i * 0.52) * size, z], { y: random() * 3 });
    return;
  }
  kit.post(0.1 * size, 0.16 * size, 1.3 * size, '#7A5439', x, 0, z, 8);
  const greens = ['#6FA04B', '#7FB256', '#94C465', '#5E9145'];
  for (let i = 0; i < 6; i++) {
    const a = (i / 6) * TAU + random();
    const far = i === 5 ? 0 : 0.42 * size;
    kit.ball((0.5 + random() * 0.18) * size, greens[i % 4], x + Math.cos(a) * far, (1.65 + (i === 5 ? 0.5 : random() * 0.35)) * size, z + Math.sin(a) * far, [1, 0.92, 1], 10);
  }
}

const rock = (kit: Kit, x: number, z: number, size: number, color: string, random: () => number) => kit.add(new THREE.DodecahedronGeometry(size, 1), color, [x, size * 0.25, z], { y: random() * 6, x: random() }, [1, 0.65, 0.85]);

/** Things that make the place a place. They stand where nobody walks. */
function props(kit: Kit, glow: Kit, ground: Ground, random: () => number) {
  const lamp = (x: number, z: number) => {
    kit.post(0.05, 0.08, 2.5, '#3F4642', x, 0, z, 10);
    kit.block(0.5, 0.07, 0.07, '#3F4642', x + 0.2, 2.48, z);
    glow.ball(0.17, '#ffffff', x + 0.42, 2.38, z);
  };
  const bench = (x: number, z: number, y = 0) => {
    const c = Math.cos(y);
    const s = Math.sin(y);
    kit.block(1.5, 0.09, 0.46, '#B9824F', x, 0.4, z, { y });
    kit.block(1.5, 0.38, 0.08, '#B9824F', x - s * 0.24, 0.56, z - c * 0.24, { y });
    for (const side of [-0.6, 0.6]) kit.block(0.09, 0.42, 0.42, '#4C4A46', x + c * side, 0, z - s * side, { y });
  };
  switch (ground) {
    case 'Beach':
      for (const [x, z, c] of [[-7, 7.1, '#2C6FB3'], [6.9, 7, '#F2B233'], [7.7, -3.6, '#D9577E']] as const) {
        kit.post(0.035, 0.035, 1.7, '#F8F4EA', x, 0, z, 8, { z: 0.12 });
        for (let i = 0; i < 8; i++) kit.add(new THREE.ConeGeometry(1.05, 0.42, 3, 1, false, (i / 8) * TAU, TAU / 8), i % 2 ? '#FFFFFF' : c, [x - 0.2, 1.75, z], { z: 0.12 });
        kit.block(0.75, 0.05, 1.5, c, x + 0.85, 0.02, z + 0.1, { y: 0.3 }, 0.02);
      }
      for (let i = 0; i < 9; i++) rock(kit, -8.4 + random() * 2, -2 - random() * 4, 0.24 + random() * 0.3, '#C9BFAE', random);
      kit.block(1.5, 0.34, 0.55, '#FFFFFF', -6.7, 0.12, -3.3, { y: 0.5 }, 0.15);
      kit.block(1.2, 0.1, 0.35, '#2F8F6B', -6.7, 0.42, -3.3, { y: 0.5 });
      break;
    case 'Harbour':
      for (const x of [-7.6, -4.6, 4.6, 7.6]) kit.post(0.16, 0.2, 0.55, '#3F4642', x, 0, 6.2, 12).ball(0.2, '#3F4642', x, 0.56, 6.2, [1, 0.5, 1]);
      kit.block(1, 0.7, 0.8, '#C68B4E', -7.4, 0, -2.4).block(0.8, 0.6, 0.7, '#B27A42', -6.5, 0, -3.1, { y: 0.4 }).block(0.8, 0.6, 0.7, '#D19A5E', -7.3, 0.7, -2.5, { y: 0.2 });
      lamp(7.4, -1);
      break;
    case 'Street':
      tree(kit, -7.3, -2.2, 1.15, 'round', random);
      tree(kit, 7.4, -2.4, 1, 'round', random);
      lamp(-6.4, 5.9);
      lamp(5.8, 5.9);
      bench(-6.9, 0.4, 0.5);
      break;
    case 'Square':
      tree(kit, -7.2, -2.6, 1.05, 'round', random);
      bench(7, 6.9, Math.PI);
      lamp(-6.6, 6.6);
      kit.post(1.3, 1.4, 0.4, '#B9AB95', 5.9, 0, -5.4, 24).post(1.12, 1.12, 0.1, '#7FC1D6', 5.9, 0.34, -5.4, 24).post(0.16, 0.24, 1, '#B9AB95', 5.9, 0.3, -5.4, 12).ball(0.3, '#D2C5AF', 5.9, 1.4, -5.4);
      break;
    case 'Park':
      for (const [x, z, s] of [[-7.4, -2.6, 1.3], [-5.8, -6.3, 1.1], [6.9, -4.2, 1.35], [7.4, 7.4 - 1.4, 0.75]]) tree(kit, x, z, s, 'round', random);
      bench(-6.2, 7.2, Math.PI + 0.3);
      for (let i = 0; i < 26; i++) kit.ball(0.09, ['#F2B233', '#FFFFFF', '#D9577E', '#6A58B8'][i % 4], -3 + random() * 7, 0.12, 6.6 + random() * 1.8, [1, 0.8, 1], 6);
      break;
    case 'Water':
      for (const [x, z, s] of [[-7.6, 5.6, 0.85], [7.4, 6.1, 0.8], [-5.6, 7.6, 0.7]]) tree(kit, x, z, s, 'fir', random);
      for (let i = 0; i < 22; i++) {
        const x = (i % 2 ? 1 : -1) * (5.6 + random() * 3);
        kit.post(0.02, 0.03, 0.6 + random() * 0.5, '#7FA04E', x, 0, -0.35 - random() * 0.7, 5, { z: (random() - 0.5) * 0.3 });
      }
      for (let i = 0; i < 5; i++) rock(kit, -3 + random() * 8, 6.9 + random(), 0.2 + random() * 0.18, '#9A968C', random);
      break;
    case 'Forest':
      for (const [x, z, s] of [[-8, -2, 1.3], [-6.6, -5, 1.6], [-4, -7.8, 1.4], [0, -8.7, 1.3], [4.2, -7.7, 1.55], [6.9, -5, 1.4], [8.2, -1.8, 1.15], [-7.2, 6.5, 0.8], [6.6, 7, 0.9]]) tree(kit, x, z, s, 'fir', random);
      for (let i = 0; i < 6; i++) rock(kit, -5 + random() * 11, 6.9 + random(), 0.2 + random() * 0.18, '#9A968C', random);
      break;
    case 'Mountain':
      for (const [x, z, s, h] of [[-3.4, -7.9, 2.6, 4.4], [1.2, -8.2, 2.2, 3.5], [5, -7.1, 1.9, 2.7]]) {
        kit.add(new THREE.ConeGeometry(s, h, 7), '#8C8A86', [x, h / 2, z], { y: x });
        kit.add(new THREE.ConeGeometry(s * 0.42, h * 0.42, 7), '#FFFFFF', [x, h * 0.795, z], { y: x });
      }
      for (const [x, z, s] of [[-8.1, -3, 0.95], [7.9, -3.4, 1], [-7.4, 6.6, 0.7]]) tree(kit, x, z, s, 'fir', random);
      for (let i = 0; i < 7; i++) rock(kit, -6 + random() * 12, 6.8 + random() * 1.3, 0.2 + random() * 0.25, '#A3A19B', random);
      break;
    case 'Island':
      for (let i = 0; i < 26; i++) {
        const a = random() * TAU;
        const far = 7.6 + random() * 1.4;
        const z = Math.sin(a) * far;
        if (z < WALK.from - 0.6 || z > WALK.to + 0.6) rock(kit, Math.cos(a) * far, z, 0.35 + random() * 0.6, ['#8B9088', '#A3A89C', '#767B75'][i % 3], random);
      }
      break;
  }
}

/** The plate with the land on it. */
export function buildGround(ground: Ground): THREE.Group {
  const group = new THREE.Group();
  const p = PAINTS[ground];
  const top = new THREE.Mesh(new THREE.CircleGeometry(R - 0.35, 96).rotateX(-Math.PI / 2), new THREE.MeshStandardMaterial({ map: painted(1024, 1024, (c) => paintTop(c, ground)), roughness: 0.92 }));
  top.receiveShadow = true;
  // The land is a slice of cake, with its layers to be seen
  const land = new Kit()
    .add(new THREE.CylinderGeometry(R - 0.35, R - 0.3, 0.34, 96, 1, true), p.side, [0, -0.17, 0])
    .add(new THREE.CylinderGeometry(R - 0.3, R - 0.42, 0.5, 96, 1, true), p.soil, [0, -0.59, 0]);
  const glow = new Kit();
  const random = randomFrom(ground.length * 131 + 3);
  props(land, glow, ground, random);
  group.add(top, land.mesh(PAINT));
  const lamps = glow.mesh(GLOW);
  lamps.castShadow = false;
  group.add(lamps);
  if (ground === 'Beach' || ground === 'Harbour' || ground === 'Island' || ground === 'Water') group.add(water(ground));
  return group;
}

/** The sea, where the plate has one: behind the house at the beach, before the quay in a harbour, all around an island, and under a boat. */
function water(ground: Ground): THREE.Mesh {
  const shape = new THREE.Shape();
  const far = R - 0.34;
  const steps = 72;
  if (ground === 'Island') {
    shape.absarc(0, 0, far, 0, TAU);
    const hole = new THREE.Path();
    for (let i = 0; i <= steps; i++) {
      const a = (i / steps) * TAU;
      const r = 8.6 + Math.sin(a * 5) * 0.25 + Math.sin(a * 9 + 1) * 0.15;
      if (i === 0) hole.moveTo(Math.cos(a) * r, Math.sin(a) * r);
      else hole.lineTo(Math.cos(a) * r, Math.sin(a) * r);
    }
    shape.holes.push(hole);
  } else {
    // y of the shape is minus z of the world
    const isBehind = ground === 'Beach' || ground === 'Water';
    const edge = ground === 'Beach' ? 5.4 : ground === 'Water' ? 0 : -6.7;
    const half = Math.sqrt(far * far - edge * edge);
    const wave = (x: number) => (isBehind ? (Math.sin(x * 0.7) * 0.3 + Math.sin(x * 1.9 + 1) * 0.12) * (ground === 'Water' ? 0.45 : 1) : 0);
    const turn = Math.asin(edge / far);
    if (isBehind) {
      shape.absarc(0, 0, far, turn, Math.PI - turn);
      for (let i = 1; i < 40; i++) shape.lineTo(-half + (i / 40) * 2 * half, edge + wave(-half + (i / 40) * 2 * half));
    } else {
      shape.absarc(0, 0, far, Math.PI - turn, TAU + turn);
    }
  }
  const material = new THREE.MeshStandardMaterial({ color: '#4FB3C4', roughness: 0.16, metalness: 0.05 });
  material.onBeforeCompile = (shader) => {
    shader.uniforms.uTime = WATER;
    shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nvarying vec2 vSea;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvSea = position.xz;');
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', '#include <common>\nvarying vec2 vSea;\nuniform float uTime;')
      .replace('#include <color_fragment>', `#include <color_fragment>
        float w = sin(vSea.x * 1.7 + uTime * 0.9 + sin(vSea.y * 2.3 + uTime * 0.6)) * sin(vSea.y * 2.9 - uTime * 0.7 + sin(vSea.x * 1.3));
        diffuseColor.rgb = mix(diffuseColor.rgb, vec3(0.93, 0.99, 0.98), smoothstep(0.86, 0.97, w) * 0.8);
        diffuseColor.rgb *= 0.92 + 0.12 * w;`);
  };
  const sea = new THREE.Mesh(new THREE.ShapeGeometry(shape, 48).rotateX(-Math.PI / 2), material);
  sea.position.y = 0.03;
  sea.receiveShadow = true;
  return sea;
}

/** Seconds, for the waves. */
export const WATER = { value: 0 };
