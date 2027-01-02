import type { Cast, Step } from './errand';
import { REPLAY } from './look';
import type { Town } from './town';

/** Decides when the town is told about each step: at once while an errand runs, and in quick order when a finished one is shown again. */
export class Show {
  private told = 0;
  private clock = 0;
  private times: number[] | null = null;
  private id = '';

  constructor(private readonly town: Town) {}

  /** @param again Counts up each time somebody wants to see it from the beginning. */
  tell(cast: Cast, steps: Step[], again: number) {
    const id = `${cast.id}/${again}`;
    const isNew = id !== this.id;
    if (isNew) {
      this.id = id;
      this.told = 0;
      this.clock = 0;
      this.times = cast.stage === 'done' && steps.length > 0 ? timesOf(steps) : null;
      this.town.rush = this.times ? 1.7 : 1;
      this.town.begin(cast);
    } else this.town.tell(cast);

    if (this.times && steps.length > this.times.length) {
      // It was sent out again while it was shown
      while (this.told < this.times.length) this.town.play(steps[this.told++], true);
      this.times = null;
      this.town.rush = 1;
    }
    if (this.times) return;
    // Who comes in the middle sees what has been done, and goes on from there
    const past = isNew ? steps.length - 2 : 0;
    for (; this.told < steps.length; this.told++) this.town.play(steps[this.told], this.told < past);
  }

  move(dt: number, steps: Step[]) {
    if (!this.times) return;
    this.clock += dt * 1000;
    while (this.told < this.times.length && this.times[this.told] <= this.clock) this.town.play(steps[this.told++]);
  }
}

/** Long waits are cut short, so that minutes pass in seconds. */
function timesOf(steps: Step[]): number[] {
  let sum = 300;
  const times = steps.map((step, i) => {
    const gap = i === 0 ? 0 : step.at - steps[i - 1].at;
    return (sum += Math.min(REPLAY.longestGap, Math.max(REPLAY.shortestGap, gap * 0.25)));
  });
  const squeeze = Math.min(1, REPLAY.longest / sum);
  return times.map((t) => t * squeeze);
}
