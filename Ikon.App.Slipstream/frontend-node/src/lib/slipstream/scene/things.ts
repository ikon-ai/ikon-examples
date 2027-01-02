import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';
import { FEEL, type RoadShape } from '../rules/drive';
import { randomFrom, type Part, type Thing, type Track } from '../track';
import type { Land } from './land';
import { extend, type Light } from './light';

/** One plain shape each, one metre in size, standing on the ground. Add a kind to Shape in Rules/Track.cs too. */
const SHAPES: Record<Part['shape'], (part: Part) => THREE.BufferGeometry> = {
  box: () => new THREE.BoxGeometry(1, 1, 1).translate(0, 0.5, 0),
  cylinder: () => new THREE.CylinderGeometry(0.5, 0.5, 1, 20).translate(0, 0.5, 0),
  cone: () => new THREE.ConeGeometry(0.5, 1, 18).translate(0, 0.5, 0),
  ball: () => new THREE.SphereGeometry(0.5, 20, 14).translate(0, 0.5, 0),
  ring: () => new THREE.TorusGeometry(0.42, 0.08, 10, 28).scale(1, 1, 6.25).translate(0, 0.5, 0),
  pill: ({ w, h, d }) => {
    const thin = Math.min(w, d);
    const long = h > thin ? h : w;
    const pill = new THREE.CapsuleGeometry(thin / 2, Math.max(0.01, long - thin), 5, 14);
    if (h <= thin) pill.rotateZ(Math.PI / 2);
    return pill.scale(1 / Math.max(h > thin ? thin : long, 0.01), 1 / Math.max(h > thin ? long : thin, 0.01), 1 / thin).translate(0, 0.5, 0);
  },
  dome: () => new THREE.SphereGeometry(0.5, 20, 8, 0, Math.PI * 2, 0, Math.PI / 2).scale(1, 2, 1),
};

/** A thing as one shape. Its colour, glow and shine are in the corners, so that one material draws every thing. */
export function shapeOf(parts: Part[]): THREE.BufferGeometry {
  const pieces = parts.map((part) => {
    const piece = SHAPES[part.shape](part).toNonIndexed();
    piece.scale(part.w, part.h, part.d);
    if (part.tilt) piece.translate(0, -part.h / 2, 0).rotateZ(-THREE.MathUtils.degToRad(part.tilt)).translate(0, part.h / 2, 0);
    piece.translate(part.x, part.y, part.z);
    piece.deleteAttribute('uv');
    const count = piece.attributes.position.count;
    const color = new THREE.Color(part.color);
    piece.setAttribute('color', new THREE.BufferAttribute(Float32Array.from({ length: count * 3 }, (_, i) => color.toArray()[i % 3]), 3));
    piece.setAttribute('aLook', new THREE.BufferAttribute(Float32Array.from({ length: count * 2 }, (_, i) => (i % 2 ? part.shine : part.glow)), 2));
    return piece;
  });
  const whole = mergeGeometries(pieces);
  pieces.forEach((p) => p.dispose());
  return whole;
}

export function thingMaterial(): THREE.MeshStandardMaterial {
  const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 1, side: THREE.DoubleSide });
  extend(material, {}, {
    vertexTop: 'attribute vec2 aLook; varying vec2 vLook;\n',
    vertex: 'vLook = aLook;',
    top: 'varying vec2 vLook;\n',
    chunks: {
      roughnessmap_fragment: 'roughnessFactor = mix(0.95, 0.16, vLook.y);',
      metalnessmap_fragment: 'metalnessFactor = smoothstep(0.9, 1.0, vLook.y) * 0.85;',
      emissivemap_fragment: 'totalEmissiveRadiance += diffuseColor.rgb * vLook.x * 2.4;',
    },
  });
  return material;
}

/** What makes the place: the things of the design, set around the road, and the lamps. */
export class Things {
  readonly group = new THREE.Group();
  private readonly material = thingMaterial();

  build(track: Track, shape: RoadShape, land: Land, light: Light) {
    this.clear();
    const random = randomFrom(track.seed);
    // Circles that are taken: x, z and how wide
    const taken: number[][] = [];
    // The stands are beside the start
    for (let k = -4; k <= 4; k++) {
      const i = (k * 5 + shape.n) % shape.n;
      for (const side of [-1, 1]) {
        const d = side * (shape.half[i] + FEEL.shoulder + 6);
        taken.push([shape.x[i] - shape.tz[i] * d, shape.z[i] + shape.tx[i] * d, 7]);
      }
    }
    for (const thing of [...track.things].sort((a, b) => ORDER.indexOf(a.place) - ORDER.indexOf(b.place))) {
      const reach = Math.max(...thing.parts.map((p) => Math.max(Math.abs(p.x) + p.w / 2, Math.abs(p.z) + p.d / 2)));
      const places = this.places(thing, reach, shape, land, random, taken);
      this.stand(shapeOf(thing.parts), places, thing.place !== 'far');
    }
    this.lamps(shape, light);
  }

  close() {
    this.clear();
    this.material.dispose();
  }

  private places(thing: Thing, reach: number, shape: RoadShape, land: Land, random: () => number, taken: number[][]): THREE.Matrix4[] {
    const { n, x, z, y, tx, tz, half, heading } = shape;
    const out: THREE.Matrix4[] = [];
    const put = (px: number, py: number, pz: number, turn: number, size: number) => out.push(new THREE.Matrix4().compose(new THREE.Vector3(px, py, pz), new THREE.Quaternion().setFromAxisAngle(UP, turn), new THREE.Vector3(size, size, size)));
    const isFree = (px: number, pz: number, wide: number) => taken.every(([a, b, r]) => (a - px) ** 2 + (b - pz) ** 2 > (r + wide) ** 2);

    if (thing.place === 'over') {
      for (let k = 0; k < thing.count; k++) {
        // Not at the start, which has a gate of its own
        const i = Math.floor(((k + 0.55) / (thing.count + 0.1)) * n) % n;
        put(x[i], y[i], z[i], heading[i], 1);
      }
      return out;
    }

    for (let k = 0, tries = 0; k < thing.count && tries < thing.count * 12; tries++) {
      const size = 1 - thing.vary * 0.55 * random();
      const wide = reach * size;
      if (thing.place === 'far') {
        const a = ((k + 0.7 * random()) / thing.count) * Math.PI * 2;
        const far = land.extent + 330 + 170 * random();
        put(Math.sin(a) * far, -1, Math.cos(a) * far, a + Math.PI, size);
        k++;
        continue;
      }
      let px: number;
      let pz: number;
      let turn: number;
      if (thing.place === 'beside') {
        const i = Math.floor(((k + random()) / thing.count) * n) % n;
        const side = random() < 0.5 ? -1 : 1;
        const d = side * (half[i] + FEEL.shoulder + 1.5 + wide + random() * 3);
        px = x[i] - tz[i] * d;
        pz = z[i] + tx[i] * d;
        turn = Math.atan2(x[i] - px, z[i] - pz);
      } else {
        const a = random() * Math.PI * 2;
        const far = Math.sqrt(random()) * (land.extent + 110);
        px = Math.sin(a) * far;
        pz = Math.cos(a) * far;
        turn = random() * Math.PI * 2;
      }
      if (land.distance(px, pz) < 9 + FEEL.shoulder + wide || !isFree(px, pz, wide)) continue;
      taken.push([px, pz, wide]);
      // A wide thing on a slope sinks in until nothing of it floats
      const ground = Math.min(...[0, 1, 2, 3].map((q) => land.heightAt(px + Math.sin((q * Math.PI) / 2) * wide * 0.6, pz + Math.cos((q * Math.PI) / 2) * wide * 0.6)));
      put(px, Math.max(ground, land.floats ? -2.4 : -99), pz, turn, size);
      k++;
    }
    return out;
  }

  private stand(shape: THREE.BufferGeometry, places: THREE.Matrix4[], isNear: boolean) {
    if (places.length === 0) {
      shape.dispose();
      return;
    }
    const mesh = new THREE.InstancedMesh(shape, this.material, places.length);
    places.forEach((m, i) => mesh.setMatrixAt(i, m));
    mesh.castShadow = isNear;
    mesh.receiveShadow = isNear;
    mesh.frustumCulled = false;
    this.group.add(mesh);
  }

  private lamps(shape: RoadShape, light: Light) {
    const gap = light.uniforms.uLampGap.value;
    if (gap === 0) return;
    const color = `#${light.uniforms.uLamp.value.getHexString()}`;
    const part = (p: Partial<Part>): Part => ({ shape: 'box', x: 0, y: 0, z: 0, w: 0.2, h: 1, d: 0.2, tilt: 0, color: '#39404F', glow: 0, shine: 0.5, ...p });
    const lamp = shapeOf([part({ shape: 'cylinder', w: 0.24, d: 0.24, h: 8 }), part({ y: 7.9, z: 1.5, h: 0.14, d: 3.2 }), part({ y: 7.72, z: 2.7, w: 0.5, h: 0.18, d: 1.3, color, glow: 1.6 })]);
    const places: THREE.Matrix4[] = [];
    for (let k = 0; k * gap < shape.length - gap / 2; k++) {
      const i = Math.round((k * gap) / shape.gap) % shape.n;
      const side = k % 2 === 0 ? 1 : -1;
      const d = side * (shape.half[i] + FEEL.shoulder + 0.9);
      places.push(new THREE.Matrix4().makeRotationY(Math.atan2(shape.tz[i] * side, -shape.tx[i] * side)).setPosition(shape.x[i] - shape.tz[i] * d, shape.y[i], shape.z[i] + shape.tx[i] * d));
    }
    this.stand(lamp, places, true);
  }

  private clear() {
    for (const child of this.group.children as THREE.InstancedMesh[]) {
      child.geometry.dispose();
      child.dispose();
    }
    this.group.clear();
  }
}

const UP = new THREE.Vector3(0, 1, 0);
const ORDER: Thing['place'][] = ['over', 'around', 'beside', 'far'];
