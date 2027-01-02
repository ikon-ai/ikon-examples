import { useEffect, useState } from 'react';
import { DRUM_PADS } from './players';

const KEYS = ['a', 's', 'd', 'f', 'j', 'k', 'l', ';'];

interface Props {
  player: number;
  isKeyboardFree: boolean;
  onPress: (pad: number, loud: number) => void;
}

/** Eight pads that always fit the chord. A computer plays them with the keys under the fingers. */
export function Pads({ player, isKeyboardFree, onPress }: Props) {
  const [lit, setLit] = useState(-1);
  const [hasKeys] = useState(() => matchMedia('(pointer: fine)').matches);

  useEffect(() => {
    if (!isKeyboardFree) return;
    const onDown = (e: KeyboardEvent) => {
      const pad = KEYS.indexOf(e.key.toLowerCase());
      const isTyping = e.target instanceof HTMLElement && e.target.closest('input, textarea, [contenteditable="true"]');
      if (pad < 0 || e.repeat || isTyping || e.metaKey || e.ctrlKey || e.altKey) return;
      e.preventDefault();
      setLit(pad);
      onPress(pad, 0.85);
    };
    const onUp = () => setLit(-1);
    window.addEventListener('keydown', onDown);
    window.addEventListener('keyup', onUp);
    return () => {
      window.removeEventListener('keydown', onDown);
      window.removeEventListener('keyup', onUp);
    };
  }, [isKeyboardFree, onPress]);

  return (
    <div className="hum-pads" role="group" aria-label="Pads" data-player={player}>
      {KEYS.map((key, pad) => (
        <button
          key={key}
          type="button"
          className={lit === pad ? 'is-lit' : ''}
          aria-label={player === 0 ? DRUM_PADS[pad] : `Pad ${pad + 1}`}
          onPointerDown={(e) => {
            // A finger near the top of a pad plays softer
            const box = e.currentTarget.getBoundingClientRect();
            onPress(pad, 0.6 + 0.4 * Math.min(1, Math.max(0, (e.clientY - box.top) / box.height)));
          }}
          onKeyDown={(e) => {
            if ((e.key === 'Enter' || e.key === ' ') && !e.repeat) {
              e.preventDefault();
              e.stopPropagation();
              onPress(pad, 0.85);
            }
          }}
        >
          {player === 0 && <span>{DRUM_PADS[pad]}</span>}
          {hasKeys && <kbd>{key.toUpperCase()}</kbd>}
        </button>
      ))}
    </div>
  );
}
