/** Where the pictures come from: a shared screen, a picture that somebody has chosen, or the practice program. */
import type { Share } from './watch';
import { secretsOn } from './secrets';

/** What the models read best. A larger picture would be made smaller on their side. */
const LONGEST_EDGE = 1568;
const COVER = '#8C8A92';

export interface Means {
  /** The browser can show another program in the page. */
  canShare: boolean;
  /** A small window that stays on top: with buttons, with only a picture, or none. */
  small: 'window' | 'picture' | 'none';
  isPhone: boolean;
}

interface PictureInPicture {
  requestWindow(options: { width: number; height: number }): Promise<Window>;
}

export const pictureInPicture = () => (window as unknown as { documentPictureInPicture?: PictureInPicture }).documentPictureInPicture;

export function meansOf(): Means {
  const isPhone = /Android|iPhone|iPad|Mobile/.test(navigator.userAgent) || (window.matchMedia('(pointer: coarse)').matches && Math.min(screen.width, screen.height) < 820);
  return {
    canShare: !isPhone && typeof navigator.mediaDevices?.getDisplayMedia === 'function',
    small: isPhone ? 'none' : pictureInPicture() ? 'window' : document.pictureInPictureEnabled ? 'picture' : 'none',
    isPhone,
  };
}

/** Asks the browser for a window or a screen. The person chooses which, in the browser's own dialog. */
export async function shareScreen(): Promise<HTMLVideoElement> {
  const options: Record<string, unknown> = {
    video: { frameRate: 10, cursor: 'never' },
    audio: false,
    selfBrowserSurface: 'exclude',
    surfaceSwitching: 'include',
    monitorTypeSurfaces: 'include',
  };
  const Controller = (window as unknown as { CaptureController?: new () => { setFocusBehavior(way: string): void } }).CaptureController;
  const controller = Controller ? new Controller() : null;
  if (controller) options['controller'] = controller;
  const stream = await navigator.mediaDevices.getDisplayMedia(options);
  try {
    // The person asks first and goes to their program after that
    controller?.setFocusBehavior('no-focus-change');
  } catch {
    // Only windows and tabs have a focus to keep; a whole screen refuses this, and nothing is lost
  }
  const video = document.createElement('video');
  video.muted = true;
  video.playsInline = true;
  video.srcObject = stream;
  await video.play();
  return video;
}

export function stopSharing(video: HTMLVideoElement) {
  for (const track of (video.srcObject as MediaStream | null)?.getTracks() ?? []) track.stop();
  video.srcObject = null;
}

/** A page that is hidden behind other windows still gets frames this way, where the browser has it. */
export async function frameOf(video: HTMLVideoElement): Promise<CanvasImageSource> {
  const Grabber = (window as unknown as { ImageCapture?: new (track: MediaStreamTrack) => { grabFrame(): Promise<ImageBitmap> } }).ImageCapture;
  const track = (video.srcObject as MediaStream | null)?.getVideoTracks()[0];
  if (document.hidden && Grabber && track?.readyState === 'live') {
    try {
      return await new Grabber(track).grabFrame();
    } catch {
      // The element still has the last frame it drew
    }
  }
  return video;
}

export function sizeOf(source: CanvasImageSource): [number, number] {
  if (source instanceof HTMLVideoElement) return [source.videoWidth, source.videoHeight];
  if (source instanceof HTMLImageElement) return [source.naturalWidth, source.naturalHeight];
  const other = source as ImageBitmap | HTMLCanvasElement;
  return [other.width, other.height];
}

function smaller(from: HTMLCanvasElement, longest: number): HTMLCanvasElement {
  const scale = longest / Math.max(from.width, from.height);
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(from.width * scale);
  canvas.height = Math.round(from.height * scale);
  const ctx = canvas.getContext('2d')!;
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(from, 0, 0, canvas.width, canvas.height);
  return canvas;
}

export interface Taken {
  canvas: HTMLCanvasElement;
  jpeg: Uint8Array<ArrayBuffer>;
  /** How many places were covered because they look like a password or a card number. */
  found: number;
}

/** Takes a picture and paints over everything that must not leave this computer. What comes out is all that is ever sent. Secrets are always looked for at one size, and a smaller picture is made from the covered one: what is covered for the AI is covered for friends too. */
export async function take(source: CanvasImageSource, covers: Share[], findsSecrets: boolean, quality = 0.86, longest = LONGEST_EDGE): Promise<Taken> {
  const [w, h] = sizeOf(source);
  const scale = Math.min(1, LONGEST_EDGE / Math.max(w, h));
  let canvas = document.createElement('canvas');
  canvas.width = Math.round(w * scale);
  canvas.height = Math.round(h * scale);
  const ctx = canvas.getContext('2d', { willReadFrequently: true })!;
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(source, 0, 0, canvas.width, canvas.height);
  const secrets = findsSecrets ? secretsOn(ctx.getImageData(0, 0, canvas.width, canvas.height)) : [];
  ctx.fillStyle = COVER;
  for (const s of secrets) ctx.fillRect(s.x, s.y, s.w, s.h);
  for (const c of covers) ctx.fillRect(c.left * canvas.width, c.top * canvas.height, (c.right - c.left) * canvas.width, (c.bottom - c.top) * canvas.height);
  if (longest < Math.max(canvas.width, canvas.height)) canvas = smaller(canvas, longest);
  const blob = await new Promise<Blob | null>((done) => canvas.toBlob(done, 'image/jpeg', quality));
  if (!blob) throw new Error('The browser could not make a picture');
  return { canvas, jpeg: new Uint8Array(await blob.arrayBuffer()), found: secrets.length };
}

// Screens beside the first one begin this far away at least, and a menu bar is lower than this
const NEXT_SCREEN = 200;

/** Where one of our own windows is on a shared screen. Null when only a window or a tab is shared. */
export function ownWindowOn(video: HTMLVideoElement, own: Window): Share | null {
  const [track] = (video.srcObject as MediaStream).getVideoTracks();
  if (track?.getSettings().displaySurface !== 'monitor') return null;
  const { width, height } = own.screen;
  const { availLeft = 0, availTop = 0 } = own.screen as Screen & { availLeft?: number; availTop?: number };
  const x = own.screenX - (Math.abs(availLeft) >= NEXT_SCREEN ? availLeft : 0);
  const y = own.screenY - (Math.abs(availTop) >= NEXT_SCREEN ? availTop : 0);
  const share = (v: number) => Math.max(0, Math.min(1, v));
  const at = { left: share(x / width), top: share(y / height), right: share((x + own.outerWidth) / width), bottom: share((y + own.outerHeight) / height) };
  return at.right > at.left && at.bottom > at.top ? at : null;
}
