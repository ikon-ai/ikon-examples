import { appMessaging } from '@ikonai/sdk';
import { BellRingMessage } from '../../generated/protocol/bell-ring';
import { PelotonMessage } from '../../generated/protocol/peloton';
import { RiderPoseMessage, type RiderPose } from '../../generated/protocol/rider-pose';

export interface Pose {
  x: number;
  y: number;
  heading: number;
  lean: number;
  hop: number;
  speed: number;
  pedalling: boolean;
}

interface Sample extends Pose {
  time: number;
  placing: number;
}

const SIZE = 22;
// Two poses have usually come by then, so that the others glide from one to the next
const DELAY = 160;
const GUESS = 250;

const turnTo = (from: number, to: number) => Math.atan2(Math.sin(to - from), Math.cos(to - from));

/** The way to the other riders: sends where this one is and tells where the others are now. */
export class RideLink {
  private readonly samples = new Map<number, Sample[]>();
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly subscriptions: { close: () => void }[];
  private offset = Infinity;

  constructor(client: Parameters<typeof appMessaging>[0], onBell: (rider: number) => void) {
    this.messaging = appMessaging(client);
    this.subscriptions = [
      this.messaging.on(PelotonMessage, (m) => this.read(m.Time, m.Riders)),
      this.messaging.on(BellRingMessage, (m) => onBell(m.Rider)),
    ];
  }

  close() {
    this.subscriptions.forEach((s) => s.close());
  }

  send(pose: RiderPose) {
    void this.messaging.send(RiderPoseMessage, pose);
  }

  ring() {
    void this.messaging.send(BellRingMessage, { Rider: 0 });
  }

  private read(time: number, bytes: Uint8Array) {
    // The quickest message so far says how the two clocks compare; a slow drift is let in
    const offset = performance.now() - time;
    this.offset = offset < this.offset ? offset : this.offset + Math.min(2, (offset - this.offset) * 0.01);
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const here = new Set<number>();
    for (let at = 0; at + SIZE <= bytes.byteLength; at += SIZE) {
      const rider = view.getInt32(at, true);
      here.add(rider);
      const list = this.samples.get(rider) ?? [];
      this.samples.set(rider, list);
      const sample: Sample = {
        time: view.getInt32(at + 4, true),
        x: view.getUint16(at + 8, true) / 20,
        y: view.getUint16(at + 10, true) / 20,
        heading: view.getInt16(at + 12, true) / 1000,
        lean: view.getInt8(at + 14) / 100,
        hop: view.getUint8(at + 15) / 20,
        speed: view.getUint8(at + 16) / 10,
        pedalling: (view.getUint8(at + 17) & 1) === 1,
        placing: view.getInt32(at + 18, true),
      };
      const last = list.at(-1);
      if (last && last.time >= sample.time) continue;
      // The server has moved this rider, who does not glide there through the houses
      if (last && last.placing !== sample.placing) list.length = 0;
      list.push(sample);
      if (list.length > 12) list.shift();
    }
    for (const rider of this.samples.keys()) if (!here.has(rider)) this.samples.delete(rider);
  }

  poseOf(rider: number): Pose | null {
    const list = this.samples.get(rider);
    if (!list?.length) return null;
    const now = performance.now() - this.offset - DELAY;
    const next = list.findIndex((s) => s.time > now);
    if (next > 0) {
      const a = list[next - 1];
      const b = list[next];
      const t = (now - a.time) / (b.time - a.time);
      const mix = (p: number, q: number) => p + (q - p) * t;
      return { x: mix(a.x, b.x), y: mix(a.y, b.y), heading: a.heading + turnTo(a.heading, b.heading) * t, lean: mix(a.lean, b.lean), hop: mix(a.hop, b.hop), speed: mix(a.speed, b.speed), pedalling: b.pedalling };
    }
    if (next === 0) return list[0];
    const last = list[list.length - 1];
    const ahead = (Math.min(GUESS, now - last.time) / 1000) * last.speed;
    return { ...last, x: last.x + Math.sin(last.heading) * ahead, y: last.y + Math.cos(last.heading) * ahead };
  }
}
