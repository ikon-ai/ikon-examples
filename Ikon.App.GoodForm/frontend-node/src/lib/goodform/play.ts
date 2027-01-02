import { appMessaging } from '@ikonai/sdk';
import { FormStateMessage } from '../../generated/protocol/form-state';
import { JointFrameMessage } from '../../generated/protocol/joint-frame';
import type { Sight } from './body/eyes';
import { bodyAt, JOINTS, L_HIP, L_SHOULDER, mirror, newBody, packBody, readClip, type Body, type Clip } from './body/joints';
import { newPlaced, Painter, place, type Box, type DrawnAngle, type Ground, type Look } from './draw';

export interface KitAngle {
  name: string;
  a: number;
  at: number;
  c: number;
  /** The numbers of the faults that colour it. */
  warns: number[];
}

/** One movement, as GoodFormNodes.Kit describes it. */
export interface KitMove {
  id: string;
  name: string;
  isHold: boolean;
  stands: boolean;
  /** Degrees of travel of a full rep, and of one that just counts. */
  clean: number;
  counts: number;
  angles: KitAngle[];
  marks: { fault: number; joints: number[] }[];
  samples: { id: string; label: string }[];
}

export interface Kit {
  notMedical: string;
  stopOnPain: string;
  movements: KitMove[];
}

/** What the page shows beside the picture while a set runs. */
export interface Hud {
  /** The body is seen, or in position for a hold. */
  isSeen: boolean;
  /** Reps count: the body has been seen at rest. */
  isReady: boolean;
  isMoving: boolean;
  /** Whole seconds a hold has lasted. */
  held: number;
  reps: number;
}

export interface Stats {
  /** Pictures drawn in the last second. */
  fps: number;
  /** Milliseconds of work for a drawn picture: the mean and the slowest of the last second. */
  drawMs: number;
  slowestMs: number;
  /** Pictures the camera's tracker read in the last second, with a body in them or not, and the milliseconds it took for one. */
  trackFps: number;
  trackMs: number;
  /** Milliseconds from sending a frame to the rules' answer. */
  answerMs: number;
  sent: number;
  heard: number;
  /** The farthest the body has gone in this set, in degrees of travel. */
  deepest: number;
}

type Messaging = ReturnType<typeof appMessaging>;

/** The angles and marks to draw for what the rules say right now. */
export function lookOf(move: KitMove, angles: ArrayLike<number> | null, faults: number): Look {
  const drawn: DrawnAngle[] = [];
  move.angles.forEach((angle, i) => {
    const isWarned = angle.warns.some((fault) => (faults & (1 << fault)) !== 0);
    const [left, right] = angles ? [angles[i * 2], angles[i * 2 + 1]] : [-1, -1];
    drawn.push({ a: angle.a, at: angle.at, c: angle.c, value: left >= 0 ? left / 10 : null, isWarned });
    drawn.push({ a: mirror(angle.a), at: mirror(angle.at), c: mirror(angle.c), value: right >= 0 ? right / 10 : null, isWarned });
  });
  const marks = new Set<number>();
  for (const mark of move.marks) if ((faults & (1 << mark.fault)) !== 0) mark.joints.forEach((joint) => marks.add(joint));
  return { angles: drawn, marks };
}

/** Of two angles drawn at nearly the same place, only the one nearer the camera is kept, so that the numbers stay readable. */
export function thinOut(look: Look, xy: Float32Array, depth: Float32Array, scale: number): Look {
  const angles = look.angles.filter((angle, i) => {
    const other = look.angles[i % 2 === 0 ? i + 1 : i - 1];
    if (!other || other.value == null || angle.value == null) return true;
    const apart = Math.hypot(xy[angle.at * 2] - xy[other.at * 2], xy[angle.at * 2 + 1] - xy[other.at * 2 + 1]);
    return apart > Math.max(44, scale * 0.3) || depth[angle.at] < depth[other.at] || (depth[angle.at] === depth[other.at] && i % 2 === 0);
  });
  return { angles, marks: look.marks };
}

const EMPTY: Clip = { times: [], bodies: [], seconds: 0 };

/** What the page sends for a picture in which the tracker found no body: every joint unseen. */
const NOBODY = newBody();

/** The room a movement needs on the page, in metres: upward and sideways. A reach goes overhead, and a lunge steps out. */
const roomOf = (move: KitMove): [number, number] => (move.id === 'Reach' ? [2.25, 1.1] : move.id === 'Lunge' ? [1.85, 1.7] : [1.85, 1.25]);

/** Runs a set on the page: plays a sample or follows the camera, sends the joints to the rules, and draws what comes back. */
export class Play {
  onTell: (what: string) => void = () => {};
  onHud: (hud: Hud) => void = () => {};

  private readonly painter: Painter;
  private readonly messaging: Messaging;
  private readonly answers: ReturnType<Messaging['on']>;
  private readonly placed = newPlaced();
  private readonly body = newBody();
  private readonly ground: Ground = { lowest: null };
  private readonly sentAt = new Map<number, number>();
  private readonly timing = { frames: 0, work: 0, slowest: 0, sights: 0, took: 0, answers: 0, answer: 0, since: 0 };
  private measured: Stats = { fps: 0, drawMs: 0, slowestMs: 0, trackFps: 0, trackMs: 0, answerMs: 0, sent: 0, heard: 0, deepest: 0 };
  private move: KitMove | null = null;
  private no = 0;
  private stage = 'home';
  private isCamera = false;
  private clip = EMPTY;
  private playhead = 0;
  /** Seconds of the sample's earlier rounds on the first screen, so that its frames keep counting up in time. */
  private rounds = 0;
  private nextKey = 0;
  private hasEnded = false;
  private sent = 0;
  private heard = 0;
  private sentTime = 0;
  private began = 0;
  private state: { reps: number; travel: number; flags: number; faults: number; angles: Int16Array; heldMs: number } | null = null;
  private sight: Sight | null = null;
  private smooth: Float32Array | null = null;
  private hud: Hud = { isSeen: false, isReady: false, isMoving: false, held: 0, reps: 0 };
  private hudAt = 0;
  private recent: { at: number; body: Body; picture: Float32Array }[] = [];
  private deepest = 0;

  constructor(client: Parameters<typeof appMessaging>[0], canvas: HTMLCanvasElement) {
    this.painter = new Painter(canvas);
    this.messaging = appMessaging(client);
    this.answers = this.messaging.on(FormStateMessage, (state) => {
      // An answer about a set that this page has left
      if (state.Set !== this.no) return;
      const sentAt = this.sentAt.get(state.Heard);
      if (sentAt != null) {
        this.timing.answer += performance.now() - sentAt;
        this.timing.answers++;
      }
      for (const no of this.sentAt.keys()) if (no <= state.Heard) this.sentAt.delete(no);
      this.heard = Math.max(this.heard, state.Heard);
      const bytes = state.Angles;
      const angles = new Int16Array(bytes.length >> 1);
      const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
      for (let i = 0; i < angles.length; i++) angles[i] = view.getInt16(i * 2, true);
      this.deepest = Math.max(this.deepest, state.Travel / 10);
      this.state = { reps: state.Reps, travel: state.Travel, flags: state.Flags, faults: state.Faults, angles, heldMs: state.HeldMs };
    });
  }

  close() {
    this.answers.close();
  }

  /** The server moved the page on: another set, another sample, or a screen without a body. */
  setState(no: number, stage: string, move: KitMove | null, isCamera: boolean) {
    if (no === this.no) return;
    [this.no, this.stage, this.move, this.isCamera] = [no, stage, move, isCamera];
    [this.playhead, this.rounds, this.nextKey, this.hasEnded, this.sent, this.heard, this.sentTime] = [0, 0, 0, false, 0, 0, 0];
    this.state = null;
    this.deepest = 0;
    this.recent = [];
    this.sentAt.clear();
    this.ground.lowest = null;
    this.smooth = null;
    this.began = performance.now();
    if (!isCamera) this.sight = null;
  }

  /** The frames of the sample to play, as the server sends them. */
  setTrack(base64: string) {
    this.clip = base64 ? readClip(base64) : EMPTY;
  }

  /** What the camera's tracker found in a picture. */
  see(sight: Sight) {
    this.timing.sights++;
    this.timing.took += sight.tookMs;
    this.sight = sight;
    if (!this.isCamera || this.stage !== 'set') return;
    const now = performance.now();

    // The tracker can be faster than the rules need
    if (now - this.sentTime < 45) return;

    // A picture with nobody in it is sent too, with no joint seen. The rules learn only from frames that somebody
    // walked out of the picture, and only then can they say so and end a set nobody is doing
    this.send(sight.body ?? NOBODY, Math.round(now - this.began), now);
    if (!sight.body) return;

    // The last 600 frames stay in the page's memory, so that the tracker's own numbers can be looked at
    this.recent.push({ at: now, body: sight.body, picture: sight.picture ?? new Float32Array(JOINTS * 2) });
    if (this.recent.length > 600) this.recent.shift();
  }

  /** What the camera's tracker has found lately, for looking at it outside the page: frames as the server gets them, and where the joints were in the picture. */
  dump(): { track: string; picture: number[][]; aspect: number } {
    const bytes = new Uint8Array(this.recent.length * (2 + JOINTS * 7));
    const view = new DataView(bytes.buffer);
    let last = this.recent[0]?.at ?? 0;
    this.recent.forEach((frame, i) => {
      view.setUint16(i * (2 + JOINTS * 7), Math.min(65535, Math.round(frame.at - last)), true);
      last = frame.at;
      bytes.set(packBody(frame.body), i * (2 + JOINTS * 7) + 2);
    });
    let text = '';
    for (const byte of bytes) text += String.fromCharCode(byte);
    return { track: btoa(text), picture: this.recent.map((frame) => Array.from(frame.picture, (v) => Math.round(v * 10000) / 10000)), aspect: this.sight?.aspect ?? 1 };
  }

  stats(): Stats {
    return { ...this.measured, sent: this.sent, heard: this.heard, deepest: this.deepest };
  }

  /** Draws one picture. */
  frame(now: number, dt: number) {
    const began = performance.now();
    const painter = this.painter;
    painter.fit();
    painter.clear();
    const move = this.move;
    const isRunning = move != null && (this.stage === 'home' || this.stage === 'set');

    if (isRunning && this.isCamera) this.drawCamera(move, now);
    else if (isRunning) this.drawSample(move, now, dt);

    this.tellHud(began);
    const work = performance.now() - began;
    const timing = this.timing;
    timing.frames++;
    timing.work += work;
    timing.slowest = Math.max(timing.slowest, work);
    if (began - timing.since >= 1000) {
      const seconds = (began - timing.since) / 1000;
      this.measured = {
        fps: Math.round(timing.frames / seconds),
        drawMs: Math.round((timing.work / Math.max(1, timing.frames)) * 100) / 100,
        slowestMs: Math.round(timing.slowest * 10) / 10,
        trackFps: Math.round(timing.sights / seconds),
        trackMs: Math.round((timing.took / Math.max(1, timing.sights)) * 10) / 10,
        answerMs: Math.round(timing.answer / Math.max(1, timing.answers)),
        sent: this.sent,
        heard: this.heard,
        deepest: this.deepest,
      };
      Object.assign(timing, { frames: 0, work: 0, slowest: 0, sights: 0, took: 0, answers: 0, answer: 0, since: began });
    }
  }

  private send(body: Body, atMs: number, now: number) {
    this.sent++;
    this.sentTime = now;
    this.sentAt.set(this.sent, now);
    this.messaging.send(JointFrameMessage, { Set: this.no, No: this.sent, AtMs: atMs, Points: packBody(body) });
  }

  private drawSample(move: KitMove, now: number, dt: number) {
    const clip = this.clip;
    if (clip.times.length === 0) return;
    this.playhead += dt;

    // Each frame of the sample goes to the rules once, at its own time, as a camera's would
    while (this.nextKey < clip.times.length && clip.times[this.nextKey] <= this.playhead) {
      this.send(clip.bodies[this.nextKey], Math.round((this.rounds + clip.times[this.nextKey]) * 1000), performance.now());
      this.nextKey++;
    }
    if (this.playhead > clip.seconds + 0.5) {
      if (this.stage === 'home') {
        // The first screen plays its sample again. The server starts counting anew, and the frames go on in time
        this.rounds += this.playhead;
        [this.playhead, this.nextKey] = [0, 0];
        this.state = null;
        this.onTell(`loop::${this.no}`);
      } else if (!this.hasEnded) {
        this.hasEnded = true;
        this.onTell(`done::${this.no}`);
      }
    }

    const found = bodyAt(clip, Math.min(this.playhead, clip.seconds), this.body);
    if (!found) return;
    const painter = this.painter;
    const isWide = painter.width >= 760;
    const box: Box = isWide ? { x: 0, y: painter.height * 0.07, w: painter.width, h: painter.height * 0.83 } : { x: 0, y: painter.height * 0.1, w: painter.width, h: painter.height * 0.62 };
    const floor = place(found.body, box, !move.stands, ...roomOf(move), this.ground, this.placed);
    painter.room(box, floor);
    painter.shadow(this.placed, floor);
    painter.body(this.placed, thinOut(lookOf(move, this.state?.angles ?? null, this.state?.faults ?? 0), this.placed.xy, this.placed.depth, this.placed.scale), 1, now);
    this.drawGauge(move, isWide);
  }

  private drawCamera(move: KitMove, now: number) {
    const sight = this.sight;
    const painter = this.painter;
    if (!sight?.body || !sight.picture) return;

    // The whole picture is on the page, shown as a mirror, and so are the joints on it
    const size = Math.min(painter.width / sight.aspect, painter.height);
    const [left, top] = [(painter.width - sight.aspect * size) / 2, (painter.height - size) / 2];
    const smooth = (this.smooth ??= new Float32Array(JOINTS * 2).fill(Number.NaN));
    const placed = this.placed;
    for (let j = 0; j < JOINTS; j++) {
      const [x, y] = [left + (1 - sight.picture[j * 2]) * sight.aspect * size, top + sight.picture[j * 2 + 1] * size];
      smooth[j * 2] = Number.isNaN(smooth[j * 2]) ? x : smooth[j * 2] + (x - smooth[j * 2]) * 0.55;
      smooth[j * 2 + 1] = Number.isNaN(smooth[j * 2 + 1]) ? y : smooth[j * 2 + 1] + (y - smooth[j * 2 + 1]) * 0.55;
      placed.xy[j * 2] = smooth[j * 2];
      placed.xy[j * 2 + 1] = smooth[j * 2 + 1];
      placed.depth[j] = sight.body.at[j * 3 + 2];
      placed.seen[j] = sight.body.seen[j];
    }
    const trunk = Math.hypot(placed.xy[L_SHOULDER * 2] - placed.xy[L_HIP * 2], placed.xy[L_SHOULDER * 2 + 1] - placed.xy[L_HIP * 2 + 1]);
    placed.scale = Math.max(60, trunk / 0.5);
    painter.body(placed, thinOut(lookOf(move, this.state?.angles ?? null, this.state?.faults ?? 0), placed.xy, placed.depth, placed.scale), 1, now, true);
    this.drawGauge(move, painter.width >= 760);
  }

  private drawGauge(move: KitMove, isWide: boolean) {
    if (move.isHold || !this.state) return;
    const painter = this.painter;
    const box: Box = isWide ? { x: 46, y: painter.height * 0.2, w: 12, h: painter.height * 0.44 } : { x: painter.width - 26, y: painter.height * 0.16, w: 8, h: painter.height * 0.36 };
    painter.gauge(box, Math.max(0, this.state.travel) / 10 / move.clean, move.counts / move.clean, (this.state.flags & 1) !== 0);
  }

  private tellHud(now: number) {
    if (now - this.hudAt < 120) return;
    this.hudAt = now;
    const state = this.state;
    const hud: Hud = {
      isSeen: state != null && state.travel >= 0,
      isReady: state != null && (state.flags & 2) !== 0,
      isMoving: state != null && (state.flags & 1) !== 0,
      held: state ? Math.floor(state.heldMs / 1000) : 0,
      reps: state?.reps ?? 0,
    };
    const was = this.hud;
    if (hud.isSeen === was.isSeen && hud.isReady === was.isReady && hud.isMoving === was.isMoving && hud.held === was.held && hud.reps === was.reps) return;
    this.hud = hud;
    this.onHud(hud);
  }
}

/** Plays the joints of one rep over and over, for the review. */
export class Replay {
  private readonly painter: Painter;
  private readonly placed = newPlaced();
  private readonly body = newBody();
  private readonly ground: Ground = { lowest: null };
  private readonly clip: Clip;
  private readonly angles: Int16Array;

  /**
   * @param angles For each frame of the clip the angles the movement shows, as the rules measured them: 16-bit tenths of a degree, left then right.
   * @param faults The faults of this rep, one bit each, which stay marked through the replay.
   */
  constructor(canvas: HTMLCanvasElement, clipBase64: string, anglesBase64: string, private readonly move: KitMove, private readonly faults: number) {
    this.painter = new Painter(canvas);
    this.clip = readClip(clipBase64);
    const bytes = Uint8Array.from(atob(anglesBase64), (c) => c.charCodeAt(0));
    this.angles = new Int16Array(bytes.length >> 1);
    const view = new DataView(bytes.buffer);
    for (let i = 0; i < this.angles.length; i++) this.angles[i] = view.getInt16(i * 2, true);
  }

  get seconds() {
    return this.clip.seconds;
  }

  draw(seconds: number, now: number) {
    const painter = this.painter;
    painter.fit();
    painter.clear();
    const found = bodyAt(this.clip, Math.min(seconds, this.clip.seconds), this.body);
    if (!found) return;
    const box: Box = { x: 0, y: painter.height * 0.04, w: painter.width, h: painter.height * 0.92 };
    const floor = place(found.body, box, !this.move.stands, ...roomOf(this.move), this.ground, this.placed);
    painter.room(box, floor);
    painter.shadow(this.placed, floor);
    const each = this.move.angles.length * 2;
    const angles = this.angles.length >= (found.index + 1) * each ? this.angles.subarray(found.index * each, (found.index + 1) * each) : null;
    painter.body(this.placed, thinOut(lookOf(this.move, angles, this.faults), this.placed.xy, this.placed.depth, this.placed.scale), 0.85, now);
  }
}
