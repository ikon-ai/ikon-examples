/** Where the window is from a given moment. It glides to a key, or jumps there when the key is a cut. */
export interface CropKey {
  at: number;
  centre: number;
  cut: boolean;
}

export function clamp(value: number, low: number, high: number): number {
  return Math.max(low, Math.min(high, value));
}

// The slope of the line between a key's neighbours. A cut separates neighbours.
function slope(keys: CropKey[], index: number): number {
  const key = keys[index];
  const before = index > 0 && !key.cut ? keys[index - 1] : key;
  const after = index + 1 < keys.length && !keys[index + 1].cut ? keys[index + 1] : key;
  const span = after.at - before.at;
  return span > 0 ? (after.centre - before.centre) / span : 0;
}

/** The window's centre at a moment. `Crop.CentreAt` in C# computes the same curve for the export. */
export function centreAt(keys: CropKey[], time: number): number {
  if (keys.length === 0) {
    return 0.5;
  }

  const next = keys.findIndex((key) => time < key.at);

  if (next === 0) {
    return keys[0].centre;
  }

  if (next < 0) {
    return keys[keys.length - 1].centre;
  }

  const from = keys[next - 1];
  const to = keys[next];

  if (to.cut) {
    return from.centre;
  }

  const span = to.at - from.at;
  const u = (time - from.at) / span;
  const leaving = slope(keys, next - 1) * span;
  const arriving = slope(keys, next) * span;
  const distance = to.centre - from.centre;

  return from.centre + u * (leaving + u * (3 * distance - 2 * leaving - arriving + u * (arriving + leaving - 2 * distance)));
}
