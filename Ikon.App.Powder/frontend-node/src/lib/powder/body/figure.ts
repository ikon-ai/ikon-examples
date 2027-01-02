import type { PosePoint } from '../rules/steering';

const LIMBS = [[11, 13, 15], [12, 14, 16], [23, 25, 27], [24, 26, 28]];

/** Draws what the camera sees as a small figure, the way a mirror would show it. */
export function drawFigure(canvas: HTMLCanvasElement, points: PosePoint[] | null, aspect: number, color: string, isReady: boolean) {
  const pen = canvas.getContext('2d')!;
  const { width, height } = canvas;
  pen.clearRect(0, 0, width, height);
  if (!points) return;
  const wide = Math.min(width, height * aspect);
  const high = wide / aspect;
  const at = (i: number): [number, number] => [width / 2 + (0.5 - points[i].x) * wide, (height - high) / 2 + points[i].y * high];
  const sees = (i: number) => (points[i].visibility ?? 1) > 0.4;
  const [lx, ly] = at(11);
  const [rx, ry] = at(12);
  const shoulders = Math.hypot(lx - rx, ly - ry);
  const upper = Math.hypot((lx + rx) / 2 - (at(23)[0] + at(24)[0]) / 2, (ly + ry) / 2 - (at(23)[1] + at(24)[1]) / 2);
  const thick = Math.max(4, upper * 0.24);
  pen.globalAlpha = isReady ? 1 : 0.65;
  pen.strokeStyle = pen.fillStyle = color;
  pen.lineCap = pen.lineJoin = 'round';
  for (const limb of LIMBS) {
    const seen = limb.filter(sees);
    if (seen.length < 2) continue;
    pen.lineWidth = thick * 0.8;
    pen.beginPath();
    seen.forEach((i, k) => (k === 0 ? pen.moveTo(...at(i)) : pen.lineTo(...at(i))));
    pen.stroke();
  }
  if ([11, 12, 23, 24].every(sees)) {
    pen.lineWidth = thick * 1.2;
    pen.beginPath();
    [11, 12, 24, 23].forEach((i, k) => (k === 0 ? pen.moveTo(...at(i)) : pen.lineTo(...at(i))));
    pen.closePath();
    pen.stroke();
    pen.fill();
  }
  if (sees(0)) {
    const [x, y] = at(0);
    pen.beginPath();
    pen.arc(x, y - thick * 0.2, Math.max(thick * 0.95, shoulders * 0.3), 0, Math.PI * 2);
    pen.fill();
  }
  pen.globalAlpha = 1;
}
