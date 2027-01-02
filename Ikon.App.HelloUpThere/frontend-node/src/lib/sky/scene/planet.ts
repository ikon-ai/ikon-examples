import * as THREE from 'three';
import { ball, type Ground, noise, RADIUS, randomFrom } from '../ground';
import { air, clay } from './clay';

const GRASS_LOW = new THREE.Color('#3f8a52');
const GRASS_HIGH = new THREE.Color('#9cc25c');
const GRASS_WARM = new THREE.Color('#d8b554');
const SAND = new THREE.Color('#f6dda6');
const WET_SAND = new THREE.Color('#cfae7c');
const ROCK = new THREE.Color('#9b8796');
const ROCK_DARK = new THREE.Color('#6d5c74');
const SNOW = new THREE.Color('#fff6f2');
const PATH = new THREE.Color('#d6ad78');
const SEA_FLOOR = new THREE.Color('#3f8f96');

/** The land with its grass, and the sea around it. */
export class Planet {
  readonly group = new THREE.Group();
  private readonly closed: { dispose: () => void }[] = [];

  constructor(private readonly ground: Ground, private readonly village: THREE.Vector3, blades: number, fine: number) {
    const { corners, index } = ball(fine);
    this.group.add(this.makeLand(corners, index), this.makeSea(corners, index), this.makeGrass(blades));
  }

  close() {
    this.closed.forEach((c) => c.dispose());
  }

  private colorAt(dir: THREE.Vector3, height: number, steep: number, out: THREE.Color): THREE.Color {
    const { x, y, z } = dir;
    const broad = noise(x * 3 + 5, y * 3, z * 3);
    const fine = noise(x * 19, y * 19 + 3, z * 19);
    out.copy(GRASS_LOW).lerp(GRASS_HIGH, THREE.MathUtils.clamp(broad * 0.95 + fine * 0.35 - 0.12, 0, 1));
    out.lerp(GRASS_WARM, THREE.MathUtils.smoothstep(noise(x * 4.3, y * 4.3, z * 4.3 + 7), 0.58, 0.82) * 0.6);
    // Feet have worn the grass away around the fire
    const near = Math.acos(THREE.MathUtils.clamp(dir.dot(this.village), -1, 1));
    out.lerp(PATH, (1 - THREE.MathUtils.smoothstep(near + (fine - 0.5) * 0.1, 0.09, 0.2)) * 0.9);
    out.lerp(SAND, 1 - THREE.MathUtils.smoothstep(height + (fine - 0.5) * 0.09, 0.08, 0.17));
    out.lerp(WET_SAND, 1 - THREE.MathUtils.smoothstep(height, -0.01, 0.05));
    out.lerp(ROCK.clone().lerp(ROCK_DARK, fine), THREE.MathUtils.smoothstep(steep + (fine - 0.5) * 0.12, 0.17, 0.3) * THREE.MathUtils.smoothstep(height, 0.15, 0.4));
    out.lerp(SNOW, THREE.MathUtils.smoothstep(height + (fine - 0.5) * 0.3, 1.95, 2.15));
    out.lerp(SEA_FLOOR, 1 - THREE.MathUtils.smoothstep(height, -0.3, -0.02));
    return out;
  }

  private makeLand(corners: THREE.Vector3[], index: number[]): THREE.Mesh {
    const place = new Float32Array(corners.length * 3);
    const heights = corners.map((c) => this.ground.height(c.x, c.y, c.z));
    corners.forEach((c, i) => c.clone().multiplyScalar(RADIUS + heights[i]).toArray(place, i * 3));
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(place, 3));
    g.setIndex(index);
    g.computeVertexNormals();
    const normal = g.getAttribute('normal');
    const colors = new Float32Array(corners.length * 3);
    const color = new THREE.Color();
    corners.forEach((c, i) => {
      const steep = 1 - (normal.getX(i) * c.x + normal.getY(i) * c.y + normal.getZ(i) * c.z);
      this.colorAt(c, heights[i], steep, color).toArray(colors, i * 3);
    });
    g.setAttribute('color', new THREE.BufferAttribute(colors, 3));
    g.setAttribute('trait', new THREE.BufferAttribute(new Float32Array(corners.length * 2), 2));
    const material = clay({ roughness: 0.95 });
    const mesh = new THREE.Mesh(g, material);
    mesh.castShadow = mesh.receiveShadow = true;
    this.closed.push(g, material);
    return mesh;
  }

  private makeSea(corners: THREE.Vector3[], index: number[]): THREE.Mesh {
    const place = new Float32Array(corners.length * 3);
    const depth = new Float32Array(corners.length);
    corners.forEach((c, i) => {
      c.clone().multiplyScalar(RADIUS).toArray(place, i * 3);
      depth[i] = this.ground.height(c.x, c.y, c.z);
    });
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(place, 3));
    g.setAttribute('normal', new THREE.BufferAttribute(Float32Array.from(corners.flatMap((c) => [c.x, c.y, c.z])), 3));
    g.setAttribute('aHeight', new THREE.BufferAttribute(depth, 1));
    g.setIndex(index);
    const material = new THREE.MeshStandardMaterial({ color: '#ffffff', roughness: 0.24, metalness: 0, transparent: true });
    material.onBeforeCompile = (shader) => {
      Object.assign(shader.uniforms, air);
      shader.vertexShader = shader.vertexShader
        .replace('#include <common>', '#include <common>\nattribute float aHeight;\nvarying float vHeight;\nvarying vec3 vSea;')
        .replace('#include <begin_vertex>', '#include <begin_vertex>\nvHeight = aHeight;\nvSea = position;');
      shader.fragmentShader = shader.fragmentShader
        .replace(
          '#include <common>',
          `#include <common>
          varying float vHeight;
          varying vec3 vSea;
          uniform float uTime;
          uniform vec3 uRim;
          float h3(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
          float n3(vec3 x) {
            vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(h3(i), h3(i + vec3(1,0,0)), f.x), mix(h3(i + vec3(0,1,0)), h3(i + vec3(1,1,0)), f.x), f.y),
                       mix(mix(h3(i + vec3(0,0,1)), h3(i + vec3(1,0,1)), f.x), mix(h3(i + vec3(0,1,1)), h3(i + vec3(1,1,1)), f.x), f.y), f.z);
          }`,
        )
        .replace(
          '#include <color_fragment>',
          `#include <color_fragment>
          float deep = clamp(-vHeight * 3.4, 0.0, 1.0);
          float swell = n3(vSea * 1.7 + uTime * 0.16) * 0.6 + n3(vSea * 4.1 - uTime * 0.22) * 0.4;
          vec3 sea = mix(vec3(0.21, 0.71, 0.66), vec3(0.025, 0.225, 0.40), smoothstep(0.02, 0.95, deep + (swell - 0.5) * 0.3));
          // Lines of foam come in towards the shore
          float shore = vHeight + 0.17;
          float wave = sin(shore * 62.0 - uTime * 1.15 + swell * 5.0);
          float foam = smoothstep(0.80, 0.98, wave) * smoothstep(-0.02, 0.14, shore) * step(0.42, n3(vSea * 5.0 + 3.0));
          foam = max(foam, smoothstep(-0.055, -0.005, vHeight + (swell - 0.5) * 0.05));
          // Small caps far out
          foam = max(foam, smoothstep(0.80, 0.86, n3(vSea * vec3(5.0, 9.0, 5.0) + vec3(uTime * 0.3, 0.0, 0.0))) * 0.4 * deep);
          diffuseColor.rgb = mix(sea, vec3(0.97, 0.99, 0.96), foam * 0.88);
          diffuseColor.a = mix(0.72, 0.97, smoothstep(0.0, 0.5, deep));
          diffuseColor.a = max(diffuseColor.a, foam);`,
        )
        .replace(
          '#include <normal_fragment_maps>',
          `#include <normal_fragment_maps>
          vec3 ripple = vec3(n3(vSea * 6.0 + uTime * 0.7), n3(vSea * 6.0 + 7.0 - uTime * 0.6), n3(vSea * 6.0 + 13.0 + uTime * 0.5)) - 0.5;
          normal = normalize(normal + ripple * 0.16);`,
        )
        .replace(
          '#include <opaque_fragment>',
          `float rim = pow(1.0 - clamp(dot(normalize(vViewPosition), normal), 0.0, 1.0), 2.6);
          outgoingLight += uRim * rim * 0.42;
          #include <opaque_fragment>`,
        );
    };
    const mesh = new THREE.Mesh(g, material);
    mesh.receiveShadow = true;
    mesh.renderOrder = 1;
    this.closed.push(g, material);
    return mesh;
  }

  /** Tufts of grass that move in the wind, each in the colour of the ground under it. */
  private makeGrass(blades: number): THREE.InstancedMesh {
    const place: number[] = [];
    const colors: number[] = [];
    const traits: number[] = [];
    const normals: number[] = [];
    for (let i = 0; i < 6; i++) {
      const a = i * 1.9;
      const lean = 0.035 + 0.02 * (i % 2);
      const tall = 0.085 + 0.04 * ((i * 7) % 3);
      const [dx, dz] = [Math.cos(a), Math.sin(a)];
      place.push(-dz * 0.011 + dx * 0.02, -0.02, dx * 0.011 + dz * 0.02, dz * 0.011 + dx * 0.02, -0.02, -dx * 0.011 + dz * 0.02, dx * lean * 1.5, tall, dz * lean * 1.5);
      colors.push(0.8, 0.8, 0.8, 0.8, 0.8, 0.8, 1.35, 1.35, 1.2);
      normals.push(0, 1, 0, 0, 1, 0, 0, 1, 0);
      traits.push(0, 0, 0, 0, 0, 0.75);
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
    g.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
    g.setAttribute('normal', new THREE.Float32BufferAttribute(normals, 3));
    g.setAttribute('trait', new THREE.Float32BufferAttribute(traits, 2));
    const material = clay({ side: THREE.DoubleSide, roughness: 1 });
    const mesh = new THREE.InstancedMesh(g, material, blades);
    const random = randomFrom(this.ground.land.seed);
    const dir = new THREE.Vector3();
    const up = new THREE.Vector3(0, 1, 0);
    const matrix = new THREE.Matrix4();
    const turn = new THREE.Quaternion();
    const color = new THREE.Color();
    let count = 0;
    for (let tries = 0; tries < blades * 7 && count < blades; tries++) {
      dir.set(random() * 2 - 1, random() * 2 - 1, random() * 2 - 1);
      if (dir.lengthSq() > 1 || dir.lengthSq() < 0.01) continue;
      dir.normalize();
      const height = this.ground.height(dir.x, dir.y, dir.z);
      if (height < 0.15 || height > 1.85 || Math.acos(Math.min(1, dir.dot(this.village))) < 0.12 + random() * 0.07 || noise(dir.x * 6, dir.y * 6, dir.z * 6 + 2) < 0.3 + random() * 0.15) continue;
      const normal = this.ground.normal(dir);
      const steep = 1 - normal.dot(dir);
      if (steep > 0.16) continue;
      turn.setFromUnitVectors(up, normal).multiply(new THREE.Quaternion().setFromAxisAngle(up, random() * 6.28));
      const s = 0.65 + random() * 0.75;
      matrix.compose(dir.clone().multiplyScalar(RADIUS + height), turn, new THREE.Vector3(s, s * (0.8 + random() * 0.5), s));
      mesh.setMatrixAt(count, matrix);
      mesh.setColorAt(count, this.colorAt(dir, height, steep, color));
      count++;
    }
    mesh.count = count;
    mesh.receiveShadow = true;
    mesh.frustumCulled = false;
    this.closed.push(g, material, mesh);
    return mesh;
  }
}
