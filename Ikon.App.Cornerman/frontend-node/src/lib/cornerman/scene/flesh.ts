import * as THREE from 'three';

const HITS = 3;

/** What moves the soft skin of one creature. The same numbers bend the shape and its shadow. */
export class Wobble {
  readonly uniforms = {
    uTurn: { value: new THREE.Matrix3() },
    uPivot: { value: new THREE.Vector3(0, 1, 0) },
    uSlosh: { value: new THREE.Vector3() },
    uSwell: { value: 0 },
    /** Where something has hit: the place, and the seconds since. */
    uHits: { value: Array.from({ length: HITS }, () => new THREE.Vector4(0, 0, 0, 9)) },
    uPowers: { value: Array.from({ length: HITS }, () => 0) },
  };
  private next = 0;
  private readonly speed = new THREE.Vector3();

  /** Something hits the skin at a place of the body. */
  hit(at: THREE.Vector3, power: number) {
    this.uniforms.uHits.value[this.next].set(at.x, at.y, at.z, 0);
    this.uniforms.uPowers.value[this.next] = power;
    this.next = (this.next + 1) % HITS;
  }

  /** pull: how the body speeds up, in its own directions. The flesh stays behind and swings back. */
  update(dt: number, pull: THREE.Vector3) {
    for (const hit of this.uniforms.uHits.value) hit.w += dt;
    const slosh = this.uniforms.uSlosh.value;
    // Two half steps, because the spring is stiff
    for (let i = 0; i < 2; i++) {
      this.speed.addScaledVector(slosh, -210 * dt * 0.5).multiplyScalar(Math.exp(-dt * 2.6)).addScaledVector(pull, -dt * 0.5);
      slosh.addScaledVector(this.speed, dt * 0.5).clampLength(0, 0.2);
    }
  }
}

const TOP = /* glsl */ `
attribute float aHead;
attribute float aSoft;
attribute vec3 aAt;
attribute vec3 aOut;
uniform mat3 uTurn;
uniform vec3 uPivot;
uniform vec3 uSlosh;
uniform float uSwell;
uniform vec4 uHits[${HITS}];
uniform float uPowers[${HITS}];
// A belt and wool move with the skin under them, so the wobble is that of the place aAt with its normal aOut
void wobble(inout vec3 p, inout vec3 n) {
  p += uSlosh * aSoft + aOut * uSwell * aSoft;
  for (int i = 0; i < ${HITS}; i++) {
    float age = uHits[i].w;
    if (age > 1.6) continue;
    vec3 to = aAt - uHits[i].xyz;
    float d = length(to);
    float dent = -0.3 * exp(-d * d * 3.4) * exp(-age * 7.0) * cos(age * 20.0);
    float wave = sin(d * 8.5 - age * 25.0) * exp(-d * 1.1) * exp(-age * 3.4) * smoothstep(0.0, 0.06, age);
    p += aOut * (dent + wave * 0.075) * uPowers[i];
    n = normalize(n - (to / max(d, 0.05)) * cos(d * 8.5 - age * 25.0) * exp(-d * 1.1) * exp(-age * 3.4) * 0.6 * uPowers[i]);
  }
  p = mix(p, uPivot + uTurn * (p - uPivot), aHead);
  n = normalize(mix(n, uTurn * n, aHead));
}
`;

function bend(shader: THREE.WebGLProgramParametersWithUniforms, wobble: Wobble) {
  Object.assign(shader.uniforms, wobble.uniforms);
  shader.vertexShader = shader.vertexShader.replace('#include <common>', `#include <common>\n${TOP}`);
}

/** Smooth, slightly shiny skin that light goes a little way into, as with a rubber toy. */
export function fleshy(wobble: Wobble, options: THREE.MeshPhysicalMaterialParameters = {}): THREE.MeshPhysicalMaterial {
  const material = new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.5, clearcoat: 0.35, clearcoatRoughness: 0.42, ...options });
  material.onBeforeCompile = (shader) => {
    bend(shader, wobble);
    shader.vertexShader = shader.vertexShader
      .replace('#include <beginnormal_vertex>', '#include <beginnormal_vertex>\nvec3 softPlace = position;\nwobble(softPlace, objectNormal);')
      .replace('#include <begin_vertex>', 'vec3 transformed = softPlace;');
    shader.fragmentShader = shader.fragmentShader.replace('#include <opaque_fragment>', `${GLOW}\n#include <opaque_fragment>`);
  };
  material.customProgramCacheKey = () => 'fleshy';
  return material;
}

/** The same light in the skin for limbs and other plain shapes. */
export function rubber(options: THREE.MeshPhysicalMaterialParameters = {}): THREE.MeshPhysicalMaterial {
  const material = new THREE.MeshPhysicalMaterial({ roughness: 0.5, clearcoat: 0.35, clearcoatRoughness: 0.42, ...options });
  material.onBeforeCompile = (shader) => {
    shader.fragmentShader = shader.fragmentShader.replace('#include <opaque_fragment>', `${GLOW}\n#include <opaque_fragment>`);
  };
  material.customProgramCacheKey = () => 'rubber';
  return material;
}

// Light comes back out of the thin parts at the edge, warmer than it went in
const GLOW = /* glsl */ `
{
  float rim = 1.0 - clamp(dot(normalize(vViewPosition), normal), 0.0, 1.0);
  vec3 inside = diffuseColor.rgb * diffuseColor.rgb;
  outgoingLight += (diffuseColor.rgb * vec3(1.0, 0.72, 0.7) + inside * 0.4) * pow(rim, 2.6) * 0.24;
  outgoingLight += inside * 0.09;
}`;

/** The shadow has to wobble too. */
export function fleshyShadow(wobble: Wobble): THREE.MeshDepthMaterial {
  const material = new THREE.MeshDepthMaterial({ depthPacking: THREE.RGBADepthPacking });
  material.onBeforeCompile = (shader) => {
    bend(shader, wobble);
    shader.vertexShader = shader.vertexShader.replace('#include <begin_vertex>', 'vec3 softPlace = position;\nvec3 softNormal = normal;\nwobble(softPlace, softNormal);\nvec3 transformed = softPlace;');
  };
  material.customProgramCacheKey = () => 'fleshy-shadow';
  return material;
}
