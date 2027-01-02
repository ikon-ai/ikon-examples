import './pointer.css';

import { memo } from 'react';
import type { IkonUiComponentResolver, UiComponentRendererProps } from '@ikonai/sdk-react-ui';

/** The gloved hand. Its fingertip is at (22, 6) of a 100 by 120 picture. A friend's hand has another glove. */
export function Glove({ isFriend = false }: { isFriend?: boolean }) {
  return (
    <svg viewBox="0 0 100 120" className={`pointer-glove ${isFriend ? 'is-friend' : ''}`} aria-hidden>
      <g transform="rotate(-24 50 60)">
        <g className="pointer-glove-edge">
          <path d={GLOVE} />
          <path d={CUFF} />
        </g>
        <path className="pointer-glove-skin" d={GLOVE} />
        <path className="pointer-glove-light" d="M39.500 14v34" />
        <path className="pointer-glove-seam" d="M50 60v-8M63 62v-9M75.500 65v-8" />
        <path className="pointer-glove-seam" d="M36 72c5 1 8 5 8 10" />
        <path className="pointer-cuff" d={CUFF} />
        <path className="pointer-stripe" d="M42 97.500v14M52 98.500v14M62 98.500v14M72 97.500v14" />
      </g>
    </svg>
  );
}

// The finger, three folded fingers, the edge of the hand, and the thumb
export const GLOVE = 'M34 14a8 8 0 0 1 16 0v31c1-5 13-5 13.500 1.500 2-4.500 12-4 12.500 3 3-3 9.500-1.500 9.500 5v20c0 11-6 17-9 22H40c-3-6-9-10-14-18-3-5-7-9-9.500-13-3-5 3-10 8-6.500L34 65z';
export const CUFF = 'M37 94h42a4 4 0 0 1 4 4v12a4 4 0 0 1-4 4H37a4 4 0 0 1-4-4V98a4 4 0 0 1 4-4z';

const Hand = memo(function Hand({ className }: UiComponentRendererProps) {
  return (
    <span className={`pointer-sign ${className ?? ''}`}>
      <Glove />
    </span>
  );
});

export function createHandResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'pointer-hand' ? Hand : undefined);
}
