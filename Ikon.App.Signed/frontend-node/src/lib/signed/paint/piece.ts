import { HANDS, INKS, PIECE_WIDTH, type Signature } from '../card';
import { withSpare } from './fonts';
import { drawMetal, drawStroke } from './ink';
import { stickerImage } from './stickers';

type Ctx = CanvasRenderingContext2D;

const LEFT = 18;
const TOP = 14;
const ROOM = PIECE_WIDTH - 2 * LEFT;
const PHOTO = { width: 236, height: 196, edge: 9 };

export interface Words {
  lines: string[];
  top: number;
  bottom: number;
}

let ruler: Ctx | null = null;

export function breakLines(ctx: Ctx, text: string, room: number) {
  const lines: string[] = [];
  for (const paragraph of text.split('\n')) {
    let line = '';
    for (let word of paragraph.split(/\s+/)) {
      // Languages without spaces, and long words, break where the line is full
      while (ctx.measureText(word).width > room) {
        let count = word.length - 1;
        while (count > 1 && ctx.measureText(word.slice(0, count)).width > room) count--;
        if (line) lines.push(line);
        line = '';
        lines.push(word.slice(0, count));
        word = word.slice(count);
      }
      const longer = line ? `${line} ${word}` : word;
      if (line && ctx.measureText(longer).width > room) {
        lines.push(line);
        line = word;
      } else line = longer;
    }
    if (line) lines.push(line);
  }
  return lines;
}

const fontOf = (hand: number, scale = 1) => {
  const h = HANDS[hand] ?? HANDS[0];
  return `${h.size * scale}px ${withSpare(h.font)}`;
};

export function photoSize(photo: CanvasImageSource) {
  const { width, height } = photo as { width: number; height: number };
  const scale = Math.min(PHOTO.width / width, PHOTO.height / height);
  return { width: width * scale, height: height * scale };
}

/** Where the typed words of a signature go. */
export function layWords(s: Pick<Signature, 'words' | 'name' | 'hand' | 'photo'>): Words {
  ruler ??= document.createElement('canvas').getContext('2d')!;
  ruler.font = fontOf(s.hand);
  const top = s.photo ? TOP + photoSize(s.photo).height + 34 : TOP;
  const lines = s.words ? breakLines(ruler, s.words, ROOM) : [];
  const lead = (HANDS[s.hand] ?? HANDS[0]).lead;
  return { lines, top, bottom: top + lines.length * lead + (s.name ? lead * 1.25 : 0) };
}

/** How high the paper has to be for all that is on it. */
export function heightOf(s: Signature) {
  let low = layWords(s).bottom + 14;
  for (const stroke of s.strokes) for (let i = 1; i < stroke.points.length; i += 3) low = Math.max(low, stroke.points[i] + 16);
  for (const sticker of s.stickers) low = Math.max(low, sticker.y + sticker.size * 0.6 + 6);
  return Math.round(Math.min(700, Math.max(150, low)));
}

/** Draws what one person has put on the card. `ctx` is already moved to its place. */
export function drawPiece(ctx: Ctx, s: Signature, metal?: Ctx) {
  if (s.photo) {
    const { width, height } = photoSize(s.photo);
    const e = PHOTO.edge;
    ctx.save();
    ctx.translate(LEFT + e, TOP + e);
    ctx.rotate(((s.id.charCodeAt(0) % 5) - 2) * 0.011);
    ctx.shadowColor = 'rgba(43, 27, 102, 0.34)';
    ctx.shadowBlur = 9;
    ctx.shadowOffsetY = 4;
    ctx.fillStyle = '#FFFEFA';
    ctx.fillRect(-e, -e, width + 2 * e, height + 2 * e);
    ctx.shadowColor = 'transparent';
    ctx.drawImage(s.photo, 0, 0, width, height);
    if (metal) {
      // Red in the metal picture means: this doesn't light up. A photo stays as it is
      metal.fillStyle = '#f00';
      metal.fillRect(LEFT - 4, TOP - 6, width + 2 * e + 8, height + 2 * e + 12);
    }
    // A strip of tape
    ctx.translate(width / 2, -e - 1);
    ctx.rotate(-0.06);
    ctx.fillStyle = 'rgba(214, 199, 246, 0.8)';
    ctx.fillRect(-34, -9, 68, 19);
    ctx.restore();
  }

  const hand = HANDS[s.hand] ?? HANDS[0];
  const words = layWords(s);
  ctx.save();
  ctx.fillStyle = INKS[s.color] ?? INKS[0];
  ctx.textBaseline = 'alphabetic';
  ctx.font = fontOf(s.hand);
  words.lines.forEach((line, i) => ctx.fillText(line, LEFT + ((i * 7) % 5), words.top + hand.lead * (i + 0.8)));
  if (s.name) {
    const y = words.top + words.lines.length * hand.lead + hand.lead * 0.98;
    ctx.font = fontOf(s.hand, 1.1);
    ctx.fillText(s.name, LEFT + 12, y);
    const wide = Math.min(ROOM - 20, ctx.measureText(s.name).width + 14);
    ctx.strokeStyle = ctx.fillStyle;
    ctx.lineWidth = 2.2;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(LEFT + 8, y + 10);
    ctx.quadraticCurveTo(LEFT + wide * 0.5, y + 5, LEFT + 8 + wide, y + 9);
    ctx.stroke();
  }
  ctx.restore();

  for (const t of s.stickers) {
    ctx.save();
    ctx.translate(t.x, t.y);
    ctx.rotate(t.turn);
    ctx.drawImage(stickerImage(t.kind), -t.size * 0.61, -t.size * 0.61, t.size * 1.22, t.size * 1.22);
    ctx.restore();
    if (metal) {
      metal.fillStyle = '#f00';
      metal.beginPath();
      metal.arc(t.x, t.y, t.size * 0.56, 0, Math.PI * 2);
      metal.fill();
    }
  }

  for (const stroke of s.strokes) {
    drawStroke(ctx, stroke);
    if (metal) drawMetal(metal, stroke);
  }
}
