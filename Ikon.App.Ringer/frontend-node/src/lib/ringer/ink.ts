/** Strokes: x and y in turn, 0 to 1000. */
export type Ink = number[][];

export function readInk(json: unknown): Ink {
  return typeof json === 'string' && json ? (JSON.parse(json) as Ink) : [];
}

/** A stroke as an SVG path, soft through the middle of each pair of points. */
export function pathOf(stroke: number[]): string {
  if (stroke.length < 2) return '';
  if (stroke.length < 6) return `M${stroke[0]} ${stroke[1]}L${stroke[stroke.length - 2] + 0.1} ${stroke[stroke.length - 1]}`;
  let path = `M${stroke[0]} ${stroke[1]}`;
  for (let i = 2; i < stroke.length - 2; i += 2) path += `Q${stroke[i]} ${stroke[i + 1]} ${(stroke[i] + stroke[i + 2]) / 2} ${(stroke[i + 1] + stroke[i + 3]) / 2}`;
  return `${path}L${stroke[stroke.length - 2]} ${stroke[stroke.length - 1]}`;
}

export function lengthOf(stroke: number[]): number {
  let length = 0;
  for (let i = 2; i < stroke.length; i += 2) length += Math.hypot(stroke[i] - stroke[i - 2], stroke[i + 1] - stroke[i - 1]);
  return length;
}
