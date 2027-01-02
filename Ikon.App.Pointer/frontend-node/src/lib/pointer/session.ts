import { appMessaging, type AppMessaging } from '@ikonai/sdk';
import { PointerActMessage, createPointerAct } from '../../generated/protocol/pointer-act';
import { PointerCrewMessage } from '../../generated/protocol/pointer-crew';
import { PointerGuideMessage, createPointerGuide, createPointerPage } from '../../generated/protocol/pointer-guide';
import { PointerLookMessage, createPointerLook } from '../../generated/protocol/pointer-look';
import { PointerPracticeMessage, createPointerPractice } from '../../generated/protocol/pointer-practice';
import { type PointerShow, PointerShowMessage } from '../../generated/protocol/pointer-show';
import { PointerSpotMessage, createPointerSpot } from '../../generated/protocol/pointer-spot';
import { PointerViewMessage, createPointerView } from '../../generated/protocol/pointer-view';
import { PointerWantMessage } from '../../generated/protocol/pointer-want';
import { type StepPicture, pictureOfStep } from './guide-picture';
import { type PracticeState, fresh, layout, tilt } from './practice';
import { type Taken, frameOf, ownWindowOn, shareScreen, sizeOf, stopSharing, take } from './screen';
import { type Share, Watch } from './watch';

const EVERY = 400;
const SPOT_STAYS = 5000;

export type Source = 'practice' | 'screen' | 'picture';

/** One picture that was sent, exactly as it was sent. It is held by this page only. */
export interface Shot {
  id: number;
  url: string;
  why: string;
  found: number;
}

export interface Spot {
  id: number;
  who: string;
  x: number;
  y: number;
}

/** Everything the page knows about one help: where the pictures come from, what was sent, and what the pointer does. */
export class Session {
  source: Source = 'practice';
  practice: PracticeState = fresh();
  practiceCanvas: HTMLCanvasElement | null = null;
  practiceSize: [number, number] = [0, 0];
  video: HTMLVideoElement | null = null;
  still: HTMLImageElement | null = null;
  covers: Share[] = [];
  /** The window that stays on top. */
  small: Window | null = null;
  show: PointerShow | null = null;
  shots: Shot[] = [];
  sent = 0;
  steps = new Map<number, StepPicture>();
  friends: string[] = [];
  spot: Spot | null = null;
  view: { url: string; at: Share | null } | null = null;
  isPaused = false;
  isBusy = false;
  problem = '';

  private readonly watch = new Watch();
  private readonly friendWatch = new Watch();
  private readonly messaging: AppMessaging;
  private readonly offs: { close(): void }[];
  private readonly timer: number;
  private readonly listeners = new Set<() => void>();
  private version = 0;
  private lastTaken: Taken | null = null;
  private busySince = 0;
  private isGrabbing = false;
  // The screen has changed many times without the step being done, so the next look waits for the person
  private isResting = false;
  private lastView = 0;
  private spots = 0;

  constructor(client: Parameters<typeof appMessaging>[0], private readonly isFriend: boolean) {
    this.messaging = appMessaging(client);
    this.offs = [
      this.messaging.on(PointerShowMessage, (show) => this.take(show)),
      this.messaging.on(PointerWantMessage, (want) => void this.send(want.Run, want.Why)),
      this.messaging.on(PointerSpotMessage, (spot) => this.takeSpot(spot.Who, spot.X, spot.Y)),
      this.messaging.on(PointerCrewMessage, (crew) => {
        this.friends = crew.Names;
        this.lastView = 0;
        this.changed();
      }),
      this.messaging.on(PointerViewMessage, (view) => {
        if (this.view) URL.revokeObjectURL(this.view.url);
        const url = URL.createObjectURL(new Blob([view.Picture as Uint8Array<ArrayBuffer>], { type: 'image/jpeg' }));
        this.view = { url, at: view.Right > view.Left ? { left: view.Left, top: view.Top, right: view.Right, bottom: view.Bottom } : null };
        this.changed();
      }),
    ];
    this.timer = window.setInterval(() => void this.tick(), EVERY);
    // Nothing that was sent before this page listened has arrived, so it asks for it
    this.act('ready');
    if (!isFriend) this.tellPractice();
  }

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  snapshot = () => this.version;

  /** Lets go of the screen and of every picture. */
  close() {
    window.clearInterval(this.timer);
    this.offs.forEach((off) => off.close());
    this.forget();
    if (this.view) URL.revokeObjectURL(this.view.url);
  }

  changed() {
    this.version++;
    this.listeners.forEach((listener) => listener());
  }

  act(what: string) {
    this.messaging.send(PointerActMessage, createPointerAct({ What: what }));
  }

  // ---------- where the picture comes from ----------

  /** The picture as it is now, before anything is covered. It never leaves this class uncovered. */
  current(): CanvasImageSource | null {
    return this.source === 'screen' ? this.video : this.source === 'picture' ? this.still : this.practiceCanvas;
  }

  size(): [number, number] {
    const now = this.current();
    return this.source === 'practice' ? this.practiceSize : now ? sizeOf(now) : [0, 0];
  }

  async share(): Promise<void> {
    this.problem = '';
    try {
      const video = await shareScreen();
      this.begin('screen');
      this.video = video;
      (video.srcObject as MediaStream).getVideoTracks()[0].addEventListener('ended', () => this.stop());
      video.addEventListener('resize', () => this.changed());
    } catch (e) {
      // Closing the browser's dialog is a choice and no problem
      if (!(e instanceof DOMException && (e.name === 'NotAllowedError' || e.name === 'AbortError'))) this.problem = 'The browser would not share a screen.';
      else if (/system/i.test(e.message)) this.problem = 'This computer does not let the browser see the screen. Allow it in the system settings, under screen recording.';
    }
    this.changed();
  }

  async open(file: File): Promise<void> {
    const image = new Image();
    image.src = URL.createObjectURL(file);
    try {
      await image.decode();
      if (this.source === 'picture' && this.isGoing()) {
        if (this.still) URL.revokeObjectURL(this.still.src);
        this.still = image;
        this.act('next');
      } else {
        this.begin('picture');
        this.still = image;
      }
      this.problem = '';
    } catch {
      URL.revokeObjectURL(image.src);
      this.problem = 'That picture could not be opened.';
    }
    this.changed();
  }

  /** A question is being answered. */
  isGoing(): boolean {
    return this.show !== null && this.show.Phase !== 'idle' && this.show.Phase !== 'finished';
  }

  stop() {
    this.begin('practice');
    this.practice = fresh();
    this.tellPractice();
    this.changed();
  }

  private begin(source: Source) {
    this.forget();
    this.source = source;
    this.act('clear');
  }

  private forget() {
    if (this.video) stopSharing(this.video);
    if (this.still) URL.revokeObjectURL(this.still.src);
    this.shots.forEach((shot) => URL.revokeObjectURL(shot.url));
    this.steps.clear();
    [this.video, this.still, this.shots, this.covers, this.show, this.lastTaken] = [null, null, [], [], null, null];
    [this.sent, this.isPaused, this.isBusy] = [0, false, false];
  }

  pause(isPaused: boolean) {
    this.isPaused = isPaused;
    this.isBusy = false;
    this.act(isPaused ? 'pause' : 'resume');
    this.changed();
  }

  // ---------- practice ----------

  setPractice(next: PracticeState) {
    this.practice = next;
    this.changed();
  }

  /** After a press or when a range is let go. The server then knows whether the step is done. */
  tellPractice() {
    const s = this.practice;
    this.messaging.send(PointerPracticeMessage, createPointerPractice({ Tool: s.tool, Tilt: tilt(s), IsKept: s.tool !== 'crop', IsAsking: s.isAsking, IsGone: s.isGone }));
  }

  // ---------- what is sent ----------

  /** What the person has covered, and our own small window when it is on the shared screen: changes in that window are not changes in the person's program, and the pointer it shows must not get into the pictures. */
  allCovers(): Share[] {
    const own = this.small && this.source === 'screen' ? ownWindowOn(this.video!, this.small) : null;
    return own ? [...this.covers, own] : this.covers;
  }


  private async send(run: number, why: string): Promise<void> {
    if (this.isPaused || this.isFriend) return;
    const [source, covers] = [this.current(), this.covers];
    if (!source) return;
    [this.isBusy, this.busySince] = [true, performance.now()];
    try {
      const frame = this.source === 'screen' ? await frameOf(this.video!) : source;
      const taken = await take(frame, this.allCovers(), this.source !== 'practice');
      // Pause holds for a picture that is being taken, too
      if (this.isPaused || this.current() !== source) {
        this.isBusy = false;
        return;
      }
      // Something was covered while the picture was made, so that one is thrown away
      if (this.covers !== covers) return await this.send(run, why);
      this.watch.begin(frame, this.allCovers());
      this.messaging.send(PointerLookMessage, createPointerLook({ Run: run, Why: why, Source: this.source, Picture: taken.jpeg }));
      this.lastTaken = taken;
      this.sent++;
      const shot: Shot = { id: this.sent, url: URL.createObjectURL(new Blob([taken.jpeg], { type: 'image/jpeg' })), why, found: taken.found };
      this.shots = [shot, ...this.shots];
    } catch (e) {
      this.isBusy = false;
      this.problem = 'The picture could not be taken. Try again.';
      console.warn('Pointer could not take a picture', e);
    }
    this.changed();
  }

  private async tick() {
    if (this.isFriend || this.isPaused || this.isGrabbing) return;
    const [source, covers] = [this.current(), this.covers];
    if (!source || this.size()[0] === 0) return;
    const now = performance.now();
    if (this.isBusy && now - this.busySince > 45000) this.isBusy = false;
    this.isGrabbing = true;
    try {
      const frame = this.source === 'screen' ? await frameOf(this.video!) : source;
      const isWaiting = this.show !== null && this.show.Target === '' && (this.show.Phase === 'pointing' || this.show.Phase === 'unsure');
      if (isWaiting && !this.isResting && !this.isBusy && this.source !== 'picture' && this.watch.look(frame, this.allCovers(), this.target(), now)) await this.send(this.show!.Run, 'changed');
      if (this.friends.length > 0 && now - this.lastView > 700 && (this.lastView === 0 || this.friendWatch.isNew(frame, this.allCovers()))) {
        this.lastView = now;
        await this.sendView(frame, source, covers);
      }
    } catch (e) {
      // The next tick tries again
      console.debug('Pointer missed a frame', e);
    } finally {
      this.isGrabbing = false;
    }
  }

  /** Sends friends a picture. It belongs to one source and its covers, and is thrown away when either is another by now. */
  private async sendView(frame: CanvasImageSource, source: CanvasImageSource, covers: Share[]) {
    const isSame = () => !this.isPaused && this.current() === source && this.covers === covers;
    if (!isSame()) return;
    const { jpeg } = await take(frame, this.allCovers(), this.source !== 'practice', 0.7, 1280);
    const at = this.target();
    if (isSame()) this.messaging.send(PointerViewMessage, createPointerView({ Picture: jpeg, Left: at?.left ?? 0, Top: at?.top ?? 0, Right: at?.right ?? 0, Bottom: at?.bottom ?? 0 }));
  }

  // ---------- what the pointer does ----------

  /** Where the pointer is, as shares of the picture. */
  target(): Share | null {
    const show = this.show;
    if (this.isFriend) return this.view?.at ?? null;
    if (show?.Phase !== 'pointing') return null;
    if (show.Target === '') return { left: show.Left, top: show.Top, right: show.Right, bottom: show.Bottom };
    const [w, h] = this.practiceSize;
    const control = w > 0 ? layout(this.practice, w, h).controls.find((c) => c.id === show.Target) : undefined;
    return control ? { left: control.x / w, top: control.y / h, right: (control.x + control.w) / w, bottom: (control.y + control.h) / h } : null;
  }

  private take(show: PointerShow) {
    if (show.Phase === 'same' || show.Phase === 'enough') {
      this.isBusy = false;
      this.isResting = show.Phase === 'enough';
    } else {
      if (show.Phase !== 'looking') this.isBusy = false;
      this.isResting = false;
      this.show = show;
      this.lastView = 0;
      // The practice program is still being drawn for its new state
      if (show.Phase === 'pointing' && !this.isFriend) window.setTimeout(() => this.keepStep(show), show.Target === '' ? 0 : 120);
    }
    this.changed();
  }

  /** Keeps the picture of a step in this page, in case the person wants a guide at the end. */
  private keepStep(show: PointerShow) {
    const at = this.target();
    const picture = show.Target === '' ? this.lastTaken?.canvas : this.practiceCanvas;
    if (at && picture && this.show === show) this.steps.set(show.Number, pictureOfStep(picture, at, show.Say));
  }

  saveGuide(left: ReadonlySet<number>) {
    const pages = [...this.steps].filter(([number]) => !left.has(number)).map(([number, step]) => createPointerPage({ Number: number, Picture: step.jpeg() }));
    this.messaging.send(PointerGuideMessage, createPointerGuide({ Pages: pages }));
  }

  // ---------- friends ----------

  pointAt(x: number, y: number) {
    this.messaging.send(PointerSpotMessage, createPointerSpot({ X: x, Y: y }));
  }

  private takeSpot(who: string, x: number, y: number) {
    const id = ++this.spots;
    this.spot = { id, who, x, y };
    this.changed();
    window.setTimeout(() => {
      if (this.spot?.id !== id) return;
      this.spot = null;
      this.changed();
    }, SPOT_STAYS);
  }
}
