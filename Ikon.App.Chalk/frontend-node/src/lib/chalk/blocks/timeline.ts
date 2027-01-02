import { type Pen, type Point, wrap } from '../pen';
import type { Block } from './block';

const year = (x: number) => String(Math.round(x)).replace('-', '\u2212');

export const timeline: Block = (p, m) => {
  const { v, o } = m;
  const [from, to] = [Number(o.from), Number(o.to)];
  const events = [...m.scene.events].sort((a, b) => a.at - b.at);
  if (p.w > 800) wide(p);
  else tall(p);

  function wide(p: Pen) {
    const [left, right, middle] = [60, p.w - 60, (p.h + 50) / 2];
    const at = (x: number) => left + ((x - from) / (to - from)) * (right - left);
    p.part('line', () => {
      p.arrow([left - 24, middle], [right + 34, middle], { width: 6 });
      p.text(year(from), left, middle + 30, { size: 22 });
      p.text(year(to), right, middle + 30, { size: 22 });
    });
    p.part('events', () =>
      events.forEach((event, i) => {
        const side = i % 2 === 0 ? -1 : 1;
        const reach = 66 + (Math.floor(i / 2) % 2) * 88;
        const color = event.at <= v.at ? 'yellow' : 'white';
        const x = at(event.at);
        p.line([x, middle], [x, middle + side * reach], { color, width: 4 });
        p.disc(x, middle, 9, { color, alpha: 1 });
        const words = [year(event.at), ...wrap(event.text, 20).slice(0, 3)];
        words.forEach((line, k) => p.text(line, x, middle + side * (reach + 16) + (side < 0 ? k - words.length + 1 : k) * 25, { size: k === 0 ? 26 : 21, color }));
      }),
    );
    // The year stands on the side of the line that has no event near it
    const near = events.map((event, i) => ({ side: i % 2, far: Math.abs(at(event.at) - at(v.at)) })).filter(({ far }) => far < 70);
    pointer((x) => [at(x), middle], [0, near.length > 0 && near.every(({ side }) => side === 0) ? 48 : -44]);
  }

  function tall(p: Pen) {
    const [top, bottom, line] = [120, p.h - 50, 150];
    const at = (x: number) => top + ((x - from) / (to - from)) * (bottom - top);
    p.part('line', () => p.arrow([line, top - 24], [line, bottom + 28], { width: 6 }));
    let free = 0;
    p.part('events', () =>
      events.forEach((event) => {
        const color = event.at <= v.at ? 'yellow' : 'white';
        const words = wrap(`${year(event.at)} ${event.text}`, 30).slice(0, 3);
        const y = Math.max(at(event.at), free);
        free = y + words.length * 26 + 10;
        p.path([[line, at(event.at)], [line + 34, y]], { color, width: 4 });
        p.disc(line, at(event.at), 9, { color, alpha: 1 });
        words.forEach((text, k) => p.text(text, line + 44, y + k * 26, { size: 23, color, align: 'left' }));
      }),
    );
    pointer((x) => [line, at(x)], [-74, 0]);
  }

  function pointer(at: (x: number) => Point, off: Point) {
    const [x, y] = at(v.at);
    p.part('pointer', () => {
      p.circle(x, y, 17, { color: 'coral', width: 7 });
      p.text(year(v.at), x + off[0], y + off[1], { size: 34, color: 'coral' });
    });
    m.grip(['at'], (n) => at(n.at), 'pointer');
  }
};
