/** Notices when a screen has changed, by comparing small grey copies on the person's own computer. Nothing is sent while it is unchanged. */

export interface Share {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

const WIDTH = 320;
const HEIGHT = 180;
const CLEARLY = 9;
// A clock or a blinking cursor changes fewer cells than this
const LEAST_CELLS = 14;
const LEAST_NEAR = 8;
// A few letters or a button that lights up. Perhaps the person is still typing or only moving the mouse, so that has to rest longer
const SMALL_CELLS = 90;
const REST = 500;
const LONG_REST = 1500;

export class Watch {
  private readonly canvas = document.createElement('canvas');
  private readonly ctx: CanvasRenderingContext2D;
  private base: Uint8Array | null = null;
  private last: Uint8Array | null = null;
  private stillSince = 0;
  private changedSince = 0;

  constructor() {
    this.canvas.width = WIDTH;
    this.canvas.height = HEIGHT;
    this.ctx = this.canvas.getContext('2d', { willReadFrequently: true })!;
  }

  /** Later pictures are compared with this one. */
  begin(picture: CanvasImageSource, covers: Share[]) {
    this.base = this.last = this.shrink(picture, covers);
    this.stillSince = this.changedSince = 0;
  }

  /** True once the screen has changed and come to rest, or has kept moving for some seconds. */
  look(picture: CanvasImageSource, covers: Share[], near: Share | null, now: number): boolean {
    const next = this.shrink(picture, covers);
    if (!this.base || !this.last) {
      this.base = this.last = next;
      return false;
    }
    const isMoving = this.count(this.last, next, null) > 3;
    this.last = next;
    if (isMoving || this.stillSince === 0) this.stillSince = now;
    const all = this.count(this.base, next, null);
    const close = near ? this.count(this.base, next, near) : 0;
    if (all < LEAST_CELLS && close < LEAST_NEAR) {
      this.changedSince = 0;
      return false;
    }
    if (this.changedSince === 0) this.changedSince = now;
    const rest = all < SMALL_CELLS || all - close < LEAST_CELLS ? LONG_REST : REST;
    return now - this.stillSince >= rest || now - this.changedSince > 6000;
  }

  /** True when there is something new for a friend who watches. */
  isNew(picture: CanvasImageSource, covers: Share[]): boolean {
    const next = this.shrink(picture, covers);
    const isNew = !this.base || this.count(this.base, next, null) > 4;
    if (isNew) this.base = next;
    return isNew;
  }

  private shrink(picture: CanvasImageSource, covers: Share[]): Uint8Array {
    this.ctx.drawImage(picture, 0, 0, WIDTH, HEIGHT);
    // What is covered can change as it likes
    for (const c of covers) this.ctx.clearRect(c.left * WIDTH, c.top * HEIGHT, (c.right - c.left) * WIDTH, (c.bottom - c.top) * HEIGHT);
    const { data } = this.ctx.getImageData(0, 0, WIDTH, HEIGHT);
    const grey = new Uint8Array(WIDTH * HEIGHT);
    for (let i = 0, p = 0; i < grey.length; i++, p += 4) grey[i] = (data[p] * 77 + data[p + 1] * 151 + data[p + 2] * 28) >> 8;
    return grey;
  }

  private count(a: Uint8Array, b: Uint8Array, near: Share | null): number {
    const x0 = near ? Math.max(0, Math.floor(near.left * WIDTH) - 1) : 0;
    const x1 = near ? Math.min(WIDTH, Math.ceil(near.right * WIDTH) + 1) : WIDTH;
    const y0 = near ? Math.max(0, Math.floor(near.top * HEIGHT) - 1) : 0;
    const y1 = near ? Math.min(HEIGHT, Math.ceil(near.bottom * HEIGHT) + 1) : HEIGHT;
    let count = 0;
    for (let y = y0; y < y1; y++) {
      for (let x = x0; x < x1; x++) if (Math.abs(a[y * WIDTH + x] - b[y * WIDTH + x]) > CLEARLY) count++;
    }
    return count;
  }
}
