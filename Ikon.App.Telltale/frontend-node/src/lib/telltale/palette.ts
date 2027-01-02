// The colours of branding/brand.md, of the theme in TelltaleApp.cs and of telltale.css
export const WALL = '#0A0E13';
export const PANEL = '#10161D';
export const RAISED = '#18212B';
export const HAIRLINE = '#232E3A';
export const WHITE = '#E6EDF3';
export const SLATE = '#8593A3';
export const CYAN = '#6FC3D8';
export const AMBER = '#F5B544';
export const RED = '#FF5747';

export const LABEL_FONT = '"Barlow Condensed", "Arial Narrow", sans-serif';
export const FIGURE_FONT = '"JetBrains Mono", ui-monospace, Menlo, monospace';

/** A colour of the palette with an opacity. */
export function fade(hex: string, alpha: number): string {
  const n = parseInt(hex.slice(1), 16);
  return `rgba(${n >> 16}, ${(n >> 8) & 255}, ${n & 255}, ${alpha})`;
}
