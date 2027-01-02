import { useEffect, useRef, useState, type RefObject } from 'react';
import type { SungLine } from './card';
import { CardScene, type Covered } from './scene/card-scene';
import { Show } from './show';
import { Player } from './sound/player';

export interface Stage {
  scene: CardScene;
  player: Player;
  show: Show;
  /** Somebody looks at the pages, and they aren't in an envelope. */
  isWatching: boolean;
  onFrame: (dt: number) => void;
}

export interface Lyric {
  line: SungLine;
  /** How many of its words have been sung. */
  word: number;
}

/**
 * Runs the 3D card on a canvas.
 * @param covered What of the canvas other things cover.
 */
export function useStage(canvasRef: RefObject<HTMLCanvasElement | null>, covered: () => Covered) {
  const stageRef = useRef<Stage | null>(null);
  const [stage, setStage] = useState<Stage | null>(null);
  const [lyric, setLyric] = useState<Lyric | null>(null);
  const coveredRef = useRef(covered);
  useEffect(() => {
    coveredRef.current = covered;
  });

  useEffect(() => {
    const canvas = canvasRef.current!;
    let scene: CardScene;
    try {
      scene = new CardScene(canvas, matchMedia('(pointer: coarse)').matches, matchMedia('(prefers-reduced-motion: reduce)').matches);
    } catch (e) {
      console.warn('The card can not be drawn in 3D:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const player = new Player();
    const show = new Show(scene, player);
    const made: Stage = { scene, player, show, isWatching: false, onFrame: () => {} };
    stageRef.current = made;
    setStage(stageRef.current);

    let shown = { line: null as SungLine | null, word: 0 };
    show.onLine = (line, word) => {
      if (line === shown.line && word === shown.word) return;
      shown = { line, word };
      setLyric(line ? { line, word } : null);
    };
    scene.book.onTurn = (isCover) => player.hasSound && player.paper.turn(isCover);

    const fit = () => scene.resize(canvas.clientWidth, canvas.clientHeight, coveredRef.current());
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    fit();
    let last = performance.now();
    let frame = 0;
    let seen = '';
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      const c = coveredRef.current();
      const key = `${Math.round(c.top)},${Math.round(c.right)},${Math.round(c.bottom)},${Math.round(c.left)}`;
      if (key !== seen) {
        seen = key;
        fit();
      }
      made.onFrame(dt);
      if (scene.isHidden) return;
      show.update(dt);
      scene.frame(dt);
    };
    frame = requestAnimationFrame(tick);
    const point = (e: PointerEvent) => scene.point((e.clientX / window.innerWidth) * 2 - 1, (e.clientY / window.innerHeight) * 2 - 1);
    window.addEventListener('pointermove', point);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointermove', point);
      player.close();
      scene.close();
      stageRef.current = null;
    };
  }, [canvasRef]);

  return { stage, lyric };
}
