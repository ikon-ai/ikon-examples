/** What a fighter does. The numbers are those of Move in Rules/Moves.cs. */
export const MOVES = ['stand', 'circle', 'away', 'duck', 'jump', 'dodge', 'brace', 'coil', 'belly', 'grab', 'tickle', 'pie', 'roll', 'reel', 'giggle', 'fly', 'sit', 'cheer', 'sulk'] as const;
export type MoveName = (typeof MOVES)[number];

export const PHASES = ['entrance', 'fight', 'roundOver', 'corner', 'over'] as const;
export type PhaseName = (typeof PHASES)[number];

/** Happened in Rules/Bout.cs. */
export const HAPPENED = ['bell', 'windup', 'hit', 'clash', 'blocked', 'evaded', 'missed', 'splat', 'behind', 'ropes', 'dizzy', 'roundEnd', 'boutEnd', 'tired', 'obeyed', 'refused', 'sulked', 'moved', 'waited'] as const;
/** Said in Hall.cs, from 100 on. */
export const SAID = ['fighter', 'coach', 'announcer', 'crowd', 'voice', 'answer'] as const;
export type CueName = (typeof HAPPENED)[number] | (typeof SAID)[number];

export const cueName = (kind: number): CueName | undefined => (kind >= 100 ? SAID[kind - 100] : HAPPENED[kind]);

/** The numbers of one fighter, in the order in which Hall.State writes them. */
export const FIELDS = ['x', 'z', 'vx', 'vz', 'facing', 'balance', 'ceiling', 'breath', 'nerve', 'trust', 'move', 'age', 'windup', 'strike', 'recover', 'force', 'blind', 'sulk', 'side', 'cheer'] as const;
export type FighterNow = Record<(typeof FIELDS)[number], number>;

export interface Moment {
  time: number;
  phase: PhaseName;
  round: number;
  rounds: [number, number];
  winner: number;
  left: number;
  pace: number;
  fighters: [FighterNow, FighterNow];
}

export function readFighters(data: Uint8Array): [FighterNow, FighterNow] {
  const view = new DataView(data.buffer, data.byteOffset, data.byteLength);
  return [0, 1].map((who) => Object.fromEntries(FIELDS.map((name, i) => [name, view.getFloat32((who * FIELDS.length + i) * 4, true)]))) as [FighterNow, FighterNow];
}

/** What the page knows about a corner besides what changes all the time. */
export interface CornerInfo {
  kind: string;
  name: string;
  coach: string;
  isPerson: boolean;
  plasters: number[];
  medals: number;
}

/** The colours of the two corners, here and in CornermanApp.View.cs. */
export const CORNERS = [
  { color: '#2456E6', light: '#7FA2FF', dark: '#16358F' },
  { color: '#F0442E', light: '#FF9A84', dark: '#9E2415' },
] as const;
