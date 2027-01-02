/** Distance between the middles of two plots. Streets run halfway between them. */
export const PLOT = 5;
export const COLUMNS = 7;
export const ROWS = 5;
export const HOME = { column: 3, row: 4 };

export interface Place {
  x: number;
  z: number;
}

const RIVER = new Set(['0,0', '0,1', '1,0']);
const PARK = new Set(['5,1', '6,1', '1,3']);

export const isRiver = (column: number, row: number) => RIVER.has(`${column},${row}`);
export const isPark = (column: number, row: number) => PARK.has(`${column},${row}`);

/** The middle of a plot. */
export const middleOf = (column: number, row: number): Place => ({ x: (column - (COLUMNS - 1) / 2) * PLOT, z: (row - (ROWS - 1) / 2) * PLOT });

/** Where houses can stand, the ones near home first but never two neighbours one after the other. */
export const PLOTS: { column: number; row: number }[] = (() => {
  const all: { column: number; row: number; far: number }[] = [];
  for (let row = 0; row < ROWS; row++) for (let column = 0; column < COLUMNS; column++) {
    if (isRiver(column, row) || isPark(column, row) || (row === HOME.row && Math.abs(column - HOME.column) < 1)) continue;
    // A little disorder, the same every time
    const jitter = ((column * 7 + row * 13) % 5) * 0.32;
    all.push({ column, row, far: Math.abs(column - HOME.column) + Math.abs(row - HOME.row) * 1.05 + jitter });
  }
  return all.sort((a, b) => a.far - b.far);
})();

/** In front of a plot's door. */
export const doorOf = (column: number, row: number): Place => {
  const { x, z } = middleOf(column, row);
  return { x, z: z + PLOT * 0.47 };
};

export const HOME_DOOR = doorOf(HOME.column, HOME.row);

/** The way along the streets from one door to another. All doors open to the street south of them. */
export function wayBetween(from: Place, to: Place): Place[] {
  if (Math.abs(from.z - to.z) < 0.5) return [from, to];
  const side = from.x === to.x ? 1 : Math.sign(from.x - to.x);
  const corner = to.x + (side * PLOT) / 2;
  return [from, { x: corner, z: from.z }, { x: corner, z: to.z }, to];
}

/** The paper was folded, so it is not quite flat. */
export const groundAt = (x: number) => {
  const fold = PLOT * 1.75;
  const t = (((x + 100 * fold) / fold) % 2 + 2) % 2;
  return (t < 1 ? t : 2 - t) * 0.42;
};
