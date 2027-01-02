import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import type { Look, Part } from './sandbox';

const geometries = new Map<string, THREE.BufferGeometry>();
const materials = new Map<string, THREE.MeshStandardMaterial>();
const texts = new Map<string, { map: THREE.CanvasTexture; wide: number }>();

const size = (v: number | undefined, otherwise = 1) => (typeof v === 'number' && Number.isFinite(v) && v > 0 ? Math.min(v, 500) : otherwise);

function starGeometry() {
  const outline = new THREE.Shape();
  for (let i = 0; i < 10; i++) {
    const far = i % 2 ? 0.27 : 0.5;
    const turn = (i / 10) * Math.PI * 2 + Math.PI / 2;
    outline[i ? 'lineTo' : 'moveTo'](Math.cos(turn) * far, Math.sin(turn) * far);
  }
  const g = new THREE.ExtrudeGeometry(outline, { depth: 0.12, bevelEnabled: true, bevelSize: 0.05, bevelThickness: 0.07, bevelSegments: 3 });
  g.translate(0, 0, -0.06);
  return g;
}

/** A geometry of size one with its middle at zero, except a box, whose corners would stretch with it. */
function geometry(shape: string, w: number, h: number, d: number): THREE.BufferGeometry {
  const round = (n: number) => Math.round(n * 50) / 50;
  const key = shape === 'box' ? `box ${round(w)} ${round(h)} ${round(d)}` : shape === 'capsule' ? `capsule ${round(h / w)}` : shape;
  let made = geometries.get(key);
  if (!made) {
    made =
      shape === 'ball' ? new THREE.SphereGeometry(0.5, 28, 20)
      : shape === 'cylinder' ? new THREE.CylinderGeometry(0.5, 0.5, 1, 32)
      : shape === 'cone' ? new THREE.ConeGeometry(0.5, 1, 28)
      : shape === 'capsule' ? new THREE.CapsuleGeometry(0.5, Math.max(0.01, h / w - 1), 6, 20)
      : shape === 'ring' ? new THREE.TorusGeometry(0.4, 0.1, 14, 36)
      : shape === 'star' ? starGeometry()
      : new RoundedBoxGeometry(w, h, d, 3, Math.min(w, h, d) * 0.12);
    // A page that stays open for long shows boxes of many sizes, most of them only once
    if (geometries.size > 300) geometries.clear();
    geometries.set(key, made);
  }
  return made;
}

export function material(color: string, glow = 0, opacity = 1): THREE.MeshStandardMaterial {
  const key = `${color} ${glow.toFixed(2)} ${opacity.toFixed(2)}`;
  let made = materials.get(key);
  if (!made) {
    const c = new THREE.Color();
    try {
      c.set(color);
    } catch {
      c.set('#ffffff');
    }
    made = new THREE.MeshStandardMaterial({ color: c, roughness: 0.78, metalness: 0, emissive: c, emissiveIntensity: Math.min(2, Math.max(0, glow)), transparent: opacity < 1, opacity: Math.max(0, Math.min(1, opacity)), depthWrite: opacity > 0.6 });
    if (materials.size > 400) materials.clear();
    materials.set(key, made);
  }
  return made;
}

function textSprite(text: string, high: number, color: string): THREE.Sprite {
  const key = `${color} ${text}`;
  let made = texts.get(key);
  if (!made) {
    const canvas = document.createElement('canvas');
    const c = canvas.getContext('2d')!;
    const font = '700 96px "Bricolage Grotesque", system-ui, sans-serif';
    c.font = font;
    canvas.width = Math.min(2048, Math.ceil(c.measureText(text).width) + 40);
    canvas.height = 136;
    c.font = font;
    c.textBaseline = 'middle';
    c.textAlign = 'center';
    c.fillStyle = color;
    c.fillText(text, canvas.width / 2, 72);
    const map = new THREE.CanvasTexture(canvas);
    map.colorSpace = THREE.SRGBColorSpace;
    made = { map, wide: canvas.width / canvas.height };
    if (texts.size > 100) texts.clear();
    texts.set(key, made);
  }
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: made.map, transparent: true, depthWrite: false }));
  sprite.scale.set(high * made.wide, high, 1);
  return sprite;
}

// Grass on top, and rock that spreads out toward the seabed
function island(w: number, h: number, seed: number, grass: string): THREE.Group {
  const group = new THREE.Group();
  const r = w / 2;
  const wobble = (g: THREE.LatheGeometry, much: number) => {
    const p = g.attributes.position;
    for (let i = 0; i < p.count; i++) {
      const turn = Math.atan2(p.getZ(i), p.getX(i));
      const out = 1 + much * (Math.sin(turn * 3 + seed) * 0.6 + Math.sin(turn * 7 + seed * 2.3 + p.getY(i) * 0.8) * 0.4);
      p.setX(i, p.getX(i) * out);
      p.setZ(i, p.getZ(i) * out);
    }
    g.computeVertexNormals();
    // The first and the last side of the ring are the same place, and have to be lit the same
    const n = g.attributes.normal;
    const each = g.parameters.points.length;
    for (let i = 0, j = p.count - each; i < each; i++, j++) {
      const v = new THREE.Vector3(n.getX(i) + n.getX(j), n.getY(i) + n.getY(j), n.getZ(i) + n.getZ(j)).normalize();
      n.setXYZ(i, v.x, v.y, v.z);
      n.setXYZ(j, v.x, v.y, v.z);
    }
    return g;
  };
  const points = (list: [number, number][]) => list.map(([x, y]) => new THREE.Vector2(x, y));
  const top = new THREE.Mesh(wobble(new THREE.LatheGeometry(points([[0.001, 0], [r - 0.5, 0], [r - 0.12, -0.1], [r + 0.08, -0.36], [r + 0.02, -0.72], [r - 0.35, -0.9]].map(([x, y]) => [x, y] as [number, number]).reverse()), 72), 0.012), material(grass));
  top.position.y = h;
  const rock = new THREE.Mesh(wobble(new THREE.LatheGeometry(points([[r * 1.12, 0], [r * 1.05, h * 0.3], [r * 0.98, h * 0.6], [r - 0.45, h - 1.5], [r - 0.3, h - 0.6]]), 44), 0.035), material('#c9a27c'));
  group.add(rock, top);
  return group;
}

function mesh(p: Part): THREE.Object3D {
  const w = size(p.w);
  const h = size(p.h);
  const d = size(p.d);
  const color = typeof p.color === 'string' ? p.color : '#ffffff';
  if (p.shape === 'text' || (p.text && !p.shape)) {
    const sprite = textSprite(String(p.text ?? '?').slice(0, 60), h, color);
    sprite.position.set(p.x ?? 0, (p.y ?? 0) + h / 2, p.z ?? 0);
    return sprite;
  }
  const shape = p.shape ?? 'box';
  const made = new THREE.Mesh(geometry(shape, w, h, d), material(color, p.glow, p.opacity));
  if (shape === 'capsule') made.scale.setScalar(w);
  else if (['ball', 'cylinder', 'cone', 'ring', 'star'].includes(shape)) made.scale.set(w, h, d);
  made.position.set(p.x ?? 0, (p.y ?? 0) + h / 2, p.z ?? 0);
  made.rotation.set(p.rx ?? 0, p.ry ?? 0, p.rz ?? 0);
  made.castShadow = made.receiveShadow = (p.opacity ?? 1) > 0.5;
  return made;
}

/** A thing as it looks, standing on zero. */
export function build(look: Look, grass: string): THREE.Object3D {
  if (look.shape === 'island') {
    const made = island(look.w, look.h, look.id, look.color === '#ffffff' ? grass : (look.color ?? grass));
    made.traverse((o) => {
      o.castShadow = o.receiveShadow = true;
    });
    return made;
  }
  if (!Array.isArray(look.parts)) return mesh(look);
  const group = new THREE.Group();
  for (const part of look.parts.slice(0, 40)) if (part) group.add(mesh({ ...part, opacity: (part.opacity ?? 1) * (look.opacity ?? 1), glow: Math.max(part.glow ?? 0, look.glow ?? 0) }));
  return group;
}

/** Frees what only this thing used. Shared shapes and materials are kept for other things. */
export function drop(object: THREE.Object3D) {
  object.traverse((o) => {
    if (o instanceof THREE.Sprite) o.material.dispose();
    if (o instanceof THREE.Mesh && o.geometry instanceof THREE.LatheGeometry) o.geometry.dispose();
  });
}
