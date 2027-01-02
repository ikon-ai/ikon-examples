import './dryrun.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Scene } from './scene';

const text = (v: unknown) => (typeof v === 'string' ? v : '');
const num = (v: unknown, fallback = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : fallback);

function clock(ms: number): string {
  const s = Math.max(0, Math.floor(ms / 1000));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}

/** The time of the rehearsal, counted on from what the server last said while its clock runs. */
function useClock(clockMs: number, isRunning: boolean): number {
  const [passed, setPassed] = useState({ since: clockMs, ms: 0 });
  useEffect(() => {
    if (!isRunning) return;
    const began = performance.now();
    const timer = window.setInterval(() => setPassed({ since: clockMs, ms: performance.now() - began }), 500);
    return () => window.clearInterval(timer);
  }, [clockMs, isRunning]);
  // What was counted on from an earlier time of the server's is not added to a later one
  return clockMs + (isRunning && passed.since === clockMs ? passed.ms : 0);
}

/** The table from above. Everything it shows comes from the server as properties: it decides nothing. */
const TableView = memo(function TableView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const sceneRef = useRef<Scene | null>(null);

  const props = node?.props ?? {};
  const stage = text(props.stage);
  const number = num(props.number);
  const themText = text(props.them);
  const speaker = text(props.speaker);
  const listening = props.listening === true;
  const thinking = props.thinking === true;
  const theirLine = text(props.theirLine);
  const yourLine = text(props.yourLine);
  const lastIsYours = props.lastIsYours === true;
  const theirs = text(props.theirs);
  const yours = text(props.yours);
  const theirPlace = num(props.theirPlace);
  const yourPlace = num(props.yourPlace, -1);
  const opening = text(props.opening);
  const wish = text(props.wish);
  const cardsText = text(props.cards);
  const outcome = text(props.outcome);
  const share = num(props.share, 50);
  const pace = num(props.pace);
  const questions = num(props.questions);
  const clockMs = num(props.clockMs);
  const clockAt = num(props.clockAt);
  const capMs = num(props.capMs, 360000);
  const heard = props.heard === true;
  const you = text(props.you);
  const goal = text(props.goal);
  const content = text(props.content);

  const them = useMemo(() => {
    const [name, role, company] = themText.split('|');
    return { name: name ?? '', role: role ?? '', company: company ?? '' };
  }, [themText]);
  const cards = useMemo(() => cardsText.split('\n'), [cardsText]);
  const time = useClock(clockMs, clockAt > 0);

  useEffect(() => {
    const scene = new Scene(canvasRef.current!);
    sceneRef.current = scene;
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      scene.draw(now / 1000, dt);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, []);

  useEffect(() => {
    if (sceneRef.current) {
      sceneRef.current.heard = () => {
        if (!heard) return null;
        const level = context.client?.viseme?.getCurrentVisemeValues({ slot: 'table' });
        return level ? Math.min(1, level.mouthOpenY * 1.6) : null;
      };
    }
  }, [context, heard]);

  const isSample = stage === 'sample';
  const captionIsYours = speaker === 'you' || (speaker === '' && lastIsYours);
  const caption = captionIsYours ? yourLine : theirLine;
  const hasCaption = caption.length > 0;

  useEffect(() => {
    if (sceneRef.current) {
      // Beside the transcript a live rehearsal shows no caption (dryrun.css), so the table keeps the whole height
      const captioned = hasCaption && (isSample || window.innerWidth < 1024);
      sceneRef.current.state = { stage, number, name: them.name, role: `${them.role}, ${them.company}`, speaker, listening, thinking, theirs, yours, theirPlace, yourPlace, opening, wish, cards, outcome, goal, you: you.split(',')[0] ?? 'You', captioned };
    }
  }, [stage, number, them, speaker, listening, thinking, theirs, yours, theirPlace, yourPlace, opening, wish, cards, outcome, goal, you, hasCaption, isSample]);

  const first = them.name.split(' ')[0] ?? '';
  const left = Math.max(0, capMs - time);

  return (
    <div className="dryrun" data-stage={stage}>
      <canvas ref={canvasRef} role="img" aria-label={content} />
      <div className="dryrun-top">
        <div className="dryrun-tag">
          <span className="dryrun-dot" data-on={stage === 'live'} />
          {isSample ? 'Recorded sample' : stage === 'live' ? 'Live' : ''}
        </div>
        <div className="dryrun-meters">
          <span className="dryrun-share">
            {you.split(',')[0]} <b>{share}%</b>
            <span className="dryrun-bar">
              <i style={{ width: `${share}%` }} />
            </span>
          </span>
          {pace > 0 && (
            <span className="dryrun-wide-only">
              <b>{pace}</b> words/min
            </span>
          )}
          <span className="dryrun-wide-only">
            <b>{questions}</b> {questions === 1 ? 'question' : 'questions'}
          </span>
          <span>
            <b>{clock(isSample ? time : left)}</b>
            {isSample ? '' : ' left'}
          </span>
        </div>
      </div>
      {hasCaption && (
        <div className="dryrun-caption" aria-hidden="true" style={{ opacity: speaker === '' && !isSample ? 0.75 : 1 }}>
          <small style={{ color: captionIsYours ? '#FF9A7A' : '#7FD0DA' }}>{captionIsYours ? you : first}</small>
          <span>{caption}</span>
        </div>
      )}
    </div>
  );
});

export function createTableResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'dryrun-table' ? TableView : undefined);
}
