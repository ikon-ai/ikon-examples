import { memo } from 'react';

// One silhouette per kind on a 100x100 grid. White pieces are paper with an ink outline, black ones ink with a paper
// detail line, so they read the same in every theme and stay apart without relying on colour.
const SHAPES: Record<string, { body: string; detail?: string }> = {
  p: {
    body: 'M50 17a13 13 0 1 1 0 26a13 13 0 1 1 0-26z M38 47h24l7 28H31z M25 77h50a3 3 0 0 1 3 3v6H22v-6a3 3 0 0 1 3-3z',
  },
  r: {
    body: 'M26 16h11v9h7v-9h12v9h7v-9h11v20l-7 7v29l8 6v10H25V78l8-6V43l-7-7z',
    detail: 'M33 43h34 M33 72h34',
  },
  n: {
    body: 'M28 86h48v-4c0-18-4-34-10-46c-4-8-9-13-12-16l1-8l-8 6c-6 2-11 6-15 12l-10 14c-2 4-2 7 1 9l3 2c3 2 6 1 9-1l8-6c2-1 4 0 4 2c-2 8-9 14-15 22c-3 4-4 8-4 14z',
    detail: 'M44 34a2.5 2.5 0 1 0 0.1 0z M62 40c3 10 4 22 4 36',
  },
  b: {
    body: 'M50 8a6 6 0 1 1 0 12a6 6 0 1 1 0-12z M50 22c14 9 20 22 14 36l-2 4H38l-2-4c-6-14 0-27 14-36z M35 64h30v6H35z M27 74h46l5 8v6H22v-6z',
    detail: 'M57 31l-11 13',
  },
  q: {
    body: 'M18 30a5 5 0 1 1 0.1 0z M34 22a5 5 0 1 1 0.1 0z M50 18a5 5 0 1 1 0.1 0z M66 22a5 5 0 1 1 0.1 0z M82 30a5 5 0 1 1 0.1 0z M20 36l12 34h36l12-34l-14 16l-4-24l-12 22l-12-22l-4 24z M30 72h40l4 8v8H26v-8z',
    detail: 'M32 70h36',
  },
  k: {
    body: 'M46 6h8v8h8v8h-8v8h-8v-8h-8v-8h8z M50 32c20 0 28 14 20 32l-4 8H34l-4-8c-8-18 0-32 20-32z M30 74h40l4 6v8H26v-8z',
    detail: 'M50 32v40 M34 72h32',
  },
};

export type PieceProps = { piece: string; className?: string };

export const PieceGlyph = memo(function PieceGlyph({ piece, className }: PieceProps) {
  const kind = piece.toLowerCase();
  const shape = SHAPES[kind];
  if (!shape) return null;
  const white = piece === piece.toUpperCase();
  return (
    <svg viewBox="0 0 100 100" className={className} aria-hidden="true">
      <path
        d={shape.body}
        fillRule="nonzero"
        fill={white ? 'url(#cb-lit-white)' : 'url(#cb-lit-black)'}
        className={white ? 'cb-piece-white' : 'cb-piece-black'}
      />
      {shape.detail && (
        <path
          d={shape.detail}
          fill="none"
          className={white ? 'cb-detail-white' : 'cb-detail-black'}
          strokeWidth={3.5}
          strokeLinecap="round"
        />
      )}
    </svg>
  );
});

// Light falls on the pieces from above: a lit top edge fading into the body. One set per board.
export const PieceGradients = memo(function PieceGradients() {
  return (
    <svg width="0" height="0" style={{ position: 'absolute' }} aria-hidden="true">
      <defs>
        <linearGradient id="cb-lit-white" x1="0" y1="0" x2="0.35" y2="1">
          <stop offset="0" style={{ stopColor: 'var(--cb-white-top)' }} />
          <stop offset="0.55" style={{ stopColor: 'var(--cb-white-fill)' }} />
          <stop offset="1" style={{ stopColor: 'var(--cb-white-base)' }} />
        </linearGradient>
        <linearGradient id="cb-lit-black" x1="0" y1="0" x2="0.35" y2="1">
          <stop offset="0" style={{ stopColor: 'var(--cb-black-top)' }} />
          <stop offset="0.5" style={{ stopColor: 'var(--cb-black-fill)' }} />
          <stop offset="1" style={{ stopColor: 'var(--cb-black-base)' }} />
        </linearGradient>
      </defs>
    </svg>
  );
});

export const PIECE_NAMES: Record<string, string> = {
  p: 'pawn',
  n: 'knight',
  b: 'bishop',
  r: 'rook',
  q: 'queen',
  k: 'king',
};
