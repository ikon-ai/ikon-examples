import * as THREE from 'three';

export const LIT = 3;

/** What lights up on one page. Each place is left, bottom, right and top as parts of the page. */
export interface Glow {
  rects: { value: THREE.Vector4[] };
  lit: { value: number[] };
  wave: { value: number[] };
  all: { value: number };
  dim: { value: number };
  time: { value: number };
  paper: { value: THREE.Color };
}

export function newGlow(paper: THREE.ColorRepresentation): Glow {
  return {
    rects: { value: Array.from({ length: LIT }, () => new THREE.Vector4(-1, -1, -1, -1)) },
    lit: { value: Array<number>(LIT).fill(0) },
    wave: { value: Array<number>(LIT).fill(0) },
    all: { value: 0 },
    dim: { value: 0 },
    time: { value: 0 },
    paper: { value: new THREE.Color(paper) },
  };
}

const HEAD = /* glsl */ `
#include <common>
uniform vec4 uRects[${LIT}];
uniform float uLit[${LIT}];
uniform float uWave[${LIT}];
uniform float uAll;
uniform float uDim;
uniform float uTime;
uniform vec3 uPaper;
vec3 signedGlow = vec3(0.0);
`;

const INK = /* glsl */ `
#include <metalnessmap_pars_fragment>
float inkAt(vec2 uv) {
  vec3 mark = texture2D(metalnessMap, uv).rgb;
  return smoothstep(0.02, 0.26, distance(texture2D(map, uv).rgb, uPaper)) * (1.0 - mark.r * (1.0 - mark.b));
}
`;

const BODY = /* glsl */ `
#include <map_fragment>
#ifdef USE_MAP
{
  float ink = inkAt(vMapUv);
  float lit = 0.0;
  float pool = 0.0;
  for (int i = 0; i < ${LIT}; i++) {
    vec4 r = uRects[i];
    vec2 soft = vec2(0.03, 0.022);
    vec2 inside = smoothstep(r.xy - soft, r.xy + soft * 0.4, vMapUv) * (1.0 - smoothstep(r.zw - soft * 0.4, r.zw + soft, vMapUv));
    float here = inside.x * inside.y;
    vec2 at = (vMapUv - r.xy) / max(r.zw - r.xy, vec2(0.001));
    // The light runs over the words as they are sung, from the first line down
    float way = (1.0 - at.y) * 0.82 + at.x * 0.18;
    float reached = 1.0 - smoothstep(uWave[i] * 1.25 - 0.18, uWave[i] * 1.25, way);
    lit = max(lit, here * uLit[i] * mix(0.25, 1.0, reached));
    pool = max(pool, here * uLit[i]);
  }
  float ripple = 0.6 + 0.4 * sin(vMapUv.y * 14.0 - vMapUv.x * 5.0 - uTime * 4.0);
  lit = max(lit, uAll * ripple);
  float shimmer = 0.86 + 0.14 * sin(vMapUv.x * 60.0 + vMapUv.y * 38.0 - uTime * 7.0);
  // The page gets dark, so that the ink that is lit stands out
  diffuseColor.rgb *= mix(vec3(1.0), vec3(0.12, 0.09, 0.3), uDim);
  float halo = 0.0;
  if (lit > 0.01) {
    for (int i = 0; i < 12; i++) {
      float a = float(i) * 2.39996;
      float r = 0.0035 + 0.0011 * float(i);
      halo += inkAt(vMapUv + vec2(cos(a), sin(a) * 0.714) * r) * (1.0 - float(i) / 14.0);
    }
    halo /= 6.5;
  }
  vec3 gold = vec3(1.0, 0.55, 0.08);
  diffuseColor.rgb = mix(diffuseColor.rgb, vec3(0.25, 0.1, 0.0), ink * lit * 0.95);
  signedGlow = gold * lit * shimmer * (ink * 1.35 + halo * 0.3) + vec3(1.0, 0.7, 0.4) * pool * 0.035;
}
#endif
`;

/** Paper that is printed on, with foil that shines and ink that can light up. */
export function paperMaterial(map: THREE.Texture, metal: THREE.Texture, glow: Glow, side: THREE.Side) {
  const material = new THREE.MeshStandardMaterial({ map, metalnessMap: metal, metalness: 1, roughness: 0.92, side });
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, { uRects: glow.rects, uLit: glow.lit, uWave: glow.wave, uAll: glow.all, uDim: glow.dim, uTime: glow.time, uPaper: glow.paper });
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', HEAD)
      .replace('#include <metalnessmap_pars_fragment>', INK)
      .replace('#include <map_fragment>', BODY)
      .replace('#include <metalnessmap_fragment>', '#include <metalnessmap_fragment>\nroughnessFactor = mix(roughnessFactor, 0.24, metalnessFactor);')
      .replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\ntotalEmissiveRadiance += signedGlow;');
  };
  return material;
}
