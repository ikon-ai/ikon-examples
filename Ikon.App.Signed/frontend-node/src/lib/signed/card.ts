/** A page of the card, in its own units. */
export const PAGE = { width: 1000, height: 1400 };

/** The piece of paper that one signer has. It is this wide, and as high as what is on it. */
export const PIECE_WIDTH = 460;

export const PENS = ['ink', 'ballpoint', 'felt', 'crayon', 'gold'] as const;
export type Pen = (typeof PENS)[number];

export const PEN_NAMES: Record<Pen, string> = { ink: 'Ink', ballpoint: 'Ballpoint', felt: 'Felt tip', crayon: 'Crayon', gold: 'Gold' };

export const INKS = ['#2B1B66', '#1D5AC4', '#D43128', '#17734A', '#E86A17', '#D93A86', '#6A3F22', '#F0AE1E'];
export const INK_NAMES = ['Violet', 'Blue', 'Red', 'Green', 'Orange', 'Pink', 'Brown', 'Yellow'];

/** Fonts for words that are typed. How large each is written, and how far apart its lines are. */
export const HANDS = [
  { font: 'Caveat', size: 47, lead: 44 },
  { font: 'Covered By Your Grace', size: 45, lead: 45 },
  { font: 'Patrick Hand', size: 39, lead: 45 },
  { font: 'Gochi Hand', size: 41, lead: 44 },
  { font: 'Kalam', size: 34, lead: 47 },
  { font: 'Reenie Beanie', size: 58, lead: 41 },
];

export interface Stroke {
  pen: Pen;
  color: number;
  /** x, y and pressure (0 to 1) of each point, one after the other. */
  points: number[];
}

export interface Sticker {
  kind: number;
  x: number;
  y: number;
  size: number;
  turn: number;
}

export interface Signature {
  id: string;
  name: string;
  words: string;
  hand: number;
  color: number;
  strokes: Stroke[];
  stickers: Sticker[];
  photo: CanvasImageSource | null;
  height: number;
}

/** Where the server has put a signature. */
export interface Spot {
  id: string;
  page: number;
  x: number;
  y: number;
  width: number;
  turn: number;
}

export interface Cover {
  title: string;
  /** Who it is for, for the envelope. */
  name: string;
  paper: string;
  /** The color of the inside pages. */
  inside: string;
  foil: 'gold' | 'silver' | 'copper';
  type: number;
  art: CanvasImageSource | null;
}

export interface SungWord {
  text: string;
  start: number;
  end: number;
}

export interface SungLine {
  words: SungWord[];
  start: number;
  end: number;
  /** The signatures it comes from. A chorus comes from everybody. */
  from: string[];
}

export interface Song {
  lines: SungLine[];
  seconds: number;
}

/** How many pages a card has. A leaf has two sides, so it is an even number. */
export const pagesFor = (spots: Spot[]) => Math.max(2, 2 * Math.ceil((1 + spots.reduce((last, s) => Math.max(last, s.page), 0)) / 2));
