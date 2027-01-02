import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';

// As in SawdustApp.View.cs
export const PAINTS = ['#D9412B', '#EBB43A', '#2F5FA8', '#3F7D58', '#2B2826'];
const WOOD = '#dcb888';

/** How far a piece has come: sawn is step 1, turned legs 2, put together 3, painted 4 and packed 5. */
export type Step = number;

const materials = new Map<string, THREE.MeshStandardMaterial>();
const boxes = new Map<string, THREE.BufferGeometry>();

export function paint(color: string): THREE.MeshStandardMaterial {
  let material = materials.get(color);
  if (!material) {
    material = new THREE.MeshStandardMaterial({ color, roughness: 0.72 });
    materials.set(color, material);
  }
  return material;
}

/** A box with soft edges, standing on its base. */
export function box(w: number, h: number, d: number, color: string, x = 0, y = 0, z = 0): THREE.Mesh {
  const key = `${w},${h},${d}`;
  let geometry = boxes.get(key);
  if (!geometry) {
    geometry = new RoundedBoxGeometry(w, h, d, 2, Math.min(w, h, d) * 0.18);
    boxes.set(key, geometry);
  }
  return placed(new THREE.Mesh(geometry, paint(color)), x, y + h / 2, z);
}

/** An upright cylinder, standing on its base. */
export function rod(r: number, h: number, color: string, x = 0, y = 0, z = 0): THREE.Mesh {
  const key = `r${r},${h}`;
  let geometry = boxes.get(key);
  if (!geometry) {
    geometry = new THREE.CylinderGeometry(r, r, h, 24);
    boxes.set(key, geometry);
  }
  return placed(new THREE.Mesh(geometry, paint(color)), x, y + h / 2, z);
}

function placed(mesh: THREE.Mesh, x: number, y: number, z: number): THREE.Mesh {
  mesh.position.set(x, y, z);
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  return mesh;
}

// Half the footprint and the height of each product, in the order of Product in Factory.cs
const SIZES = [
  { x: 0.27, z: 0.27, h: 0.52, legs: 3 },
  { x: 0.42, z: 0.22, h: 0.42, legs: 4 },
  { x: 0.42, z: 0.36, h: 0.62, legs: 4 },
];

/** What a piece looks like at a step. */
export function buildPiece(product: number, color: number, step: Step): THREE.Group {
  const group = new THREE.Group();
  const size = SIZES[product];
  const tint = step >= 4 ? PAINTS[color] : WOOD;
  const seat = (y: number) => (product === 0 ? rod(size.x, 0.08, tint, 0, y) : box(size.x * 2, 0.08, size.z * 2, tint, 0, y));

  if (step === 0) {
    for (let i = 0; i <= product; i++) group.add(box(0.8, 0.07, 0.3, WOOD, 0, i * 0.08));
  } else if (step === 1) {
    group.add(seat(0));
  } else if (step === 2) {
    group.add(seat(0));
    for (let i = 0; i < size.legs; i++) {
      const leg = rod(0.035, size.h - 0.08, WOOD, 0, 0, 0);
      leg.rotation.z = Math.PI / 2;
      leg.position.set(0, 0.115, (i - (size.legs - 1) / 2) * 0.1);
      group.add(leg);
    }
  } else if (step < 5) {
    group.add(seat(size.h - 0.08));
    for (let i = 0; i < size.legs; i++) {
      const angle = (i / size.legs) * Math.PI * 2 + (size.legs === 4 ? Math.PI / 4 : 0);
      const reach = size.legs === 4 ? Math.SQRT2 * 0.82 : 0.72;
      const leg = rod(0.035, size.h - 0.06, tint, Math.cos(angle) * size.x * reach, 0, Math.sin(angle) * size.z * reach);
      leg.rotation.set(Math.sin(angle) * -0.1, 0, Math.cos(angle) * 0.1);
      group.add(leg);
    }
  } else {
    group.add(box(size.x * 2.1, size.h * 0.95, size.z * 2.2, '#c69a68'));
    group.add(box(size.x * 2.12, size.h * 0.97, 0.12, PAINTS[color]));
  }
  return group;
}
