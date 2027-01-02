import { drawFigure } from './body/figure';
import { Eyes, type EyesProblem } from './body/eyes';
import { createSteering, type PosePoint, type Steer } from './rules/steering';

/** What a rider wants in this moment. */
export interface Wish {
  /** -1 left to 1 right. */
  lean: number;
  /** 0 to 1. */
  crouch: number;
  jump: boolean;
  /** -1, 0 or 1. Only used in the air. */
  spin: number;
  /** How the arms are held, or null when only a board is steered. */
  arms: { left: number; right: number; isOut: boolean } | null;
}

export type Way = 'body' | 'keys' | 'touch' | 'tilt';
export type Look = Pick<Steer, 'phase' | 'progress' | 'hint'>;

const KEYS: Record<string, 'left' | 'right' | 'down' | 'jump'> = { ArrowLeft: 'left', KeyA: 'left', ArrowRight: 'right', KeyD: 'right', ArrowDown: 'down', KeyS: 'down', ArrowUp: 'jump', KeyW: 'jump', Space: 'jump' };
const HANDS_UP = 0.8;

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));

/** Joins every way to steer into one: the body, keys, a finger and the tilt of a phone. */
export class Controls {
  isOn = false;
  onLook: ((look: Look) => void) | null = null;
  /** Both arms were held up. A person who stands away from the computer starts with that. */
  onHandsUp: (() => void) | null = null;

  private readonly held = new Set<string>();
  private keyLean = 0;
  private wantsJump = false;
  private drag: { id: number; x: number; y: number; lean: number; crouch: number; lastY: number; lastAt: number } | null = null;
  private tilt: number | null = null;
  private tiltRest: number | null = null;
  private eyes: Eyes | null = null;
  private readonly steering = createSteering();
  private body: Steer | null = null;
  private upSince = 0;
  private readonly undo: (() => void)[] = [];

  constructor(private readonly surface: HTMLElement, private readonly figure: () => HTMLCanvasElement | null, private readonly color: () => string) {
    this.listen(window, 'keydown', (e) => this.key(e, true));
    this.listen(window, 'keyup', (e) => this.key(e, false));
    this.listen(window, 'blur', () => this.held.clear());
    this.listen(surface, 'pointerdown', (e) => this.press(e));
    this.listen(surface, 'pointermove', (e) => this.pull(e));
    this.listen(surface, 'pointerup', () => (this.drag = null));
    this.listen(surface, 'pointercancel', () => (this.drag = null));
  }

  get hasBody() {
    return this.body?.phase === 'ready';
  }

  /** Turns the camera on. Returns what went wrong, or null. */
  async standUp(onAllowed: () => void): Promise<EyesProblem | null> {
    this.sitDown();
    const eyes = new Eyes((points, time, aspect) => this.see(points, time, aspect));
    this.eyes = eyes;
    const problem = await eyes.open(onAllowed);
    if (problem && this.eyes === eyes) this.eyes = null;
    return problem;
  }

  sitDown() {
    this.eyes?.close();
    this.eyes = null;
    this.body = null;
    this.steering.again();
  }

  /** Has to be called from a press, because a phone asks first. */
  async startTilt(): Promise<boolean> {
    const sensor = window.DeviceOrientationEvent as unknown as { requestPermission?: () => Promise<string> } | undefined;
    if (!sensor) return false;
    // A refusal arrives as an error on some phones
    if (sensor.requestPermission && (await sensor.requestPermission().catch(() => 'denied')) !== 'granted') return false;
    if (this.tilt === null) this.listen(window, 'deviceorientation', (e) => this.turn(e));
    this.tilt = 0;
    this.tiltRest = null;
    return true;
  }

  stopTilt() {
    this.tilt = null;
  }

  read(dt: number): Wish {
    const { held, body, drag } = this;
    const way = (held.has('right') ? 1 : 0) - (held.has('left') ? 1 : 0);
    // Keys are all or nothing, so the lean takes a moment to follow them
    this.keyLean += clamp(way - this.keyLean, -dt * 6, dt * 6);
    let lean = this.keyLean;
    let spin = way;
    let crouch = held.has('down') ? 1 : 0;
    if (drag) {
      lean = clamp(lean + drag.lean, -1, 1);
      spin = Math.abs(drag.lean) > 0.55 ? Math.sign(drag.lean) : spin;
      crouch = Math.max(crouch, drag.crouch);
    }
    if (this.tilt !== null) {
      lean = clamp(lean + this.tilt, -1, 1);
      spin = Math.abs(this.tilt) > 0.6 ? Math.sign(this.tilt) : spin;
    }
    const jump = this.wantsJump;
    this.wantsJump = false;
    if (!this.hasBody || !body) return { lean, crouch, jump, spin, arms: null };
    const steersByHand = way !== 0 || drag !== null || this.tilt !== null;
    return {
      lean: steersByHand ? lean : body.lean,
      crouch: Math.max(crouch, body.crouch),
      jump,
      spin: body.arms ? (body.lean < -0.12 ? -1 : 1) : spin,
      arms: { left: body.armLeft, right: body.armRight, isOut: body.arms },
    };
  }

  close() {
    this.sitDown();
    this.undo.forEach((f) => f());
  }

  private see(points: PosePoint[] | null, time: number, aspect: number) {
    const before = this.body?.phase;
    const body = this.steering.read(points, time, aspect);
    this.body = body;
    if (body.jump) this.wantsJump = true;
    const canvas = this.figure();
    if (canvas) drawFigure(canvas, points, aspect, this.color(), body.phase === 'ready');
    if (body.phase !== 'ready' || before !== 'ready' || body.hint === 'nobody') this.onLook?.(body);
    const isUp = body.phase === 'ready' && body.seen && body.armLeft > 0.8 && body.armRight > 0.8;
    if (!isUp) this.upSince = 0;
    else if (this.upSince === 0) this.upSince = time;
    else if (time - this.upSince > HANDS_UP) {
      this.upSince = Infinity;
      this.onHandsUp?.();
    }
  }

  private key(e: KeyboardEvent, isDown: boolean) {
    const what = KEYS[e.code];
    if (!what) return;
    if (!isDown) {
      this.held.delete(what);
      return;
    }
    if (!this.isOn) return;
    e.preventDefault();
    if (what === 'jump' && !e.repeat) this.wantsJump = true;
    this.held.add(what);
  }

  private press(e: PointerEvent) {
    if (!this.isOn) return;
    this.surface.setPointerCapture(e.pointerId);
    this.drag = { id: e.pointerId, x: e.clientX, y: e.clientY, lean: 0, crouch: 0, lastY: e.clientY, lastAt: e.timeStamp };
    if (this.tilt !== null) this.wantsJump = true;
  }

  private pull(e: PointerEvent) {
    const { drag } = this;
    if (!drag || drag.id !== e.pointerId || !this.isOn) return;
    drag.lean = clamp((e.clientX - drag.x) / 85, -1, 1);
    // A finger that goes too far carries the middle with it, so turning back is never far
    if (Math.abs(e.clientX - drag.x) > 85) drag.x = e.clientX - Math.sign(e.clientX - drag.x) * 85;
    drag.crouch = clamp((e.clientY - drag.y - 14) / 60, 0, 1);
    const quick = (drag.lastY - e.clientY) / Math.max(1, e.timeStamp - drag.lastAt);
    if (quick > 0.75) {
      this.wantsJump = true;
      drag.y = e.clientY;
    }
    if (e.timeStamp - drag.lastAt > 24) {
      drag.lastY = e.clientY;
      drag.lastAt = e.timeStamp;
    }
  }

  private turn(e: DeviceOrientationEvent) {
    if (this.tilt === null || e.gamma === null || e.beta === null) return;
    const angle = screen.orientation?.angle ?? 0;
    const roll = angle === 90 ? e.beta : angle === 270 ? -e.beta : e.gamma;
    this.tiltRest ??= roll;
    const off = roll - this.tiltRest;
    this.tilt = clamp((Math.sign(off) * Math.max(0, Math.abs(off) - 2)) / 24, -1, 1);
  }

  private listen<K extends keyof WindowEventMap>(target: EventTarget, name: K, hear: (e: WindowEventMap[K]) => void) {
    target.addEventListener(name, hear as EventListener);
    this.undo.push(() => target.removeEventListener(name, hear as EventListener));
  }
}
