/** What the server tells about an errand (TownNodes.cs). */
export interface Cast {
  id: string;
  stage: 'briefing' | 'asking' | 'refused' | 'running' | 'paused' | 'wrapping' | 'done';
  runners: string[];
  /** A page has no host until its name has been checked, and never when it was not fit to show. Its shape says nothing about the name. */
  pages: { id: number; host: string; shape: string; title: string; runner: number }[];
  /** The pages that the choices come from, the best choice first. */
  picks: { name: string; page: number }[];
}

export type StepKind = 'setOut' | 'search' | 'found' | 'go' | 'note' | 'toss' | 'closed' | 'again' | 'steer' | 'pause' | 'resume' | 'home' | 'done';

export interface Step {
  at: number;
  kind: StepKind;
  runner: number;
  page: number;
  text: string;
}

export const readStep = ([at, kind, runner, page, text]: [number, StepKind, number, number, string]): Step => ({ at, kind, runner, page, text });
