import type * as THREE from 'three';
import { type Day, FATE, type Visit } from './day';
import { WALK } from './ground';
import { clamp, type Look, mix } from './look';
import type { People, Pose } from './people';
import type { Premises, Spot } from './premises';

/** Real seconds that somebody takes to walk to the business or away from it. */
const WALKING = 1.25;
const SNAP = 11;

interface Body {
  x: number;
  y: number;
  z: number;
  yaw: number;
  step: number;
}

/**
 * Turns the visits of a day into people on the ground.
 * Who comes, waits, buys and leaves, and when, is all in the visits. This only decides how they walk there.
 */
export class Crowd {
  private readonly bodies = new Map<number, Body>();
  private day: Day | null = null;
  private walk = 25;

  constructor(private readonly people: People, private readonly look: Look, public premises: Premises) {}

  /** Says who was served and who left since the last picture, for the coins and the sounds. */
  onEvent: (kind: 'paid' | 'left', at: Spot) => void = () => undefined;
  private last = -1;

  draw(day: Day | null, minute: number, pace: number, dt: number, now: number, camera: THREE.Camera) {
    if (day !== this.day) {
      if (!day || !this.day || day.day !== this.day.day) this.bodies.clear();
      this.day = day;
      this.last = minute;
    }
    if (!day) {
      this.people.draw([], camera);
      return;
    }
    // While it is paused, people stand where they are in their walk
    if (pace > 0) this.walk = pace * WALKING;
    const poses: Pose[] = [];
    const busy = new Array<boolean>(Math.max(1, day.staff)).fill(false);
    let line = 0;
    const seen = new Set<number>();
    for (let i = 0; i < day.visits.length; i++) {
      const v = day.visits[i];
      if (v.arrives - this.walk > minute) break;
      const isServed = v.fate === FATE.served;
      if (isServed && v.starts <= minute && v.ends > minute && v.server >= 0 && v.server < busy.length) busy[v.server] = true;
      this.tell(v, minute);
      if (this.look.mode === 'Orders' && (this.look.goods === 'Parcel' || this.look.goods === 'Papers')) continue;
      const leaves = this.leavingOf(v);
      if (leaves + this.walk < minute) continue;
      const isWaiting = minute >= v.arrives && minute < (isServed ? v.starts : v.leaves);
      const pose = this.pose(v, minute, leaves, isWaiting ? line++ : -1, line, dt);
      if (pose) {
        poses.push(pose);
        seen.add(v.who);
      }
    }
    for (const who of this.bodies.keys()) if (!seen.has(who)) this.bodies.delete(who);
    const leads = this.look.mode === 'Classes' && day.classes.some((c) => minute >= c - 5 && minute < c + day.classMinutes + 3);
    if (minute > day.opens - 14 && minute < Math.max(day.closes, day.ends - 10) + 6) {
      for (let s = 0; s < day.staff; s++) {
        const at = this.premises.staff(s);
        const works = this.look.mode === 'Classes' ? leads : (busy[s] ?? false);
        const beat = now * 9 + s * 2;
        const size = clamp((minute - (day.opens - 14)) / 8);
        poses.push({
          x: at.x, y: at.y ?? 0, z: at.z, yaw: at.yaw + (works ? 0 : Math.sin(now * 0.7 + s * 3) * 0.35), size, step: beat * 0.5, stride: 0,
          left: works ? 0.42 + Math.sin(beat) * 0.12 : 0.05, right: works ? 0.42 - Math.sin(beat) * 0.12 : 0.05,
          rest: 0, who: 7919 * (s + 3) + (s << 16) + (s << 20) + 5, isStaff: true, hasUmbrella: false, hasGoods: false, sad: -1,
        });
      }
    }
    this.last = minute;
    this.people.draw(poses, camera);
  }

  /** For orders, whoever brings a thing leaves at once and the thing stays. */
  private leavingOf(v: Visit) {
    return this.look.mode === 'Orders' ? v.arrives : v.leaves;
  }

  private tell(v: Visit, minute: number) {
    if (this.last < 0 || minute <= this.last || minute - this.last > 30) return;
    if (v.fate === FATE.served && v.paid > 0 && v.starts > this.last && v.starts <= minute) this.onEvent('paid', v.server >= 0 ? this.premises.served(v.server) : this.premises.place(Math.max(0, v.place)));
    else if (v.fate !== FATE.served && v.fate !== FATE.unfinished && v.leaves > this.last && v.leaves <= minute) this.onEvent('left', this.premises.line(0));
  }

  private pose(v: Visit, minute: number, leaves: number, inLine: number, lineLength: number, dt: number): Pose | null {
    const { premises, walk } = this;
    const bits = v.who >>> 0;
    const isServed = v.fate === FATE.served;
    const fromLeft = (bits & 1) === 1;
    const lane = mix(WALK.from + 3.3, WALK.to - 0.2, ((bits >>> 5) & 63) / 63);
    let x: number;
    let z: number;
    let y = 0;
    let yaw: number | null = null;
    let size = 1;
    let rest = 0;
    let isWalking = false;
    if (minute < v.arrives) {
      // On the way, along the pavement and then to the end of the line
      const t = 1 - (v.arrives - minute) / walk;
      const goal = this.goal(v, lineLength);
      const turn = clamp((t - 0.55) / 0.45);
      x = mix(fromLeft ? -WALK.edge : WALK.edge, goal.x, t);
      z = mix(lane, goal.z, turn * turn);
      size = clamp(t * 7);
      isWalking = true;
    } else if (minute < leaves) {
      let at: Spot;
      if (inLine >= 0) {
        at = premises.line(inLine);
        rest = this.look.premises === 'Salon' && inLine < 5 ? 1 : 0;
      } else if (this.look.mode === 'Counter' && minute < v.ends) {
        at = premises.served(v.server);
        rest = premises.servedRest ?? 0;
      } else {
        at = premises.place(Math.max(0, v.place));
        rest = premises.rest;
        if (this.look.mode === 'Stays') {
          // Guests who stay are in their tent or their room. Every other one sits outside for a part of the day
          const outside = !premises.isIndoors && bits % 2 === 0 && (minute + (bits % 240)) % 420 < 210 && minute > 540 && minute < 1320;
          if (minute > v.arrives + walk * 0.5 && !outside) return null;
        }
      }
      ({ x, z } = at);
      y = at.y ?? 0;
      yaw = at.yaw;
    } else {
      const t = (minute - leaves) / walk;
      const goal = this.goal(v, 0);
      const from = this.bodies.get(v.who) ?? goal;
      const turn = clamp(t / 0.4);
      const toLeft = isServed ? !fromLeft : fromLeft;
      const start = isServed || v.fate === FATE.gaveUp ? goal : from;
      x = mix(start.x, toLeft ? -WALK.edge : WALK.edge, t);
      z = mix(start.z, lane, turn);
      size = clamp((1 - t) * 7);
      isWalking = true;
    }
    let body = this.bodies.get(v.who);
    if (!body) this.bodies.set(v.who, (body = { x, y, z, yaw: yaw ?? (fromLeft ? Math.PI / 2 : -Math.PI / 2), step: bits % 7 }));
    const follow = 1 - Math.exp(-dt * SNAP);
    const [dx, dz] = [(x - body.x) * follow, (z - body.z) * follow];
    body.x += dx;
    body.z += dz;
    body.y += (y - body.y) * follow;
    const speed = dt > 0 ? Math.hypot(dx, dz) / dt : 0;
    const wants = speed > 0.9 ? Math.atan2(dx, dz) : (yaw ?? body.yaw);
    let turnBy = ((wants - body.yaw + Math.PI) % (2 * Math.PI)) - Math.PI;
    if (turnBy < -Math.PI) turnBy += 2 * Math.PI;
    body.yaw += turnBy * follow;
    body.step += Math.min(speed, 5) * dt * 4.2;
    const day = this.day!;
    const hasLeft = minute >= leaves;
    return {
      x: body.x, y: body.y, z: body.z, yaw: body.yaw, size, step: body.step, stride: clamp(speed / 2.2),
      left: 0, right: 0, rest: speed > 1.2 ? 0 : rest, who: bits, isStaff: false,
      hasUmbrella: day.isRainy && !day.isFreezing && (isWalking || y < 0.05 || !!premises.isOpenAir),
      hasGoods: this.carries(isServed, hasLeft, minute < v.arrives, minute >= v.ends),
      sad: !isServed && hasLeft && v.fate <= FATE.noPlace ? v.fate - 1 : -1,
    };
  }

  private carries(isServed: boolean, hasLeft: boolean, isComing: boolean, isDone: boolean) {
    switch (this.look.goods) {
      case 'Mat':
      case 'Suitcase':
        return isComing || hasLeft;
      case 'Haircut':
        return false;
      default:
        return this.look.mode === 'Orders' ? isComing : isServed && isDone;
    }
  }

  private goal(v: Visit, lineLength: number): Spot {
    if (this.look.mode === 'Stays') return v.fate === FATE.served ? this.premises.place(Math.max(0, v.place)) : this.premises.line(0);
    if (this.look.mode === 'Orders') return this.premises.served(0);
    if (this.look.mode === 'Classes') return v.fate === FATE.served ? this.premises.place(Math.max(0, v.place)) : this.premises.line(0);
    return this.premises.line(Math.min(lineLength, 40));
  }
}
