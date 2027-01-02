import { type Campaign, ORDER, type PieceId, PIECES, type Words } from './campaign';
import { draw, FILM_SECONDS } from './draw';
import { markAsMade } from './mark';
import { type Loaded, loadCampaign } from './pictures';
import { zip } from './zip';

const FRAMES = 30;

function toBlob(canvas: HTMLCanvasElement): Promise<Blob> {
  return new Promise((resolve, reject) => canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('The picture could not be encoded'))), 'image/jpeg', 0.93));
}

function canvasOf(id: PieceId): CanvasRenderingContext2D {
  const canvas = document.createElement('canvas');
  canvas.width = PIECES[id].w;
  canvas.height = PIECES[id].h;
  return canvas.getContext('2d')!;
}

async function makePicture(id: PieceId, campaign: Campaign, loaded: Loaded): Promise<Blob> {
  const ctx = canvasOf(id);
  draw(ctx, id, campaign, loaded);
  const jpeg = await toBlob(ctx.canvas);
  return loaded.scenes[id] ? markAsMade(jpeg) : jpeg;
}

/** Makes the moving ad picture by picture, so that no computer is too slow for it. */
async function makeFilm(campaign: Campaign, loaded: Loaded): Promise<{ blob: Blob; type: string }> {
  const { BufferTarget, CanvasSource, getFirstEncodableVideoCodec, Mp4OutputFormat, Output, QUALITY_HIGH, WebMOutputFormat } = await import('mediabunny');
  const ctx = canvasOf('Film');
  const size = { width: ctx.canvas.width, height: ctx.canvas.height };
  // Every phone and every ad site plays H.264. A browser that can't write it makes a WebM
  const codec = await getFirstEncodableVideoCodec(['avc', 'vp9', 'vp8'], size);
  if (!codec) throw new Error('This browser can not write video');
  const isMp4 = codec === 'avc';
  const output = new Output({ format: isMp4 ? new Mp4OutputFormat() : new WebMOutputFormat(), target: new BufferTarget() });
  const source = new CanvasSource(ctx.canvas, { codec, bitrate: QUALITY_HIGH });
  output.addVideoTrack(source, { frameRate: FRAMES });
  if (loaded.scenes.Post) output.setMetadataTags({ comment: 'The place around the product was made with AI' });
  await output.start();
  for (let i = 0; i < FILM_SECONDS * FRAMES; i++) {
    draw(ctx, 'Film', campaign, loaded, i / FRAMES);
    await source.add(i / FRAMES, 1 / FRAMES);
  }
  await output.finalize();
  if (!output.target.buffer) throw new Error('The film is empty');
  return { blob: new Blob([output.target.buffer], { type: isMp4 ? 'video/mp4' : 'video/webm' }), type: isMp4 ? 'mp4' : 'webm' };
}

function save(blob: Blob, name: string): void {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(blob);
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 60_000);
}

const nameOf = (words: Words) => (words.Name ?? '').normalize('NFKD').replace(/[^\w ]/g, '').trim().replace(/ +/g, '-').toLowerCase() || 'campaign';

/** Downloads one piece, or all of them in every language with the words and the product. */
export async function take(campaign: Campaign, others: { language: string; words: Words }[], piece: PieceId | null): Promise<void> {
  const loaded = await loadCampaign(campaign, true);
  const name = nameOf(campaign.words);
  const make = async (id: PieceId, of: Campaign) => (id === 'Film' ? await makeFilm(of, loaded) : { blob: await makePicture(id, of, loaded), type: 'jpg' });
  if (piece) {
    const { blob, type } = await make(piece, campaign);
    save(blob, `${name}-${PIECES[piece].file}.${type}`);
    return;
  }
  const files: { name: string; blob: Blob }[] = [];
  for (const { language, words } of others) {
    const folder = others.length > 1 ? `${language}/` : '';
    const of = { ...campaign, language, words };
    for (const id of ORDER) {
      const { blob, type } = await make(id, of);
      files.push({ name: `${folder}${PIECES[id].file}-${PIECES[id].w}x${PIECES[id].h}.${type}`, blob });
    }
    files.push({ name: `${folder}words.txt`, blob: new Blob([Object.values(words).filter(Boolean).join('\n\n')]) });
  }
  files.push({ name: 'product.png', blob: await (await fetch(campaign.product.url)).blob() });
  save(await zip(files), `${name}.zip`);
}
