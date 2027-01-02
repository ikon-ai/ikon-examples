import { type Point, corners } from '../pen';
import { type Block } from './block';

export const fraction: Block = (p, m) => {
  const { v, o } = m;
  const isTwo = o.second === 'yes';
  const isPie = o.kind === 'pie';

  for (const [row, whole, pieces, top, bottom, name, color] of [[0, 'whole', 'pieces', 'top', 'bottom', o.name, 'sky'], [1, 'whole2', 'pieces2', 'top2', 'bottom2', o.name2, 'coral']] as const) {
    if (row === 1 && !isTwo) continue;
    const high = (p.h - 80) / (isTwo ? 2 : 1);
    const y = 80 + high * (row + 0.5);
    const wholes = Math.max(1, Math.ceil(v[top] / v[bottom]));
    // The name and the fraction stay next to a pie, which is as wide as it is high
    const span = isPie ? Math.min(p.w - 194, wholes * Math.min(high, 420)) : p.w - 194;
    const left = (p.w - 106 - span) / 2;
    const beside = left + span + 70;
    const wide = span / wholes;
    const r = Math.min(wide / 2 - 8, high / 2 - 34, 170);
    const centre = (i: number): Point => [left + wide * (i + 0.5), y + 8];
    const slice = (i: number, share: number): Point => {
      const [cx, cy] = centre(i);
      const turn = share * Math.PI * 2 - Math.PI / 2;
      return [cx + Math.cos(turn) * r, cy + Math.sin(turn) * r];
    };
    const tall = Math.min(110, high - 80);
    const count = Math.round(v[bottom]);

    p.part(pieces, () => {
      for (let i = 0; i < v[top]; i++) {
        const [w, k] = [Math.floor(i / count), i % count];
        if (isPie) p.area([centre(w), ...Array.from({ length: 13 }, (_, s) => slice(w, (k + s / 12) / count))], { color, alpha: 0.6 });
        else p.area(corners(left + wide * w + 5 + ((wide - 10) * (k + 0.5)) / count, y + 8, (wide - 10) / count - 4, tall - 6), { color, alpha: 0.6 });
      }
      p.text(`${v[top]}`, beside, y - 26, { size: 48, color });
      p.line([beside - 32, y + 6], [beside + 32, y + 6], { width: 6 });
      p.text(`${count}`, beside, y + 42, { size: 48 });
    });
    p.part(whole, () => {
      for (let i = 0; i < wholes; i++) {
        if (isPie) {
          p.circle(centre(i)[0], centre(i)[1], r, { width: 6 });
          for (let k = 0; k < count && count > 1; k++) p.line(centre(i), slice(i, k / count), { width: 4 });
        } else {
          p.box(left + wide * (i + 0.5), y + 8, wide - 10, tall, { width: 6 });
          for (let k = 1; k < count; k++) p.line([left + wide * i + 5 + ((wide - 10) * k) / count, y + 8 - tall / 2], [left + wide * i + 5 + ((wide - 10) * k) / count, y + 8 + tall / 2], { width: 4 });
        }
      }
      p.text(name ?? '', left, isPie ? y - high / 2 + 24 : y - tall / 2 - 18, { size: 26, color, align: 'left' });
    });
    // How many are taken, at the edge of the colour
    m.grip([top], (n) => {
      const w = Math.min(wholes - 1, Math.floor(Math.max(0, n[top] - 1e-6) / count));
      const share = (n[top] - w * count) / count;
      return isPie ? slice(w, share) : [left + wide * w + 5 + (wide - 10) * share, y + 8];
    }, pieces);
  }
};
