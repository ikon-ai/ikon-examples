import * as THREE from 'three';
import type { Mountain } from './mountain';

// The same colours as Colors in PowderApp.View.cs
export const RIDER_COLORS = ['#e8215b', '#1f8fe0', '#f5a300', '#12a67c', '#8b4de8', '#ff6b35', '#17b8c4', '#d43bb5', '#6b9e1f', '#4a5ae0'];
export const riderColor = (index: number) => RIDER_COLORS[index % RIDER_COLORS.length];

/** The light and air of a mountain, shared by everything that is drawn. */
export class Air {
  readonly uniforms = {
    uSunDir: { value: new THREE.Vector3(0, 1, 0) },
    uSunColor: { value: new THREE.Color() },
    uHorizon: { value: new THREE.Color() },
    uShade: { value: new THREE.Color() },
    uHaze: { value: 0 },
    /** Seconds on the mountain. They go slower during a big jump. */
    uTime: { value: 0 },
  };
  sky = new THREE.Color();
  light = 1;

  set({ look }: Mountain) {
    const u = this.uniforms;
    const up = THREE.MathUtils.degToRad(look.sunHeight);
    const side = THREE.MathUtils.degToRad(look.sunSide);
    u.uSunDir.value.set(Math.sin(side) * Math.cos(up), Math.sin(up), -Math.cos(side) * Math.cos(up));
    u.uSunColor.value.set(look.sun);
    u.uHorizon.value.set(look.horizon);
    u.uShade.value.set(look.shade);
    u.uHaze.value = 0.00006 + look.haze * look.haze * 0.0022;
    this.sky.set(look.sky);
    this.light = look.light;
  }

  /** Puts a material into the air: far things fade into the haze, which glows towards the sun. */
  into<T extends THREE.Material>(material: T, change?: (shader: THREE.WebGLProgramParametersWithUniforms) => void): T {
    material.onBeforeCompile = (shader) => {
      Object.assign(shader.uniforms, this.uniforms);
      shader.vertexShader = shader.vertexShader
        .replace('#include <fog_pars_vertex>', 'varying vec3 vAir;')
        .replace('#include <fog_vertex>', 'vAir = mvPosition.xyz;');
      shader.fragmentShader = shader.fragmentShader.replace('#include <fog_pars_fragment>', AIR).replace('#include <fog_fragment>', 'gl_FragColor.rgb = throughAir(gl_FragColor.rgb, (vec4(vAir, 0.0) * viewMatrix).xyz);');
      change?.(shader);
    };
    return material;
  }
}

export const AIR = /* glsl */ `
varying vec3 vAir;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uHorizon;
uniform vec3 uShade;
uniform float uHaze;
uniform float uTime;
vec3 throughAir(vec3 color, vec3 way) {
  float far = length(way);
  vec3 dir = way / max(far, 0.001);
  float low = clamp(exp(-way.y / 220.0), 0.45, 2.6);
  float haze = 1.0 - exp(-far * uHaze * low);
  float toSun = max(dot(dir, uSunDir), 0.0);
  vec3 air = mix(uHorizon, uSunColor * 1.5, pow(toSun, 5.0) * 0.55 + pow(toSun, 40.0) * 0.35);
  return mix(color, air, haze);
}
`;
