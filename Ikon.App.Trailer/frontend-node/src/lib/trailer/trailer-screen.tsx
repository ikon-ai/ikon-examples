import { type CSSProperties, memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { Film } from './film';
import { Sound } from './sound';
import './letters.css';
import './trailer.css';

const FADE_IN = 0.9;

// The screen a trailer plays on (TrailerNodes.cs). It keeps time by the sound. Each frame shows the shot, card or title that belongs at that moment.
const TrailerScreen = memo(function TrailerScreen({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const filmJson = node?.props['film'] as string | undefined;
  const play = node?.props['play'] as string | null | undefined;
  const film = useMemo(() => (filmJson ? (JSON.parse(filmJson) as Film) : null), [filmJson]);
  return film ? <Screen film={film} play={play ?? null} className={className} /> : null;
});

function Screen({ film, play, className }: { film: Film; play: string | null; className?: string }) {
  const rootRef = useRef<HTMLDivElement>(null);
  const soundRef = useRef<Sound | null>(null);
  const loadRef = useRef<Promise<Sound> | null>(null);
  const startRef = useRef(0);
  const barRef = useRef<HTMLDivElement>(null);
  const [state, setState] = useState<'poster' | 'loading' | 'playing' | 'paused' | 'over' | 'failed'>('poster');

  // Footage arrives while a film is on the screen, and the sound stays the same then
  const soundKey = JSON.stringify([film.music, film.voices]);
  const filmRef = useRef(film);
  useEffect(() => {
    filmRef.current = film;
  }, [film]);

  const start = useCallback(async (from: number) => {
    // The screen can close or show another film while the sound loads, and then this start is over
    const mine = ++startRef.current;
    try {
      setState('loading');
      const sound = await (loadRef.current ??= Sound.load(filmRef.current));
      if (mine !== startRef.current) return;
      soundRef.current = sound;
      const plays = await sound.play(from);
      if (mine === startRef.current) setState(plays ? 'playing' : 'poster');
    } catch (error) {
      if (mine !== startRef.current) return;
      loadRef.current = null;
      console.error('The trailer did not load', error);
      setState('failed');
    }
  }, []);

  useEffect(
    () => () => {
      startRef.current++;
      soundRef.current?.pause();
      soundRef.current = null;
      loadRef.current = null;
      setState('poster');
    },
    [soundKey],
  );

  useEffect(() => {
    if (!play) return;
    const soon = setTimeout(() => {
      // The film may have been picked from a list below the screen
      rootRef.current?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
      void start(0);
    }, 0);
    return () => clearTimeout(soon);
  }, [play, start]);

  useEffect(() => {
    if (state !== 'playing') return;
    let frame = requestAnimationFrame(function tick() {
      const sound = soundRef.current;
      if (!sound || !rootRef.current) return;
      const time = sound.time;
      show(rootRef.current, filmRef.current, time);
      if (barRef.current) barRef.current.style.transform = `scaleX(${time / filmRef.current.seconds})`;
      if (time >= filmRef.current.seconds) {
        sound.pause();
        setState('over');
        return;
      }
      frame = requestAnimationFrame(tick);
    });
    return () => {
      cancelAnimationFrame(frame);
    };
  }, [state]);

  useEffect(() => {
    if (state === 'playing') return;
    rootRef.current?.querySelectorAll('video').forEach((video) => video.pause());
  }, [state]);

  const press = () => {
    if (state === 'playing') {
      soundRef.current?.pause();
      setState('paused');
    } else if (state !== 'loading') void start(state === 'paused' ? (soundRef.current?.time ?? 0) : 0);
  };

  const fullscreen = () => void (document.fullscreenElement ? document.exitFullscreen() : rootRef.current?.requestFullscreen());
  const poster = state === 'poster' || state === 'loading' || state === 'failed';

  return (
    <div ref={rootRef} className={`trailer ${className ?? ''}`} data-letters={film.letters.toLowerCase()} data-state={state}>
      {film.shots.map((shot, i) => (
        <div key={shot.picture} className="trailer-shot" data-shot={i} style={poster && i === 0 ? { opacity: 1 } : undefined}>
          {shot.picture && <img src={shot.picture} alt="" />}
          {shot.clip && <video src={shot.clip} muted playsInline preload="auto" />}
        </div>
      ))}
      <div className="trailer-card" data-part="card" />
      <div className="trailer-title" data-part="title" style={poster ? { opacity: 1 } : undefined}>
        <strong style={{ '--size': `${Math.min(13, 92 / Math.max(6, longest(film.title)))}cqw` } as CSSProperties}>{film.title}</strong>
        <span>{film.tagline}</span>
        <em>{film.release}</em>
      </div>
      <button type="button" className="trailer-press" onClick={press} aria-label={state === 'playing' ? 'Pause' : `Play ${film.title}`}>
        {state !== 'playing' && (
          <i data-loading={state === 'loading' || undefined}>
            <svg viewBox="0 0 24 24" aria-hidden="true">
              <path d="M7 4.5v15l12.5-7.5z" />
            </svg>
          </i>
        )}
        {state === 'failed' && <b>The trailer did not load. Press to try again.</b>}
      </button>
      {'requestFullscreen' in Element.prototype && (
        <button type="button" className="trailer-full" onClick={fullscreen} aria-label="Full screen">
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path d="M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5" />
          </svg>
        </button>
      )}
      <div ref={barRef} className="trailer-bar" />
    </div>
  );
}

function longest(title: string): number {
  return Math.max(...title.split(/\s+/).map((word) => word.length), title.length / 2);
}

function show(root: HTMLElement, film: Film, time: number): void {
  const piece = film.pieces.filter((p) => p.start <= time).at(-1) ?? film.pieces[0];
  const into = (time - piece.start) / piece.seconds;

  root.querySelectorAll<HTMLElement>('[data-shot]').forEach((layer) => {
    const number = Number(layer.dataset['shot']);
    const on = piece.kind === 'shot' && piece.shot === number;
    layer.style.opacity = on ? String(piece.start === 0 ? Math.min(1, time / FADE_IN) : 1) : '0';
    const video = layer.querySelector('video');
    if (!on) {
      if (video && !video.paused) video.pause();
      // Goes back to the first frame, so the clip is ready for its turn and for the next time the film plays
      if (video && video.currentTime > 0 && !video.seeking) video.currentTime = 0;
      return;
    }
    const image = layer.querySelector('img');
    const filmed = video !== null && video.readyState >= 2;
    if (video) {
      video.style.opacity = filmed ? '1' : '0';
      if (filmed && video.paused && !video.ended) {
        // A shot whose line is longer than its footage plays a little slower, rather than stopping on its last frame
        video.playbackRate = Math.min(1, Math.max(0.5, video.duration / piece.seconds));
        void video.play().catch(() => {
          // Paused again before it started, when the film moved on
        });
      }
    }
    if (image && !filmed) {
      const side = number % 2 === 0 ? 1 : -1;
      image.style.transform = `scale(${1.06 + into * 0.07}) translate(${side * (into - 0.5) * 1.6}%, ${(0.5 - into) * 0.8}%)`;
    }
  });

  const card = root.querySelector<HTMLElement>('[data-part="card"]')!;
  const title = root.querySelector<HTMLElement>('[data-part="title"]')!;
  card.style.opacity = piece.kind === 'card' ? String(Math.min(1, into * 8, (1 - into) * 8)) : '0';
  if (card.textContent !== piece.words && piece.kind === 'card') card.textContent = piece.words;
  card.style.letterSpacing = `${0.08 + into * 0.03}em`;
  title.style.opacity = piece.kind === 'title' ? '1' : '0';
  title.style.setProperty('--into', piece.kind === 'title' ? String(into) : '0');
}

export function createTrailerResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'trailer-screen' ? TrailerScreen : undefined);
}
