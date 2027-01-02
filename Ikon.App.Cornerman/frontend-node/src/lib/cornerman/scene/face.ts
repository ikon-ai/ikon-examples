import * as THREE from 'three';
import type { Design } from './creatures';
import { rubber } from './flesh';
import { Shape } from './sculpt';

/** What a face shows. All go from 0 to 1, and smile, tilt and look also below 0. */
export interface Look {
  /** The jaw. */
  open: number;
  /** -1 sad to 1 happy. */
  smile: number;
  /** How wide the mouth is, 1 is at rest. */
  wide: number;
  tongue: number;
  /** Where the eyes look, to the side and up. */
  lookX: number;
  lookY: number;
  /** How far the lids are shut from above and from below. */
  lidTop: number;
  lidLow: number;
  brow: number;
  /** -1 worried to 1 angry. */
  tilt: number;
  /** The eyes turn in spirals. */
  dizzy: number;
}

const COLUMNS = 22;
const ROWS = 14;

/** Eyes, brows and a mouth on the front of a shape. */
export class Face {
  readonly group = new THREE.Group();
  private readonly eyes: { ball: THREE.Mesh<THREE.BufferGeometry, THREE.MeshPhysicalMaterial>; top: THREE.Object3D; low: THREE.Object3D; brow: THREE.Object3D; gaze: { value: THREE.Vector3 }; dizzy: { value: number }; side: number }[] = [];
  private readonly mouth: THREE.Mesh | null = null;
  private readonly lip: THREE.Mesh | null = null;
  private readonly teeth: THREE.Object3D[] = [];
  private readonly beak: THREE.Object3D | null = null;
  private readonly spin = { value: 0 };
  private readonly depth: Float32Array;
  private readonly size: number;

  constructor(private readonly design: Design, shape: Shape, lid: THREE.Color) {
    const { eyes, mouth } = design;
    const skin = rubber({ color: lid });
    for (const side of [-1, 1]) {
      const at = new THREE.Vector3(eyes.at[0] * side, eyes.at[1], eyes.at[2]);
      const gaze = { value: new THREE.Vector3(0, 0, 1) };
      const dizzy = { value: 0 };
      const ball = new THREE.Mesh(new THREE.SphereGeometry(eyes.size, 32, 24), eyeball(gaze, dizzy, this.spin, side));
      ball.position.copy(at);
      ball.castShadow = true;
      const half = new THREE.SphereGeometry(eyes.size * 1.09, 28, 14, 0, Math.PI * 2, 0, Math.PI / 2);
      const top = new THREE.Mesh(half, skin);
      const low = new THREE.Mesh(half, skin);
      top.position.copy(at);
      low.position.copy(at);
      const brow = new THREE.Mesh(new THREE.CapsuleGeometry(eyes.size * 0.17, eyes.size * 1.05, 6, 12), rubber({ color: design.brow }));
      brow.geometry.rotateZ(Math.PI / 2);
      const holder = new THREE.Group();
      holder.position.set(at.x, at.y, at.z);
      brow.position.set(0, eyes.size * 1.04, eyes.size * 0.6);
      holder.add(brow);
      this.group.add(ball, top, low, holder);
      this.eyes.push({ ball, top, low, brow: holder, gaze, dizzy, side });
    }

    // How far forward the skin is around the mouth, looked up instead of searched for in every frame
    this.size = mouth.wide * 1.7;
    this.depth = new Float32Array(25 * 25);
    for (let i = 0; i < 25; i++) for (let j = 0; j < 25; j++) this.depth[i * 25 + j] = shape.front(((j / 24) * 2 - 1) * this.size, mouth.y + ((i / 24) * 2 - 1) * this.size);

    if (mouth.kind === 'beak') {
      const horn = rubber({ color: mouth.lip });
      const [upper, lower] = [0.42, 0.34].map((long, i) => {
        const cone = new THREE.Mesh(new THREE.ConeGeometry(0.17, long, 20), horn);
        cone.geometry.translate(0, long / 2, 0).rotateX(Math.PI / 2);
        cone.geometry.scale(1, i ? 0.42 : 0.6, 1);
        cone.castShadow = true;
        return cone;
      });
      upper.position.set(0, mouth.y + 0.02, 0.26);
      lower.position.set(0, mouth.y - 0.05, 0.25);
      this.beak = lower;
      this.group.add(upper, lower);
      return;
    }

    const g = new THREE.BufferGeometry();
    const count = (COLUMNS + 1) * (ROWS + 1);
    g.setAttribute('position', new THREE.BufferAttribute(new Float32Array(count * 3), 3));
    g.setAttribute('color', new THREE.BufferAttribute(new Float32Array(count * 3), 3));
    const index: number[] = [];
    for (let i = 0; i < COLUMNS; i++) {
      for (let j = 0; j < ROWS; j++) {
        const n = i * (ROWS + 1) + j;
        index.push(n, n + 1, n + ROWS + 1, n + ROWS + 1, n + 1, n + ROWS + 2);
      }
    }
    g.setIndex(index);
    this.mouth = new THREE.Mesh(g, new THREE.MeshBasicMaterial({ vertexColors: true, side: THREE.DoubleSide, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -60 }));
    this.mouth.frustumCulled = false;

    const rim = new THREE.BufferGeometry();
    rim.setAttribute('position', new THREE.BufferAttribute(new Float32Array((COLUMNS * 2 + 1) * 7 * 3), 3));
    const ring: number[] = [];
    for (let i = 0; i < COLUMNS * 2; i++) {
      for (let j = 0; j < 6; j++) {
        const n = i * 7 + j;
        ring.push(n, n + 7, n + 1, n + 7, n + 8, n + 1);
      }
    }
    rim.setIndex(ring);
    this.lip = new THREE.Mesh(rim, rubber({ color: mouth.lip, side: THREE.DoubleSide }));
    this.lip.frustumCulled = false;
    this.group.add(this.mouth, this.lip);

    for (let i = 0; i < (mouth.teeth ?? 0); i++) {
      const tooth = new THREE.Mesh(new THREE.CapsuleGeometry(0.05, 0.04, 6, 12), rubber({ color: '#FFFBEF' }));
      tooth.scale.set(1.15, 1, 0.6);
      this.teeth.push(tooth);
      this.group.add(tooth);
    }
  }

  update(look: Look, dt: number) {
    this.spin.value += dt * 7;
    for (const { top, low, brow, gaze, dizzy, side } of this.eyes) {
      gaze.value.set(look.lookX * 0.75 - side * 0.05, look.lookY * 0.6, 1).normalize();
      dizzy.value = look.dizzy;
      top.rotation.set(THREE.MathUtils.lerp(-1.05, 0.28, look.lidTop), 0, side * look.tilt * 0.32);
      low.rotation.set(Math.PI + THREE.MathUtils.lerp(0.95, -0.12, look.lidLow), 0, 0);
      brow.position.y = this.design.eyes.at[1] + (look.brow - 0.3) * this.design.eyes.size * 0.42;
      brow.rotation.z = side * look.tilt * 0.55;
    }
    if (this.beak) {
      this.beak.rotation.x = look.open * 0.75;
      return;
    }
    this.shapeMouth(look);
  }

  private front(x: number, y: number): number {
    const u = THREE.MathUtils.clamp(((x / this.size + 1) / 2) * 24, 0, 23.999);
    const v = THREE.MathUtils.clamp((((y - this.design.mouth.y) / this.size + 1) / 2) * 24, 0, 23.999);
    const [i, j] = [Math.floor(v), Math.floor(u)];
    const [fv, fu] = [v - i, u - j];
    const d = this.depth;
    return (d[i * 25 + j] * (1 - fu) + d[i * 25 + j + 1] * fu) * (1 - fv) + (d[(i + 1) * 25 + j] * (1 - fu) + d[(i + 1) * 25 + j + 1] * fu) * fv;
  }

  private shapeMouth(look: Look) {
    const { wide, y: home } = this.design.mouth;
    const half = wide * (0.72 + 0.28 * look.wide) * (1 - look.open * 0.12);
    const line = (u: number) => home + look.smile * wide * 0.42 * (u * u - 0.35);
    const upper = (u: number) => line(u) + (0.012 + look.open * wide * 0.16) * Math.sqrt(Math.max(0, 1 - u * u));
    const lower = (u: number) => line(u) - (0.012 + look.open * wide * 0.85) * Math.max(0, 1 - Math.abs(u) ** 2.4) ** 0.6;
    const place = this.mouth!.geometry.getAttribute('position') as THREE.BufferAttribute;
    const color = this.mouth!.geometry.getAttribute('color') as THREE.BufferAttribute;
    const tall = Math.max(0.001, upper(0) - lower(0));
    for (let i = 0; i <= COLUMNS; i++) {
      const u = (i / COLUMNS) * 2 - 1;
      const [a, b] = [upper(u), lower(u)];
      for (let j = 0; j <= ROWS; j++) {
        const n = i * (ROWS + 1) + j;
        const y = THREE.MathUtils.lerp(a, b, j / ROWS);
        place.setXYZ(n, u * half, y, this.front(u * half, y) + 0.012 + look.open * 0.03);
        const deep = (upper(0) - y) / tall;
        // The edge of the tongue is soft, because the net of points is coarse
        const inside = (0.62 + look.tongue * 0.25 - Math.hypot(u * 1.25, (1 - deep) * 1.5)) / 0.2 + 0.5;
        const pink = look.open > 0.15 ? THREE.MathUtils.smoothstep(inside, 0, 1) : 0;
        color.setXYZ(n, 0.13 + 0.79 * pink, 0.012 + 0.188 * pink, 0.03 + 0.24 * pink);
      }
    }
    place.needsUpdate = color.needsUpdate = true;

    const rim = this.lip!.geometry.getAttribute('position') as THREE.BufferAttribute;
    const steps = COLUMNS * 2;
    const at = (k: number): [number, number] => {
      const t = ((k + steps) % steps) / COLUMNS;
      const u = t <= 1 ? t * 2 - 1 : 1 - (t - 1) * 2;
      return [u * half, t <= 1 ? upper(u) : lower(u)];
    };
    const thick = 0.02 + wide * 0.02;
    for (let i = 0; i <= steps; i++) {
      const [x, y] = at(i);
      const [ax, ay] = at(i - 1);
      const [bx, by] = at(i + 1);
      const long = Math.hypot(bx - ax, by - ay) || 1;
      const [nx, ny] = [-(by - ay) / long, (bx - ax) / long];
      const z = this.front(x, y);
      for (let j = 0; j <= 6; j++) {
        const turn = (j / 6) * Math.PI * 2;
        const s = Math.cos(turn) * thick;
        rim.setXYZ(i * 7 + j, x + nx * s, y + ny * s, z + 0.012 + Math.sin(turn) * thick * 0.7);
      }
    }
    rim.needsUpdate = true;
    this.lip!.geometry.computeVertexNormals();

    this.teeth.forEach((tooth, i) => {
      const u = i ? 0.42 : -0.42;
      const y = lower(u) + 0.03;
      tooth.position.set(u * half, y, this.front(u * half, y) + 0.02);
      tooth.visible = look.open > 0.12;
    });
  }
}

/** An eye that is one ball: the pupil, its light and the spirals are painted by the shader. */
function eyeball(gaze: { value: THREE.Vector3 }, dizzy: { value: number }, spin: { value: number }, side: number) {
  const material = new THREE.MeshPhysicalMaterial({ color: '#fffdf8', roughness: 0.16, clearcoat: 1, clearcoatRoughness: 0.06 });
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, { uGaze: gaze, uDizzy: dizzy, uSpin: spin, uSide: { value: side } });
    shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vBall;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvBall = normalize(position);');
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', '#include <common>\nvarying vec3 vBall;\nuniform vec3 uGaze;\nuniform float uDizzy;\nuniform float uSpin;\nuniform float uSide;')
      .replace(
        '#include <color_fragment>',
        `#include <color_fragment>
        vec3 ball = normalize(vBall);
        float off = acos(clamp(dot(ball, uGaze), -1.0, 1.0));
        float soft = fwidth(off) * 1.2;
        diffuseColor.rgb = mix(vec3(0.055, 0.02, 0.07), diffuseColor.rgb, smoothstep(0.66 - soft, 0.66 + soft, off));
        diffuseColor.rgb = mix(diffuseColor.rgb, vec3(0.32, 0.13, 0.3), (1.0 - smoothstep(0.3, 0.64, off)) * smoothstep(0.1, -0.6, dot(ball - uGaze, vec3(0.0, 1.0, 0.0)) - 0.05) * 0.6);
        vec3 ux = normalize(cross(vec3(0.0, 1.0, 0.0), uGaze));
        float turn = atan(dot(ball, cross(uGaze, ux)), dot(ball, ux));
        float swirl = sin(off * 13.0 + turn * uSide - uSpin * uSide);
        diffuseColor.rgb = mix(diffuseColor.rgb, mix(vec3(0.2, 0.06, 0.25), vec3(1.0, 0.98, 0.94), smoothstep(-0.25, 0.25, swirl)), uDizzy);`,
      )
      .replace(
        '#include <opaque_fragment>',
        `vec3 star = normalize(uGaze + vec3(0.26, 0.3, 0.0));
        float shine = smoothstep(0.21, 0.17, acos(clamp(dot(ball, star), -1.0, 1.0))) + 0.75 * smoothstep(0.1, 0.07, acos(clamp(dot(ball, normalize(uGaze + vec3(-0.24, -0.2, 0.0))), -1.0, 1.0)));
        outgoingLight = mix(outgoingLight, vec3(1.35), clamp(shine, 0.0, 1.0) * (1.0 - uDizzy));
        #include <opaque_fragment>`,
      );
  };
  material.customProgramCacheKey = () => 'eyeball';
  return material;
}
