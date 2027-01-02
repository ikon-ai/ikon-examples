import './limelight.css';

import { memo, useEffect, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { Mood } from './picture';
import { Sounds } from './sounds';
import { Wall } from './wall';

/** How long a word stays in place of the face. */
const WORD_SECONDS = 3.2;

interface Live {
  mood: Mood;
  word: string;
  wordAt: number;
  burstAt: number;
  ends: number;
  seconds: number;
  tick: number;
  sounds: Sounds | null;
  speech: () => number | null;
}

const text = (v: unknown) => (typeof v === 'string' ? v : '');

const WallView = memo(function WallView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const beatRef = useRef<number | null>(null);
  const liveRef = useRef<Live>({ mood: 'idle', word: '', wordAt: -99, burstAt: -99, ends: 0, seconds: 0, tick: 0, sounds: null, speech: () => null });

  const props = node?.props ?? {};
  const mood = text(props.mood) as Mood;
  const word = text(props.word);
  const sound = text(props.sound);
  const beat = Number(props.beat ?? 0);
  const left = Number(props.left ?? -1);
  const seconds = Number(props.seconds ?? 0);

  useEffect(() => {
    const live = liveRef.current;
    const wall = new Wall(canvasRef.current!);
    const sounds = new Sounds();
    live.sounds = sounds;
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const t = now / 1000;
      const dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      const isTimed = live.ends > 0;
      const remains = Math.max(0, live.ends - t);
      if (isTimed && remains > 0 && remains < 5.05 && Math.ceil(remains) !== live.tick) {
        live.tick = Math.ceil(remains);
        sounds.play('tick');
      }
      const age = t - live.wordAt;
      wall.draw(t, dt, {
        mood: live.mood,
        open: live.speech(),
        word: live.word !== '' && age < WORD_SECONDS ? { text: live.word, age } : null,
        left: isTimed ? remains / live.seconds : null,
        burst: t - live.burstAt,
      });
    };
    frame = requestAnimationFrame(tick);
    const wake = () => sounds.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      sounds.close();
      wall.close();
    };
  }, []);

  useEffect(() => {
    liveRef.current.speech = () => {
      const heard = context.client?.viseme?.getCurrentVisemeValues({ slot: 'speech' });
      return heard ? Math.min(1, heard.mouthOpenY * 1.5) : null;
    };
  }, [context]);

  useEffect(() => {
    liveRef.current.mood = mood;
  }, [mood]);

  useEffect(() => {
    const live = liveRef.current;
    live.ends = left < 0 ? 0 : performance.now() / 1000 + left;
    live.seconds = seconds;
  }, [left, seconds]);

  useEffect(() => {
    const before = beatRef.current;
    beatRef.current = beat;
    // A screen that comes in late doesn't play what has been
    if (before === null || before === beat) return;
    const live = liveRef.current;
    const now = performance.now() / 1000;
    live.word = word;
    live.wordAt = now;
    if (sound === 'reveal' || sound === 'win' || sound === 'join') live.burstAt = now;
    live.sounds?.play(sound);
  }, [beat, word, sound]);

  return <canvas ref={canvasRef} className={`bulb-wall ${className ?? ''}`} role="img" aria-label="Watt, the host: a face made of light bulbs" />;
});

export function createWallResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'bulb-wall' ? WallView : undefined);
}
