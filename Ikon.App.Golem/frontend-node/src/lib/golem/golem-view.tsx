import './golem.css';

import { memo, useEffect, useRef, type PointerEvent as Press } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { Cue } from './acting';
import type { Face, Part } from './clay';
import { Studio } from './studio';

interface Live {
  studio: Studio | null;
  cue: Cue;
  who: string;
  pictured: string;
  onPicture: (who: string, picture: string) => void;
  speech: () => { open: number } | null;
}

const text = (v: unknown) => (typeof v === 'string' ? v : '');

const GolemView = memo(function GolemView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const dragRef = useRef<{ x: number } | null>(null);
  const liveRef = useRef<Live>({
    studio: null,
    cue: { mood: 'calm', gesture: '', beat: 0, talking: false, open: 0, listening: false, making: false, look: [0, 0] },
    who: '',
    pictured: '',
    onPicture: () => undefined,
    speech: () => null,
  });

  const props = node?.props ?? {};
  const parts = text(props.parts);
  const face = text(props.face);
  const paper = text(props.paper);
  const mood = text(props.mood);
  const gesture = text(props.gesture);
  const beat = Number(props.beat ?? 0);
  const who = text(props.who);
  const pictureId = text(props.pictureId);
  const making = props.making === true;
  const listening = props.listening === true;
  const speaking = props.speaking === true;
  const wantsPicture = props.wantsPicture === true;

  useEffect(() => {
    const live = liveRef.current;
    const studio = new Studio(hostRef.current!);
    live.studio = studio;
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      const speech = live.speech();
      live.cue.talking = speech !== null;
      live.cue.open = speech?.open ?? 0;
      studio.draw(now / 1000, dt, live.cue);
      if (live.pictured !== '' && live.pictured === live.who && studio.isStill && !live.cue.making) {
        live.pictured = '';
        live.onPicture(live.who, studio.picture());
      }
    };
    frame = requestAnimationFrame(tick);
    const look = (e: globalThis.PointerEvent) => {
      live.cue.look = [(e.clientX / window.innerWidth - 0.5) * 1.5, (0.42 - e.clientY / window.innerHeight) * 1.2];
    };
    window.addEventListener('pointermove', look);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('pointermove', look);
      studio.close();
      live.studio = null;
    };
  }, []);

  useEffect(() => {
    const live = liveRef.current;
    live.speech = () => {
      const heard = context.client?.viseme?.getCurrentVisemeValues({ slot: 'speech' });
      return heard ? { open: Math.min(1, heard.mouthOpenY * 1.5) } : null;
    };
    live.onPicture = (id, picture) => context.dispatchAction?.(pictureId, { who: id, picture });
  }, [context, pictureId]);

  useEffect(() => {
    Object.assign(liveRef.current.cue, { mood, gesture, beat, making, listening });
  }, [mood, gesture, beat, making, listening]);

  useEffect(() => {
    const live = liveRef.current;
    if (parts === '') return;
    const fresh = live.who !== who;
    if (fresh) live.studio?.face();
    live.who = who;
    live.studio?.mould(JSON.parse(parts) as Part[], face === '' ? null : (JSON.parse(face) as Face), fresh);
  }, [parts, face, who]);

  useEffect(() => {
    liveRef.current.pictured = wantsPicture ? who : '';
  }, [wantsPicture, who, parts]);

  useEffect(() => {
    if (liveRef.current.studio) liveRef.current.studio.speaking = speaking;
  }, [speaking]);

  useEffect(() => {
    if (paper !== '') liveRef.current.studio?.paper(paper);
  }, [paper]);

  const down = (e: Press<HTMLDivElement>) => {
    dragRef.current = { x: e.clientX };
    e.currentTarget.setPointerCapture(e.pointerId);
    if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
  };
  const move = (e: Press<HTMLDivElement>) => {
    if (!dragRef.current) return;
    liveRef.current.studio?.spin((e.clientX - dragRef.current.x) * 0.011);
    dragRef.current.x = e.clientX;
  };
  const up = () => {
    dragRef.current = null;
  };

  return <div ref={hostRef} className={`golem ${className ?? ''}`} role="img" aria-label={text(props.label)} onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={up} />;
});

export function createGolemResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'golem' ? GolemView : undefined);
}
