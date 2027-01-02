import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Actor, type PoseName } from './actor';
import { readInk } from './ink';
import { play, setMusic } from './sounds';

/** How long the Ringer's words stay, in seconds, for each letter and at least. */
const READ = 0.07;
const LEAST = 2.6;

/** Everything of the Ringer: the figure, what it says and the sounds. It follows the box marked data-ringer-spot from page to page. */
export const StageView = memo(function StageView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const wordsRef = useRef<HTMLDivElement>(null);
  const actorRef = useRef<Actor | null>(null);
  const beatRef = useRef<number | null>(null);
  const [said, setSaid] = useState<{ words: string; beat: number } | null>(null);
  const pose = String(props['pose'] ?? 'Idle') as PoseName;
  const faceText = String(props['face'] ?? '');
  const color = String(props['color'] ?? '#FF4B1F');
  const cue = String(props['cue'] ?? '');
  const voice = String(props['voice'] ?? '');
  const words = String(props['words'] ?? '');
  const beat = Number(props['beat'] ?? 0);
  const hasSound = props['sound'] === true;
  const hasMusic = props['music'] === true && hasSound;
  const face = useMemo(() => (faceText ? readInk(faceText) : null), [faceText]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let actor: Actor;
    try {
      actor = new Actor(canvas, isCalm);
    } catch (e) {
      // The game is words and buttons, so it goes on without the figure
      console.warn('The Ringer can not be drawn', e);
      return;
    }
    actorRef.current = actor;
    const fit = () => actor.resize(canvas.clientWidth, canvas.clientHeight);
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    fit();
    const look = (e: PointerEvent) => actor.point(e.clientX, e.clientY);
    window.addEventListener('pointermove', look);
    window.addEventListener('pointerdown', look);
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.05, (now - last) / 1000);
      last = now;
      const page = canvas.getBoundingClientRect();
      const spot = [...document.querySelectorAll('[data-ringer-spot]')].map((box) => box.getBoundingClientRect()).find((box) => box.height > 0);
      canvas.style.visibility = spot ? 'visible' : 'hidden';
      if (!spot) return;
      actor.stand(spot.left + spot.width / 2 - page.left, spot.bottom - page.top, spot.height);
      actor.frame(dt);
      placeWords(wordsRef.current, actor.head(), page.width);
    };
    frame = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointermove', look);
      window.removeEventListener('pointerdown', look);
      actor.close();
      actorRef.current = null;
    };
  }, []);

  useEffect(() => actorRef.current?.wear(face, color), [face, color]);
  useEffect(() => actorRef.current?.act(pose), [pose]);
  useEffect(() => setMusic(hasMusic), [hasMusic]);
  useEffect(() => () => setMusic(false), []);

  useEffect(() => {
    const before = beatRef.current;
    beatRef.current = beat;
    // A page that comes in the middle waits for the next one
    if (before === null || before === beat) return;
    actorRef.current?.nudge();
    if (hasSound) play(cue, '');
    setSaid(words ? { words, beat } : null);
    if (!words) return;
    const later = setTimeout(() => setSaid(null), Math.max(LEAST, words.length * READ) * 1000);
    return () => clearTimeout(later);
  }, [beat, cue, words, hasSound]);

  // The voice comes a moment after its sound
  useEffect(() => {
    if (voice && hasSound && beatRef.current !== null) play('', voice);
  }, [voice, beat, hasSound]);

  return (
    <div className={`ringer-stage ${className ?? ''}`}>
      <canvas ref={canvasRef} aria-hidden="true" />
      {said && (
        <div key={said.beat} ref={wordsRef} className="ringer-words" role="status">
          {said.words}
        </div>
      )}
    </div>
  );
});

/** Beside the head, on the side where there is more room, and as wide as the room is. */
function placeWords(bubble: HTMLDivElement | null, head: { x: number; y: number; reach: number; floor: number }, width: number): void {
  if (!bubble) return;
  const isRight = head.x <= width / 2 + 1;
  const room = (isRight ? width - head.x : head.x) - head.reach - 10;
  bubble.style.maxWidth = `${Math.max(110, Math.min(290, room))}px`;
  bubble.dataset.side = isRight ? 'right' : 'left';
  const x = isRight ? head.x + head.reach : Math.max(8, head.x - head.reach - bubble.offsetWidth);
  const y = Math.min(head.y - bubble.offsetHeight / 2, head.floor - bubble.offsetHeight - 6);
  bubble.style.translate = `${x}px ${Math.max(4, y)}px`;
}
