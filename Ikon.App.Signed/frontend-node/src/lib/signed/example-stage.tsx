import './signed.css';

import { memo, useCallback, useEffect, useRef, useState } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { loadExample } from './example';
import { Icon } from './icons';
import { LyricLine } from './lyric-line';
import { loadFonts } from './paint/fonts';
import { Panel } from './panel';
import { useStage } from './use-stage';

/** The card opens by itself after this long, so that nobody has to ask what it is. */
const OPENS_AFTER_MS = 1100;

/** The first page: a finished card for somebody who doesn't exist. */
export const ExampleStage = memo(function ExampleStage({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const panelRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const { stage, lyric } = useStage(canvasRef, () => {
    const box = panelRef.current?.getBoundingClientRect();
    return window.innerWidth >= 768 ? { top: 50, right: 24, bottom: 120, left: (box?.right ?? 0) - 10 } : { top: 14, right: 0, bottom: (box?.height ?? 0) + 116, left: 0 };
  });
  const [isHeard, setIsHeard] = useState(false);
  const [isReady, setIsReady] = useState(false);

  useEffect(() => {
    if (!stage) return;
    let isGone = false;
    let timer = 0;
    void (async () => {
      const [card, sound] = await Promise.all([loadExample(), fetch('/example/song.mp3').then((r) => r.arrayBuffer()), loadFonts()]);
      if (isGone) return;
      stage.scene.setCard(card.cover, card.spots, card.signatures);
      stage.show.setSong(card.song);
      await stage.player.load(sound);
      if (isGone) return;
      setIsReady(true);
      const begin = () => {
        stage.player.play(3.4, card.song!.seconds);
        setIsHeard(stage.player.hasSound);
      };
      stage.player.onEnd = () => {
        setIsHeard(false);
        stage.scene.look = { at: 'card' };
        stage.scene.book.target = -1;
        // Without sound the card goes on showing what it can do
        if (!stage.player.hasSound) timer = window.setTimeout(begin, 5000);
      };
      timer = window.setTimeout(begin, OPENS_AFTER_MS);
    })().catch((e: unknown) => console.warn('The example could not be shown:', e));
    return () => {
      isGone = true;
      window.clearTimeout(timer);
    };
  }, [stage]);

  const toggle = useCallback(async () => {
    if (!stage || !isReady) return;
    if (isHeard) {
      stage.player.stop();
      setIsHeard(false);
      stage.scene.look = { at: 'card' };
      return;
    }
    await stage.player.wake();
    stage.player.play(0, 84);
    setIsHeard(true);
  }, [stage, isReady, isHeard]);

  return (
    <div className={`sg-stage ${className ?? ''}`}>
      <canvas ref={canvasRef} role="img" aria-label="A finished card for Nina, a night bus driver. Its pages turn, and the handwriting lights up as it is sung." />
      <img className="sg-flat" src="/example/cover.jpg" alt="The front of a card for Nina: a night bus waits for a duck and seven ducklings" />
      <Panel panelRef={panelRef} className="is-example">{context.renderChildren(node?.children ?? [])}</Panel>
      <div className="sg-under is-example">
        <LyricLine lyric={lyric} />
        <button type="button" className="sg-hear" onClick={() => void toggle()} disabled={!isReady}>
          <Icon name={isHeard ? 'stop' : 'play'} />
          {isHeard ? 'Stop' : 'Hear it sing'}
        </button>
      </div>
    </div>
  );
});
