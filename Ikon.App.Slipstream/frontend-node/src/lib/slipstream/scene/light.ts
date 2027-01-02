import * as THREE from 'three';
import type { Track } from '../track';

/** What the shaders share: the time, the sun, the lamps along the road and the headlights of the cars. */
export class Light {
  readonly uniforms = {
    uTime: { value: 0 },
    uNoise: { value: null as THREE.Texture | null },
    uSunDir: { value: new THREE.Vector3(0, 1, 0) },
    uLamp: { value: new THREE.Color() },
    /** Metres between two lamps, or 0 without lamps. */
    uLampGap: { value: 0 },
    uCars: { value: Array.from({ length: 8 }, () => new THREE.Vector4()) },
    uCarWays: { value: Array.from({ length: 8 }, () => new THREE.Vector2()) },
    /** 0 by day to 1 at night. */
    uNight: { value: 0 },
    uMirror: { value: null as THREE.Texture | null },
    uMirrorMatrix: { value: new THREE.Matrix4() },
    uMirrorOn: { value: 0 },
  };

  set(track: Track) {
    const { sky, lamps } = track;
    const u = this.uniforms;
    const up = THREE.MathUtils.degToRad(sky.sunHeight);
    const side = THREE.MathUtils.degToRad(sky.sunSide);
    u.uSunDir.value.set(Math.sin(side) * Math.cos(up), Math.sin(up), Math.cos(side) * Math.cos(up));
    u.uLamp.value.set(lamps.color);
    u.uLampGap.value = lamps.amount > 0.02 ? 46 - 22 * lamps.amount : 0;
    u.uNight.value = THREE.MathUtils.smoothstep(1 - sky.light, 0.2, 0.6);
  }
}

/** Lamps and headlights falling on something flat, for shaders that know their place along the road. */
export const LAMPLIGHT = /* glsl */ `
uniform vec3 uLamp;
uniform float uLampGap;
uniform vec4 uCars[8];
uniform vec2 uCarWays[8];
uniform float uNight;
vec3 lampLight(vec3 at, float along, float across, float reach) {
  vec3 light = vec3(0.0);
  if (uLampGap > 0.0) {
    float k = floor(along / uLampGap + 0.5);
    float side = mod(k, 2.0) < 0.5 ? 1.0 : -1.0;
    vec2 off = vec2(along - k * uLampGap, across - side * reach * 0.55);
    light += uLamp * 2.1 * exp(-dot(off, off) / 95.0) * (0.25 + uNight);
  }
  if (uNight > 0.02) {
    for (int i = 0; i < 8; i++) {
      vec2 to = at.xz - uCars[i].xz;
      float ahead = dot(to, uCarWays[i]);
      if (ahead < 1.0 || ahead > 46.0 || abs(at.y - uCars[i].y) > 3.0) continue;
      float wide = dot(to, vec2(-uCarWays[i].y, uCarWays[i].x)) / (1.0 + ahead * 0.24);
      light += vec3(1.0, 0.93, 0.78) * 2.6 * uNight * exp(-wide * wide) * smoothstep(46.0, 6.0, ahead) * smoothstep(1.0, 4.0, ahead);
    }
  }
  return light;
}`;

/** Adds to a standard material: code at the top of both shaders and pieces after the named chunks of three.js. */
export function extend(material: THREE.MeshStandardMaterial, uniforms: Record<string, THREE.IUniform>, parts: { vertexTop?: string; vertex?: string; top?: string; chunks: Record<string, string> }) {
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, uniforms);
    shader.vertexShader = `${parts.vertexTop ?? ''}\n` + shader.vertexShader.replace('#include <fog_vertex>', `#include <fog_vertex>\n${parts.vertex ?? ''}`);
    shader.fragmentShader = `${parts.top ?? ''}\n` + shader.fragmentShader;
    for (const [chunk, code] of Object.entries(parts.chunks)) shader.fragmentShader = shader.fragmentShader.replace(`#include <${chunk}>`, `#include <${chunk}>\n${code}`);
  };
  const key = JSON.stringify(parts);
  material.customProgramCacheKey = () => key;
}

/** World position in the vertex shader, for things that may be instanced. */
export const WORLD = /* glsl */ `
{
  vec4 place = vec4(transformed, 1.0);
  #ifdef USE_INSTANCING
    place = instanceMatrix * place;
  #endif
  vWorld = (modelMatrix * place).xyz;
}`;
