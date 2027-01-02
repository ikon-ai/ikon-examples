import type { Point } from '../pen';
import { figure } from '../scene';
import { type Block, clamp } from './block';
import { niceStep } from './graph';

export const numberline: Block = (p, m) => {
  const { v, o } = m;
  const [from, to] = [Number(o.from), Number(o.to)];
  const [left, right, middle] = [50, p.w - 50, p.h * 0.62];
  const at = (x: number): number => left + ((clamp(x, from, to) - from) / (to - from)) * (right - left);

  p.part('line', () => {
    p.arrow([p.w / 2, middle], [left - 24, middle], { width: 5 });
    p.arrow([p.w / 2, middle], [right + 24, middle], { width: 5 });
    const step = Math.max(1, niceStep(to - from, 20));
    const words = niceStep(to - from, p.w > 800 ? 12 : 6);
    for (let x = Math.ceil(from / step) * step; x <= to; x += step) {
      const isBig = Math.abs(x / words - Math.round(x / words)) < 1e-6;
      p.line([at(x), middle - (isBig ? 14 : 8)], [at(x), middle + (isBig ? 14 : 8)], { width: x === 0 ? 7 : 4 });
      if (isBig) p.text(figure(x), at(x), middle + 42, { size: 28, color: x === 0 ? 'yellow' : 'white' });
    }
  });
  p.part('jump', () => {
    if (v.jump === 0) return;
    const [a, b] = [at(v.start), at(v.end)];
    const high = Math.min(p.h * 0.36, 60 + Math.abs(b - a) * 0.4);
    const color = v.jump > 0 ? 'mint' : 'coral';
    const hop: Point[] = Array.from({ length: 31 }, (_, i): Point => [a + ((b - a) * i) / 30, middle - 18 - Math.sin((i / 30) * Math.PI) * high]);
    p.path(hop, { color, width: 7 });
    p.arrow(hop[26], hop[30], { color, width: 7 });
    p.text(`${v.jump > 0 ? '+' : ''}${figure(v.jump)}`, (a + b) / 2, middle - high - 48, { size: 40, color });
  });
  p.part('start', () => {
    p.disc(at(v.start), middle, 15, { color: 'sky', alpha: 1 });
    p.text(figure(v.start), at(v.start), middle + 84, { size: 38, color: 'sky' });
  });
  p.part('end', () => {
    p.circle(at(v.end), middle, 18, { color: 'yellow', width: 7 });
    p.text(figure(v.end), at(v.end), middle + (Math.abs(at(v.end) - at(v.start)) < 60 ? 124 : 84), { size: 38, color: 'yellow' });
  });
  m.grip(['jump'], (n) => [at(n.start + n.jump), middle - 18], 'jump');
  m.grip(['start'], (n) => [at(n.start), middle], 'start');
};
