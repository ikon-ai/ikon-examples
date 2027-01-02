import type { Pen, Point } from '../pen';
import { figure } from '../scene';
import { amount } from './balance';
import { type Block, clamp, ease, keep } from './block';

const BULB = 30;

export const circuit: Block = (p, m) => {
  const { v } = m;
  const [left, right, top, bottom] = [Math.max(90, p.w * 0.16), p.w - Math.max(50, p.w * 0.14), p.h * 0.3, p.h - 90];
  const count = Math.round(v.bulbs);
  const isSide = v.parallel === 1;
  const rung = (i: number) => (count === 1 ? right : right - ((count - 1 - i) * (right - left) * 0.66) / 3);
  const bulbs: Point[] = Array.from({ length: count }, (_, i) => (isSide ? [rung(i), (top + bottom) / 2] : [left + ((right - left) * (i + 1)) / (count + 1), top]));
  const middle = (left + right) / 2;
  const [hinge, contact] = [Math.min(middle, left + 150), Math.min(middle, left + 150) - 74];
  const swing = ease(m, 'swing', v.closed ? 0 : 0.7, 14);

  p.part('battery', () => {
    const y = (top + bottom) / 2;
    p.line([left - 34, y - 12], [left + 34, y - 12], { color: 'yellow', width: 7 });
    p.line([left - 17, y + 12], [left + 17, y + 12], { color: 'yellow', width: 10 });
    p.text('+', left + 28, y - 36, { size: 28, color: 'yellow' });
    p.text(amount(m, 'volts'), left - 44, y, { size: 30, color: 'yellow', align: 'right' });
  });
  p.part('wire', () => {
    const y = (top + bottom) / 2;
    p.line([left, y - 18], [left, top]);
    let from = left;
    if (!isSide) {
      for (const [x] of bulbs) {
        p.line([from, top], [x - BULB, top]);
        from = x + BULB;
      }
    }
    p.line([from, top], [right, top]);
    if (isSide) {
      for (const [x, by] of bulbs) {
        p.line([x, top], [x, by - BULB]);
        p.line([x, by + BULB], [x, bottom]);
      }
    } else p.line([right, top], [right, bottom]);
    p.line([right, bottom], [hinge, bottom]);
    p.path([[contact, bottom], [left, bottom], [left, y + 18]]);
  });
  p.part('switch', () => {
    p.disc(hinge, bottom, 7, { color: 'mint', alpha: 1 });
    p.disc(contact, bottom, 7, { color: 'mint', alpha: 1 });
    p.line([hinge, bottom], [hinge - 78 * Math.cos(swing), bottom - 78 * Math.sin(swing)], { color: 'mint', width: 7 });
  });
  p.part('bulbs', () => bulbs.forEach((at) => bulb(p, at, ease(m, 'light', Math.sqrt(v.each_power / 48), 10))));
  p.part('flow', () => {
    const paths = isSide ? bulbs.map(([x]) => loop(left, x, top, bottom)) : [loop(left, right, top, bottom)];
    const each = isSide ? v.current / count : v.current;
    const gone = keep(m, 'gone', () => ({ at: 0 }));
    gone.at += clamp(each * 38, 0, 420) * m.dt;
    paths.forEach((path, i) => {
      for (let at = (gone.at + i * 17) % 52; at < path.long; at += 52) {
        const [x, y] = path.at(at);
        // Nothing hangs in the gap of an open switch
        if (!v.closed && y === bottom && x > contact && x < hinge) continue;
        p.disc(x, y, 6, { color: 'sky', alpha: 0.95 });
      }
    });
    p.text(`${figure(v.current)} A`, middle, bottom + 40, { size: 30, color: 'sky' });
  });
  m.grip(['closed'], (n) => (n.closed ? [contact, bottom] : [hinge - 60, bottom - 50]), 'switch');
};

function loop(left: number, right: number, top: number, bottom: number) {
  const [wide, tall] = [right - left, bottom - top];
  // From the battery's plus up, across the top, down and back along the bottom
  return {
    long: 2 * (wide + tall),
    at: (s: number): Point => (s < tall ? [left, bottom - s] : s < tall + wide ? [left + s - tall, top] : s < 2 * tall + wide ? [right, top + s - tall - wide] : [right - (s - 2 * tall - wide), bottom]),
  };
}

function bulb(p: Pen, [x, y]: Point, light: number) {
  for (const [r, alpha] of [[3.4, 0.1], [2.4, 0.16], [1.6, 0.25]]) p.disc(x, y, BULB * r * Math.min(1.25, 0.6 + light * 0.5), { color: 'yellow', alpha: alpha * clamp(light, 0, 1.4) });
  p.disc(x, y, BULB, { color: 'yellow', alpha: clamp(light, 0.04, 0.95) });
  p.circle(x, y, BULB, { width: 5 });
  p.line([x - BULB * 0.7, y - BULB * 0.7], [x + BULB * 0.7, y + BULB * 0.7], { width: 4 });
  p.line([x - BULB * 0.7, y + BULB * 0.7], [x + BULB * 0.7, y - BULB * 0.7], { width: 4 });
}
