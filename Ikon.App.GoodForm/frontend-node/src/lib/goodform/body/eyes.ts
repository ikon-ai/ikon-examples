import { IKON_CAPTURE_EXCLUDE_ATTRIBUTE } from '@ikonai/sdk';
import { JOINTS, type Body } from './joints';
import type { FromWorker } from './eyes-worker';

const MODEL = '/pose/pose_landmarker_lite.task';

/** Why the camera can't be used: not allowed, none there, there but not to be opened, or the body finder did not start. */
export type EyesProblem = 'denied' | 'missing' | 'busy' | 'broken';

/** What the camera saw in one picture. */
export interface Sight {
  /** The joints in metres, or null when no body was found. */
  body: Body | null;
  /** Where each joint is in the picture, x and y from 0 to 1. */
  picture: Float32Array | null;
  /** When the picture was taken, in seconds of the page's clock. */
  time: number;
  aspect: number;
  /** Milliseconds the body finder took. */
  tookMs: number;
}

/** Watches the camera for a body. The pictures go to a worker in this page and nowhere else. */
export class Eyes {
  /** Shows the camera's picture on this page. It is never drawn anywhere else or sent anywhere, and it is marked so that a screenshot of the page leaves it out. */
  readonly video = document.createElement('video');
  private worker: Worker | null = null;
  private stream: MediaStream | null = null;
  private isBusy = false;
  private isClosed = false;
  private hasWarned = false;

  constructor(private readonly onSight: (sight: Sight) => void) {
    this.video.muted = true;
    this.video.playsInline = true;
    // The platform's screenshot for a feedback report copies the current frame of every video on the page. This one it must leave out
    this.video.setAttribute(IKON_CAPTURE_EXCLUDE_ATTRIBUTE, '');
  }

  /** Asks for the camera and loads the model at the same time. Returns what went wrong, or null. */
  async open(onAllowed: () => void): Promise<EyesProblem | null> {
    // A model that did not arrive is told as 'broken' below, once the camera has answered
    const model = fetch(MODEL).then(async (r) => (r.ok ? new Uint8Array(await r.arrayBuffer()) : null)).catch(() => null);
    try {
      // A picture shaped like the page, so that it fills it. A camera that has no such shape gives its own, and the page shows all of it
      const shape = Math.max(0.45, Math.min(2.2, window.innerWidth / Math.max(1, window.innerHeight)));
      this.stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: 'user', aspectRatio: { ideal: shape }, height: { ideal: 720 }, frameRate: { ideal: 30, min: 15 } } });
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
        if (e.data.kind === 'pose') this.hear(e.data);
        else {
          if (e.data.kind === 'failed') console.warn('The pose model did not start:', e.data.why);
          resolve(e.data.kind === 'ready');
        }
      };
      this.worker!.postMessage({ model }, [model.buffer]);
    });
  }

  private hear({ world, picture, time, aspect, tookMs, why }: Extract<FromWorker, { kind: 'pose' }>) {
    this.isBusy = false;
    if (this.isClosed) return;
    // Once, because a graphics card that is gone fails on every picture
    if (why && !this.hasWarned) {
      this.hasWarned = true;
      console.warn('The pose model could not read a picture:', why);
    }
    let body: Body | null = null;
    if (world) {
      body = { at: new Float32Array(JOINTS * 3), seen: new Float32Array(JOINTS) };
      for (let j = 0; j < JOINTS; j++) {
        body.at.set(world.subarray(j * 4, j * 4 + 3), j * 3);
        body.seen[j] = world[j * 4 + 3];
      }
    }
    this.onSight({ body, picture, time, aspect, tookMs });
  }

  private watch() {
    const look = async () => {
      if (this.isClosed) return;
      // A frame that comes while the worker is busy is skipped, so the body is never seen late
      if (!this.isBusy && this.video.readyState >= 2) {
        this.isBusy = true;
        const time = performance.now() / 1000;
        try {
          // The body finder looks at a small picture anyway, and a small one is quick to hand over
          const shrink = Math.min(1, 480 / Math.max(this.video.videoWidth, this.video.videoHeight));
          const frame = await createImageBitmap(this.video, { resizeWidth: Math.round(this.video.videoWidth * shrink), resizeHeight: Math.round(this.video.videoHeight * shrink) });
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
