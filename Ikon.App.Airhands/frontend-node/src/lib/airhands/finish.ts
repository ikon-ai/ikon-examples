export type Pattern = 'Plain' | 'Spots' | 'Stripes' | 'Swirl' | 'Speckle' | 'Fade' | 'Bands';
export type Surface = 'Clear' | 'Frosted' | 'Pearly' | 'Milky';
export type DetailKind = 'Knob' | 'Handle' | 'Spout' | 'Foot' | 'Eye' | 'Leaf' | 'Ring' | 'Bead';

export interface Detail {
  kind: DetailKind;
  /** The grain it sits on. */
  grain: number;
  color: string;
  size: number;
}

/** Colour, surface, name and small parts of a lump, as Rules/Finish.cs checks them. */
export interface Finish {
  name: string;
  color: string;
  second: string;
  pattern: Pattern;
  scale: number;
  surface: Surface;
  details: Detail[];
}

export const RAW: Finish = { name: '', color: '#FF8A3C', second: '#FFD166', pattern: 'Plain', scale: 0.5, surface: 'Clear', details: [] };

export const PATTERNS: Pattern[] = ['Plain', 'Spots', 'Stripes', 'Swirl', 'Speckle', 'Fade', 'Bands'];
export const SURFACES: Surface[] = ['Clear', 'Frosted', 'Pearly', 'Milky'];

/** The same colours as People in Rules/Words.cs. */
export const PEOPLE = ['#4FE3D2', '#FF6FB5', '#FFE45C', '#B49BFF', '#A6EB5F', '#6CBBFF', '#FF8E72', '#FFF4E0'];
export const personColor = (color: number) => PEOPLE[((color % PEOPLE.length) + PEOPLE.length) % PEOPLE.length];

/** Reads the bytes Shape.cs writes: for each grain x, y, z as 16-bit numbers, heat and piece. */
export function readGrains(bytes: Uint8Array, into: { x: number[]; y: number[]; z: number[]; heat: number[] }): number {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const n = Math.floor(bytes.byteLength / 8);
  for (let i = 0; i < n; i++) {
    into.x[i] = view.getInt16(i * 8, true) / 8192;
    into.y[i] = view.getInt16(i * 8 + 2, true) / 8192;
    into.z[i] = view.getInt16(i * 8 + 4, true) / 8192;
    into.heat[i] = view.getUint8(i * 8 + 6) / 255;
  }
  return n;
}

export function fromBase64(text: string): Uint8Array {
  const raw = atob(text);
  const bytes = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return bytes;
}
