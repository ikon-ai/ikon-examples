import type { Point } from '../pen';
import { type Block, clamp, keep } from './block';

/** The ground is a piece of a very big ball, so that a low Sun shines through more air than a high one. */
const BALL = 2700;

export const light: Block = (p, m) => {
  const { v } = m;
  const eye: Point = [p.w / 2, p.h - 92];
  const thick = Math.min(150, p.h * 0.27);
  const far = Math.min(p.w / 2 - 54, p.h - 190);
  const sunAt = (height: number): Point => [eye[0] + far * Math.cos((height * Math.PI) / 180), eye[1] - far * Math.sin((height * Math.PI) / 180)];
  const sun = sunAt(v.sun);
  const arc = (radius: number): Point[] =>
    Array.from({ length: 41 }, (_, i): Point => {
      const x = (p.w * i) / 40;
      return [x, eye[1] + BALL - Math.sqrt(radius * radius - (x - eye[0]) ** 2)];
    });
  const ground = arc(BALL);
  const sky = arc(BALL + thick);
  const redness = clamp((40 - v.blue_left) / 38, 0, 1);

  // Where the light comes into the air on its way to the eye
  const low = Math.sin((v.sun * Math.PI) / 180);
  const inAir = Math.min(far, -BALL * low + Math.sqrt(BALL * BALL * low * low + 2 * BALL * thick + thick * thick));
  const onWay = (s: number): Point => [eye[0] + (sun[0] - eye[0]) * s, eye[1] + (sun[1] - eye[1]) * s];

  p.part('air', () => {
    const band = [...sky, ...[...ground].reverse()];
    p.area(band, { color: 'sky', alpha: p.isShown('blue') ? 0.42 * (1 - redness * 0.75) : 0.14 });
    if (redness > 0 && p.isShown('blue')) {
      p.area(band, { color: 'coral', alpha: 0.3 * redness });
      p.disc(sun[0], sun[1], 86, { color: 'coral', alpha: 0.25 * redness });
    }
    p.path(sky, { color: 'sky', width: 3, alpha: 0.6, dash: [4, 14] });
  });
  p.part('ground', () => p.path(ground, { color: 'mint', width: 7 }));
  p.part('sun', () => {
    const color = redness > 0.6 ? 'coral' : 'yellow';
    p.disc(sun[0], sun[1], 32, { color, alpha: 0.85 });
    p.circle(sun[0], sun[1], 32, { color, width: 5 });
    for (let i = 0; i < 9; i++) {
      const a = (i * Math.PI * 2) / 9 + m.t * 0.1;
      p.line([sun[0] + Math.cos(a) * 42, sun[1] + Math.sin(a) * 42], [sun[0] + Math.cos(a) * 56, sun[1] + Math.sin(a) * 56], { color, width: 5 });
    }
  });
  p.part('beam', () => {
    const across: Point = [(eye[1] - sun[1]) / far, (sun[0] - eye[0]) / far];
    const begin = 1 - 60 / far;
    for (const [color, side, kept] of [['coral', -1, v.red_left], ['yellow', 0, (v.red_left + v.blue_left) / 2], ['sky', 1, v.blue_left]] as const) {
      for (let i = 0; i < 12; i++) {
        const [a, b] = [begin - ((begin - 0.07) * i) / 12, begin - ((begin - 0.07) * (i + 1)) / 12];
        const gone = clamp(1 - (a * far) / inAir, 0, 1);
        const line = [onWay(a), onWay(b)].map(([x, y]): Point => [x + across[0] * side * 9, y + across[1] * side * 9]);
        p.path(line, { color, width: 7, alpha: (kept / 100) ** gone, exact: true });
      }
    }
  });
  p.part('blue', () => {
    const bits = keep(m, 'bits', () => Array.from({ length: 34 }, (_, i) => ({ s: ((i * 37) % 34) / 34, turn: i * 2.4, age: (i / 34) * 1.6 })));
    for (const bit of bits) {
      bit.age += m.dt;
      if (bit.age > 1.6) {
        bit.age = 0;
        bit.turn += 2.1;
      }
      const from = onWay((bit.s * 0.92 + 0.06) * Math.min(1, inAir / far));
      const long = 20 + bit.age * 85;
      const tip: Point = [from[0] + Math.cos(bit.turn) * long, from[1] + Math.sin(bit.turn) * long];
      if (tip[1] < eye[1] - 4) p.path([[from[0] + Math.cos(bit.turn) * (long - 20), from[1] + Math.sin(bit.turn) * (long - 20)], tip], { color: 'sky', width: 5, alpha: 0.95 * (1 - bit.age / 1.6), exact: true });
    }
  });
  p.part('eye', () => {
    const [x, y] = [eye[0], eye[1] + 2];
    p.circle(x, y - 60, 15, { width: 5 });
    p.path([[x, y - 45], [x, y - 20], [x - 12, y]], { width: 6 });
    p.path([[x, y - 20], [x + 12, y]], { width: 6 });
    p.path([[x - 17, y - 28], [x, y - 40], [x + 17, y - 28]], { width: 5 });
  });
  m.grip(['sun'], (n) => sunAt(n.sun), 'sun');
};
