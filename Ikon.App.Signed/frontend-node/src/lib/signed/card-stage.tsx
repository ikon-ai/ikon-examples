import './signed.css';

import { memo, useCallback, useEffect, useRef, useState } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { SignBoard } from './board/sign-board';
import type { Cover } from './card';
import { Icon } from './icons';
import { KeepMenu } from './keep-menu';
import { LyricLine } from './lyric-line';
import { loadFonts } from './paint/fonts';
import { Panel } from './panel';
import { UNWRAP_SECONDS } from './scene/envelope';
import { CardStore } from './store';
import { useStage } from './use-stage';

/** The song begins this long after the envelope began to open. The server has the same number (UnwrapMs). */
const SONG_AFTER = UNWRAP_SECONDS + 0.8;

/** After somebody has turned a page themselves, the card doesn't turn to new signatures for this long. */
const LEAVE_ALONE_MS = 12_000;

const WIDE = 768;

/** The card before anybody has said what it is for. */
const BLANK: Cover = { title: '', name: '', paper: '#FFFDF9', inside: '#FFFDF9', foil: 'gold', type: 0, art: null };

/** A card that people sign, give and open. */
export const CardStage = memo(function CardStage({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const mode = String(props.mode ?? 'look');
  const me = String(props.me ?? '');
  const whom = String(props.whom ?? '');
  const tellId = String(props.tellId ?? '');
  const canKeep = props.canKeep === true;
  const isWriting = props.isWriting === true;
  const isChecking = props.isChecking === true;
  const { client } = context;

  const canvasRef = useRef<HTMLCanvasElement>(null);
  const panelRef = useRef<HTMLDivElement>(null);
  const [store, setStore] = useState<CardStore | null>(null);
  // The page that is open, -1 for the front, of how many
  const [page, setPage] = useState({ at: -1, of: 0 });
  const [hasSong, setHasSong] = useState(false);
  const [isPlaying, setIsPlaying] = useState(false);
  const [isSilent, setIsSilent] = useState(false);
  const [isUnwrapping, setIsUnwrapping] = useState(false);
  const [hasMine, setHasMine] = useState(false);
  const touchedAtRef = useRef(0);
  const cueRef = useRef<number | null>(null);

  const { stage, lyric } = useStage(canvasRef, () => {
    // Nothing but the card is on the page while it sings
    const box = isPlaying || isUnwrapping ? null : panelRef.current?.getBoundingClientRect();
    if (window.innerWidth >= WIDE) return { top: 20, right: box ? box.width + 40 : 20, bottom: 110, left: 20 };
    return { top: 10, right: 0, bottom: (box?.height ?? 0) + (isPlaying ? 130 : 66), left: 0 };
  });

  useEffect(() => {
    if (!client) return;
    const made = new CardStore(client);
    // The store talks to the server, so it begins with the page and ends with it
    // eslint-disable-next-line @eslint-react/set-state-in-effect
    setStore(made);
    return () => made.close();
  }, [client]);

  const tell = useCallback((what: string) => tellId && context.dispatchAction(tellId, what), [context, tellId]);

  const turnTo = useCallback(
    (at: number, isByHand = true) => {
      if (!stage) return;
      const { book } = stage.scene;
      const next = Math.max(-1, Math.min(book.spreads * 2 - 1, at));
      if (isByHand) touchedAtRef.current = performance.now();
      book.target = Math.floor(next / 2);
      // Two pages side by side are too small to read on a phone
      stage.scene.look = next >= 0 && window.innerWidth < WIDE ? { at: 'page', isLeft: next % 2 === 0 } : { at: 'card' };
      setPage({ at: next, of: book.spreads * 2 });
    },
    [stage],
  );

  const step = (way: 1 | -1) => {
    const width = window.innerWidth < WIDE ? 1 : 2;
    turnTo(way > 0 ? (page.at < 0 ? 0 : page.at - (page.at % width) + width) : page.at < width ? page.at - (page.at % width) - 1 : page.at - (page.at % width) - width);
  };

  const finish = useCallback(() => {
    if (!stage) return;
    setIsPlaying(false);
    turnTo(stage.scene.book.target * 2, false);
  }, [stage, turnTo]);

  // What the card has on it goes to the 3D scene
  useEffect(() => {
    if (!stage || !store) return;
    let isGone = false;
    let songUrl = '';
    let due = 0;
    const drawAll = () => {
      stage.scene.setCard(store.cover ?? BLANK, store.spots, store.signatures);
      setPage((p) => ({ ...p, of: stage.scene.book.spreads * 2 }));
    };
    const loadSong = async () => {
      if (!store.song) {
        songUrl = '';
        stage.show.setSong(null);
        setHasSong(false);
        // A song that was deleted while it sang is not sung to its end
        if (stage.player.isPlaying) {
          stage.player.stop();
          finish();
        }
        stage.player.unload();
        return;
      }
      // The address of the same song is another one each time it is sent
      const file = store.songUrl.split('?')[0];
      if (file === songUrl) return;
      songUrl = file;
      stage.show.setSong(store.song);
      try {
        const sound = await (await store.songFile()).arrayBuffer();
        if (isGone) return;
        await stage.player.load(sound);
      } catch (e) {
        // The show goes on without sound, and the words can be read
        console.warn('The song could not be loaded:', e);
      }
      if (!isGone) setHasSong(true);
    };
    const stop = store.listen((change) => {
      if (change.what === 'song') void loadSong();
      if (change.what === 'cover' || change.what === 'spots') {
        window.clearTimeout(due);
        due = window.setTimeout(drawAll, 60);
      }
      if (change.what === 'piece' && store.cover) {
        if (change.id === store.me) setHasMine(true);
        stage.scene.setCard(store.cover, store.spots, store.signatures, change.id);
        // Whoever looks at the card sees where somebody writes now
        const spot = store.spots.find((s) => s.id === change.id);
        if (spot && change.isNew && stage.isWatching && !stage.player.isPlaying && performance.now() - touchedAtRef.current > LEAVE_ALONE_MS) turnTo(spot.page, false);
      }
    });
    stage.player.onEnd = () => {
      stage.scene.confetti.throwUp(160);
      finish();
    };
    void loadFonts().then(() => {
      if (isGone) return;
      drawAll();
      void loadSong();
    });
    return () => {
      isGone = true;
      window.clearTimeout(due);
      stop();
    };
  }, [stage, store, turnTo, finish]);

  // The card opens for everybody at the same moment
  useEffect(() => {
    if (!stage || !store) return;
    store.onCue = (startsAt) => {
      cueRef.current = startsAt;
      setIsUnwrapping(true);
    };
    const { scene, player } = stage;
    let hasBegun = false;
    let hasSung = false;
    let seen: number | null = null;
    stage.onFrame = (dt) => {
      if (scene.isHidden) return;
      store.pens.update(dt);
      const cue = cueRef.current;
      if (cue === null) return;
      if (cue !== seen) [seen, hasBegun, hasSung] = [cue, false, false];
      const late = (store.clock.now - cue) / 1000;
      if (!hasBegun && late >= 0) {
        hasBegun = true;
        scene.wrap(store.cover?.name ?? '');
        scene.unwrap(late);
        if (late < 1 && player.hasSound) player.paper.unwrap();
      }
      if (!hasSung && late >= SONG_AFTER) {
        hasSung = true;
        cueRef.current = null;
        scene.wrap(null);
        setIsUnwrapping(false);
        scene.confetti.throwUp();
        if (player.hasSound) player.paper.popper();
        if (stage.show.hasSong) {
          player.play(late - SONG_AFTER, store.song?.seconds ?? 0);
          setIsSilent(!player.hasSound);
          setIsPlaying(true);
        } else turnTo(0, false);
      }
    };
    return () => {
      stage.onFrame = () => {};
    };
  }, [stage, store, turnTo]);

  useEffect(() => {
    if (!stage) return;
    stage.isWatching = mode === 'look';
    stage.scene.isHidden = mode === 'sign';
    if (mode === 'wrapped') {
      stage.scene.book.target = -1;
      stage.scene.wrap(whom);
      // The name is written again when its font is there
      let isOn = true;
      void loadFonts().then(() => isOn && stage.scene.wrap(whom));
      return () => {
        isOn = false;
      };
    }
    if (mode === 'sign') stage.player.stop();
    if (isUnwrapping) return;
    // The cue to open it may come a moment after the news that it is open
    const timer = window.setTimeout(() => cueRef.current === null && stage.scene.wrap(null), 400);
    return () => window.clearTimeout(timer);
  }, [stage, mode, whom, isUnwrapping]);

  // Whoever has written sees the page with their own on it
  const signedRef = useRef('');
  useEffect(() => {
    if (mode === 'sign') {
      signedRef.current = me;
      return;
    }
    if (!signedRef.current || !stage || !store) return;
    const spot = store.spots.find((s) => s.id === signedRef.current);
    signedRef.current = '';
    if (spot) turnTo(spot.page, false);
    stage.scene.confetti.throwUp(60);
  }, [mode, me, stage, store, turnTo]);

  useEffect(() => {
    if (!store) return;
    store.me = me;
    // eslint-disable-next-line @eslint-react/set-state-in-effect
    setHasMine(store.mine !== undefined);
  }, [store, me]);

  // Any press lets the browser make sound, and a song that runs silently is heard from there on
  useEffect(() => {
    if (!stage) return;
    const wake = async () => {
      const { player } = stage;
      if (player.hasSound || !(await player.wake())) return;
      setIsSilent(false);
      if (player.isPlaying && store?.song) player.play(player.position, store.song.seconds);
    };
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
    };
  }, [stage, store]);

  const toggle = async () => {
    if (!stage || !store?.song) return;
    if (isPlaying) {
      stage.player.stop();
      finish();
      return;
    }
    await stage.player.wake();
    stage.scene.look = { at: 'card' };
    stage.scene.book.target = -1;
    stage.player.play(0, store.song.seconds);
    setIsSilent(!stage.player.hasSound);
    setIsPlaying(true);
  };

  useEffect(() => {
    if (mode !== 'look') return;
    const press = (e: KeyboardEvent) => {
      if (e.target instanceof HTMLElement && (e.target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName) || e.target.closest('[role=dialog]'))) return;
      if (e.key === 'ArrowRight') step(1);
      if (e.key === 'ArrowLeft') step(-1);
    };
    window.addEventListener('keydown', press);
    return () => window.removeEventListener('keydown', press);
  });

  if (!node) return null;
  const panel = context.renderChildren(node.children ?? []);
  const isLooking = mode === 'look' && !isUnwrapping;

  return (
    <div className={`sg-stage ${className ?? ''}`}>
      <canvas ref={canvasRef} className={mode === 'sign' ? 'is-away' : ''} role="img" aria-label={whom ? `The card for ${whom}` : 'A table by a window'} />
      {mode === 'sign' && store && hasMine ? (
        <SignBoard store={store} isWriting={isWriting} isChecking={isChecking} tell={tell}>
          {panel}
        </SignBoard>
      ) : (
        <>
          <div className={`sg-under ${isPlaying || isUnwrapping ? 'is-alone' : ''}`}>
            {isPlaying && <LyricLine lyric={lyric} />}
            {isLooking && (
              <div className="sg-bar">
                {!isPlaying && page.of > 0 && whom && (
                  <>
                    <button type="button" className="sg-round" aria-label="Turn back" disabled={page.at < 0} onClick={() => step(-1)}><Icon name="back" /></button>
                    <button type="button" className="sg-round" aria-label="Turn the page" disabled={page.at >= page.of - 2 && (window.innerWidth >= WIDE || page.at === page.of - 1)} onClick={() => step(1)}><Icon name="next" /></button>
                  </>
                )}
                {hasSong && (
                  <button type="button" className="sg-hear" onClick={() => void toggle()}>
                    <Icon name={isPlaying ? 'stop' : 'play'} />
                    {isPlaying ? 'Stop' : 'Hear it sing'}
                  </button>
                )}
                {isPlaying && isSilent && (
                  <button type="button" className="sg-hear"><Icon name="sound" />Sound on</button>
                )}
                {canKeep && !isPlaying && store?.cover && <KeepMenu store={store} />}
              </div>
            )}
          </div>
          <Panel panelRef={panelRef} isAway={isPlaying || isUnwrapping}>{panel}</Panel>
        </>
      )}
    </div>
  );
});
