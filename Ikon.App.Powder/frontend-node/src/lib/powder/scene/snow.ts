import * as THREE from 'three';
import type { Air } from '../colors';
import type { Mountain } from '../mountain';
import type { Slope } from '../rules/slope';
import type { Tracks } from './tracks';

const LONG = 60;
const BEFORE = -120;
const AFTER = 460;

/** Metres from the middle of the run, close together where people ride. */
function columnsFor(half: number): number[] {
  const side: number[] = [];
  let at = 0;
  let gap = 1;
  while (at < 640) {
    side.push(at);
    at += gap;
    if (at > half + 14) gap *= 1.16;
  }
  return [...side.slice(1).reverse().map((v) => -v), ...side];
}

/** The snow: the shape of the slope, the light on it and the grooves in it. */
export class SnowField {
  readonly group = new THREE.Group();
  private readonly material: THREE.MeshStandardMaterial;
  private readonly own = {
    uNoise: { value: null as THREE.Texture | null },
    uTracks: { value: null as THREE.Texture | null },
    uArea: { value: new THREE.Vector3() },
    uGlow: { value: new THREE.Color() },
    uGlowAmount: { value: 0 },
    uPlain: { value: 0 },
  };

  constructor(air: Air, noise: THREE.Texture, tracks: Tracks) {
    this.own.uNoise.value = noise;
    this.own.uTracks.value = tracks.picture.texture;
    this.own.uArea = tracks.area;
    this.material = air.into(new THREE.MeshStandardMaterial({ roughness: 0.82, metalness: 0 }), (shader) => {
      Object.assign(shader.uniforms, this.own);
      shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nattribute float off;\nvarying vec3 vPlace;\nvarying float vOff;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvPlace = position;\nvOff = off;');
      shader.fragmentShader = shader.fragmentShader
        .replace('#include <common>', `#include <common>\n${SNOW_PARS}`)
        .replace('#include <color_fragment>', SNOW_COLOR)
        .replace('#include <normal_fragment_maps>', SNOW_NORMAL)
        .replace('#include <opaque_fragment>', `${SNOW_LIGHT}\n#include <opaque_fragment>`);
    });
  }

  build(slope: Slope, mountain: Mountain) {
    this.clear();
    const { look } = mountain;
    this.material.color.set(look.snow);
    this.own.uGlow.value.set(look.glow);
    this.own.uGlowAmount.value = look.glowAmount;
    let widest = 0;
    for (let s = 0; s < slope.end; s += 20) widest = Math.max(widest, slope.half(s));
    const columns = columnsFor(widest);

    for (let from = BEFORE; from < slope.end + AFTER; from += LONG) {
      const isFar = from < -10 || from > slope.end;
      this.group.add(this.stretch(slope, columns, from, isFar ? 4 : 1));
    }
  }

  close() {
    this.clear();
    this.material.dispose();
  }

  private clear() {
    for (const child of [...this.group.children]) {
      this.group.remove(child);
      (child as THREE.Mesh).geometry.dispose();
    }
  }

  private stretch(slope: Slope, columns: number[], from: number, gap: number): THREE.Mesh {
    const rows = LONG / gap + 1;
    const wide = columns.length;
    const place = new Float32Array(rows * wide * 3);
    const normal = new Float32Array(rows * wide * 3);
    const off = new Float32Array(rows * wide);
    const up = new THREE.Vector3();
    for (let r = 0; r < rows; r++) {
      const s = from + r * gap;
      const middle = slope.center(s);
      const half = slope.half(s);
      for (let c = 0; c < wide; c++) {
        const i = r * wide + c;
        const x = middle + columns[c];
        const far = Math.max(0, Math.abs(columns[c]) - half);
        const e = 0.5 + far * 0.03;
        place.set([x, slope.terrain(x, s), -s], i * 3);
        up.set(slope.terrain(x - e, s) - slope.terrain(x + e, s), 2 * e, slope.terrain(x, s + e) - slope.terrain(x, s - e)).normalize();
        normal.set([up.x, up.y, up.z], i * 3);
        off[i] = Math.abs(columns[c]) - half;
      }
    }
    const index = new Uint32Array((rows - 1) * (wide - 1) * 6);
    let n = 0;
    for (let r = 0; r < rows - 1; r++) {
      for (let c = 0; c < wide - 1; c++) {
        const a = r * wide + c;
        index.set([a, a + 1, a + wide, a + wide, a + 1, a + wide + 1], n);
        n += 6;
      }
    }
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(place, 3));
    geometry.setAttribute('normal', new THREE.BufferAttribute(normal, 3));
    geometry.setAttribute('off', new THREE.BufferAttribute(off, 1));
    geometry.setIndex(new THREE.BufferAttribute(index, 1));
    const mesh = new THREE.Mesh(geometry, this.material);
    mesh.receiveShadow = true;
    return mesh;
  }
}

const SNOW_PARS = /* glsl */ `
varying vec3 vPlace;
varying float vOff;
uniform sampler2D uNoise;
uniform sampler2D uTracks;
uniform vec3 uArea;
uniform vec3 uGlow;
uniform float uGlowAmount;
vec4 gGroove;
float gNear;
float hash3(vec3 p) { p = fract(p * 0.3183 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
vec4 grooveAt(vec2 at) {
  vec2 uv = (at - uArea.xy) / uArea.z + 0.5;
  uv.y = 1.0 - uv.y;
  vec2 edge = smoothstep(vec2(0.5), vec2(0.44), abs(uv - 0.5));
  vec4 g = texture2D(uTracks, uv);
  return vec4(g.rgb, g.a * edge.x * edge.y);
}
`;

const SNOW_COLOR = /* glsl */ `
gGroove = grooveAt(vPlace.xz);
gNear = 1.0 / (1.0 + length(vAir) * 0.018);
float drift = texture2D(uNoise, vPlace.xz * 0.006).b;
diffuseColor.rgb *= 0.93 + 0.12 * drift;
// Pressed snow lets more of the shade through
diffuseColor.rgb = mix(diffuseColor.rgb, diffuseColor.rgb * mix(vec3(1.0), uShade, 0.45) * 0.86, gGroove.a * gGroove.b * 0.85);
`;

const SNOW_NORMAL = /* glsl */ `
vec3 worldUp = normalize((vec4(normal, 0.0) * viewMatrix).xyz);
vec2 ripple = (texture2D(uNoise, vPlace.xz * vec2(0.21, 0.07)).rg - 0.5) * 0.34 * gNear;
ripple += (texture2D(uNoise, vPlace.xz * 0.043).rg - 0.5) * 0.26;
ripple += (texture2D(uNoise, vPlace.xz * 1.3).rg - 0.5) * 0.2 * gNear * gNear;
ripple *= 1.0 - gGroove.a * gGroove.b * 0.5;
// The groove's wall, turned the way the groove runs
float e = uArea.z / 1024.0;
vec4 gR = grooveAt(vPlace.xz + vec2(e, 0.0));
vec4 gL = grooveAt(vPlace.xz - vec2(e, 0.0));
vec4 gD = grooveAt(vPlace.xz + vec2(0.0, e));
vec4 gU = grooveAt(vPlace.xz - vec2(0.0, e));
vec2 lean = vec2(gR.b * gR.a - gL.b * gL.a, gD.b * gD.a - gU.b * gU.a);
vec2 bank = vec2(gR.g * gR.a - gL.g * gL.a, gD.g * gD.a - gU.g * gU.a);
worldUp = normalize(worldUp + vec3(-ripple.x, 0.0, -ripple.y) + vec3(lean.x, 0.0, lean.y) * 0.75 - vec3(bank.x, 0.0, bank.y) * 0.6);
normal = normalize((viewMatrix * vec4(worldUp, 0.0)).xyz);
`;

const SNOW_LIGHT = /* glsl */ `
{
  // Crystals that catch the sun as the eye moves past
  float lit = clamp(dot(reflectedLight.directDiffuse, vec3(0.4)), 0.0, 1.0);
  float far = length(vAir);
  vec3 toEye = -normalize((vec4(vAir, 0.0) * viewMatrix).xyz);
  vec3 halfway = normalize(toEye + uSunDir);
  float glitter = 0.0;
  for (int i = 0; i < 2; i++) {
    float size = i == 0 ? 0.03 : 0.075;
    float reach = i == 0 ? 11.0 : 34.0;
    vec3 cell = floor(vPlace / size);
    vec3 facet = normalize(vec3(hash3(cell), hash3(cell + 7.1), hash3(cell + 13.7)) * 2.0 - 1.0 + vec3(0.0, 0.9, 0.0));
    vec2 inCell = fract(vPlace.xz / size) - 0.5;
    glitter += pow(max(dot(facet, halfway), 0.0), 220.0) * smoothstep(0.34, 0.08, length(inCell)) * smoothstep(reach, reach * 0.25, far);
  }
  outgoingLight += uSunColor * glitter * lit * 9.0;
  // Light that passes through the snow keeps the edge of a shadow warm
  float graze = pow(1.0 - max(dot(normal, normalize(-vAir)), 0.0), 3.0);
  outgoingLight += uSunColor * graze * lit * 0.14;
  if (uGlowAmount > 0.0) {
    float n = texture2D(uNoise, vPlace.xz * 0.011).b;
    float m = texture2D(uNoise, vPlace.xz * 0.037 + 0.3).a;
    float crack = smoothstep(0.045, 0.0, abs(n - 0.5 + (m - 0.5) * 0.16));
    float hot = smoothstep(3.0, 16.0, vOff) * uGlowAmount;
    float pulse = 0.8 + 0.2 * sin(uTime * 1.1 + n * 40.0);
    outgoingLight += uGlow * hot * (crack * 5.0 + smoothstep(0.16, 0.0, abs(n - 0.5 + (m - 0.5) * 0.16)) * 0.35) * pulse;
  }
}
`;
