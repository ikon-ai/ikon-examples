import type { Cover, Signature, Song, Spot } from './card';
import { loadImage } from './save/images';

/** Everything that the 3D card and the saved files need. */
export interface CardData {
  cover: Cover;
  signatures: Map<string, Signature>;
  spots: Spot[];
  song: Song | null;
}

interface ExampleFile {
  cover: Omit<Cover, 'art'> & { art: string };
  signatures: (Omit<Signature, 'photo'> & { photo: string })[];
  spots: Spot[];
  song: Song;
}

/** The made-up card of the first page, written by scripts/make-example.py. Everything on it is a line of a pen. */
export async function loadExample(): Promise<CardData> {
  const file = (await (await fetch('/example/card.json')).json()) as ExampleFile;
  const [art, ...photos] = await Promise.all([loadImage(file.cover.art), ...file.signatures.map((s) => (s.photo ? loadImage(s.photo) : null))]);
  return {
    cover: { ...file.cover, art },
    signatures: new Map(file.signatures.map((s, i) => [s.id, { ...s, name: '', words: '', hand: 0, color: 0, stickers: [], photo: photos[i] }])),
    spots: file.spots,
    song: file.song,
  };
}
