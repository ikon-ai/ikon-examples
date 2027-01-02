import * as THREE from 'three';
import { type Lump, type Paint, smooth, type Vec } from './sculpt';

/** Everything that makes one creature look like itself. Heights are in metres from the floor. */
export interface Design {
  lumps: Lump[];
  /** Rays to the skin start here. */
  middle: Vec;
  paint: Paint;
  /** The height at which the head begins, or a long neck with a head of its own on it. */
  neck: number;
  long?: { from: Vec; to: Vec; color: string; head: Lump[]; paint: Paint };
  belly: Vec;
  belt: number;
  eyes: { at: Vec; size: number };
  brow: string;
  mouth: { y: number; wide: number; kind: 'mouth' | 'beak'; lip: string; teeth?: number };
  arm: { at: Vec; long: number; thick: number; hand: number; color: string; palm: string };
  leg: { at: Vec; thick: number; foot: Vec; color: string; sole: string };
  /** How deep the voice is, for the sounds it makes. */
  tone: number;
  extras: 'nostrils' | 'moustache' | 'feathers' | 'wool' | 'none';
}

const c = (hex: string) => new THREE.Color(hex);

/** One colour below another, with a patch of a third on the belly. */
function coat(low: string, high: string, patch: string, at: Vec, size: Vec, more?: Paint): Paint {
  const [a, b, p] = [c(low), c(high), c(patch)];
  return (place, normal, to) => {
    to.copy(a).lerp(b, smooth(0.2, 1.9, place.y));
    const d = Math.hypot((place.x - at[0]) / size[0], (place.y - at[1]) / size[1]);
    if (place.z > at[2]) to.lerp(p, 1 - smooth(0.86, 1.04, d));
    more?.(place, normal, to);
  };
}

const spots = (color: string, list: [number, number, number, number][]): Paint => {
  const ink = c(color);
  return (place, _, to) => {
    for (const [x, y, z, r] of list) to.lerp(ink, 0.75 * (1 - smooth(r * 0.82, r, Math.hypot(place.x - x, place.y - y, place.z - z))));
  };
};

const cheeks = (color: string, x: number, y: number, r: number): Paint => {
  const blush = c(color);
  return (place, _, to) => {
    if (place.z > 0.1) to.lerp(blush, 0.6 * (1 - smooth(0, r, Math.hypot(Math.abs(place.x) - x, place.y - y))));
  };
};

const both = (...paints: Paint[]): Paint => (place, normal, to) => paints.forEach((p) => p(place, normal, to));

const muzzle = (color: string, x: number, y: number, z: number): Paint => {
  const skin = c(color);
  return (place, _, to) => {
    to.lerp(skin, smooth(z - 0.05, z + 0.07, place.z) * (1 - smooth(0.95, 1.05, Math.hypot(place.x / x, (place.y - y) / 0.42))));
  };
};

export const DESIGNS: Record<string, Design> = {
  hippo: {
    lumps: [
      { at: [0, 0.84, 0.06], size: [0.93, 0.76, 0.86] },
      { at: [0, 1.36, 0], size: [0.74, 0.6, 0.64], melt: 0.4 },
      { at: [0, 1.86, 0.12], size: [0.6, 0.46, 0.54], melt: 0.25 },
      { at: [0, 1.7, 0.6], size: [0.62, 0.36, 0.42], melt: 0.22 },
      { at: [0.27, 1.93, 0.86], size: [0.14, 0.13, 0.13], melt: 0.12, twin: true },
      { at: [0.29, 2.18, 0.32], size: [0.2, 0.2, 0.19], melt: 0.14, twin: true },
      { at: [0.47, 2.3, 0], size: [0.13, 0.18, 0.09], melt: 0.07, twin: true },
    ],
    middle: [0, 1.4, 0.1],
    paint: both(coat('#7A52D8', '#9A74EE', '#DCC8FF', [0, 0.86, 0.2], [0.6, 0.55, 1]), muzzle('#FF9DBD', 0.75, 1.72, 0.62), cheeks('#FF8FB0', 0.52, 1.72, 0.2)),
    neck: 1.5,
    belly: [0, 0.85, 0.75],
    belt: 0.56,
    eyes: { at: [0.27, 2.22, 0.42], size: 0.165 },
    brow: '#6B4BB8',
    mouth: { y: 1.62, wide: 0.42, kind: 'mouth', lip: '#C55F88', teeth: 2 },
    arm: { at: [0.68, 1.36, 0.1], long: 0.92, thick: 0.23, hand: 0.25, color: '#8E66E6', palm: '#DCC8FF' },
    leg: { at: [0.42, 0.45, 0.02], thick: 0.3, foot: [0.3, 0.16, 0.38], color: '#7A52D8', sole: '#FFB3CB' },
    tone: 0.62,
    extras: 'nostrils',
  },
  frog: {
    lumps: [
      { at: [0, 0.7, 0], size: [0.88, 0.62, 0.78] },
      { at: [0, 1.22, 0.1], size: [0.94, 0.52, 0.68], melt: 0.3 },
      { at: [0.45, 1.72, 0.2], size: [0.29, 0.29, 0.28], melt: 0.14, twin: true },
    ],
    middle: [0, 1.0, 0.05],
    paint: both(coat('#4FB52F', '#8EDB3A', '#F6F2A2', [0, 0.72, 0.2], [0.62, 0.56, 1]), spots('#2F8F3A', [[0.5, 1.2, -0.45, 0.16], [-0.42, 1.38, -0.42, 0.13], [0.1, 1.5, -0.45, 0.12], [-0.72, 0.9, -0.35, 0.14], [0.78, 0.85, -0.2, 0.11], [-0.1, 0.95, -0.72, 0.17]]), cheeks('#FF9E4A', 0.68, 1.2, 0.2)),
    neck: 0.98,
    belly: [0, 0.72, 0.7],
    belt: 0.42,
    eyes: { at: [0.45, 1.78, 0.33], size: 0.225 },
    brow: '#2C7A2B',
    mouth: { y: 1.2, wide: 0.62, kind: 'mouth', lip: '#2F8F3A' },
    arm: { at: [0.74, 0.98, 0.12], long: 0.84, thick: 0.15, hand: 0.21, color: '#7FD037', palm: '#F6F2A2' },
    leg: { at: [0.46, 0.38, 0], thick: 0.22, foot: [0.33, 0.1, 0.44], color: '#5DBE33', sole: '#F6F2A2' },
    tone: 1.5,
    extras: 'none',
  },
  walrus: {
    lumps: [
      { at: [0, 0.88, 0], size: [1.0, 0.86, 0.9] },
      { at: [0, 1.5, 0.02], size: [0.76, 0.66, 0.66], melt: 0.45 },
      { at: [0, 2.0, 0.12], size: [0.52, 0.44, 0.48], melt: 0.25 },
      { at: [0.2, 1.84, 0.52], size: [0.28, 0.22, 0.22], melt: 0.1, twin: true },
    ],
    middle: [0, 1.4, 0.06],
    paint: both(coat('#2C8C9C', '#4FB6BF', '#C6F0E6', [0, 0.92, 0.2], [0.68, 0.64, 1]), cheeks('#FF8F8F', 0.42, 1.95, 0.14)),
    neck: 1.66,
    belly: [0, 0.92, 0.8],
    belt: 0.6,
    eyes: { at: [0.2, 2.13, 0.47], size: 0.115 },
    brow: '#FFF3DC',
    mouth: { y: 1.67, wide: 0.17, kind: 'mouth', lip: '#1C6470' },
    arm: { at: [0.74, 1.42, 0.08], long: 0.94, thick: 0.23, hand: 0.27, color: '#43A9B4', palm: '#C6F0E6' },
    leg: { at: [0.42, 0.42, 0], thick: 0.28, foot: [0.3, 0.12, 0.42], color: '#2C8C9C', sole: '#C6F0E6' },
    tone: 0.5,
    extras: 'moustache',
  },
  bird: {
    lumps: [
      { at: [0, 1.06, -0.04], size: [0.8, 0.66, 0.86] },
      { at: [0, 1.32, 0.3], size: [0.42, 0.42, 0.4], melt: 0.3 },
      { at: [0, 1.25, -0.7], size: [0.4, 0.36, 0.36], melt: 0.3 },
    ],
    middle: [0, 1.08, -0.02],
    paint: coat('#E85D04', '#FFB627', '#FFE39A', [0, 1.0, 0.2], [0.48, 0.44, 1]),
    neck: 9,
    long: {
      from: [0, 1.5, 0.42], to: [0, 2.42, 0.42], color: '#FF9FB6',
      head: [{ at: [0, 0, 0], size: [0.34, 0.33, 0.36] }, { at: [0, -0.1, 0.18], size: [0.24, 0.18, 0.2], melt: 0.15 }],
      paint: both((_, __, to) => to.set('#FF9FB6'), cheeks('#F0527A', 0.24, -0.1, 0.12)),
    },
    belly: [0, 1.0, 0.7],
    belt: 0.8,
    eyes: { at: [0.17, 0.12, 0.27], size: 0.17 },
    brow: '#C2365C',
    mouth: { y: -0.08, wide: 0.17, kind: 'beak', lip: '#FF7A1A' },
    arm: { at: [0.72, 1.28, 0], long: 0.8, thick: 0.17, hand: 0.2, color: '#FFA41B', palm: '#FFE39A' },
    leg: { at: [0.3, 0.7, 0], thick: 0.1, foot: [0.2, 0.07, 0.36], color: '#FF9FB6', sole: '#F0527A' },
    tone: 1.3,
    extras: 'feathers',
  },
  yak: {
    lumps: [
      { at: [0, 0.9, -0.02], size: [0.98, 0.8, 0.88] },
      { at: [0, 1.38, -0.04], size: [0.78, 0.62, 0.66], melt: 0.4 },
      { at: [0, 1.78, 0.26], size: [0.56, 0.5, 0.5], melt: 0.25 },
      { at: [0, 1.54, 0.66], size: [0.42, 0.29, 0.3], melt: 0.16 },
      { at: [0.62, 1.86, 0.1], size: [0.24, 0.1, 0.12], melt: 0.08, twin: true },
    ],
    middle: [0, 1.35, 0.1],
    paint: both(coat('#8E3B1C', '#C65F2A', '#E9A35E', [0, 0.9, 0.2], [0.5, 0.5, 1]), muzzle('#FFE3C6', 0.5, 1.54, 0.72)),
    neck: 1.46,
    belly: [0, 0.88, 0.8],
    belt: 0.58,
    eyes: { at: [0.23, 1.86, 0.66], size: 0.135 },
    brow: '#7A2E14',
    mouth: { y: 1.45, wide: 0.24, kind: 'mouth', lip: '#B4694C' },
    arm: { at: [0.72, 1.34, 0.08], long: 0.92, thick: 0.23, hand: 0.24, color: '#B4532A', palm: '#4A2A22' },
    leg: { at: [0.42, 0.45, 0], thick: 0.29, foot: [0.27, 0.17, 0.32], color: '#8E3B1C', sole: '#4A2A22' },
    tone: 0.7,
    extras: 'wool',
  },
};
