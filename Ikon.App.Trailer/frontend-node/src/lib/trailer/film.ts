export interface Piece {
  kind: 'card' | 'shot' | 'title';
  start: number;
  seconds: number;
  shot: number;
  words: string;
}

/** A trailer as TrailerNodes.ToScreen writes it. Times are in seconds from its start. */
export interface Film {
  id: string;
  title: string;
  tagline: string;
  release: string;
  letters: string;
  music: string | null;
  seconds: number;
  titleAt: number;
  shots: { picture: string | null; clip: string | null }[];
  pieces: Piece[];
  voices: { url: string; at: number; seconds: number }[];
}
