// The shapes that the server sends: Rules/Board.cs, Rules/Prover.cs and Rules/Scoring.cs

export type Kind = 'price' | 'lower' | 'higher' | 'yesNo' | 'date';
export type State = 'pending' | 'stated' | 'notStated' | 'notProven' | 'twoReadings' | 'partRead';
/** 'unread' and 'twoReadings' are not out: the offer has not been read for everything that is scored, or waits for its owner to choose a reading, so it is not ranked */
export type OutWhy = 'none' | 'notStated' | 'saysNo' | 'overLimit' | 'underLimit' | 'notProven' | 'twoReadings' | 'unread';

export interface Requirement {
  id: string;
  text: string;
  kind: Kind;
  weight: number;
  isMust: boolean;
  unit: string;
  limit: number | null;
}

export interface Terms {
  quantity: number;
  months: number;
  currency: string;
  vatPercent: number | null;
}

export interface Head {
  id: string;
  name: string;
  pages: number;
}

export interface Span {
  block: number;
  start: number;
  end: number;
}

export interface Evidence {
  quote: string;
  page: number;
  hasPages: boolean;
  paragraph: number;
  spans: Span[];
  beside: string;
  besideSpans: Span[];
  sum: string;
  why: string;
  claimed: string;
}

export interface Cell {
  req: string;
  state: State;
  shown: string;
  value: number | null;
  claim: string;
  why: string;
  caution: string;
  evidence: Evidence[];
  readings: string[];
  notes: string[];
  /** For a cell with two readings: the line that a choice settles */
  pickLine: number;
  /** Only a part of the offer has been read for this requirement */
  isPartRead: boolean;
}

export interface Table {
  requirements: Requirement[];
  terms: Terms;
  offers: Head[];
  /** For each offer, a cell for each requirement */
  cells: Cell[][];
  ratesDay: string;
}

export interface Standing {
  offer: string;
  out: OutWhy;
  outReq: string;
  /** Tenths of a point for each requirement, 0 to 1000 */
  points: number[];
  total: number;
  rank: number;
}

export interface Verdict {
  winner: string;
  runnerUp: string;
  margin: number;
  decider: string;
}

export interface Flip {
  req: string;
  from: number;
  to: number;
  /** The offer that would win, or "" when the change would make two offers level at the top */
  winner: string;
}

export interface Ranking {
  standings: Standing[];
  verdict: Verdict;
  flip: Flip | null;
}

export interface Block {
  /** The page it is on, from 1 */
  p: number;
  /** Whether it is a heading */
  h: boolean;
  t: string;
}

/** A stretch of a block that a cell rests on */
export interface Mark {
  start: number;
  end: number;
  /** Whether it belongs to the cell that is selected */
  lit: boolean;
  /** Whether it belongs to the line of that cell that is selected */
  on: boolean;
  /** "offer requirement line", to select the cell and its line by pressing its words */
  cell: string;
}
