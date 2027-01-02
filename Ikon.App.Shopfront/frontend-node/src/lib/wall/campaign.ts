export type PieceId = 'Hero' | 'Post' | 'Story' | 'Banner' | 'Film' | 'Shop';
export type Slot = 'Headline' | 'Subline' | 'Post' | 'Story' | 'Banner' | 'Call' | 'FilmOne' | 'FilmTwo' | 'Name' | 'About' | 'PointOne' | 'PointTwo' | 'PointThree';
export type Typeface = 'Bricolage' | 'Fraunces' | 'Anton' | 'Unbounded' | 'Instrument' | 'Brush' | 'Baloo' | 'Space';
export type Words = Partial<Record<Slot, string>>;

export interface Look {
  typeface: Typeface;
  setting: 'Loud' | 'Calm' | 'Side';
  shape: 'Arch' | 'Circle' | 'Hill' | 'Stripes' | 'Tiles';
  palette: { paper: string; ink: string; accent: string; pop: string };
}

export interface Product {
  url: string;
  width: number;
  height: number;
  photo: string;
  photoWidth: number;
  photoHeight: number;
  /** Where the cut-out was in the photo, in fractions. */
  box: { left: number; top: number; right: number; bottom: number };
  /** Where it touches the table, in fractions of its width. */
  foot: { from: number; to: number };
  light: 'Even' | 'Left' | 'Right';
  angle: 'Level' | 'High' | 'Above';
}

export interface Scene {
  url: string;
  large: string;
  farEdge: number;
  nearEdge: number;
  isLost: boolean;
}

/** A campaign in one language, as WallNodes.cs sends it. */
export interface Campaign {
  language: string;
  words: Words;
  price: string;
  idea: string;
  tone: string;
  look: Look;
  product: Product;
  scenes: Partial<Record<PieceId, Scene>>;
}

export interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
}

/** The pieces at their real sizes. The numbers are those of Piece.cs. */
export const PIECES: Record<PieceId, { name: string; w: number; h: number; file: string }> = {
  Hero: { name: 'Hero picture', w: 2000, h: 1250, file: 'hero' },
  Shop: { name: 'Shop page', w: 1200, h: 1500, file: 'shop' },
  Post: { name: 'Square post', w: 1080, h: 1080, file: 'post' },
  Banner: { name: 'Banner', w: 1940, h: 500, file: 'banner' },
  Film: { name: 'Moving ad', w: 1080, h: 1350, file: 'film' },
  Story: { name: 'Story', w: 1080, h: 1920, file: 'story' },
};

/** The order in which they appear and are gone through. */
export const ORDER = Object.keys(PIECES) as PieceId[];

export interface Layout {
  w: number;
  h: number;
  at: Record<PieceId | 'Idea', Rect>;
}

/** All of them on one wide wall. */
export const WIDE: Layout = {
  w: 2730,
  h: 1532,
  at: {
    Hero: { x: 0, y: 0, w: 1440, h: 900 },
    Story: { x: 1472, y: 0, w: 506, h: 900 },
    Shop: { x: 2010, y: 0, w: 720, h: 900 },
    Post: { x: 0, y: 932, w: 600, h: 600 },
    Film: { x: 632, y: 932, w: 480, h: 600 },
    Banner: { x: 1144, y: 932, w: 1586, h: 409 },
    Idea: { x: 1144, y: 1373, w: 1586, h: 159 },
  },
};

/** The same wall for a phone, to scroll down. */
export const TALL: Layout = {
  w: 1080,
  h: 2907,
  at: {
    Hero: { x: 0, y: 0, w: 1080, h: 675 },
    Idea: { x: 0, y: 703, w: 1080, h: 250 },
    Story: { x: 0, y: 981, w: 526, h: 935 },
    Post: { x: 554, y: 981, w: 526, h: 526 },
    Film: { x: 554, y: 1535, w: 526, h: 657 },
    Shop: { x: 0, y: 1944, w: 526, h: 657 },
    Banner: { x: 0, y: 2629, w: 1080, h: 278 },
  },
};
