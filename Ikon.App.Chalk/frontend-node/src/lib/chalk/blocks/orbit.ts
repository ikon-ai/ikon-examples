import type { Point } from '../pen';
import { type Block, keep } from './block';

const HEAVY = 4;
const STAR = 0.42;
const PACE = 2.1;

interface Flight {
  x: number;
  y: number;
  vx: number;
  vy: number;
  distance: number;
  speed: number;
  trail: Point[];
  rest: number;
}

const launch = (distance: number, speed: number): Flight => ({ x: distance, y: 0, vx: 0, vy: speed, distance, speed, trail: [], rest: 0 });

/** One small step of falling round the heavy one. */
function fall(f: Pick<Flight, 'x' | 'y' | 'vx' | 'vy'>, dt: number) {
  const pull = () => -HEAVY / Math.hypot(f.x, f.y) ** 3;
  let g = pull();
  f.vx += (g * f.x * dt) / 2;
  f.vy += (g * f.y * dt) / 2;
  f.x += f.vx * dt;
  f.y += f.vy * dt;
  g = pull();
  f.vx += (g * f.x * dt) / 2;
  f.vy += (g * f.y * dt) / 2;
}

function wholePath(distance: number, speed: number): Point[] {
  const f = launch(distance, speed);
  const path: Point[] = [[f.x, f.y]];
  let turned = 0;
  for (let i = 0; i < 2600 && turned < Math.PI * 2; i++) {
    const before = Math.atan2(f.y, f.x);
    fall(f, 0.02);
    const step = Math.atan2(f.y, f.x) - before;
    turned += step < -3 ? step + Math.PI * 2 : step;
    if (i % 4 === 3) path.push([f.x, f.y]);
    const r = Math.hypot(f.x, f.y);
    if (r < STAR || r > 9) break;
  }
  return path;
}

export const orbit: Block = (p, m) => {
  const { v, o } = m;
  const [cx, cy] = [p.w / 2, (p.h + 50) / 2];
  const unit = Math.min(p.w / 2 - 20, (p.h - 70) / 2) / 4.3;
  const at = ([x, y]: Point): Point => [cx + x * unit, cy - y * unit];
  const memory = keep(m, 'orbit', () => ({ flight: launch(v.distance, v.speed), path: [] as Point[], key: '' }));

  const key = `${v.distance} ${v.speed}`;
  if (memory.key !== key) {
    memory.key = key;
    memory.path = wholePath(v.distance, v.speed);
    memory.flight = launch(v.distance, v.speed);
  }
  let f = memory.flight;

  if (p.isShown('speed')) {
    const steps = Math.max(1, Math.ceil(m.dt * PACE * 220));
    for (let i = 0; i < steps && f.rest === 0; i++) {
      fall(f, (m.dt * PACE) / steps);
      const r = Math.hypot(f.x, f.y);
      if (r < STAR + 0.12 || r > 9) f.rest = 0.001;
    }
    if (f.rest > 0 && (f.rest += m.dt) > 0.9) f = memory.flight = launch(v.distance, v.speed);
    f.trail.push([f.x, f.y]);
    if (f.trail.length > 70) f.trail.shift();
  }

  p.part('path', () => p.path(memory.path.map(at), { width: 3, alpha: 0.5, dash: [3, 13], exact: true }));
  p.part('star', () => {
    p.disc(cx, cy, STAR * unit, { color: 'sky', alpha: 0.65 });
    p.circle(cx, cy, STAR * unit, { color: 'sky', width: 6 });
    p.text(o.star_name ?? '', cx, cy + STAR * unit + 24, { size: 26, color: 'sky' });
  });
  const here = at([f.x, f.y]);
  if (f.trail.length > 2) p.part('speed', () => p.path(f.trail.map(at), { color: 'yellow', width: 5, alpha: 0.35, exact: true }));
  p.part('planet', () => {
    p.disc(here[0], here[1], 17, { color: 'yellow', alpha: 0.7 });
    p.circle(here[0], here[1], 17, { color: 'yellow', width: 5 });
    // Its name stays on the far side from the heavy one
    const out = Math.hypot(f.x, f.y);
    p.text(o.planet_name ?? '', here[0] + (f.x / out) * 58, here[1] - (f.y / out) * 40, { size: 26, color: 'yellow' });
  });
  p.part('pull', () => {
    const r = Math.hypot(f.x, f.y);
    const long = Math.min(Math.max(24, (HEAVY / r ** 2) * 60), (r - STAR) * unit - 26);
    if (long > 0) p.arrow([here[0] - (f.x / r) * 22, here[1] + (f.y / r) * 22], [here[0] - (f.x / r) * (22 + long), here[1] + (f.y / r) * (22 + long)], { color: 'coral', width: 6 });
  });
  const beginning = at([v.distance, 0]);
  const tip = (speed: number): Point => [beginning[0], beginning[1] - 26 - speed * 68 * (unit / 60)];
  p.part('speed', () => {
    p.circle(beginning[0], beginning[1], 17, { width: 3, alpha: 0.5, dash: [4, 8] });
    if (v.speed > 0) p.arrow([beginning[0], beginning[1] - 20], tip(v.speed), { color: 'mint', width: 6 });
  });
  m.grip(['distance'], (n) => at([n.distance, 0]), 'planet');
  m.grip(['speed'], (n) => tip(n.speed), 'speed');
};
