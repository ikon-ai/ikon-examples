/** What the server shows this page (BlackoutApp.Play.cs, Show). */
export interface Thing {
  id: number;
  kind: string;
  label: string;
}

export interface LockView {
  kind: 'find' | 'code' | 'order';
  title: string;
  task: string;
  /** The clues this page holds. Other pages hold others. */
  clues: string[];
  /** How many clues are on other people's pages. */
  elsewhere: number;
  wires: number[];
  wired: number[];
  keypad: boolean;
  hintsLeft: number;
  noHint: string | null;
}

export interface State {
  n: number;
  stage: 'lobby' | 'looking' | 'found' | 'play' | 'won' | 'lost';
  isOwn: boolean;
  isLooker: boolean;
  things: Thing[];
  people: number;
  inRoom: boolean;
  left: number;
  total: number;
  at: number;
  locks: number;
  /** The things whose lock is open. */
  opened: number[];
  mistakes: number;
  hints: number;
  lock: LockView | null;
  line: { id: number; words: string } | null;
  flash: { id: number; outcome: string; thing: number } | null;
  canLook: boolean;
  noGiveUp: string | null;
  isEscapeLost: boolean;
}

export const EMPTY: State = {
  n: 0,
  stage: 'lobby',
  isOwn: false,
  isLooker: false,
  things: [],
  people: 1,
  inRoom: false,
  left: 480,
  total: 480,
  at: 0,
  locks: 0,
  opened: [],
  mistakes: 0,
  hints: 0,
  lock: null,
  line: null,
  flash: null,
  canLook: true,
  noGiveUp: null,
  isEscapeLost: false,
};

export function readState(json: unknown): State {
  if (typeof json !== 'string' || !json) return EMPTY;
  try {
    return { ...EMPTY, ...(JSON.parse(json) as Partial<State>) };
  } catch {
    return EMPTY;
  }
}

/** "7:05" */
export function clock(seconds: number): string {
  const whole = Math.max(0, Math.ceil(seconds));
  return `${Math.floor(whole / 60)}:${String(whole % 60).padStart(2, '0')}`;
}
