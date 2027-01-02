import * as THREE from 'three';

/** Materials that look like a puppet maker's: felt, fur, varnished wood, brass. */

const cache = new Map<string, THREE.Material>();

const kept = <T extends THREE.Material>(key: string, make: () => T): T => {
  let made = cache.get(key) as T | undefined;
  if (!made) {
    made = make();
    cache.set(key, made);
  }
  return made;
};

export const felt = (color: string) => kept(`felt${color}`, () => new THREE.MeshPhysicalMaterial({ color, roughness: 1, sheen: 1, sheenRoughness: 0.55, sheenColor: new THREE.Color(color).lerp(new THREE.Color('#ffffff'), 0.45) }));
export const shiny = (color: string, roughness = 0.28) => kept(`shiny${color}${roughness}`, () => new THREE.MeshPhysicalMaterial({ color, roughness, clearcoat: 0.7, clearcoatRoughness: 0.25 }));
export const metal = (color: string, roughness = 0.24) => kept(`metal${color}${roughness}`, () => new THREE.MeshStandardMaterial({ color, metalness: 1, roughness }));

/**
 * Short fur: the same shape drawn several times, each a little further out, with only the hairs left standing. The hairs come
 * from the place on the body, so they stay where they are when it moves.
 */
export function furry(shape: THREE.BufferGeometry, color: string, dark: string, layers: number, long: number): THREE.InstancedMesh {
  const material = new THREE.MeshStandardMaterial({ color, roughness: 1 });
  const sway = { value: new THREE.Vector3() };
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, { uLong: { value: long }, uLayers: { value: layers }, uDark: { value: new THREE.Color(dark) }, uSway: sway });
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', '#include <common>\nuniform float uLong, uLayers; uniform vec3 uSway; varying float vHigh; varying vec3 vPlace;')
      .replace(
        '#include <begin_vertex>',
        `#include <begin_vertex>
        vHigh = float(gl_InstanceID) / max(1.0, uLayers - 1.0);
        vPlace = position;
        transformed += normal * uLong * vHigh + (vec3(0.0, -0.45, 0.0) + uSway) * uLong * vHigh * vHigh;`,
      );
    shader.fragmentShader = shader.fragmentShader
      .replace(
        '#include <common>',
        `#include <common>
        uniform vec3 uDark; varying float vHigh; varying vec3 vPlace;
        float hash31(vec3 p) { p = fract(p * vec3(0.1031, 0.11369, 0.13787)); p += dot(p, p.yzx + 19.19); return fract((p.x + p.y) * p.z); }`,
      )
      .replace(
        '#include <color_fragment>',
        `#include <color_fragment>
        vec3 cell = vPlace * 42.0;
        float hair = hash31(floor(cell) + 40.0);
        float off = length(fract(cell) - 0.5);
        if (vHigh > 0.0 && (hair < vHigh * 0.92 || off > 0.72 - vHigh * 0.5)) discard;
        diffuseColor.rgb = mix(uDark, diffuseColor.rgb, 0.42 + 0.58 * vHigh) * (0.86 + 0.3 * hair);`,
      );
  };
  const mesh = new THREE.InstancedMesh(shape, material, layers);
  for (let i = 0; i < layers; i++) mesh.setMatrixAt(i, new THREE.Matrix4());
  mesh.frustumCulled = false;
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  mesh.userData.sway = sway.value;
  return mesh;
}

export function mesh(shape: THREE.BufferGeometry, material: THREE.Material, x = 0, y = 0, z = 0): THREE.Mesh {
  const made = new THREE.Mesh(shape, material);
  made.position.set(x, y, z);
  made.castShadow = true;
  made.receiveShadow = true;
  return made;
}

export const ball = (r: number) => new THREE.SphereGeometry(r, 24, 16);
export const rod = (r: number, long: number, r2 = r) => new THREE.CylinderGeometry(r2, r, long, 20);
export const box = (x: number, y: number, z: number) => new THREE.BoxGeometry(x, y, z);

/** A shape turned on a lathe, from [radius, height] points that are joined smoothly. */
export function turned(points: [number, number][], around = 40): THREE.LatheGeometry {
  const line = new THREE.SplineCurve(points.map(([r, y]) => new THREE.Vector2(r, y))).getPoints(36);
  line.forEach((p) => (p.x = Math.max(0.0001, p.x)));
  return new THREE.LatheGeometry(line, around);
}

export function pipe(points: [number, number, number][], r: number): THREE.TubeGeometry {
  return new THREE.TubeGeometry(new THREE.CatmullRomCurve3(points.map((p) => new THREE.Vector3(...p))), 48, r, 10);
}

export function painted(width: number, height: number, draw: (c: CanvasRenderingContext2D) => void): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  [canvas.width, canvas.height] = [width, height];
  draw(canvas.getContext('2d')!);
  const picture = new THREE.CanvasTexture(canvas);
  picture.colorSpace = THREE.SRGBColorSpace;
  picture.anisotropy = 8;
  return picture;
}
