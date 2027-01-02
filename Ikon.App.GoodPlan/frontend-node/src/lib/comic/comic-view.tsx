import './comic.css';

import { type CSSProperties, memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { play, prepare } from './sounds';
import { AFTER_WORDS, BEFORE_WORDS, type Line, lineAt, type Panel, PLAN, secondsOf, soundAt, type Story, VERDICT, WHOLE } from './story';

/** Seconds from the end of the narrator's words until the whole page is shown, so that people can read the stamp. */
const BEFORE_WHOLE = 0.5;

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** Follows the show when it has a step, and otherwise shows a finished comic that can be played again. */
const ComicView = memo(function ComicView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const json = text(node?.props['story']);
  const story = useMemo(() => (json ? (JSON.parse(json) as Story) : null), [json]);
  const step = Number(node?.props['step'] ?? WHOLE);
  const beat = Number(node?.props['beat'] ?? 0);
  const hasSound = node?.props['sound'] === true;
  const scene = text(node?.props['scene']);
  if (!story) return null;
  return step === WHOLE ? <Finished story={story} hasSound={hasSound} className={className} /> : <Told key={story.id} story={story} step={step} beat={beat} hasSound={hasSound} scene={scene} className={className} />;
});

function Told({ story, step, beat, hasSound, scene, className }: { story: Story; step: number; beat: number; hasSound: boolean; scene: string; className?: string }) {
  const storyRef = useRef(story);
  const soundRef = useRef(hasSound);
  const playedRef = useRef<number | null>(null);
  const stopRef = useRef<(() => void) | null>(null);
  const [isWhole, setIsWhole] = useState(false);

  useEffect(() => {
    storyRef.current = story;
    soundRef.current = hasSound;
    if (!hasSound) stopRef.current?.();
  }, [story, hasSound]);

  useEffect(() => {
    if (!hasSound) return;
    for (const line of [story.plan, story.reason, ...story.panels.map((p) => p.caption)]) if (line.voice) void prepare(line.voice);
  }, [story, hasSound]);

  useEffect(() => {
    const isNew = playedRef.current !== beat;
    const isLate = playedRef.current === null && step !== PLAN;
    playedRef.current = beat;
    // A page that comes in the middle waits for the next step to be heard
    if (!isNew || isLate || !soundRef.current) return;
    const now = storyRef.current;
    stopRef.current?.();
    stopRef.current = play(soundAt(now, step), lineAt(now, step).voice, BEFORE_WORDS);
  }, [beat, step]);

  useEffect(() => {
    if (step !== VERDICT) return;
    const later = setTimeout(() => setIsWhole(true), (BEFORE_WORDS + secondsOf(storyRef.current.reason) + BEFORE_WHOLE) * 1000);
    return () => clearTimeout(later);
  }, [step]);

  useEffect(() => () => stopRef.current?.(), []);

  return <Page story={story} step={step} isWhole={isWhole && step === VERDICT} scene={scene} className={className} />;
}

function Finished({ story, hasSound, className }: { story: Story; hasSound: boolean; className?: string }) {
  const [step, setStep] = useState(WHOLE);

  // A change of the comic or of the sound is for the next step
  const nowRef = useRef({ story, hasSound });
  useEffect(() => {
    nowRef.current = { story, hasSound };
  }, [story, hasSound]);

  useEffect(() => {
    if (step === WHOLE) return;
    const now = nowRef.current;
    const line = lineAt(now.story, step);
    const stop = now.hasSound ? play(soundAt(now.story, step), line.voice, BEFORE_WORDS) : null;
    const next = setTimeout(() => setStep(step === VERDICT ? WHOLE : step + 1), (BEFORE_WORDS + secondsOf(line) + (step === VERDICT ? 1.4 : AFTER_WORDS)) * 1000);
    return () => {
      clearTimeout(next);
      stop?.();
    };
  }, [step]);

  const press = useCallback(() => {
    for (const panel of story.panels) if (panel.caption.voice) void prepare(panel.caption.voice);
    setStep((now) => (now === WHOLE ? 1 : WHOLE));
  }, [story]);

  return (
    <div className={`comic-finished ${className ?? ''}`}>
      <Page story={story} step={step} isWhole={step === WHOLE} />
      <button type="button" className="comic-press" onClick={press} aria-label={step === WHOLE ? `Play ${story.title}` : 'Stop'}>
        {step === WHOLE && (
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path d="M8 5v14l11-7z" />
          </svg>
        )}
      </button>
    </div>
  );
}

function Page({ story, step, isWhole, scene = '', className }: { story: Story; step: number; isWhole: boolean; scene?: string; className?: string }) {
  const at = Math.max(0, step - 1);
  const camera = isWhole || step === WHOLE ? 'whole' : step === PLAN ? 'plan' : String(at);
  return (
    <div className={`comic ${className ?? ''}`} data-camera={camera}>
      <div className="comic-page">
        {[0, 1, 2].map((i) => (
          <PanelView key={i} panel={story.panels[i]} hero={story.hero} number={i} isOpen={step === WHOLE || step > i} isNow={step === i + 1} />
        ))}
        <Verdict story={story} isOpen={step === WHOLE || step === VERDICT} />
      </div>
      {step === PLAN && <Cover story={story} scene={scene} />}
    </div>
  );
}

/** The hero says the plan in front of the trouble. */
function Cover({ story, scene }: { story: Story; scene: string }) {
  return (
    <div className="comic-cover">
      {scene && <img className="comic-scene" src={scene} alt="" />}
      <img className="comic-hero" src={story.hero} alt={story.name} />
      <div className="comic-said" style={{ '--long': Math.max(1, story.plan.text.length / 60) } as CSSProperties}>
        <b>{story.name}</b>
        <p>{story.plan.text}</p>
      </div>
      <Pencil />
    </div>
  );
}

const SHAKES = new Set(['Boing', 'Crash', 'Splat', 'Rumble']);

function PanelView({ panel, hero, number, isOpen, isNow }: { panel?: Panel; hero: string; number: number; isOpen: boolean; isNow: boolean }) {
  const picture = panel?.picture ?? '';
  return (
    <div className="comic-panel" data-number={number} data-open={isOpen || undefined} data-now={isNow || undefined} data-shake={(isNow && panel && SHAKES.has(panel.sound)) || undefined}>
      {picture ? <img className="comic-picture" src={picture} alt="" /> : panel?.isDrawn ? <img className="comic-stand-in" src={hero} alt="" /> : <Pencil />}
      {panel && isOpen && (
        <>
          {panel.noise && (
            <span className="comic-noise" style={{ '--letters': Math.max(4, panel.noise.length) } as CSSProperties}>
              {panel.noise}
            </span>
          )}
          <Caption line={panel.caption} isNow={isNow} />
        </>
      )}
    </div>
  );
}

/** The words come up as the narrator says them. */
function Caption({ line, isNow }: { line: Line; isNow: boolean }) {
  // Scripts without spaces come up letter by letter
  const words = line.text.includes(' ') ? line.text.split(/(?<= )/) : Array.from(line.text);
  const all = line.text.length;
  let before = 0;
  return (
    <p className="comic-caption" data-now={isNow || undefined}>
      {words.map((word) => {
        const at = before;
        const delay = BEFORE_WORDS + (at / all) * secondsOf(line);
        before += word.length;
        return (
          <span key={at} style={{ animationDelay: `${delay}s` }}>
            {word}
          </span>
        );
      })}
    </p>
  );
}

function Verdict({ story, isOpen }: { story: Story; isOpen: boolean }) {
  return (
    <div className="comic-panel comic-verdict" data-open={isOpen || undefined} data-outcome={story.outcome}>
      {isOpen && (
        <>
          <strong>{story.label}</strong>
          {story.quote && <q>{story.quote}</q>}
          <p>{story.reason.text}</p>
          <em>+{story.points}</em>
        </>
      )}
    </div>
  );
}

/** A pencil that draws while the picture isn't there. */
function Pencil() {
  return (
    <svg className="comic-pencil" viewBox="0 0 100 40" aria-hidden="true">
      <path pathLength={1} d="M4 30C12 4 20 4 22 20s8 16 14-2 10-14 12 2 8 14 14-2 10-12 12 2 8 12 18-2" />
    </svg>
  );
}

/** The sounds outside the comics, and the narrator reading a new situation. */
const CueView = memo(function CueView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const beat = Number(node?.props['beat'] ?? 0);
  const cue = text(node?.props['cue']);
  const voice = text(node?.props['voice']);
  const hasSound = node?.props['sound'] === true;
  const beforeRef = useRef<number | null>(null);
  const stopRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    const before = beforeRef.current;
    beforeRef.current = beat;
    if (before === null || before === beat || !hasSound) return;
    stopRef.current?.();
    stopRef.current = play(cue, voice, 0.5);
  }, [beat, cue, voice, hasSound]);

  return null;
});

export function createComicResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'comic' ? ComicView : node.type === 'comic-cue' ? CueView : undefined);
}
