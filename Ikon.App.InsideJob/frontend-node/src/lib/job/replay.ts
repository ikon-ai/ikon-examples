import type { Body } from './link';
import { turned } from './link';

/** What JobNodes.ToJson writes for a finished job. */
export interface ReplayData {
  id: string;
  name: string;
  moments: number;
  /** Base64 of Recorder's bytes. */
  path: string;
  /** Seconds of the night at each moment. */
  marks: number[];
  lines: { at: number; who: string; words: string; isBest: boolean }[];
  isDone: boolean;
  guards: number;
}

const EACH = 6;
const LASTS = 15; // seconds for the whole night
const REST = 2.5; // before it starts over

/** A night played again in a hurry. It stops for the best line and the answer to it. */
export class Reel {
  private readonly bytes: Uint8Array;
  private readonly quotes: ReplayData['lines'];
  private at = 0;
  private hold = 0;
  private said = 0;
  line: ReplayData['lines'][number] | null = null;

  constructor(readonly data: ReplayData) {
    this.bytes = Uint8Array.from(atob(data.path), (c) => c.charCodeAt(0));
    const best = data.lines.findIndex((l) => l.isBest);
    this.quotes = best < 0 ? [] : data.lines.slice(best, best + 2);
  }

  /** From 0 to 1. */
  get progress() {
    return this.data.moments < 2 ? 1 : Math.min(1, this.at / (this.data.moments - 1));
  }

  step(dt: number) {
    const { moments, marks } = this.data;
    if (this.hold > 0) {
      this.hold -= dt;
      return;
    }
    if (this.at >= moments - 1 && this.at > 0) {
      this.at = 0;
      this.said = 0;
    }
    this.line = null;
    this.at = Math.min(moments - 1, this.at + (dt * moments) / LASTS);
    const quote = this.quotes[this.said];
    if (quote && marks[Math.floor(this.at)] >= quote.at) {
      this.said++;
      this.line = quote;
      this.hold = 1.6 + quote.words.length / 24;
    } else if (this.at >= moments - 1) this.hold = REST;
  }

  body(who: number): Body | null {
    const { moments, guards } = this.data;
    if (!moments) return null;
    const i = Math.min(moments - 1, Math.floor(this.at));
    const [a, b] = [this.read(i, who, guards), this.read(Math.min(moments - 1, i + 1), who, guards)];
    if (a.floor !== b.floor || Math.hypot(a.x - b.x, a.z - b.z) > 6) return a;
    const t = this.at - i;
    const far = Math.hypot(a.x - b.x, a.z - b.z);
    return { ...a, x: a.x + (b.x - a.x) * t, z: a.z + (b.z - a.z) * t, heading: a.heading + turned(a.heading, b.heading) * t, speed: this.hold > 0 ? 0 : Math.min(4, far * 5) };
  }

  /** Every place where the sneaker has been until now. */
  trail(): { floor: number; x: number; z: number }[] {
    return Array.from({ length: Math.min(this.data.moments, Math.floor(this.at) + 1) }, (_, i) => this.read(i, 0, this.data.guards));
  }

  private read(moment: number, who: number, guards: number): Body {
    const at = (moment * (guards + 1) + who) * EACH;
    const b = this.bytes;
    return { floor: b[at], x: (b[at + 1] | (b[at + 2] << 8)) / 10, z: (b[at + 3] | (b[at + 4] << 8)) / 10, heading: (b[at + 5] / 256) * Math.PI * 2, speed: 0, doing: 0, notice: 0, doubt: 0, flags: 0 };
  }
}
