import './smallclaims.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { CREAM, GREEN, INK, MUSTARD } from './palette';
import { Court, type Juror } from './scene';
import { Sounds } from './sounds';

const text = (v: unknown) => (typeof v === 'string' ? v : '');

function juryOf(lines: string): Juror[] {
  return lines
    .split('\n')
    .filter((line) => line.length > 0)
    .map((line) => {
      const [name, kind, vote] = line.split('\t');
      return { name: name ?? '', isPuppet: kind === 'p', vote: vote ?? '-' };
    });
}

/** Whose felt a speaker's name is written on. */
function tagOf(speaker: string): { background: string; color: string } {
  if (speaker === 'puff' || speaker === 'claim' || speaker === 'sock') return { background: MUSTARD, color: INK };
  if (speaker === 'sly' || speaker === 'defence' || speaker === 'mitten') return { background: GREEN, color: CREAM };
  return { background: INK, color: CREAM };
}

const CourtView = memo(function CourtView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const courtRef = useRef<Court | null>(null);
  const soundsRef = useRef<Sounds | null>(null);
  const beatRef = useRef<number | null>(null);
  const typedRef = useRef<number | null>(null);
  const winnerRef = useRef<number | null>(null);
  const [easel, setEasel] = useState({ left: 0, top: 0, width: 0, height: 0 });

  const props = node?.props ?? {};
  const phase = text(props.phase);
  const sign = text(props.sign);
  const speaker = text(props.speaker);
  const label = text(props.label);
  const words = text(props.words);
  const speaking = props.speaking === true;
  const waiting = text(props.waiting);
  const claim = text(props.claim);
  const claimPuppet = props.claimPuppet === true;
  const defence = text(props.defence);
  const defencePuppet = props.defencePuppet === true;
  const juryLines = text(props.jury);
  const left = Number(props.left ?? -1);
  const seconds = Number(props.seconds ?? 0);
  const typed = Number(props.typed ?? 0);
  const stamp = text(props.stamp);
  const beat = Number(props.beat ?? 0);
  const exhibit = text(props.exhibit);
  const exhibitNumber = Number(props.exhibitNumber ?? 0);
  const sound = props.sound !== false;
  const winner = Number(props.winner ?? -1);
  const jury = useMemo(() => juryOf(juryLines), [juryLines]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    const court = new Court(canvas);
    const sounds = new Sounds();
    courtRef.current = court;
    soundsRef.current = sounds;
    court.onHit = () => sounds.gavel();
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      court.draw(now / 1000, dt);
    };
    frame = requestAnimationFrame(tick);
    const place = () => setEasel(court.easel());
    const watcher = new ResizeObserver(() => {
      // The next frame fits the picture to the page, and the photo follows it
      requestAnimationFrame(() => requestAnimationFrame(place));
    });
    watcher.observe(canvas);
    const wake = () => sounds.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    // The marker font loads a moment after the page
    void document.fonts?.load('40px "Permanent Marker"').then(() => court.refresh());
    return () => {
      cancelAnimationFrame(frame);
      watcher.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      sounds.close();
    };
  }, []);

  useEffect(() => {
    if (courtRef.current) {
      courtRef.current.heard = () => {
        const heard = context.client?.viseme?.getCurrentVisemeValues({ slot: 'court' });
        return heard ? Math.min(1, heard.mouthOpenY * 1.6) : null;
      };
    }
  }, [context]);

  useEffect(() => {
    const court = courtRef.current;
    if (!court) return;
    court.state = { phase, sign, speaker, speaking, waiting, claim, claimPuppet, defence, defencePuppet, jury, typed, winner, hasExhibit: exhibit !== '' };
  }, [phase, sign, speaker, speaking, waiting, claim, claimPuppet, defence, defencePuppet, jury, typed, winner, exhibit]);

  useEffect(() => {
    const court = courtRef.current;
    if (!court) return;
    court.ends = left < 0 ? 0 : performance.now() / 1000 + left;
    court.seconds = seconds;
  }, [left, seconds]);

  useEffect(() => {
    if (soundsRef.current) soundsRef.current.isOn = sound;
  }, [sound]);

  useEffect(() => {
    const before = beatRef.current;
    beatRef.current = beat;
    // A page that comes in late doesn't play what has been
    if (before === null || before === beat) return;
    courtRef.current?.bang(stamp, performance.now() / 1000);
  }, [beat, stamp]);

  useEffect(() => {
    const before = typedRef.current;
    typedRef.current = typed;
    if (before === null || typed <= before) return;
    courtRef.current?.typed(performance.now() / 1000);
    soundsRef.current?.keys();
  }, [typed]);

  useEffect(() => {
    const before = winnerRef.current;
    winnerRef.current = winner;
    if (before === null || winner < 0 || before === winner) return;
    courtRef.current?.won(performance.now() / 1000);
    soundsRef.current?.cheer();
  }, [winner]);

  const tag = tagOf(speaker);
  const percent = (part: number) => `${part * 100}%`;
  const summary = `${sign}. ${label ? `${label}: ${words}` : ''}`;

  return (
    <div className={`court ${className ?? ''}`}>
      <canvas ref={canvasRef} role="img" aria-label={`A courtroom made of cardboard and felt. ${summary}`} />
      {exhibit !== '' && easel.width > 0 && (
        <>
          <img className="court-exhibit" src={exhibit} alt={`Exhibit ${exhibitNumber}`} style={{ left: percent(easel.left), top: percent(easel.top), width: percent(easel.width), height: percent(easel.height) }} />
          <span className="court-exhibit-tag" style={{ left: percent(easel.left + easel.width / 2), top: percent(easel.top) }}>
            Exhibit {exhibitNumber}
          </span>
        </>
      )}
      {words !== '' && (
        <div className="court-words" key={`${speaker}:${words}`} aria-live="polite">
          {label !== '' && (
            <span className="court-words-by" style={tag}>
              {label}
            </span>
          )}
          <span className="court-words-text">{words}</span>
        </div>
      )}
    </div>
  );
});

export function createCourtResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'courtroom' ? CourtView : undefined);
}
