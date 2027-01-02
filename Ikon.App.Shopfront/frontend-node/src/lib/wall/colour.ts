export const rgb = (hex: string) => [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16)) as [number, number, number];

export function luminance([r, g, b]: [number, number, number]): number {
  const part = (v: number) => (v / 255 <= 0.03928 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4);
  return 0.2126 * part(r) + 0.7152 * part(g) + 0.0722 * part(b);
}

export const contrast = (a: number, b: number) => (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);

/** The one of the colours that is read best on another one. */
export const readable = (on: string, ...colours: string[]) =>
  colours.reduce((best, colour) => (contrast(luminance(rgb(colour)), luminance(rgb(on))) > contrast(luminance(rgb(best)), luminance(rgb(on))) ? colour : best));

export const fade = (hex: string, alpha: number) => `rgba(${rgb(hex).join(',')},${alpha})`;
