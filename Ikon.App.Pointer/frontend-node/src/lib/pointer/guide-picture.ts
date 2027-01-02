import { CUFF, GLOVE } from './hand';
import { ringPath } from './overlay';
import type { Share } from './watch';

/** The picture of one step in a guide: the part of the screen around the place, with the ring and the hand drawn on it. */
export interface StepPicture {
  say: string;
  url: string;
  jpeg(): Uint8Array<ArrayBuffer>;
}

const WIDTH = 1000;
const HEIGHT = 600;
// So much of the screen's width shows, at least
const LEAST_WIDTH = 0.5;

export function pictureOfStep(picture: HTMLCanvasElement, at: Share, say: string): StepPicture {
  const cut = Math.min(picture.width, Math.max(picture.width * LEAST_WIDTH, (at.right - at.left) * picture.width * 1.5, 420));
  const [w, h] = [cut, Math.min(picture.height, (cut * HEIGHT) / WIDTH)];
  const middle = [((at.left + at.right) / 2) * picture.width, ((at.top + at.bottom) / 2) * picture.height];
  const x = Math.max(0, Math.min(picture.width - w, middle[0] - w / 2));
  const y = Math.max(0, Math.min(picture.height - h, middle[1] - h / 2));
  const canvas = document.createElement('canvas');
  const scale = WIDTH / w;
  [canvas.width, canvas.height] = [WIDTH, Math.round(h * scale)];
  const ctx = canvas.getContext('2d')!;
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(picture, x, y, w, h, 0, 0, canvas.width, canvas.height);

  const box = { x: (at.left * picture.width - x) * scale, y: (at.top * picture.height - y) * scale, w: (at.right - at.left) * picture.width * scale, h: (at.bottom - at.top) * picture.height * scale };
  const ring = new Path2D(ringPath(box));
  ctx.lineCap = ctx.lineJoin = 'round';
  ctx.strokeStyle = '#fff';
  ctx.lineWidth = 12;
  ctx.stroke(ring);
  ctx.strokeStyle = '#F2541B';
  ctx.lineWidth = 6;
  ctx.stroke(ring);

  const [tipX, tipY] = [box.x + box.w / 2 + Math.min(box.w * 0.36, 60), box.y + box.h / 2 + Math.min(box.h * 0.36, 24)];
  const [turnX, turnY] = [tipX + 100 > canvas.width ? -1 : 1, tipY + 120 > canvas.height ? -1 : 1];
  ctx.save();
  ctx.translate(tipX, tipY);
  ctx.scale(turnX, turnY);
  ctx.translate(-10, -10);
  ctx.translate(50, 60);
  ctx.rotate((-24 * Math.PI) / 180);
  ctx.translate(-50, -60);
  for (const [path, fill] of [[GLOVE, '#F2541B'], [CUFF, '#FFE9C9']]) {
    const shape = new Path2D(path);
    ctx.strokeStyle = '#fff';
    ctx.lineWidth = 8;
    ctx.stroke(shape);
    ctx.fillStyle = fill;
    ctx.fill(shape);
  }
  ctx.restore();

  const url = canvas.toDataURL('image/jpeg', 0.85);
  return { say, url, jpeg: () => Uint8Array.from(atob(url.slice(url.indexOf(',') + 1)), (c) => c.charCodeAt(0)) };
}
