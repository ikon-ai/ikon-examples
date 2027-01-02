import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent, type RefObject } from 'react';
import { stepInScale, type BandInfo } from './band';
import type { Play } from './play';
import { PLAYERS } from './players';

interface Props {
  band: BandInfo;
  playRef: RefObject<Play | null>;
  isHumming: boolean;
  barsShown: number;
  tell: (what: string) => void;
}

interface Drag {
  index: number;
  fromY: number;
  pitch: number;
}

interface Placed {
  index: number;
  start: number;
  long: number;
  pitch: number;
}

const DEEP = 100;

/** Notes as one line that bends from each to the next, and breaks where there is a rest. */
function drawLine(notes: Placed[], x: (step: number) => number, y: (pitch: number) => number): string {
  let line = '';
  notes.forEach((n, i) => {
    const [x0, x1, height] = [x(n.start), Math.min(1000, x(n.start + n.long) - 3), y(n.pitch)];
    const [before, after] = [notes[i - 1], notes[i + 1]];
    if (before && before.start + before.long >= n.start) {
      const [bend, top] = [Math.min(11, x0 - x(before.start), x1 - x0), y(before.pitch)];
      line += `C${x0 + 2} ${top} ${x0 - 2} ${height} ${x0 + bend} ${height}`;
    } else line += `M${x0 + 3} ${height}`;
    const isJoined = after !== undefined && n.start + n.long >= after.start;
    line += `L${Math.max(x0 + 4, isJoined ? x(after.start) - Math.min(11, x(after.start) - x0) : x1)} ${height}`;
  });
  return line;
}

/** The tune as a line on the page. Each of its notes can be moved up and down, with a finger or with the arrow keys. */
export function TuneLine({ band, playRef, isHumming, barsShown, tell }: Props) {
  const boxRef = useRef<HTMLDivElement>(null);
  const nowRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const [page, setPage] = useState(0);
  // A friend may change the tune while a finger holds a note. The number of that note then means another one, so a drag
  // and a choice count only for the notes they were made on
  const notesNow = JSON.stringify(band.notes);
  const [held, setHeld] = useState<(Drag & { notes: string }) | null>(null);
  const [picked, setPicked] = useState({ index: -1, count: 0 });
  const drag = held?.notes === notesNow ? held : null;
  const chosen = picked.count === band.notes.length ? picked.index : -1;
  const setDrag = (next: Drag | null) => setHeld(next && { ...next, notes: notesNow });
  const setChosen = (index: number) => setPicked({ index, count: band.notes.length });
  const isHeldRef = useRef(false);
  const barSteps = band.meter * 4;
  const shown = Math.min(barsShown, band.bars);
  const pages = Math.ceil(band.bars / shown);
  const at = page % pages;
  const [from, to] = [at * shown * barSteps, (at + 1) * shown * barSteps];

  const [low, high] = useMemo(() => {
    const pitches = [...band.notes, ...band.parts.flatMap((p) => p.notes)].map((n) => n[2]);
    const middle = (Math.min(...pitches) + Math.max(...pitches)) / 2;
    const reach = Math.max(9, Math.max(...pitches) - Math.min(...pitches) + 5) / 2;
    return [middle - reach, middle + reach];
  }, [band.notes, band.parts]);

  useEffect(() => {
    isHeldRef.current = drag !== null || chosen >= 0;
  }, [drag, chosen]);

  useEffect(() => {
    let frame = 0;
    const move = () => {
      frame = requestAnimationFrame(move);
      const play = playRef.current;
      if (!play) return;
      if (isHumming) {
        if (canvasRef.current) drawHum(canvasRef.current, play);
        return;
      }
      const step = Math.max(0, play.step);
      const nowPage = Math.floor(step / barSteps / shown) % pages;
      if (!isHeldRef.current) setPage(nowPage);
      const mark = nowRef.current;
      if (!mark) return;
      const share = (step - from) / (to - from);
      mark.style.opacity = share >= 0 && share <= 1 && !band.isWaiting ? '1' : '0';
      mark.style.left = `${share * 100}%`;
      boxRef.current?.style.setProperty('--at', String(share));
    };
    frame = requestAnimationFrame(move);
    return () => cancelAnimationFrame(frame);
  }, [playRef, isHumming, barSteps, shown, pages, from, to, band.isWaiting]);

  const y = (pitch: number) => (1 - (pitch - low) / (high - low)) * DEEP;
  const x = (step: number) => ((step - from) / (to - from)) * 1000;
  // A note that leads into the tune is played at the end of the last bar
  const place = (notes: BandInfo['notes']): Placed[] =>
    notes
      .map(([start, long, pitch], index) => ({ index, start: start < 0 ? start + band.bars * barSteps : start, long, pitch }))
      .filter((n) => n.start >= from && n.start < to)
      .sort((a, b) => a.start - b.start);
  const placed = place(band.notes).map((n) => (drag?.index === n.index ? { ...n, pitch: drag.pitch } : n));
  const line = drawLine(placed, x, y);

  const move = (index: number, pitch: number) => {
    if (pitch !== band.notes[index][2]) tell(`move:${index},${pitch}`);
  };

  const onDown = (e: PointerEvent<HTMLButtonElement>, index: number) => {
    e.currentTarget.setPointerCapture(e.pointerId);
    setChosen(index);
    setDrag({ index, fromY: e.clientY, pitch: band.notes[index][2] });
    playRef.current?.live.wake();
    playRef.current?.tryNote(band.notes[index][2]);
  };

  const onMove = (e: PointerEvent<HTMLButtonElement>) => {
    if (!drag || !boxRef.current) return;
    const perSemitone = boxRef.current.clientHeight / (high - low);
    const semitones = (drag.fromY - e.clientY) / perSemitone;
    const pitch = stepInScale(band.notes[drag.index][2], Math.round((semitones * 7) / 12), band.tonic, band.isMinor);
    if (pitch === drag.pitch) return;
    setDrag({ ...drag, pitch });
    playRef.current?.tryNote(pitch);
  };

  const onUp = () => {
    if (drag) move(drag.index, drag.pitch);
    setDrag(null);
  };

  const onKey = (e: KeyboardEvent, index: number) => {
    const steps = e.key === 'ArrowUp' ? 1 : e.key === 'ArrowDown' ? -1 : 0;
    if (steps) {
      e.preventDefault();
      const pitch = stepInScale(band.notes[index][2], steps, band.tonic, band.isMinor);
      playRef.current?.tryNote(pitch);
      move(index, pitch);
    } else if (e.key === 'Delete' || e.key === 'Backspace') {
      e.preventDefault();
      setChosen(-1);
      tell(`drop:${index}`);
    } else if (e.key === 'Escape') setChosen(-1);
  };

  const barsNow = band.chords.map((chord, bar) => ({ bar, chord })).slice(at * shown, (at + 1) * shown);
  const chosenNote = placed.find((n) => n.index === chosen);

  return (
    <div className={`hum-tune ${isHumming ? 'is-humming' : ''}`} ref={boxRef}>
      <canvas ref={canvasRef} className="hum-voice" aria-hidden="true" />
      <div className="hum-notes" key={at}>
        <svg viewBox={`0 0 1000 ${DEEP}`} preserveAspectRatio="none" aria-hidden="true">
          {band.parts.map((part) => (
            <path key={part.player} d={drawLine(place(part.notes), x, y)} className="hum-line-second" style={{ stroke: PLAYERS[part.player].color }} />
          ))}
          <path d={line} className="hum-line-glow" />
          <path d={line} className="hum-line" />
        </svg>
        <div className="hum-now" ref={nowRef} aria-hidden="true" />
        {placed.map((n) => (
          <button
            key={n.index}
            type="button"
            className={`hum-note ${n.index === chosen ? 'is-chosen' : ''}`}
            style={{ left: `${x(n.start) / 10}%`, width: `${Math.max(1, ((Math.min(to, n.start + n.long) - n.start) / (to - from)) * 100)}%`, top: `${y(n.pitch)}%` }}
            aria-label={`Note ${n.index + 1} of the tune. Up and down move it, Delete takes it away`}
            onPointerDown={(e) => onDown(e, n.index)}
            onPointerMove={onMove}
            onPointerUp={onUp}
            onPointerCancel={() => setDrag(null)}
            onKeyDown={(e) => onKey(e, n.index)}
            onBlur={() => setChosen(-1)}
          />
        ))}
        {chosenNote && !drag && band.notes.length > 1 && (
          <button type="button" className="hum-drop" aria-label="Take this note away" style={{ left: `${Math.min(95, Math.max(3, x(chosenNote.start) / 10))}%`, top: `${y(chosenNote.pitch)}%` }} onPointerDown={(e) => e.preventDefault()} onClick={() => {
            setChosen(-1);
            tell(`drop:${chosenNote.index}`);
          }}>
            <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" /></svg>
          </button>
        )}
      </div>
      <ol className="hum-chords" aria-label="Chords">
        {barsNow.map(({ bar, chord }) => (
          <li key={bar}>{chord}</li>
        ))}
      </ol>
    </div>
  );
}

const SECONDS = 7;

/** The voice as it is heard, from left to right. */
function drawHum(canvas: HTMLCanvasElement, play: Play) {
  const [width, height] = [canvas.clientWidth, canvas.clientHeight];
  const ratio = Math.min(2, window.devicePixelRatio);
  if (canvas.width !== Math.round(width * ratio)) [canvas.width, canvas.height] = [Math.round(width * ratio), Math.round(height * ratio)];
  const c = canvas.getContext('2d')!;
  c.setTransform(ratio, 0, 0, ratio, 0, 0);
  c.clearRect(0, 0, width, height);
  const { frames } = play;
  const first = Math.max(0, frames.length - SECONDS * 100);
  // A voice does not jump for a single moment: what does is a noise between two notes
  const line = frames.map((_, i) => {
    const near = frames.slice(Math.max(0, i - 5), i + 6).filter((n) => n.pitch > 0 && n.clear > 0.8 && n.loud > -50).map((n) => n.pitch).sort((a, b) => a - b);
    return near.length > 6 ? near[near.length >> 1] : 0;
  });
  const sung = line.filter((p) => p > 0);
  const [bottom, top] = sung.length ? [Math.min(...sung), Math.max(...sung)] : [60, 60];
  const middle = (bottom + top) / 2;
  const reach = Math.max(6, (top - bottom) / 2 + 2);
  c.lineWidth = 7;
  c.lineCap = 'round';
  c.lineJoin = 'round';
  c.strokeStyle = '#FFF6E4';
  c.shadowColor = '#FFB321';
  c.shadowBlur = 16;
  c.beginPath();
  let isDown = false;
  for (let i = first; i < line.length; i++) {
    const pitch = line[i];
    if (pitch <= 0) {
      isDown = false;
      continue;
    }
    const x = 6 + ((i - first) / (SECONDS * 100)) * (width - 12);
    const y = height / 2 - ((pitch - middle) / reach) * (height / 2 - 10);
    if (isDown) c.lineTo(x, y);
    else c.moveTo(x, y);
    isDown = true;
  }
  c.stroke();
}
