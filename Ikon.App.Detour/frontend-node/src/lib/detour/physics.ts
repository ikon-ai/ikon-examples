import { type City, Under } from './city';
import { RIDE } from './look';

export interface Controls {
  /** -1 left to 1 right. */
  steer: number;
  pedal: boolean;
  brake: boolean;
  hop: boolean;
}

export interface Bump {
  type: 'kerb' | 'clean' | 'land' | 'wall' | 'hop';
  hard: number;
}

/** Something on wheels to stay clear of, and whether the wind is less behind it. */
export interface Near {
  x: number;
  y: number;
  heading: number;
  speed: number;
}

/** Half the width and half the length of a tram's part, with a little air around it. */
const TRAM: [number, number] = [1.65, 4.7];

const ease = (rate: number, dt: number) => 1 - Math.exp(-rate * dt);

/** One bicycle: where it is and how it moves. Heading 0 is north and turns clockwise. */
export class Bike {
  x = 0;
  y = 0;
  heading = 0;
  speed = RIDE.rolling;
  steer = 0;
  lean = 0;
  /** Height of the wheels over the sea, and over the ground. */
  alt = 0;
  hop = 0;
  pitch = 0;
  under = Under.Paving;
  isSkidding = false;
  isDrafting = false;
  private rise = 0;
  private wasRoad = false;
  private wantsHop = 0;
  private onGround = 0;

  constructor(private readonly city: City) {}

  put(x: number, y: number, heading: number) {
    [this.x, this.y] = this.city.free(x, y);
    this.heading = heading;
    this.speed = RIDE.rolling;
    this.steer = this.lean = this.rise = this.hop = 0;
    this.alt = this.city.ground(this.x, this.y);
    this.under = this.city.what(this.x, this.y);
    this.wasRoad = this.city.isRoad(this.x, this.y);
  }

  step(dt: number, c: Controls, others: Near[], trams: Omit<Near, 'speed'>[]): Bump[] {
    const bumps: Bump[] = [];
    const { city } = this;
    const sin = Math.sin(this.heading);
    const cos = Math.cos(this.heading);
    const inAir = this.hop > 0.06;

    this.isDrafting = others.some((o) => {
      const dx = o.x - this.x;
      const dy = o.y - this.y;
      const ahead = dx * sin + dy * cos;
      return ahead > 1 && ahead < 8 && Math.abs(dx * cos - dy * sin) < 1.6 && o.speed > 5 && Math.cos(o.heading - this.heading) > 0.8;
    });

    // Up a hill it slows down, and down a hill it runs
    const slope = (city.ground(this.x + sin * 1.5, this.y + cos * 1.5) - city.ground(this.x - sin * 1.5, this.y - cos * 1.5)) / 3;
    const top = (RIDE.top + (this.isDrafting ? RIDE.draft : 0)) * (this.under === Under.Grass ? RIDE.grass : 1);
    if (!inAir) {
      this.speed -= Math.max(-0.35, Math.min(0.35, slope)) * 5.2 * dt;
      if (c.brake) this.speed = this.speed > 0 ? Math.max(0, this.speed - RIDE.brake * dt) : Math.max(-1.8, this.speed - 3 * dt);
      else if (c.pedal) this.speed += RIDE.push * Math.max(-0.35, 1 - this.speed / top) * dt;
      else this.speed += (RIDE.rolling - this.speed) * ease(this.speed > RIDE.rolling ? 0.32 : 1.6, dt);
    }

    this.isSkidding = !inAir && c.brake && Math.abs(c.steer) > 0.35 && this.speed > 5;
    this.steer += (c.steer - this.steer) * ease(Math.abs(c.steer) > Math.abs(this.steer) ? 6.5 : 13, dt);
    const fast = Math.min(1, Math.abs(this.speed) / RIDE.top);
    const grip = Math.min(1, Math.abs(this.speed) / 2.2) * (inAir ? 0.55 : 1) * (this.isSkidding ? 1.7 : 1);
    const turn = this.steer * (RIDE.turnSlow + (RIDE.turnFast - RIDE.turnSlow) * fast) * grip * (this.speed < 0 ? -1 : 1);
    this.heading += turn * dt;
    this.lean += (Math.atan((this.speed * turn) / 9.8) * 0.72 - this.lean) * ease(9, dt);

    this.x += Math.sin(this.heading) * this.speed * dt;
    this.y += Math.cos(this.heading) * this.speed * dt;
    this.keepOut(bumps);

    for (const o of others) {
      const d = Math.hypot(this.x - o.x, this.y - o.y);
      if (d > 0.01 && d < 0.9) {
        this.x += ((this.x - o.x) / d) * (0.9 - d) * 0.5;
        this.y += ((this.y - o.y) / d) * (0.9 - d) * 0.5;
      }
    }

    for (const t of trams) {
      const dx = this.x - t.x;
      const dy = this.y - t.y;
      const along = dx * Math.sin(t.heading) + dy * Math.cos(t.heading);
      const side = dx * Math.cos(t.heading) - dy * Math.sin(t.heading);
      if (Math.abs(along) > TRAM[1] || Math.abs(side) > TRAM[0]) continue;
      const out = (TRAM[0] - Math.abs(side)) * (side < 0 ? -1 : 1);
      this.x += Math.cos(t.heading) * out;
      this.y -= Math.sin(t.heading) * out;
      if (this.speed > 5) {
        this.speed *= 0.7;
        bumps.push({ type: 'wall', hard: 0.4 });
      }
    }

    // A jump counts when the key came a moment early or late
    this.wantsHop = c.hop ? 0.14 : this.wantsHop - dt;
    this.onGround = inAir ? this.onGround - dt : 0.09;
    if (this.wantsHop > 0 && this.onGround > 0) {
      this.rise = Math.max(0, this.rise) + RIDE.hop;
      this.alt += 0.07;
      this.wantsHop = this.onGround = 0;
      bumps.push({ type: 'hop', hard: 1 });
    }

    const ground = city.ground(this.x, this.y);
    this.under = city.what(this.x, this.y);
    const road = this.under === Under.Asphalt || this.under === Under.RoadSetts;
    if (road !== this.wasRoad) {
      this.wasRoad = road;
      if (this.hop > 0.1) {
        this.speed += 0.9;
        bumps.push({ type: 'clean', hard: 1 });
      } else if (this.speed > 3) {
        this.rise = Math.max(this.rise, 0.5 + this.speed * 0.07);
        this.alt += 0.02;
        this.speed *= 0.96;
        bumps.push({ type: 'kerb', hard: Math.min(1, this.speed / RIDE.top) });
      }
    }

    this.rise -= RIDE.gravity * dt;
    this.alt += this.rise * dt;
    if (this.alt <= ground) {
      if (this.hop > 0.12) bumps.push({ type: 'land', hard: Math.min(1, -this.rise / 6) });
      // The wheels go up and down with the ground, so over the edge of a slope they leave it by themselves
      this.rise = Math.max(-4, Math.min(4, slope * this.speed));
      this.alt = ground;
    }
    this.hop = this.alt - ground;
    if (this.hop < 0.06 && this.rise - slope * this.speed < 0.3) {
      this.alt = ground;
      this.hop = 0;
    }
    this.pitch += ((this.hop > 0.1 ? Math.max(-0.3, Math.min(0.35, this.rise * 0.07)) : Math.atan(slope)) - this.pitch) * ease(10, dt);
    return bumps;
  }

  /** Slides along walls and quays instead of stopping at them. */
  private keepOut(bumps: Bump[]) {
    for (let k = 0; k < 4; k++) {
      // The handlebar is the widest part, a little in front of the middle
      const px = this.x + Math.sin(this.heading) * 0.5;
      const py = this.y + Math.cos(this.heading) * 0.5;
      const at = Math.max(this.city.taken(px, py), this.city.taken(this.x, this.y));
      if (at < 0.22) return;
      const e = 0.8;
      let nx = this.city.taken(px - e, py) - this.city.taken(px + e, py);
      let ny = this.city.taken(px, py - e) - this.city.taken(px, py + e);
      const l = Math.hypot(nx, ny);
      if (l < 0.02) {
        [this.x, this.y] = this.city.free(this.x, this.y);
        return;
      }
      nx /= l;
      ny /= l;
      this.x += nx * (0.12 + at * 0.35);
      this.y += ny * (0.12 + at * 0.35);
      if (k > 0) continue;
      const into = -(Math.sin(this.heading) * nx + Math.cos(this.heading) * ny);
      if (into > 0 && this.speed > 0) {
        if (into > 0.25 && this.speed > 2.5) bumps.push({ type: 'wall', hard: into * Math.min(1, this.speed / 9) });
        // Along the wall, to the side it was already going
        const along = Math.sin(this.heading) * -ny + Math.cos(this.heading) * nx >= 0 ? Math.atan2(-ny, nx) : Math.atan2(ny, -nx);
        const turn = Math.atan2(Math.sin(along - this.heading), Math.cos(along - this.heading));
        this.heading += turn * (0.16 + into * 0.2);
        this.speed *= 1 - into * into * 0.55;
      }
    }
  }
}
