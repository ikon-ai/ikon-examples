import * as THREE from 'three';
import { PATTERNS, SURFACES, type Detail, type Finish } from '../finish';
import { D } from '../rules/lump';
import { Mesher } from './mesher';

/** The room behind everything: night, the glow of the furnace from below, and a few lamps out of focus. The glass bends the same picture. */
export const ROOM_GLSL = /* glsl */ `
  uniform float uTime;
  uniform float uAspect;
  vec3 room(vec2 uv) {
    vec2 p = vec2((uv.x - 0.5) * uAspect, uv.y - 0.5);
    vec3 night = mix(vec3(0.075, 0.062, 0.17), vec3(0.19, 0.11, 0.30), smoothstep(-0.55, 0.6, p.y + 0.25 * p.x * p.x));
    float furnace = exp(-3.2 * length(vec2(p.x * 0.55, p.y + 0.78)));
    vec3 col = night + vec3(1.0, 0.42, 0.10) * furnace * 0.95 + vec3(1.0, 0.75, 0.35) * furnace * furnace * 0.5;
    // Lamps far back in the workshop, out of focus, up and to the sides where they stay clear of the glass
    for (int i = 0; i < 5; i++) {
      float f = float(i);
      float side = mod(f, 2.0) < 0.5 ? -1.0 : 1.0;
      vec2 c = vec2(side * (0.36 + 0.13 * f) * max(uAspect, 0.7), 0.4 - 0.11 * f + 0.05 * side);
      c += 0.015 * vec2(sin(uTime * 0.21 + f * 1.3), cos(uTime * 0.17 + f * 2.1));
      float r = 0.07 + 0.03 * fract(f * 0.618);
      float lamp = smoothstep(r, r * 0.2, length(p - c));
      vec3 hue = mix(vec3(1.0, 0.6, 0.25), vec3(0.4, 0.8, 0.9), step(2.5, f));
      col += hue * lamp * (0.07 + 0.02 * sin(uTime * 0.6 + f * 2.0));
    }
    return col;
  }
`;

const VERTEX = /* glsl */ `
  attribute float heat;
  varying vec3 vNormal;
  varying vec3 vView;
  varying vec3 vAt;
  varying vec3 vWorldNormal;
  varying float vHeat;
  void main() {
    vec4 world = modelMatrix * vec4(position, 1.0);
    vec4 seen = viewMatrix * world;
    vNormal = normalize(normalMatrix * normal);
    vWorldNormal = normalize(mat3(modelMatrix) * normal);
    vView = -seen.xyz;
    vAt = position;
    vHeat = heat;
    gl_Position = projectionMatrix * seen;
  }
`;

const FRAGMENT = /* glsl */ `
  precision highp float;
  ${ROOM_GLSL}
  uniform vec2 uSize;
  uniform vec3 uColor;
  uniform vec3 uSecond;
  uniform int uPattern;
  uniform int uSurface;
  uniform float uScale;
  uniform float uHot;
  uniform float uFlash;
  varying vec3 vNormal;
  varying vec3 vView;
  varying vec3 vAt;
  varying vec3 vWorldNormal;
  varying float vHeat;

  float hash(vec3 p) {
    p = fract(p * 0.3183099 + 0.1);
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
  }
  float noise(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
               mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
  }
  // How much of the second colour there is at a place in the glass
  float pattern(vec3 p) {
    float fine = mix(3.0, 12.0, uScale);
    if (uPattern == 1) {
      vec3 q = p * fine * 0.8;
      vec3 cell = floor(q);
      float near = 1.0;
      for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) {
        vec3 c = cell + vec3(x, y, z);
        vec3 dot3 = c + 0.25 + 0.5 * vec3(hash(c), hash(c + 7.1), hash(c + 13.7));
        near = min(near, length(q - dot3));
      }
      return smoothstep(0.34, 0.26, near);
    }
    if (uPattern == 2) return smoothstep(0.1, 0.25, sin(p.x * fine * 2.2 + p.y * 0.6));
    if (uPattern == 3) return smoothstep(-0.15, 0.15, sin(atan(p.z, p.x) * 3.0 + p.y * fine * 1.3 + 2.5 * noise(p * 2.0)));
    if (uPattern == 4) return smoothstep(0.62, 0.72, noise(p * fine * 3.0));
    if (uPattern == 5) return smoothstep(-0.35, 0.35, p.y + 0.25 * (noise(p * 4.0) - 0.5));
    if (uPattern == 6) return smoothstep(0.0, 0.08, sin(p.y * fine * 2.2));
    return 0.0;
  }

  void main() {
    vec3 n = normalize(vNormal);
    vec3 v = normalize(vView);
    float facing = max(dot(n, v), 0.0);
    float edge = pow(1.0 - facing, 3.0);
    vec3 tint = mix(uColor, uSecond, pattern(vAt));

    // What is behind, bent by the glass and coloured by it
    vec2 uv = gl_FragCoord.xy / uSize;
    float clear = uSurface == 0 ? 0.5 : uSurface == 2 ? 0.4 : uSurface == 1 ? 0.2 : 0.08;
    vec3 behind = room(uv - n.xy * 0.1 * facing) * mix(vec3(1.0), tint, 0.75) * 1.5;

    vec3 lamp = normalize(vec3(-0.45, 0.8, 0.6));
    vec3 fill = normalize(vec3(0.7, 0.2, 0.5));
    float lit = dot(n, lamp) * 0.5 + 0.5;
    vec3 body = tint * (0.3 + 0.78 * lit * lit) + tint * tint * 0.25;
    vec3 col = mix(body, behind + tint * 0.22, clear);

    // The furnace below paints every underside orange, and the cool room rims the rest
    col += vec3(1.0, 0.45, 0.12) * smoothstep(0.1, -0.9, vWorldNormal.y) * 0.32;
    col += vec3(0.62, 0.72, 1.0) * edge * 0.42;

    if (uSurface == 2) col += (0.5 + 0.5 * cos(6.2831 * (edge * 1.4 + facing * 0.6 + vec3(0.0, 0.33, 0.67)))) * 0.2 * (0.3 + edge);

    // Glass that is still soft shines from inside, most where a hand has just been
    float hot = uHot * (0.42 + 0.58 * vHeat);
    vec3 ember = mix(vec3(1.0, 0.36, 0.06), vec3(1.0, 0.86, 0.48), clamp(vHeat * 0.85 + facing * 0.3, 0.0, 1.0));
    col = mix(col, col * 0.45 + ember * (0.5 + 0.55 * facing), hot * 0.72);

    float tight = uSurface == 1 ? 14.0 : 110.0;
    float shine = uSurface == 1 ? 0.22 : 1.0;
    col += vec3(1.0, 0.97, 0.9) * pow(max(dot(n, normalize(lamp + v)), 0.0), tight) * shine;
    col += vec3(0.7, 0.85, 1.0) * pow(max(dot(n, normalize(fill + v)), 0.0), tight * 0.5) * shine * 0.35;
    col += uFlash * vec3(1.0, 0.95, 0.85) * (0.25 + edge);

    gl_FragColor = vec4(col, 1.0);
  }
`;

/** The shaders here work in the colours of the screen, so a colour is taken as it is written. */
export const paint = (color: THREE.Color, hex: string) => color.setStyle(hex, THREE.LinearSRGBColorSpace);

export interface GlassTime {
  time: number;
  aspect: number;
  width: number;
  height: number;
}

function material(): THREE.ShaderMaterial {
  return new THREE.ShaderMaterial({
    vertexShader: VERTEX,
    fragmentShader: FRAGMENT,
    uniforms: {
      uTime: { value: 0 },
      uAspect: { value: 1 },
      uSize: { value: new THREE.Vector2(1, 1) },
      uColor: { value: paint(new THREE.Color(), '#FF8A3C') },
      uSecond: { value: paint(new THREE.Color(), '#FFD166') },
      uPattern: { value: 0 },
      uSurface: { value: 0 },
      uScale: { value: 0.5 },
      uHot: { value: 1 },
      uFlash: { value: 0 },
    },
  });
}

const RAW_COLOR = '#FF8A3C';
const UP = new THREE.Vector3(0, 1, 0);
const UNIT = new THREE.SphereGeometry(1, 20, 14);

/** The app's own small parts, each made of a few plain shapes and standing along +y. */
function shapeOf(kind: Detail['kind'], glass: THREE.Material): THREE.Object3D {
  const part = new THREE.Group();
  const add = (geometry: THREE.BufferGeometry, m: THREE.Material = glass) => {
    const mesh = new THREE.Mesh(geometry, m);
    part.add(mesh);
    return mesh;
  };
  if (kind === 'Knob') {
    add(new THREE.CylinderGeometry(0.035, 0.05, 0.07, 14)).position.y = 0.03;
    add(UNIT).scale.setScalar(0.075);
    part.children[1].position.y = 0.11;
  } else if (kind === 'Bead') {
    add(UNIT).scale.setScalar(0.05);
    part.children[0].position.y = 0.03;
  } else if (kind === 'Handle') {
    add(new THREE.TorusGeometry(0.14, 0.032, 10, 22, Math.PI)).position.y = -0.02;
  } else if (kind === 'Spout') {
    const spout = add(new THREE.CylinderGeometry(0.028, 0.06, 0.26, 14));
    spout.position.set(0, 0.1, 0);
    add(new THREE.TorusGeometry(0.03, 0.012, 8, 14)).position.y = 0.23;
    part.children[1].rotation.x = Math.PI / 2;
  } else if (kind === 'Foot') {
    add(UNIT).scale.set(0.09, 0.05, 0.11);
    part.children[0].position.y = 0.02;
  } else if (kind === 'Eye') {
    const white = add(UNIT, new THREE.MeshBasicMaterial({ color: '#FFF9EC' }));
    white.scale.set(0.062, 0.03, 0.062);
    white.position.y = 0.01;
    const pupil = add(UNIT, new THREE.MeshBasicMaterial({ color: '#1B1535' }));
    pupil.scale.set(0.03, 0.018, 0.03);
    pupil.position.set(0, 0.032, 0.008);
  } else if (kind === 'Leaf') {
    const leaf = add(UNIT);
    leaf.scale.set(0.06, 0.13, 0.022);
    leaf.position.y = 0.11;
    leaf.rotation.z = 0.35;
  } else {
    const ring = add(new THREE.TorusGeometry(0.1, 0.024, 10, 24));
    ring.rotation.x = Math.PI / 2;
    ring.position.y = 0.01;
  }
  return part;
}

/** One lump of glass in the picture: its skin, its colours and its small parts. */
export class GlassPiece {
  readonly group = new THREE.Group();
  private readonly mesher: Mesher;
  private readonly mesh: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly parts = new THREE.Group();
  private readonly partGlass: THREE.ShaderMaterial[] = [];
  private details: Detail[] = [];
  private flash = 0;
  /** Milliseconds the last skin took. */
  skinMs = 0;

  constructor(budget: number, private hot: number) {
    this.mesher = new Mesher(budget);
    const geometry = new THREE.BufferGeometry();
    this.mesh = new THREE.Mesh(geometry, material());
    this.mesh.frustumCulled = false;
    this.mesh.material.uniforms.uHot.value = hot;
    this.group.add(this.mesh, this.parts);
  }

  setFinish(finish: Finish, isNew: boolean) {
    const u = this.mesh.material.uniforms;
    paint(u.uColor.value as THREE.Color, finish.color);
    paint(u.uSecond.value as THREE.Color, finish.second);
    u.uPattern.value = Math.max(0, PATTERNS.indexOf(finish.pattern));
    u.uSurface.value = Math.max(0, SURFACES.indexOf(finish.surface));
    u.uScale.value = finish.scale;
    if (isNew) this.flash = 1;
    // Glass that has its colours glows less, so that they can be seen while it is still soft
    u.uHot.value = this.hot * (finish.color === RAW_COLOR ? 1 : 0.5);
    this.details = finish.details;
    for (const m of this.partGlass) m.dispose();
    this.partGlass.length = 0;
    this.parts.clear();
    for (const detail of finish.details) {
      const glass = material();
      paint(glass.uniforms.uColor.value as THREE.Color, detail.color);
      paint(glass.uniforms.uSecond.value as THREE.Color, detail.color);
      glass.uniforms.uHot.value = this.hot * 0.5;
      this.partGlass.push(glass);
      const part = shapeOf(detail.kind, glass);
      part.scale.setScalar(0.7 + detail.size * 0.9);
      this.parts.add(part);
    }
  }

  /** Draws the skin anew around the grains, and sets the small parts on theirs. */
  shape(x: ArrayLike<number>, y: ArrayLike<number>, z: ArrayLike<number>, heat: ArrayLike<number>, n: number) {
    const began = performance.now();
    const skin = this.mesher.build(x, y, z, heat, n);
    const geometry = this.mesh.geometry;
    const old = geometry.getAttribute('position') as THREE.BufferAttribute | undefined;
    if (!old || old.array !== skin.positions) {
      geometry.setAttribute('position', new THREE.BufferAttribute(skin.positions, 3).setUsage(THREE.DynamicDrawUsage));
      geometry.setAttribute('normal', new THREE.BufferAttribute(skin.normals, 3).setUsage(THREE.DynamicDrawUsage));
      geometry.setAttribute('heat', new THREE.BufferAttribute(skin.heats, 1).setUsage(THREE.DynamicDrawUsage));
    }
    for (const name of ['position', 'normal', 'heat']) {
      const attribute = geometry.getAttribute(name) as THREE.BufferAttribute;
      attribute.clearUpdateRanges();
      attribute.addUpdateRange(0, skin.count * attribute.itemSize);
      attribute.needsUpdate = true;
    }
    geometry.setDrawRange(0, skin.count);
    this.skinMs = performance.now() - began;

    const out = new THREE.Vector3();
    this.details.forEach((detail, k) => {
      const part = this.parts.children[k];
      const i = detail.grain;
      if (!part || i >= n) return;
      // A part points away from the glass around its grain
      let [cx, cy, cz, near] = [0, 0, 0, 0];
      for (let j = 0; j < n; j++) {
        const far = Math.hypot(x[j] - x[i], y[j] - y[i], z[j] - z[i]);
        if (j === i || far > 2.2 * D) continue;
        cx += x[j];
        cy += y[j];
        cz += z[j];
        near++;
      }
      out.set(x[i] - cx / Math.max(1, near), y[i] - cy / Math.max(1, near), z[i] - cz / Math.max(1, near));
      if (out.lengthSq() < 1e-6) out.set(0, 1, 0);
      out.normalize();
      part.position.set(x[i] + out.x * D * 0.55, y[i] + out.y * D * 0.55, z[i] + out.z * D * 0.55);
      part.quaternion.setFromUnitVectors(UP, out);
    });
  }

  frame(now: GlassTime, dt: number) {
    this.flash = Math.max(0, this.flash - dt * 1.4);
    for (const m of [this.mesh.material, ...this.partGlass]) {
      m.uniforms.uTime.value = now.time;
      m.uniforms.uAspect.value = now.aspect;
      (m.uniforms.uSize.value as THREE.Vector2).set(now.width, now.height);
      m.uniforms.uFlash.value = this.flash;
    }
  }

  setHot(hot: number) {
    this.hot = hot;
    this.mesh.material.uniforms.uHot.value = hot;
  }

  dispose() {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
    for (const m of this.partGlass) m.dispose();
  }
}
