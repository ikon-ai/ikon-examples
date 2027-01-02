import { PAGE, PIECE_WIDTH, type Cover, type Signature, type Spot } from '../card';
import { TITLES, withSpare } from './fonts';
import { breakLines, drawPiece } from './piece';

type Ctx = CanvasRenderingContext2D;

const FOILS = {
  gold: ['#8A5C10', '#F5D27A', '#B47F22', '#FFE9A8', '#9C6A16', '#E8BC58'],
  silver: ['#6E7480', '#F2F5FA', '#959CAA', '#FFFFFF', '#7C8290', '#D9DEE7'],
  copper: ['#7F3B22', '#F2B08E', '#A9573A', '#FFD3BC', '#8C452A', '#E39674'],
};

let fibres: HTMLCanvasElement | null = null;

/** The faint specks and threads of real paper. */
function paper(ctx: Ctx, color: string) {
  ctx.fillStyle = color;
  ctx.fillRect(0, 0, PAGE.width, PAGE.height);
  if (!fibres) {
    fibres = document.createElement('canvas');
    fibres.width = fibres.height = 512;
    const g = fibres.getContext('2d')!;
    for (let i = 0; i < 2600; i++) {
      g.fillStyle = Math.random() < 0.5 ? 'rgba(90, 60, 30, 0.035)' : 'rgba(255, 255, 255, 0.12)';
      g.fillRect(Math.random() * 512, Math.random() * 512, 1 + Math.random() * 1.6, 1 + Math.random() * 1.6);
    }
    g.lineWidth = 0.7;
    for (let i = 0; i < 90; i++) {
      const [x, y] = [Math.random() * 512, Math.random() * 512];
      g.strokeStyle = 'rgba(110, 80, 50, 0.05)';
      g.beginPath();
      g.moveTo(x, y);
      g.quadraticCurveTo(x + Math.random() * 18 - 9, y + Math.random() * 18 - 9, x + Math.random() * 30 - 15, y + Math.random() * 30 - 15);
      g.stroke();
    }
  }
  ctx.fillStyle = ctx.createPattern(fibres, 'repeat')!;
  ctx.fillRect(0, 0, PAGE.width, PAGE.height);
}

export function drawPage(ctx: Ctx, metal: Ctx | null, page: number, inside: string, spots: Spot[], signatures: Map<string, Signature>) {
  paper(ctx, inside);
  if (metal) {
    metal.fillStyle = '#000';
    metal.fillRect(0, 0, PAGE.width, PAGE.height);
  }
  for (const spot of spots) {
    const s = signatures.get(spot.id);
    if (spot.page !== page || !s) continue;
    for (const g of metal ? [ctx, metal] : [ctx]) {
      g.save();
      g.translate(spot.x + spot.width / 2, spot.y);
      g.rotate(spot.turn);
      g.scale(spot.width / PIECE_WIDTH, spot.width / PIECE_WIDTH);
      g.translate(-PIECE_WIDTH / 2, 0);
    }
    drawPiece(ctx, s, metal ?? undefined);
    for (const g of metal ? [ctx, metal] : [ctx]) g.restore();
  }
}

/** Rays and dots for a front whose picture is not drawn yet. */
function plainArt(ctx: Ctx) {
  ctx.save();
  ctx.translate(PAGE.width / 2, PAGE.height * 0.98);
  for (let i = 0; i < 24; i++) {
    ctx.rotate((Math.PI * 2) / 24);
    ctx.fillStyle = i % 2 ? 'rgba(255, 255, 255, 0.13)' : 'rgba(30, 10, 60, 0.07)';
    ctx.beginPath();
    ctx.moveTo(0, 0);
    ctx.lineTo(-150, -1500);
    ctx.lineTo(150, -1500);
    ctx.fill();
  }
  ctx.restore();
}

export function drawCover(ctx: Ctx, metal: Ctx | null, cover: Cover) {
  paper(ctx, cover.paper);
  if (cover.art) {
    const { width, height } = cover.art as { width: number; height: number };
    // A hair larger than the page, because a picture often has a thin edge
    const scale = Math.max(PAGE.width / width, PAGE.height / height) * 1.025;
    ctx.drawImage(cover.art, (PAGE.width - width * scale) / 2, (PAGE.height - height * scale) / 2, width * scale, height * scale);
  } else if (cover.title) plainArt(ctx);

  if (metal) {
    metal.fillStyle = '#000';
    metal.fillRect(0, 0, PAGE.width, PAGE.height);
  }
  const title = TITLES[cover.type] ?? TITLES[0];
  const room = { width: 850, height: 372 };
  let size = 190 * title.size;
  let lines: string[] = [];
  for (; size > 50; size *= 0.94) {
    ctx.font = `${size}px ${withSpare(title.font)}`;
    lines = breakLines(ctx, cover.title, room.width);
    const isWholeWords = lines.join(' ') === cover.title.trim().split(/\s+/).join(' ');
    if (isWholeWords && lines.length * size * 1.04 <= room.height && lines.length <= 3) break;
  }
  const lead = size * 1.04;
  const top = 84 + (room.height - lines.length * lead) / 2;
  const shine = ctx.createLinearGradient(80, top, PAGE.width - 80, top + lines.length * lead);
  FOILS[cover.foil].forEach((c, i, all) => shine.addColorStop(i / (all.length - 1), c));
  for (const g of metal ? [ctx, metal] : [ctx]) {
    g.save();
    g.font = ctx.font;
    g.textAlign = 'center';
    g.textBaseline = 'alphabetic';
    lines.forEach((line, i) => {
      const y = top + lead * (i + 0.8);
      if (g === ctx) {
        // Foil is pressed into the paper
        g.fillStyle = 'rgba(20, 5, 40, 0.3)';
        g.fillText(line, PAGE.width / 2, y + 3);
      }
      g.fillStyle = g === ctx ? shine : '#fff';
      g.fillText(line, PAGE.width / 2, y);
    });
    g.restore();
  }
}

/** An empty envelope front with the name on it. */
export function drawEnvelope(ctx: Ctx, name: string) {
  paper(ctx, '#FFF6E6');
  ctx.save();
  ctx.textAlign = 'center';
  ctx.fillStyle = '#2B1B66';
  let size = 190;
  do ctx.font = `${(size *= 0.95)}px ${withSpare('Caveat')}`;
  while (ctx.measureText(name).width > 780 && size > 40);
  ctx.translate(PAGE.width / 2, PAGE.height * 0.56);
  ctx.rotate(-0.05);
  ctx.fillText(name, 0, 0);
  const wide = ctx.measureText(name).width;
  ctx.strokeStyle = '#2B1B66';
  ctx.lineWidth = 7;
  ctx.lineCap = 'round';
  ctx.beginPath();
  ctx.moveTo(-wide * 0.42, 46);
  ctx.bezierCurveTo(-wide * 0.1, 22, wide * 0.1, 66, wide * 0.44, 34);
  ctx.stroke();
  ctx.restore();
}
