/** The colours of the aeroplanes, in the order of Callsign.cs. */
export const PLANE_COLORS = ['#D93A3F', '#2F62C9', '#F2B531', '#2E8B57', '#EE7FA6', '#F4F1EA', '#F0762E', '#1F9AA0', '#8361C5', '#8FD6B4', '#9E1F45', '#A9B4C2'];

export const colorOf = (color: number) => PLANE_COLORS[((color % PLANE_COLORS.length) + PLANE_COLORS.length) % PLANE_COLORS.length];

/** How the aeroplanes fly. */
export const FLIGHT = {
  slowest: 26,
  fastest: 74,
  /** Degrees. */
  bank: 60,
  /** Degrees a second. */
  pitchRate: 46,
  /** Height of the middle of the aeroplane above its wheels. */
  legs: 1.35,
};

export const TAU = Math.PI * 2;
export const RAD = Math.PI / 180;
export const clamp = (v: number, low = 0, high = 1) => Math.min(high, Math.max(low, v));
export const mix = (a: number, b: number, t: number) => a + (b - a) * t;
export const smooth = (a: number, b: number, v: number) => {
  const t = clamp((v - a) / (b - a));
  return t * t * (3 - 2 * t);
};
/** The way from one heading to another, -180 to 180. */
export const turn = (from: number, to: number) => ((((to - from + 180) % 360) + 360) % 360) - 180;

/** Numbers that are the same every time, for things that stand somewhere. */
export function randomFrom(seed: number) {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
