import type { Point } from '../pen';
import { figure } from '../scene';
import { amount } from './balance';
import { type Block, clamp, ease, keep } from './block';

interface Grain {
  x: number;
  y: number;
  vx: number;
  vy: number;
}

const MOST = 60;
const SIZE = 11;

export const particles: Block = (p, m) => {
  const { v, o } = m;
  const [left, top, bottom] = [70, 110, p.h - 70];
  const unit = (p.w - 180) / 10;
  const wall = left + v.space * unit;
  const state = o.matter === 'yes' ? v.state : 2;
  const grains = keep(m, 'grains', () => Array.from({ length: MOST }, (_, i): Grain => ({ x: left + 20 + ((i * 97) % 100) * 0.01 * (v.space * unit - 40), y: top + 20 + ((i * 61) % 100) * 0.01 * (bottom - top - 40), vx: Math.cos(i * 2.4), vy: Math.sin(i * 2.4) })));
  const speed = 13 * Math.sqrt(v.temperature);
  const count = Math.round(v.count);
  const across = Math.max(1, Math.floor((wall - left - 10) / (SIZE * 2.25)));

  for (let i = 0; i < count; i++) {
    const g = grains[i];
    if (state === 2) {
      g.x += g.vx * speed * m.dt;
      g.y += g.vy * speed * m.dt;
      if (g.x < left + SIZE || g.x > wall - SIZE) g.vx = g.x < left + SIZE ? Math.abs(g.vx) : -Math.abs(g.vx);
      if (g.y < top + SIZE || g.y > bottom - SIZE) g.vy = g.y < top + SIZE ? Math.abs(g.vy) : -Math.abs(g.vy);
    } else {
      // Water settles at the bottom and slides about. Ice keeps its rows and only trembles
      const [column, row] = [i % across, Math.floor(i / across)];
      const slide = state === 1 ? Math.sin(m.t * 0.9 + i * 1.7) * SIZE * 1.3 : 0;
      const shake = state === 1 ? 2.2 : (v.temperature / 273) * 1.8;
      const home: Point = [left + SIZE + 6 + column * SIZE * 2.25 + (row % 2) * SIZE + slide, bottom - SIZE - 5 - row * SIZE * 2];
      const quick = 1 - Math.exp(-5 * m.dt);
      g.x += (home[0] + Math.sin(m.t * 31 + i * 5) * shake - g.x) * quick;
      g.y += (home[1] + Math.cos(m.t * 27 + i * 3) * shake - g.y) * quick;
    }
    g.x = clamp(g.x, left + SIZE, wall - SIZE);
    g.y = clamp(g.y, top + SIZE, bottom - SIZE);
  }

  const heat = clamp((v.temperature - 50) / 550, 0, 1);
  p.part('box', () => p.path([[left + 10 * unit + 16, top], [left, top], [left, bottom], [left + 10 * unit + 16, bottom]], { width: 6 }));
  p.part('particles', () => {
    for (const g of grains.slice(0, count)) p.disc(g.x, g.y, SIZE, { color: heat > 0.6 ? 'coral' : heat > 0.3 ? 'yellow' : 'sky', alpha: 0.9 });
    p.text([o.name, amount(m, 'temperature')].filter(Boolean).join(', '), left, bottom + 34, { size: 26, align: 'left' });
  });
  p.part('wall', () => {
    p.line([wall, top + 5], [wall, bottom - 5], { color: 'mint', width: 11 });
    p.line([wall + 6, (top + bottom) / 2], [wall + 40, (top + bottom) / 2], { color: 'mint', width: 9 });
  });
  p.part('gauge', () => {
    const [x, y, r] = [p.w - 74, p.h - 52, 46];
    p.circle(x, y, r, { color: 'yellow', width: 5 }, Math.PI, Math.PI * 2);
    const turn = Math.PI * (1 + clamp(ease(m, 'pressure', v.pressure) / 6, 0, 1));
    p.line([x, y], [x + Math.cos(turn) * r * 0.85, y + Math.sin(turn) * r * 0.85], { color: 'yellow', width: 6 });
    p.text(figure(v.pressure), x, y + 24, { size: 26, color: 'yellow' });
  });
  m.grip(['space'], (n) => [left + n.space * unit + 40, (top + bottom) / 2], 'wall');
};
