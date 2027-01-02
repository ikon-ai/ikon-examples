// The shapes that the server sends: Library/Sheet.cs

/** One clause of a version */
export interface Line {
  /** Its label, when it carries a number of its own */
  l: string;
  /** Whether it is a heading */
  h: boolean;
  t: string;
  /** The stretches of its words that went (old version) or came (new version) */
  m: [number, number][];
}

export interface Signal {
  /** The first four are read from the changed words. 'pointer', 'under' and 'term' come from the pairing, and 'more' counts those that the card does not name */
  kind: 'notOut' | 'notIn' | 'duty' | 'number' | 'pointer' | 'under' | 'term' | 'more';
  old: string;
  new: string;
}

export interface Hunk {
  old: string;
  new: string;
}

export interface Card {
  id: number;
  kind: 'changed' | 'added' | 'removed';
  /** How many clauses it is: more than one for a run that came or went together */
  parts: number;
  moved: boolean;
  oldLabel: string;
  newLabel: string;
  heading: string;
  topic: string;
  signals: Signal[];
  hunks: Hunk[];
  /** For a reader with a link: the words are left out, because words that stayed the same stand among them */
  held?: boolean;
}

export interface Quiet {
  /** 'moved' is a clause that moved and differs in nothing else. Any other kind may have moved as well */
  kind: 'moved' | 'renumbered' | 'formatting' | 'reference' | 'capitals' | 'joined';
  moved?: boolean;
  oldLabel: string;
  newLabel: string;
  /** Its place in the new version, or -1 */
  row: number;
  /** Its place in the old version, or -1 */
  oldRow: number;
}

export interface Note {
  id: number;
  text: string;
  topic: string;
  favours: string;
  weight: string;
  refused: string;
}

export interface Notes {
  done: boolean;
  /** How many changes are over the number that a comparison explains */
  left: number;
  refused: number;
  notes: Note[];
}

export interface View {
  oldName: string;
  newName: string;
  parties: string[];
  old?: Line[];
  new?: Line[];
  /** Old place, new place, number of the change or 0, why it is set aside (0 to 4), and a number that the two lines of a moved clause share */
  rows?: number[][];
  changes: Card[];
  quiet?: Quiet[];
  quietCount?: number;
  /** Only in what a reader with a link gets */
  notes?: Notes;
}

export interface Answer {
  change: number;
  question: string;
  sentences: string[];
  refused: number;
  /** The model said that the two versions do not answer the question */
  none?: boolean;
}
