import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { Icon } from './icons';
import { HAND, handAt, Overlay } from './overlay';
import type { Rect } from './practice';
import { pictureInPicture } from './screen';
import type { Session } from './session';

const WIDTH = 380;
const HEIGHT = 440;
const EVERY = 200;

/** Opens the window that stays on top of other programs. The browser allows it only right after a press. */
export async function openSmallWindow(): Promise<Window | null> {
  try {
    const small = await pictureInPicture()!.requestWindow({ width: WIDTH, height: HEIGHT });
    for (const sheet of document.querySelectorAll('style, link[rel="stylesheet"]')) {
      const copy = sheet.cloneNode(true) as HTMLStyleElement | HTMLLinkElement;
      if (copy instanceof HTMLLinkElement) copy.href = (sheet as HTMLLinkElement).href;
      small.document.head.append(copy);
    }
    small.document.title = 'Pointer';
    small.document.body.className = 'pointer-small-body';
    return small;
  } catch {
    // Too long after the press. The button on the page opens it
    return null;
  }
}

/** The part of the screen around the place, larger than it is. Without a place, the whole screen. */
export function pieceOf(session: Session, w: number, h: number): { from: Rect; target: Rect | null } {
  const [sw, sh] = session.size();
  const at = session.target();
  if (!at || sw === 0) {
    const scale = Math.max(sw / w, sh / h) || 1;
    return { from: { x: (sw - w * scale) / 2, y: (sh - h * scale) / 2, w: w * scale, h: h * scale }, target: null };
  }
  const [tw, th] = [(at.right - at.left) * sw, (at.bottom - at.top) * sh];
  const cut = Math.min(sw, Math.max(tw * 1.7, (th * 2.4 * w) / h, Math.min(sw * 0.26, 520)));
  const [fw, fh] = [cut, (cut * h) / w];
  const x = Math.max(0, Math.min(sw - fw, at.left * sw + tw / 2 - fw * 0.42));
  const y = Math.max(0, Math.min(Math.max(0, sh - fh), at.top * sh + th / 2 - fh * 0.4));
  const scale = w / fw;
  return { from: { x, y, w: fw, h: fh }, target: { x: (at.left * sw - x) * scale, y: (at.top * sh - y) * scale, w: tw * scale, h: th * scale } };
}

export function paintPiece(ctx: CanvasRenderingContext2D, session: Session, from: Rect, w: number, h: number) {
  const source = session.current();
  ctx.fillStyle = '#E4ECD6';
  ctx.fillRect(0, 0, w, h);
  if (!source) return;
  ctx.drawImage(source, from.x, from.y, from.w, from.h, 0, 0, w, h);
  const [sw, sh] = session.size();
  const scale = w / from.w;
  ctx.fillStyle = '#8C8A92';
  for (const c of session.allCovers()) ctx.fillRect((c.left * sw - from.x) * scale, (c.top * sh - from.y) * scale, (c.right - c.left) * sw * scale, (c.bottom - c.top) * sh * scale);
}

interface SmallProps {
  session: Session;
  small: Window;
  onAsk(words: string): void;
}

function Small({ session, small, onAsk }: SmallProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const [size, setSize] = useState<[number, number]>([WIDTH, 230]);
  const [isTalking, setIsTalking] = useState(false);
  const [words, setWords] = useState('');
  const show = session.show;
  const { target } = pieceOf(session, size[0], size[1]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    const paint = () => {
      const [w, h] = [canvas.clientWidth, canvas.clientHeight];
      if (w === 0 || h === 0) return;
      const dots = small.devicePixelRatio;
      if (canvas.width !== Math.round(w * dots) || canvas.height !== Math.round(h * dots)) {
        [canvas.width, canvas.height] = [Math.round(w * dots), Math.round(h * dots)];
        setSize([w, h]);
      }
      const ctx = canvas.getContext('2d')!;
      ctx.setTransform(dots, 0, 0, dots, 0, 0);
      paintPiece(ctx, session, pieceOf(session, w, h).from, w, h);
    };
    paint();
    // This window is always seen, so its clock keeps running when the page behind it is hidden
    const timer = small.setInterval(paint, EVERY);
    return () => small.clearInterval(timer);
  }, [session, small]);

  // The microphone must not stay on when the window is closed while somebody talks
  useEffect(() => {
    if (!isTalking) return;
    return () => session.act('talked');
  }, [isTalking, session]);

  const talk = () => {
    if (!isTalking) session.act('talk');
    setIsTalking(!isTalking);
  };
  const say = session.isPaused ? 'Paused. Nothing is sent.' : show?.Phase === 'looking' ? 'Looking' : show ? `${show.Praise} ${show.Say}`.trim() : '';

  return (
    <div className="pointer-small">
      <div className="pointer-small-piece">
        <canvas ref={canvasRef} />
        <Overlay target={target} w={size[0]} h={size[1]} step={`${show?.Run}-${show?.Number}`} isRisky={show?.IsRisky === true} bubble={null} />
      </div>
      <p className="pointer-small-say" aria-live="polite">{say || 'Ask how to do something'}</p>
      <Choices session={session} />
      <form
        onSubmit={(e) => {
          e.preventDefault();
          if (words.trim() !== '') onAsk(words);
          setWords('');
        }}
      >
        <input value={words} onChange={(e) => setWords(e.target.value)} placeholder={isTalking ? 'Listening' : 'Ask'} aria-label="Ask how to do something" />
        <button type="button" className={`pointer-round ${isTalking ? 'is-on' : ''}`} aria-label={isTalking ? 'Send what I said' : 'Talk'} aria-pressed={isTalking} onClick={talk}>
          <Icon name={isTalking ? 'stop' : 'mic'} />
        </button>
        <button type="button" className="pointer-round" aria-label={session.isPaused ? 'Go on' : 'Pause'} onClick={() => session.pause(!session.isPaused)}>
          <Icon name={session.isPaused ? 'play' : 'pause'} />
        </button>
      </form>
    </div>
  );
}

/** What the person can answer to a step. */
export function Choices({ session }: { session: Session }) {
  const show = session.show;
  if (!show || show.Target !== '' || session.isPaused) return null;
  switch (show.Phase) {
    case 'pointing':
      return (
        <div className="pointer-choices">
          {session.source !== 'picture' && <button type="button" className="pointer-strong" onClick={() => session.act('next')}>Next</button>}
          <button type="button" onClick={() => session.act('lost')}>Not there</button>
        </div>
      );
    case 'careful':
      return (
        <div className="pointer-choices">
          <button type="button" className="pointer-strong" onClick={() => session.act('stop')}>Leave it</button>
          <button type="button" onClick={() => session.act('show')}>Show me where</button>
        </div>
      );
    case 'unsure':
    case 'trouble':
      // The same picture would give the same answer. After a failure it is worth trying
      return show.Phase === 'unsure' && session.source === 'picture' ? null : (
        <div className="pointer-choices">
          <button type="button" className="pointer-strong" onClick={() => session.act('again')}>Look again</button>
        </div>
      );
    default:
      return null;
  }
}

export function SmallWindow(props: SmallProps) {
  return createPortal(<Small {...props} />, props.small.document.body);
}

/** For browsers whose small window can only play a video: the piece, the ring and the words are painted into one. */
export async function openSmallPicture(session: Session): Promise<() => void> {
  const canvas = document.createElement('canvas');
  [canvas.width, canvas.height] = [640, 480];
  const ctx = canvas.getContext('2d')!;
  const paint = () => {
    const { from, target } = pieceOf(session, 640, 360);
    paintPiece(ctx, session, from, 640, 360);
    if (target) {
      const at = handAt(target, 640, 360);
      ctx.strokeStyle = '#F2541B';
      ctx.lineWidth = 6;
      ctx.strokeRect(target.x - 8, target.y - 8, target.w + 16, target.h + 16);
      ctx.fillStyle = '#F2541B';
      ctx.beginPath();
      ctx.moveTo(at.x, at.y);
      ctx.lineTo(at.x + (at.isLeft ? -1 : 1) * HAND.w * 0.2, at.y + (at.isUp ? -1 : 1) * HAND.h * 0.6);
      ctx.lineTo(at.x + (at.isLeft ? -1 : 1) * HAND.w * 0.6, at.y + (at.isUp ? -1 : 1) * HAND.h * 0.25);
      ctx.fill();
    }
    ctx.fillStyle = '#fff';
    ctx.fillRect(0, 360, 640, 120);
    ctx.fillStyle = '#1C2B1E';
    ctx.font = '600 26px Lexend, sans-serif';
    let [line, y] = ['', 402];
    for (const word of (session.show ? `${session.show.Praise} ${session.show.Say}` : '').trim().split(' ')) {
      if (ctx.measureText(`${line} ${word}`).width > 600) {
        ctx.fillText(line, 20, y);
        [line, y] = [word, y + 36];
      } else line = `${line} ${word}`.trim();
    }
    ctx.fillText(line, 20, y);
  };
  paint();
  const timer = window.setInterval(paint, 300);
  const video = document.createElement('video');
  video.muted = true;
  video.srcObject = canvas.captureStream(5);
  const close = () => {
    window.clearInterval(timer);
    video.srcObject = null;
  };
  video.addEventListener('leavepictureinpicture', close, { once: true });
  try {
    await video.play();
    await video.requestPictureInPicture();
  } catch (e) {
    close();
    throw e;
  }
  return close;
}
