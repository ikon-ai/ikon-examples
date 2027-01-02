import type { Pen } from '../card';

type Ctx = CanvasRenderingContext2D;

/** The shape of each pen, standing on its tip at 0, 0 and pointing up. Lengths are in units of the paper. */
const BODIES: Record<Pen, { wide: number; tip: number; body: string; ring: string }> = {
  ink: { wide: 15, tip: 26, body: '#2B1B66', ring: '#F2C35A' },
  ballpoint: { wide: 11, tip: 16, body: '#FFFDF9', ring: '#9AA0AE' },
  felt: { wide: 20, tip: 13, body: '', ring: '#FFFDF9' },
  crayon: { wide: 18, tip: 20, body: '', ring: '#2B1B66' },
  gold: { wide: 16, tip: 15, body: '#1F1838', ring: '#F2C35A' },
};

/** Draws a pen as it stands in the tray, or as somebody holds it. */
export function drawPen(ctx: Ctx, pen: Pen, color: string, long: number) {
  const { wide, tip, body, ring } = BODIES[pen];
  const w = wide / 2;
  const fill = body || color;
  ctx.lineJoin = 'round';

  // The tip has the color that it writes
  ctx.fillStyle = pen === 'ink' ? '#F2C35A' : pen === 'gold' ? '#E3B54C' : color;
  ctx.beginPath();
  ctx.moveTo(-1.2, -1);
  ctx.lineTo(1.2, -1);
  ctx.lineTo(w * 0.7, -tip);
  ctx.lineTo(-w * 0.7, -tip);
  ctx.closePath();
  ctx.fill();
  if (pen === 'ink') {
    ctx.strokeStyle = '#7A5514';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(0, -2);
    ctx.lineTo(0, -tip * 0.6);
    ctx.stroke();
  }

  ctx.fillStyle = fill;
  ctx.beginPath();
  ctx.moveTo(-w * 0.72, -tip);
  ctx.lineTo(w * 0.72, -tip);
  ctx.lineTo(w, -tip - 14);
  ctx.lineTo(w, -long + 5);
  ctx.quadraticCurveTo(w, -long, w - 4, -long);
  ctx.lineTo(-w + 4, -long);
  ctx.quadraticCurveTo(-w, -long, -w, -long + 5);
  ctx.lineTo(-w, -tip - 14);
  ctx.closePath();
  ctx.fill();

  ctx.fillStyle = ring;
  if (pen === 'crayon') {
    ctx.fillRect(-w, -tip - 26, wide, 3);
    ctx.fillRect(-w, -tip - 33, wide, 2);
  } else ctx.fillRect(-w, -tip - 20, wide, 5);
  if (pen !== 'ink' && pen !== 'gold' && pen !== 'crayon') {
    ctx.fillStyle = color;
    ctx.fillRect(-w, -long + 12, wide, 12);
  }

  // Light from the left, shade on the right
  ctx.fillStyle = 'rgba(255, 255, 255, 0.35)';
  ctx.fillRect(-w * 0.6, -long + 4, wide * 0.14, long - tip - 20);
  ctx.fillStyle = 'rgba(20, 8, 50, 0.16)';
  ctx.fillRect(w * 0.45, -long + 4, w * 0.55, long - tip - 18);
}

/** A pen that somebody else holds, with its shadow. */
export function drawPenAt(ctx: Ctx, pen: Pen, color: string, x: number, y: number) {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(0.62);
  ctx.shadowColor = 'rgba(43, 27, 102, 0.3)';
  ctx.shadowBlur = 8;
  ctx.shadowOffsetX = 7;
  ctx.shadowOffsetY = 7;
  drawPen(ctx, pen, color, 128);
  ctx.restore();
}
