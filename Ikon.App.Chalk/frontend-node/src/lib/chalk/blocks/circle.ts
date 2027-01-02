import type { Point } from '../pen';
import { figure } from '../scene';
import { amount } from './balance';
import { type Block, ease } from './block';

export const circle: Block = (p, m) => {
  const { v } = m;
  const isUnrolled = p.isShown('unrolled');
  const room = p.h - 130 - (isUnrolled ? 90 : 0);
  const unit = ease(m, 'unit', Math.min(room / 2 / 10, (p.w - 100) / (2 * Math.PI * 10)) * (isUnrolled ? 1 : 1.25), 4);
  const [cx, cy] = [p.w / 2, 80 + room / 2];
  const r = v.radius * unit;
  const turn = (v.angle * Math.PI) / 180;
  const tip: Point = [cx + Math.cos(turn) * r, cy - Math.sin(turn) * r];

  p.part('circle', () => p.circle(cx, cy, r, { color: 'sky', width: 7 }));
  p.part('radius', () => {
    p.line([cx, cy], tip, { width: 6 });
    p.disc(cx, cy, 7, { alpha: 1 });
    p.text(amount(m, 'radius'), (cx + tip[0]) / 2 - Math.sin(turn) * 24, (cy + tip[1]) / 2 - Math.abs(Math.cos(turn)) * 24, { size: 28 });
  });
  p.part('angle', () => {
    p.line([cx, cy], [cx + r, cy], { width: 3, alpha: 0.6, dash: [4, 10] });
    p.circle(cx, cy, r * 0.3, { color: 'yellow', width: 5 }, 0, -turn);
    p.text(amount(m, 'angle'), cx + r + 18, cy - 24, { size: 28, color: 'yellow', align: 'left' });
  });
  p.part('sine', () => {
    p.line([tip[0], cy], tip, { color: 'coral', width: 7 });
    p.text(figure(v.sine), tip[0] + (Math.cos(turn) >= 0 ? 16 : -16), (cy + tip[1]) / 2, { size: 26, color: 'coral', align: Math.cos(turn) >= 0 ? 'left' : 'right' });
  });
  p.part('cosine', () => {
    p.line([cx, cy], [tip[0], cy], { color: 'mint', width: 7 });
    p.text(figure(v.cosine), (cx + tip[0]) / 2, cy + (Math.sin(turn) >= 0 ? 26 : -26), { size: 26, color: 'mint' });
  });
  // The rim laid out straight, with as much of it coloured as the arm has gone past
  p.part('unrolled', () => {
    const long = 2 * Math.PI * r;
    const [from, y] = [p.w / 2 - long / 2, p.h - 62];
    p.line([from, y], [from + long, y], { color: 'sky', width: 7 });
    for (let i = 0; i <= Math.PI; i++) p.line([from + i * 2 * r, y - 12], [from + i * 2 * r, y + 12], { width: 4 });
    if (v.angle > 0) {
      p.line([from, y - 6], [from + (long * v.angle) / 360, y - 6], { color: 'yellow', width: 9 });
      p.circle(cx, cy, r, { color: 'yellow', width: 9 }, 0, -turn);
    }
    p.text(figure(v.circumference), p.w / 2, y + 34, { size: 28, color: 'sky' });
  });
  m.grip(['angle'], (n) => [cx + Math.cos((n.angle * Math.PI) / 180) * r, cy - Math.sin((n.angle * Math.PI) / 180) * r], 'radius');
  m.grip(['radius'], (n) => [cx - n.radius * unit, cy], 'circle');
};
