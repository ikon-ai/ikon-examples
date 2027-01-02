import './chalk.css';

import { memo, useEffect, useRef } from 'react';
import type { IkonUiComponentResolver, UiComponentRendererProps } from '@ikonai/sdk-react-ui';

/** Numbers that look random and are the same every time. */
function dice(seed: number) {
  let s = seed;
  return () => (s = (s * 16807) % 2147483647) / 2147483647;
}

/** Paving stones in the sun. */
function pave(canvas: HTMLCanvasElement) {
  const dots = Math.min(2, window.devicePixelRatio);
  const [w, h] = [canvas.clientWidth, canvas.clientHeight];
  if (w === 0 || h === 0) return;
  [canvas.width, canvas.height] = [w * dots, h * dots];
  const ctx = canvas.getContext('2d')!;
  const next = dice(11);
  const base = ctx.createLinearGradient(0, 0, w * dots, h * dots);
  base.addColorStop(0, '#6675AE');
  base.addColorStop(0.5, '#5463A0');
  base.addColorStop(1, '#434F87');
  ctx.fillStyle = base;
  ctx.fillRect(0, 0, canvas.width, canvas.height);
  ctx.scale(dots, dots);

  const stone = Math.max(300, Math.min(520, w / 2.6));
  for (let row = 0, y = -40; y < h; row++, y += stone * 0.72) {
    for (let x = -(row % 2) * stone * 0.5 - 60; x < w; x += stone) {
      ctx.fillStyle = `rgba(${next() > 0.5 ? '255, 240, 225' : '20, 24, 50'}, ${next() * 0.05})`;
      ctx.fillRect(x, y, stone, stone * 0.72);
      ctx.fillStyle = 'rgba(22, 26, 50, 0.34)';
      ctx.fillRect(x, y, 3, stone * 0.72);
      ctx.fillRect(x, y, stone, 3);
      ctx.fillStyle = 'rgba(255, 245, 230, 0.09)';
      ctx.fillRect(x + 3, y + 3, 1.5, stone * 0.72 - 3);
      ctx.fillRect(x + 3, y + 3, stone - 3, 1.5);
    }
  }
  for (let i = 0; i < (w * h) / 95; i++) {
    ctx.fillStyle = next() > 0.45 ? `rgba(255, 248, 238, ${next() * 0.16})` : `rgba(18, 22, 44, ${next() * 0.26})`;
    const size = 0.6 + next() * next() * 2.4;
    ctx.fillRect(next() * w, next() * h, size, size);
  }
  const sun = ctx.createRadialGradient(w * 0.16, 0, 0, w * 0.16, 0, Math.hypot(w, h) * 0.62);
  sun.addColorStop(0, 'rgba(255, 196, 150, 0.42)');
  sun.addColorStop(1, 'rgba(255, 196, 150, 0)');
  ctx.fillStyle = sun;
  ctx.fillRect(0, 0, w, h);
}

/** The shade of a tree that stands beside the page. */
function shade(canvas: HTMLCanvasElement) {
  [canvas.width, canvas.height] = [420, 420];
  const ctx = canvas.getContext('2d')!;
  const next = dice(29);
  ctx.fillStyle = '#1B2040';
  for (let i = 0; i < 150; i++) {
    const far = next() * next() * 330;
    const turn = Math.PI / 2 + next() * (Math.PI / 2);
    ctx.save();
    ctx.translate(420 + Math.cos(turn) * far, Math.sin(turn) * far);
    ctx.rotate(next() * Math.PI);
    ctx.beginPath();
    ctx.ellipse(0, 0, 13 + next() * 9, 5 + next() * 4, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();
  }
}

const Pavement = memo(function Pavement({ className }: UiComponentRendererProps) {
  const stoneRef = useRef<HTMLCanvasElement>(null);
  const shadeRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const stone = stoneRef.current!;
    shade(shadeRef.current!);
    const size = new ResizeObserver(() => pave(stone));
    size.observe(stone);
    return () => size.disconnect();
  }, []);

  return (
    <div className={`chalk-pavement ${className ?? ''}`} aria-hidden>
      <canvas ref={stoneRef} className="chalk-stone" />
      <canvas ref={shadeRef} className="chalk-shade" />
    </div>
  );
});

export function createPavementResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'chalk-pavement' ? Pavement : undefined);
}
