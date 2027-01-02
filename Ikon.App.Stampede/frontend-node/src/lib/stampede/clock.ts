import { RATE, type State } from './wire';

const STEP = 1000 / RATE;

/**
 * The server's clock as this page knows it. Every state names the server step it is of, and the one that travelled fastest tells best how far the
 * two clocks are apart.
 */
export class Clock {
  private readonly heard: number[] = [];
  private apart = 0;
  private hasHeard = false;

  hear(tick: number) {
    this.heard.push(tick * STEP - performance.now());
    if (this.heard.length > 30) this.heard.shift();
    this.apart = Math.max(...this.heard);
    this.hasHeard = true;
  }

  /** The server step that is on now, with its fraction. */
  now(): number {
    return this.hasHeard ? (performance.now() + this.apart) / STEP : 0;
  }

  /** Steps into the phase of a state, now. */
  at(state: State): number {
    if (state.left < 0) return 0;
    // A phone hears the state a few times a second, and a lost one doubles the wait, so the page counts on by itself for a while
    return state.length - state.left + Math.max(0, Math.min(40, this.now() - state.tick));
  }
}
