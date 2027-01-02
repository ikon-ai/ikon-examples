import { type ReactNode, useLayoutEffect, useRef, useState } from 'react';
import { Glove } from './hand';
import type { Rect } from './practice';

/** A ring as if drawn by hand: a little more than one turn, and not quite even. */
export function ringPath(r: Rect): string {
  const pad = Math.min(14, 5 + Math.min(r.w, r.h) * 0.12);
  const [cx, cy] = [r.x + r.w / 2, r.y + r.h / 2];
  const [a, b] = [r.w / 2 + pad, r.h / 2 + pad];
  // Long things get a flatter curve, so that the ring stays close to them
  const power = Math.max(a / b, b / a) > 1.6 ? 0.42 : 0.86;
  const points: string[] = [];
  const steps = 72;
  for (let i = 0; i <= steps * 1.09; i++) {
    const turn = -2.2 + (i / steps) * Math.PI * 2;
    const wobble = 1 + Math.sin(turn * 2 + 0.7) * 0.02 + (i / steps) * 0.045;
    const [c, s] = [Math.cos(turn), Math.sin(turn)];
    const x = cx + Math.sign(c) * Math.abs(c) ** power * a * (1 + ((wobble - 1) * Math.min(a, b)) / a);
    const y = cy + Math.sign(s) * Math.abs(s) ** power * b * (1 + ((wobble - 1) * Math.min(a, b)) / b);
    points.push(`${x.toFixed(1)} ${y.toFixed(1)}`);
  }
  return `M${points.join('L')}`;
}

export const HAND = { w: 84, h: 101 };

/** Which way the hand comes from, so that all of it is on the stage. */
export function handAt(target: Rect, w: number, h: number) {
  const isLeft = target.x + target.w / 2 + HAND.w > w - 6;
  const isUp = target.y + target.h / 2 + HAND.h > h + 8;
  const reach = 0.36;
  const x = target.x + target.w / 2 + Math.min(target.w * reach, 60) * (isLeft ? -1 : 1);
  const y = target.y + target.h / 2 + Math.min(target.h * reach, 24) * (isUp ? -1 : 1);
  return { x, y, isLeft, isUp };
}

interface OverlayProps {
  target: Rect | null;
  w: number;
  h: number;
  step: string;
  isRisky: boolean;
  bubble: ReactNode;
}

const GAP = 14;

/** The best free place for the words: beside the hand, on the stage, and never over what has to be pressed. */
function bubbleAt(target: Rect, w: number, h: number, wide: number, high: number) {
  const hand = handAt(target, w, h);
  const handLeft = hand.isLeft ? hand.x - HAND.w : hand.x;
  const handTop = hand.isUp ? hand.y - HAND.h : hand.y;
  const clampX = (x: number) => Math.max(8, Math.min(w - wide - 8, x));
  const clampY = (y: number) => Math.max(8, Math.min(h - high - 8, y));
  const places = [
    { x: hand.isLeft ? handLeft - wide - 2 : handLeft + HAND.w + 2, y: clampY(handTop + 34) },
    { x: clampX(handLeft + HAND.w / 2 - wide / 2), y: hand.isUp ? handTop - high - 4 : handTop + HAND.h + 4 },
    { x: clampX(target.x + target.w / 2 - wide / 2), y: target.y - high - GAP - 10 },
    { x: clampX(target.x + target.w / 2 - wide / 2), y: target.y + target.h + GAP + 10 },
  ];
  const isFree = (p: { x: number; y: number }) =>
    p.x >= 6 && p.y >= 6 && p.x + wide <= w - 6 && p.y + high <= h - 6 &&
    (p.x > target.x + target.w + 10 || p.x + wide < target.x - 10 || p.y > target.y + target.h + 10 || p.y + high < target.y - 10);
  return places.find(isFree) ?? { x: clampX(target.x), y: target.y > h / 2 ? 8 : h - high - 8 };
}

export function Overlay({ target, w, h, step, isRisky, bubble }: OverlayProps) {
  const bubbleRef = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState([200, 60]);
  const at = target ? handAt(target, w, h) : null;
  const words = target ? bubbleAt(target, w, h, size[0], size[1]) : null;

  const isShown = bubble !== null;
  useLayoutEffect(() => {
    const element = bubbleRef.current;
    if (!isShown || !element) return;
    const measure = new ResizeObserver(() => setSize([element.offsetWidth, element.offsetHeight]));
    measure.observe(element);
    return () => measure.disconnect();
  }, [isShown]);

  return (
    <>
      {target && (
        <svg key={step} className={`pointer-ring ${isRisky ? 'is-risky' : ''}`} width={w} height={h} aria-hidden>
          <path className="pointer-ring-edge" d={ringPath(target)} pathLength={1} />
          <path className="pointer-ring-line" d={ringPath(target)} pathLength={1} />
        </svg>
      )}
      {at && (
        <div className="pointer-hand" style={{ transform: `translate(${at.x}px, ${at.y}px)` }}>
          <div className="pointer-hand-turn" style={{ transform: `scale(${at.isLeft ? -1 : 1}, ${at.isUp ? -1 : 1})` }}>
            <div className="pointer-hand-press">
              <Glove />
            </div>
          </div>
        </div>
      )}
      {bubble && (
        <div ref={bubbleRef} className={`pointer-bubble ${words ? '' : 'is-middle'}`} style={words ? { maxWidth: Math.min(320, w - 16), transform: `translate(${words.x}px, ${words.y}px)` } : undefined}>
          {bubble}
        </div>
      )}
    </>
  );
}
