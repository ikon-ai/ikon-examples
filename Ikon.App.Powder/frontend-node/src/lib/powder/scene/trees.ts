import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { Air } from '../colors';
import type { Mountain, TreeKind } from '../mountain';
import { randomFrom, type Slope } from '../rules/slope';

const SECTION = 90;

/** Gives a shape one colour, or one for its low and one for its high points. glow: light of its own. snowy: how much snow lies on it. */
function part(geometry: THREE.BufferGeometry, low: THREE.ColorRepresentation, high: THREE.ColorRepresentation = low, glow = 0, snowy = 0): THREE.BufferGeometry {
  const shape = geometry.index ? geometry.toNonIndexed() : geometry;
  shape.computeBoundingBox();
  const { min, max } = shape.boundingBox!;
  const place = shape.getAttribute('position');
  const colors = new Float32Array(place.count * 3);
  const a = new THREE.Color(low);
  const b = new THREE.Color(high);
  const c = new THREE.Color();
  for (let i = 0; i < place.count; i++) {
    c.copy(a).lerp(b, THREE.MathUtils.smoothstep((place.getY(i) - min.y) / Math.max(0.001, max.y - min.y), 0.25, 0.8));
    c.toArray(colors, i * 3);
  }
  shape.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  shape.setAttribute('trait', new THREE.BufferAttribute(Float32Array.from({ length: place.count * 2 }, (_, i) => (i % 2 ? snowy : glow)), 2));
  shape.deleteAttribute('uv');
  return shape;
}

const moved = (g: THREE.BufferGeometry, x: number, y: number, z: number) => g.translate(x, y, z);

function pine(color: string): THREE.BufferGeometry[] {
  const random = randomFrom(9);
  const parts = [part(moved(new THREE.CylinderGeometry(0.1, 0.18, 1.2, 6), 0, 0.5, 0), '#4a3428')];
  const dark = new THREE.Color(color).multiplyScalar(0.5);
  const tiers = 10;
  for (let i = 0; i < tiers; i++) {
    const t = i / (tiers - 1);
    const wide = (1.7 * (1 - t) ** 0.9 + 0.2) * (0.93 + random() * 0.14);
    const high = 1.35 - t * 0.35;
    const spokes = 9;
    const skirt = new THREE.ConeGeometry(wide, high, spokes * 2, 3, true);
    const place = skirt.getAttribute('position');
    const longs = Array.from({ length: spokes * 2 }, (_, k) => (k % 2 ? 0.66 : 1.05 + random() * 0.22));
    for (let k = 0; k < place.count; k++) {
      const x = place.getX(k);
      const z = place.getZ(k);
      const out = Math.hypot(x, z) / wide;
      const spoke = (Math.round((Math.atan2(z, x) / Math.PI) * spokes) + spokes * 2) % (spokes * 2);
      // Branches: every second point sticks out, hangs down and lifts its tip a little
      const reach = 1 + (longs[spoke] - 1) * out;
      const hang = spoke % 2 === 0 ? 0.42 * out * out - 0.2 * out ** 5 : 0;
      place.setXYZ(k, x * reach, place.getY(k) - hang, z * reach);
    }
    skirt.computeVertexNormals();
    skirt.rotateY(random() * 6.28);
    parts.push(part(moved(skirt, 0, 0.72 + t * 5.4, 0), dark, color, 0, 1));
  }
  return parts;
}

function birch(color: string): THREE.BufferGeometry[] {
  const random = randomFrom(4);
  const parts = [part(moved(new THREE.CylinderGeometry(0.07, 0.13, 4.6, 7), 0, 2.2, 0), '#efe9e2', '#d9cfc8')];
  for (let i = 0; i < 11; i++) {
    const t = i / 10;
    const blob = new THREE.IcosahedronGeometry(0.62 + random() * 0.45 - t * 0.2, 1);
    const place = blob.getAttribute('position');
    for (let k = 0; k < place.count; k++) {
      const n = 1 + 0.2 * Math.sin(place.getX(k) * 9 + i) * Math.sin(place.getY(k) * 8) * Math.sin(place.getZ(k) * 7 + 1);
      place.setXYZ(k, place.getX(k) * n, place.getY(k) * n * 0.85, place.getZ(k) * n);
    }
    const a = i * 2.4;
    const out = 0.95 * Math.sin(Math.PI * (0.2 + t * 0.7));
    const tint = new THREE.Color(color).offsetHSL((random() - 0.5) * 0.05, 0, (random() - 0.5) * 0.1);
    parts.push(part(moved(blob, Math.cos(a) * out, 2.6 + t * 3.2, Math.sin(a) * out), tint.clone().multiplyScalar(0.62), tint.lerp(new THREE.Color('#ffffff'), 0.12)));
  }
  return parts;
}

function bare(color: string, snow: string): THREE.BufferGeometry[] {
  const random = randomFrom(21);
  const parts: THREE.BufferGeometry[] = [];
  const branch = (from: THREE.Vector3, way: THREE.Vector3, long: number, thick: number, depth: number) => {
    const stick = new THREE.CylinderGeometry(thick * 0.55, thick, long, 5).translate(0, long / 2, 0);
    stick.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), way)).translate(from.x, from.y, from.z);
    parts.push(part(stick, color, depth > 1 ? new THREE.Color(color).lerp(new THREE.Color(snow), 0.5) : color));
    if (depth === 3) return;
    const end = from.clone().addScaledVector(way, long * 0.94);
    const count = depth === 0 ? 4 : 3;
    for (let i = 0; i < count; i++) {
      const a = (i / count) * 6.28 + random() * 1.4;
      const next = way.clone().multiplyScalar(0.9).add(new THREE.Vector3(Math.cos(a), 0.25 + random() * 0.4, Math.sin(a)).multiplyScalar(0.7)).normalize();
      branch(from.clone().lerp(end, 0.62 + random() * 0.38), next, long * (0.55 + random() * 0.2), thick * 0.55, depth + 1);
    }
  };
  branch(new THREE.Vector3(0, -0.2, 0), new THREE.Vector3(0.06, 1, 0.03).normalize(), 2.7, 0.24, 0);
  return parts;
}

function candy(color: string): THREE.BufferGeometry[] {
  const stick = part(moved(new THREE.CylinderGeometry(0.1, 0.1, 3.6, 8), 0, 1.7, 0), '#ffffff');
  const parts = [stick];
  const other = new THREE.Color(color).lerp(new THREE.Color('#ffffff'), 0.86);
  // A lollipop: rings of two colours, one inside the other
  for (let i = 0; i < 5; i++) {
    parts.push(part(moved(new THREE.TorusGeometry(1.32 - i * 0.29, 0.17, 7, 22), 0, 4.7, 0), i % 2 ? other : color, i % 2 ? other : color, 0.32));
  }
  parts.push(part(moved(new THREE.SphereGeometry(0.17, 8, 6), 0, 4.7, 0), color));
  return parts;
}

function crystal(color: string): THREE.BufferGeometry[] {
  const random = randomFrom(13);
  const parts: THREE.BufferGeometry[] = [];
  for (let i = 0; i < 7; i++) {
    const long = i === 0 ? 5.6 : 1.8 + random() * 2.4;
    const thick = 0.2 + long * 0.085;
    const body = new THREE.CylinderGeometry(thick * 0.8, thick, long, 6).translate(0, long / 2 - 0.3, 0);
    const tip = new THREE.ConeGeometry(thick * 0.8, thick * 2, 6).translate(0, long - 0.3 + thick, 0);
    const a = i * 2.4;
    for (const g of [body, tip]) {
      if (i > 0) g.rotateZ(0.3 + random() * 0.1).rotateY(a);
      parts.push(part(g.toNonIndexed(), new THREE.Color(color).multiplyScalar(0.55), new THREE.Color(color).lerp(new THREE.Color('#ffffff'), 0.45), 0.5));
    }
  }
  parts.forEach((p) => p.computeVertexNormals());
  return parts;
}

function mushroom(color: string): THREE.BufferGeometry[] {
  const cap = new THREE.SphereGeometry(1.7, 20, 9, 0, Math.PI * 2, 0, Math.PI * 0.52).scale(1, 0.72, 1).translate(0, 3.1, 0);
  const parts = [
    part(new THREE.CylinderGeometry(0.34, 0.5, 3.4, 10).translate(0, 1.5, 0), '#e9ddcf', '#fff8ee'),
    part(cap, new THREE.Color(color).multiplyScalar(0.8), color),
    part(new THREE.CylinderGeometry(1.66, 0.4, 0.5, 20, 1, true).translate(0, 2.8, 0), '#f3d9c4', '#d9b8a2', 0.25),
  ];
  for (let i = 0; i < 9; i++) {
    const a = i * 2.4;
    const up = 0.25 + (i / 9) * 1.05;
    const dot = new THREE.SphereGeometry(0.2 + 0.08 * Math.sin(i * 5), 8, 6).scale(1, 0.6, 1);
    parts.push(part(dot.translate(Math.cos(a) * Math.sin(up) * 1.68, 3.12 + Math.cos(up) * 1.2, Math.sin(a) * Math.sin(up) * 1.68), '#fffaf0'));
  }
  return parts;
}

function palm(color: string): THREE.BufferGeometry[] {
  const parts: THREE.BufferGeometry[] = [];
  const bend = (t: number) => t * t * 1.1;
  for (let i = 0; i < 8; i++) {
    parts.push(part(new THREE.CylinderGeometry(0.13, 0.19, 0.74, 7).translate(bend(i / 8), i * 0.68 + 0.2, 0), '#6e4c35', '#a27a55'));
  }
  for (let i = 0; i < 9; i++) {
    const leaf = new THREE.PlaneGeometry(2.7, 0.7, 7, 2).rotateX(-Math.PI / 2).translate(1.35, 0, 0);
    const place = leaf.getAttribute('position');
    for (let k = 0; k < place.count; k++) {
      const x = place.getX(k);
      const t = x / 2.7;
      place.setXYZ(k, x, 0.75 * Math.sin(t * 2.3) - t * t * 1.3 - Math.abs(place.getZ(k)) * 0.5, place.getZ(k) * Math.sin(0.25 + t * 2.7));
    }
    leaf.rotateY((i / 9) * 6.28 + (i % 2) * 0.2).translate(bend(1), 5.6 + (i % 2) * 0.12, 0);
    parts.push(part(leaf, new THREE.Color(color).multiplyScalar(0.6), color));
  }
  return parts;
}

const SNOW_ON_TOP = /* glsl */ `
if (vTrait.y > 0.0) {
  vec3 up = normalize((vec4(normal, 0.0) * viewMatrix).xyz);
  float clump = texture2D(uNoise, vPlace.xz * 0.16 + vPlace.y * 0.11).b * 0.7 + texture2D(uNoise, vec2(vPlace.x + vPlace.z, vPlace.y) * 0.31).a * 0.6;
  // Only the upper side of a branch holds snow
  float lies = smoothstep(0.52, 0.66, clump * (0.62 + 0.75 * up.y)) * step(0.0, up.y) * vTrait.y;
  diffuseColor.rgb = mix(diffuseColor.rgb, uSnow, lies);
}
`;

const SHAPES: Record<TreeKind, (color: string, snow: string) => THREE.BufferGeometry[]> = { pine, birch, bare, candy, crystal, mushroom, palm };

/** Everything that grows beside the run. */
export class Trees {
  readonly group = new THREE.Group();
  private readonly material: THREE.MeshStandardMaterial;
  private readonly sections: { mesh: THREE.InstancedMesh; s: number }[] = [];
  private shape: THREE.BufferGeometry | null = null;

  private readonly own = { uNoise: { value: null as THREE.Texture | null }, uSnow: { value: new THREE.Color() } };

  constructor(air: Air, noise: THREE.Texture) {
    this.own.uNoise.value = noise;
    this.material = air.into(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.85, side: THREE.DoubleSide }), (shader) => {
      Object.assign(shader.uniforms, this.own);
      shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nattribute vec2 trait;\nvarying vec2 vTrait;\nvarying vec3 vPlace;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvTrait = trait;\nvPlace = (modelMatrix * instanceMatrix * vec4(position, 1.0)).xyz;');
      shader.fragmentShader = shader.fragmentShader
        .replace('#include <common>', '#include <common>\nvarying vec2 vTrait;\nvarying vec3 vPlace;\nuniform sampler2D uNoise;\nuniform vec3 uSnow;')
        .replace('#include <normal_fragment_maps>', SNOW_ON_TOP)
        // A tree between the eye and the rider lets the rider be seen
        .replace('#include <clipping_planes_fragment>', `
          float near = smoothstep(3.0, 4.4, length(vAir));
          if (near < 1.0 && fract(52.98 * fract(dot(gl_FragCoord.xy, vec2(0.0671, 0.00584)))) > near) discard;`)
        // Low sun shines through the outer branches
        .replace('#include <opaque_fragment>', `
          vec3 look = normalize((vec4(vAir, 0.0) * viewMatrix).xyz);
          float rim = pow(1.0 - abs(dot(normal, normalize(-vAir))), 2.0) * pow(max(dot(look, uSunDir), 0.0), 3.0);
          outgoingLight += uSunColor * rim * 0.55 * diffuseColor.rgb + diffuseColor.rgb * vTrait.x;
          #include <opaque_fragment>`);
    });
  }

  build(slope: Slope, mountain: Mountain) {
    this.clear();
    const { kind, color } = mountain.trees;
    this.own.uSnow.value.set(mountain.look.snow);
    this.shape = mergeGeometries(SHAPES[kind](color, mountain.look.snow))!;
    const bins = new Map<number, typeof slope.trees>();
    for (const tree of slope.trees) {
      const bin = Math.floor(tree.s / SECTION);
      if (!bins.has(bin)) bins.set(bin, []);
      bins.get(bin)!.push(tree);
    }
    const matrix = new THREE.Matrix4();
    const turn = new THREE.Quaternion();
    const up = new THREE.Vector3(0, 1, 0);
    const tint = new THREE.Color();
    for (const [bin, trees] of bins) {
      const mesh = new THREE.InstancedMesh(this.shape, this.material, trees.length);
      trees.forEach((tree, i) => {
        turn.setFromAxisAngle(up, kind === 'candy' ? (tree.turn - 3.14) * 0.25 : tree.turn);
        const size = tree.size * (tree.near ? 1 : 1.15);
        matrix.compose(new THREE.Vector3(tree.x, slope.terrain(tree.x, tree.s) - 0.15, -tree.s), turn, new THREE.Vector3(size, size * (0.9 + tree.shade * 0.3), size));
        mesh.setMatrixAt(i, matrix);
        const light = 0.86 + tree.shade * 0.28;
        mesh.setColorAt(i, kind === 'candy' && i % 3 === 0 ? tint.setRGB(0.55, 0.95, 1.1) : tint.setRGB(light, light, light));
      });
      mesh.computeBoundingSphere();
      mesh.castShadow = true;
      mesh.receiveShadow = true;
      this.sections.push({ mesh, s: (bin + 0.5) * SECTION });
      this.group.add(mesh);
    }
  }

  /** Only trees near the eye throw shadows that can be seen. */
  near(s: number) {
    for (const section of this.sections) {
      section.mesh.castShadow = Math.abs(section.s - s) < 190;
      section.mesh.visible = section.s > s - 130;
    }
  }

  close() {
    this.clear();
    this.material.dispose();
  }

  private clear() {
    for (const { mesh } of this.sections.splice(0)) {
      this.group.remove(mesh);
      mesh.dispose();
    }
    this.shape?.dispose();
    this.shape = null;
  }
}
