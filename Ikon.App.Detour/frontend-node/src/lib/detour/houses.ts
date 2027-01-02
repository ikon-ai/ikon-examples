import * as THREE from 'three';
import { SKY_COLOR } from './air';
import type { City, House, Pt } from './city';
import { ROOFS, WALLS } from './look';

const TILE = 300;
const WINDOW = 2.9; // metres from one window to the next

interface Heap {
  walls: number[];
  wallColors: number[];
  facade: number[];
  roofs: number[];
  roofColors: number[];
}

const area = (ring: Pt[]) => ring.reduce((sum, [x, y], i) => sum + x * ring[(i + 1) % ring.length][1] - ring[(i + 1) % ring.length][0] * y, 0) / 2;
const chance = (seed: number, salt: number) => {
  const v = Math.sin(seed * 12.9898 + salt * 78.233) * 43758.5453;
  return v - Math.floor(v);
};

/** Every corner moved inwards, as scripts/build_city.py has checked that it can be. */
function inset(ring: Pt[], d: number): Pt[] {
  return ring.map((b, i) => {
    const a = ring[(i + ring.length - 1) % ring.length];
    const c = ring[(i + 1) % ring.length];
    const l1 = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
    const l2 = Math.hypot(c[0] - b[0], c[1] - b[1]) || 1;
    const nx = -(b[1] - a[1]) / l1 - (c[1] - b[1]) / l2;
    const ny = (b[0] - a[0]) / l1 + (c[0] - b[0]) / l2;
    const k = 1 + ((b[1] - a[1]) * (c[1] - b[1]) + (b[0] - a[0]) * (c[0] - b[0])) / (l1 * l2);
    return [b[0] + (nx * d) / k, b[1] + (ny * d) / k];
  });
}

/** All houses, in pieces of a few streets each. The shader draws the windows. */
export function houses(city: City): THREE.Group {
  const heaps = new Map<string, Heap>();
  for (const house of city.houses) {
    if (house.high < 1) continue;
    const [x, y] = house.shape[0][0];
    const key = `${Math.floor(x / TILE)},${Math.floor(y / TILE)}`;
    const heap = heaps.get(key) ?? { walls: [], wallColors: [], facade: [], roofs: [], roofColors: [] };
    heaps.set(key, heap);
    raise(city, house, heap);
  }

  const plaster = facade();
  const metal = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.62, metalness: 0.08, side: THREE.DoubleSide });
  const group = new THREE.Group();
  for (const h of heaps.values()) {
    for (const [positions, colors, extra, material] of [[h.walls, h.wallColors, h.facade, plaster], [h.roofs, h.roofColors, null, metal]] as const) {
      const g = new THREE.BufferGeometry();
      g.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
      g.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
      if (extra) g.setAttribute('facade', new THREE.Float32BufferAttribute(extra, 4));
      g.computeVertexNormals();
      const mesh = new THREE.Mesh(g, material);
      mesh.castShadow = mesh.receiveShadow = true;
      group.add(mesh);
    }
  }
  return group;
}

function raise(city: City, house: House, heap: Heap) {
  const { seed, high, shape } = house;
  const outer = shape[0];
  const base = Math.min(...outer.map(([x, y]) => city.ground(x, y)));
  const top = base + high;
  const wall = new THREE.Color(high < 4.5 ? '#c9b9a4' : WALLS[Math.floor(chance(seed, 1) * WALLS.length)]).offsetHSL(0, 0, (chance(seed, 2) - 0.5) * 0.06);
  const roof = new THREE.Color(ROOFS[Math.floor(chance(seed, 3) * ROOFS.length)]);

  for (const ring of shape) {
    ring.forEach((a, i) => {
      const b = ring[(i + 1) % ring.length];
      const long = Math.hypot(b[0] - a[0], b[1] - a[1]);
      if (long < 0.05) return;
      const cells = long < 2 || high < 4.5 ? 0 : Math.max(1, Math.round(long / WINDOW));
      // Along the wall in windows, up it in metres
      const corners: [Pt, number, number][] = [[a, base - 2, 0], [b, base - 2, cells], [b, top, cells], [a, base - 2, 0], [b, top, cells], [a, top, 0]];
      for (const [p, h, u] of corners) {
        heap.walls.push(p[0], h, -p[1]);
        heap.wallColors.push(wall.r, wall.g, wall.b);
        heap.facade.push(u, h - base, high, cells ? 1 + (seed % 97) : 0);
      }
    });
  }

  const push = (p: Pt, h: number, shade = 1) => {
    heap.roofs.push(p[0], h, -p[1]);
    heap.roofColors.push(roof.r * shade, roof.g * shade, roof.b * shade);
  };
  const rise = house.inset * (0.72 + chance(seed, 4) * 0.35);
  const lid = house.inset ? shape.map((r) => inset(r, house.inset)) : shape;
  if (house.inset) {
    shape.forEach((ring, k) =>
      ring.forEach((a, i) => {
        const j = (i + 1) % ring.length;
        const quad: [Pt, number][] = [[a, top], [ring[j], top], [lid[k][j], top + rise], [a, top], [lid[k][j], top + rise], [lid[k][i], top + rise]];
        quad.forEach(([p, h]) => push(p, h));
      }),
    );
  }
  const vectors = lid.map((r) => r.map(([x, y]) => new THREE.Vector2(x, y)));
  const corners = lid.flat();
  for (const triangle of THREE.ShapeUtils.triangulateShape(vectors[0], vectors.slice(1))) {
    const [a, b, c] = triangle.map((k) => corners[k]);
    const up = area([a, b, c]) > 0 ? [a, b, c] : [a, c, b];
    up.forEach((p) => push(p, top + rise, 0.92));
  }

  if (high < 8) return;
  const chimneys = 1 + Math.floor(chance(seed, 5) * 3);
  for (let i = 0; i < chimneys; i++) {
    const at = lid[0][Math.floor(chance(seed, 6 + i) * lid[0].length)];
    const s = 0.55 + chance(seed, 9 + i) * 0.4;
    const h0 = top + rise - 0.6;
    const h1 = top + rise + 1.1 + chance(seed, 12 + i);
    const ring: Pt[] = [[at[0] - s, at[1] - s], [at[0] + s, at[1] - s], [at[0] + s, at[1] + s], [at[0] - s, at[1] + s]];
    const brick = new THREE.Color('#a8745c');
    const put = (p: Pt, h: number) => {
      heap.roofs.push(p[0], h, -p[1]);
      heap.roofColors.push(brick.r, brick.g, brick.b);
    };
    ring.forEach((a, k) => {
      const b = ring[(k + 1) % 4];
      for (const [p, h] of [[a, h0], [b, h0], [b, h1], [a, h0], [b, h1], [a, h1]] as [Pt, number][]) put(p, h);
    });
    [ring[0], ring[1], ring[2], ring[0], ring[2], ring[3]].forEach((p) => put(p, h1));
  }
}

function facade(): THREE.MeshStandardMaterial {
  const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.9 });
  material.onBeforeCompile = (shader) => {
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', '#include <common>\nattribute vec4 facade; varying vec4 vFacade; varying vec3 vPlace; varying vec3 vOut;')
      .replace('#include <begin_vertex>', '#include <begin_vertex>\nvFacade = facade; vPlace = position; vOut = normal;');
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', `#include <common>
        varying vec4 vFacade; varying vec3 vPlace; varying vec3 vOut; float paneShine; vec3 paneGlow;
        ${SKY_COLOR}`)
      .replace('#include <color_fragment>', `#include <color_fragment>
        paneShine = 0.0; paneGlow = vec3(0.0);
        float up = vFacade.y; float high = vFacade.z; float kind = vFacade.w;
        if (kind > 0.5) {
          float street = 4.3; float floors = max(1.0, floor((high - street - 0.6) / 3.3 + 0.35)); float storey = (high - street - 0.6) / floors;
          bool isStreet = up < street;
          vec2 cell = vec2(vFacade.x, isStreet ? up / street : (up - street) / storey);
          vec2 id = floor(cell); vec2 f = fract(cell); vec2 w = fwidth(cell);
          float soft = smoothstep(0.75, 0.25, max(w.x, w.y));
          vec2 lo = isStreet ? vec2(0.14, 0.2) : vec2(0.30, 0.24); vec2 hi = isStreet ? vec2(0.86, 0.8) : vec2(0.70, 0.80);
          #define IN(a, b, x, e) (smoothstep(a - e, a + e, x) * (1.0 - smoothstep(b - e, b + e, x)))
          float frame = IN(lo.x - 0.05, hi.x + 0.05, f.x, w.x) * IN(lo.y - 0.035, hi.y + 0.05, f.y, w.y);
          float pane = IN(lo.x, hi.x, f.x, w.x) * IN(lo.y, hi.y, f.y, w.y);
          float bars = isStreet ? 0.0 : max(1.0 - smoothstep(0.012, 0.012 + w.x, abs(f.x - 0.5)), 1.0 - smoothstep(0.012, 0.012 + w.y, abs(f.y - 0.6)));
          if (up > high - 0.55 || (isStreet && up < 0.2)) { frame = 0.0; pane = 0.0; }
          pane *= 1.0 - bars * soft;
          float lit = step(isStreet ? 0.45 : 0.84, skyHash(id + kind * 3.7 + (isStreet ? 9.0 : 0.0)));
          vec3 wall = diffuseColor.rgb * (0.95 + 0.08 * skyNoise(vPlace.xy * 0.4 + vPlace.zz * 0.4));
          if (isStreet) wall = mix(wall, wall * vec3(0.78, 0.76, 0.76), 0.8);
          wall *= 1.0 - 0.45 * (1.0 - smoothstep(0.7, 0.8, up));
          float band = max(IN(high - 0.6, high + 1.0, up, 0.04), IN(street - 0.12, street + 0.2, up, 0.04));
          wall = mix(wall, wall * 1.22 + 0.03, band);
          wall = mix(wall, wall * 1.25 + 0.05, frame * soft);
          vec3 view = normalize(vPlace - cameraPosition);
          vec3 glass = skyColor(normalize(reflect(view, normalize(vOut)) + vec3(0.0, 0.12, 0.0))) * 0.55 + vec3(0.02, 0.035, 0.05);
          diffuseColor.rgb = mix(mix(wall, wall * 0.82, 1.0 - soft), glass * 0.35, pane * soft);
          paneShine = pane * soft;
          paneGlow = mix(glass * 0.55, vec3(1.0, 0.62, 0.24) * (isStreet ? 0.35 + 0.75 * f.y + 0.2 * step(0.5, fract(f.x * 3.0 + kind)) * step(f.y, 0.5) : 0.75), lit * 0.8);
        } else { diffuseColor.rgb *= 0.95; }`)
      .replace('#include <roughnessmap_fragment>', '#include <roughnessmap_fragment>\nroughnessFactor = mix(roughnessFactor, 0.2, paneShine);')
      .replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\ntotalEmissiveRadiance += paneGlow * paneShine;');
  };
  return material;
}

