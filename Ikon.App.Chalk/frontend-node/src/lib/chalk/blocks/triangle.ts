import type { Point } from '../pen';
import { figure } from '../scene';
import { type Block, ease } from './block';

export const triangle: Block = (p, m) => {
  const { v, o } = m;
  const { a, b, c } = v;
  const hasSquares = o.squares === 'yes';
  const [wide, tall] = hasSquares ? [a + 2 * b, 2 * a + b] : [a, b];
  const unit = ease(m, 'unit', Math.min((p.w - 150) / wide, (p.h - 190) / tall, 90), 6);
  // The corner with the right angle
  const x = ease(m, 'x', p.w / 2 - (hasSquares ? wide / 2 - b : a / 2) * unit, 6);
  const y = ease(m, 'y', (p.h + 62) / 2 + (hasSquares ? tall / 2 - a : b / 2) * unit, 6);
  const at = (right: number, up: number): Point => [x + right * unit, y - up * unit];
  const [corner, far, high] = [at(0, 0), at(a, 0), at(0, b)];

  const square = (part: string, points: Point[], color: string, size: number) =>
    p.part(part, () => {
      p.area(points, { color, alpha: 0.35 });
      p.path([...points, points[0]], { color, width: 5 });
      p.text(figure(size), (points[0][0] + points[2][0]) / 2, (points[0][1] + points[2][1]) / 2, { size: Math.min(40, 14 + unit), color: 'white' });
    });
  if (hasSquares) {
    square('square_a', [corner, far, at(a, -a), at(0, -a)], 'coral', v.a_squared);
    square('square_b', [corner, high, at(-b, b), at(-b, 0)], 'mint', v.b_squared);
    square('square_c', [far, high, at(b, b + a), at(a + b, a)], 'yellow', v.c_squared);
  }
  p.part('triangle', () => {
    p.area([corner, far, high], { alpha: 0.2 });
    p.path([corner, far, high, corner], { width: 7 });
    const s = Math.min(20, unit * 0.5);
    p.path([[corner[0] + s, corner[1]], [corner[0] + s, corner[1] - s], [corner[0], corner[1] - s]], { width: 3 });
    const size = 32;
    // With squares on the sides the lengths go into them, next to the sides
    const off = hasSquares ? 22 : 28;
    p.text(figure(a), (corner[0] + far[0]) / 2, corner[1] + off, { size, color: 'coral' });
    p.text(figure(b), corner[0] - off, (corner[1] + high[1]) / 2, { size, color: 'mint' });
    p.text(figure(c), (far[0] + high[0]) / 2 + (off * b) / c, (far[1] + high[1]) / 2 - (off * a) / c, { size, color: 'yellow' });
  });
  p.part('angle', () => {
    const r = Math.min(70, unit * a * 0.4);
    p.circle(far[0], far[1], r, { color: 'sky', width: 5 }, Math.PI, Math.PI + (v.angle * Math.PI) / 180);
    if (!hasSquares) p.text(`${figure(v.angle)}°`, far[0] + 14, far[1] - 26, { size: 26, color: 'sky', align: 'left' });
  });
  m.grip(['a'], (n) => at(n.a, 0), 'triangle');
  m.grip(['b'], (n) => at(0, n.b), 'triangle');
};
