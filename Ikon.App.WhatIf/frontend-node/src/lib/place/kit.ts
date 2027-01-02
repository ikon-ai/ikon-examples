import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

type At = [number, number, number];

interface Turn {
  x?: number;
  y?: number;
  z?: number;
}

/** Builds a thing out of painted wooden parts, and glues them into one mesh. */
export class Kit {
  private readonly parts: THREE.BufferGeometry[] = [];

  add(geometry: THREE.BufferGeometry, color: THREE.ColorRepresentation, at: At = [0, 0, 0], turn: Turn = {}, size: At = [1, 1, 1]): this {
    const part = geometry.index ? geometry.toNonIndexed() : geometry.clone();
    part.applyMatrix4(new THREE.Matrix4().compose(new THREE.Vector3(...at), new THREE.Quaternion().setFromEuler(new THREE.Euler(turn.x ?? 0, turn.y ?? 0, turn.z ?? 0, 'YXZ')), new THREE.Vector3(...size)));
    const paint = new THREE.Color(color);
    const count = part.getAttribute('position').count;
    const colors = new Float32Array(count * 3);
    for (let i = 0; i < count; i++) paint.toArray(colors, i * 3);
    part.setAttribute('color', new THREE.BufferAttribute(colors, 3));
    for (const name of Object.keys(part.attributes)) if (!['position', 'normal', 'color'].includes(name)) part.deleteAttribute(name);
    this.parts.push(part);
    geometry.dispose();
    return this;
  }

  /** A block that stands on y. */
  block(width: number, height: number, depth: number, color: THREE.ColorRepresentation, x = 0, y = 0, z = 0, turn: Turn = {}, round = 0.06): this {
    const r = Math.min(round, width / 2.01, height / 2.01, depth / 2.01);
    return this.add(r > 0.005 ? new RoundedBoxGeometry(width, height, depth, 2, r) : new THREE.BoxGeometry(width, height, depth), color, [x, y + height / 2, z], turn);
  }

  /** A post that stands on y. */
  post(top: number, bottom: number, height: number, color: THREE.ColorRepresentation, x = 0, y = 0, z = 0, sides = 16, turn: Turn = {}): this {
    return this.add(new THREE.CylinderGeometry(top, bottom, height, sides), color, [x, y + height / 2, z], turn);
  }

  ball(radius: number, color: THREE.ColorRepresentation, x: number, y: number, z: number, size: At = [1, 1, 1], detail = 12): this {
    return this.add(new THREE.SphereGeometry(radius, detail, Math.max(6, detail * 0.7)), color, [x, y, z], {}, size);
  }

  geometry(): THREE.BufferGeometry {
    if (this.parts.length === 0) return new THREE.BufferGeometry();
    const whole = mergeGeometries(this.parts);
    this.parts.forEach((p) => p.dispose());
    this.parts.length = 0;
    return whole;
  }

  mesh(material: THREE.Material = PAINT): THREE.Mesh {
    const mesh = new THREE.Mesh(this.geometry(), material);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    return mesh;
  }
}

export const PAINT = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.78, metalness: 0 });

/** Lamps and windows. The stage turns them up in the evening. */
export const GLOW = new THREE.MeshStandardMaterial({ color: '#FFE3A8', emissive: '#FFB650', emissiveIntensity: 0, roughness: 0.5 });

/** A picture painted in code. */
export function painted(width: number, height: number, paint: (c: CanvasRenderingContext2D) => void): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  paint(canvas.getContext('2d')!);
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 4;
  return texture;
}

/** A sign with the name of the business on it. */
export function sign(name: string, width: number, height: number, back: string, ink: string): THREE.Mesh {
  const texture = painted(1024, Math.round((1024 * height) / width), (c) => {
    const { width: w, height: h } = c.canvas;
    c.fillStyle = back;
    c.fillRect(0, 0, w, h);
    c.fillStyle = ink;
    c.textAlign = 'center';
    c.textBaseline = 'middle';
    let size = h * 0.66;
    c.font = `600 ${size}px Fredoka, sans-serif`;
    const wide = c.measureText(name).width;
    if (wide > w * 0.9) size *= (w * 0.9) / wide;
    c.font = `600 ${size}px Fredoka, sans-serif`;
    c.fillText(name, w / 2, h * 0.54);
  });
  return new THREE.Mesh(new THREE.PlaneGeometry(width, height), new THREE.MeshStandardMaterial({ map: texture, roughness: 0.8 }));
}

/** Frees everything that belongs to a group. The shared materials stay. */
export function dispose(root: THREE.Object3D) {
  root.traverse((o) => {
    if (!(o instanceof THREE.Mesh)) return;
    o.geometry.dispose();
    for (const m of Array.isArray(o.material) ? o.material : [o.material]) {
      if (m === PAINT || m === GLOW) continue;
      (m as THREE.MeshStandardMaterial).map?.dispose();
      m.dispose();
    }
    if (o instanceof THREE.InstancedMesh) o.dispose();
  });
  root.removeFromParent();
}
