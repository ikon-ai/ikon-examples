/** A track as the server sends it. The C# side is Rules/Track.cs, which says what the numbers mean. */
export interface Track {
  id: string;
  name: string;
  seed: number;
  points: { x: number; z: number; y: number; w: number }[];
  road: { kind: 'asphalt' | 'planks' | 'stone'; color: string; lines: string; kerb: string; kerb2: string; wet: number };
  ground: { kind: 'grass' | 'sand' | 'rock' | 'snow' | 'water' | 'tiles' | 'checks' | 'planks'; color: string; color2: string; hills: number };
  walls: { color: string; stripe: string; glow: number };
  sky: { top: string; horizon: string; sun: string; shade: string; sunHeight: number; sunSide: number; light: number; haze: number; clouds: number; stars: number };
  weather: { kind: 'clear' | 'rain' | 'snow' | 'petals' | 'embers' | 'fireflies'; amount: number };
  lamps: { color: string; amount: number };
  things: Thing[];
}

export interface Thing {
  name: string;
  place: 'beside' | 'around' | 'far' | 'over';
  count: number;
  vary: number;
  parts: Part[];
}

export interface Part {
  shape: 'box' | 'cylinder' | 'cone' | 'ball' | 'ring' | 'pill' | 'dome';
  x: number;
  y: number;
  z: number;
  w: number;
  h: number;
  d: number;
  tilt: number;
  color: string;
  glow: number;
  shine: number;
}

export interface SeatInfo {
  number: number;
  client: number;
  name: string;
  driver: 'computer' | 'screen' | 'wheel';
}

/** One for each car. People get the last cars first, so the brightest colours are there. The same colours are in SlipstreamApp.View.cs. */
export const CAR_COLORS = ['#1D4B47', '#F4F1EA', '#6C5CE0', '#D9368B', '#2BB673', '#1FA6D9', '#F7B500', '#FF4B1F'];

/** The cars whose number is dark, because their colour is light. */
export const isLight = (seat: number) => [1, 4, 5, 6].includes(seat);

/** Numbers that look random and are the same every time for the same seed. */
export function randomFrom(seed: number) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export const ordinal = (n: number) => `${n}${n % 100 >= 11 && n % 100 <= 13 ? 'th' : (['th', 'st', 'nd', 'rd'][n % 10] ?? 'th')}`;

export function showTime(seconds: number) {
  const minutes = Math.floor(seconds / 60);
  const rest = (seconds - minutes * 60).toFixed(2);
  return minutes > 0 ? `${minutes}:${rest.padStart(5, '0')}` : rest;
}
