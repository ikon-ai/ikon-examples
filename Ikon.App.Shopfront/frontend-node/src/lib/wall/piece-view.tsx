import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type Campaign, type PieceId, PIECES, type Rect, type Slot } from './campaign';
import { draw, type Drawn, FILM_SECONDS, STILL } from './draw';
import { type Loaded, loadCampaign } from './pictures';
import { cssType, type Placed } from './type';

export interface Mark {
  id: PieceId;
  picks: number;
  isMine: boolean;
  notes: number;
}

interface Props {
  id: PieceId;
  campaign: Campaign | null;
  at: Rect;
  /** Pixels of the screen for each unit of the wall. */
  density: number;
  isIn: boolean;
  isOpen: boolean;
  canEdit: boolean;
  isStill: boolean;
  mark?: Mark;
  longest: Partial<Record<Slot, number>>;
  onOpen: (id: PieceId) => void;
  onRewrite: (slot: Slot, text: string) => void;
  onDrawn?: (drawn: Drawn) => void;
}

/** One piece on the wall. Its words are buttons, and a tap on one opens a field in the same place and type. */
export function PieceView({ id, campaign, at, density, isIn, isOpen, canEdit, isStill, mark, longest, onOpen, onRewrite, onDrawn }: Props) {
  const { name, w } = PIECES[id];
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const ghostRef = useRef<HTMLCanvasElement>(null);
  const beforeRef = useRef<Campaign | null>(null);
  const [ready, setReady] = useState<{ campaign: Campaign; loaded: Loaded } | null>(null);
  const [drawn, setDrawn] = useState<Drawn | null>(null);
  const [editing, setEditing] = useState<Slot | null>(null);
  const scale = at.w / w;
  const wide = Math.min(w, Math.max(64, Math.round((at.w * density) / 16) * 16));
  const isMoving = id === 'Film' && !isStill && !editing && isIn;

  useEffect(() => {
    if (!campaign) return;
    let isGone = false;
    loadCampaign(campaign, false).then(
      (loaded) => !isGone && setReady({ campaign, loaded }),
      (error: unknown) => console.warn(`${id} was not drawn`, error),
    );
    return () => {
      isGone = true;
    };
  }, [campaign, id]);

  useEffect(() => {
    const canvas = canvasRef.current;
    const ghost = ghostRef.current;
    if (!canvas || !ghost || !ready) return;
    const isNew = beforeRef.current !== null && beforeRef.current !== ready.campaign;
    if (isNew && canvas.width > 1) {
      // What was there fades away over the new drawing
      ghost.width = canvas.width;
      ghost.height = canvas.height;
      ghost.getContext('2d')?.drawImage(canvas, 0, 0);
      ghost.getAnimations().forEach((a) => a.cancel());
      ghost.animate([{ opacity: 1 }, { opacity: 0 }], { duration: isStill ? 0 : 700, easing: 'ease-in-out', fill: 'forwards' });
    }
    beforeRef.current = ready.campaign;
    canvas.width = wide;
    canvas.height = Math.round((wide * PIECES[id].h) / w);
    const ctx = canvas.getContext('2d')!;
    const paint = (time: number) => {
      ctx.setTransform(wide / w, 0, 0, wide / w, 0, 0);
      return draw(ctx, id, ready.campaign, ready.loaded, time);
    };
    const still = paint(STILL);
    setDrawn(still);
    onDrawn?.(still);
    if (!isMoving) return;
    let frame = 0;
    const start = performance.now();
    const step = (now: number) => {
      paint(((now - start) / 1000) % FILM_SECONDS);
      frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [ready, wide, id, w, isMoving, isStill, onDrawn]);

  const edit = useCallback(
    (slot: Slot) => {
      onOpen(id);
      setEditing(slot);
    },
    [id, onOpen],
  );
  const done = useCallback(
    (slot: Slot, text: string | null) => {
      setEditing(null);
      if (text !== null) onRewrite(slot, text);
    },
    [onRewrite],
  );

  const texts = useMemo(() => drawn?.texts ?? [], [drawn]);
  const placed = texts.find((t) => t.slot === editing);
  return (
    <figure className="wall-piece" data-in={isIn && ready !== null} data-open={isOpen} style={{ left: at.x, top: at.y, width: at.w, height: at.h }}>
      <canvas ref={canvasRef} aria-hidden="true" width={1} height={1} />
      <canvas ref={ghostRef} aria-hidden="true" width={1} height={1} className="wall-ghost" />
      {campaign && canEdit && <button type="button" className="wall-open" aria-label={`Open: ${name}`} aria-pressed={isOpen} onClick={() => onOpen(id)} />}
      {canEdit && !isMoving && texts.map((t) => <button key={t.slot} type="button" className="wall-words" aria-label={`Rewrite: ${campaign?.words[t.slot] ?? ''}`} title="Rewrite" style={spot(t, scale)} onClick={() => edit(t.slot)} hidden={editing === t.slot} />)}
      {campaign && placed && editing && <Field key={editing} campaign={campaign} placed={placed} scale={scale} most={longest[editing] ?? 80} room={at} onDone={(text) => done(editing, text)} />}
      {mark && (mark.picks > 0 || mark.notes > 0) && !isOpen && (
        <figcaption className="wall-mark">
          {mark.picks > 0 && (
            <span data-mine={mark.isMine}>
              <svg viewBox="0 0 24 24" aria-label="Favourites">
                <path d="M12 21s-7.5-4.6-9.7-9C.6 8.3 2.7 4.5 6.3 4.5c2.3 0 4.2 1.3 5.7 3.4 1.5-2.1 3.4-3.4 5.7-3.4 3.6 0 5.7 3.8 4 7.5-2.2 4.4-9.7 9-9.7 9z" />
              </svg>
              {mark.picks}
            </span>
          )}
          {mark.notes > 0 && (
            <span>
              <svg viewBox="0 0 24 24" aria-label="Comments">
                <path d="M4 4h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-8l-5 4v-4H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z" />
              </svg>
              {mark.notes}
            </span>
          )}
        </figcaption>
      )}
    </figure>
  );
}

const spot = (rect: Rect, scale: number) => ({ left: rect.x * scale - 6, top: rect.y * scale - 4, width: rect.w * scale + 12, height: rect.h * scale + 8 });

function Field({ campaign, placed, scale, most, room, onDone }: { campaign: Campaign; placed: Placed; scale: number; most: number; room: Rect; onDone: (text: string | null) => void }) {
  const ref = useRef<HTMLTextAreaElement>(null);
  const isLeavingRef = useRef(false);
  useEffect(() => {
    ref.current?.focus({ preventScroll: true });
    ref.current?.select();
  }, []);

  const leave = (text: string | null) => {
    if (isLeavingRef.current) return;
    isLeavingRef.current = true;
    onDone(text);
  };
  const type = cssType(placed.face, placed.size * scale);
  const width = Math.min(room.w - 24, Math.max(placed.w * scale + 40, room.w * 0.5));
  const middle = (placed.x + placed.w / 2) * scale;
  const left = Math.min(room.w - width - 12, Math.max(12, middle - width / 2));
  const { paper, ink } = campaign.look.palette;
  return (
    <textarea
      ref={ref}
      className="wall-field"
      aria-label="New words"
      defaultValue={campaign.words[placed.slot] ?? ''}
      maxLength={most}
      rows={Math.max(1, Math.round((placed.h * scale) / (type.fontSize * type.lineHeight)))}
      style={{ ...type, left, top: placed.y * scale - 10, width, background: paper, color: ink, textAlign: placed.x * scale > room.w * 0.08 ? 'center' : 'left' }}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (event.key === 'Enter' && !event.nativeEvent.isComposing) {
          event.preventDefault();
          leave(event.currentTarget.value);
        } else if (event.key === 'Escape') leave(null);
      }}
      onBlur={(event) => leave(event.currentTarget.value)}
    />
  );
}
