/** What the server sends a page (RotaApp.Show.cs). A page gets only what its reader may see. */
export type Day = { w: string; n: number; m: string; isWeekend: boolean };

export type Person = {
  id: string;
  name: string;
  /** The contract's hours: the manager's and the person's own, null for everybody else. */
  hours: number | null;
  hasSkill: boolean;
  isClaimed: boolean;
  isTaken: boolean;
  nights: number;
  weekends: number;
  shifts: number;
  perWeek: number;
  /** Fair shares are the manager's and the person's own: null for everybody else. */
  fairNights: number | null;
  fairWeekends: number | null;
};

export type Wish = { id: string; p: number; say: string; isMust: boolean; canBeMust: boolean; state: 'waiting' | 'taken'; by: 'manager' | 'person'; words: string | null; paid: number };

export type Trade = { id: string; text: string; state: 'asked' | 'agreed'; isMine: boolean; isForMe: boolean };

export type Draft = { state: 'hearing' | 'reading' | 'ready' | 'refused'; words: string; rules: { sayMust: string; sayWish: string; isMust: boolean; canBeMust: boolean }[]; whyNot: string | null; isPartly: boolean };

/** points is null for a team member: what it would cost with somebody else is made of that person's wishes. */
export type Other = { p: number; name: string; ok: boolean; points: number | null; why: string[] };

export type Open = {
  p: number;
  d: number;
  k: number;
  title: string;
  reasons: { text: string; points: number }[];
  others: Other[];
  blocked: number;
  free: number;
  trades: { p: number; d: number; text: string }[] | null;
  /** How many more trades there are than are listed. */
  moreTrades: number;
};

export type Conflict = { isProven: boolean; text: string; wishes: string[]; fixes: { id: string; text: string }[]; advice: string; tried: number; candidates: number };

export type TeamLink = { id: string; name: string; url: string; isMine: boolean };

export type Board = {
  mode: 'example' | 'team';
  role: 'manager' | 'staff' | 'guest';
  isPreview: boolean;
  /** Not signed in: what this person saves belongs to this browser. */
  isGuest: boolean;
  me: number;
  /** Counts up with every change of the plan. A press that names cells sends it along, and is refused when the plan has changed since. */
  epoch: number;
  team: { name: string; v: string; start: string; days: Day[]; weekday: number[]; weekend: number[]; skill: string; needsSkill: boolean };
  people: Person[];
  rows: string[];
  need: number[][];
  changed: string[];
  marks: string[];
  shorts: string[];
  /** The shifts that have nobody with the skill they need. */
  unled: string[];
  /** Cells were moved by hand, or a trade was approved, since the plan was last solved. Saved with the team. */
  isMoved: boolean;
  broken: number;
  breaks: { text: string; p: number; d: number }[] | null;
  made: { tries: number; ms: number; seed: number; hitLimit: boolean } | null;
  points: number;
  isSolving: boolean;
  isStale: boolean;
  /** The team could not be saved after several tries. Saving goes on being tried. */
  isUnsaved: boolean;
  /** Something of the team was given up and is not saved. */
  isLost: boolean;
  canUndo: boolean;
  conflict: Conflict | null;
  notes: { text: string; fix: string }[] | null;
  wishes: Wish[];
  trades: Trade[];
  draft: Draft | null;
  open: Open | null;
  isListening: boolean;
  notice: string | null;
  /** Counts up when the server has taken this page's team form. */
  formDone: number;
  isSaving: boolean;
  teams: TeamLink[];
  fair: { nights: number[]; weekends: number[]; hours: number[] };
  labour: { rest: number; week: number; breakAfter: number; breakHours: number; daysInARow: number; nightsInARow: number; shifts: { name: string; hours: string; paid: number }[] };
  limits: { people: number; name: number; words: number; seconds: number; startMin: string; startMax: string };
  csv: string;
};

export type State = Board | { mode: 'loading' | 'gone' | 'unread' };

/** What dropping the shift that was picked up would do, for each cell it can go to: how many rules it breaks or breaks more (n), the first of them, the points it adds, and how many rules the whole plan would break after it (left). */
export type Targets = { from: string; cells: Record<string, { n: number; t: string; p: number; left: number }> };

export type Act = (what: string, more?: Record<string, unknown>) => void;

function parse<T>(json: unknown): T | null {
  if (typeof json !== 'string' || json.length === 0) return null;
  try {
    return JSON.parse(json) as T;
  } catch {
    // A page that cannot read what it was sent shows nothing rather than half of it
    return null;
  }
}

export const readState = (json: unknown) => parse<State>(json);
export const readTargets = (json: unknown) => parse<Targets>(json);

export const SHIFTS = ['E', 'L', 'N'] as const;
export const SHIFT_NAMES = ['Early', 'Late', 'Night'] as const;

/** The shift in a cell of a row, or -1 for a day off. */
export const shiftAt = (row: string, day: number) => SHIFTS.indexOf(row[day] as (typeof SHIFTS)[number]);
