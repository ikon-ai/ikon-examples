import * as THREE from 'three';
import { Actor, type Cue } from './acting';
import type { Face, Joints, Piece, Spot, V } from './clay';
import type { Moulded } from './clay-worker';

/** Real clay films hold each picture for two frames, so the figure moves twelve times a second. */
const STEP = 1 / 12;

const boil = { value: 0 };

/** Clay under a lamp: soft dents, and the prints of the fingers that pressed it. */
const clay = (grow: { value: number }, anchor: { value: THREE.Vector3 }) => {
  const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.62, metalness: 0 });
  material.onBeforeCompile = (shader) => {
    shader.uniforms.grow = grow;
    shader.uniforms.anchor = anchor;
    shader.uniforms.boil = boil;
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', '#include <common>\nuniform float grow;\nuniform vec3 anchor;\nvarying vec3 vClay;')
      .replace('#include <begin_vertex>', 'vClay = position;\nvec3 transformed = anchor + (position - anchor) * grow;');
    shader.fragmentShader = shader.fragmentShader
      .replace(
        '#include <common>',
        `#include <common>
uniform float boil;
varying vec3 vClay;
float hash(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float lumps(vec3 x) {
  vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
             mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float pressed(vec3 p) {
  float dents = lumps(p * 7.0 + boil * 0.35) * 0.02 + lumps(p * 19.0 + boil) * 0.0055;
  vec3 cell = floor(p * 4.2);
  vec3 middle = (cell + 0.3 + 0.4 * vec3(hash(cell), hash(cell + 7.0), hash(cell + 13.0))) / 4.2;
  float d = length((p - middle) * vec3(1.0, 0.72, 1.0));
  float print = smoothstep(0.085, 0.03, d) * step(0.45, hash(cell + 3.0));
  return dents - print * 0.004 + print * sin(d * 520.0 + lumps(p * 26.0) * 5.0) * 0.0009;
}`
      )
      .replace(
        '#include <normal_fragment_maps>',
        `#include <normal_fragment_maps>
{
  float h = pressed(vClay);
  vec3 sx = dFdx(-vViewPosition); vec3 sy = dFdy(-vViewPosition);
  vec3 r1 = cross(sy, normal); vec3 r2 = cross(normal, sx);
  float det = dot(sx, r1) * faceDirection;
  vec3 g = sign(det) * (dFdx(h) * r1 + dFdy(h) * r2);
  normal = normalize(abs(det) * normal - g);
}`
      )
      .replace('#include <roughnessmap_fragment>', '#include <roughnessmap_fragment>\nroughnessFactor += (lumps(vClay * 5.0) - 0.5) * 0.16;');
  };
  return material;
};

const mouthMaterial = () =>
  new THREE.ShaderMaterial({
    uniforms: { open: { value: 0 }, form: { value: 0 }, smile: { value: 0.3 }, skin: { value: new THREE.Color() } },
    vertexShader: 'varying vec2 vUv; void main() { vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
    fragmentShader: `uniform float open; uniform float form; uniform float smile; uniform vec3 skin; varying vec2 vUv;
void main() {
  vec2 p = (vUv - 0.5) * vec2(1.3, 1.1);
  float w = 0.4 * (1.0 + form * 0.16 + max(smile, 0.0) * 0.14 - open * 0.1);
  float x = p.x / w;
  float line = smile * 0.17 * (x * x - 0.45);
  float round_ = sqrt(max(0.0, 1.0 - x * x));
  float up = line + round_ * (0.022 + open * 0.13);
  float down = line - round_ * (0.022 + open * 0.36);
  float d = max(p.y - up, down - p.y);
  float soft = fwidth(p.y) * 1.2;
  if (abs(x) > 1.12) discard;
  float lip = smoothstep(0.045 + soft, 0.045 - soft, d + max(0.0, abs(x) - 1.0));
  if (lip < 0.02) discard;
  vec3 c = skin * 0.52;
  float inside = smoothstep(soft, -soft, d) * step(abs(x), 1.0);
  vec3 deep = vec3(0.055, 0.008, 0.012);
  float teeth = smoothstep(-soft, soft, p.y - (up - 0.1 * smoothstep(0.12, 0.4, open))) * step(abs(x), 0.8) * smoothstep(0.1, 0.25, open);
  deep = mix(deep, vec3(0.86, 0.82, 0.74), teeth);
  float tongue = smoothstep(1.02, 0.96, length((p - vec2(0.0, down + 0.02)) / vec2(w * 0.62, 0.03 + open * 0.15))) * smoothstep(0.15, 0.3, open);
  deep = mix(deep, vec3(0.55, 0.1, 0.11), tongue * (1.0 - teeth));
  c = mix(c, deep, inside);
  gl_FragColor = vec4(c, lip);
  #include <tonemapping_fragment>
  #include <colorspace_fragment>
}`,
    transparent: true,
    depthWrite: false,
    polygonOffset: true,
    polygonOffsetFactor: -2,
    polygonOffsetUnits: -2,
  });

const spring = (age: number, from: number) => (age > 0.9 ? 1 : 1 - (1 - from) * Math.exp(-age * 7.5) * Math.cos(age * 17));

interface Grown {
  mesh: THREE.SkinnedMesh;
  piece: Piece;
  grow: { value: number };
  anchor: { value: THREE.Vector3 };
  born: number;
  from: number;
}

interface Eye {
  root: THREE.Group;
  ball: THREE.Group;
  lid: THREE.Mesh;
  lower: THREE.Mesh;
  brow: THREE.Mesh;
  size: number;
  side: number;
}

const HALF = Math.PI / 2;

export class Puppet {
  readonly root = new THREE.Group();
  top = 1;
  width = 1;
  /** When a piece was last changed. */
  changed = 0;
  private readonly body = new THREE.Bone();
  private readonly head = new THREE.Bone();
  private readonly arms = new Map<number, [THREE.Bone, THREE.Bone]>();
  private readonly legs = new Map<number, THREE.Bone>();
  private readonly tail = new THREE.Bone();
  private readonly rest = new Map<THREE.Bone, THREE.Vector3>();
  private readonly pieces = new Map<string, Grown>();
  private readonly face = new THREE.Group();
  private eyes: Eye[] = [];
  private mouth: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial> | null = null;
  private faceBorn = -10;
  private readonly actor = new Actor();
  private shown = -1;
  private hop = 0;

  constructor() {
    this.root.add(this.body);
    this.body.add(this.head, this.tail);
    for (const side of [1, -1]) {
      const [upper, lower, leg] = [new THREE.Bone(), new THREE.Bone(), new THREE.Bone()];
      this.body.add(upper);
      upper.add(lower);
      this.root.add(leg);
      this.arms.set(side, [upper, lower]);
      this.legs.set(side, leg);
    }
  }

  take(made: Moulded, face: Face | null, now: number, fresh: boolean) {
    this.settle(made.joints);
    for (const key of [...this.pieces.keys()]) if (!made.keys.includes(key)) this.drop(key);
    for (const piece of made.pieces) {
      const old = this.pieces.get(piece.key);
      this.drop(piece.key);
      this.put(piece, now, old && !fresh ? 0.86 : 0.05);
    }
    for (const g of this.pieces.values()) this.hang(g);
    if (made.pieces.length > 0) this.changed = now;
    if (made.spots && face) {
      if (this.eyes.length === 0) this.faceBorn = now;
      this.look(made.spots, face);
    } else this.blank();
    this.top = made.joints.top;
    this.width = made.joints.width;
  }

  /** Moves the figure. It holds still between two steps, as clay does. */
  step(t: number, cue: Cue): boolean {
    for (const g of this.pieces.values()) g.grow.value = spring(t - g.born, g.from);
    const step = Math.floor(t / STEP);
    if (this.mouth) {
      const u = this.mouth.material.uniforms;
      u.open.value += ((cue.talking ? cue.open : 0) - u.open.value) * 0.55;
    }
    if (step === this.shown) return false;
    this.shown = step;
    boil.value = (step * 0.618) % 7;
    const pose = this.actor.at(step * STEP, STEP, cue);
    this.hop = pose.hop;
    this.root.position.y = this.hop;
    const wide = 1 / Math.sqrt(Math.max(0.5, pose.squash));
    this.root.scale.set(wide, pose.squash, wide);
    this.body.rotation.set(pose.bow, pose.twist, pose.lean);
    this.head.rotation.set(pose.nod, pose.turn, pose.tilt);
    [1, -1].forEach((side, i) => {
      const [upper, lower] = this.arms.get(side)!;
      const a = pose.arm[i];
      upper.rotation.set(-a.reach, 0, side * a.raise);
      lower.rotation.set(-a.bend * 0.7, 0, side * a.bend * 0.75);
      this.legs.get(side)!.rotation.set(this.hop > 0.05 ? 0.3 * side : 0, 0, side * pose.lean * 0.4);
    });
    this.tail.rotation.set(0, pose.wag, pose.wag * 0.4);

    const grown = spring(t - this.faceBorn, 0);
    for (const e of this.eyes) {
      e.root.scale.setScalar(Math.max(0.01, grown));
      e.ball.rotation.set(-pose.gaze[1] * 0.45, pose.gaze[0] * 0.55, 0);
      e.lid.rotation.x = -0.95 + Math.min(1, Math.max(-0.2, pose.lid)) * (HALF + 0.95);
      e.lower.rotation.x = 1.15 - Math.max(0, pose.lower) * 1.3;
      e.brow.position.y = e.size * (0.66 + pose.browUp * 0.26);
      e.brow.rotation.z = HALF + (e.side || 1) * -pose.browTilt * 0.5;
    }
    if (this.mouth) {
      this.mouth.scale.setScalar(Math.max(0.01, grown));
      this.mouth.material.uniforms.smile.value = pose.smile;
      this.mouth.material.uniforms.form.value = cue.talking ? Math.sin(t * 11) * 0.6 : 0;
    }
    return true;
  }

  close() {
    for (const key of [...this.pieces.keys()]) this.drop(key);
    this.blank();
  }

  private settle(j: Joints) {
    const set = (bone: THREE.Bone, at: V, under: THREE.Vector3 | null) => {
      const place = new THREE.Vector3(...at);
      this.rest.set(bone, place);
      bone.position.copy(place);
      if (under) bone.position.sub(under);
    };
    set(this.body, j.hip, null);
    const hip = new THREE.Vector3(...j.hip);
    set(this.head, j.neck, hip);
    set(this.tail, j.tail ?? j.hip, hip);
    for (const side of [1, -1]) {
      const arm = j.arms.find((a) => a.side === side);
      const [upper, lower] = this.arms.get(side)!;
      const shoulder = arm?.shoulder ?? j.hip;
      set(upper, shoulder, hip);
      set(lower, arm?.elbow ?? j.hip, new THREE.Vector3(...shoulder));
      set(this.legs.get(side)!, j.legs.find((l) => l.side === side)?.hip ?? j.hip, null);
    }
  }

  private bonesOf(piece: Piece): [THREE.Bone, THREE.Bone] {
    if (piece.limb === 'arm') return this.arms.get(piece.side) ?? [this.body, this.head];
    if (piece.limb === 'leg') return [this.legs.get(piece.side) ?? this.body, this.body];
    return piece.limb === 'tail' ? [this.tail, this.body] : [this.body, this.head];
  }

  private put(piece: Piece, now: number, from: number) {
    const count = piece.weight.length;
    const geometry = new THREE.BufferGeometry();
    const [skinIndex, skinWeight] = [new Uint8Array(count * 4), new Float32Array(count * 4)];
    for (let i = 0; i < count; i++) {
      skinIndex[i * 4 + 1] = 1;
      skinWeight[i * 4] = 1 - piece.weight[i];
      skinWeight[i * 4 + 1] = piece.weight[i];
    }
    geometry.setAttribute('position', new THREE.BufferAttribute(piece.position, 3));
    geometry.setAttribute('normal', new THREE.BufferAttribute(piece.normal, 3));
    geometry.setAttribute('color', new THREE.BufferAttribute(piece.color, 3));
    geometry.setAttribute('skinIndex', new THREE.BufferAttribute(skinIndex, 4));
    geometry.setAttribute('skinWeight', new THREE.BufferAttribute(skinWeight, 4));
    geometry.setIndex(new THREE.BufferAttribute(piece.index, 1));
    const grow = { value: from };
    const anchor = { value: new THREE.Vector3() };
    const mesh = new THREE.SkinnedMesh(geometry, clay(grow, anchor));
    mesh.castShadow = mesh.receiveShadow = true;
    mesh.frustumCulled = false;
    this.root.add(mesh);
    this.pieces.set(piece.key, { mesh, piece, grow, anchor, born: now, from });
  }

  /** Hangs a piece on its bones where they now rest. */
  private hang(g: Grown) {
    const bones = this.bonesOf(g.piece);
    const back = bones.map((b) => new THREE.Matrix4().makeTranslation(this.rest.get(b)!.clone().negate()));
    g.mesh.bind(new THREE.Skeleton([...bones], back), new THREE.Matrix4());
    if (g.piece.detail) {
      g.mesh.geometry.computeBoundingBox();
      g.mesh.geometry.boundingBox!.getCenter(g.anchor.value);
    } else g.anchor.value.copy(g.piece.limb === 'trunk' ? new THREE.Vector3(0, 0, 0) : this.rest.get(bones[0])!);
  }

  private drop(key: string) {
    const g = this.pieces.get(key);
    if (!g) return;
    this.root.remove(g.mesh);
    g.mesh.geometry.dispose();
    (g.mesh.material as THREE.Material).dispose();
    g.mesh.skeleton.dispose();
    this.pieces.delete(key);
  }

  private blank() {
    this.face.removeFromParent();
    this.face.traverse((o) => {
      if (o instanceof THREE.Mesh) {
        (o.geometry as THREE.BufferGeometry).dispose();
        (o.material as THREE.Material).dispose();
      }
    });
    this.face.clear();
    this.eyes = [];
    this.mouth = null;
  }

  private look(spots: NonNullable<Moulded['spots']>, face: Face) {
    this.blank();
    const onHead = (spots.eyes[0] ?? spots.mouth).onHead;
    const bone = onHead ? this.head : this.body;
    bone.add(this.face);
    this.face.position.copy(this.rest.get(bone)!).negate();

    const middle = (spots.eyes.length - 1) / 2;
    spots.eyes.forEach((spot, i) => this.eye(spot, face, Math.sign(i - middle)));

    const { columns, rows, grid } = spots;
    const place = new Float32Array(grid);
    const uv = new Float32Array(columns * rows * 2);
    const index: number[] = [];
    const out = spots.mouth.out;
    for (let r = 0; r < rows; r++) {
      for (let c = 0; c < columns; c++) {
        const n = r * columns + c;
        for (let k = 0; k < 3; k++) place[n * 3 + k] += out[k] * 0.009 - spots.mouth.at[k];
        uv[n * 2] = c / (columns - 1);
        uv[n * 2 + 1] = 1 - r / (rows - 1);
        if (r < rows - 1 && c < columns - 1) index.push(n, n + columns, n + 1, n + 1, n + columns, n + columns + 1);
      }
    }
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(place, 3));
    geometry.setAttribute('uv', new THREE.BufferAttribute(uv, 2));
    geometry.setIndex(index);
    const material = mouthMaterial();
    (material.uniforms.skin.value as THREE.Color).setRGB(...spots.mouth.color, THREE.LinearSRGBColorSpace);
    this.mouth = new THREE.Mesh(geometry, material);
    this.mouth.position.set(...spots.mouth.at);
    this.mouth.renderOrder = 1;
    this.face.add(this.mouth);
  }

  private eye(spot: Spot, face: Face, side: number) {
    const r = face.eyes.size / 2;
    const root = new THREE.Group();
    root.position.set(...spot.at).addScaledVector(new THREE.Vector3(...spot.out), -r * 0.28);
    // Eyes look ahead more than the clay under them does
    const ahead = new THREE.Vector3(spot.out[0] * 0.55, spot.out[1] * 0.35, 1).normalize();
    root.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, 1), ahead);

    const shiny = (color: THREE.ColorRepresentation, roughness: number) => new THREE.MeshStandardMaterial({ color, roughness });
    const add = (to: THREE.Object3D, geometry: THREE.BufferGeometry, material: THREE.Material) => {
      const mesh = new THREE.Mesh(geometry, material);
      mesh.castShadow = false;
      mesh.receiveShadow = true;
      to.add(mesh);
      return mesh;
    };
    const ball = new THREE.Group();
    root.add(ball);
    add(ball, new THREE.SphereGeometry(r, 28, 20), shiny('#fbf7ee', 0.22));
    const cap = (reach: number, lift: number, color: string, roughness: number) => {
      const mesh = add(ball, new THREE.SphereGeometry(r * lift, 24, 8, 0, Math.PI * 2, 0, reach), shiny(color, roughness));
      mesh.rotation.x = HALF;
    };
    cap(0.56, 1.012, face.eyes.color, 0.25);
    cap(0.31, 1.024, '#0c0a0c', 0.12);

    const skin = new THREE.Color().setRGB(spot.color[0] * 0.94, spot.color[1] * 0.94, spot.color[2] * 0.94, THREE.LinearSRGBColorSpace);
    const lid = add(root, new THREE.SphereGeometry(r * 1.09, 28, 12, 0, Math.PI * 2, 0, HALF), shiny(skin, 0.65));
    const lower = add(root, new THREE.SphereGeometry(r * 1.07, 28, 12, 0, Math.PI * 2, HALF, HALF), shiny(skin, 0.65));
    (lid.material as THREE.Material).side = (lower.material as THREE.Material).side = THREE.DoubleSide;

    const thick = Math.min(Math.max(0.0001, face.brows.size), face.eyes.size * 0.3);
    const brow = add(root, new THREE.CapsuleGeometry(thick / 2, face.eyes.size * 0.62, 6, 12), shiny(face.brows.color, 0.7));
    brow.position.set(0, r * 1.45, r * 0.62);
    brow.rotation.z = HALF;
    brow.visible = face.brows.size > 0.004;
    this.face.add(root);
    this.eyes.push({ root, ball, lid, lower, brow, size: face.eyes.size, side });
  }
}
