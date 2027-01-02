import type { Point } from '../pen';
import { amount } from './balance';
import { type Block, ease, keep } from './block';

const METRES = 12;

export const wave: Block = (p, m) => {
  const { v, o } = m;
  const [left, right] = [50, p.w - 50];
  const metre = (right - left) / METRES;
  const isSound = o.kind === 'sound';
  const isSum = p.isShown('sum');
  const tall = ease(m, 'tall', ((p.h - (isSound ? 250 : 170)) / 2) * (isSum ? 0.9 / Math.max(6, v.height + v.height2) : 0.082), 4);
  const middle = (p.h + (isSound ? 90 : 40)) / 2;
  const moved = keep(m, 'moved', () => ({ at: 0 }));
  moved.at += v.speed * 0.45 * m.dt;
  const one = (x: number) => v.height * Math.cos((2 * Math.PI * (x - moved.at)) / v.length);
  const two = (x: number) => v.height2 * Math.cos(2 * Math.PI * ((x - moved.at) / v.length - v.shift));
  const curve = (f: (x: number) => number): Point[] => Array.from({ length: 121 }, (_, i): Point => [left + ((right - left) * i) / 120, middle - tall * f((METRES * i) / 120)]);

  p.part('line', () => p.line([left - 20, middle], [right + 20, middle], { width: 3, alpha: 0.45, dash: [4, 14] }));
  // The names stay clear of the curves
  const names = middle - 10 * tall - 22;
  p.part('wave', () => {
    const points = curve(one);
    if (o.kind === 'water') p.area([...points, [right, p.h - 50], [left, p.h - 50]], { color: 'sky', alpha: 0.3 });
    if (isSound) air(isSum ? (x) => one(x) + two(x) : one);
    p.path(points, { color: 'sky', width: 7, alpha: isSum ? 0.6 : 1, exact: true });
    p.text(o.name ?? '', left, Math.max(names, isSound ? 178 : 100), { size: 26, color: 'sky', align: 'left' });
  });
  p.part('height', () => {
    p.arrow([left - 22, middle], [left - 22, middle - v.height * tall], { color: 'mint', width: 5 });
    p.text(amount(m, 'height'), left - 10, middle - (v.height * tall) / 2, { size: 26, color: 'mint', align: 'left' });
  });
  p.part('length', () => {
    const y = p.h - 58;
    p.arrow([left + metre * v.length * 0.5, y], [left, y], { color: 'yellow', width: 5 });
    p.arrow([left + metre * v.length * 0.5, y], [left + metre * v.length, y], { color: 'yellow', width: 5 });
    p.text(amount(m, 'length'), left + (metre * v.length) / 2, y + 26, { size: 26, color: 'yellow' });
  });
  p.part('wave2', () => {
    p.path(curve(two), { color: 'coral', width: 7, alpha: isSum ? 0.6 : 1, exact: true });
    p.text(o.name2 ?? '', right, Math.max(names, isSound ? 178 : 100), { size: 26, color: 'coral', align: 'right' });
  });
  p.part('sum', () => p.path(curve((x) => one(x) + two(x)), { color: 'yellow', width: 10, exact: true }));
  m.grip(['height'], (n) => [left - 22, middle - n.height * tall], 'height');
  m.grip(['length'], (n) => [left + metre * n.length, p.h - 58], 'length');
  m.grip(['height2'], (n) => [right + 14, middle - n.height2 * tall], 'wave2');

  // The air that the sound goes through, pressed together and pulled apart
  function air(f: (x: number) => number) {
    for (let i = 0; i < 74; i++) {
      const x = (METRES * (i + 0.5)) / 74;
      const push = f(x - v.length / 4) * 0.045 * Math.min(2, v.length / 3);
      p.disc(left + metre * (x + push), 104 + ((i * 37) % 5) * 11, 3.2, { alpha: 0.75 });
    }
  }
};
