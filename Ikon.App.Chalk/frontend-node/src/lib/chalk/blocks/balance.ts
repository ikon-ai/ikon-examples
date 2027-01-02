import type { Pen, Point } from '../pen';
import { corners } from '../pen';
import { figure } from '../scene';
import { type Block, type Moment, ease } from './block';

const LONGEST_ARM = 6;

export const balance: Block = (p, m) => {
  const { v, o } = m;
  const unit = Math.min((p.w - 90) / (2 * LONGEST_ARM + 1.6), 74);
  const lean = 0.24;
  const drop = Math.sin(lean) * (LONGEST_ARM + 0.6) * unit;
  const ground = p.h - 78;
  const middle: Point = [p.w / 2, ground - drop - 8];
  const all = v.left_turn + v.right_turn;
  const angle = ease(m, 'angle', lean * Math.tanh((3 * v.tilt) / all), 5);
  const along = (at: number, up = 0): Point => [middle[0] + at * unit * Math.cos(angle) + up * Math.sin(angle), middle[1] + at * unit * Math.sin(angle) - up * Math.cos(angle)];

  p.part('stone', () => {
    const stone: Point[] = [[middle[0], middle[1] + 6], [middle[0] + 46, ground], [middle[0] - 46, ground], [middle[0], middle[1] + 6]];
    p.area(stone, { color: 'lilac', alpha: 0.45 });
    p.path(stone, { color: 'lilac', width: 6 });
    p.line([40, ground + 4], [p.w - 40, ground + 4], { width: 4, alpha: 0.7 });
  });
  p.part('beam', () => {
    const end = LONGEST_ARM + 0.6;
    p.area(corners(middle[0], middle[1], 2 * end * unit, 14, angle), { color: 'yellow', alpha: 0.45 });
    p.box(middle[0], middle[1], 2 * end * unit, 14, { color: 'yellow', width: 5 }, angle);
  });

  for (const [side, sign, color] of [['left', -1, 'coral'], ['right', 1, 'sky']] as const) {
    const at = sign * v[`${side}_at`];
    const size = (kilos: number) => 34 + 13 * Math.cbrt(kilos) * (unit / 74);
    const tall = o.look === 'people' ? size(v[side]) * 1.9 : size(v[side]);
    p.part(side, () => {
      if (o.look === 'people') person(p, along(at, 8), tall, angle, color);
      else {
        const [x, y] = along(at, 8 + tall / 2);
        p.area(corners(x, y, tall, tall, angle), { color, alpha: 0.5 });
        p.box(x, y, tall, tall, { color, width: 6 }, angle);
      }
      const [x, y] = along(at, tall + 62);
      p.text(o[`${side}_name`] ?? '', x, y, { size: 26, color });
      p.text(amount(m, side), x, y + 30, { size: 28 });
    });
    p.part('distances', () => {
      const mark = ground + 32;
      p.arrow([middle[0] + sign * 8, mark], [middle[0] + at * unit, mark], { color, width: 4 });
      p.text(amount(m, `${side}_at`), middle[0] + (at * unit) / 2, mark + 24, { size: 24, color });
    });
    m.grip([`${side}_at`], (n) => along(sign * n[`${side}_at`], 8 + tall / 2), side);
    m.grip([side], (n) => along(at, 8 + (o.look === 'people' ? 1.9 : 1) * size(n[side])), side);
  }
};

/** A number with its unit, as the drawing's knob has it. */
export function amount(m: Moment, name: string): string {
  const unit = m.scene.knobs.find((k) => k.name === name)?.unit ?? '';
  return `${figure(m.v[name])}${unit === '' || unit === '\u00b0' ? unit : ` ${unit}`}`;
}

function person(p: Pen, [x, y]: Point, tall: number, turn: number, color: string) {
  const at = (dx: number, up: number): Point => [x + dx * tall * Math.cos(turn) + up * tall * Math.sin(turn), y + dx * tall * Math.sin(turn) - up * tall * Math.cos(turn)];
  const [hx, hy] = at(0, 0.82);
  p.disc(hx, hy, tall * 0.17, { color, alpha: 0.5 });
  p.circle(hx, hy, tall * 0.17, { color, width: 6 });
  p.path([at(0, 0.65), at(0, 0.18), at(-0.24, 0.16), at(-0.26, 0)], { color, width: 7 });
  p.path([at(0, 0.18), at(0.24, 0.16), at(0.26, 0)], { color, width: 7 });
  p.path([at(-0.27, 0.36), at(0, 0.55), at(0.27, 0.36)], { color, width: 6 });
}
