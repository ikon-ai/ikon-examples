import { type Tokens, value } from '../formula';
import { type Point, corners } from '../pen';
import { picture } from '../pictures';
import { figure } from '../scene';
import type { Block } from './block';

const [WIDE, HIGH] = [100, 60];

/** A drawing that the AI made up. Its places are sums, and nothing in it is a program. */
export const sketch: Block = (p, m) => {
  const { v, scene } = m;
  const unit = Math.min(p.w / WIDE, p.h / HIGH);
  const at = (x: number, y: number): Point => [p.w / 2 + (x - WIDE / 2) * unit, p.h / 2 - (y - HIGH / 2) * unit];

  for (const part of scene.parts) {
    p.part(part, () => {
      for (const item of scene.items) {
        if (item.name !== part || item.kind === 'drag') continue;
        const n = (name: string, names = v) => value(item.numbers[name], names);
        const place = (name: string) => at(n(`${name}_x`), n(`${name}_y`));
        const look = { color: item.color, width: 6, dash: item.isDashed ? [6, 12] : undefined };
        const rub = (points: Point[]) => item.isFilled && p.area(points, { color: item.color, alpha: 0.5 });
        switch (item.kind) {
          case 'line':
            p.line(place('from'), place('to'), look);
            break;
          case 'arrow':
            p.arrow(place('from'), place('to'), look);
            break;
          case 'circle': {
            const [x, y] = place('at');
            const r = n('r') * unit;
            if (item.isFilled) p.disc(x, y, r, { color: item.color, alpha: 0.55 });
            p.circle(x, y, r, look);
            break;
          }
          case 'box': {
            const [x, y] = place('at');
            const [w, h] = [n('size_x') * unit, n('size_y') * unit];
            const turn = item.numbers.turn ? (-n('turn') * Math.PI) / 180 : 0;
            rub(corners(x, y, w, h, turn));
            p.box(x, y, w, h, look, turn);
            break;
          }
          case 'curve': {
            const names = { ...v };
            const points = Array.from({ length: 81 }, (_, i) => {
              names.s = i / 80;
              return at(n('x', names), n('y', names));
            }).filter((point) => point.every(Number.isFinite));
            rub(points);
            p.path(points, look);
            break;
          }
          case 'picture': {
            const [x, y] = place('at');
            picture(p, item.text, x, y, n('size') * unit, item.color === 'white' ? undefined : item.color);
            break;
          }
          case 'dots': {
            const [w, h] = [n('size_x'), n('size_y')];
            const [left, top] = [n('at_x') - w / 2, n('at_y') - h / 2];
            for (let i = 0; i < Math.min(80, n('n')); i++) {
              const [x, y] = at(left + w * ((0.37 + i * 0.7549) % 1), top + h * ((0.61 + i * 0.5698) % 1));
              p.circle(x, y, 7, { color: item.color, width: 5 });
            }
            break;
          }
          case 'text': {
            const [x, y] = place('at');
            p.text(item.text.replace(/\{(\w+)\}/g, (_, name: string) => figure(v[name] ?? NaN)), x, y, { size: 28, color: item.color });
          }
        }
      }
    });
  }
  for (const item of scene.items) {
    if (item.kind === 'drag') m.grip([item.name], (names) => at(...worked(item.numbers, names)));
  }
};

const worked = (numbers: Record<string, Tokens>, names: Parameters<typeof value>[1]): [number, number] => [value(numbers.at_x, names), value(numbers.at_y, names)];
