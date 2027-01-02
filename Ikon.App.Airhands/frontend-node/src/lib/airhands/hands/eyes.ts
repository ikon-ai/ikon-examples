import type { PicturePoint } from '../rules/gestures';
import type { FromWorker } from './eyes-worker';

const MODEL = '/hands/hand_landmarker.task';

/** Why the camera can't be used: not allowed, none there, there but not to be opened, or the hand finder did not start. */
export type EyesProblem = 'denied' | 'missing' | 'busy' | 'broken';

/** What the camera saw in one picture. */
export interface Sight {
  hands: PicturePoint[][];
  /** When the picture was taken, in seconds of the page's clock. */
  time: number;
  aspect: number;
  /** Milliseconds the hand finder took. */
  tookMs: number;
}

/** Watches the camera for hands. The pictures go to a worker in this page and nowhere else. */
export class Eyes {
  private readonly video = document.createElement('video');
  private worker: Worker | null = null;
  private stream: MediaStream | null = null;
  private isBusy = false;
  private isClosed = false;
  private hasWarned = false;

  constructor(private readonly onSight: (sight: Sight) => void) {
    this.video.muted = true;
    this.video.playsInline = true;
  }

  /** Asks for the camera and loads the model at the same time. Returns what went wrong, or null. */
  async open(onAllowed: () => void): Promise<EyesProblem | null> {
    // A model that did not arrive is told as 'broken' below, once the camera has answered
    const model = fetch(MODEL).then(async (r) => (r.ok ? new Uint8Array(await r.arrayBuffer()) : null)).catch(() => null);
    try {
      this.stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: 'user', width: { ideal: 640 }, height: { ideal: 480 }, frameRate: { ideal: 60, min: 15 } } });
    } catch (e) {
      const name = e instanceof DOMException ? e.name : '';
      return name === 'NotAllowedError' || name === 'SecurityError' ? 'denied' : name === 'NotFoundError' || name === 'OverconstrainedError' ? 'missing' : 'busy';
    }
    onAllowed();
    const bytes = await model;
    if (this.isClosed) return this.close();
    this.video.srcObject = this.stream;
    // A browser may refuse to play, and then the camera must not stay on behind "Getting ready"
    const isPlaying = await this.video.play().then(
      () => true,
      () => false,
    );
    if (!isPlaying || !bytes || !(await this.startWorker(bytes))) {
      this.close();
      return 'broken';
    }
    this.watch();
    return null;
  }

  close(): null {
    this.isClosed = true;
    this.stream?.getTracks().forEach((t) => t.stop());
    this.worker?.terminate();
    this.video.srcObject = null;
    return null;
  }

  private startWorker(model: Uint8Array): Promise<boolean> {
    this.worker = new Worker(new URL('./eyes-worker.ts', import.meta.url), { type: 'module' });
    return new Promise((resolve) => {
      this.worker!.onerror = () => resolve(false);
      this.worker!.onmessage = (e: MessageEvent<FromWorker>) => {
        if (e.data.kind === 'hands') this.hear(e.data);
        else {
          if (e.data.kind === 'failed') console.warn('The hand model did not start:', e.data.why);
          resolve(e.data.kind === 'ready');
        }
      };
      this.worker!.postMessage({ model }, [model.buffer]);
    });
  }

  private hear({ hands, time, aspect, tookMs, why }: Extract<FromWorker, { kind: 'hands' }>) {
    this.isBusy = false;
    if (this.isClosed) return;
    // Once, because a graphics card that is gone fails on every picture
    if (why && !this.hasWarned) {
      this.hasWarned = true;
      console.warn('The hand model could not read a picture:', why);
    }
    this.onSight({ hands: hands.map((h) => Array.from({ length: h.length / 3 }, (_, i) => ({ x: h[i * 3], y: h[i * 3 + 1], z: h[i * 3 + 2] }))), time, aspect, tookMs });
  }

  private watch() {
    const look = async () => {
      if (this.isClosed) return;
      // A frame that comes while the worker is busy is skipped, so the hands are never seen late
      if (!this.isBusy && this.video.readyState >= 2) {
        this.isBusy = true;
        const time = performance.now() / 1000;
        try {
          const height = Math.min(360, this.video.videoHeight);
          const frame = await createImageBitmap(this.video, { resizeHeight: height, resizeWidth: Math.round((this.video.videoWidth / this.video.videoHeight) * height) });
          this.worker?.postMessage({ frame, time }, [frame]);
        } catch {
          // The camera had no picture yet, and the next frame comes soon
          this.isBusy = false;
        }
      }
      if ('requestVideoFrameCallback' in this.video) this.video.requestVideoFrameCallback(() => void look());
      else setTimeout(() => void look(), 33);
    };
    void look();
  }
}
