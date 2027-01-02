import { PENS, type Stroke } from './card';

/** x and y travel in 1/64 of a unit. The server reads and writes the same bytes in Ink.cs. */
const FINE = 64;
const MOST_POINTS = 4000;

export function writeInk(strokes: Stroke[]): Uint8Array {
  // A very long line becomes several
  const parts = strokes.flatMap((s) => {
    const some: Stroke[] = [];
    for (let i = 0; i === 0 || i < s.points.length - 3; i += (MOST_POINTS - 1) * 3) some.push({ ...s, points: s.points.slice(i, i + MOST_POINTS * 3) });
    return some;
  });
  const bytes = new Uint8Array(parts.reduce((sum, s) => sum + 4 + (s.points.length / 3) * 5, 0));
  const view = new DataView(bytes.buffer);
  let at = 0;
  for (const { pen, color, points } of parts) {
    view.setUint8(at, PENS.indexOf(pen));
    view.setUint8(at + 1, color);
    view.setUint16(at + 2, points.length / 3, true);
    at += 4;
    for (let i = 0; i < points.length; i += 3, at += 5) {
      view.setUint16(at, Math.round(points[i] * FINE), true);
      view.setUint16(at + 2, Math.round(points[i + 1] * FINE), true);
      view.setUint8(at + 4, Math.round(points[i + 2] * 255));
    }
  }
  return bytes;
}

export function readInk(bytes: Uint8Array): Stroke[] {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const strokes: Stroke[] = [];
  for (let at = 0; at + 4 <= bytes.length; ) {
    const [pen, color, count] = [view.getUint8(at), view.getUint8(at + 1), view.getUint16(at + 2, true)];
    at += 4;
    const points = new Array<number>(count * 3);
    for (let i = 0; i < count; i++, at += 5) {
      points[i * 3] = view.getUint16(at, true) / FINE;
      points[i * 3 + 1] = view.getUint16(at + 2, true) / FINE;
      points[i * 3 + 2] = view.getUint8(at + 4) / 255;
    }
    strokes.push({ pen: PENS[pen] ?? 'ink', color, points });
  }
  return strokes;
}
