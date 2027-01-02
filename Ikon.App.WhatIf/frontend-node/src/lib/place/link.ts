import { appMessaging } from '@ikonai/sdk';
import { PlaceClockMessage } from '../../generated/protocol/place-clock';
import { PlaceDayMessage } from '../../generated/protocol/place-day';
import { PlaceHandMessage, type PlaceHand } from '../../generated/protocol/place-hand';
import { type Day, readDay } from './day';

export interface Hand {
  color: number;
  side: number;
  x: number;
  z: number;
  /** When it was heard of last, on this page's clock. */
  at: number;
}

const HAND_LASTS = 4000;

/** What the server sends: the days of both versions, the time, and other people's hands. */
export class Link {
  readonly days: (Day | null)[] = [null, null];
  readonly hands = new Map<number, Hand>();
  onDay: (side: number, day: Day | null) => void = () => undefined;
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly subscriptions: { close: () => void }[];
  private clock = { day: 0, minute: 0, pace: 0, at: 0 };

  constructor(client: Parameters<typeof appMessaging>[0]) {
    this.messaging = appMessaging(client);
    this.subscriptions = [
      this.messaging.on(PlaceDayMessage, (m) => {
        if (m.Side !== 0 && m.Side !== 1) return;
        this.days[m.Side] = m.IsThere ? readDay(m) : null;
        this.onDay(m.Side, this.days[m.Side]);
      }),
      this.messaging.on(PlaceClockMessage, (m) => {
        this.clock = { day: m.Day, minute: m.Minute, pace: m.Pace, at: performance.now() };
      }),
      this.messaging.on(PlaceHandMessage, (m) => {
        if (m.Side < 0) this.hands.delete(m.Person);
        else this.hands.set(m.Person, { color: m.Color, side: m.Side, x: m.X, z: m.Z, at: performance.now() });
      }),
    ];
  }

  get pace() {
    return this.clock.pace;
  }

  /** The time in the business now, in minutes from midnight. */
  minute() {
    const { minute, pace, at } = this.clock;
    const ends = this.days[0]?.ends ?? Infinity;
    return Math.min(ends, minute + ((performance.now() - at) / 1000) * pace);
  }

  freshHands() {
    const now = performance.now();
    for (const [person, hand] of this.hands) if (now - hand.at > HAND_LASTS) this.hands.delete(person);
    return this.hands;
  }

  point(side: number, x: number, z: number) {
    const hand: PlaceHand = { Person: 0, Color: 0, Side: side, X: x, Z: z };
    void this.messaging.send(PlaceHandMessage, hand);
  }

  close() {
    this.subscriptions.forEach((s) => s.close());
  }
}
