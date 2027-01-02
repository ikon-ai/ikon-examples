/** The made-up photo program that people practise on. It is drawn on a canvas, so that a picture of it can be taken without asking for anybody's screen. */

export interface PracticeState {
  tool: '' | 'crop' | 'warm';
  /** Degrees that the photo has been turned by the person. It was taken crooked. */
  turn: number;
  /** The turn before the crop tool was opened, for its cross. */
  before: number;
  warmth: number;
  isMirrored: boolean;
  isGrey: boolean;
  isAsking: boolean;
  isGone: boolean;
  isSaved: boolean;
}

export interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface Control extends Rect {
  id: string;
  label: string;
  /** A range has a value that is dragged. */
  range?: { min: number; max: number; step: number; value: number };
  icon?: keyof typeof ICONS;
  text?: string;
  tone?: 'plain' | 'strong' | 'chosen' | 'red';
}

const CROOKED = -4.5;
const LEVEL_WITHIN = 0.35;

export const fresh = (): PracticeState => ({ tool: '', turn: 0, before: 0, warmth: 0, isMirrored: false, isGrey: false, isAsking: false, isGone: false, isSaved: false });

/** How far the sea is from level, in degrees. */
export const tilt = (s: PracticeState) => CROOKED + s.turn;

const ICONS = {
  crop: 'M7 2v15h15M2 7h15v15',
  warm: 'M10 14.200V5a2 2 0 0 1 4 0v9.200a4 4 0 1 1-4 0zM12 8v8.500',
  mirror: 'M12 3v18M9 7L3 18h6zM15 7l6 11h-6z',
  grey: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 3v18M12 8h7.500M12 12h9M12 16h7.500',
  save: 'M12 3v12M7.500 10.500L12 15l4.500-4.500M4 16v4h16v-4',
  bin: 'M4 7h16M9 7V4h6v3M6 7l1 14h10l1-14M10 11v6M14 11v6',
  yes: 'M4.500 12.500l5 5L20 7',
  no: 'M6 6l12 12M18 6L6 18',
};

const INK = '#26262B';
const QUIET = '#77747D';
const CHROME = '#FBFAF8';
const LINE = '#E3E0DA';
const MAT = '#EFECE6';

/** Where everything is. A narrow page has the tools below the photo. */
export function layout(s: PracticeState, w: number, h: number): { controls: Control[]; photo: Rect; panel: Rect | null } {
  const isNarrow = w < 620;
  const head = isNarrow ? 48 : 54;
  const rail = isNarrow ? 58 : 66;
  const isOpen = s.tool !== '';
  const foot = isOpen ? (isNarrow ? 84 : 92) : 0;
  const area: Rect = isNarrow ? { x: 0, y: head, w, h: h - head - rail - foot } : { x: rail, y: head, w: w - rail, h: h - head - foot };
  const gap = isNarrow ? 10 : 22;
  const scale = Math.min((area.w - gap * 2) / 3, (area.h - gap * 2) / 2);
  const photo: Rect = { x: area.x + (area.w - scale * 3) / 2, y: area.y + (area.h - scale * 2) / 2, w: scale * 3, h: scale * 2 };
  const button = isNarrow ? 40 : 38;
  const controls: Control[] = [
    { id: 'save', label: 'Save a copy', icon: 'save', x: w - button - 12, y: (head - button) / 2, w: button, h: button },
    { id: 'bin', label: 'Delete photo', icon: 'bin', x: w - button * 2 - 18, y: (head - button) / 2, w: button, h: button },
  ];

  (['warm', 'crop', 'mirror', 'grey'] as const).forEach((id, i) => {
    const size = isNarrow ? 44 : 46;
    const tone = s.tool === id || (id === 'grey' && s.isGrey) || (id === 'mirror' && s.isMirrored) ? 'chosen' : 'plain';
    const label = { warm: 'Warmth', crop: 'Crop and turn', mirror: 'Mirror', grey: 'Black and white' }[id];
    controls.push(isNarrow
      ? { id, label, icon: id, tone, x: (w / 4) * (i + 0.5) - size / 2, y: h - rail + (rail - size) / 2, w: size, h: size }
      : { id, label, icon: id, tone, x: (rail - size) / 2, y: head + 14 + i * (size + 8), w: size, h: size });
  });

  const panel: Rect | null = isOpen ? { x: area.x, y: area.y + area.h, w: area.w, h: foot } : null;
  if (panel) {
    const size = 44;
    const middle = panel.y + panel.h / 2;
    const side = isNarrow ? 12 : 22;
    const wide = Math.min(520, panel.w - (side + size + 14) * 2);
    const slot: Rect = { x: panel.x + (panel.w - wide) / 2, y: panel.y + 10, w: wide, h: panel.h - 20 };
    if (s.tool === 'crop') {
      controls.push(
        { id: 'no', label: 'Leave it as it was', icon: 'no', x: panel.x + side, y: middle - size / 2, w: size, h: size },
        { id: 'dial', label: 'Turn the photo', range: { min: -10, max: 10, step: 0.1, value: s.turn }, ...slot },
        { id: 'yes', label: 'Keep it like this', icon: 'yes', tone: 'strong', x: panel.x + panel.w - side - size, y: middle - size / 2, w: size, h: size },
      );
    } else {
      controls.push(
        { id: 'warmth', label: 'Warmth', range: { min: -100, max: 100, step: 5, value: s.warmth }, ...slot },
        { id: 'close', label: 'Close the warmth', icon: 'yes', tone: 'strong', x: panel.x + panel.w - side - size, y: middle - size / 2, w: size, h: size },
      );
    }
  }

  if (s.isAsking || s.isGone) {
    const box: Rect = { x: photo.x + photo.w / 2 - 140, y: photo.y + photo.h / 2 - 12, w: 280, h: 46 };
    return {
      controls: s.isGone
        ? [{ id: 'back', label: 'Bring the photo back', text: 'Bring it back', tone: 'plain', x: box.x + 60, y: box.y, w: 160, h: 44 }]
        : [
            { id: 'keep', label: 'Keep the photo', text: 'Keep', tone: 'plain', x: box.x + 16, y: box.y, w: 118, h: 44 },
            { id: 'delete', label: 'Delete for good', text: 'Delete', tone: 'red', x: box.x + 146, y: box.y, w: 118, h: 44 },
          ],
      photo,
      panel,
    };
  }
  return { controls, photo, panel };
}

/** What a press on a control does. */
export function press(s: PracticeState, id: string): PracticeState {
  switch (id) {
    case 'crop':
    case 'warm':
      return s.tool === id ? { ...s, tool: '', turn: id === 'crop' ? s.before : s.turn } : { ...s, tool: id, before: s.turn, isSaved: false };
    case 'mirror':
      return { ...s, isMirrored: !s.isMirrored, isSaved: false };
    case 'grey':
      return { ...s, isGrey: !s.isGrey, isSaved: false };
    case 'yes':
    case 'close':
      return { ...s, tool: '' };
    case 'no':
      return { ...s, tool: '', turn: s.before };
    case 'save':
      return { ...s, isSaved: true };
    case 'bin':
      return { ...s, isAsking: true };
    case 'keep':
      return { ...s, isAsking: false };
    case 'delete':
      return { ...s, isAsking: false, isGone: true };
    case 'back':
      return { ...s, isGone: false };
    default:
      return s;
  }
}

/** Moves a range. The dial catches the level position, as a good one does. */
export function drag(s: PracticeState, id: string, value: number): PracticeState {
  if (id === 'warmth') return { ...s, warmth: value };
  const isNear = Math.abs(CROOKED + value) < LEVEL_WITHIN;
  return { ...s, turn: isNear ? -CROOKED : value };
}

function icon(ctx: CanvasRenderingContext2D, name: keyof typeof ICONS, x: number, y: number, size: number, color: string) {
  ctx.save();
  ctx.translate(x - size / 2, y - size / 2);
  ctx.scale(size / 24, size / 24);
  ctx.strokeStyle = color;
  ctx.lineWidth = 1.900;
  ctx.lineCap = 'round';
  ctx.lineJoin = 'round';
  ctx.stroke(new Path2D(ICONS[name]));
  ctx.restore();
}

function box(ctx: CanvasRenderingContext2D, r: Rect, radius: number, fill: string, line?: string) {
  ctx.beginPath();
  ctx.roundRect(r.x, r.y, r.w, r.h, radius);
  ctx.fillStyle = fill;
  ctx.fill();
  if (line) {
    ctx.strokeStyle = line;
    ctx.lineWidth = 1;
    ctx.stroke();
  }
}

function photograph(ctx: CanvasRenderingContext2D, image: CanvasImageSource, s: PracticeState, r: Rect) {
  const angle = (tilt(s) * Math.PI) / 180;
  const zoom = Math.cos(Math.abs(angle)) + Math.sin(Math.abs(angle)) * 1.5;
  ctx.save();
  ctx.beginPath();
  ctx.roundRect(r.x, r.y, r.w, r.h, 4);
  ctx.clip();
  ctx.save();
  ctx.translate(r.x + r.w / 2, r.y + r.h / 2);
  ctx.rotate(angle);
  ctx.scale(s.isMirrored ? -zoom : zoom, zoom);
  ctx.drawImage(image, -r.w / 2, -r.h / 2, r.w, r.h);
  ctx.restore();
  if (s.isGrey) {
    ctx.globalCompositeOperation = 'saturation';
    ctx.fillStyle = '#808080';
    ctx.fillRect(r.x, r.y, r.w, r.h);
  }
  if (s.warmth !== 0) {
    ctx.globalCompositeOperation = 'soft-light';
    ctx.globalAlpha = Math.abs(s.warmth) / 130;
    ctx.fillStyle = s.warmth > 0 ? '#FF9A2E' : '#2E7BFF';
    ctx.fillRect(r.x, r.y, r.w, r.h);
  }
  ctx.restore();
}

function grid(ctx: CanvasRenderingContext2D, r: Rect) {
  ctx.save();
  ctx.strokeStyle = 'rgba(255,255,255,.75)';
  ctx.lineWidth = 1;
  ctx.beginPath();
  for (let i = 1; i < 6; i++) {
    ctx.moveTo(r.x, r.y + (r.h / 6) * i);
    ctx.lineTo(r.x + r.w, r.y + (r.h / 6) * i);
  }
  for (let i = 1; i < 3; i++) {
    ctx.moveTo(r.x + (r.w / 3) * i, r.y);
    ctx.lineTo(r.x + (r.w / 3) * i, r.y + r.h);
  }
  ctx.stroke();
  ctx.lineWidth = 3;
  ctx.strokeStyle = '#fff';
  ctx.strokeRect(r.x + 1, r.y + 1, r.w - 2, r.h - 2);
  ctx.restore();
}

function range(ctx: CanvasRenderingContext2D, c: Control) {
  const { min, max, value } = c.range!;
  const y = c.y + c.h / 2 + 8;
  const at = (v: number) => c.x + 14 + ((v - min) / (max - min)) * (c.w - 28);
  ctx.textAlign = 'center';
  if (c.id === 'dial') {
    for (let i = 0; i <= 40; i++) {
      const isLong = i % 10 === 0;
      ctx.fillStyle = isLong ? INK : '#B9B5AE';
      ctx.fillRect(at(min + i / 2) - 0.75, y - (isLong ? 10 : 6), 1.5, isLong ? 20 : 12);
    }
    box(ctx, { x: at(value) - 6, y: y - 17, w: 12, h: 34 }, 6, INK, '#fff');
    ctx.fillStyle = INK;
    ctx.font = '600 14px Lexend, sans-serif';
    ctx.fillText(`${value > 0 ? '+' : ''}${value.toFixed(1)}°`, c.x + c.w / 2, c.y + 10);
    return;
  }
  const slope = ctx.createLinearGradient(c.x, 0, c.x + c.w, 0);
  slope.addColorStop(0, '#6EA4E8');
  slope.addColorStop(0.5, '#DDD9D2');
  slope.addColorStop(1, '#F0A24A');
  box(ctx, { x: c.x + 14, y: y - 3, w: c.w - 28, h: 6 }, 3, slope as unknown as string);
  ctx.beginPath();
  ctx.arc(at(value), y, 11, 0, Math.PI * 2);
  ctx.fillStyle = '#fff';
  ctx.fill();
  ctx.strokeStyle = INK;
  ctx.lineWidth = 2;
  ctx.stroke();
  ctx.fillStyle = INK;
  ctx.font = '500 14px Lexend, sans-serif';
  ctx.fillText(c.label, c.x + c.w / 2, c.y + 10);
}

/** Draws the whole program. */
export function draw(ctx: CanvasRenderingContext2D, image: CanvasImageSource | null, s: PracticeState, w: number, h: number) {
  const { controls, photo, panel } = layout(s, w, h);
  const isNarrow = w < 620;
  const head = isNarrow ? 48 : 54;
  ctx.textBaseline = 'middle';
  ctx.fillStyle = CHROME;
  ctx.fillRect(0, 0, w, h);
  ctx.fillStyle = MAT;
  if (isNarrow) ctx.fillRect(0, head, w, h - head - 58);
  else ctx.fillRect(66, head, w - 66, h - head);
  ctx.fillStyle = LINE;
  ctx.fillRect(0, head - 1, w, 1);

  ctx.textAlign = 'left';
  ctx.fillStyle = INK;
  ctx.font = '600 15px Lexend, sans-serif';
  ctx.fillText('Boathouse', 20, head / 2);
  const after = 20 + ctx.measureText('Boathouse').width + 12;
  ctx.fillStyle = QUIET;
  ctx.font = '400 14px Lexend, sans-serif';
  ctx.fillText(s.isSaved ? 'Copy saved' : 'June evening', after, head / 2);

  if (s.isGone) box(ctx, photo, 4, '#E1DDD5');
  else if (image) photograph(ctx, image, s, photo);
  if (s.tool === 'crop' && !s.isGone) grid(ctx, photo);

  if (panel) {
    ctx.fillStyle = CHROME;
    ctx.fillRect(panel.x, panel.y, panel.w, panel.h);
    ctx.fillStyle = LINE;
    ctx.fillRect(panel.x, panel.y, panel.w, 1);
  }

  if (s.isAsking || s.isGone) {
    if (s.isAsking) {
      ctx.fillStyle = 'rgba(30,28,34,.45)';
      ctx.fillRect(0, 0, w, h);
      box(ctx, { x: photo.x + photo.w / 2 - 156, y: photo.y + photo.h / 2 - 84, w: 312, h: 134 }, 16, '#fff');
    }
    ctx.textAlign = 'center';
    ctx.fillStyle = INK;
    ctx.font = '600 16px Lexend, sans-serif';
    ctx.fillText(s.isGone ? 'The photo is deleted' : 'Delete this photo for good?', photo.x + photo.w / 2, photo.y + photo.h / 2 - 48);
  }

  for (const c of controls) {
    if (c.range) {
      range(ctx, c);
      continue;
    }
    const tone = c.tone ?? 'plain';
    const fill = { plain: c.text ? '#EFECE6' : '', strong: INK, chosen: '#DAD6CD', red: '#C2372B' }[tone];
    if (fill) box(ctx, c, c.text ? 12 : c.w / 3.4, fill);
    const color = tone === 'strong' || tone === 'red' ? '#fff' : INK;
    if (c.icon) icon(ctx, c.icon, c.x + c.w / 2, c.y + c.h / 2, 22, color);
    if (c.text) {
      ctx.textAlign = 'center';
      ctx.fillStyle = color;
      ctx.font = '600 15px Lexend, sans-serif';
      ctx.fillText(c.text, c.x + c.w / 2, c.y + c.h / 2 + 1);
    }
  }
}
