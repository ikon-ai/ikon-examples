import type { Pen } from '../pen';
import { wrap } from '../pen';
import { picture } from '../pictures';
import type { Block } from './block';

/** Writes a question large on the board, and says where its last line ends. */
export function question(p: Pen, part: string, text: string): number {
  const size = Math.min(58, p.w / 13);
  const lines = wrap(text, Math.floor((p.w - 60) / (size * 0.55))).slice(0, 5);
  const top = p.h * 0.2;
  p.part(part, () => lines.forEach((line, i) => p.text(line, p.w / 2, top + i * size * 1.2, { size, weight: 700 })));
  return top + (lines.length - 0.5) * size * 1.2;
}

/** What is on the board while the lesson is being written: the question, and what it makes the teacher think of. */
export const opening: Block = (p, m) => {
  const under = question(p, 'title', m.scene.title);
  const count = m.scene.parts.length;
  const size = Math.min(230, p.h - under - 60, (p.w - 60) / count - 24);
  m.scene.parts.forEach((name, i) => p.part(name, () => picture(p, name, p.w / 2 + (i - (count - 1) / 2) * (size + Math.min(110, p.w * 0.05)), (under + p.h) / 2, size)));
};
