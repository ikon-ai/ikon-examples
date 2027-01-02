import { type Campaign, type PieceId, type Product } from './campaign';
import { loadType } from './type';

export type Cut = { image: HTMLImageElement; dark: HTMLCanvasElement; pad: number };

/** What has to be loaded before a campaign can be drawn. */
export interface Loaded {
  cut: Cut;
  scenes: Partial<Record<PieceId, HTMLImageElement>>;
}

const images = new Map<string, Promise<HTMLImageElement>>();
const cuts = new Map<string, Promise<Cut>>();

export function load(url: string): Promise<HTMLImageElement> {
  const old = images.get(url);
  if (old) return old;
  const image = new Image();
  image.crossOrigin = 'anonymous';
  image.src = url;
  const loading = image.decode().then(() => image);
  images.set(url, loading);
  // The next one who asks tries again
  loading.catch(() => images.delete(url));
  return loading;
}

const SHADOW = 220;

/** The product as a soft dark spot, from which its shadows are made. Blurred by hand, because Safari's canvas has no filter. */
function darken(image: HTMLImageElement): { dark: HTMLCanvasElement; pad: number } {
  const scale = SHADOW / Math.max(image.naturalWidth, image.naturalHeight);
  const [w, h] = [Math.max(8, Math.round(image.naturalWidth * scale)), Math.max(8, Math.round(image.naturalHeight * scale))];
  const pad = Math.round(SHADOW * 0.14);
  const dark = document.createElement('canvas');
  dark.width = w + pad * 2;
  dark.height = h + pad * 2;
  const ctx = dark.getContext('2d', { willReadFrequently: true })!;
  ctx.drawImage(image, pad, pad, w, h);
  const pixels = ctx.getImageData(0, 0, dark.width, dark.height);
  let alpha = new Float32Array(dark.width * dark.height);
  for (let i = 0; i < alpha.length; i++) alpha[i] = pixels.data[i * 4 + 3] ?? 0;
  for (let pass = 0; pass < 3; pass++) alpha = blur(alpha, dark.width, dark.height, Math.round(pad / 5));
  for (let i = 0; i < alpha.length; i++) {
    pixels.data.fill(0, i * 4, i * 4 + 3);
    pixels.data[i * 4 + 3] = alpha[i] ?? 0;
  }
  ctx.putImageData(pixels, 0, 0);
  return { dark, pad: pad / scale };
}

function blur(from: Float32Array<ArrayBuffer>, w: number, h: number, r: number): Float32Array<ArrayBuffer> {
  const across = new Float32Array(from.length);
  const down = new Float32Array(from.length);
  const run = (to: Float32Array, source: Float32Array, lines: number, length: number, line: number, step: number) => {
    for (let l = 0; l < lines; l++) {
      let sum = 0;
      for (let i = -r; i < length; i++) {
        if (i + r < length) sum += source[l * line + (i + r) * step] ?? 0;
        if (i - r - 1 >= 0) sum -= source[l * line + (i - r - 1) * step] ?? 0;
        if (i >= 0) to[l * line + i * step] = sum / (r * 2 + 1);
      }
    }
  };
  run(across, from, h, w, w, 1);
  run(down, across, w, h, 1, w);
  return down;
}

export function loadCut(product: Product): Promise<Cut> {
  const old = cuts.get(product.url);
  if (old) return old;
  const loading = load(product.url).then((image) => ({ image, ...darken(image) }));
  cuts.set(product.url, loading);
  loading.catch(() => cuts.delete(product.url));
  return loading;
}

/** Loads a campaign's pictures. A scene that doesn't arrive is left out, and its piece is drawn in the campaign's colours. */
export async function loadCampaign(campaign: Campaign, isLarge: boolean): Promise<Loaded> {
  const [cut, , ...scenes] = await Promise.all([
    loadCut(campaign.product),
    loadType(campaign.look.typeface),
    ...Object.entries(campaign.scenes).map(async ([piece, scene]) => {
      const url = (isLarge && scene.large) || scene.url;
      if (!url) return null;
      try {
        return [piece, await load(url)] as const;
      } catch (error) {
        console.warn(`The scene of ${piece} did not load`, error);
        return null;
      }
    }),
  ]);
  return { cut, scenes: Object.fromEntries(scenes.filter((s) => s !== null)) };
}
