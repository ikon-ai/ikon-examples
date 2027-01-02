import type { Pen, Point } from '../pen';
import { corners } from '../pen';
import { figure } from '../scene';
import { amount } from './balance';
import { type Block, clamp, keep } from './block';

const PIXELS_PER_METRE = 34;
const FASTEST = 22;

export const forces: Block = (p, m) => {
  const { v, o } = m;
  const ground = p.h - Math.max(150, p.h * 0.24);
  const size = 104 + v.mass * 5;
  const perNewton = Math.min(11, (p.w / 2 - size / 2 - 50) / 20);
  const body = keep(m, 'body', () => ({ x: 0, up: 0, speed: 0, rise: 0 }));

  // A plane and a rocket start in the air. The others start on the ground
  const above = o.body === 'plane' || o.body === 'rocket' ? 90 : 0;

  // The thing stays in the middle and the ground goes by under it
  if (p.isShown('net')) {
    body.speed = clamp(body.speed + (v.net_x / v.mass) * m.dt, -FASTEST, FASTEST);
    body.rise += (v.net_y / v.mass) * m.dt;
    body.x += body.speed * PIXELS_PER_METRE * m.dt;
    body.up += body.rise * PIXELS_PER_METRE * m.dt;
    const highest = Math.max(0, ground - size - above - 190);
    if (body.up <= -above || body.up >= highest) {
      body.up = clamp(body.up, -above, highest);
      body.rise = 0;
    }
  }

  const [x, y] = [p.w / 2, ground - size / 2 - 4 - above - body.up];
  p.part('ground', () => {
    if (o.body === 'boat') {
      const water = Array.from({ length: 60 }, (_, i): Point => [30 + ((p.w - 60) * i) / 59, ground - 10 + Math.sin(i * 0.9 + m.t * 1.4 - body.x * 0.02) * 6]);
      p.area([...water, [p.w - 30, p.h - 20], [30, p.h - 20]], { color: 'sky', alpha: 0.25 });
      p.path(water, { color: 'sky', width: 5 });
      return;
    }
    p.line([30, ground], [p.w - 30, ground], { width: 5, alpha: 0.8 });
    const gap = 90;
    for (let i = 0; i <= p.w / gap; i++) {
      const at = 30 + ((((i * gap - body.x) % (p.w - 60)) + (p.w - 60)) % (p.w - 60));
      p.path([[at, ground + 10], [at - 16, ground + 28]], { width: 4, alpha: 0.5, exact: true });
    }
  });
  p.part('body', () => {
    thing(p, o.body ?? 'box', x, y, size, body.x);
    p.text(amount(m, 'mass'), x, y + (o.body === 'boat' ? size * 0.28 : 0), { size: 26 });
  });

  const reach = size / 2 + 6;
  for (const [name, dx, dy, color] of [['right', 1, 0, 'mint'], ['left', -1, 0, 'coral'], ['up', 0, -1, 'sky'], ['down', 0, 1, 'lilac']] as const) {
    const tip = (force: number) => [x + dx * (reach + force * perNewton), y + dy * (reach + force * perNewton * (dy > 0 ? 0.5 : 0.75))] as const;
    p.part(name, () => {
      if (v[name] === 0) return;
      p.arrow([x + dx * reach, y + dy * reach], tip(v[name]), { color, width: 8 });
      const [tx, ty] = tip(v[name]);
      const words = [o[`${name}_name`], amount(m, name)].filter(Boolean).join(' ');
      if (dx) p.text(words, x + dx * (reach + 30), y - 34, { size: 25, color, align: dx > 0 ? 'left' : 'right' });
      else p.text(words, tx + 18, ty + dy * 4, { size: 25, color, align: 'left' });
    });
    m.grip([name], (n) => tip(n[name]), name);
  }

  p.part('net', () => {
    const at = p.h - 40;
    p.text(`${figure(Math.hypot(body.speed, body.rise))} m/s`, 40, at, { size: 30, color: 'yellow', align: 'left' });
    if (v.net_x !== 0) p.arrow([p.w / 2, at], [p.w / 2 + clamp(v.net_x * perNewton, -p.w / 2 + 190, p.w / 2 - 60), at], { color: 'yellow', width: 10 });
  });
};

function thing(p: Pen, kind: string, x: number, y: number, s: number, gone: number) {
  const look = { color: 'yellow', width: 6 };
  const shape = (points: [number, number][]) => {
    const at = points.map(([a, b]) => [x + a * s, y + b * s] as const);
    p.area(at, { color: 'yellow', alpha: 0.35 });
    p.path([...at, at[0]], look);
  };
  switch (kind) {
    case 'ball': {
      p.disc(x, y, s / 2, { color: 'yellow', alpha: 0.35 });
      const turn = gone / (s / 2);
      p.circle(x, y, s / 2, look);
      p.line([x + Math.cos(turn) * s * 0.36, y + Math.sin(turn) * s * 0.36], [x + Math.cos(turn) * s * 0.5, y + Math.sin(turn) * s * 0.5], look);
      return;
    }
    case 'car':
      shape([[-0.6, 0.32], [-0.6, 0], [-0.32, -0.04], [-0.18, -0.34], [0.2, -0.34], [0.36, -0.04], [0.6, 0.02], [0.6, 0.32]]);
      for (const side of [-0.34, 0.34]) p.circle(x + side * s, y + s * 0.36, s * 0.13, { width: 6 });
      return;
    case 'rocket':
      shape([[0, -0.62], [0.2, -0.26], [0.2, 0.28], [0.38, 0.5], [-0.38, 0.5], [-0.2, 0.28], [-0.2, -0.26]]);
      return;
    case 'plane':
      shape([[0.66, 0], [0.42, -0.14], [-0.4, -0.14], [-0.6, -0.42], [-0.66, -0.1], [-0.5, 0.12], [0.42, 0.14]]);
      p.path([[x + s * 0.1, y], [x - s * 0.18, y + s * 0.34]], look);
      return;
    case 'boat':
      shape([[-0.6, 0.1], [0.6, 0.1], [0.4, 0.46], [-0.42, 0.46]]);
      p.path([[x, y + s * 0.1], [x, y - s * 0.55], [x + s * 0.36, y], [x, y]], { width: 5 });
      return;
    default:
      p.area(corners(x, y, s, s), { color: 'yellow', alpha: 0.35 });
      p.box(x, y, s, s, look);
  }
}
