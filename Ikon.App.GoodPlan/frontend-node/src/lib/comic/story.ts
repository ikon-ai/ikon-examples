export interface Line {
  text: string;
  voice: string;
  seconds: number;
}

export interface Panel {
  caption: Line;
  noise: string;
  sound: string;
  picture: string;
  isDrawn: boolean;
}

/** A comic as ComicNodes.cs writes it. */
export interface Story {
  id: string;
  name: string;
  hero: string;
  plan: Line;
  title: string;
  outcome: 'Works' | 'Half' | 'Backfires';
  label: string;
  quote: string;
  reason: Line;
  points: number;
  panels: Panel[];
}

/** Where the telling is: the plan, the three panels, the verdict, or the whole page when nothing is told. */
export const WHOLE = -1;
export const PLAN = 0;
export const VERDICT = 4;

/** The picture and its sound come first, and the narrator this many seconds later. The show on the server has the same numbers. */
export const BEFORE_WORDS = 0.55;
export const AFTER_WORDS = 0.6;

/** A line without a voice stays long enough to be read. */
export const secondsOf = (line: Line) => (line.seconds > 0 ? line.seconds : 1.2 + line.text.length * 0.055);

export function lineAt(story: Story, step: number): Line {
  if (step === PLAN) return story.plan;
  return step === VERDICT ? story.reason : (story.panels[step - 1]?.caption ?? story.plan);
}

const ENDINGS = { Works: 'Tada', Half: 'Honk', Backfires: 'Trombone' };

export function soundAt(story: Story, step: number): string {
  if (step === PLAN) return 'Whoosh';
  return step === VERDICT ? ENDINGS[story.outcome] : (story.panels[step - 1]?.sound ?? '');
}
