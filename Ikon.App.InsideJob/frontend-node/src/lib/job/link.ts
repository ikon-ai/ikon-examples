import { appMessaging } from '@ikonai/sdk';
import { JobMoveMessage, type JobMove } from '../../generated/protocol/job-move';
import { JobNewsMessage, type JobNews } from '../../generated/protocol/job-news';
import { JobPressMessage } from '../../generated/protocol/job-press';
import { JobTickMessage } from '../../generated/protocol/job-tick';

export type Client = Parameters<typeof appMessaging>[0];

/** As in InsideJobApp.Play.cs. */
export enum Press {
  Use = 1,
  Whistle,
  Lights,
  Lock,
  Lift,
  Point,
}

/** As in Game/Job.cs. */
export enum Phase {
  Sneaking,
  Talking,
  Escorted,
  Done,
  Over,
}

/** As in Game/Job.cs. */
export enum News {
  Bubble,
  Noise,
  Seen,
  Lost,
  Item,
  Lights,
  Unlocked,
  Ding,
  Goal,
  LetGo,
  Escort,
  Back,
  Done,
  Over,
  Radio,
  Point = 100,
}

/** As in Game/Guard.cs. */
export enum Doing {
  Round,
  Wait,
  Wonder,
  Check,
  LookRound,
  Chat,
  Talk,
  Chase,
  Errand,
  Escort,
}

/** Somebody at one moment. */
export interface Body {
  floor: number;
  x: number;
  z: number;
  heading: number;
  speed: number;
  doing: number;
  notice: number;
  doubt: number;
  flags: number;
}

export interface Tick {
  time: number;
  phase: Phase;
  placing: number;
  bodies: Body[];
  doors: Uint8Array;
  lamps: Uint8Array;
  reach: number;
  work: number;
  light: number;
}

const SIZE = 12;
// Two ticks have usually come by then, so that guards glide from one to the next
const DELAY = 130;

export const turned = (from: number, to: number) => Math.atan2(Math.sin(to - from), Math.cos(to - from));

/** The way to the server: sends what this person does and tells where everybody is now. */
export class JobLink {
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly subscriptions: { close: () => void }[];
  private readonly ticks: Tick[] = [];
  private offset = Infinity;

  constructor(client: Client, private readonly job: number, onNews: (news: JobNews) => void) {
    this.messaging = appMessaging(client);
    this.subscriptions = [
      this.messaging.on(JobTickMessage, (m) => {
        if (m.Job !== this.job) return;
        // The quickest message so far shows how the two clocks compare. A slow drift between them is followed a little at a time
        const offset = performance.now() - m.Time;
        this.offset = offset < this.offset ? offset : this.offset + Math.min(2, (offset - this.offset) * 0.01);
        if ((this.last?.time ?? -1) >= m.Time) return;
        this.ticks.push({ time: m.Time, phase: m.Phase, placing: m.Placing, bodies: read(m.People), doors: m.Doors, lamps: m.Lamps, reach: m.Reach, work: m.Work, light: m.Light });
        if (this.ticks.length > 14) this.ticks.shift();
      }),
      this.messaging.on(JobNewsMessage, onNews),
    ];
  }

  close() {
    this.subscriptions.forEach((s) => s.close());
  }

  /** The newest that is known. */
  get last(): Tick | undefined {
    return this.ticks.at(-1);
  }

  move(move: JobMove) {
    void this.messaging.send(JobMoveMessage, move);
  }

  press(what: Press, target = 0, at?: { floor: number; x: number; z: number }) {
    void this.messaging.send(JobPressMessage, { What: what, Target: target, Floor: at?.floor ?? 0, X: at?.x ?? 0, Z: at?.z ?? 0 });
  }

  /** Where somebody is now, between two ticks. 0 is the sneaker. */
  bodyAt(index: number): Body | null {
    const { ticks } = this;
    if (!ticks.length) return null;
    const now = performance.now() - this.offset - DELAY;
    const next = ticks.findIndex((t) => t.time > now);
    if (next <= 0) return ticks.at(next === 0 ? 0 : -1)?.bodies[index] ?? null;
    const [a, b] = [ticks[next - 1], ticks[next]];
    const [p, q] = [a.bodies[index], b.bodies[index]];
    if (!p || !q) return q ?? p ?? null;
    const t = (now - a.time) / (b.time - a.time);
    // Nobody glides up a floor or from the café to the garden
    if (p.floor !== q.floor || Math.hypot(p.x - q.x, p.z - q.z) > 2) return q;
    const mix = (u: number, v: number) => u + (v - u) * t;
    return { ...q, x: mix(p.x, q.x), z: mix(p.z, q.z), heading: p.heading + turned(p.heading, q.heading) * t, speed: mix(p.speed, q.speed), notice: mix(p.notice, q.notice) };
  }
}

function read(bytes: Uint8Array): Body[] {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const bodies: Body[] = [];
  for (let at = 0; at + SIZE <= bytes.byteLength; at += SIZE) {
    bodies.push({
      floor: view.getUint8(at),
      x: view.getUint16(at + 1, true) / 100,
      z: view.getUint16(at + 3, true) / 100,
      heading: view.getInt16(at + 5, true) / 1000,
      speed: view.getUint8(at + 7) / 10,
      doing: view.getUint8(at + 8),
      notice: view.getUint8(at + 9) / 255,
      doubt: view.getUint8(at + 10),
      flags: view.getUint8(at + 11),
    });
  }
  return bodies;
}
