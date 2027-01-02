import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { Design } from './creatures';
import { fleshy, fleshyShadow, rubber, type Wobble } from './flesh';
import type { Flesh, Shape } from './sculpt';

const DOWN = new THREE.Vector3(0, -1, 0);

/** The things that only one creature has: a moustache and a hat, feathers, or wool and horns. */
export function makeExtras(design: Design, shape: Shape, middle: THREE.Vector3, flesh: Flesh, wobble: Wobble, head: THREE.Group, body: THREE.Group) {
  const add = (to: THREE.Object3D, mesh: THREE.Mesh) => {
    mesh.castShadow = mesh.receiveShadow = true;
    to.add(mesh);
    return mesh;
  };
  switch (design.extras) {
    case 'nostrils':
      for (const side of [-1, 1]) {
        const z = shape.front(0.26 * side, 1.97);
        const hole = add(head, new THREE.Mesh(new THREE.SphereGeometry(0.055, 18, 12), rubber({ color: '#8E3F63' })));
        hole.scale.set(0.8, 1.2, 0.5);
        hole.position.set(0.26 * side, 1.97, z - 0.005);
        // The pink inside of the ear
        const ear = add(head, new THREE.Mesh(new THREE.SphereGeometry(0.1, 18, 12), rubber({ color: '#FFB3CB' })));
        ear.scale.set(0.75, 1.1, 0.35);
        ear.position.set(0.48 * side, 2.31, 0.085);
      }
      break;
    case 'moustache':
      walrus(shape, head, add);
      break;
    case 'feathers':
      bird(head, body, add);
      break;
    case 'wool':
      yak(shape, middle, flesh, wobble, head, body, add);
      break;
    case 'none':
      for (const side of [-1, 1]) {
        const hole = add(head, new THREE.Mesh(new THREE.SphereGeometry(0.026, 12, 8), rubber({ color: '#2C7A2B' })));
        hole.position.set(0.1 * side, 1.5, shape.front(0.1 * side, 1.5) - 0.004);
      }
  }
}

type Add = (to: THREE.Object3D, mesh: THREE.Mesh) => THREE.Mesh;

/** A tube along a curve that gets thinner. */
function horn(points: [number, number, number][], thick: (t: number) => number, rings = 26): THREE.BufferGeometry {
  const curve = new THREE.CatmullRomCurve3(points.map((p) => new THREE.Vector3(...p)));
  const g = new THREE.TubeGeometry(curve, rings, 1, 14, false);
  const place = g.getAttribute('position');
  const at = new THREE.Vector3();
  for (let i = 0; i <= rings; i++) {
    curve.getPointAt(i / rings, at);
    const r = thick(i / rings);
    for (let j = 0; j <= 14; j++) {
      const n = i * 15 + j;
      place.setXYZ(n, at.x + (place.getX(n) - at.x) * r, at.y + (place.getY(n) - at.y) * r, at.z + (place.getZ(n) - at.z) * r);
    }
  }
  g.computeVertexNormals();
  return g;
}

function walrus(shape: Shape, head: THREE.Group, add: Add) {
  const hair = rubber({ color: '#FFF3DC', roughness: 0.62 });
  const ivory = rubber({ color: '#FFFBEA', roughness: 0.25, clearcoat: 0.8 });
  for (const side of [-1, 1]) {
    // Three strands on each side, swept out and up at the ends
    for (let k = 0; k < 3; k++) {
      const low = k * 0.07;
      add(head, new THREE.Mesh(horn([[0.04 * side, 1.9 - low * 0.6, 0.78], [0.26 * side, 1.84 - low, 0.82], [0.55 * side, 1.74 - low * 1.2, 0.68], [0.82 * side, 1.86 - low * 1.7, 0.5], [0.93 * side, 2.06 - low * 2.2, 0.44]], (t) => 0.115 * Math.sin(Math.min(1, t * 1.5 + 0.35) * Math.PI * 0.5) * (1 - t ** 2.2) + 0.008), hair));
    }
    add(head, new THREE.Mesh(horn([[0.19 * side, 1.74, 0.62], [0.21 * side, 1.5, 0.76], [0.18 * side, 1.24, 0.72]], (t) => 0.062 * (1 - t * 0.75)), ivory));
  }
  const nose = add(head, new THREE.Mesh(new THREE.SphereGeometry(0.12, 24, 16), rubber({ color: '#123F49', roughness: 0.2, clearcoat: 1 })));
  nose.scale.set(1.25, 0.85, 0.8);
  nose.position.set(0, 1.97, shape.front(0, 1.97) + 0.03);
  const felt = rubber({ color: '#3A1330', roughness: 0.75, clearcoat: 0.1 });
  const hat = new THREE.Group();
  const crown = add(hat, new THREE.Mesh(new THREE.SphereGeometry(0.29, 32, 18, 0, Math.PI * 2, 0, Math.PI / 2), felt));
  crown.scale.y = 1.05;
  const brim = add(hat, new THREE.Mesh(new THREE.TorusGeometry(0.36, 0.045, 12, 40), felt));
  brim.rotation.x = Math.PI / 2;
  brim.scale.set(1, 1, 0.8);
  add(hat, new THREE.Mesh(new THREE.CylinderGeometry(0.36, 0.36, 0.03, 40), felt));
  const ribbon = add(hat, new THREE.Mesh(new THREE.CylinderGeometry(0.297, 0.3, 0.09, 40, 1, true), rubber({ color: '#FFC83A' })));
  ribbon.position.y = 0.06;
  hat.position.set(0.1, 2.38, 0.06);
  hat.rotation.set(-0.08, 0, -0.2);
  head.add(hat);
}

function bird(head: THREE.Group, body: THREE.Group, add: Add) {
  const colors = ['#FF7A1A', '#FFB627', '#F0527A', '#FFE39A'];
  const plume = (long: number, wide: number) => {
    const g = horn([[0, 0, 0], [0, long * 0.5, 0.02], [0, long * 0.85, -long * 0.16], [0, long * 0.95, -long * 0.42]], (t) => wide * Math.sin(Math.min(1, t * 1.15 + 0.12) * Math.PI) + 0.006, 18);
    g.scale(1, 1, 1);
    return g;
  };
  for (let i = 0; i < 11; i++) {
    const turn = (i - 5) / 5;
    const feather = add(body, new THREE.Mesh(plume(0.82 - Math.abs(turn) * 0.12, 0.12), rubber({ color: colors[i % 4], roughness: 0.7 })));
    feather.position.set(turn * 0.22, 1.36 - Math.abs(turn) * 0.1, -0.92);
    feather.rotation.set(-0.62, 0, -turn * 1.05);
  }
  for (let i = 0; i < 5; i++) {
    const feather = add(head, new THREE.Mesh(plume(0.36, 0.05), rubber({ color: colors[(i + 2) % 4], roughness: 0.7 })));
    feather.position.set((i - 2) * 0.05, 0.27, -0.04);
    feather.rotation.set(-0.15 - Math.abs(i - 2) * 0.1, 0, -(i - 2) * 0.38);
  }
  // Lashes, for somebody who is always surprised
  for (const side of [-1, 1]) {
    for (let k = 0; k < 3; k++) {
      const lash = add(head, new THREE.Mesh(new THREE.CapsuleGeometry(0.011, 0.08, 4, 8), rubber({ color: '#5A1230' })));
      lash.position.set(side * (0.27 + k * 0.035), 0.27 - k * 0.055, 0.34 - k * 0.02);
      lash.rotation.set(0.5, 0, side * (-0.45 - k * 0.35));
    }
  }
}

function yak(shape: Shape, middle: THREE.Vector3, flesh: Flesh, wobble: Wobble, head: THREE.Group, body: THREE.Group, add: Add) {
  const ivory = rubber({ color: '#FFE9C9', roughness: 0.35, clearcoat: 0.7 });
  for (const side of [-1, 1]) {
    add(head, new THREE.Mesh(horn([[0.36 * side, 2.05, 0.06], [0.68 * side, 2.12, 0.06], [0.88 * side, 2.34, 0.1], [0.84 * side, 2.66, 0.2]], (t) => 0.12 * (1 - t) ** 0.7 + 0.01), ivory));
    const hole = add(head, new THREE.Mesh(new THREE.SphereGeometry(0.04, 14, 10), rubber({ color: '#8C4A35' })));
    hole.scale.set(1, 1.2, 0.5);
    hole.position.set(0.14 * side, 1.62, shape.front(0.14 * side, 1.62) - 0.004);
  }

  // Locks of wool that hang down from the skin and wobble with it
  const locks: THREE.BufferGeometry[] = [];
  const [way, at, out, along, side, tip] = Array.from({ length: 6 }, () => new THREE.Vector3());
  const [dark, light, color] = [new THREE.Color('#7A2E14'), new THREE.Color('#DB7C3A'), new THREE.Color()];
  const random = seeded(7);
  const count = 1500;
  for (let i = 0; i < count; i++) {
    const y = 1 - (2 * (i + 0.5)) / count;
    const turn = i * 2.39996;
    way.set(Math.sin(turn) * Math.sqrt(1 - y * y), y, Math.cos(turn) * Math.sqrt(1 - y * y));
    shape.hit(middle, way, 3, at);
    shape.normal(at.x, at.y, at.z, out);
    const isMuzzle = at.z > 0.66 && at.y > 1.24 && at.y < 1.86;
    const isBelly = at.z > 0.3 && Math.hypot(at.x / 0.52, (at.y - 0.9) / 0.5) < 1;
    const isFace = at.y > 1.68 && at.z > 0.42 && at.y < 2.0;
    if (isMuzzle || isBelly || isFace || at.y < 0.35 || (at.y < 0.82 && at.y > 0.42)) continue;
    const isFringe = at.y > 1.98 && at.z > 0.22;
    along.copy(DOWN).addScaledVector(out, out.y).normalize();
    if (out.y > 0.95) along.set(at.x * 0.6, -0.2, 0.9).normalize();
    if (isFringe) along.set(at.x * 0.35, -0.75, 0.55).normalize();
    side.crossVectors(along, out).normalize();
    const long = (isFringe ? 0.2 : 0.3 + (at.y < 1.4 ? 0.1 : 0)) * (0.75 + random() * 0.5);
    const wide = 0.06 * (0.8 + random() * 0.5);
    const sweep = (random() - 0.5) * 0.12;
    const [places, normals, colors, heads, softs, ats, outs]: number[][] = [[], [], [], [], [], [], []];
    const [h, s] = [flesh.head(at.y, at.z), flesh.soft(at.x, at.y, at.z)];
    const steps = 4;
    const tone = random() * 0.35;
    for (let k = 0; k <= steps; k++) {
      const t = k / steps;
      const lift = 0.02 + Math.sin(t * Math.PI * 0.8) * 0.085;
      tip.copy(at).addScaledVector(along, long * t).addScaledVector(out, lift).addScaledVector(side, Math.sin(t * 2.6) * sweep);
      const w = wide * Math.sin((0.25 + t * 0.75) * Math.PI) ** 0.7 + 0.002;
      color.copy(dark).lerp(light, Math.min(1, t * 0.75 + tone));
      for (const [u, r] of [[-1, 0], [0, 0.55], [1, 0]]) {
        places.push(tip.x + side.x * w * u + out.x * w * r, tip.y + side.y * w * u + out.y * w * r, tip.z + side.z * w * u + out.z * w * r);
        normals.push(out.x + side.x * u * 0.7, out.y + side.y * u * 0.7, out.z + side.z * u * 0.7);
        colors.push(color.r, color.g, color.b);
        heads.push(h);
        softs.push(s);
        ats.push(at.x, at.y, at.z);
        outs.push(out.x, out.y, out.z);
      }
    }
    const index: number[] = [];
    for (let k = 0; k < steps; k++) for (const j of [0, 1]) index.push(k * 3 + j, k * 3 + j + 1, k * 3 + j + 3, k * 3 + j + 1, k * 3 + j + 4, k * 3 + j + 3);
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(places, 3));
    g.setAttribute('normal', new THREE.Float32BufferAttribute(normals, 3));
    g.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
    g.setAttribute('aAt', new THREE.Float32BufferAttribute(ats, 3));
    g.setAttribute('aOut', new THREE.Float32BufferAttribute(outs, 3));
    g.setAttribute('aHead', new THREE.Float32BufferAttribute(heads, 1));
    g.setAttribute('aSoft', new THREE.Float32BufferAttribute(softs, 1));
    g.setIndex(index);
    locks.push(g);
  }
  const wool = add(body, new THREE.Mesh(mergeGeometries(locks), fleshy(wobble, { side: THREE.DoubleSide, roughness: 0.7, clearcoat: 0.1 })));
  wool.customDepthMaterial = fleshyShadow(wobble);
  wool.frustumCulled = false;
  const tuft = add(body, new THREE.Mesh(horn([[0, 1.0, -0.86], [0.05, 0.95, -1.1], [0.12, 0.7, -1.22]], (t) => 0.05 + Math.sin(t * Math.PI) * 0.07), rubber({ color: '#7A2E14', roughness: 0.7 })));
  tuft.name = 'tail';
}

/** The same numbers every time, so a creature looks the same on every page. */
export function seeded(seed: number) {
  let s = seed;
  return () => {
    s = (s * 16807) % 2147483647;
    return (s - 1) / 2147483646;
  };
}
