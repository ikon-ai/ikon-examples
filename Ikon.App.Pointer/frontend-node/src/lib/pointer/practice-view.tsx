import { type CSSProperties, useEffect, useRef, useState } from 'react';
import { type Control, drag, draw, layout, press } from './practice';
import type { Session } from './session';

/** The practice program: its picture on a canvas, with real buttons over it for the keyboard, for screen readers and for touch. */
export function PracticeView({ session, w, h, version }: { session: Session; w: number; h: number; version: number }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const [photo, setPhoto] = useState<HTMLImageElement | null>(null);

  useEffect(() => {
    const image = new Image();
    image.src = '/sea.jpg';
    let isHere = true;
    void Promise.all([image.decode(), document.fonts.load('600 15px Lexend')]).then(() => isHere && setPhoto(image));
    return () => {
      isHere = false;
    };
  }, []);

  useEffect(() => {
    const canvas = canvasRef.current!;
    const dots = Math.min(2, window.devicePixelRatio);
    [canvas.width, canvas.height] = [Math.round(w * dots), Math.round(h * dots)];
    const ctx = canvas.getContext('2d')!;
    ctx.scale(dots, dots);
    draw(ctx, photo, session.practice, w, h);
    session.practiceCanvas = canvas;
    session.practiceSize = [w, h];
    return () => {
      session.practiceCanvas = null;
    };
  }, [session, w, h, photo, version]);

  return (
    <div className="pointer-program" role="group" aria-label="Practice photo program">
      <canvas ref={canvasRef} aria-hidden />
      {layout(session.practice, w, h).controls.map((c) => {
        const place = { left: c.x, top: c.y, width: c.w, height: c.h };
        return c.range ? (
          <Dial key={c.id} session={session} control={c} place={place} />
        ) : (
          <button
            key={c.id}
            type="button"
            aria-label={c.label}
            title={c.label}
            style={place}
            onClick={() => {
              session.setPractice(press(session.practice, c.id));
              session.tellPractice();
            }}
          />
        );
      })}
    </div>
  );
}

/** A range that is dragged from anywhere on it, by as much as the hand moves. */
function Dial({ session, control, place }: { session: Session; control: Control; place: CSSProperties }) {
  const fromRef = useRef<{ x: number; value: number } | null>(null);
  const { min, max, step, value } = control.range!;
  const set = (next: number) => session.setPractice(drag(session.practice, control.id, Math.max(min, Math.min(max, next))));
  const letGo = () => {
    if (fromRef.current) session.tellPractice();
    fromRef.current = null;
  };
  return (
    <div
      className="pointer-dial"
      style={place}
      onPointerDown={(e) => {
        e.preventDefault();
        e.currentTarget.setPointerCapture(e.pointerId);
        e.currentTarget.querySelector('input')!.focus({ preventScroll: true });
        fromRef.current = { x: e.clientX, value };
      }}
      onPointerMove={(e) => {
        const from = fromRef.current;
        if (from) set(Math.round((from.value + ((e.clientX - from.x) / control.w) * (max - min)) / step) * step);
      }}
      onPointerUp={letGo}
      onPointerCancel={letGo}
    >
      <input type="range" aria-label={control.label} min={min} max={max} step={step} value={value} onChange={(e) => set(Number(e.target.value))} onKeyUp={() => session.tellPractice()} />
    </div>
  );
}
