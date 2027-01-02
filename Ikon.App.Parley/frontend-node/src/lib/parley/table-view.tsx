import './parley.css';

import { memo, useEffect, useId, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { seat } from './layout';

interface Guest {
  id: string;
  name: string;
  language: string;
  lang: string;
  plate: string;
  words: string;
  isTalking: boolean;
  isYou: boolean;
  label: string;
}

interface Line {
  number: number;
  name: string;
  text: string;
  note: string;
  original: string;
  lang: string;
}

const NOBODY: Guest = { id: '', name: '', language: '', lang: '', plate: '', words: '', isTalking: false, isYou: false, label: '' };

/** In the plate's own units, where it is 100 wide. */
const RIM = 44.2;
const LETTER = 5.6;

/** The words that fit once around the rim: the newest while somebody talks, the first ones after that. */
function around(words: string, isTalking: boolean): string {
  const room = (2 * Math.PI * RIM * 0.92) / LETTER;
  const wide = (c: string) => (/[\u1100-\uffdc]/.test(c) ? 1 : 0.52);
  const letters = Array.from(words);
  if (letters.reduce((sum, c) => sum + wide(c), 0) <= room) return words;
  if (isTalking) letters.reverse();
  let used = 1;
  let kept = letters.slice(0, letters.findIndex((c) => (used += wide(c)) > room));
  const gap = kept.lastIndexOf(' ');
  if (gap > kept.length * 0.6) kept = kept.slice(0, gap);
  return isTalking ? `…${kept.reverse().join('')}` : `${kept.join('')}…`;
}

const Plate = memo(function Plate({ guest, x, y, size }: { guest: Guest; x: number; y: number; size: number }) {
  const rimId = useId();
  return (
    <figure className="parley-plate" data-talking={guest.isTalking} style={{ width: size, transform: `translate(${x - size / 2}px, ${y - size / 2}px)` }}>
      <div className="parley-dish">
        <img src={`/table/${guest.plate}.webp`} alt="" draggable={false} />
        <svg viewBox="0 0 100 100" aria-hidden="true">
          <path id={rimId} d={`M50 ${50 + RIM}A${RIM} ${RIM} 0 1 1 50.01 ${50 + RIM}`} fill="none" />
          <text lang={guest.lang} fontSize={LETTER} textAnchor="middle" dominantBaseline="central">
            <textPath href={`#${rimId}`} startOffset="50%">
              {around(guest.words, guest.isTalking)}
            </textPath>
          </text>
        </svg>
      </div>
      <figcaption>
        <b>{guest.name}</b>
        <span lang={guest.lang}>{guest.language}</span>
        {guest.label !== '' && size > 150 && <span>{guest.label}</span>}
      </figcaption>
    </figure>
  );
});

function Said({ line, isLast, language }: { line: Line; isLast: boolean; language: string }) {
  const [isOriginal, setIsOriginal] = useState(false);
  return (
    <li className="parley-line" data-last={isLast}>
      <span className="parley-who">{line.name}</span>
      {line.original === '' ? (
        <p dir="auto">{line.text}</p>
      ) : (
        <button type="button" aria-pressed={isOriginal} onClick={() => setIsOriginal(!isOriginal)}>
          <p dir="auto" lang={isOriginal ? line.lang : language}>
            {isOriginal ? line.original : line.text}
          </p>
        </button>
      )}
      {line.note !== '' && <small dir="auto">{line.note}</small>}
    </li>
  );
}

const TableView = memo(function TableView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const boxRef = useRef<HTMLDivElement>(null);
  const wordsRef = useRef<HTMLOListElement>(null);
  const [box, setBox] = useState({ width: 0, height: 0 });

  const free = String(node?.props.free ?? '');
  const seats = (node?.props.seats ?? []) as Guest[];
  const lines = (node?.props.lines ?? []) as Line[];
  const language = String(node?.props.language ?? 'en');
  const last = lines.at(-1)?.number;

  useEffect(() => {
    const element = boxRef.current!;
    const watch = new ResizeObserver(() => setBox({ width: element.clientWidth, height: element.clientHeight }));
    watch.observe(element);
    return () => watch.disconnect();
  }, []);

  useEffect(() => {
    wordsRef.current?.scrollTo({ top: wordsRef.current.scrollHeight, behavior: 'smooth' });
  }, [last, box]);

  const { places, middle } = seat(seats.length + (free === '' ? 0 : 1), box.width, box.height);
  return (
    <div ref={boxRef} className={`parley-table ${className ?? ''}`}>
      {box.width > 0 && seats.map((guest, i) => <Plate key={guest.id} guest={guest} {...places[i]} />)}
      {box.width > 0 && free !== '' && <Plate key="free" guest={{ ...NOBODY, plate: free }} {...places[seats.length]} />}
      {box.width > 0 && (
        <ol ref={wordsRef} className="parley-words" style={middle} aria-live="polite">
          {lines.map((line) => (
            <Said key={line.number} line={line} isLast={line.number === last} language={language} />
          ))}
        </ol>
      )}
    </div>
  );
});

export function createTableResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'parley-table' ? TableView : undefined);
}
