import * as THREE from 'three';
import { light, SKY_COLOR, TO_SUN, vec3 } from './air';
import type { City, Pt } from './city';
import { GROUND, WATER } from './look';

const TILE = 48; // cells of the height grid along one side of a piece of ground

/** The ground in pieces. Its streets, grass and quays are painted by the shader from the city's two maps, so their edges stay sharp under the wheels. */
export function ground(city: City): THREE.Group {
  const { cell, cols, rows } = city.file.ground;
  const texture = (canvas: HTMLCanvasElement) => {
    const t = new THREE.CanvasTexture(canvas);
    t.colorSpace = THREE.NoColorSpace;
    t.anisotropy = 4;
    return t;
  };
  const material = new THREE.MeshStandardMaterial({ roughness: 0.94 });
  const uniforms = { streetMap: { value: texture(city.streetMap) }, landMap: { value: texture(city.landMap) }, citySize: { value: new THREE.Vector2(city.width, city.height) } };
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, uniforms);
    shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nvarying vec2 vAt;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvAt = vec2(position.x, -position.z);');
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', `#include <common>
        varying vec2 vAt; uniform sampler2D streetMap; uniform sampler2D landMap; uniform vec2 citySize;
        float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
        float noise(vec2 p) { vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
          return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y); }
        // Stones in rows, each a little different; from far away only their middle colour is left
        float setts(vec2 p, float size) {
          p /= size; float row = floor(p.y); p.x += mod(row, 2.0) * 0.5;
          vec2 f = abs(fract(p) - 0.5); float soft = fwidth(p.y) + fwidth(p.x);
          float gap = smoothstep(0.40, 0.40 + max(0.08, soft), max(f.x, f.y));
          return mix((0.82 + 0.34 * hash(floor(p) + 0.5)) * (1.0 - gap * 0.45), 0.92, smoothstep(0.35, 1.1, soft));
        }`)
      .replace('#include <color_fragment>', `
        vec2 uv = vAt / citySize;
        vec4 street = texture2D(streetMap, uv); vec4 land = texture2D(landMap, uv);
        if (street.b > 0.5) discard;
        float px = max(fwidth(vAt.x), fwidth(vAt.y));
        float soft = clamp(px * 0.5, 0.02, 0.5);
        #define EDGE(v) smoothstep(0.5 - soft, 0.5 + soft, v)
        float road = EDGE(street.r); float stony = EDGE(street.g); float grass = EDGE(land.g) * (1.0 - road); float cycle = EDGE(land.b) * (1.0 - road);
        float wear = noise(vAt * 0.23) * 0.6 + noise(vAt * 1.7) * 0.4;
        float near = 1.0 - smoothstep(0.02, 0.22, px);
        vec3 slab = ${light(GROUND.paving)}; vec2 g = abs(fract(vAt / 0.9) - 0.5);
        slab *= 1.0 - 0.13 * near * smoothstep(0.47, 0.485, max(g.x, g.y));
        vec3 c = mix(slab, ${light(GROUND.setts)} * setts(vAt, 0.17) * 1.12, stony);
        vec3 tar = ${light(GROUND.asphalt)} * (0.94 + 0.16 * noise(vAt * 9.0) * near);
        c = mix(c, mix(tar, ${light(GROUND.roadSetts)} * setts(vAt.yx, 0.16) * 1.1, stony), road);
        c = mix(c, ${light(GROUND.cycle)}, cycle);
        vec3 lawn = mix(${light(GROUND.grass)}, ${light(GROUND.grassLight)}, noise(vAt * 0.11) * 0.75 + 0.25 * noise(vAt * 3.1) * near);
        c = mix(c, lawn * (0.9 + 0.2 * noise(vAt * 14.0) * near), grass);
        c *= 0.86 + 0.24 * wear;
        // The kerb is a pale line of stone, with a shadow at its foot on the side of the road
        float kerb = smoothstep(0.42 - soft * 0.3, 0.42 + soft * 0.3, street.r) * (1.0 - road) * (1.0 - grass);
        c = mix(c, ${light(GROUND.kerb)}, kerb * 0.8);
        c *= 1.0 - 0.3 * smoothstep(0.49, 0.53, street.r) * (1.0 - smoothstep(0.55, 0.66, street.r));
        c = mix(c, ${light(GROUND.kerb)} * 0.94, smoothstep(0.20, 0.24, street.b));
        // Less of the sky reaches the ground beside a wall
        c *= 1.0 - 0.3 * textureLod(landMap, uv, 2.0).r;
        diffuseColor.rgb = c;`);
  };

  const group = new THREE.Group();
  for (let r0 = 0; r0 < rows - 1; r0 += TILE) {
    for (let c0 = 0; c0 < cols - 1; c0 += TILE) {
      const nc = Math.min(TILE, cols - 1 - c0) + 1;
      const nr = Math.min(TILE, rows - 1 - r0) + 1;
      const positions = new Float32Array(nc * nr * 3);
      const normals = new Float32Array(nc * nr * 3);
      const index: number[] = [];
      const n = new THREE.Vector3();
      for (let r = 0; r < nr; r++) {
        for (let c = 0; c < nc; c++) {
          const i = r * nc + c;
          positions.set([(c0 + c) * cell, city.groundAt(c0 + c, r0 + r), -(r0 + r) * cell], i * 3);
          n.set(city.groundAt(Math.max(0, c0 + c - 1), r0 + r) - city.groundAt(c0 + c + 1, r0 + r), cell * 2, city.groundAt(c0 + c, r0 + r + 1) - city.groundAt(c0 + c, Math.max(0, r0 + r - 1))).normalize().toArray(normals, i * 3);
          // The same diagonal as in City.ground, so that wheels stand on what is drawn
          if (r < nr - 1 && c < nc - 1) index.push(i, i + 1, i + nc, i + 1, i + nc + 1, i + nc);
        }
      }
      const geometry = new THREE.BufferGeometry();
      geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));
      geometry.setAttribute('normal', new THREE.BufferAttribute(normals, 3));
      geometry.setIndex(index);
      const mesh = new THREE.Mesh(geometry, material);
      mesh.receiveShadow = true;
      group.add(mesh);
    }
  }
  return group;
}

/** The stone walls where the ground ends at the water, and the railings of the bridges. */
export function quays(city: City, material: THREE.Material): THREE.Group {
  const wall: number[] = [];
  const rail: number[] = [];
  const bridges = city.layer('bridges');
  const onBridge = (x: number, y: number) => bridges.some(([outline]) => inside(outline, x, y));
  const quad = (out: number[], a: Pt, b: Pt, a0: number, a1: number, b0: number, b1: number) =>
    out.push(a[0], a0, -a[1], b[0], b0, -b[1], b[0], b1, -b[1], a[0], a0, -a[1], b[0], b1, -b[1], a[0], a1, -a[1]);

  for (const shape of city.layer('water')) {
    for (const ring of shape) {
      ring.forEach((from, i) => {
        const to = ring[(i + 1) % ring.length];
        const long = Math.hypot(to[0] - from[0], to[1] - from[1]);
        const isEdge = (p: Pt) => p[0] < 1 || p[1] < 1 || p[0] > city.width - 1 || p[1] > city.height - 1;
        if (long < 0.05 || (isEdge(from) && isEdge(to))) return;
        const parts = Math.max(1, Math.round(long / 8));
        const at = (t: number): Pt => [from[0] + (to[0] - from[0]) * t, from[1] + (to[1] - from[1]) * t];
        const nx = (to[1] - from[1]) / long;
        const ny = -(to[0] - from[0]) / long;
        const mid = at(0.5);
        const bridge = onBridge(mid[0] + nx * 1.2, mid[1] + ny * 1.2) || onBridge(mid[0] - nx * 1.2, mid[1] - ny * 1.2);
        for (let k = 0; k < parts; k++) {
          const a = at(k / parts);
          const b = at((k + 1) / parts);
          const ha = city.ground(...a);
          const hb = city.ground(...b);
          quad(wall, a, b, bridge ? Math.max(-1, ha - 1.3) : -1.5, ha + 0.04, bridge ? Math.max(-1, hb - 1.3) : -1.5, hb + 0.04);
          if (bridge) for (const h of [0.45, 0.8, 1.1]) quad(rail, a, b, ha + h, ha + h + 0.06, hb + h, hb + h + 0.06);
        }
      });
    }
  }
  const group = new THREE.Group();
  for (const [data, color, casts] of [[wall, '#a5978a', false], [rail, '#4c6a63', true]] as const) {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(data, 3));
    g.computeVertexNormals();
    const own = (material as THREE.MeshStandardMaterial).clone();
    own.vertexColors = false;
    own.side = THREE.DoubleSide;
    own.color.set(color);
    const mesh = new THREE.Mesh(g, own);
    mesh.castShadow = casts;
    mesh.receiveShadow = true;
    group.add(mesh);
  }
  return group;
}

function inside(ring: Pt[], x: number, y: number) {
  let is = false;
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const [ax, ay] = ring[i];
    const [bx, by] = ring[j];
    if (ay > y !== by > y && x < ((bx - ax) * (y - ay)) / (by - ay) + ax) is = !is;
  }
  return is;
}

/** The sea: small waves that carry the colours of the sky, and the sun's road over them. */
export function water(city: City): THREE.Mesh<THREE.PlaneGeometry, THREE.ShaderMaterial> {
  const mesh = new THREE.Mesh(
    new THREE.PlaneGeometry(9000, 9000).rotateX(-Math.PI / 2),
    new THREE.ShaderMaterial({
      defines: { USE_FOG: '' },
      uniforms: { time: { value: 0 } },
      vertexShader: `
        varying vec3 at;
        #include <fog_pars_vertex>
        void main() {
          vec4 world = modelMatrix * vec4(position, 1.0); at = world.xyz;
          vec4 mvPosition = viewMatrix * world; gl_Position = projectionMatrix * mvPosition;
          #include <fog_vertex>
        }`,
      fragmentShader: `
        varying vec3 at; uniform float time;
        ${SKY_COLOR}
        #include <fog_pars_fragment>
        vec2 ripple(vec2 p, float s) {
          return vec2(skyNoise(p + vec2(0.1, 0.0)) - skyNoise(p - vec2(0.1, 0.0)), skyNoise(p + vec2(0.0, 0.1)) - skyNoise(p - vec2(0.0, 0.1))) * s;
        }
        void main() {
          vec3 view = at - cameraPosition; float far = length(view); view /= far;
          vec2 p = at.xz; vec2 wind = vec2(0.7, -0.4) * time;
          vec2 n = ripple(p * 0.16 + wind * 0.10, 0.9) + ripple(p * 0.55 - wind.yx * 0.3, 0.9) + ripple(p * 1.9 + wind * 0.8, 0.8) * (1.0 - smoothstep(30.0, 160.0, far));
          vec3 up = normalize(vec3(n.x * 1.3, 1.0, n.y * 1.3));
          vec3 back = reflect(view, up); back.y = abs(back.y);
          float glance = 0.05 + 0.95 * pow(1.0 - max(dot(-view, up), 0.0), 4.0);
          vec3 c = mix(mix(${light(WATER.shallow)}, ${light(WATER.deep)}, 0.55 + 0.45 * skyNoise(p * 0.03)), skyColor(back), clamp(glance, 0.0, 0.92));
          float shine = pow(max(dot(back, ${vec3(TO_SUN)}), 0.0), 260.0);
          c += vec3(1.0, 0.72, 0.4) * shine * 3.2;
          gl_FragColor = vec4(breathe(c, vAir), 1.0);
          #include <tonemapping_fragment>
          #include <colorspace_fragment>
        }`,
    }),
  );
  mesh.position.set(city.width / 2, 0, -city.height / 2);
  return mesh;
}
