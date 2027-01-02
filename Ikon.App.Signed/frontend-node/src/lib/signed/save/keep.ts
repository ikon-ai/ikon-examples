import { PAGE, pagesFor } from '../card';
import type { CardData } from '../example';
import { drawCover, drawPage } from '../paint/page';

/** Pixels for each unit of a page. On paper as large as A5 this is a little over 300 dots an inch. */
const SHARP = 1.8;

/** The pages in the order somebody turns them, each drawn when it is asked for. */
function* pagesOf({ cover, spots, signatures }: CardData, sharp: number) {
  const canvas = document.createElement('canvas');
  canvas.width = PAGE.width * sharp;
  canvas.height = PAGE.height * sharp;
  const ctx = canvas.getContext('2d')!;
  ctx.scale(sharp, sharp);
  drawCover(ctx, null, cover);
  yield canvas;
  const count = pagesFor(spots);
  for (let page = 0; page < count; page++) {
    // An empty last page isn't worth its paper
    if (page === count - 1 && !spots.some((s) => s.page === page)) return;
    drawPage(ctx, null, page, cover.inside, spots, signatures);
    yield canvas;
  }
}

const toBytes = async (canvas: HTMLCanvasElement, quality: number) => {
  const blob = await new Promise<Blob | null>((done) => canvas.toBlob(done, 'image/jpeg', quality));
  if (!blob) throw new Error('A page could not be drawn');
  return new Uint8Array(await blob.arrayBuffer());
};

/** The whole card as a PDF of A5 pages. */
export async function toPdf(card: CardData): Promise<Blob> {
  const [wide, high] = [419.53, 595.28];
  const parts: BlobPart[] = [];
  const places: number[] = [];
  let length = 0;
  const write = (part: string | Uint8Array<ArrayBuffer>) => {
    const bytes = typeof part === 'string' ? new TextEncoder().encode(part) : part;
    parts.push(bytes);
    length += bytes.length;
  };
  const begin = (number: number) => {
    places[number] = length;
    write(`${number} 0 obj\n`);
  };
  write('%PDF-1.4\n');
  const kids: number[] = [];
  let next = 3;
  for (const canvas of pagesOf(card, SHARP)) {
    const jpeg = await toBytes(canvas, 0.9);
    const [page, image, content] = [next++, next++, next++];
    kids.push(page);
    // A page of the card is a little lower than A5, so it is made a little wider than the paper
    const scale = Math.max(wide / PAGE.width, high / PAGE.height);
    const [w, h] = [PAGE.width * scale, PAGE.height * scale];
    const draw = `q ${w.toFixed(2)} 0 0 ${h.toFixed(2)} ${((wide - w) / 2).toFixed(2)} ${((high - h) / 2).toFixed(2)} cm /Page Do Q`;
    begin(page);
    write(`<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${wide} ${high}] /Resources << /XObject << /Page ${image} 0 R >> >> /Contents ${content} 0 R >>\nendobj\n`);
    begin(image);
    write(`<< /Type /XObject /Subtype /Image /Width ${canvas.width} /Height ${canvas.height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${jpeg.length} >>\nstream\n`);
    write(jpeg);
    write('\nendstream\nendobj\n');
    begin(content);
    write(`<< /Length ${draw.length} >>\nstream\n${draw}\nendstream\nendobj\n`);
  }
  begin(1);
  write('<< /Type /Catalog /Pages 2 0 R >>\nendobj\n');
  begin(2);
  write(`<< /Type /Pages /Kids [${kids.map((k) => `${k} 0 R`).join(' ')}] /Count ${kids.length} >>\nendobj\n`);
  const table = length;
  write(`xref\n0 ${next}\n0000000000 65535 f \n${places.slice(1).map((p) => `${String(p).padStart(10, '0')} 00000 n \n`).join('')}trailer\n<< /Size ${next} /Root 1 0 R >>\nstartxref\n${table}\n%%EOF\n`);
  return new Blob(parts, { type: 'application/pdf' });
}

/** All pages side by side in one picture, to print large or to hang on a wall. */
export async function toPicture(card: CardData): Promise<Blob> {
  const count = [...pagesOf(card, 0.02)].length;
  const columns = Math.ceil(Math.sqrt(count * 1.4));
  const rows = Math.ceil(count / columns);
  // Phones refuse pictures that are much larger
  const sharp = Math.min(1.2, 5600 / (columns * PAGE.width), 5600 / (rows * PAGE.height));
  const gap = 60 * sharp;
  const sheet = document.createElement('canvas');
  sheet.width = columns * (PAGE.width * sharp + gap) + gap;
  sheet.height = rows * (PAGE.height * sharp + gap) + gap;
  const ctx = sheet.getContext('2d')!;
  ctx.fillStyle = '#B9A7EA';
  ctx.fillRect(0, 0, sheet.width, sheet.height);
  let i = 0;
  for (const canvas of pagesOf(card, sharp)) {
    ctx.shadowColor = 'rgba(43, 27, 102, 0.35)';
    ctx.shadowBlur = 24 * sharp;
    ctx.shadowOffsetY = 10 * sharp;
    ctx.drawImage(canvas, gap + (i % columns) * (PAGE.width * sharp + gap), gap + Math.floor(i / columns) * (PAGE.height * sharp + gap));
    i++;
  }
  return new Blob([(await toBytes(sheet, 0.92)) as Uint8Array<ArrayBuffer>], { type: 'image/jpeg' });
}

export function saveFile(blob: Blob, name: string) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(blob);
  link.download = name;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(link.href), 60_000);
}
