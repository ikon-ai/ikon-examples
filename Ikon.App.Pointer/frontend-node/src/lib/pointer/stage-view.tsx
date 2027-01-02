import './pointer.css';

import { memo, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Glove } from './hand';
import { Icon } from './icons';
import { Overlay } from './overlay';
import { GuidePanel, PrivacyPanel, SentPanel } from './panels';
import type { Rect } from './practice';
import { PracticeView } from './practice-view';
import { meansOf } from './screen';
import { Session } from './session';
import { Choices, SmallWindow, openSmallPicture, openSmallWindow } from './small-window';

type Panel = 'sent' | 'privacy' | 'guide' | null;

const Stage = memo(function Stage({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const isFriend = node?.props['isFriend'] === true;
  const { client } = context;
  const [session, setSession] = useState<Session | null>(null);

  useEffect(() => {
    if (!client) return;
    const made = new Session(client, isFriend);
    // eslint-disable-next-line @eslint-react/set-state-in-effect -- the session lives as long as the connection does
    setSession(made);
    return () => made.close();
  }, [client, isFriend]);

  return (
    <div className={`pointer-stage ${className ?? ''}`} role="group" aria-label={String(node?.props['content'] ?? '')}>
      {session && <Inside session={session} isFriend={isFriend} canSave={node?.props['canSave'] === true} askId={String(node?.props['onAskId'] ?? '')} ask={(id, words) => context.dispatchAction(id, words)} />}
    </div>
  );
});

interface InsideProps {
  session: Session;
  isFriend: boolean;
  canSave: boolean;
  askId: string;
  ask(id: string, words: string): void;
}

function Inside({ session, isFriend, canSave, askId, ask }: InsideProps) {
  const version = useSyncExternalStore(session.subscribe, session.snapshot);
  const roomRef = useRef<HTMLDivElement>(null);
  const filesRef = useRef<HTMLInputElement>(null);
  const [room, setRoom] = useState<[number, number]>([0, 0]);
  const [small, setSmall] = useState<Window | null>(null);
  const [panel, setPanel] = useState<Panel>(null);
  const [isCovering, setIsCovering] = useState(false);
  const [means] = useState(meansOf);
  const wantsSmallRef = useRef(true);

  useEffect(() => {
    const element = roomRef.current!;
    const measure = new ResizeObserver(() => setRoom([element.clientWidth, element.clientHeight]));
    measure.observe(element);
    return () => measure.disconnect();
  }, []);

  const openSmall = async () => {
    if (means.small === 'picture') {
      try {
        await openSmallPicture(session);
      } catch {
        session.problem = 'This browser would not open a small window.';
        session.changed();
      }
      return;
    }
    const opened = await openSmallWindow();
    if (!opened) return;
    session.small = opened;
    opened.addEventListener('pagehide', () => {
      session.small = null;
      setSmall(null);
    });
    setSmall(opened);
  };

  // The window can only open right after a press, so the first press after sharing opens it: normally that is "Ask"
  const isSharing = session.source === 'screen';
  useEffect(() => {
    if (!isSharing || small || means.small !== 'window') return;
    const open = (e: Event) => {
      if (!wantsSmallRef.current || !(e.target instanceof Element) || e.target.closest('.pointer-stage')) return;
      if (e instanceof KeyboardEvent && (e.key !== 'Enter' || e.shiftKey)) return;
      if (!(e instanceof KeyboardEvent) && !e.target.closest('button')) return;
      wantsSmallRef.current = false;
      void openSmall();
    };
    document.addEventListener('click', open, true);
    document.addEventListener('keydown', open, true);
    return () => {
      document.removeEventListener('click', open, true);
      document.removeEventListener('keydown', open, true);
    };
  });

  useEffect(() => {
    if (!isSharing) small?.close();
  }, [isSharing, small]);

  const share = async () => {
    setPanel(null);
    wantsSmallRef.current = true;
    await session.share();
  };

  const show = session.show;
  const [w, h] = room;
  const picture = placeOf(session, w, h);
  const at = session.target();
  const target: Rect | null = at ? { x: picture.x + at.left * picture.w, y: picture.y + at.top * picture.h, w: (at.right - at.left) * picture.w, h: (at.bottom - at.top) * picture.h } : null;
  const isAway = show?.Phase === 'away';

  return (
    <>
      <div ref={roomRef} className="pointer-room">
        {w > 0 && (
          <>
            <div className={`pointer-picture is-${isFriend ? 'friend' : session.source}`} style={{ left: picture.x, top: picture.y, width: picture.w, height: picture.h }}
              onClick={(e) => {
                if (!isFriend) return;
                const r = e.currentTarget.getBoundingClientRect();
                session.pointAt((e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height);
              }}>
              {isFriend ? (
                session.view && !isAway && <FriendPicture url={session.view.url} onSize={() => session.changed()} />
              ) : session.source === 'practice' ? (
                <PracticeView session={session} w={picture.w} h={picture.h} version={version} />
              ) : (
                <Live session={session} />
              )}
              {!isFriend && session.source !== 'practice' && <Covers session={session} isCovering={isCovering} onDone={() => setIsCovering(false)} />}
            </div>
            <Overlay target={isAway ? null : target} w={w} h={h} step={`${show?.Run}-${show?.Number}-${show?.Target}`} isRisky={show?.IsRisky === true} bubble={bubbleOf()} />
            {session.spot && (
              <div key={session.spot.id} className="pointer-spot" style={{ left: picture.x + session.spot.x * picture.w, top: picture.y + session.spot.y * picture.h }}>
                <Glove isFriend />
                <span>{session.spot.who}</span>
              </div>
            )}
          </>
        )}
      </div>

      {!isFriend && (
        <div className="pointer-bar">
          {session.problem !== '' && <p className="pointer-problem" role="alert">{session.problem}</p>}
          {session.shots.length > 0 && (
            <button type="button" className="pointer-sent" onClick={() => setPanel(panel === 'sent' ? null : 'sent')} aria-label={`See the ${session.sent} sent pictures`}>
              <img src={session.shots[0].url} alt="" />
              <span>{session.sent === 1 ? '1 picture sent' : `${session.sent} pictures sent`}</span>
            </button>
          )}
          {session.source === 'practice' ? (
            <>
              <button type="button" className="pointer-quiet" aria-label="What is sent" onClick={() => setPanel(panel === 'privacy' ? null : 'privacy')}><Icon name="shield" /><span className="pointer-wide">What is sent</span></button>
              {means.canShare && show?.Phase !== 'finished' && <button type="button" className="pointer-main" onClick={() => void share()}><Icon name="screen" />Share my screen</button>}
              <button type="button" className={means.canShare ? 'pointer-quiet' : 'pointer-main'} aria-label="Use a screenshot" onClick={() => filesRef.current!.click()}><Icon name="picture" />{means.canShare ? <span className="pointer-wide">Use a screenshot</span> : 'Use a screenshot'}</button>
            </>
          ) : (
            <>
              <button type="button" className={isCovering ? 'pointer-quiet is-on' : 'pointer-quiet'} aria-pressed={isCovering} onClick={() => setIsCovering(!isCovering)}><Icon name="cover" />Cover</button>
              {isSharing && means.small !== 'none' && !small && <button type="button" className="pointer-quiet" onClick={() => void openSmall()}><Icon name="window" />Small window</button>}
              {session.source === 'picture' && <button type="button" className={session.isGoing() ? 'pointer-main' : 'pointer-quiet'} onClick={() => filesRef.current!.click()}><Icon name="picture" />{session.isGoing() ? 'Next screenshot' : 'Another screenshot'}</button>}
              {isSharing && <button type="button" className={session.isPaused ? 'pointer-main' : 'pointer-quiet'} onClick={() => session.pause(!session.isPaused)}><Icon name={session.isPaused ? 'play' : 'pause'} />{session.isPaused ? 'Go on' : 'Pause'}</button>}
              <button type="button" className="pointer-quiet" onClick={() => setPanel(panel === 'privacy' ? null : 'privacy')} aria-label="What is sent"><Icon name="shield" /></button>
              <button type="button" className="pointer-quiet" onClick={() => session.stop()}><Icon name="stop" />{isSharing ? 'Stop sharing' : 'Done'}</button>
            </>
          )}
          <input ref={filesRef} type="file" accept="image/*" hidden aria-label="Choose a screenshot"
            onChange={(e) => {
              const file = e.target.files?.[0];
              e.target.value = '';
              if (file) void session.open(file);
            }} />
        </div>
      )}

      {panel === 'sent' && <SentPanel session={session} onClose={() => setPanel(null)} />}
      {panel === 'privacy' && <PrivacyPanel means={means} onClose={() => setPanel(null)} />}
      {panel === 'guide' && <GuidePanel session={session} onClose={() => setPanel(null)} />}
      {small && <SmallWindow session={session} small={small} onAsk={(words) => ask(askId, words)} />}
    </>
  );

  function bubbleOf() {
    if (isAway) return <p>Your friend has left the page</p>;
    if (session.isPaused || show?.Phase === 'paused') return <p>{isFriend ? 'Paused' : 'Paused. Nothing is sent.'}</p>;
    if (isFriend && !session.view) return <p>Waiting for their screen</p>;
    if (!show || show.Phase === 'idle') return isSharing && !isFriend ? <p>Ask your question now. I don't look before you ask.</p> : null;
    if (show.Phase === 'looking') return <p className="pointer-looking">Looking<i /><i /><i /></p>;
    return (
      <>
        <p>
          {show.Praise !== '' && <b>{`${show.Praise} `}</b>}
          {show.Say}
        </p>
        {!isFriend && <Choices session={session} />}
        {!isFriend && show.Phase === 'finished' && (
          <div className="pointer-choices">
            {session.source === 'practice' && means.canShare && <button type="button" className="pointer-strong" onClick={() => void share()}>Share my screen</button>}
            {session.source === 'practice' && !means.canShare && <button type="button" className="pointer-strong" onClick={() => filesRef.current!.click()}>Use a screenshot</button>}
            {canSave && <button type="button" onClick={() => setPanel('guide')}>Make a guide</button>}
            {session.source === 'practice' && <button type="button" onClick={() => session.stop()}>Again</button>}
          </div>
        )}
      </>
    );
  }
}

/** The picture is as large as it can be. The practice program fills the whole stage. */
function placeOf(session: Session, w: number, h: number): Rect {
  const friend = document.querySelector<HTMLImageElement>('.pointer-friend-picture');
  const [pw, ph] = session.view && friend ? [friend.naturalWidth, friend.naturalHeight] : session.source === 'practice' ? [0, 0] : session.size();
  if (pw === 0 || ph === 0) return { x: 0, y: 0, w, h };
  const scale = Math.min(w / pw, h / ph);
  return { x: (w - pw * scale) / 2, y: (h - ph * scale) / 2, w: pw * scale, h: ph * scale };
}

function FriendPicture({ url, onSize }: { url: string; onSize(): void }) {
  return <img className="pointer-friend-picture" src={url} alt="Your friend's screen" draggable={false} onLoad={onSize} />;
}

/** The person's own screen or picture. It is shown here and goes nowhere from here. */
function Live({ session }: { session: Session }) {
  const holderRef = useRef<HTMLDivElement>(null);
  const shown = session.video ?? session.still;
  useEffect(() => {
    if (shown) holderRef.current!.replaceChildren(shown);
  }, [shown]);
  return <div ref={holderRef} className="pointer-live" />;
}

/** Areas that the person hides. They are painted over before anything leaves the computer. */
function Covers({ session, isCovering, onDone }: { session: Session; isCovering: boolean; onDone(): void }) {
  const [drawn, setDrawn] = useState<{ x: number; y: number; x1: number; y1: number } | null>(null);
  const at = (e: React.PointerEvent<HTMLElement>) => {
    const r = e.currentTarget.getBoundingClientRect();
    return [Math.max(0, Math.min(1, (e.clientX - r.left) / r.width)), Math.max(0, Math.min(1, (e.clientY - r.top) / r.height))];
  };
  const box = drawn && { left: Math.min(drawn.x, drawn.x1), top: Math.min(drawn.y, drawn.y1), right: Math.max(drawn.x, drawn.x1), bottom: Math.max(drawn.y, drawn.y1) };
  return (
    <div className={`pointer-covers ${isCovering ? 'is-covering' : ''}`}
      onPointerDown={(e) => {
        if (!isCovering || (e.target as Element).closest('button')) return;
        e.currentTarget.setPointerCapture(e.pointerId);
        const [x, y] = at(e);
        setDrawn({ x, y, x1: x, y1: y });
      }}
      onPointerMove={(e) => {
        const [x1, y1] = at(e);
        setDrawn((was) => was && { ...was, x1, y1 });
      }}
      onPointerCancel={() => setDrawn(null)}
      onPointerUp={() => {
        if (box && box.right - box.left > 0.005 && box.bottom - box.top > 0.005) {
          session.covers = [...session.covers, box];
          session.changed();
          onDone();
        }
        setDrawn(null);
      }}>
      {isCovering && !drawn && <p>Drag over what nobody should see</p>}
      {[...session.covers, ...(box ? [box] : [])].map((c) => (
        <div key={`${c.left}-${c.top}`} className="pointer-cover" style={{ left: `${c.left * 100}%`, top: `${c.top * 100}%`, width: `${(c.right - c.left) * 100}%`, height: `${(c.bottom - c.top) * 100}%` }}>
          {c !== box && (
            <button type="button" aria-label="Uncover" onClick={() => {
              session.covers = session.covers.filter((other) => other !== c);
              session.changed();
            }}><Icon name="close" /></button>
          )}
        </div>
      ))}
    </div>
  );
}

export function createStageResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'pointer-stage' ? Stage : undefined);
}
