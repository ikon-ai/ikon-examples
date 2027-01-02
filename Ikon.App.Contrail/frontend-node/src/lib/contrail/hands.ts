import { clamp } from './look';

const PULL = 95;

const isTyping = (e: KeyboardEvent) => e.target instanceof HTMLElement && (e.target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName));

/** What the pilot does with keys, the mouse and fingers. */
export class Hands {
  /** -1 is left and 1 is right; -1 is down and 1 is up. */
  readonly stick = { x: 0, y: 0 };
  throttle = 0.6;
  isTrailOn = true;
  waveUntil = 0;
  /** A dialog is open, so the keys belong to it. */
  isBusy = false;
  /** Where a finger or the mouse holds the sky, for the ring on the screen. */
  held: { x: number; y: number; toX: number; toY: number } | null = null;
  hasFlown = false;
  private readonly keys = new Set<string>();
  private pointer = -1;

  private heldAt = 0;

  /** onTap: a short press on the sky that pulled at nothing. */
  constructor(private readonly sky: HTMLElement, private readonly onTap: (x: number, y: number) => void) {
    window.addEventListener('keydown', this.down);
    window.addEventListener('keyup', this.up);
    window.addEventListener('blur', this.letGo);
    sky.addEventListener('pointerdown', this.hold);
    sky.addEventListener('pointermove', this.pull);
    sky.addEventListener('pointerup', this.release);
    sky.addEventListener('pointercancel', this.release);
  }

  close() {
    window.removeEventListener('keydown', this.down);
    window.removeEventListener('keyup', this.up);
    window.removeEventListener('blur', this.letGo);
    this.sky.removeEventListener('pointerdown', this.hold);
    this.sky.removeEventListener('pointermove', this.pull);
    this.sky.removeEventListener('pointerup', this.release);
    this.sky.removeEventListener('pointercancel', this.release);
  }

  frame(dt: number) {
    const has = (...names: string[]) => (names.some((n) => this.keys.has(n)) ? 1 : 0);
    let x = has('ArrowRight', 'KeyD') - has('ArrowLeft', 'KeyA');
    let y = has('ArrowUp', 'KeyW') - has('ArrowDown', 'KeyS');
    if (x || y) this.hasFlown = true;
    if (this.held) {
      const curve = (v: number) => Math.sign(v) * Math.min(1, Math.abs(v) / PULL) ** 1.4;
      x = curve(this.held.toX);
      y = -curve(this.held.toY);
    }
    // A key goes from nothing to everything, so the stick follows it softly
    const quick = 1 - Math.exp(-dt * (this.held ? 14 : 6));
    this.stick.x += (x - this.stick.x) * quick;
    this.stick.y += (y - this.stick.y) * quick;
    this.throttle = clamp(this.throttle + (has('KeyE', 'PageUp') - has('KeyQ', 'PageDown')) * dt * 0.75);
  }

  toggleTrail() {
    this.isTrailOn = !this.isTrailOn;
  }

  wave() {
    this.waveUntil = performance.now() + 2200;
  }

  private readonly down = (e: KeyboardEvent) => {
    if (this.isBusy || isTyping(e) || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.code.startsWith('Arrow') || e.code.startsWith('Page')) e.preventDefault();
    if (!e.repeat && e.code === 'KeyT') this.toggleTrail();
    if (!e.repeat && e.code === 'KeyF') this.wave();
    this.keys.add(e.code);
  };

  private readonly up = (e: KeyboardEvent) => this.keys.delete(e.code);

  private readonly letGo = () => {
    this.keys.clear();
    this.held = null;
    this.pointer = -1;
  };

  private readonly hold = (e: PointerEvent) => {
    if (this.pointer >= 0 || e.button > 0) return;
    this.pointer = e.pointerId;
    this.sky.setPointerCapture(e.pointerId);
    this.held = { x: e.clientX, y: e.clientY, toX: 0, toY: 0 };
    this.heldAt = performance.now();
    // A text field keeps the keys otherwise
    if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
  };

  private readonly pull = (e: PointerEvent) => {
    if (e.pointerId !== this.pointer || !this.held) return;
    const toX = e.clientX - this.held.x;
    const toY = e.clientY - this.held.y;
    const far = Math.max(1, Math.hypot(toX, toY) / PULL);
    this.held = { ...this.held, toX: toX / far, toY: toY / far };
    this.hasFlown = true;
  };

  private readonly release = (e: PointerEvent) => {
    if (e.pointerId !== this.pointer) return;
    const isTap = e.type === 'pointerup' && this.held && Math.hypot(this.held.toX, this.held.toY) < 8 && performance.now() - this.heldAt < 350;
    this.pointer = -1;
    this.held = null;
    if (isTap) this.onTap(e.clientX, e.clientY);
  };
}
