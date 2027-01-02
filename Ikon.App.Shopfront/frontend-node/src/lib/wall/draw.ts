import { type Campaign, type PieceId, PIECES, type Rect, type Slot } from './campaign';
import { contrast, fade, luminance, readable, rgb } from './colour';
import { type Loaded } from './pictures';
import { fit, type Placed, type Style, write } from './type';

/** What is left behind by a drawing: where the lines are, and where the product stands. */
export interface Drawn {
  texts: Placed[];
  product: Rect;
}

interface Pen {
  ctx: CanvasRenderingContext2D;
  campaign: Campaign;
  loaded: Loaded;
  w: number;
  h: number;
  drawn: Drawn;
}

/** Draws one piece at its real size. The wall and the downloads come from here, so they are the same. */
export function draw(ctx: CanvasRenderingContext2D, id: PieceId, campaign: Campaign, loaded: Loaded, time = STILL): Drawn {
  const { w, h } = PIECES[id];
  const pen: Pen = { ctx, campaign, loaded, w, h, drawn: { texts: [], product: { x: 0, y: 0, w: 0, h: 0 } } };
  ctx.save();
  ctx.imageSmoothingQuality = id === 'Film' ? 'medium' : 'high';
  ctx.beginPath();
  ctx.rect(0, 0, w, h);
  ctx.clip();
  switch (id) {
    case 'Hero':
      poster(pen, id, ['Headline', 'Subline']);
      break;
    case 'Post':
      poster(pen, id, ['Post']);
      break;
    case 'Story':
      poster(pen, id, ['Story', 'Call']);
      break;
    case 'Banner':
      banner(pen);
      break;
    case 'Shop':
      shop(pen);
      break;
    case 'Film':
      film(pen, time);
      break;
  }
  ctx.restore();
  return pen.drawn;
}

/* The product */

/** The size of the product in a box, standing on its floor. */
function place({ campaign: { product } }: Pen, box: Rect): Rect {
  const scale = Math.min(box.w / product.width, box.h / product.height);
  const [w, h] = [product.width * scale, product.height * scale];
  return { x: box.x + (box.w - w) / 2, y: box.y + box.h - h, w, h };
}

/** Puts the product down with a shadow that falls away from the light in its photo. */
function stand({ ctx, campaign: { product }, loaded: { cut }, drawn }: Pen, at: Rect, floor: 'table' | 'wall'): void {
  const scale = at.w / product.width;
  const pad = cut.pad * scale;
  const side = product.light === 'Left' ? 1 : product.light === 'Right' ? -1 : 0.25;
  const base = at.y + at.h;
  ctx.save();
  if (product.angle === 'Above' || floor === 'wall') {
    const away = at.h * 0.035;
    ctx.globalAlpha = 0.42;
    ctx.drawImage(cut.dark, at.x - pad + away * side, at.y - pad + away, at.w + pad * 2, at.h + pad * 2);
  } else {
    // The whole shape lies down on the table
    const flat = product.angle === 'High' ? 0.34 : 0.17;
    ctx.save();
    ctx.globalAlpha = 0.34;
    ctx.translate(at.x + at.w / 2, base - at.h * 0.012);
    ctx.transform(1, 0, -side * 0.42, flat, 0, 0);
    ctx.drawImage(cut.dark, -at.w / 2 - pad, -at.h - pad, at.w + pad * 2, at.h + pad * 2);
    ctx.restore();
    // And right under it no light comes in
    const from = at.x + at.w * product.foot.from;
    const wide = Math.max(at.w * 0.1, at.w * (product.foot.to - product.foot.from));
    const deep = wide * (product.angle === 'High' ? 0.17 : 0.07);
    for (const [grow, alpha] of [[1.22, 0.32], [1.04, 0.55]] as const) {
      ctx.save();
      ctx.translate(from + wide / 2 + side * wide * 0.02, base - deep * 0.45);
      ctx.scale((wide / 2) * grow, deep * grow);
      const soft = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
      soft.addColorStop(0, `rgba(18,8,6,${alpha})`);
      soft.addColorStop(0.72, `rgba(18,8,6,${alpha * 0.72})`);
      soft.addColorStop(1, 'rgba(18,8,6,0)');
      ctx.fillStyle = soft;
      ctx.fillRect(-1, -1, 2, 2);
      ctx.restore();
    }
  }
  ctx.restore();
  ctx.drawImage(cut.image, at.x, at.y, at.w, at.h);
  drawn.product = at;
}

/* Backgrounds */

function cover(ctx: CanvasRenderingContext2D, image: HTMLImageElement, w: number, h: number, zoom = 1): void {
  const scale = Math.max(w / image.naturalWidth, h / image.naturalHeight) * zoom;
  ctx.drawImage(image, (w - image.naturalWidth * scale) / 2, (h - image.naturalHeight * scale) / 2, image.naturalWidth * scale, image.naturalHeight * scale);
}

/** The campaign's shape, around a middle and down to a floor. It stays in the box and beside it, so that the words are on one colour. */
function shape({ ctx, campaign: { look }, w, h }: Pen, box: Rect, colour: string, grown = 1, room: Rect = { x: 0, y: box.y, w, h: h - box.y }): void {
  const cx = box.x + box.w / 2;
  const floor = box.y + box.h;
  ctx.save();
  ctx.beginPath();
  ctx.rect(room.x, room.y, room.w, room.h);
  ctx.clip();
  ctx.fillStyle = colour;
  ctx.beginPath();
  switch (look.shape) {
    case 'Arch': {
      const r = box.w / 2;
      const top = floor - box.h * grown;
      ctx.moveTo(box.x, h);
      ctx.lineTo(box.x, Math.min(h, top + r));
      ctx.arc(cx, top + r, r, Math.PI, 0);
      ctx.lineTo(box.x + box.w, h);
      break;
    }
    case 'Circle':
      ctx.arc(cx, box.y + Math.min(box.w, box.h) * 0.56, Math.min(box.w, box.h) * 0.56 * grown, 0, Math.PI * 2);
      break;
    case 'Hill':
      ctx.ellipse(cx, floor + box.h * 0.3, Math.max(box.w * 0.8, room.w * 0.62), box.h * 1.3 * grown, 0, 0, Math.PI * 2);
      break;
    case 'Stripes': {
      const wide = Math.max(w, h) / 15;
      for (let x = -h * 0.4; x < w + h * 0.4; x += wide * 2) {
        const right = x + wide * grown;
        ctx.moveTo(x + h * 0.2, 0);
        ctx.lineTo(right + h * 0.2, 0);
        ctx.lineTo(right - h * 0.2, h);
        ctx.lineTo(x - h * 0.2, h);
        ctx.closePath();
      }
      break;
    }
    case 'Tiles': {
      const size = Math.max(w, h) / 9;
      for (let row = 0; row * size < room.h; row++) for (let col = 0; col * size < room.w; col++) if ((row + col) % 2 === 0) ctx.rect(room.x + col * size + (size * (1 - grown)) / 2, room.y + row * size + (size * (1 - grown)) / 2, size * grown, size * grown);
      break;
    }
  }
  ctx.fill();
  ctx.restore();
}

const probe = document.createElement('canvas');
probe.width = probe.height = 24;

type Verdict = { isLight: boolean; missing: number };

/** Looking at pixels is slow and the film draws sixty times a second, so each place in a picture is judged once. */
const verdicts = new Map<string, Verdict>();

function judge({ ctx, w }: Pen, text: Rect, dark: string, light: string): Verdict {
  const small = probe.getContext('2d', { willReadFrequently: true })!;
  const scale = ctx.canvas.width / w;
  small.drawImage(ctx.canvas, text.x * scale, text.y * scale, text.w * scale, text.h * scale, 0, 0, 24, 24);
  const pixels = small.getImageData(0, 0, 24, 24).data;
  const lights: number[] = [];
  for (let i = 0; i < pixels.length; i += 4) lights.push(luminance([pixels[i] ?? 0, pixels[i + 1] ?? 0, pixels[i + 2] ?? 0]));
  lights.sort((a, b) => a - b);
  // The contrast is measured near the darkest and the lightest spot behind the words, because the words have to be readable there too
  const [darkest, lightest] = [lights[Math.floor(lights.length * 0.08)] ?? 0, lights[Math.floor(lights.length * 0.92)] ?? 1];
  const forLight = contrast(luminance(rgb(light)), lightest);
  const forDark = contrast(luminance(rgb(dark)), darkest);
  const isLight = forLight * 1.25 >= forDark;
  return { isLight, missing: Math.max(0, 1 - Math.max(0, (isLight ? forLight : forDark) - 1) / 3.6) };
}

/** Chooses the colour of the words on a picture, and darkens or lightens what is behind them only as much as they need. */
function onPicture(pen: Pen, picture: HTMLImageElement, text: Rect, from: 'top' | 'left'): string {
  const { ctx, campaign, w, h } = pen;
  const { paper, ink } = campaign.look.palette;
  const [dark, light] = luminance(rgb(ink)) < luminance(rgb(paper)) ? [ink, paper] : [paper, ink];
  const key = [picture.src, dark, light, w, ...Object.values(text).map(Math.round)].join('|');
  const verdict = verdicts.get(key) ?? judge(pen, text, dark, light);
  if (verdicts.size > 200) verdicts.clear();
  verdicts.set(key, verdict);
  if (verdict.missing > 0) {
    const behind = verdict.isLight ? dark : light;
    const alpha = Math.min(0.82, 0.25 + verdict.missing * 0.6);
    // As strong behind the last line as behind the first, and gone soon after it
    const [last, end] = from === 'top' ? [text.y + text.h, Math.min(h, text.y + text.h + h * 0.16)] : [text.x + text.w, Math.min(w, text.x + text.w * 1.35)];
    const veil = from === 'top' ? ctx.createLinearGradient(0, 0, 0, end) : ctx.createLinearGradient(0, 0, end, 0);
    veil.addColorStop(0, fade(behind, alpha));
    veil.addColorStop(Math.min(0.99, last / end), fade(behind, alpha * 0.92));
    veil.addColorStop(1, fade(behind, 0));
    ctx.fillStyle = veil;
    ctx.fillRect(0, 0, w, h);
  }
  return verdict.isLight ? light : dark;
}

/* Words */

/** Fits and writes one line of the campaign, and remembers where it is. */
function say(pen: Pen, slot: Slot, style: Style, x: number, y: number, w: number, h: number): Rect {
  const text = pen.campaign.words[slot] ?? '';
  const fitted = fit(pen.ctx, text, style, w, h, pen.campaign.language);
  const at = write(pen.ctx, fitted, style, x, y);
  if (text) pen.drawn.texts.push({ slot, ...at, size: fitted.size, face: style.face });
  return at;
}

/** The call to look, in a pill. It leads to a preview page, so it never says "buy". */
function pill(pen: Pen, x: number, y: number, size: number, back: string, align: 'left' | 'center', most: number): void {
  const { ctx, campaign } = pen;
  const text = campaign.words.Call ?? '';
  if (!text) return;
  const style: Style = { face: null, weight: 700, size, lines: 1, colour: readable(back, campaign.look.palette.paper, campaign.look.palette.ink) };
  const fitted = fit(ctx, text, style, most - size * 1.8, size * 2, campaign.language);
  const [w, h] = [fitted.w + size * 1.8, size * 2.1];
  const left = align === 'center' ? x - w / 2 : x;
  ctx.fillStyle = back;
  ctx.beginPath();
  ctx.roundRect(left, y, w, h, h / 2);
  ctx.fill();
  const at = write(ctx, fitted, style, left + size * 0.9, y + (h - fitted.h) / 2);
  pen.drawn.texts.push({ slot: 'Call', ...at, size: fitted.size, face: null });
}

/* Pieces */

/** A picture with the product in it and a headline: the hero, the post and the story. */
function poster(pen: Pen, id: 'Hero' | 'Post' | 'Story', slots: Slot[]): void {
  const { ctx, campaign, loaded, w, h } = pen;
  const { look, product } = campaign;
  const { accent, pop, paper, ink } = look.palette;
  const scene = campaign.scenes[id];
  const picture = loaded.scenes[id];
  const isWide = id === 'Hero';
  const isTall = id === 'Story';
  const setting = product.angle === 'Above' && look.setting === 'Loud' ? 'Calm' : look.setting;
  const isBeside = isWide && setting === 'Side';
  const [main, second] = slots;

  // The floor is where the scene has its surface. The product stands a third of the way in from its far edge, so that there is table behind it and in front
  const far = scene?.farEdge ?? 0.7;
  const near = Math.min(scene?.nearEdge ?? 1, isTall ? 0.95 : 0.98);
  const floor = product.angle === 'Above' ? 0.94 : Math.min(0.95, Math.max(isTall ? 0.76 : 0.82, far + (near - far) * 0.5));
  const edge = Math.min(w, h) * 0.07;
  const top = isTall ? h * 0.1 : edge;
  const align = isBeside || setting === 'Side' ? 'left' : 'center';
  const left = align === 'center' ? w / 2 : edge;
  const large = { Hero: 250, Post: 176, Story: 210 }[id];
  const style: Style = { face: look.typeface, size: setting === 'Loud' ? large * 1.2 : setting === 'Side' ? large : large * 0.72, least: 40, lines: isTall || isBeside ? 4 : setting === 'Loud' && isWide ? 2 : 3, align, colour: ink };
  const room = isBeside ? { w: w * 0.5 - edge * 1.4, h: h * 0.5 } : { w: w - edge * 2, h: h * { Hero: 0.24, Post: 0.24, Story: 0.27 }[id] };
  const fitted = fit(ctx, campaign.words[main!] ?? '', style, room.w, room.h, campaign.language);
  const small: Style = { face: null, weight: 500, size: h * 0.036, lines: 2, align, colour: ink };
  const under = second === 'Subline' ? fit(ctx, campaign.words.Subline ?? '', small, isBeside ? room.w * 0.9 : w * 0.7, h * 0.11, campaign.language) : null;
  const long = fitted.h + (under?.h ? under.h + h * 0.022 : 0);
  const y = isBeside ? h * 0.42 - long / 2 : top;

  // The product gets the room that the words leave
  const share = isBeside ? 0.74 : { Hero: 0.64, Post: 0.62, Story: 0.5 }[id];
  const high = isBeside ? h * share : Math.min(h * share, h * floor - (y + long) - h * 0.02);
  const at = place(pen, isBeside ? { x: w * 0.5, y: h * floor - high, w: w * 0.44, h: high } : { x: w * 0.12, y: h * floor - high, w: w * 0.76, h: high });

  if (picture) cover(ctx, picture, w, h);
  else {
    ctx.fillStyle = accent;
    ctx.fillRect(0, 0, w, h);
    // The words stay on one colour
    const from = isBeside ? at.y - at.h * 0.12 : Math.max(y + long + h * 0.012, at.y - at.h * 0.12);
    shape(pen, { x: at.x + at.w / 2 - Math.max(at.w, at.h) * 0.72, y: from, w: Math.max(at.w, at.h) * 1.44, h: h - from }, pop, 1, isBeside ? { x: w * 0.5, y: 0, w: w * 0.5, h } : undefined);
  }

  const covered: Rect = { x: Math.max(0, align === 'center' ? w / 2 - fitted.w / 2 : left), y, w: Math.max(1, fitted.w), h: Math.max(1, long) };
  style.colour = small.colour = !picture ? readable(accent, paper, ink) : fitted.lines.length ? onPicture(pen, picture, covered, isBeside ? 'left' : 'top') : ink;
  const line = say(pen, main!, style, left, y, room.w, room.h);

  if (under?.h) say(pen, 'Subline', small, left, line.y + line.h + h * 0.022, isBeside ? room.w * 0.9 : w * 0.7, h * 0.11);
  stand(pen, at, 'table');
  if (second === 'Call') pill(pen, w / 2, Math.min(h * 0.91, at.y + at.h + h * 0.035), 38, paper, 'center', w * 0.8);
}

function banner(pen: Pen): void {
  const { ctx, campaign, w, h } = pen;
  const { paper, ink, accent, pop } = campaign.look.palette;
  ctx.fillStyle = accent;
  ctx.fillRect(0, 0, w, h);
  const isAbove = campaign.product.angle === 'Above';
  const at = place(pen, { x: w * 0.6, y: h * 0.07, w: w * 0.36, h: h * (isAbove ? 0.86 : 0.85) });
  const from = at.x + at.w / 2 - Math.max(h * 0.72, at.w * 0.62);
  shape(pen, { x: at.x + at.w / 2 - h * 0.62, y: h * 0.1, w: h * 1.24, h: h * 0.9 }, pop, 1, { x: from, y: 0, w: w - from, h });
  stand(pen, at, isAbove ? 'wall' : 'table');
  const most = Math.min(w * 0.56, from - w * 0.065);
  const colour = readable(accent, paper, ink);
  const style: Style = { face: campaign.look.typeface, size: 150, least: 44, lines: 2, colour };
  const fitted = fit(ctx, campaign.words.Banner ?? '', style, most, h * 0.56, campaign.language);
  const y = (h - fitted.h - 108) / 2;
  say(pen, 'Banner', style, w * 0.045, y, most, h * 0.56);
  pill(pen, w * 0.045, y + fitted.h + 34, 32, readable(accent, paper, ink), 'left', most);
}

function shop(pen: Pen): void {
  const { ctx, campaign, w, h } = pen;
  const { paper, ink, accent, pop } = campaign.look.palette;
  const edge = 64;
  const wide = w - edge * 2;
  const bold: Style = { face: null, weight: 700, size: 54, lines: 1, colour: ink };
  const price = campaign.price ? fit(ctx, campaign.price, bold, wide * 0.4, 90, campaign.language) : null;
  const points = (['PointOne', 'PointTwo', 'PointThree'] as const).filter((slot) => campaign.words[slot]);
  const parts: { slot: Slot; style: Style; w: number; h: number; gap: number }[] = [
    { slot: 'Name', style: { face: campaign.look.typeface, size: 104, least: 48, lines: 2, colour: ink }, w: wide - (price ? price.w + 50 : 0), h: 210, gap: 46 },
    { slot: 'About', style: { face: null, size: 38, least: 26, lines: 6, colour: ink }, w: wide, h: 270, gap: 22 },
    ...points.map((slot, i) => ({ slot, style: { face: null, weight: 600, size: 36, least: 24, lines: 1, colour: ink }, w: wide - 42, h: 52, gap: i ? 10 : 28 })),
  ];
  const long = parts.reduce((sum, { slot, style, gap, ...room }) => sum + gap + fit(ctx, campaign.words[slot] ?? '', style, room.w, room.h, campaign.language).h, 0);

  ctx.fillStyle = paper;
  ctx.fillRect(0, 0, w, h);
  // The product gets all the room the words leave
  const stage: Rect = { x: edge, y: edge, w: wide, h: h - edge * 2 - long };
  ctx.save();
  ctx.beginPath();
  ctx.roundRect(stage.x, stage.y, stage.w, stage.h, 44);
  ctx.clip();
  ctx.fillStyle = accent;
  ctx.fillRect(stage.x, stage.y, stage.w, stage.h);
  const at = place(pen, { x: stage.x + 60, y: stage.y + 60, w: stage.w - 120, h: stage.h - 110 });
  shape(pen, { x: w / 2 - 380, y: stage.y + 60, w: 760, h: stage.h - 60 }, pop, 1, stage);
  stand(pen, at, 'table');
  ctx.restore();

  let y = stage.y + stage.h;
  for (const { slot, style, gap, ...room } of parts) {
    y += gap;
    const isPoint = slot.startsWith('Point');
    if (slot === 'Name' && price) write(ctx, price, bold, w - edge - price.w, y + 16);
    const at = say(pen, slot, style, edge + (isPoint ? 42 : 0), y, room.w, room.h);
    if (isPoint) {
      ctx.fillStyle = readable(paper, accent, pop);
      ctx.beginPath();
      ctx.arc(edge + 10, y + at.h / 2, 10, 0, Math.PI * 2);
      ctx.fill();
    }
    y += at.h;
  }
}

/* The moving ad */

export const FILM_SECONDS = 6.5;

/** The moment that stands for the whole film where nothing moves. */
export const STILL = 5.6;

const part = (time: number, from: number, long: number) => Math.min(1, Math.max(0, (time - from) / long));
const out = (t: number) => 1 - (1 - t) ** 4;
const over = (t: number) => 1 + 2.2 * (t - 1) ** 3 + 1.2 * (t - 1) ** 2;

/** First two short lines on colour while the product comes up, then the headline in the place where the product lives. */
function film(pen: Pen, time: number): void {
  const { ctx, campaign, loaded, w, h } = pen;
  const { look, product } = campaign;
  const { paper, ink, accent, pop } = look.palette;
  const isAbove = product.angle === 'Above';
  const at = place(pen, { x: w * 0.1, y: h * 0.4, w: w * 0.8, h: h * 0.53 });
  const come = part(time, 1.5, 0.7);
  const turn = out(part(time, 3.1, 0.7));

  const line = (slot: Slot, from: number, to: number, colour: string, most: number, isEdited: boolean) => {
    const text = campaign.words[slot] ?? '';
    if (!text || time < from || time > to) return;
    const style: Style = { face: look.typeface, size: 215, least: 44, lines: 3, align: 'center', colour };
    const fitted = fit(ctx, text, style, w * 0.86, most, campaign.language);
    const y = slot === 'FilmOne' && come <= 0 ? (h - fitted.h) / 2 : h * 0.07;
    const rect = write(ctx, fitted, style, w / 2, y, (i) => {
      const t = out(part(time, from + i * 0.12, 0.45));
      // From above, because the product stands right under the words
      return { dy: (t - 1) * fitted.step * 0.4, alpha: Math.min(t * 1.4, 1) };
    });
    if (isEdited) pen.drawn.texts.push({ slot, ...rect, size: fitted.size, face: style.face });
  };

  ctx.fillStyle = accent;
  ctx.fillRect(0, 0, w, h);
  const grown = out(part(time, 1.5, 0.6));
  if (grown > 0) shape(pen, { x: w * 0.1, y: h * 0.38, w: w * 0.8, h: h * 0.62 }, pop, grown);
  const words = readable(accent, paper, ink);
  line('FilmOne', 0.1, 1.5, words, h * 0.7, false);
  if (turn < 1) line('FilmTwo', 1.75, 9, words, h * 0.29, false);

  if (turn > 0) {
    // The place opens as a circle behind the product
    ctx.save();
    ctx.beginPath();
    ctx.arc(w / 2, at.y + at.h / 2, turn * Math.hypot(w, h) * 0.75, 0, Math.PI * 2);
    ctx.clip();
    const picture = loaded.scenes.Post;
    if (picture) cover(ctx, picture, w, h, 1.02 + (time - 3) * 0.018);
    else {
      ctx.fillStyle = pop;
      ctx.fillRect(0, 0, w, h);
      shape(pen, { x: w * 0.1, y: h * 0.38, w: w * 0.8, h: h * 0.62 }, accent);
    }
    const colour = picture ? onPicture(pen, picture, { x: w * 0.1, y: h * 0.07, w: w * 0.8, h: h * 0.28 }, 'top') : readable(pop, paper, ink);
    line('Headline', 3.5, 99, colour, h * 0.29, true);
    ctx.restore();
  }

  if (come > 0) {
    const rise = over(come);
    const grow = 1 + (time - 1.5) * 0.008;
    const [gw, gh] = [at.w * grow, at.h * grow];
    stand(pen, { x: at.x - (gw - at.w) / 2, y: at.y + at.h - gh + (1 - rise) * h * 0.65, w: gw, h: gh }, isAbove ? 'wall' : 'table');
  }
}
