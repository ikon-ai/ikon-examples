import { type Face, groups, joints, mould, type Part, type Piece, spots } from './clay';

export interface Order {
  id: number;
  parts: Part[];
  face: Face | null;
}

export interface Moulded {
  id: number;
  /** Every piece there is now. Only the new and changed ones come with a mesh. */
  keys: string[];
  pieces: Piece[];
  joints: ReturnType<typeof joints>;
  spots: ReturnType<typeof spots> | null;
}

const made = new Map<string, string>();

self.onmessage = (event: MessageEvent<Order>) => {
  const { id, parts, face } = event.data;
  const all = groups(parts);
  const pieces: Piece[] = [];
  for (const group of all) {
    const text = JSON.stringify(group.parts);
    if (made.get(group.key) === text) continue;
    made.set(group.key, text);
    pieces.push(mould(group));
  }
  const keys = all.map((g) => g.key);
  for (const key of [...made.keys()]) if (!keys.includes(key)) made.delete(key);
  const answer: Moulded = { id, keys, pieces, joints: joints(parts), spots: face ? spots(parts, face) : null };
  self.postMessage(answer, { transfer: pieces.flatMap((p) => [p.position.buffer, p.normal.buffer, p.color.buffer, p.weight.buffer, p.index.buffer]) });
};
