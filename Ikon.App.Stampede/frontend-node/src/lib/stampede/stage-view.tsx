import './stampede.css';

import { memo, useEffect, useRef } from 'react';
import { appMessaging } from '@ikonai/sdk';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { HerdCallMessage } from '../../generated/protocol/herd-call';
import { HerdRosterMessage } from '../../generated/protocol/herd-roster';
import { HerdStateMessage } from '../../generated/protocol/herd-state';
import { HerdTallyMessage } from '../../generated/protocol/herd-tally';
import { Clock } from './clock';
import { Hands } from './hands';
import { Sounds } from './sounds';
import { Stage, type Scene } from './stage';
import { BEAT, BEAT_PERIOD, MUSTER, PLAY, RATE, ROPE, RUN, readBest, readRoster, readState } from './wire';

/** The big screen: the whole game on one sheet of paper. It hears the game as messages and draws 60 pictures a second from them. */
const StageNode = memo(function StageNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const mode = String(props.mode ?? 'watch');
  const code = String(props.code ?? '');
  const place = Number(props.place ?? -1);
  const openId = String(props.openId ?? '');
  const { client } = context;
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const sceneRef = useRef<Scene>({ mode, code, state: null, herd: [], herdVersion: 0, points: new Uint8Array(), best: [], call: null, me: place });
  const toldRef = useRef<unknown>(null);

  useEffect(() => {
    Object.assign(sceneRef.current, { mode, code, me: place });
  }, [mode, code, place]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas || !client) return;
    const scene = sceneRef.current;
    const clock = new Clock();
    const sounds = new Sounds();
    const stage = new Stage(canvas, clock, sounds);
    const hands = new Hands(client);
    const messaging = appMessaging(client);
    // The places of the best three, until it is known which animals stand there
    let places: number[] | null = null;
    const keepBest = () => {
      const herd = new Map(scene.herd.map((m) => [m.place, m]));
      scene.best = (places ?? []).map((place) => herd.get(place)).filter((m) => !!m);
      places = null;
    };
    const offs = [
      messaging.on(HerdStateMessage, ({ Round, Tick, Data }) => {
        clock.hear(Tick);
        const state = readState(Round, Tick, Data);
        // Messages can overtake each other, and an older one must not turn the game back
        if (!state || (scene.state && Tick < scene.state.tick && Round === scene.state.round)) return;
        scene.state = state;
        hands.follow(state);
      }),
      messaging.on(HerdRosterMessage, ({ Data }) => {
        scene.herd = readRoster(Data);
        scene.herdVersion++;
        // A page that has just opened hears the points before the herd
        if (places) keepBest();
      }),
      messaging.on(HerdTallyMessage, ({ Points, Best }) => {
        scene.points = Points.slice();
        places = readBest(Best);
        if (scene.herd.length > 0) keepBest();
      }),
      messaging.on(HerdCallMessage, ({ Text }) => {
        scene.call = { text: Text, at: performance.now() / 1000 };
      }),
    ];
    hands.start();

    let frame = 0;
    const tick = () => {
      frame = requestAnimationFrame(tick);
      stage.draw(scene);
    };
    frame = requestAnimationFrame(tick);

    // The keys steer the animal of the person at this screen, when they play here
    const keys = new Set<string>();
    const act = (e: KeyboardEvent, isDown: boolean) => {
      const state = scene.state;
      // A key that is let go is let go whatever is on: one that was held when a round ended must not count as held in the next
      if (!isDown) keys.delete(e.key);
      if (scene.me < 0 || !state || state.phase !== PLAY || e.metaKey || e.ctrlKey || e.altKey) return;
      if (e.target instanceof HTMLElement && (e.target.isContentEditable || e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA')) return;
      const isSteer = e.key === 'ArrowUp' || e.key === 'ArrowDown';
      if (!isSteer && e.key !== ' ') return;
      e.preventDefault();
      const wasDown = keys.has(e.key);
      if (isDown) keys.add(e.key);
      if (state.kind === RUN && isSteer) hands.steer = (keys.has('ArrowDown') ? 1 : 0) - (keys.has('ArrowUp') ? 1 : 0);
      if (e.key !== ' ' || (isDown && wasDown)) return;
      if (state.kind === ROPE && isDown) hands.tap();
      if (state.kind === MUSTER) hands.hold = isDown;
      if (state.kind === BEAT && isDown) {
        const at = clock.at(state);
        const beat = Math.round(at / BEAT_PERIOD);
        hands.beat(beat, ((at - beat * BEAT_PERIOD) * 1000) / RATE);
      }
      hands.tell(true);
    };
    const down = (e: KeyboardEvent) => {
      sounds.wake();
      act(e, true);
    };
    const up = (e: KeyboardEvent) => act(e, false);
    const wake = () => sounds.wake();
    // A key that is let go while another window has the keys never says so
    const blur = () => {
      keys.clear();
      hands.steer = 0;
      hands.hold = false;
    };
    window.addEventListener('keydown', down);
    window.addEventListener('keyup', up);
    window.addEventListener('pointerdown', wake);
    window.addEventListener('blur', blur);
    return () => {
      cancelAnimationFrame(frame);
      offs.forEach((off) => off.close());
      hands.stop();
      sounds.close();
      window.removeEventListener('keydown', down);
      window.removeEventListener('keyup', up);
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('blur', blur);
    };
  }, [client]);

  // The server tells a page what the others already know once the page can hear it. The effect above listens by then
  useEffect(() => {
    if (!client || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [client, openId, context]);

  return <canvas ref={canvasRef} className="herd-stage" role="img" aria-label={mode === 'front' ? 'A herd of computer animals playing the crowd games' : 'The big screen of the stampede'} />;
});

export function createStageResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'stampede-stage' ? StageNode : undefined);
}
