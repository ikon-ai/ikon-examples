import type { Stroke } from './card';

/** A line that somebody drew a moment ago takes about as long to appear as it took to draw. */
const POINTS_A_SECOND = 75;
const LONGEST_LINE = 1.6;
const BETWEEN_LINES = 0.12;

interface Pen {
  waiting: Stroke[];
  /** Seconds into the line that is being drawn. Below 0 the pen is on its way to it. */
  at: number;
}

/** Shows the others' lines one after the other, with the pen that draws them. */
export class LivePens {
  private readonly pens = new Map<string, Pen>();

  /** @param onDrawn Called when a line is finished. */
  constructor(private readonly onDrawn: (id: string, stroke: Stroke) => void) {}

  add(id: string, strokes: Stroke[]) {
    const pen = this.pens.get(id);
    if (pen) pen.waiting.push(...strokes);
    else if (strokes.length > 0) this.pens.set(id, { waiting: [...strokes], at: 0 });
  }

  /** Finishes everything at once, for when lines are taken back meanwhile. */
  finish(id: string) {
    const pen = this.pens.get(id);
    this.pens.delete(id);
    pen?.waiting.forEach((s) => this.onDrawn(id, s));
  }

  forget(id: string) {
    this.pens.delete(id);
  }

  update(dt: number) {
    for (const [id, pen] of [...this.pens]) {
      // Many lines at once are drawn faster, so that nobody lags behind for long
      pen.at += dt * Math.max(1, pen.waiting.length / 6);
      while (pen.waiting.length > 0 && pen.at >= this.secondsOf(pen.waiting[0])) {
        const done = pen.waiting.shift()!;
        pen.at -= this.secondsOf(done) + BETWEEN_LINES;
        this.onDrawn(id, done);
      }
      if (pen.waiting.length === 0) this.pens.delete(id);
    }
  }

  private secondsOf(stroke: Stroke) {
    return Math.min(LONGEST_LINE, stroke.points.length / 3 / POINTS_A_SECOND);
  }

  /** The part of a line that can be seen now, with the pen at its end. */
  partOf(id: string): Stroke | null {
    const pen = this.pens.get(id);
    const stroke = pen?.waiting[0];
    if (!pen || !stroke) return null;
    const count = Math.max(1, Math.ceil((Math.max(0, pen.at) / this.secondsOf(stroke)) * (stroke.points.length / 3)));
    return { ...stroke, points: stroke.points.slice(0, count * 3) };
  }

  get isBusy() {
    return this.pens.size > 0;
  }
}
