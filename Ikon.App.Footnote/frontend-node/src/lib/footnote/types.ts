// The shapes that the server sends: Library/Checker.cs and FootnoteApp.Shelf.cs

export interface Block {
  /** The page it is on, from 1 */
  p: number;
  /** Whether it is a heading */
  h: boolean;
  t: string;
}

export interface Span {
  block: number;
  start: number;
  end: number;
}

export interface Note {
  number: number;
  doc: string;
  docName: string;
  page: number;
  hasPages: boolean;
  paragraph: number;
  quote: string;
  spans: Span[];
}

export interface Sentence {
  text: string;
  note: number;
}

export interface Refusal {
  why: string;
  count: number;
}

export interface Answer {
  question: string;
  sentences: Sentence[];
  notes: Note[];
  refused: Refusal[];
  isDone: boolean;
  /** No passage shares a word with the question, so no model was asked */
  isUnread?: boolean;
}

export interface DocTab {
  id: string;
  name: string;
}

/** A stretch of a block that a footnote lights */
export interface Mark {
  start: number;
  end: number;
  note: number;
  /** Whether the footnote's words begin here, so its number stands here */
  first: boolean;
}
