export interface Place {
  /** The plate's centre and width, in pixels. */
  x: number;
  y: number;
  size: number;
}

export interface Layout {
  places: Place[];
  /** Where the words go. */
  middle: { left: number; top: number; width: number; height: number };
}

/** Room under a plate for the name. */
const NAME = 44;
/** Room at the bottom for the field people write in. */
const FIELD = 104;

/** Room at the top right for the buttons, on a low screen. */
const CORNER = 44;

/** The words are as wide as the first of these that leaves them enough height. */
const WORDS = [600, 480, 380];
const ENOUGH = 240;

/** Seats people around the table: an arc on a wide screen, two sides on a low one, rows on a phone. */
export function seat(count: number, width: number, height: number): Layout {
  if (width >= 900 && height >= 620) return arc(count, width, height);
  if (width > height) return sides(count, width, height);
  return rows(count, width, height);
}

function arc(count: number, width: number, height: number): Layout {
  const size = Math.min(count <= 4 ? 260 : count <= 6 ? 210 : 172, height * 0.31, width * 0.22);
  const rx = width / 2 - size / 2 - 32;
  const top = size / 2 + 28;
  const drop = height - FIELD - NAME - size / 2 - top;
  const places = Array.from({ length: count }, (_, i) => {
    const across = count === 1 ? 0 : (i / (count - 1)) * 2 - 1;
    return { x: width / 2 + rx * Math.sin((across * Math.PI) / 2), y: top + drop * (1 - Math.cos((across * Math.PI) / 2)), size };
  });
  const middles = WORDS.map((wide) => {
    const high = Math.max(...places.filter((p) => Math.abs(p.x - width / 2) < wide / 2 + size / 2).map((p) => p.y + size / 2 + NAME), 72);
    return { left: (width - wide) / 2, top: high + 8, width: wide, height: height - FIELD - high - 16 };
  });
  const tallest = middles.reduce((a, b) => (b.height > a.height ? b : a));
  return { places, middle: middles.find((m) => m.height >= ENOUGH) ?? tallest };
}

function sides(count: number, width: number, height: number): Layout {
  const left = Math.ceil(count / 2);
  const each = (height - CORNER - 8) / left;
  const size = Math.min(each - 32, width * 0.17, 200);
  const places = Array.from({ length: count }, (_, i) => {
    const isLeft = i < left;
    const row = isLeft ? i : i - left;
    const shown = isLeft ? left : count - left;
    return { x: isLeft ? size / 2 + 20 : width - size / 2 - 20, y: (height + (isLeft ? 0 : CORNER)) / 2 + (row - (shown - 1) / 2) * each - 12, size };
  });
  const edge = size + 40;
  return { places, middle: { left: edge, top: 52, width: width - edge * 2, height: height - 52 - 84 } };
}

function rows(count: number, width: number, height: number): Layout {
  const perRow = count <= 4 ? 2 : count <= 6 ? 3 : 4;
  const lines = Math.ceil(count / perRow);
  const size = Math.min((width - 16) / perRow - 12, (height * 0.42) / lines - 36);
  const places = Array.from({ length: count }, (_, i) => {
    const line = Math.floor(i / perRow);
    const shown = Math.min(perRow, count - line * perRow);
    const step = (width - 16) / perRow;
    return { x: width / 2 + ((i % perRow) - (shown - 1) / 2) * step, y: 56 + size / 2 + line * (size + 38), size };
  });
  const top = 56 + lines * (size + 38) + 8;
  return { places, middle: { left: 20, top, width: width - 40, height: height - top - 92 } };
}
