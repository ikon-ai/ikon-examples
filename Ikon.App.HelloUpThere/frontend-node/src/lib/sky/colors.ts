import * as THREE from 'three';

/** The light of each god. The same order as ColorNames in LiveWorld.cs. */
export const GOD_COLORS = ['#ffb938', '#2fd0c1', '#ff7fa8', '#a17bff', '#a5e045', '#5f92ff', '#ff8263', '#5ce3a5'];

export const godColor = (index: number) => GOD_COLORS[Math.max(0, index) % GOD_COLORS.length];

/** The air at one time of day. */
export interface Hour {
  top: THREE.Color;
  middle: THREE.Color;
  low: THREE.Color;
  sun: THREE.Color;
  soft: THREE.Color;
  /** How strong the soft light is that has no direction. */
  softness: number;
}

const hour = (top: string, middle: string, low: string, sun: string, soft: string, softness: number): Hour => ({
  top: new THREE.Color(top),
  middle: new THREE.Color(middle),
  low: new THREE.Color(low),
  sun: new THREE.Color(sun),
  soft: new THREE.Color(soft),
  softness,
});

/** The look of the day where the camera is. A remix changes the mood of the world here. */
export const DAY = hour('#3f9fc4', '#9adbd8', '#ffe2b8', '#fff0d2', '#bfdcf0', 0.95);
export const DUSK = hour('#4b3f96', '#dd6f7f', '#ffc07a', '#ffa45c', '#d3a6dc', 1.05);
export const NIGHT = hour('#0e1038', '#2a2163', '#64438f', '#8fa6ff', '#858ae6', 0.85);

export function mixHour(out: Hour, a: Hour, b: Hour, t: number): Hour {
  for (const key of ['top', 'middle', 'low', 'sun', 'soft'] as const) out[key].copy(a[key]).lerp(b[key], t);
  out.softness = a.softness + (b.softness - a.softness) * t;
  return out;
}

export const newHour = () => hour('#000000', '#000000', '#000000', '#000000', '#000000', 1);
