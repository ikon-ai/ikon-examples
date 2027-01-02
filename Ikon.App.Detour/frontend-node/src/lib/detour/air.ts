import * as THREE from 'three';
import { AIR, SKY, SUN } from './look';

/** From the ground towards the sun, in the scene. */
export const TO_SUN = new THREE.Vector3(Math.sin(SUN.turn) * Math.cos(SUN.high), Math.sin(SUN.high), -Math.cos(SUN.turn) * Math.cos(SUN.high));

/** A vector for a shader. */
export const vec3 = (v: { x: number; y: number; z: number }) => `vec3(${v.x.toFixed(5)}, ${v.y.toFixed(5)}, ${v.z.toFixed(5)})`;
/** A colour for a shader, as the light it is. */
export const light = (hex: string) => {
  const c = new THREE.Color(hex);
  return vec3({ x: c.r, y: c.g, z: c.b });
};

/** Three's fog with one more idea: the air between here and there glows when the sun is behind it. */
export function thickenAir() {
  THREE.ShaderChunk.fog_pars_vertex = '#ifdef USE_FOG\nvarying vec3 vAir;\n#endif';
  THREE.ShaderChunk.fog_vertex = '#ifdef USE_FOG\nvAir = (vec4(mvPosition.xyz, 0.0) * viewMatrix).xyz;\n#endif';
  THREE.ShaderChunk.fog_pars_fragment = `#ifdef USE_FOG
    varying vec3 vAir;
    vec3 breathe(vec3 color, vec3 air) {
      float far = length(air);
      float sunny = pow(max(dot(air / max(far, 0.001), ${vec3(TO_SUN)}), 0.0), 5.0);
      float thick = 1.0 - exp(-max(far - ${AIR.near.toFixed(1)}, 0.0) / ${(AIR.far * 0.42).toFixed(1)});
      thick = clamp(thick * (0.92 + sunny * 0.35) + sunny * 0.10 * smoothstep(15.0, 220.0, far), 0.0, 1.0);
      return mix(color, mix(${light(AIR.color)}, ${light(AIR.sunny)}, sunny), thick);
    }
    #endif`;
  THREE.ShaderChunk.fog_fragment = '';
  // The air is part of the light, so it comes before the picture's tones are set
  if (!THREE.ShaderChunk.opaque_fragment.includes('breathe')) THREE.ShaderChunk.opaque_fragment += '\n#ifdef USE_FOG\ngl_FragColor.rgb = breathe(gl_FragColor.rgb, vAir);\n#endif';
}

export const SKY_COLOR = `
  float skyHash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
  float skyNoise(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(skyHash(i), skyHash(i + vec2(1.0, 0.0)), f.x), mix(skyHash(i + vec2(0.0, 1.0)), skyHash(i + vec2(1.0, 1.0)), f.x), f.y);
  }
  vec3 skyColor(vec3 d) {
    float h = max(d.y, 0.0);
    float sunny = max(dot(d, ${vec3(TO_SUN)}), 0.0);
    vec3 c = mix(${light(SKY.horizon)}, ${light(SKY.low)}, smoothstep(0.0, 0.10, h));
    c = mix(c, ${light(SKY.middle)}, smoothstep(0.06, 0.32, h));
    c = mix(c, ${light(SKY.top)}, smoothstep(0.25, 0.85, h));
    c = mix(c, ${light(SKY.glow)}, pow(sunny, 6.0) * 0.55);
    return c + vec3(1.0, 0.72, 0.42) * pow(sunny, 90.0) * 0.5;
  }`;

export function sky(): THREE.Mesh {
  const mesh = new THREE.Mesh(
    new THREE.SphereGeometry(4000, 32, 24),
    new THREE.ShaderMaterial({
      side: THREE.BackSide,
      depthWrite: false,
      uniforms: { time: { value: 0 } },
      vertexShader: 'varying vec3 dir; void main() { dir = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
      fragmentShader: `
        varying vec3 dir; uniform float time;
        ${SKY_COLOR}
        void main() {
          vec3 d = normalize(dir);
          vec3 c = skyColor(d);
          float sunny = max(dot(d, ${vec3(TO_SUN)}), 0.0);
          if (d.y > 0.01) {
            vec2 p = d.xz / (d.y + 0.16) * vec2(1.1, 2.2) + vec2(time * 0.004, 0.0);
            float n = skyNoise(p * 1.3) * 0.5 + skyNoise(p * 2.9 + 7.0) * 0.28 + skyNoise(p * 6.3 + 3.0) * 0.14 + skyNoise(p * 13.0) * 0.08;
            float cloud = smoothstep(0.52, 0.78, n) * smoothstep(0.02, 0.2, d.y);
            vec3 lit = mix(vec3(0.94, 0.56, 0.50), vec3(1.0, 0.83, 0.62), pow(sunny, 2.0));
            c = mix(c, lit, cloud * 0.7);
          }
          c += vec3(1.0, 0.86, 0.6) * smoothstep(0.99935, 0.9996, sunny) * 3.0;
          gl_FragColor = vec4(c, 1.0);
          #include <tonemapping_fragment>
          #include <colorspace_fragment>
        }`,
    }),
  );
  mesh.frustumCulled = false;
  mesh.renderOrder = -1;
  return mesh;
}
