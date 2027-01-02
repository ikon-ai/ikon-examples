import { value } from '../formula';
import type { Point } from '../pen';
import { figure } from '../scene';
import { type Block, keep } from './block';

/** A distance between marks such as 1, 2, 5 or 10, for about so many marks. */
export function niceStep(range: number, marks: number): number {
  const about = range / marks;
  const ten = 10 ** Math.floor(Math.log10(about));
  const share = about / ten;
  return ten * (share <= 1 ? 1 : share <= 2 ? 2 : share <= 5 ? 5 : 10);
}

export const graph: Block = (p, m) => {
  const { v, o, scene } = m;
  const [from, to] = [Number(o.from), Number(o.to)];
  const [left, right, top, bottom] = [84, p.w - 44, 124, p.h - 78];
  const names = { ...v };
  const y = (which: string, x: number) => {
    names.x = x;
    return value(scene.curves[which], names);
  };
  const [low, high] = keep(m, 'range', () => {
    const given = [Number(o.low), Number(o.high)];
    if (o.low !== undefined && o.high !== undefined && given[1] > given[0]) return given;
    const all = Object.keys(scene.curves).flatMap((which) => Array.from({ length: 61 }, (_, i) => y(which, from + ((to - from) * i) / 60))).filter(Number.isFinite);
    const [least, most] = [Math.min(0, ...all), Math.max(0, ...all)];
    const room = (most - least || 1) * 0.12;
    return [least < 0 ? least - room : 0, most > 0 ? most + room : 0];
  });
  const at = (x: number, height: number): Point => [left + ((x - from) / (to - from)) * (right - left), bottom - ((height - low) / (high - low)) * (bottom - top)];
  const inside = (height: number) => Math.min(high, Math.max(low, height));
  const across = Math.min(high, Math.max(low, 0));
  const upright = Math.min(to, Math.max(from, 0));

  p.part('axes', () => {
    p.arrow(at(from, across), [right + 18, at(0, across)[1]], { width: 4 });
    p.arrow(at(upright, low), [at(upright, 0)[0], top - 18], { width: 4 });
    const step = niceStep(to - from, p.w > 800 ? 10 : 6);
    for (let x = Math.ceil(from / step) * step; x <= to + step / 1e6; x += step) {
      const [px, py] = at(x, across);
      p.line([px, py - 6], [px, py + 6], { width: 3 });
      if (Math.abs(x) > step / 1e6) p.text(figure(x), px, py + 24, { size: 20 });
    }
    const rise = niceStep(high - low, 5);
    for (let h = Math.ceil(low / rise) * rise; h <= high + rise / 1e6; h += rise) {
      const [px, py] = at(upright, h);
      p.line([px - 6, py], [px + 6, py], { width: 3 });
      if (Math.abs(h) > rise / 1e6) p.text(figure(h), px - 14, py, { size: 20, align: 'right' });
    }
    p.text(o.x_name ?? '', right, p.h - 26, { size: 24, align: 'right' });
    p.text(o.y_name ?? '', at(upright, 0)[0] + 16, top - 20, { size: 24, align: 'left' });
  });

  for (const [part, which, color] of [['curve', 'y', 'sky'], ['curve2', 'y2', 'coral']] as const) {
    if (scene.curves[which] === undefined) continue;
    p.part(part, () => {
      let run: Point[] = [];
      for (let i = 0; i <= 160; i++) {
        const x = from + ((to - from) * i) / 160;
        const height = y(which, x);
        if (Number.isFinite(height) && height >= low && height <= high) run.push(at(x, height));
        else {
          p.path(run, { color, width: 7 });
          run = [];
        }
      }
      p.path(run, { color, width: 7 });
    });
  }
  const point = at(v.at, inside(v.value));
  p.part('slope', () => {
    if (!Number.isFinite(v.slope)) return;
    const wide = (to - from) * 0.17;
    const rise = ((v.slope * wide) / (high - low)) * (bottom - top);
    const run = (wide / (to - from)) * (right - left);
    const long = Math.hypot(rise, run) / 130;
    p.line([point[0] - run / long, point[1] + rise / long], [point[0] + run / long, point[1] - rise / long], { color: 'mint', width: 5 });
  });
  p.part('point', () => {
    p.path([at(v.at, across), point, at(upright, inside(v.value))], { color: 'yellow', width: 3, alpha: 0.7, dash: [4, 10] });
    p.disc(point[0], point[1], 13, { color: 'yellow', alpha: 1 });
    // The text goes on the side where the curve is lower, so that the curve does not cross it
    const isLeft = point[0] > p.w - 190 || (v.slope > 0 && point[0] > left + 190);
    p.text(`(${figure(v.at)}, ${figure(v.value)})`, point[0] + (isLeft ? -26 : 26), point[1] - 30, { size: 26, color: 'yellow', align: isLeft ? 'right' : 'left' });
  });
  m.grip(['at'], (n) => at(n.at, inside(y('y', n.at))), 'point');
};
