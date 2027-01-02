import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

/** What every material of the world knows about the moment. */
export const air = {
  uTime: { value: 0 },
  /** 0 by day to 1 at night, where the camera is. */
  uNight: { value: 0 },
  uSun: { value: new THREE.Vector3(0, 0, 1) },
  uRim: { value: new THREE.Color('#ffffff') },
  uWind: { value: 1 },
};

/**
 * The one material that nearly everything is made of. Colours come from the corners of the shape.
 * The attribute "trait" says how much a corner glows at night and how far the wind moves it.
 */
export function clay(options: THREE.MeshStandardMaterialParameters = {}): THREE.MeshStandardMaterial {
  const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.86, metalness: 0, ...options });
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, air);
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', '#include <common>\nattribute vec2 trait;\nvarying float vGlow;\nvarying vec3 vOut;\nuniform float uTime;\nuniform float uWind;')
      .replace(
        '#include <begin_vertex>',
        `#include <begin_vertex>
        vGlow = trait.x;
        #ifdef USE_INSTANCING
          vec4 root = modelMatrix * instanceMatrix * vec4(0.0, 0.0, 0.0, 1.0);
        #else
          vec4 root = modelMatrix * vec4(0.0, 0.0, 0.0, 1.0);
        #endif
        vOut = normalize(root.xyz);
        float gust = sin(uTime * 1.7 + root.x * 1.3 + root.z * 1.1) + 0.5 * sin(uTime * 3.9 + root.y * 2.7 + position.y * 3.0);
        transformed.x += trait.y * gust * 0.05 * uWind;
        transformed.z += trait.y * cos(uTime * 1.3 + root.x) * 0.035 * uWind;`,
      );
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', '#include <common>\nvarying float vGlow;\nvarying vec3 vOut;\nuniform float uNight;\nuniform vec3 uSun;\nuniform vec3 uRim;')
      .replace(
        '#include <opaque_fragment>',
        `float edge = pow(1.0 - clamp(dot(normalize(vViewPosition), normal), 0.0, 1.0), 3.0);
        float lit = smoothstep(-0.25, 0.35, dot(vOut, uSun));
        outgoingLight += uRim * diffuseColor.rgb * edge * mix(0.35, 0.9, lit);
        outgoingLight += diffuseColor.rgb * vGlow * mix(3.4, 0.25, lit);
        #include <opaque_fragment>`,
      );
  };
  return material;
}

export type Paint = THREE.ColorRepresentation;

/** Gives a shape a colour that goes from low to high, a glow and a hold on the wind. */
export function part(shape: THREE.BufferGeometry, low: Paint, high: Paint = low, glow = 0, sway = 0): THREE.BufferGeometry {
  const g = shape.index ? shape.toNonIndexed() : shape;
  g.computeBoundingBox();
  const { min, max } = g.boundingBox!;
  const place = g.getAttribute('position');
  const colors = new Float32Array(place.count * 3);
  const traits = new Float32Array(place.count * 2);
  const [a, b, c] = [new THREE.Color(low), new THREE.Color(high), new THREE.Color()];
  for (let i = 0; i < place.count; i++) {
    const t = (place.getY(i) - min.y) / Math.max(1e-4, max.y - min.y);
    c.copy(a).lerp(b, t).toArray(colors, i * 3);
    traits[i * 2] = glow;
    traits[i * 2 + 1] = sway * Math.max(0, place.getY(i));
  }
  g.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  g.setAttribute('trait', new THREE.BufferAttribute(traits, 2));
  g.deleteAttribute('uv');
  return g;
}

export const merge = (parts: THREE.BufferGeometry[]) => mergeGeometries(parts.map((p) => (p.index ? p.toNonIndexed() : p)))!;

/** A lump with an uneven skin. */
export function lump(radius: number, detail: number, uneven: number, random: () => number, squash = 1): THREE.BufferGeometry {
  const g = new THREE.IcosahedronGeometry(radius, detail);
  const place = g.getAttribute('position');
  const [p, q, r] = [random() * 9, random() * 9, random() * 9];
  for (let i = 0; i < place.count; i++) {
    const [x, y, z] = [place.getX(i) / radius, place.getY(i) / radius, place.getZ(i) / radius];
    const n = 1 + uneven * (Math.sin(x * 3.1 + p) * Math.sin(y * 2.7 + q) + 0.6 * Math.sin(z * 4.3 + r) * Math.sin(x * 3.7 + q));
    place.setXYZ(i, x * n * radius, y * n * radius * squash, z * n * radius);
  }
  g.computeVertexNormals();
  return g;
}

/** Many small leaves on the skin of a round shape. They take their light from the round shape, so the crown looks soft. */
export function leaves(middle: THREE.Vector3, size: THREE.Vector3, count: number, leaf: number, low: Paint, high: Paint, random: () => number, sway = 1): THREE.BufferGeometry {
  const place: number[] = [];
  const normals: number[] = [];
  const colors: number[] = [];
  const traits: number[] = [];
  const [a, b, c] = [new THREE.Color(low), new THREE.Color(high), new THREE.Color()];
  const corner = new THREE.Vector3();
  for (let i = 0; i < count; i++) {
    const y = 1 - (2 * (i + 0.5)) / count;
    const turn = i * 2.39996 + random() * 0.5;
    const flat = Math.sqrt(1 - y * y);
    const out = new THREE.Vector3(Math.cos(turn) * flat, y, Math.sin(turn) * flat);
    const at = out.clone().multiplyScalar(0.86 + random() * 0.24).multiply(size).add(middle);
    const side = new THREE.Vector3(random() - 0.5, random() - 0.5, random() - 0.5).cross(out).normalize();
    const along = out.clone().cross(side).addScaledVector(out, 0.55).normalize();
    const s = leaf * (0.7 + random() * 0.6);
    c.copy(a).lerp(b, THREE.MathUtils.clamp(0.5 + y * 0.45 + (random() - 0.5) * 0.4, 0, 1));
    const shape = [[0, -1], [0.55, 0], [0, 1], [0, -1], [0, 1], [-0.55, 0]];
    for (const [u, v] of shape) {
      corner.copy(at).addScaledVector(side, u * s).addScaledVector(along, v * s);
      place.push(corner.x, corner.y, corner.z);
      normals.push(out.x, out.y, out.z);
      c.toArray(colors, colors.length);
      traits.push(0, sway * corner.y);
    }
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
  g.setAttribute('normal', new THREE.Float32BufferAttribute(normals, 3));
  g.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
  g.setAttribute('trait', new THREE.Float32BufferAttribute(traits, 2));
  return g;
}
