/** What the server sends a page, as LooseScrewApp.Show writes it. */
export interface Diagram {
  act: string;
  part: string;
  way: string;
  count: number;
  tool: string;
}

export interface Step {
  do: string;
  result: string;
  minutes: number;
  caution: string;
  d: Diagram;
}

export interface Card {
  fault: string;
  minutes: number;
  items: { name: string; isPart: boolean }[];
  steps: Step[];
}

export interface State {
  mode: 'bench' | 'job';
  moment: string;
  phase: '' | 'looking' | 'unsure' | 'asking' | 'writing' | 'nocard' | 'card' | 'steps' | 'done' | 'refused';
  sample: string;
  photo: string;
  thing: string;
  says: string;
  question: { n: number; of: number; text: string; options: string[] } | null;
  card: Card | null;
  have: number[];
  step: number;
  check: { looks: 'right' | 'notyet' | 'canttell'; says: string } | null;
  isChecking: boolean;
  stuck: string;
  refusals: { why: string; who: string; now: string }[];
  samples: { key: string; name: string; minutes: number; steps: number }[];
  line: { id: number; seconds: number } | null;
  isUnsaved: boolean;
  isUnread: boolean;
}

export interface Heard {
  id: number;
  what: string;
  words: string;
}

export interface SentCard {
  thing: string;
  card: Card;
  /** One of the app's sample jobs, which people wrote. Missing on a card that was given its link before the app kept this. */
  isSample?: boolean;
}

const EMPTY: State = {
  mode: 'bench',
  moment: '',
  phase: '',
  sample: '',
  photo: '',
  thing: '',
  says: '',
  question: null,
  card: null,
  have: [],
  step: 0,
  check: null,
  isChecking: false,
  stuck: '',
  refusals: [],
  samples: [],
  line: null,
  isUnsaved: false,
  isUnread: false,
};

function parse<T>(json: string): T | null {
  if (!json) return null;
  try {
    return JSON.parse(json) as T;
  } catch {
    // What can't be read is treated as nothing sent: the page shows its empty state until the next message
    return null;
  }
}

export const readState = (json: string): State => ({ ...EMPTY, ...(parse<Partial<State>>(json) ?? {}) });
export const readHeard = (json: string): Heard | null => parse<Heard>(json);
export const readCard = (json: string): SentCard | null => parse<SentCard>(json);
