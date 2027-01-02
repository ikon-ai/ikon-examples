import type { Pen, Point } from './pen';

/** A line (straight from point to point), a bend (soft through the points) or a ring (x, y, radius). Places go from -1 to 1. */
type Stroke = { color?: string; fill?: boolean } & ({ line: number[] } | { bend: number[] } | { ring: [number, number, number] });

const rays = (from: number, to: number, count: number, x = 0, y = 0): Stroke[] =>
  Array.from({ length: count }, (_, i) => {
    const turn = (i / count) * Math.PI * 2;
    return { line: [x + Math.cos(turn) * from, y + Math.sin(turn) * from, x + Math.cos(turn) * to, y + Math.sin(turn) * to] };
  });
const color = (name: string, strokes: Stroke[]): Stroke[] => strokes.map((stroke) => ({ color: name, ...stroke }));

/** Small drawings that the teacher knows by heart. The server's Scene.Pictures lists the same names. */
const PICTURES: Record<string, Stroke[]> = {
  apple: [{ color: 'coral', fill: true, bend: [0, -0.45, 0.45, -0.6, 0.75, -0.15, 0.5, 0.6, 0.15, 0.8, 0, 0.72, -0.15, 0.8, -0.5, 0.6, -0.75, -0.15, -0.45, -0.6, 0, -0.45] }, { line: [0, -0.45, 0.08, -0.85] }, { color: 'mint', fill: true, bend: [0.08, -0.7, 0.35, -0.95, 0.6, -0.8, 0.3, -0.65, 0.08, -0.7] }],
  ball: [{ color: 'coral', fill: true, ring: [0, 0, 0.8] }, { bend: [-0.75, -0.2, -0.2, 0, 0.1, 0.4, 0.15, 0.78] }, { bend: [-0.2, -0.78, 0.1, -0.35, 0.45, -0.1, 0.8, -0.05] }],
  battery: [{ color: 'yellow', fill: true, line: [-0.45, -0.65, 0.45, -0.65, 0.45, 0.9, -0.45, 0.9, -0.45, -0.65] }, { line: [-0.18, -0.65, -0.18, -0.85, 0.18, -0.85, 0.18, -0.65] }, { line: [-0.18, -0.3, 0.18, -0.3] }, { line: [0, -0.48, 0, -0.12] }, { line: [-0.18, 0.55, 0.18, 0.55] }],
  bird: [{ color: 'sky', fill: true, bend: [-0.9, 0.15, -0.45, 0.05, -0.1, -0.3, 0.35, -0.45, 0.6, -0.2, 0.4, 0.3, -0.1, 0.45, -0.5, 0.3, -0.9, 0.15] }, { color: 'yellow', line: [0.6, -0.28, 0.9, -0.15, 0.58, -0.08] }, { bend: [-0.15, -0.05, 0.05, 0.25, 0.3, -0.05] }, { line: [0, 0.45, 0, 0.8] }, { line: [0.2, 0.42, 0.2, 0.8] }],
  boat: [{ color: 'coral', fill: true, line: [-0.9, 0.3, 0.9, 0.3, 0.55, 0.75, -0.6, 0.75, -0.9, 0.3] }, { line: [0, 0.3, 0, -0.9] }, { fill: true, line: [0.08, -0.85, 0.7, 0.1, 0.08, 0.1, 0.08, -0.85] }, { color: 'sky', bend: [-0.95, 0.9, -0.6, 0.8, -0.2, 0.92, 0.2, 0.8, 0.6, 0.92, 0.95, 0.8] }],
  book: [{ color: 'lilac', fill: true, line: [0, -0.5, -0.85, -0.65, -0.85, 0.55, 0, 0.7, 0.85, 0.55, 0.85, -0.65, 0, -0.5] }, { line: [0, -0.5, 0, 0.7] }, { line: [-0.65, -0.3, -0.2, -0.22] }, { line: [-0.65, 0, -0.2, 0.08] }, { line: [0.2, -0.22, 0.65, -0.3] }, { line: [0.2, 0.08, 0.65, 0] }],
  bulb: [{ color: 'yellow', fill: true, bend: [-0.2, 0.4, -0.55, -0.1, -0.4, -0.65, 0, -0.85, 0.4, -0.65, 0.55, -0.1, 0.2, 0.4] }, { line: [-0.2, 0.4, 0.2, 0.4, 0.17, 0.75, -0.17, 0.75, -0.2, 0.4] }, { bend: [-0.15, 0.35, -0.12, -0.2, 0, 0, 0.12, -0.2, 0.15, 0.35] }],
  car: [{ color: 'coral', fill: true, line: [-0.95, 0.35, -0.95, 0, -0.55, -0.08, -0.3, -0.5, 0.3, -0.5, 0.55, -0.08, 0.95, 0.05, 0.95, 0.35, -0.95, 0.35] }, { ring: [-0.5, 0.42, 0.2] }, { ring: [0.5, 0.42, 0.2] }, { line: [0, -0.5, 0, -0.08, -0.5, -0.08, 0.5, -0.08] }],
  cell: [{ color: 'mint', fill: true, bend: [0, -0.85, 0.65, -0.7, 0.9, 0, 0.6, 0.65, 0, 0.8, -0.7, 0.65, -0.9, 0, -0.6, -0.65, 0, -0.85] }, { color: 'lilac', fill: true, ring: [0.12, -0.05, 0.3] }, { ring: [-0.45, 0.3, 0.09] }, { ring: [-0.4, -0.35, 0.07] }, { ring: [0.5, 0.42, 0.08] }],
  clock: [{ fill: true, ring: [0, 0, 0.85] }, { color: 'yellow', line: [0, -0.55, 0, 0, 0.38, 0.2] }, ...rays(0.7, 0.8, 12)],
  cloud: [{ fill: true, bend: [-0.7, 0.4, -0.95, 0.1, -0.65, -0.15, -0.45, -0.5, 0, -0.55, 0.3, -0.3, 0.7, -0.3, 0.95, 0.1, 0.7, 0.4, 0, 0.42, -0.7, 0.4] }],
  coin: [{ color: 'yellow', fill: true, ring: [0, 0, 0.75] }, { color: 'yellow', ring: [0, 0, 0.55] }, { line: [0, -0.3, 0, 0.3] }],
  drop: [{ color: 'sky', fill: true, bend: [0, -0.9, 0.35, -0.2, 0.55, 0.3, 0.3, 0.75, 0, 0.85, -0.3, 0.75, -0.55, 0.3, -0.35, -0.2, 0, -0.9] }, { bend: [-0.3, 0.3, -0.2, 0.55, 0, 0.62] }],
  earth: [{ color: 'sky', fill: true, ring: [0, 0, 0.85] }, { color: 'mint', fill: true, bend: [-0.6, -0.5, -0.2, -0.65, 0, -0.35, -0.25, -0.05, -0.55, -0.1, -0.6, -0.5] }, { color: 'mint', fill: true, bend: [0.15, -0.1, 0.55, -0.25, 0.65, 0.15, 0.35, 0.6, 0.15, 0.3, 0.15, -0.1] }],
  fish: [{ color: 'coral', fill: true, bend: [-0.45, 0, -0.1, -0.42, 0.5, -0.35, 0.85, 0, 0.5, 0.35, -0.1, 0.42, -0.45, 0] }, { color: 'coral', fill: true, line: [-0.45, 0, -0.9, -0.4, -0.8, 0, -0.9, 0.4, -0.45, 0] }, { ring: [0.52, -0.1, 0.06] }, { bend: [0.2, -0.3, 0.1, 0, 0.2, 0.3] }],
  flame: [{ color: 'coral', fill: true, bend: [0, -0.95, 0.2, -0.45, 0.6, -0.1, 0.55, 0.5, 0, 0.85, -0.55, 0.5, -0.55, 0, -0.3, -0.3, -0.15, -0.1, 0, -0.95] }, { color: 'yellow', fill: true, bend: [0, -0.15, 0.25, 0.3, 0.15, 0.65, -0.15, 0.65, -0.25, 0.3, 0, -0.15] }],
  flower: [...Array.from({ length: 5 }, (_, i): Stroke => ({ color: 'coral', fill: true, ring: [Math.cos(i * 1.257 - 1.57) * 0.36, -0.4 + Math.sin(i * 1.257 - 1.57) * 0.36, 0.23] })), { color: 'yellow', fill: true, ring: [0, -0.4, 0.19] }, { color: 'mint', bend: [0, 0.15, 0.05, 0.5, 0, 0.95] }, { color: 'mint', fill: true, bend: [0.02, 0.65, 0.3, 0.35, 0.55, 0.4, 0.35, 0.65, 0.02, 0.65] }],
  germ: [{ color: 'coral', fill: true, ring: [0, 0, 0.55] }, ...color('coral', rays(0.57, 0.88, 9)), { ring: [-0.18, -0.12, 0.08] }, { ring: [0.2, 0.15, 0.1] }],
  heart: [{ color: 'coral', fill: true, bend: [0, -0.4, 0.3, -0.75, 0.75, -0.6, 0.8, -0.1, 0.4, 0.4, 0, 0.8, -0.4, 0.4, -0.8, -0.1, -0.75, -0.6, -0.3, -0.75, 0, -0.4] }],
  house: [{ fill: true, line: [-0.65, -0.1, -0.65, 0.8, 0.65, 0.8, 0.65, -0.1] }, { color: 'coral', fill: true, line: [-0.9, 0, 0, -0.8, 0.9, 0, -0.9, 0] }, { color: 'yellow', fill: true, line: [-0.15, 0.8, -0.15, 0.3, 0.2, 0.3, 0.2, 0.8] }],
  ice: [{ color: 'sky', fill: true, line: [-0.6, -0.3, 0.3, -0.3, 0.3, 0.6, -0.6, 0.6, -0.6, -0.3] }, { color: 'sky', line: [-0.6, -0.3, -0.25, -0.65, 0.65, -0.65, 0.3, -0.3] }, { color: 'sky', line: [0.65, -0.65, 0.65, 0.25, 0.3, 0.6] }, { line: [-0.4, -0.1, -0.2, 0.15] }],
  leaf: [{ color: 'mint', fill: true, bend: [-0.75, 0.75, -0.7, 0, -0.1, -0.65, 0.8, -0.8, 0.65, 0.05, 0.05, 0.65, -0.75, 0.75] }, { line: [-0.95, 0.95, 0.5, -0.5] }, { line: [-0.3, 0.3, -0.35, -0.15] }, { line: [0.05, -0.05, 0.5, 0] }],
  magnet: [{ color: 'coral', fill: true, bend: [-0.7, -0.4, -0.7, 0.2, -0.4, 0.7, 0, 0.8, 0.4, 0.7, 0.7, 0.2, 0.7, -0.4] }, { line: [0.7, -0.4, 0.32, -0.4] }, { bend: [0.32, -0.4, 0.32, 0.15, 0, 0.42, -0.32, 0.15, -0.32, -0.4] }, { line: [-0.32, -0.4, -0.7, -0.4] }, { color: 'yellow', line: [-0.5, -0.6, -0.5, -0.9] }, { color: 'yellow', line: [0.5, -0.6, 0.5, -0.9] }],
  moon: [{ color: 'yellow', fill: true, bend: [0.3, -0.85, -0.35, -0.7, -0.7, 0, -0.35, 0.7, 0.35, 0.85, -0.05, 0.45, -0.15, -0.1, 0.02, -0.55, 0.3, -0.85] }],
  mountain: [{ color: 'lilac', fill: true, line: [-0.95, 0.7, -0.3, -0.7, 0.05, -0.05, 0.3, -0.4, 0.95, 0.7, -0.95, 0.7] }, { line: [-0.52, -0.2, -0.35, -0.32, -0.22, -0.15, -0.05, -0.25] }],
  person: [{ color: 'yellow', fill: true, ring: [0, -0.6, 0.25] }, { color: 'yellow', line: [0, -0.35, 0, 0.3, -0.3, 0.9] }, { color: 'yellow', line: [0, 0.3, 0.3, 0.9] }, { color: 'yellow', bend: [-0.45, 0.2, -0.25, -0.1, 0, -0.15, 0.25, -0.1, 0.45, 0.2] }],
  plane: [{ color: 'yellow', fill: true, bend: [0.95, 0.05, 0.6, -0.15, -0.5, -0.15, -0.75, -0.55, -0.9, -0.5, -0.8, 0.1, -0.2, 0.2, 0.6, 0.2, 0.95, 0.05] }, { line: [0.2, 0.08, -0.25, 0.65, -0.1, 0.1] }, { line: [0.15, -0.15, -0.1, -0.5, -0.1, -0.15] }],
  rain: [{ fill: true, bend: [-0.6, 0.05, -0.85, -0.25, -0.55, -0.45, -0.35, -0.8, 0.1, -0.8, 0.35, -0.55, 0.75, -0.5, 0.85, -0.15, 0.6, 0.05, -0.6, 0.05] }, { color: 'sky', line: [-0.45, 0.25, -0.58, 0.6] }, { color: 'sky', line: [0, 0.3, -0.13, 0.75] }, { color: 'sky', line: [0.45, 0.25, 0.32, 0.6] }],
  rocket: [{ fill: true, bend: [0, -0.95, 0.3, -0.45, 0.3, 0.4, 0, 0.45, -0.3, 0.4, -0.3, -0.45, 0, -0.95] }, { color: 'sky', fill: true, ring: [0, -0.3, 0.13] }, { color: 'coral', line: [0.3, 0.1, 0.6, 0.55, 0.28, 0.42] }, { color: 'coral', line: [-0.3, 0.1, -0.6, 0.55, -0.28, 0.42] }, { color: 'yellow', fill: true, bend: [-0.15, 0.5, 0, 0.98, 0.15, 0.5] }],
  snowflake: [...color('sky', rays(0, 0.85, 6)), ...color('sky', Array.from({ length: 6 }, (_, i): Stroke => {
    const turn = (i / 6) * Math.PI * 2;
    const arm = (far: number, off: number) => [Math.cos(turn + off) * far, Math.sin(turn + off) * far];
    return { line: [...arm(0.8, 0.28), ...arm(0.52, 0), ...arm(0.8, -0.28)] };
  }))],
  star: [{ color: 'yellow', fill: true, line: Array.from({ length: 11 }, (_, i) => [Math.cos((i * Math.PI) / 5 - Math.PI / 2) * (i % 2 ? 0.38 : 0.9), Math.sin((i * Math.PI) / 5 - Math.PI / 2) * (i % 2 ? 0.38 : 0.9)]).flat() }],
  sun: [{ color: 'yellow', fill: true, ring: [0, 0, 0.45] }, ...color('yellow', rays(0.62, 0.92, 9))],
  tree: [{ color: 'yellow', line: [-0.1, 0.95, -0.08, 0.2] }, { color: 'yellow', line: [0.12, 0.95, 0.08, 0.2] }, { color: 'mint', fill: true, bend: [-0.45, 0.25, -0.75, -0.1, -0.55, -0.5, -0.2, -0.85, 0.25, -0.85, 0.6, -0.5, 0.75, -0.1, 0.45, 0.25, 0, 0.3, -0.45, 0.25] }],
  volcano: [{ color: 'lilac', fill: true, line: [-0.95, 0.8, -0.28, -0.25, 0.28, -0.25, 0.95, 0.8, -0.95, 0.8] }, { color: 'coral', bend: [0, -0.25, -0.05, -0.7, -0.4, -0.9] }, { color: 'coral', bend: [0.08, -0.25, 0.12, -0.7, 0.45, -0.85] }, { color: 'coral', bend: [0, -0.25, 0.1, 0.1, -0.05, 0.45] }],
};

/** Draws one of the pictures, with its middle at a place and as tall and wide as `size`. */
export function picture(p: Pen, name: string, x: number, y: number, size: number, tint?: string) {
  const half = size / 2;
  const width = Math.max(3, Math.min(7, size / 26));
  for (const stroke of PICTURES[name] ?? []) {
    const look = { color: tint ?? stroke.color, width };
    if ('ring' in stroke) {
      const [cx, cy, r] = stroke.ring;
      if (stroke.fill) p.disc(x + cx * half, y + cy * half, r * half, { ...look, alpha: 0.45 });
      p.circle(x + cx * half, y + cy * half, r * half, look);
      continue;
    }
    const numbers = 'line' in stroke ? stroke.line : stroke.bend;
    const points = Array.from({ length: numbers.length / 2 }, (_, i): Point => [x + numbers[i * 2] * half, y + numbers[i * 2 + 1] * half]);
    const path = 'line' in stroke ? points : bend(points);
    if (stroke.fill) p.area(path, { ...look, alpha: 0.45 });
    p.path(path, look);
  }
}

/** A soft line through some points. */
function bend(points: Point[]): Point[] {
  const last = points.length - 1;
  const isClosed = points[0][0] === points[last][0] && points[0][1] === points[last][1];
  const at = (i: number) => (isClosed ? points[(i + last) % last] : points[Math.max(0, Math.min(last, i))]);
  const out: Point[] = [points[0]];
  for (let i = 0; i < last; i++) {
    const [a, b, c, d] = [at(i - 1), at(i), at(i + 1), at(i + 2)];
    for (let k = 1; k <= 7; k++) {
      const s = k / 7;
      const mix = (n: 0 | 1) => 0.5 * (2 * b[n] + (c[n] - a[n]) * s + (2 * a[n] - 5 * b[n] + 4 * c[n] - d[n]) * s * s + (3 * b[n] - a[n] - 3 * c[n] + d[n]) * s * s * s);
      out.push([mix(0), mix(1)]);
    }
  }
  return out;
}
