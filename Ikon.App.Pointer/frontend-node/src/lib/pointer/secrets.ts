/** Finds what looks like a password or a card number on a picture, on the person's own computer and before anything is sent. It can miss: it knows shapes and reads nothing. */

export interface Patch {
  x: number;
  y: number;
  w: number;
  h: number;
}

interface Mark {
  x0: number;
  y0: number;
  x1: number;
  y1: number;
  count: number;
}

const LEAST_DOTS = 4;

/** The separate small marks on a picture: letters, digits and dots. */
function marksOf(data: Uint8ClampedArray, width: number, height: number): Mark[] {
  const tall = Math.max(24, Math.round(height / 28));
  const grey = new Uint8Array(width * height);
  for (let i = 0, p = 0; i < grey.length; i++, p += 4) grey[i] = (data[p] * 77 + data[p + 1] * 151 + data[p + 2] * 28) >> 8;

  // A mark is what differs clearly from the colour that most of its small neighbourhood has
  const cell = 16;
  const across = Math.ceil(width / cell);
  const down = Math.ceil(height / cell);
  const ground = new Uint8Array(across * down);
  const seen = new Uint16Array(32);
  for (let cy = 0; cy < down; cy++) {
    for (let cx = 0; cx < across; cx++) {
      seen.fill(0);
      for (let y = Math.max(0, cy * cell - 8); y < Math.min(height, cy * cell + cell + 8); y += 2) {
        for (let x = Math.max(0, cx * cell - 8); x < Math.min(width, cx * cell + cell + 8); x += 2) seen[grey[y * width + x] >> 3]++;
      }
      let most = 0;
      for (let i = 1; i < 32; i++) if (seen[i] > seen[most]) most = i;
      ground[cy * across + cx] = most * 8 + 4;
    }
  }
  const isInk = new Uint8Array(width * height);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const i = y * width + x;
      isInk[i] = Math.abs(grey[i] - ground[((y / cell) | 0) * across + ((x / cell) | 0)]) > 52 ? 1 : 0;
    }
  }

  const marks: Mark[] = [];
  const stack = new Int32Array(width * height);
  for (let start = 0; start < isInk.length; start++) {
    if (isInk[start] !== 1) continue;
    let top = 0;
    stack[top++] = start;
    isInk[start] = 2;
    const mark: Mark = { x0: width, y0: height, x1: 0, y1: 0, count: 0 };
    while (top > 0) {
      const i = stack[--top];
      const x = i % width;
      const y = (i / width) | 0;
      mark.count++;
      if (x < mark.x0) mark.x0 = x;
      if (x > mark.x1) mark.x1 = x;
      if (y < mark.y0) mark.y0 = y;
      if (y > mark.y1) mark.y1 = y;
      for (let dy = -1; dy <= 1; dy++) {
        for (let dx = -1; dx <= 1; dx++) {
          const [nx, ny] = [x + dx, y + dy];
          if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
          const n = ny * width + nx;
          if (isInk[n] === 1) {
            isInk[n] = 2;
            stack[top++] = n;
          }
        }
      }
    }
    if (mark.y1 - mark.y0 < tall && mark.x1 - mark.x0 < tall && mark.count > 2) marks.push(mark);
  }
  return marks;
}

const wide = (m: Mark) => m.x1 - m.x0 + 1;
const high = (m: Mark) => m.y1 - m.y0 + 1;

/** Marks that stand in a row, from left to right, without a gap wider than a few letters. */
function rowsOf(marks: Mark[]): Mark[][] {
  const left = [...marks].sort((a, b) => a.x0 - b.x0);
  const rows: Mark[][] = [];
  for (const mark of left) {
    const middle = (mark.y0 + mark.y1) / 2;
    let best: Mark[] | null = null;
    for (const row of rows) {
      const last = row[row.length - 1];
      const size = Math.max(high(last), high(mark), 5);
      const isLevel = Math.abs((last.y0 + last.y1) / 2 - middle) < size * 0.35;
      if (isLevel && mark.x0 > last.x1 && mark.x0 - last.x1 < size * 2.4 && (!best || last.x1 > best[best.length - 1].x1)) best = row;
    }
    if (best) best.push(mark);
    else rows.push([mark]);
  }
  return rows;
}

const isAlike = (values: number[], within: number, slack: number) => {
  const middle = [...values].sort((a, b) => a - b)[values.length >> 1];
  return values.every((v) => Math.abs(v - middle) <= Math.max(slack, middle * within));
};

/** Round, filled, equal, evenly spaced: the dots that stand for a password. */
function dotsIn(row: Mark[], least = LEAST_DOTS): Mark[] | null {
  const isDot = (m: Mark) => wide(m) >= 3 && Math.abs(wide(m) - high(m)) <= 2 && m.count > wide(m) * high(m) * 0.62;
  let run: Mark[] = [];
  let best: Mark[] = [];
  for (const mark of row) {
    const isNext = isDot(mark) && (run.length === 0 || Math.abs(wide(mark) - wide(run[0])) <= 1);
    run = isNext ? [...run, mark] : isDot(mark) ? [mark] : [];
    if (run.length > best.length) best = run;
  }
  if (best.length < least) return null;
  const steps = best.slice(1).map((m, i) => m.x0 - best[i].x0);
  if (!isAlike(steps, 0.12, 1.5)) return null;
  // Round letters look the same in small print, but they stand inside a word
  const [first, last] = [row.indexOf(best[0]), row.indexOf(best[best.length - 1])];
  const near = steps[0] * 1.5;
  const isAlone = (first === 0 || best[0].x0 - row[first - 1].x1 > near) && (last === row.length - 1 || row[last + 1].x0 - row[last].x1 > near);
  return isAlone ? best : null;
}

// How wide the space between two groups is differs from font to font, and beside a narrow 1 it looks like the space between two digits
const SPACES = [0.2, 0.32, 0.42, 0.54, 0.7];

/** Four groups of one height and about one width, evenly spaced and each as wide as four digits: a card number. Digits often touch in small print, so they are not counted. */
function cardIn(row: Mark[]): Mark[] | null {
  for (const space of SPACES) {
    const groups: Mark[][] = [];
    for (const mark of row) {
      const last = groups[groups.length - 1];
      const before = last?.[last.length - 1];
      if (before && mark.x0 - before.x1 <= Math.max(2, high(before) * space)) last.push(mark);
      else groups.push([mark]);
    }
    for (let from = 0; from + 4 <= groups.length; from++) {
      const some = groups.slice(from, from + 4);
      const all = some.flat();
      const tall = Math.max(...all.map(high));
      const widths = some.map((g) => g[g.length - 1].x1 - g[0].x0 + 1);
      const steps = some.slice(1).map((g, i) => g[0].x0 - some[i][0].x0);
      // Digits are all of one height, and the letters of a word are not
      const isEven = tall >= 6 && all.every((m) => high(m) >= tall * 0.86 - 1);
      if (isEven && widths.every((w) => w > tall * 1.8 && w < tall * 4.4) && isAlike(widths, 0.18, 2) && isAlike(steps, 0.1, 2)) return all;
    }
  }
  return null;
}

/** Marks of one height that hang together: a number, or a word in capitals. */
function wordsIn(row: Mark[]): Mark[][] {
  const words: Mark[][] = [];
  for (const mark of row) {
    const last = words[words.length - 1];
    const before = last?.[last.length - 1];
    if (before && mark.x0 - before.x1 <= Math.max(2, high(before) * 0.47)) last.push(mark);
    else words.push([mark]);
  }
  return words.filter((word) => {
    const tall = Math.max(...word.map(high));
    return tall >= 6 && word.every((m) => high(m) >= tall * 0.86 - 1);
  });
}

const widthOf = (word: Mark[]) => word[word.length - 1].x1 - word[0].x0 + 1;

/** A card number that is written without spaces. Digits are all equally wide, so 15 or 16 of them fill an even grid, and the letters of a long word don't. */
function longNumberIn(row: Mark[]): Mark[] | null {
  return (
    wordsIn(row).find((word) => {
      if (word.length < 7) return false;
      const tall = Math.max(...word.map(high));
      const gaps = word.slice(1).map((m, i) => ({ size: m.x0 - word[i].x1 - 1, at: (m.x0 + word[i].x1) / 2 }));
      const usual = gaps.map((gap) => gap.size).sort((x, y) => x - y)[gaps.length >> 1];
      return [15, 16].some((digits) => {
        const step = (widthOf(word) + usual) / digits;
        const start = word[0].x0 - usual / 2;
        return step > tall * 0.58 && step < tall * 1.05 && gaps.every((gap) => Math.abs((gap.at - start) / step - Math.round((gap.at - start) / step)) < 0.27);
      });
    }) ?? null
  );
}

/** Three or four digits, or as many dots, that stand alone near a card number and on the same ground: its security code. */
function codeNear(row: Mark[], card: Mark[], groundAt: (m: Mark) => number): Mark[] | null {
  const tall = Math.max(...card.map(high));
  const away = row[0].y0 - card[0].y0;
  if (row === card || away < -tall || away > tall * 12 || row[0].x0 < card[0].x0 - tall * 2 || row[0].x0 > card[0].x0 + tall * 60) return null;
  if (Math.abs(groundAt(row[0]) - groundAt(card[0])) > 10) return null;
  if (row.length <= 4 && dotsIn(row, 3)) return row;
  const [word] = wordsIn(row);
  const isShort = word?.length === row.length && row.length >= 2 && row.length <= 4 && widthOf(word) > tall * 1.5 && widthOf(word) < tall * 3.6;
  return isShort && Math.abs(Math.max(...word.map(high)) - tall) <= Math.max(1, tall * 0.12) ? word : null;
}

/** The places to cover, in the picture's pixels. */
export function secretsOn(picture: ImageData): Patch[] {
  const rows = rowsOf(marksOf(picture.data, picture.width, picture.height));
  const cards = rows.map((row) => cardIn(row) ?? longNumberIn(row)).filter((card) => card !== null);
  const groundAt = (m: Mark) => picture.data[(((m.y0 + m.y1) >> 1) * picture.width + Math.max(0, m.x0 - 4)) * 4 + 1];
  const codes = rows.map((row) => cards.map((card) => codeNear(row, card, groundAt)).find((code) => code !== null) ?? null);
  return [...cards, ...rows.map((row) => dotsIn(row)), ...codes].filter((found) => found !== null).map((found) => {
    const edge = Math.max(6, high(found[0]) * 0.8);
    const y0 = Math.min(...found.map((m) => m.y0));
    const y1 = Math.max(...found.map((m) => m.y1));
    return { x: found[0].x0 - edge, y: y0 - edge, w: widthOf(found) + edge * 2, h: y1 - y0 + edge * 2 };
  });
}
