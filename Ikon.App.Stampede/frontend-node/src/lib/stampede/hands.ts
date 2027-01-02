import { appMessaging } from '@ikonai/sdk';
import { HerdInputMessage } from '../../generated/protocol/herd-input';
import { PLAY, type State } from './wire';

type Client = Parameters<typeof appMessaging>[0];

/**
 * The shortest time between two messages, in ms: a little under three a second, so that three in a row that arrive bunched still
 * fit into the second in which the server takes three (Show.MostInputs).
 */
const GAP = 350;
/** Seconds between two messages of a round in which nothing changes, so that a lost one is made up for. */
const AGAIN = 1;
/** Seconds between two messages that only say "this page is open and seen", so that the animal counts. */
const HELLO = 3;

/** What this page's person does, sent to the server at most three times a second. The server never sends it on. */
export class Hands {
  /** -1, up the screen, to 1. */
  steer = 0;
  hold = false;
  taps = 0;
  private beats: number[] = [];
  private round = -1;
  private isPlay = false;
  private sent = '';
  private sentAt = -GAP;
  private timer = 0;
  private later = 0;

  constructor(private readonly client: Client) {}

  start() {
    this.timer = window.setInterval(() => this.tell(false), GAP);
  }

  stop() {
    window.clearInterval(this.timer);
    window.clearTimeout(this.later);
    this.later = 0;
  }

  /** Follows the game. A new round, or the end of one, lets go of everything: a finger may still be down on a control that is gone. */
  follow(state: State) {
    const isPlay = state.phase === PLAY;
    if (state.round === this.round && isPlay === this.isPlay) return;
    this.round = state.round;
    this.isPlay = isPlay;
    this.steer = 0;
    this.hold = false;
    this.taps = 0;
    this.beats = [];
  }

  tap() {
    if (this.isPlay) this.taps++;
  }

  /** A tap of the beat round goes as soon as a message may: the server counts a beat a second after it, and each message has the last three taps. */
  beat(number: number, offMs: number) {
    if (!this.isPlay) return;
    this.beats.push(number & 255, Math.max(-127, Math.min(127, Math.round(offMs / 2))) & 255);
    this.beats = this.beats.slice(-6);
    this.tell(true);
  }

  /**
   * Sends what the person does now, when it is worth a message: something changed in a round, or it is time to say it again.
   * A message that would come too soon after the last one waits for its time, and then says what is true by then.
   *
   * @param isNow A control was pressed or let go, or the page was seen again: it is said also when nothing looks new.
   */
  tell(isNow: boolean) {
    // A page that nobody sees, such as a phone in a pocket, says nothing, and its animal is left out of the count
    if (document.visibilityState !== 'visible') return;
    const now = performance.now();
    const steer = Math.round(this.steer * 100);
    const what = this.isPlay ? `${this.round}/${steer}/${this.taps}/${this.hold}/${this.beats.join()}` : '';
    const isNew = this.isPlay && what !== this.sent;
    if (!isNow && !isNew && now - this.sentAt < (this.isPlay ? AGAIN : HELLO) * 1000) return;
    const wait = this.sentAt + GAP - now;
    if (wait > 0) {
      this.later ||= window.setTimeout(() => {
        this.later = 0;
        this.tell(true);
      }, wait);
      return;
    }
    this.sent = what;
    this.sentAt = now;
    appMessaging(this.client).send(HerdInputMessage, { Round: this.round, Steer: steer, Taps: this.taps, Hold: this.hold, Beats: Uint8Array.from(this.beats) });
  }
}
