import { type Rect, type Slot, type Typeface } from './campaign';

/** How each typeface is set, because letters of the same size aren't equally large. */
const FACES: Record<Typeface, { family: string; size: number; line: number; space: number; upper?: boolean }> = {
  Bricolage: { family: 'campaign-bricolage', size: 1, line: 0.98, space: -0.03 },
  Fraunces: { family: 'campaign-fraunces', size: 1, line: 1.02, space: -0.025 },
  Anton: { family: 'campaign-anton', size: 1.06, line: 1.08, space: 0, upper: true },
  Unbounded: { family: 'campaign-unbounded', size: 0.74, line: 1.12, space: -0.03 },
  Instrument: { family: 'campaign-instrument', size: 1.2, line: 0.96, space: -0.02 },
  Brush: { family: 'campaign-brush', size: 1.16, line: 0.92, space: -0.01 },
  Baloo: { family: 'campaign-baloo', size: 1.02, line: 0.98, space: -0.02 },
  Space: { family: 'campaign-space', size: 0.92, line: 1.02, space: -0.04 },
};

const BODY = 'campaign-body';

export const familyOf = (typeface: Typeface) => FACES[typeface].family;

/** The same type for a field in the page, at a size that {@link fit} chose. */
export const cssType = (face: Typeface | null, size: number) => (face ? { fontFamily: FACES[face].family, fontSize: size * FACES[face].size, lineHeight: FACES[face].line } : { fontFamily: BODY, fontSize: size, lineHeight: 1.36 });

/** Loads the files, because a canvas doesn't wait for them. */
export async function loadType(typeface: Typeface): Promise<void> {
  await Promise.all([document.fonts.load(`40px ${familyOf(typeface)}`, 'Aä'), document.fonts.load(`500 40px ${BODY}`, 'Aä'), document.fonts.load(`700 40px ${BODY}`, 'Aä')]);
}

/** Where a line of the campaign was written, so that it can be tapped and rewritten there. */
export interface Placed extends Rect {
  slot: Slot;
  size: number;
  face: Typeface | null;
}

export interface Style {
  /** Null is the plain body type. */
  face: Typeface | null;
  weight?: number;
  size: number;
  /** The smallest size before the text is cut. */
  least?: number;
  lines: number;
  align?: 'left' | 'center';
  colour: string;
}

export interface Fitted {
  lines: string[];
  widths: number[];
  size: number;
  step: number;
  w: number;
  h: number;
}

function setFont(ctx: CanvasRenderingContext2D, style: Style, size: number): number {
  const face = style.face ? FACES[style.face] : null;
  const real = size * (face?.size ?? 1);
  ctx.font = `${style.weight ?? (face ? 400 : 500)} ${real}px ${face?.family ?? BODY}`;
  ctx.letterSpacing = `${real * (face?.space ?? -0.005)}px`;
  return real;
}

/** Breaks text so that the lines are about equally long: a headline with one word on its last line looks like an accident. */
function breakLines(ctx: CanvasRenderingContext2D, text: string, width: number): string[] {
  const words = text.split(' ');
  const wrap = (most: number) => {
    const lines: string[] = [];
    let line = '';
    for (const word of words) {
      const next = line ? `${line} ${word}` : word;
      if (line && ctx.measureText(next).width > most) {
        lines.push(line);
        line = word;
      } else line = next;
    }
    return [...lines, line];
  };
  const lines = wrap(width);
  let [low, high] = [Math.max(...words.map((w) => ctx.measureText(w).width)), width];
  for (let i = 0; i < 8 && low < high; i++) {
    const middle = (low + high) / 2;
    if (wrap(middle).length > lines.length) low = middle;
    else high = middle;
  }
  return wrap(high);
}

/**
 * The largest size at which the text fits into a box.
 * @param language The campaign's, because capitals follow the language of the words and not the browser's: Turkish makes İ of i.
 */
export function fit(ctx: CanvasRenderingContext2D, text: string, style: Style, w: number, h: number, language: string): Fitted {
  const face = style.face ? FACES[style.face] : null;
  const shown = face?.upper ? text.toLocaleUpperCase(language) : text;
  const least = style.least ?? style.size * 0.35;
  for (let size = style.size; ; size = Math.max(least, size * 0.95)) {
    const real = setFont(ctx, style, size);
    const lines = shown ? breakLines(ctx, shown, w) : [];
    const widths = lines.map((l) => ctx.measureText(l).width);
    const step = real * (face?.line ?? 1.36);
    const isIn = lines.length <= style.lines && lines.length * step <= h && Math.max(0, ...widths) <= w;
    if (isIn || size <= least) return { lines, widths, size, step, w: Math.max(0, ...widths), h: lines.length * step };
  }
}

/** Writes fitted text with its box at x, y. A centred text has x in its middle. */
export function write(ctx: CanvasRenderingContext2D, fitted: Fitted, style: Style, x: number, y: number, each?: (line: number) => { dy: number; alpha: number }): Rect {
  const real = setFont(ctx, style, fitted.size);
  ctx.fillStyle = style.colour;
  ctx.textBaseline = 'alphabetic';
  ctx.textAlign = 'left';
  const face = style.face ? FACES[style.face] : null;
  const base = (fitted.step - real) / 2 + real * (face?.upper ? 0.93 : 0.8);
  fitted.lines.forEach((line, i) => {
    const move = each?.(i) ?? { dy: 0, alpha: 1 };
    if (move.alpha <= 0) return;
    ctx.save();
    ctx.globalAlpha *= move.alpha;
    ctx.fillText(line, style.align === 'center' ? x - (fitted.widths[i] ?? 0) / 2 : x, y + i * fitted.step + base + move.dy);
    ctx.restore();
  });
  return { x: style.align === 'center' ? x - fitted.w / 2 : x, y, w: fitted.w, h: fitted.h };
}
