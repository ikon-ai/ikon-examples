// The story as the server sends it (Press/Story.cs, Press/Findings.cs, Press/Figures.cs)
export interface Piece {
  text: string;
  fact?: string | null;
}

export interface Line {
  pieces: Piece[];
  marks: string[];
  isDesk: boolean;
}

export interface Series {
  name: string;
  values: (number | null)[];
  texts: string[];
}

export interface Chart {
  kind: 'columns' | 'line' | 'bars' | 'pair' | 'grid';
  title: string;
  labels: string[];
  series: Series[];
  // How many rows fall in each square: [column from the left, row from the bottom, rows]. A story kept by an older version has none
  grid?: { columns: number; rows: number; xFrom: number; xTo: number; yFrom: number; yTo: number; cells: number[][] } | null;
  xName: string;
  yName: string;
  note: string;
  levels?: { label: string; value: number; text: string }[] | null;
}

export interface Part {
  finding: string;
  heading: string;
  chart: Chart;
  lines: Line[];
}

export interface Measure {
  op: string;
  across: string;
}

export interface Term {
  name: string;
  value: number;
  text: string;
  from: Measure;
}

export interface Fact {
  key: string;
  name: string;
  value: number;
  text: string;
  shape: 'number' | 'percent' | 'times' | 'count' | 'link';
  says: string;
  marks: string[];
  working: { op: string; terms: Term[] };
}

export interface Story {
  headline: Line;
  standfirst: Line;
  parts: Part[];
  facts: Fact[];
  limits: string[];
  leftOut: string[];
  isDeskOnly: boolean;
  rows: number;
  columns: number;
}

// The rows behind one number of a figure's working (FrontPageApp.Desk.cs, RowsOf)
export interface Rows {
  story: string;
  version: number;
  fact: string;
  term: number;
  problem?: string;
  heads?: string[];
  numbers?: boolean[];
  rows?: string[][];
  count?: number;
  more?: number;
  again?: string;
  matches?: boolean;
}
