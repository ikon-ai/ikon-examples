import { BOOST, BRAKE, DRIFT, GAS } from './rules/drive';
import type { Hands } from './run';

const KEYS: Record<string, 'left' | 'right' | 'gas' | 'brake' | 'boost' | 'drift'> = {
  ArrowLeft: 'left',
  KeyA: 'left',
  ArrowRight: 'right',
  KeyD: 'right',
  ArrowUp: 'gas',
  KeyW: 'gas',
  ArrowDown: 'brake',
  KeyS: 'brake',
  Space: 'boost',
  ShiftLeft: 'drift',
  ShiftRight: 'drift',
};

/** Seconds after which somebody who does nothing has gone away. */
export const AWAY = 6;

export type Pedal = 'gas' | 'brake' | 'boost' | 'drift';

/** Braking in a turn with the foot on the gas starts a slide. */
export function toFlags(pedals: ReadonlySet<string>, hand: number): number {
  const isDrift = pedals.has('drift') || (pedals.has('gas') && pedals.has('brake') && Math.abs(hand) > 30);
  return (pedals.has('gas') ? GAS : 0) | (isDrift ? DRIFT | GAS : pedals.has('brake') ? BRAKE : 0) | (pedals.has('boost') ? BOOST : 0);
}

/** What the driver at this page does, with keys or with fingers. */
export class Controls {
  /** Nobody drives until somebody has touched something. */
  isUsed = false;
  onUse: () => void = () => undefined;
  /** A dialog is open, or no race is on: the keys are for the page. */
  isOff = true;
  private readonly keys = new Set<string>();
  private readonly fingers = new Set<string>();
  private thumb: number | null = null;
  private hand = 0;
  /** Seconds without any key or finger. */
  private idle = 0;

  constructor() {
    window.addEventListener('keydown', this.down);
    window.addEventListener('keyup', this.up);
    window.addEventListener('blur', this.letGo);
  }

  /** The thumb that steers, -1 to 1, or null when it is lifted. */
  steer(to: number | null) {
    this.thumb = to;
    if (to !== null) this.use();
  }

  press(pedal: Pedal, isDown: boolean) {
    if (isDown) {
      this.fingers.add(pedal);
      this.use();
    } else this.fingers.delete(pedal);
  }

  read(dt: number, speed: number): Hands | null {
    if (!this.isUsed) return null;
    // Somebody who has gone away gives the car back to the computer
    this.idle = this.keys.size + this.fingers.size === 0 && this.thumb === null ? this.idle + dt : 0;
    if (this.idle > AWAY) {
      this.release();
      return null;
    }
    const left = this.keys.has('left') ? 1 : 0;
    const right = this.keys.has('right') ? 1 : 0;
    if (this.thumb !== null) this.hand = this.thumb;
    else {
      // A key is all or nothing, so the wheel turns under it, more slowly at speed
      const want = (right - left) * (1 - 0.18 * Math.min(1, speed / 60));
      const quick = (want === 0 || Math.sign(want) !== Math.sign(this.hand) ? 9 : 5.2) * dt;
      this.hand += Math.max(-quick, Math.min(quick, want - this.hand));
    }
    const pedals = new Set([...this.keys, ...this.fingers]);
    // With fingers the gas is always on unless the brake is held, so there is one button less to hold
    if (this.isTouch && !pedals.has('brake')) pedals.add('gas');
    const hand = Math.round(this.hand * 100);
    return { hand, flags: toFlags(pedals, hand) };
  }

  isTouch = false;

  /** Every finger is off the screen, because its buttons are gone. */
  lift() {
    this.fingers.clear();
    this.thumb = null;
  }

  release() {
    this.isUsed = false;
    this.idle = 0;
    this.letGo();
  }

  close() {
    window.removeEventListener('keydown', this.down);
    window.removeEventListener('keyup', this.up);
    window.removeEventListener('blur', this.letGo);
  }

  private readonly letGo = () => {
    this.keys.clear();
    this.fingers.clear();
    this.thumb = null;
  };

  private readonly down = (e: KeyboardEvent) => {
    const key = KEYS[e.code];
    const isTyping = e.target instanceof HTMLElement && e.target.closest('input, textarea, [contenteditable]');
    if (!key || this.isOff || isTyping || e.metaKey || e.ctrlKey || e.altKey) return;
    // Space would press the button that was pressed last, and arrows would scroll
    e.preventDefault();
    this.isTouch = false;
    this.keys.add(key);
    this.use();
  };

  private readonly up = (e: KeyboardEvent) => {
    const key = KEYS[e.code];
    if (key) this.keys.delete(key);
  };

  private use() {
    if (this.isUsed) return;
    this.isUsed = true;
    this.onUse();
  }
}
