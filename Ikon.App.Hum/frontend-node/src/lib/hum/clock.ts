import type { appMessaging } from '@ikonai/sdk';
import { HumClockMessage } from '../../generated/protocol/hum-clock';

type Messaging = ReturnType<typeof appMessaging>;

const FIRST_ASKS = 8;
const EVERY_MS = 6000;
const KEPT = 12;

/**
 * The band's clock, the same on every device. The browser asks the server for the time again and again. The answer that came back
 * fastest is the best one, because it had the least time to go wrong on the way.
 */
export class Clock {
  private readonly answers: { trip: number; ahead: number }[] = [];
  private readonly timer: number;
  private readonly heard: ReturnType<Messaging['on']>;
  private asked = 0;
  private ahead = 0;

  constructor(private readonly messaging: Messaging) {
    this.heard = messaging.on(HumClockMessage, ({ Sent, Now }) => {
      const now = performance.now();
      this.answers.push({ trip: now - Sent, ahead: Now + (now - Sent) / 2 - now });
      if (this.answers.length > KEPT) this.answers.shift();
      const best = this.answers.reduce((a, b) => (b.trip < a.trip ? b : a));
      // A small correction is made slowly, so that nobody hears it
      const miss = best.ahead - this.ahead;
      this.ahead += this.answers.length < 3 || Math.abs(miss) > 40 ? miss : miss * 0.3;
    });
    this.timer = window.setInterval(() => this.ask(), 250);
    this.ask();
  }

  get isSet() {
    return this.answers.length > 0;
  }

  /** Milliseconds on the band's clock. */
  get now() {
    return performance.now() + this.ahead;
  }

  close() {
    window.clearInterval(this.timer);
    this.heard.close();
  }

  private ask() {
    this.asked++;
    if (this.asked > FIRST_ASKS && this.asked % (EVERY_MS / 250) !== 0) return;
    this.messaging.send(HumClockMessage, { Sent: performance.now(), Now: 0 });
  }
}
