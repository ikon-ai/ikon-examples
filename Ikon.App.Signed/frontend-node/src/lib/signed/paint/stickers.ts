type Ctx = CanvasRenderingContext2D;

/** Each sticker is drawn in a box from -50 to 50. The outline is cut around it afterwards. */
interface Shape {
  name: string;
  draw: (g: Ctx) => void;
}

const path = (g: Ctx, d: string, fill: string, stroke = '', width = 0) => {
  const p = new Path2D(d);
  if (fill) {
    g.fillStyle = fill;
    g.fill(p);
  }
  if (stroke) {
    g.strokeStyle = stroke;
    g.lineWidth = width;
    g.lineCap = g.lineJoin = 'round';
    g.stroke(p);
  }
};
const dot = (g: Ctx, x: number, y: number, r: number, fill: string) => {
  g.fillStyle = fill;
  g.beginPath();
  g.arc(x, y, r, 0, Math.PI * 2);
  g.fill();
};
const face = (g: Ctx, y: number, gap = 11, color = '#3A1D2E') => {
  dot(g, -gap, y, 3, color);
  dot(g, gap, y, 3, color);
  path(g, `M${-gap * 0.55} ${y + 6}Q0 ${y + 13} ${gap * 0.55} ${y + 6}`, '', color, 2.6);
};
const petals = (g: Ctx, count: number, far: number, wide: number, long: number, fill: string) => {
  for (let i = 0; i < count; i++) {
    g.save();
    g.rotate((i / count) * Math.PI * 2);
    g.fillStyle = fill;
    g.beginPath();
    g.ellipse(0, -far, wide, long, 0, 0, Math.PI * 2);
    g.fill();
    g.restore();
  }
};

export const STICKERS: Shape[] = [
  { name: 'Heart', draw: (g) => { path(g, 'M0 42C-46 12-48-14-36-29C-24-43-6-38 0-22C6-38 24-43 36-29C48-14 46 12 0 42Z', '#E5392F'); path(g, 'M-28-20Q-24-29-15-28', '', '#FFB9A8', 5); } },
  { name: 'Star', draw: (g) => { path(g, 'M0-44L12-15L43-12L20 9L27 40L0 24L-27 40L-20 9L-43-12L-12-15Z', '#F7B51C', '#F7B51C', 8); face(g, -1); } },
  { name: 'Flower', draw: (g) => { petals(g, 8, 27, 11, 17, '#EE5C9A'); dot(g, 0, 0, 17, '#FFD24A'); face(g, -3, 6); } },
  { name: 'Sun', draw: (g) => { petals(g, 12, 38, 4.5, 9, '#F58B1F'); dot(g, 0, 0, 28, '#FFC933'); face(g, -4); } },
  { name: 'Cake', draw: (g) => { path(g, 'M-38-2H38V34Q38 40 32 40H-32Q-38 40-38 34Z', '#F2A6BE'); path(g, 'M-38-4Q-38-12-30-12H30Q38-12 38-4V8Q31 18 25 8Q19 20 12 8Q6 18 0 8Q-6 20-12 8Q-19 18-25 8Q-31 18-38 8Z', '#FFF3E2'); path(g, 'M0-14V-30', '', '#3E86D8', 6); path(g, 'M0-47Q9-37 0-31Q-9-37 0-47Z', '#F7B51C'); dot(g, -20, 27, 3.4, '#D92C55'); dot(g, 2, 30, 3.4, '#D92C55'); dot(g, 22, 26, 3.4, '#D92C55'); } },
  { name: 'Coffee', draw: (g) => { path(g, 'M-32-10H22V16Q22 36 4 38H-14Q-32 36-32 16Z', '#2F7FC2'); path(g, 'M22-4Q42-6 39 10Q36 24 20 23', '', '#2F7FC2', 7); g.fillStyle = '#6B3B1F'; g.beginPath(); g.ellipse(-5, -10, 27, 6, 0, 0, Math.PI * 2); g.fill(); path(g, 'M-14-22Q-20-31-13-38M4-22Q-2-31 5-40', '', '#C9B7E8', 5); face(g, 9, 9, '#0E2B49'); } },
  { name: 'Rainbow', draw: (g) => { ['#E5392F', '#F7941D', '#FFD24A', '#2FA36B', '#2F7FC2'].forEach((c, i) => path(g, `M${-42 + i * 7} 24A${42 - i * 7} ${42 - i * 7} 0 0 1 ${42 - i * 7} 24`, '', c, 7.4)); [-32, 32].forEach((x) => { dot(g, x - 9, 26, 9, '#F4F1FF'); dot(g, x + 9, 26, 9, '#F4F1FF'); dot(g, x, 21, 11, '#F4F1FF'); }); } },
  { name: 'Leaf', draw: (g) => { path(g, 'M-34 36C-42-8-6-42 38-38C42 6 8 40-34 36Z', '#2FA36B'); path(g, 'M-40 42L22-22M-14 15L-12-10M2-1L22-2', '', '#BFE8C9', 4); } },
  { name: 'Party', draw: (g) => { path(g, 'M-40 40L-14-18Q10-6 18 14Z', '#8A4FD0'); path(g, 'M-31 20L-13 32M-23 2L3 23', '', '#FFD24A', 6); path(g, 'M-4-16Q-4-34 12-38M10 0Q24-12 40-6', '', '#E5392F', 5); dot(g, 26, -28, 5, '#2F7FC2'); dot(g, 34, 14, 4.500, '#EE5C9A'); dot(g, 8, -24, 4, '#F7B51C'); dot(g, 24, -8, 3.600, '#2FA36B'); } },
  { name: 'Hug', draw: (g) => { dot(g, 0, 0, 38, '#FFC933'); path(g, 'M-18-9Q-13-16-8-9M8-9Q13-16 18-9', '', '#3A1D2E', 4); path(g, 'M-15 5Q0 24 15 5Z', '#3A1D2E'); path(g, 'M-41 24Q-30 12-18 26M41 24Q30 12 18 26', '', '#F09A1A', 11); } },
  { name: 'Bird', draw: (g) => { path(g, 'M-38 10C-36-20-8-32 12-24C22-38 40-28 36-12L46-6L35-2C32 26 4 36-12 30L-40 36L-30 22Q-37 18-38 10Z', '#38A3C9'); path(g, 'M-22 4Q-6-10 10 4Q-2 22-22 4Z', '#1F6F94'); path(g, 'M36-12L47-6L35-2Z', '#F7941D'); dot(g, 24, -14, 3.4, '#0E2B3A'); } },
  { name: 'Medal', draw: (g) => { path(g, 'M-20-44H-4L6-10H-8ZM20-44H4L-6-10H8Z', '#E5392F'); petals(g, 12, 23, 6, 8, '#F0A81B'); g.save(); g.translate(0, 13); petals(g, 12, 20, 6, 8, '#F0A81B'); dot(g, 0, 0, 21, '#FFD24A'); path(g, 'M0-12L4-4L12-3L6 3L8 12L0 7L-8 12L-6 3L-12-3L-4-4Z', '#FFF6DC'); g.restore(); } },
];

const SIZE = 220;
const cut = new Map<number, HTMLCanvasElement>();

/** The sticker with its white edge, as it lies on the sheet. */
export function stickerImage(kind: number) {
  let done = cut.get(kind);
  if (done) return done;
  const shape = document.createElement('canvas');
  shape.width = shape.height = SIZE;
  const g = shape.getContext('2d')!;
  g.translate(SIZE / 2, SIZE / 2);
  g.scale(SIZE / 122, SIZE / 122);
  STICKERS[kind]?.draw(g);

  const white = document.createElement('canvas');
  white.width = white.height = SIZE;
  const w = white.getContext('2d')!;
  for (let i = 0; i < 24; i++) w.drawImage(shape, Math.cos((i / 24) * Math.PI * 2) * 9, Math.sin((i / 24) * Math.PI * 2) * 9);
  w.globalCompositeOperation = 'source-in';
  w.fillStyle = '#FFFEFB';
  w.fillRect(0, 0, SIZE, SIZE);

  done = document.createElement('canvas');
  done.width = done.height = SIZE;
  const d = done.getContext('2d')!;
  d.shadowColor = 'rgba(43, 27, 102, 0.32)';
  d.shadowBlur = 6;
  d.shadowOffsetY = 3;
  d.drawImage(white, 0, 0);
  d.shadowColor = 'transparent';
  d.drawImage(shape, 0, 0);
  cut.set(kind, done);
  return done;
}
