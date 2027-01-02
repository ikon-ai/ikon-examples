import { DODGING, SPECIAL, THROWING, type Hands } from './rules/move';

export type Deed = 'dodge' | 'throw' | 'leap';
type Key = Deed | 'left' | 'right' | 'up' | 'down';

const KEYS: Record<string, Key> = {
  ArrowLeft: 'left',
  KeyA: 'left',
  ArrowRight: 'right',
  KeyD: 'right',
  ArrowUp: 'up',
  KeyW: 'up',
  ArrowDown: 'down',
  KeyS: 'down',
  Space: 'dodge',
  ShiftLeft: 'dodge',
  KeyJ: 'throw',
  Enter: 'throw',
  KeyE: 'leap',
  KeyK: 'leap',
};
const BITS: Record<Deed, number> = { dodge: DODGING, throw: THROWING, leap: SPECIAL };

/** Milliseconds that a short press is held for, so that it is never lost between two frames and works a little too early. */
const SHORTEST = 110;

/** What somebody at this page does, with keys, a mouse or fingers. */
export class Controls {
  /** A dialog is open: the keys are for the page. */
  isOff = false;
  /** What has been done at least once, so that the hints can go. */
  readonly tried = new Set<'move' | Deed>();
  private readonly held = new Set<string>();
  private readonly pressedAt = new Map<Deed, number>();
  private thumb: { x: number; y: number } | null = null;

  constructor(private readonly canvas: HTMLElement) {
    window.addEventListener('keydown', this.down);
    window.addEventListener('keyup', this.up);
    window.addEventListener('blur', this.letGo);
    window.addEventListener('pointerup', this.lift);
    canvas.addEventListener('pointerdown', this.press);
    canvas.addEventListener('contextmenu', this.quiet);
  }

  /** The thumb that moves, each way -1 to 1, or null when it is lifted. */
  steer(to: { x: number; y: number } | null) {
    this.thumb = to;
    if (to && Math.hypot(to.x, to.y) > 0.3) this.tried.add('move');
  }

  touch(deed: Deed, isDown: boolean) {
    this.hold(deed, 'finger', isDown);
  }

  /** yaw: the way the camera looks. Up is towards the boss. */
  read(yaw: number, now = performance.now()): Hands {
    if (this.isOff) return { x: 0, z: 0, buttons: 0 };
    const has = (key: Key) => [...this.held].some((h) => h.startsWith(`${key} `));
    let right = (has('right') ? 1 : 0) - (has('left') ? 1 : 0);
    let ahead = (has('up') ? 1 : 0) - (has('down') ? 1 : 0);
    if (this.thumb) [right, ahead] = [this.thumb.x, -this.thumb.y];
    const long = Math.max(1, Math.hypot(right, ahead));
    const [sin, cos] = [Math.sin(yaw), Math.cos(yaw)];
    // As the server gets it, or the two would drift apart
    const round = (v: number) => Math.round((v / long) * 100) / 100;
    let buttons = 0;
    for (const deed of ['dodge', 'throw', 'leap'] as const) if (has(deed) || now - (this.pressedAt.get(deed) ?? -1e9) < SHORTEST) buttons |= BITS[deed];
    return { x: round(ahead * sin - right * cos), z: round(ahead * cos + right * sin), buttons };
  }

  close() {
    window.removeEventListener('keydown', this.down);
    window.removeEventListener('keyup', this.up);
    window.removeEventListener('blur', this.letGo);
    window.removeEventListener('pointerup', this.lift);
    this.canvas.removeEventListener('pointerdown', this.press);
    this.canvas.removeEventListener('contextmenu', this.quiet);
  }

  private hold(key: Key, by: string, isDown: boolean) {
    if (!isDown) {
      this.held.delete(`${key} ${by}`);
      return;
    }
    if (key === 'dodge' || key === 'throw' || key === 'leap') {
      if (!this.held.has(`${key} ${by}`)) this.pressedAt.set(key, performance.now());
      this.tried.add(key);
    } else this.tried.add('move');
    // One press is one dodge, but whoever holds the button goes on throwing
    if (key === 'throw' || !(key === 'dodge' || key === 'leap')) this.held.add(`${key} ${by}`);
  }

  private readonly letGo = () => {
    this.held.clear();
    this.thumb = null;
  };

  private readonly quiet = (e: Event) => e.preventDefault();

  private readonly down = (e: KeyboardEvent) => {
    const key = KEYS[e.code];
    const isElsewhere = e.target instanceof HTMLElement && e.target.closest('input, textarea, button, a, [contenteditable]');
    if (!key || this.isOff || isElsewhere || e.metaKey || e.ctrlKey || e.altKey) return;
    e.preventDefault();
    if (!e.repeat) this.hold(key, e.code, true);
  };

  private readonly up = (e: KeyboardEvent) => {
    const key = KEYS[e.code];
    if (key) this.hold(key, e.code, false);
  };

  private readonly press = (e: PointerEvent) => {
    // The arena gets the keys back from whatever had them
    if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
    if (e.pointerType !== 'mouse' || this.isOff) return;
    this.hold(e.button === 2 ? 'dodge' : 'throw', 'mouse', true);
  };

  private readonly lift = (e: PointerEvent) => {
    if (e.pointerType === 'mouse') this.hold('throw', 'mouse', false);
  };
}
