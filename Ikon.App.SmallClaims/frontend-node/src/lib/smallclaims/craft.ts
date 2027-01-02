import { CARDBOARD_DARK, INK } from './palette';

export type Ctx = CanvasRenderingContext2D;

/** A random source that gives the same numbers every time, so that a texture doesn't flicker when it is made again. */
export function seeded(seed: number): () => number {
  let s = seed >>> 0 || 1;
  return () => {
    s = (Math.imul(s, 1664525) + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

function shade(hex: string, by: number): string {
  const n = parseInt(hex.slice(1), 16);
  const part = (shift: number) => Math.max(0, Math.min(255, Math.round(((n >> shift) & 255) * (1 + by))));
  return `rgb(${part(16)},${part(8)},${part(0)})`;
}

const textures = new Map<string, CanvasPattern>();

function tile(key: string, ctx: Ctx, size: number, paint: (c: Ctx, random: () => number) => void): CanvasPattern {
  const known = textures.get(key);
  if (known) return known;
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = size;
  const c = canvas.getContext('2d')!;
  paint(c, seeded(key.length * 7919 + size));
  const pattern = ctx.createPattern(canvas, 'repeat')!;
  textures.set(key, pattern);
  return pattern;
}

/** Felt: a flat colour full of short fibres that lie every way. */
export function felt(ctx: Ctx, color: string): CanvasPattern {
  return tile(`felt${color}`, ctx, 128, (c, random) => {
    c.fillStyle = color;
    c.fillRect(0, 0, 128, 128);
    c.lineCap = 'round';
    for (let i = 0; i < 900; i++) {
      const x = random() * 128;
      const y = random() * 128;
      const a = random() * Math.PI;
      const long = 2 + random() * 5;
      c.strokeStyle = random() < 0.5 ? 'rgba(255,255,255,0.10)' : 'rgba(0,0,0,0.10)';
      c.lineWidth = 0.6 + random() * 0.8;
      c.beginPath();
      c.moveTo(x, y);
      c.lineTo(x + Math.cos(a) * long, y + Math.sin(a) * long);
      c.stroke();
    }
  });
}

/** Corrugated card: faint ribs, with specks of the pulp it was made of. */
export function card(ctx: Ctx, color: string, ribs = true): CanvasPattern {
  return tile(`card${color}${ribs}`, ctx, 96, (c, random) => {
    c.fillStyle = color;
    c.fillRect(0, 0, 96, 96);
    if (ribs) {
      for (let x = 0; x < 96; x += 8) {
        c.fillStyle = 'rgba(0,0,0,0.045)';
        c.fillRect(x, 0, 3, 96);
        c.fillStyle = 'rgba(255,255,255,0.05)';
        c.fillRect(x + 4, 0, 2, 96);
      }
    }
    for (let i = 0; i < 260; i++) {
      c.fillStyle = random() < 0.6 ? 'rgba(90,60,25,0.10)' : 'rgba(255,255,255,0.10)';
      c.fillRect(random() * 96, random() * 96, 1 + random() * 2, 1);
    }
  });
}

export function blob(ctx: Ctx, x: number, y: number, rx: number, ry: number) {
  ctx.beginPath();
  ctx.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2);
}

export function box(ctx: Ctx, x: number, y: number, w: number, h: number, r: number) {
  ctx.beginPath();
  ctx.roundRect(x, y, w, h, r);
}

/** Fills the path with a material and lays a soft shadow under it, as a cut-out lying on the stage. */
export function patch(ctx: Ctx, material: CanvasPattern | string, lift = 10, edge = 'rgba(0,0,0,0.16)') {
  ctx.save();
  ctx.shadowColor = 'rgba(40,25,10,0.35)';
  ctx.shadowBlur = lift;
  ctx.shadowOffsetY = lift * 0.5;
  ctx.fillStyle = material;
  ctx.fill();
  ctx.restore();
  ctx.save();
  ctx.clip();
  ctx.lineWidth = 7;
  ctx.strokeStyle = edge;
  ctx.stroke();
  ctx.restore();
}

/** Sews along the path with a running stitch. */
export function seam(ctx: Ctx, color: string, width = 2.4) {
  ctx.save();
  ctx.setLineDash([9, 7]);
  ctx.lineCap = 'round';
  ctx.lineWidth = width;
  ctx.strokeStyle = color;
  ctx.stroke();
  ctx.restore();
}

/** A round piece of felt with a seam a little inside its edge. */
export function feltBlob(ctx: Ctx, material: CanvasPattern, x: number, y: number, rx: number, ry: number, stitch = '', lift = 10) {
  blob(ctx, x, y, rx, ry);
  patch(ctx, material, lift);
  if (stitch && rx > 12 && ry > 12) {
    blob(ctx, x, y, rx - 7, ry - 7);
    seam(ctx, stitch);
  }
}

export function feltBox(ctx: Ctx, material: CanvasPattern, x: number, y: number, w: number, h: number, r: number, stitch = '', lift = 10) {
  box(ctx, x, y, w, h, r);
  patch(ctx, material, lift);
  if (stitch && w > 24 && h > 24) {
    box(ctx, x + 7, y + 7, w - 14, h - 14, Math.max(0, r - 6));
    seam(ctx, stitch);
  }
}

/** A piece of card cut by hand: the edge is darker where the knife went. */
export function cutCard(ctx: Ctx, material: CanvasPattern, lift = 14) {
  patch(ctx, material, lift, 'rgba(90,55,20,0.3)');
  ctx.save();
  ctx.lineWidth = 2;
  ctx.strokeStyle = CARDBOARD_DARK;
  ctx.globalAlpha = 0.5;
  ctx.stroke();
  ctx.restore();
}

/** A button for an eye, with four holes. A lid of felt comes down over it. */
export function buttonEye(ctx: Ctx, x: number, y: number, r: number, lid: number, lidMaterial: CanvasPattern | string, slant = 0) {
  ctx.save();
  ctx.translate(x, y);
  blob(ctx, 0, 0, r, r);
  ctx.fillStyle = INK;
  ctx.shadowColor = 'rgba(0,0,0,0.3)';
  ctx.shadowBlur = 4;
  ctx.shadowOffsetY = 2;
  ctx.fill();
  ctx.shadowColor = 'transparent';
  blob(ctx, 0, 0, r * 0.72, r * 0.72);
  ctx.strokeStyle = 'rgba(255,255,255,0.22)';
  ctx.lineWidth = r * 0.12;
  ctx.stroke();
  ctx.fillStyle = 'rgba(255,255,255,0.75)';
  for (const [hx, hy] of [[-0.25, -0.25], [0.25, -0.25], [-0.25, 0.25], [0.25, 0.25]]) {
    blob(ctx, hx * r, hy * r, r * 0.11, r * 0.11);
    ctx.fill();
  }
  blob(ctx, -r * 0.35, -r * 0.42, r * 0.18, r * 0.11);
  ctx.fillStyle = 'rgba(255,255,255,0.5)';
  ctx.fill();
  if (lid > 0.02) {
    ctx.rotate(slant);
    ctx.beginPath();
    ctx.rect(-r * 1.3, -r * 1.3, r * 2.6, r * 2.6 * lid);
    ctx.clip();
    blob(ctx, 0, 0, r * 1.16, r * 1.16);
    ctx.fillStyle = lidMaterial;
    ctx.fill();
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = 'rgba(0,0,0,0.25)';
    ctx.stroke();
  }
  ctx.restore();
}

/** Words written with a marker. */
export function marker(ctx: Ctx, text: string, x: number, y: number, size: number, color = INK, widest = 0, align: CanvasTextAlign = 'center') {
  ctx.save();
  ctx.font = `${size}px "Permanent Marker", "Comic Sans MS", cursive`;
  ctx.textAlign = align;
  ctx.textBaseline = 'middle';
  ctx.fillStyle = color;
  if (widest > 0) {
    const wide = ctx.measureText(text).width;
    if (wide > widest) {
      ctx.font = `${Math.max(9, (size * widest) / wide)}px "Permanent Marker", "Comic Sans MS", cursive`;
    }
  }
  ctx.fillText(text, x, y);
  ctx.restore();
}

export { shade };
