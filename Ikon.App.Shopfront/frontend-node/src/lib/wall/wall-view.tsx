import './fonts.css';
import './wall.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Campaign, type Layout, ORDER, type PieceId, PIECES, type Slot, TALL, WIDE, type Words } from './campaign';
import { type Drawn } from './draw';
import { take } from './files';
import { Lift } from './lift';
import { type Mark, PieceView } from './piece-view';
import { familyOf } from './type';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

function useJson<T>(json: string): T | null {
  return useMemo(() => (json ? (JSON.parse(json) as T) : null), [json]);
}

const calm = window.matchMedia('(prefers-reduced-motion: reduce)');
const useIsStill = () =>
  useSyncExternalStore(
    (changed) => {
      calm.addEventListener('change', changed);
      return () => calm.removeEventListener('change', changed);
    },
    () => calm.matches,
  );

/** All the pieces of one campaign on one wall. */
const WallView = memo(function WallView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const photo = text(props['photo']);
  const campaign = useJson<Campaign>(text(props['campaign']));
  const marks = useJson<Mark[]>(text(props['marks']));
  const longest = useJson<Partial<Record<Slot, number>>>(text(props['longest']));
  const open = (text(props['open']) || null) as PieceId | null;
  const [onPieceId, onRewriteId, onTakenId] = [text(props['onPieceId']), text(props['onRewriteId']), text(props['onTakenId'])];
  const isStill = useIsStill();
  const rootRef = useRef<HTMLDivElement>(null);
  const [view, setView] = useState({ w: 0, h: 0 });
  const [target, setTarget] = useState<Drawn['product'] | null>(null);
  const [lifted, setLifted] = useState('');
  const product = campaign?.product.url ?? '';
  const landed = useCallback(() => setLifted(product), [product]);
  const canEdit = onPieceId !== '';

  useEffect(() => {
    const root = rootRef.current;
    if (!root) return;
    const watch = new ResizeObserver(() => setView({ w: root.clientWidth, h: root.clientHeight }));
    watch.observe(root);
    return () => watch.disconnect();
  }, []);

  const send = useCallback((id: string, value: unknown) => context.dispatchAction(id, value), [context]);
  const openPiece = useCallback((id: PieceId) => send(onPieceId, id), [send, onPieceId]);
  const rewrite = useCallback((slot: Slot, words: string) => send(onRewriteId, { slot, text: words }), [send, onRewriteId]);
  const heroDrawn = useCallback((drawn: Drawn) => setTarget(drawn.product), []);

  useEffect(() => {
    if (!open || !canEdit) return;
    const press = (event: KeyboardEvent) => {
      if (event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement) return;
      const move = { ArrowRight: 1, ArrowLeft: -1 }[event.key];
      if (event.key === 'Escape') send(onPieceId, '');
      else if (move) openPiece(ORDER[(ORDER.indexOf(open) + move + ORDER.length) % ORDER.length]!);
    };
    window.addEventListener('keydown', press);
    return () => window.removeEventListener('keydown', press);
  }, [open, canEdit, send, openPiece, onPieceId]);

  useOrder(Number(props['order'] ?? 0), campaign, text(props['others']), (text(props['orderPiece']) || null) as PieceId | null, onTakenId, send);

  // The film stops on the wall while the files are made, so that they are made faster
  const isTaking = Number(props['order'] ?? 0) > 0;
  const isTall = view.w < 720;
  const layout: Layout = isTall ? TALL : WIDE;
  const edge = isTall ? 12 : 24;
  const fitted = Math.max(0.05, isTall ? (view.w - edge * 2) / layout.w : Math.min((view.w - edge * 2) / layout.w, (view.h - edge) / layout.h));
  const rest = { x: Math.max(edge, (view.w - layout.w * fitted) / 2), y: isTall ? 4 : Math.max(4, (view.h - layout.h * fitted) / 2) };
  let camera = { scale: fitted, x: rest.x, y: rest.y };
  if (open) {
    const at = layout.at[open];
    // On a phone the lower part of the wall is behind the comments
    const room = { w: view.w - edge * 2, h: isTall ? view.h * 0.55 - edge : view.h - edge * 2 };
    const scale = Math.min(room.w / at.w, room.h / at.h);
    camera = { scale, x: edge + (room.w - at.w * scale) / 2 - at.x * scale, y: (isTall ? 4 : edge) + (room.h - at.h * scale) / 2 - at.y * scale };
  }

  const isLifting = photo !== '' && (product === '' || lifted !== product);
  const density = camera.scale * Math.min(2, window.devicePixelRatio);
  return (
    <div ref={rootRef} className={`wall ${className ?? ''}`} data-open={open !== null} role="group" aria-label={text(props['content'])}>
      <div className="wall-scroll" style={{ height: isTall && !open ? layout.h * fitted + 20 : '100%' }}>
        {view.w > 0 && (
          <div className="wall-world" data-tall={isTall} style={{ width: layout.w, height: layout.h, transform: `translate(${camera.x}px, ${camera.y}px) scale(${camera.scale})` }}>
            {ORDER.map((id, i) => (
              <div key={id} className="wall-slot" data-away={open !== null && open !== id} style={{ transitionDelay: open ? '0s' : undefined, '--turn': i } as React.CSSProperties}>
                <div className="wall-empty" style={{ left: layout.at[id].x, top: layout.at[id].y, width: layout.at[id].w, height: layout.at[id].h }} />
                <PieceView id={id} campaign={campaign} at={layout.at[id]} density={id === open || !open ? density : fitted} isIn={!isLifting} isOpen={open === id} canEdit={canEdit} isStill={isStill || isTaking} mark={marks?.find((m) => m.id === id)} longest={longest ?? {}} onOpen={openPiece} onRewrite={rewrite} onDrawn={id === 'Hero' ? heroDrawn : undefined} />
              </div>
            ))}
            {isLifting && <Lift key={photo} photo={photo} product={campaign?.product ?? null} target={target} slot={layout.at.Hero} scale={layout.at.Hero.w / PIECES.Hero.w} isStill={isStill} onDone={landed} />}
            {campaign?.idea && <Idea campaign={campaign} at={layout.at.Idea} isAway={open !== null} isTall={isTall} />}
          </div>
        )}
      </div>
    </div>
  );
});

/** Makes the files that the server ordered, once for each number. */
function useOrder(number: number, campaign: Campaign | null, others: string, piece: PieceId | null, onTakenId: string, send: (id: string, value: unknown) => void) {
  const madeRef = useRef(0);
  useEffect(() => {
    // A server that started again counts from the beginning
    if (!number) madeRef.current = 0;
    if (!number || !campaign || madeRef.current === number) return;
    madeRef.current = number;
    take(campaign, others ? (JSON.parse(others) as { language: string; words: Words }[]) : [], piece).then(
      () => send(onTakenId, ''),
      (error: unknown) => {
        console.warn('The files were not made', error);
        send(onTakenId, String(error).slice(0, 300) || 'unknown');
      },
    );
  }, [number, campaign, others, piece, onTakenId, send]);
}

/** What holds the campaign together, in a few words. */
function Idea({ campaign, at, isAway, isTall }: { campaign: Campaign; at: { x: number; y: number; w: number; h: number }; isAway: boolean; isTall: boolean }) {
  const { palette, typeface } = campaign.look;
  return (
    <section className="wall-idea" data-away={isAway} data-tall={isTall} aria-label="The idea" style={{ left: at.x, top: at.y, width: at.w, height: at.h }}>
      <img className="wall-before" src={campaign.product.photo} alt="The photo it was made from" />
      <span className="wall-aa" style={{ fontFamily: familyOf(typeface) }} aria-hidden="true">
        Aa
      </span>
      <div>
        <p>{campaign.idea}</p>
        <small>{campaign.tone}</small>
      </div>
      <span className="wall-colours" aria-hidden="true">
        {(['paper', 'ink', 'accent', 'pop'] as const).map((part) => (
          <i key={part} style={{ background: palette[part] }} />
        ))}
      </span>
    </section>
  );
}

export function createWallResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'campaign-wall' ? WallView : undefined);
}
