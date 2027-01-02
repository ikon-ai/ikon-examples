import './chalk.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { appMessaging } from '@ikonai/sdk';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { ChalkHandMessage, createChalkHand } from '../../generated/protocol/chalk-hand';
import { ChalkHelloMessage, createChalkHello } from '../../generated/protocol/chalk-hello';
import { ChalkInkMessage, createChalkInk } from '../../generated/protocol/chalk-ink';
import { ChalkKnobMessage, createChalkKnob } from '../../generated/protocol/chalk-knob';
import { type ChalkWord, ChalkPlayMessage } from '../../generated/protocol/chalk-play';
import { ChalkStopMessage } from '../../generated/protocol/chalk-stop';
import { Board, isFree } from './board';
import type { Numbers } from './formula';
import { type Scene, figure } from './scene';
import { chime, wake } from './sounds';

const text = (v: unknown) => (typeof v === 'string' ? v : '');
const HAND_EVERY = 50;
const KNOB_EVERY = 33;
const WORDS_SHOWN = 13;

/** Which words show together: a sentence, or a piece of a long one that ends at a comma or leaves no single words over. */
function lineOf(words: ChalkWord[], at: number): [number, number] {
  let from = 0;
  while (from < words.length) {
    let end = from;
    while (end < words.length - 1 && !/[.!?。！？]["”’]?$/.test(words[end].Text)) end++;
    let to = end + 1;
    if (to - from > WORDS_SHOWN) {
      const pieces = Math.ceil((to - from) / WORDS_SHOWN);
      const even = from + Math.ceil((to - from) / pieces);
      const comma = words.findIndex((w, i) => i >= from + 3 && i < from + WORDS_SHOWN && i < to - 4 && /[,;:，、；：]$/.test(w.Text));
      to = comma < 0 ? even : comma + 1;
    }
    if (at < to) return [from, to];
    from = to;
  }
  return [Math.max(0, words.length - WORDS_SHOWN), words.length];
}

const BoardView = memo(function BoardView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const boardRef = useRef<Board | null>(null);
  const [words, setWords] = useState<ChalkWord[]>([]);
  const [word, setWord] = useState(-1);
  const [knobs, setKnobs] = useState<Numbers>({});

  const props = node?.props ?? {};
  const sceneText = text(props.scene);
  const scene = useMemo(() => (sceneText === '' ? null : (JSON.parse(sceneText) as Scene)), [sceneText]);
  const number = Number(props.number ?? 0);
  const shown = text(props.shown);
  const asked = text(props.asked);
  const goal = text(props.goal);
  const note = text(props.note);
  const cheers = Number(props.cheers ?? 0);
  const isThinking = props.isThinking === true;
  const isPreview = props.isPreview === true;
  const { client } = context;
  const numberRef = useRef(number);

  useEffect(() => {
    const canvas = canvasRef.current!;
    const messaging = client && !isPreview ? appMessaging(client) : null;
    let [handAt, knobAt] = [0, 0];
    let last: { Name: string; Value: number } | null = null;
    let known = '';
    const send = (name: string, value: number, isDone: boolean) => messaging?.send(ChalkKnobMessage, createChalkKnob({ Board: numberRef.current, Name: name, Value: value, IsDone: isDone }));
    const board = new Board(canvas, isPreview, {
      knob: (name, value, isDone) => {
        last = { Name: name, Value: value };
        const now = performance.now();
        if (!isDone && now - knobAt < KNOB_EVERY) return;
        knobAt = now;
        last = null;
        send(name, value, isDone);
      },
      hand: (x, y) => {
        const now = performance.now();
        if (now - handAt < HAND_EVERY) return;
        handAt = now;
        messaging?.send(ChalkHandMessage, createChalkHand({ X: x, Y: y }));
      },
      ink: (points, parts, isDone) => messaging?.send(ChalkInkMessage, createChalkInk({ Points: points.flat(), Parts: parts, IsDone: isDone })),
      word: setWord,
      numbers: (now) => {
        const text = JSON.stringify(now);
        if (text === known) return;
        known = text;
        setKnobs(now);
      },
      heard: (playback) => client?.viseme?.getShapeSetValues({ setName: 'Clock', playbackId: playback })?.[0] ?? null,
    });
    boardRef.current = board;
    const still = window.matchMedia('(prefers-reduced-motion: reduce)');
    board.isStill = still.matches;

    const offs = messaging
      ? [
          messaging.on(ChalkPlayMessage, (play) => {
            setWords(play.Words);
            board.say(play);
          }),
          messaging.on(ChalkStopMessage, (stop) => board.hush(stop.Run)),
          messaging.on(ChalkKnobMessage, (knob) => board.turned(knob.Board, knob.Name, knob.Value)),
          messaging.on(ChalkHandMessage, (hand) => board.handAt(hand.Hand, hand.X, hand.Y)),
          messaging.on(ChalkInkMessage, (ink) => board.inkFrom(ink.Hand, ink.Points, ink.IsDone)),
        ]
      : [];
    messaging?.send(ChalkHelloMessage, createChalkHello());

    const size = new ResizeObserver(() => board.resize());
    size.observe(canvas);
    board.resize();
    let frame = 0;
    let count = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      // The small pictures on the first page move at half the pace, and not at all for people who want less motion
      if (isPreview && (count++ % 2 === 1 || (board.isStill && count > 60))) return;
      if (last && now - knobAt > KNOB_EVERY) {
        send(last.Name, last.Value, false);
        last = null;
        knobAt = now;
      }
      board.frame(now);
    };
    frame = requestAnimationFrame(tick);

    const down = (e: PointerEvent) => {
      wake();
      canvas.setPointerCapture(e.pointerId);
      if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
      board.down(e);
    };
    const move = (e: PointerEvent) => {
      board.move(e);
      canvas.style.cursor = board.isGrip(e) ? 'grab' : 'crosshair';
    };
    const up = () => board.up();
    if (!isPreview) {
      canvas.addEventListener('pointerdown', down);
      canvas.addEventListener('pointermove', move);
      canvas.addEventListener('pointerup', up);
      canvas.addEventListener('pointercancel', up);
      window.addEventListener('pointerdown', wake, { once: true });
    }
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      offs.forEach((off) => off.close());
      canvas.removeEventListener('pointerdown', down);
      canvas.removeEventListener('pointermove', move);
      canvas.removeEventListener('pointerup', up);
      canvas.removeEventListener('pointercancel', up);
      window.removeEventListener('pointerdown', wake);
      boardRef.current = null;
    };
  }, [client, isPreview]);

  useEffect(() => {
    numberRef.current = number;
    const board = boardRef.current!;
    board.asked = asked;
    board.show(scene, number, shown === '' ? [] : shown.split(','));
  }, [scene, number, shown, asked, client]);

  useEffect(() => {
    boardRef.current!.isAsking = goal !== '';
    boardRef.current!.isThinking = isThinking;
  }, [goal, isThinking, client]);

  const cheersRef = useRef(cheers);
  useEffect(() => {
    if (cheers > cheersRef.current) {
      boardRef.current?.cheer();
      chime();
    }
    cheersRef.current = cheers;
  }, [cheers]);

  if (isPreview) return <canvas ref={canvasRef} className={`chalk-canvas ${className ?? ''}`} aria-hidden />;

  const [from, to] = word >= 0 ? lineOf(words, word) : [0, 0];
  const free = scene?.knobs.filter(isFree) ?? [];
  return (
    <div className={`chalk-board ${className ?? ''}`} role="group" aria-label={text(props.content)}>
      <canvas ref={canvasRef} className="chalk-canvas" />
      <div className="chalk-words" aria-live="polite">
        {goal !== '' ? (
          <p className="chalk-goal">{goal}</p>
        ) : word >= 0 ? (
          <p className="chalk-say">
            {words.slice(from, to).map((w, i) => (
              // eslint-disable-next-line @eslint-react/no-array-index-key -- a word's place is what it is known by
              <span key={from + i} className={from + i <= word ? 'is-said' : ''}>{`${w.Text} `}</span>
            ))}
          </p>
        ) : note !== '' ? (
          <p className="chalk-note">{note}</p>
        ) : null}
      </div>
      <div className="chalk-knobs">
        {free.map((knob) => knob.max - knob.min === knob.step ? (
          <button
            key={knob.name}
            type="button"
            role="switch"
            aria-checked={(knobs[knob.name] ?? knob.value) === knob.max}
            className="chalk-switch"
            onClick={() => boardRef.current?.turn(knob.name, (knobs[knob.name] ?? knob.value) === knob.max ? knob.min : knob.max, true)}
          >
            <span>{knob.label}</span>
            <i />
          </button>
        ) : (
          <label key={knob.name} className="chalk-knob">
            <span>{knob.label}</span>
            <input
              type="range"
              min={knob.min}
              max={knob.max}
              step={knob.step}
              value={knobs[knob.name] ?? knob.value}
              onChange={(e) => boardRef.current?.turn(knob.name, Number(e.target.value), false)}
              onPointerUp={() => boardRef.current?.letGo(knob.name)}
              onKeyUp={() => boardRef.current?.letGo(knob.name)}
            />
            <output>{`${figure(knobs[knob.name] ?? knob.value)}${knob.unit === '' || knob.unit === '°' ? knob.unit : ` ${knob.unit}`}`}</output>
          </label>
        ))}
      </div>
    </div>
  );
});

export function createBoardResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'chalk-board' ? BoardView : undefined);
}
