/** What a program painted: one letter per pixel, row by row, for each frame. */
export interface Painting {
  name: string;
  lives: 'land' | 'walks' | 'water' | 'swims' | 'flies';
  width: number;
  height: number;
  frames: string[];
}

export interface Frame {
  picture: HTMLCanvasElement;
  /** Only the pixels that give light, or null when there are none. */
  glow: HTMLCanvasElement | null;
  /** Where the light comes from, and how strong it is: [x, y, strength]. */
  lamps: [number, number, number][];
}

/** The letters paintbox.js writes. The first is an empty pixel, and the last three give light. */
export const LETTERS = '.ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-';
const FIRST_GLOW = 61;

const COLOURS = [
  '#fffdf4 #ece6d6 #cfc8bd #a7a2a3 #7d7a86', // white
  '#d6d2c8 #b3afac #8b8990 #656675 #474a5c', // stone
  '#6a6c86 #4c4d68 #363751 #26263d #181828', // ink
  '#f4a27e #dd6f52 #b84a40 #8c3238 #5e2331', // brick
  '#e3b884 #c08a57 #976240 #6f4433 #4a2c2a', // wood
  '#fff0a0 #fbd05a #eaa53a #c07a30 #8a5230', // gold
  '#fbeec4 #efd69c #dcb878 #bd945c #937049', // sand
  '#d4e67a #a3cb5a #6fa84c #478046 #2f5b40', // leaf
  '#8cc79a #5b9f7c #3b7a66 #285953 #1c3f43', // pine
  '#c8f0ee #86d3dc #4ea9c9 #3479ab #2a5286', // sea
  '#dcb4e0 #b182c4 #855a9f #5f3f7a #402a57', // plum
  '#ffe0c4 #f8c09a #e39a78 #c07460 #8f5350', // peach
  '#ffe9a0 #ff9a4a #7df0d0', // lamp, fire, magic
].flatMap((ramp) => ramp.split(' ').map((hex) => [1, 3, 5].map((at) => parseInt(hex.slice(at, at + 2), 16))));

export function makeCanvas(width: number, height: number): [HTMLCanvasElement, CanvasRenderingContext2D] {
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const context = canvas.getContext('2d');
  if (!context) throw new Error('This browser cannot draw on a canvas');
  return [canvas, context];
}

export function drawFrame(painting: Painting, frame: string): Frame {
  const { width, height } = painting;
  const [picture, context] = makeCanvas(width, height);
  const image = context.createImageData(width, height);
  const glowImage = context.createImageData(width, height);
  const cells = new Map<number, [number, number, number]>();

  for (let i = 0; i < frame.length; i++) {
    const colour = LETTERS.indexOf(frame[i]);
    if (colour <= 0) continue;
    image.data.set([...COLOURS[colour - 1], 255], i * 4);

    if (colour >= FIRST_GLOW) {
      glowImage.data.set([...COLOURS[colour - 1], 255], i * 4);
      // Light comes from cells of 8 by 8 pixels, so a wide window is a few lamps and not a hundred
      const [x, y] = [i % width, Math.floor(i / width)];
      const cell = (y >> 3) * 64 + (x >> 3);
      const [sumX, sumY, count] = cells.get(cell) ?? [0, 0, 0];
      cells.set(cell, [sumX + x, sumY + y, count + 1]);
    }
  }

  context.putImageData(image, 0, 0);
  let glow: HTMLCanvasElement | null = null;

  if (cells.size > 0) {
    const [canvas, glowContext] = makeCanvas(width, height);
    glowContext.putImageData(glowImage, 0, 0);
    glow = canvas;
  }

  return { picture, glow, lamps: [...cells.values()].map(([x, y, count]) => [x / count, y / count, Math.min(1, 0.35 + count / 24)]) };
}

export function drawFrames(painting: Painting): Frame[] {
  return painting.frames.map((frame) => drawFrame(painting, frame));
}
