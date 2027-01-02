import { memo, useEffect, useRef } from 'react';
import { appMessaging } from '@ikonai/sdk';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { MinutesPointMessage, createMinutesPoint } from '../../generated/protocol/minutes-point';

const EVERY_MS = 50;
const SHOWN_MS = 4000;

/** Somebody who has just scrolled or pressed is reading, and keeps their place. */
const READING_MS = 6000;

interface Hand {
  element: HTMLElement;
  piece: string;
  x: number;
  y: number;
  timer: number;
}

/** The hands of the others on the table. They stand on a piece and not on the screen, because everybody's screen is laid out differently. */
const Pointers = memo(function Pointers({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canPoint = node?.props.canPoint === true;
  const layerRef = useRef<HTMLDivElement>(null);
  const { client } = context;

  useEffect(() => {
    if (!client || !canPoint) return;
    const messaging = appMessaging(client);
    let sent = 0;
    const point = (event: PointerEvent) => {
      const piece = event.target instanceof Element ? event.target.closest<HTMLElement>('[data-piece]') : null;
      const now = performance.now();
      if (!piece || (event.type === 'pointermove' && now - sent < EVERY_MS)) return;
      sent = now;
      const box = piece.getBoundingClientRect();
      messaging.send(MinutesPointMessage, createMinutesPoint({ Piece: piece.dataset.piece ?? '', X: (event.clientX - box.left) / box.width, Y: (event.clientY - box.top) / box.height }));
    };
    window.addEventListener('pointermove', point, { passive: true });
    window.addEventListener('pointerdown', point, { passive: true });
    return () => {
      window.removeEventListener('pointermove', point);
      window.removeEventListener('pointerdown', point);
    };
  }, [client, canPoint]);

  useEffect(() => {
    if (!client) return;
    const layer = layerRef.current!;
    const hands = new Map<number, Hand>();
    let frame = 0;
    const place = () => {
      for (const hand of hands.values()) {
        const box = document.querySelector(`[data-piece="${CSS.escape(hand.piece)}"]`)?.getBoundingClientRect();
        hand.element.hidden = !box;
        if (box) hand.element.style.transform = `translate(${box.left + hand.x * box.width}px, ${box.top + hand.y * box.height}px)`;
      }
      // The table scrolls and pieces move while a hand is on them
      frame = hands.size > 0 ? requestAnimationFrame(place) : 0;
    };
    const sub = appMessaging(client).on(MinutesPointMessage, (point) => {
      let hand = hands.get(point.Hand);
      if (!hand) {
        const element = document.createElement('div');
        element.className = 'minutes-hand';
        element.innerHTML = '<svg viewBox="0 0 20 22" width="20" height="22"><path d="M2 1.500 17.500 12l-7 1.200-3.600 6.300z" fill="var(--hand)" stroke="#fff" stroke-width="1.500" stroke-linejoin="round"/></svg>';
        const name = document.createElement('span');
        name.textContent = point.Name;
        element.append(name);
        layer.append(element);
        hand = { element, piece: '', x: 0, y: 0, timer: 0 };
        hands.set(point.Hand, hand);
      }
      window.clearTimeout(hand.timer);
      hand.element.style.setProperty('--hand', point.Color);
      hand.piece = point.Piece;
      hand.x = point.X;
      hand.y = point.Y;
      const { element } = hand;
      hand.timer = window.setTimeout(() => {
        element.remove();
        hands.delete(point.Hand);
      }, SHOWN_MS);
      if (frame === 0) frame = requestAnimationFrame(place);
    });
    return () => {
      sub.close();
      cancelAnimationFrame(frame);
      layer.replaceChildren();
    };
  }, [client]);

  const latest = node?.props.latest as string | undefined;
  const touchedRef = useRef(-READING_MS);

  useEffect(() => {
    const touch = () => (touchedRef.current = performance.now());
    const events = ['pointerdown', 'wheel', 'touchmove', 'keydown'];
    for (const name of events) window.addEventListener(name, touch, { passive: true, capture: true });
    return () => {
      for (const name of events) window.removeEventListener(name, touch, { capture: true });
    };
  }, []);

  useEffect(() => {
    if (!latest || performance.now() - touchedRef.current < READING_MS) return;
    const piece = document.querySelector(`[data-piece="${CSS.escape(latest.split(' ')[1])}"]`);
    const isStill = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    piece?.scrollIntoView({ block: 'nearest', behavior: isStill ? 'auto' : 'smooth' });
  }, [latest]);

  return <div ref={layerRef} aria-hidden="true" className={`minutes-hands ${className ?? ''}`} />;
});

export function createPointersResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'minutes-pointers' ? Pointers : undefined);
}
