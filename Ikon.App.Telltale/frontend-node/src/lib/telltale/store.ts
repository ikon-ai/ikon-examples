import { appMessaging } from '@ikonai/sdk';
import { PlantBeatMessage } from '../../generated/protocol/plant-beat';
import { PlantPastMessage } from '../../generated/protocol/plant-past';

export const LINES = 3;
export const PER_LINE = 12;
export const EACH = LINES * PER_LINE;
export const TICKS_PER_SECOND = 4;

/** How many readings of each sensor a page keeps: six minutes, which is what the largest chart shows. */
export const KEPT = 6 * 60 * TICKS_PER_SECOND;

const TICK_MS = 1000 / TICKS_PER_SECOND;


/** The readings a page has: the last six minutes of every sensor, placed by their tick, so a message that comes twice or out of order does no harm. */
export class Readings {
  private readonly rows = new Float32Array(KEPT * EACH).fill(NaN);
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly subscriptions: { close: () => void }[];
  private arrivedAt = 0;

  /**
   * The names of a line's sensors as a recording's columns have them, in the order of the server's Gauge. The wall sets them from the list the server sends,
   * so the file that is saved here has the column names that the upload knows.
   */
  gauges: string[] = [];

  shift = -1;
  /** The tick of the newest reading, or -1. */
  latest = -1;
  /** The tick of the oldest reading that is kept. */
  oldest = 0;

  constructor(client: Parameters<typeof appMessaging>[0]) {
    this.messaging = appMessaging(client);
    this.subscriptions = [
      this.messaging.on(PlantBeatMessage, (m) => this.take(m.Shift, m.Tick, m.Readings, false)),
      this.messaging.on(PlantPastMessage, (m) => this.take(m.Shift, m.First, m.Readings, m.IsFirst)),
    ];
  }

  close() {
    this.subscriptions.forEach((s) => s.close());
  }

  /** When the newest reading came, for the page to notice that none comes any more. */
  get age() {
    return this.latest < 0 ? Infinity : performance.now() - this.arrivedAt;
  }

  private take(shift: number, first: number, bytes: Uint8Array, isFirst: boolean) {
    if (shift !== this.shift) {
      // Another shift: what the page had is of another time
      this.rows.fill(NaN);
      this.latest = -1;
      this.oldest = first;
      this.shift = shift;
    } else if (isFirst) {
      // The past, sent anew after the page was away. Its rows follow each other without a gap, so what is older than its first is dropped
      // and what is newer is overwritten or is a reading that overtook it
      this.oldest = first;
    }
    const count = Math.floor(bytes.byteLength / 4 / EACH);
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    for (let r = 0; r < count; r++) {
      const tick = first + r;
      if (tick < 0 || tick <= this.latest - KEPT) continue;
      const at = (tick % KEPT) * EACH;
      for (let i = 0; i < EACH; i++) this.rows[at + i] = view.getFloat32((r * EACH + i) * 4, true);
      if (tick > this.latest) {
        // Rows between the last one and this one were lost: they are no readings
        for (let gap = Math.max(this.latest + 1, tick - KEPT + 1); gap < tick; gap++) this.rows.fill(NaN, (gap % KEPT) * EACH, (gap % KEPT) * EACH + EACH);
        this.latest = tick;
        this.arrivedAt = performance.now();
      }
    }
    if (this.latest >= 0) this.oldest = Math.max(this.oldest, this.latest - KEPT + 1, 0);
  }

  /** One reading, or NaN where the page has none. */
  at(tick: number, sensor: number): number {
    if (tick > this.latest || tick < this.oldest || tick < 0) return NaN;
    return this.rows[(tick % KEPT) * EACH + sensor];
  }

  /**
   * Where the right edge of every chart is, in ticks and parts of a tick. It runs a tick behind the newest reading and moves with the clock,
   * so a trace glides from one reading to the next and does not step four times a second.
   */
  edge(now: number): number {
    if (this.latest < 0) return -1;
    return Math.min(this.latest, this.latest - 1 + (now - this.arrivedAt) / TICK_MS);
  }

  /** The readings as a CSV file that the upload takes back: a column of seconds and one for each sensor that has readings. */
  csv(): string {
    if (this.latest < 0 || this.gauges.length !== PER_LINE) return '';
    const has = Array.from({ length: EACH }, (_, i) => !Number.isNaN(this.at(this.latest, i)));
    const head = ['seconds'];
    has.forEach((yes, i) => yes && head.push(`L${Math.floor(i / PER_LINE) + 1}.${this.gauges[i % PER_LINE]}`));
    const lines = [head.join(',')];
    for (let tick = this.oldest; tick <= this.latest; tick++) {
      const cells = [((tick - this.oldest) / TICKS_PER_SECOND).toFixed(2)];
      let isWhole = true;
      for (let i = 0; i < EACH; i++) {
        if (!has[i]) continue;
        const value = this.at(tick, i);
        isWhole &&= !Number.isNaN(value);
        cells.push(value.toFixed(3));
      }
      // A row that was lost on the way is left out, and is a gap in the file as it was on the wall
      if (isWhole) lines.push(cells.join(','));
    }
    return lines.join('\n') + '\n';
  }
}

/** The readings of the wall that is on this page, for the button that saves them. */
export const onPage: { readings: Readings | null } = { readings: null };
