/** A mountain as the server checked it (Rules/Mountain.cs). */
export interface Mountain {
  id: string;
  name: string;
  seed: number;
  length: number;
  bumps: number;
  shape: { pitch: number; width: number; turn: number }[];
  gates: { at: number; side: number }[];
  jumps: { at: number; side: number; size: number }[];
  trees: { kind: TreeKind; color: string; amount: number; onSlope: number };
  look: {
    sunHeight: number;
    sunSide: number;
    sun: string;
    light: number;
    sky: string;
    horizon: string;
    shade: string;
    snow: string;
    accent: string;
    glow: string;
    glowAmount: number;
    haze: number;
    clouds: number;
    stars: number;
    aurora: number;
    peaks: PeakKind;
  };
  weather: { kind: WeatherKind; amount: number; wind: number };
}

export type TreeKind = 'pine' | 'birch' | 'bare' | 'candy' | 'crystal' | 'mushroom' | 'palm';
export type PeakKind = 'alps' | 'volcano' | 'domes' | 'spires';
export type WeatherKind = 'clear' | 'snow' | 'embers' | 'petals' | 'fireflies';
