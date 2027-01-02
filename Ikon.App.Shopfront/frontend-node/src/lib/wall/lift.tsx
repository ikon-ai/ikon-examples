import { useEffect, useState } from 'react';
import { type Product, type Rect } from './campaign';

/** The photo lets go of the product: the room behind it goes away, and the product moves to its place in the hero picture. */
export function Lift({ photo, product, target, slot, scale, isStill, onDone }: { photo: string; product: Product | null; target: Rect | null; slot: Rect; scale: number; isStill: boolean; onDone: () => void }) {
  const [size, setSize] = useState<{ w: number; h: number } | null>(null);
  const [step, setStep] = useState<'photo' | 'alone' | 'placed'>('photo');
  const isReady = product !== null && target !== null && size !== null;

  useEffect(() => {
    if (!isReady) return;
    const [wait, next] = { photo: [150, () => setStep('alone')], alone: [1200, () => setStep('placed')], placed: [900, onDone] }[step] as [number, () => void];
    const timer = setTimeout(next, isStill ? 0 : wait);
    return () => clearTimeout(timer);
  }, [isReady, step, isStill, onDone]);

  const fit = size ? Math.min(slot.w / size.w, slot.h / size.h) : 0;
  const frame = size ? { x: (slot.w - size.w * fit) / 2, y: (slot.h - size.h * fit) / 2, w: size.w * fit, h: size.h * fit } : null;
  let cut: React.CSSProperties = {};
  if (product && frame) {
    const { left, top, right, bottom } = product.box;
    const from = { x: frame.x + left * frame.w, y: frame.y + top * frame.h, w: (right - left) * frame.w, h: (bottom - top) * frame.h };
    cut = { left: from.x, top: from.y, width: from.w, height: from.h };
    if (step === 'placed' && target) cut.transform = `translate(${target.x * scale - from.x}px, ${target.y * scale - from.y}px) scale(${(target.w * scale) / from.w})`;
  }
  return (
    <div className="wall-lift" data-step={step} style={{ left: slot.x, top: slot.y, width: slot.w, height: slot.h }}>
      {photo && (
        <div className="wall-photo" data-busy={!isReady} style={frame ? { left: frame.x, top: frame.y, width: frame.w, height: frame.h } : undefined}>
          <img src={photo} alt="Your photo" onLoad={(event) => setSize({ w: event.currentTarget.naturalWidth, h: event.currentTarget.naturalHeight })} />
        </div>
      )}
      {product && frame && <img className="wall-cut" src={product.url} alt="" style={cut} />}
    </div>
  );
}
