// How a track runs and how a car drives on it. The server decides races with this file (Rules/Road.cs) and the
// browser runs the same file to draw the present before the server's answer has arrived. So it reads no clock and
// no random source, and imports nothing.
//
// Metres, seconds and radians. x and z are the ground and y is up. Heading 0 looks along z, and a turn to the
// right makes the heading smaller.

/** Steps in a second. */
export const RATE = 60;
const DT = 1 / RATE;

/** Steps before the start, while the lights are on. */
export const GO = 4 * RATE;

export const GAS = 1;
export const BRAKE = 2;
export const DRIFT = 4;
export const BOOST = 8;

/** Everything to tune about how the cars feel. */
export const FEEL = {
  /** Top speed without help, metres a second. */
  top: 60,
  /** How hard the engine pushes from a standstill. */
  push: 19,
  brake: 34,
  /** How fast a car can change direction, metres a second squared. */
  grip: 33,
  /** How quickly the nose follows the wheel. Lower is heavier. */
  nose: 8,
  /** Extra top speed in the tow of another car, and with the boost on. */
  tow: 0.12,
  boost: 0.24,
  /** Parts of the boost that one second in the tow, one second of drifting and one second of boosting are worth. */
  fillTow: 0.36,
  fillDrift: 0.26,
  burn: 0.46,
  gravity: 24,
  /** Metres of rough ground between the road and the wall. */
  shoulder: 3.2,
};

/** Metres behind a car where its tow reaches. */
const TOW_REACH = 36;
/** Metres between two points of the track. */
const STEP = 2;

const clamp = (v, low, high) => (v < low ? low : v > high ? high : v);
const turnTo = (from, to) => {
  let d = (to - from) % (2 * Math.PI);
  if (d > Math.PI) d -= 2 * Math.PI;
  if (d < -Math.PI) d += 2 * Math.PI;
  return d;
};

// ---- The track ----

/** Turns the points of a design into a closed road with a point every two metres. */
export function makeTrack(design) {
  const points = design.points;
  const m = points.length;
  const raw = [];
  let total = 0;
  for (let k = 0; k < m; k++) {
    const a = points[(k + m - 1) % m];
    const b = points[k];
    const c = points[(k + 1) % m];
    const d = points[(k + 2) % m];
    for (let j = 0; j < 20; j++) {
      const t = j / 20;
      const at = { x: curve(a.x, b.x, c.x, d.x, t), z: curve(a.z, b.z, c.z, d.z, t), y: curve(a.y, b.y, c.y, d.y, t), w: b.w + (c.w - b.w) * t * t * (3 - 2 * t), s: 0 };
      const last = raw.length > 0 ? raw[raw.length - 1] : null;
      if (last) total += Math.hypot(at.x - last.x, at.z - last.z);
      at.s = total;
      raw.push(at);
    }
  }
  const end = raw[raw.length - 1];
  total += Math.hypot(raw[0].x - end.x, raw[0].z - end.z);

  const n = Math.round(total / STEP);
  const gap = total / n;
  const track = { n, gap, length: total, x: [], z: [], y: [], half: [], tx: [], tz: [], heading: [], bend: [], bank: [], line: [], speed: [], turns: [] };
  let j = 0;
  for (let i = 0; i < n; i++) {
    const s = i * gap;
    while (j < raw.length - 1 && raw[j + 1].s <= s) j++;
    const a = raw[j];
    const b = j + 1 < raw.length ? raw[j + 1] : { x: raw[0].x, z: raw[0].z, y: raw[0].y, w: raw[0].w, s: total };
    const t = b.s > a.s ? (s - a.s) / (b.s - a.s) : 0;
    track.x.push(a.x + (b.x - a.x) * t);
    track.z.push(a.z + (b.z - a.z) * t);
    track.y.push(a.y + (b.y - a.y) * t);
    track.half.push((a.w + (b.w - a.w) * t) / 2);
  }
  for (let i = 0; i < n; i++) {
    const a = (i + n - 1) % n;
    const b = (i + 1) % n;
    const long = Math.hypot(track.x[b] - track.x[a], track.z[b] - track.z[a]);
    track.tx.push((track.x[b] - track.x[a]) / long);
    track.tz.push((track.z[b] - track.z[a]) / long);
    track.heading.push(Math.atan2(track.tx[i], track.tz[i]));
  }
  const bend = [];
  for (let i = 0; i < n; i++) bend.push(-turnTo(track.heading[(i + n - 2) % n], track.heading[(i + 2) % n]) / (4 * gap));
  track.bend = soften(bend, 3);
  track.bank = soften(track.bend.map((k) => clamp(-k * 7, -0.15, 0.15)), 8);
  findLine(track);
  track.turns = findTurns(track);
  return track;
}

function curve(a, b, c, d, t) {
  return 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
}

function soften(values, times) {
  const n = values.length;
  let from = values;
  for (let k = 0; k < times; k++) {
    const to = [];
    for (let i = 0; i < n; i++) to.push(from[i] * 0.5 + (from[(i + n - 1) % n] + from[(i + 1) % n]) * 0.25);
    from = to;
  }
  return from;
}

/** The line a good driver takes, and how fast each point of it can be driven. */
function findLine(track) {
  const { n, gap, x, z, tx, tz, half } = track;
  const line = new Array(n).fill(0);
  for (const reach of [14, 7, 4]) {
    for (let pass = 0; pass < 26; pass++) {
      for (let i = 0; i < n; i++) {
        const a = (i + n - reach) % n;
        const b = (i + reach) % n;
        const mx = (x[a] - tz[a] * line[a] + x[b] - tz[b] * line[b]) / 2 - x[i];
        const mz = (z[a] + tx[a] * line[a] + z[b] + tx[b] * line[b]) / 2 - z[i];
        const room = half[i] - 2.2;
        line[i] += (clamp(-mx * tz[i] + mz * tx[i], -room, room) - line[i]) * 0.6;
      }
    }
  }
  const speed = [];
  for (let i = 0; i < n; i++) {
    const a = (i + n - 4) % n;
    const b = (i + 4) % n;
    const px = (k) => x[k] - tz[k] * line[k];
    const pz = (k) => z[k] + tx[k] * line[k];
    const into = Math.atan2(px(i) - px(a), pz(i) - pz(a));
    const out = Math.atan2(px(b) - px(i), pz(b) - pz(i));
    const k = Math.abs(turnTo(into, out)) / (4 * gap);
    speed.push(Math.min(FEEL.top * 1.4, Math.sqrt((FEEL.grip * 0.9) / Math.max(k, 0.0001))));
  }
  for (let i = 2 * n - 1; i >= 0; i--) {
    const next = speed[(i + 1) % n];
    speed[i % n] = Math.min(speed[i % n], Math.sqrt(next * next + 2 * FEEL.brake * 0.62 * gap));
  }
  track.line = line;
  track.speed = speed;
}

/** The corners in the order they come, so that people can talk about turn four. */
function findTurns(track) {
  const { n, gap, bend } = track;
  const turns = [];
  let start = 0;
  while (start < n && Math.abs(bend[start]) > 0.007) start++;
  let open = null;
  for (let k = 0; k <= n; k++) {
    const i = (start + k) % n;
    const way = Math.abs(bend[i]) < 0.007 || k === n ? 0 : Math.sign(bend[i]);
    if (open && way !== open.way) {
      if (open.angle > 0.42) turns.push(open);
      open = null;
    }
    if (way !== 0) {
      open ??= { from: i, to: i, way, angle: 0 };
      open.to = i;
      open.angle += Math.abs(bend[i]) * gap;
    }
  }
  return turns.sort((a, b) => a.from - b.from);
}

/** The height of the road, d metres to the right of its middle. */
export function heightAt(track, i, part, d) {
  const j = (i + 1) % track.n;
  const y = track.y[i] + (track.y[j] - track.y[i]) * part;
  const bank = track.bank[i] + (track.bank[j] - track.bank[i]) * part;
  const wide = track.half[i] + FEEL.shoulder;
  return y + clamp(d, -wide, wide) * bank;
}

// ---- A race ----

/** What a car is, in the order it travels between the server and the browsers. Add a field here and it travels too. */
export const FIELDS = [
  'x', 'z', 'y', 'vx', 'vz', 'vy', 'h', 'yaw',
  // What the driver does: the wheel from -100 left to 100 right, and GAS, BRAKE, DRIFT and BOOST
  'hand', 'flags', 'steer',
  // The point of the track it is at, how far beyond it (0 to 1), and metres to the right of the middle
  'i', 'part', 'd',
  // 0 before the first line, then 1 for the first lap. since: when the lap began. done: the time at the finish, or 0
  'lap', 'since', 'done',
  // How many times it has rolled back over the line and not come forward again
  'back',
  // 0 to 1: the boost saved up, how deep in a tow, how much it slides, how hard it was just hit
  'boost', 'draft', 'slide', 'hurt',
  // Seconds left of a spin, and steps without getting anywhere
  'spin', 'stuck',
  // 1 in the air, 1 when a computer drives, and where across the road that driver wants to be
  'air', 'auto', 'lane',
];

export function newRace(track, laps, seats) {
  const race = { track, laps, t: 0, cars: [], events: [] };
  for (let seat = 0; seat < seats; seat++) {
    const back = 9 + seat * 7;
    const at = track.n - back / track.gap;
    const i = Math.floor(at);
    const d = seat % 2 === 0 ? -2.3 : 2.3;
    const car = {};
    for (const field of FIELDS) car[field] = 0;
    car.i = i;
    car.part = at - i;
    car.d = d;
    car.x = track.x[i] + track.tx[i] * car.part * track.gap - track.tz[i] * d;
    car.z = track.z[i] + track.tz[i] * car.part * track.gap + track.tx[i] * d;
    car.y = heightAt(track, i, car.part, d);
    car.h = track.heading[i];
    car.boost = 0.25;
    car.auto = 1;
    car.lane = d;
    race.cars.push(car);
  }
  return race;
}

/** Laps driven since the first line, so 1.5 is the middle of the second lap. Below 0 on the grid. */
export const progress = (track, car) => car.lap - 1 + (car.i + car.part) / track.n;

/** Goes on by one step. race.events then holds what happened: { type, seat, other, power }. */
export function step(race) {
  const { cars } = race;
  race.t++;
  race.events = [];
  let lead = -9;
  for (const car of cars) if (!car.auto && !car.done) lead = Math.max(lead, progress(race.track, car));
  cars.forEach((car, seat) => {
    if (car.auto || car.done) think(race, car, seat, lead);
  });
  tow(race);
  cars.forEach((car, seat) => drive(race, car, seat));
  bump(race);
  cars.forEach((car, seat) => settle(race, car, seat));
}

const tell = (race, type, seat, other, power) => race.events.push({ type, seat, other, power });

function drive(race, car, seat) {
  const { track } = race;
  const isGo = race.t > GO;
  const has = (flag) => (car.flags & flag) !== 0;
  car.hurt = Math.max(0, car.hurt - DT * 2.2);

  let fx = Math.sin(car.h);
  let fz = Math.cos(car.h);
  let on = car.vx * fx + car.vz * fz;

  if (car.spin > 0) {
    car.spin = Math.max(0, car.spin - DT);
    car.h += car.yaw * DT;
    const slow = Math.max(0, 1 - DT * 1.9);
    car.vx *= slow;
    car.vz *= slow;
    if (car.spin === 0) {
      // Comes out of a spin the right way round
      car.h = track.heading[car.i];
      car.yaw = 0;
      const v = Math.min(18, Math.hypot(car.vx, car.vz));
      car.vx = track.tx[car.i] * v;
      car.vz = track.tz[car.i] * v;
    }
    return;
  }

  car.steer += clamp(car.hand / 100 - car.steer, -DT * 7, DT * 7);
  const hard = Math.abs(car.steer);
  const isOff = Math.abs(car.d) > track.half[car.i] + 0.4;
  const grip = FEEL.grip * (isOff ? 0.72 : 1) * (car.air ? 0.12 : 1);

  const isSliding = !car.air && on > 17 && hard > 0.2 && (has(DRIFT) || (car.slide > 0.45 && has(GAS) && !has(BRAKE)));
  car.slide += clamp((isSliding ? 1 : 0) - car.slide, -DT * 2.8, DT * 6);

  // The nose turns as fast as the tyres allow, and a slide turns it further
  const most = Math.min(Math.abs(on) * 0.16, (grip * (1 + 0.34 * car.slide)) / Math.max(9, Math.abs(on)));
  // Lets go of the wheel: the car finds the way of the road by itself, a little
  const help = car.air || on < 6 ? 0 : clamp(turnTo(car.h, track.heading[car.i]) * 1.5, -0.4, 0.4) * (1 - hard) * (1 - hard);
  car.yaw += (-car.steer * most * Math.sign(on || 1) + help - car.yaw) * Math.min(1, DT * FEEL.nose);
  car.h += car.yaw * DT;
  fx = Math.sin(car.h);
  fz = Math.cos(car.h);
  on = car.vx * fx + car.vz * fz;
  let side = -car.vx * fz + car.vz * fx;

  // Tyres pull the car the way the nose points, late in a slide
  side -= side * Math.min(1, DT * (car.air ? 0.4 : isOff ? 5 : 11.5 - 8.2 * car.slide));

  const wasBoosting = car.boost > 0 && (car.flags & 16) !== 0;
  const isBoosting = isGo && has(BOOST) && !car.air && car.boost > (wasBoosting ? 0 : 0.12);
  if (isBoosting && !wasBoosting) tell(race, 'boost', seat, -1, car.draft);
  car.flags = isBoosting ? car.flags | 16 : car.flags & ~16;
  if (isBoosting) car.boost = Math.max(0, car.boost - DT * FEEL.burn);
  if (isGo) car.boost = Math.min(1, car.boost + DT * (car.draft > 0.3 ? car.draft * FEEL.fillTow : 0) + DT * (car.slide > 0.5 ? FEEL.fillDrift : 0));

  if (isGo && !car.air) {
    const top = FEEL.top * (1 + FEEL.tow * car.draft + (isBoosting ? FEEL.boost : 0)) * (isOff ? 0.52 : 1) * pace(car, seat, race);
    const isPushing = has(GAS) || isBoosting;
    if (isPushing && on < top) on += DT * FEEL.push * (isBoosting ? 1.5 : 1) * (1 - Math.max(0, on / top) ** 1.7);
    else on -= DT * (on > top ? 5 + (on - top) * 0.9 : 3 + on * 0.05) * Math.sign(on);
    if (has(BRAKE)) on = on > 0 ? Math.max(0, on - DT * FEEL.brake) : Math.max(-7, on - DT * 9);
    on -= DT * car.slide * 4.2 * Math.sign(on);
  }
  car.vx = fx * on - fz * side;
  car.vz = fz * on + fx * side;
}

/** The computer drivers are not equally quick, and stay near the people. */
function pace(car, seat, race) {
  if (!car.auto || car.done) return car.done ? 0.62 : 1;
  return 0.99 - (seat % 4) * 0.012 + clamp(race.pull?.[seat] ?? 0, -0.075, 0.05);
}

function tow({ cars }) {
  for (const car of cars) {
    let best = 0;
    const fx = Math.sin(car.h);
    const fz = Math.cos(car.h);
    const on = car.vx * fx + car.vz * fz;
    if (on > 22 && !car.air) {
      for (const other of cars) {
        if (other === car) continue;
        const dx = other.x - car.x;
        const dz = other.z - car.z;
        const ahead = dx * fx + dz * fz;
        if (ahead < 3 || ahead > TOW_REACH || Math.sin(other.h) * fx + Math.cos(other.h) * fz < 0.8) continue;
        const wide = 1.5 + ahead * 0.045;
        const off = Math.abs(-dx * fz + dz * fx) / wide;
        if (off < 1) best = Math.max(best, Math.min(1, (1 - off * off) * 1.25) * (1 - 0.55 * (ahead / TOW_REACH)));
      }
    }
    // Fades slowly, so that whoever pulls out keeps the speed for the pass
    car.draft += (best - car.draft) * DT * (best > car.draft ? 3.2 : 1.1);
  }
}

/** Two cars push each other apart. Each counts as two circles, one at the nose and one at the tail. */
function bump(race) {
  const { cars } = race;
  for (let a = 0; a < cars.length; a++) {
    for (let b = a + 1; b < cars.length; b++) {
      const p = cars[a];
      const q = cars[b];
      const dx = q.x - p.x;
      const dz = q.z - p.z;
      if (dx * dx + dz * dz > 25 || Math.abs(q.y - p.y) > 1.6) continue;
      let deep = 0;
      let nx = 0;
      let nz = 0;
      for (const i of [-1.2, 1.2]) {
        for (const j of [-1.2, 1.2]) {
          const ex = dx + Math.sin(q.h) * j - Math.sin(p.h) * i;
          const ez = dz + Math.cos(q.h) * j - Math.cos(p.h) * i;
          const far = Math.hypot(ex, ez);
          if (2.1 - far > deep && far > 0.01) {
            deep = 2.1 - far;
            nx = ex / far;
            nz = ez / far;
          }
        }
      }
      if (deep === 0) continue;
      p.x -= (nx * deep) / 2;
      p.z -= (nz * deep) / 2;
      q.x += (nx * deep) / 2;
      q.z += (nz * deep) / 2;
      const into = (p.vx - q.vx) * nx + (p.vz - q.vz) * nz;
      if (into <= 0) continue;
      const push = into * 0.68;
      p.vx -= nx * push;
      p.vz -= nz * push;
      q.vx += nx * push;
      q.vz += nz * push;
      if (into > 2.5) {
        p.hurt = Math.max(p.hurt, Math.min(1, into / 14));
        q.hurt = Math.max(q.hurt, Math.min(1, into / 14));
        tell(race, 'touch', a, b, into);
      }
    }
  }
}

/** Moves a car, keeps it between the walls and on the ground, and counts its laps. */
function settle(race, car, seat) {
  const { track } = race;
  const { n, gap, x, z, tx, tz } = track;
  car.x += car.vx * DT;
  car.z += car.vz * DT;

  let i = car.i;
  let on = (car.x - x[i]) * tx[i] + (car.z - z[i]) * tz[i];
  for (let k = 0; k < 8; k++) {
    const next = (i + 1) % n;
    const beyond = (car.x - x[next]) * tx[next] + (car.z - z[next]) * tz[next];
    if (beyond < 0) break;
    i = next;
    on = beyond;
    if (i === 0) crossLine(race, car, seat, on);
  }
  for (let k = 0; k < 8 && on < 0; k++) {
    if (i === 0) {
      car.lap--;
      car.back++;
    }
    i = (i + n - 1) % n;
    on = (car.x - x[i]) * tx[i] + (car.z - z[i]) * tz[i];
  }
  car.i = i;
  car.part = clamp(on / gap, 0, 0.999);
  car.d = -(car.x - x[i]) * tz[i] + (car.z - z[i]) * tx[i];

  const wall = track.half[i] + FEEL.shoulder - 0.95;
  if (Math.abs(car.d) > wall) hitWall(race, car, seat, wall);

  const ground = heightAt(track, i, car.part, car.d);
  const free = car.y + car.vy * DT;
  car.vy -= FEEL.gravity * DT;
  if (free > ground + 0.04 && (car.air || free > ground + 0.09)) {
    car.air = 1;
    car.y = free;
  } else {
    if (car.air) tell(race, 'land', seat, -1, -car.vy);
    car.air = 0;
    car.vy = clamp((ground - car.y) / DT, -30, 11);
    car.y = ground;
  }

  // Somebody who is stuck or drives the wrong way is put back on the road
  const way = car.vx * tx[i] + car.vz * tz[i];
  car.stuck = race.t > GO + RATE && car.spin === 0 && (way < -4 || (Math.hypot(car.vx, car.vz) < 3 && (car.auto || Math.abs(turnTo(car.h, track.heading[i])) > 0.9))) ? car.stuck + 1 : 0;
  if (car.stuck > RATE * 1.4) {
    car.stuck = 0;
    car.d = track.line[i];
    car.x = x[i] + tx[i] * car.part * gap - tz[i] * car.d;
    car.z = z[i] + tz[i] * car.part * gap + tx[i] * car.d;
    car.h = track.heading[i];
    car.vx = tx[i] * 12;
    car.vz = tz[i] * 12;
    car.yaw = 0;
  }
}

function crossLine(race, car, seat, beyond) {
  const speed = Math.max(1, Math.hypot(car.vx, car.vz));
  const now = (race.t - GO) * DT - beyond / speed;
  // Someone who rolled back over the line comes forward into the lap they were in, however long they waited behind it
  if (car.back > 0) {
    car.back--;
    car.lap++;
    return;
  }
  if (car.lap > 0 && !car.done) tell(race, 'lap', seat, car.lap, now - car.since);
  if (car.lap === race.laps && !car.done) {
    car.done = now;
    tell(race, 'finish', seat, -1, now);
  }
  car.lap++;
  car.since = now;
}

function hitWall(race, car, seat, wall) {
  const { tx, tz, x, z, gap, heading } = race.track;
  const i = car.i;
  const way = Math.sign(car.d);
  // Points out of the road, into the wall
  const nx = -tz[i] * way;
  const nz = tx[i] * way;
  car.d = way * wall;
  car.x = x[i] + tx[i] * car.part * gap - tz[i] * car.d;
  car.z = z[i] + tz[i] * car.part * gap + tx[i] * car.d;
  const into = car.vx * nx + car.vz * nz;
  if (into <= 0) return;
  car.vx -= nx * into * 1.3;
  car.vz -= nz * into * 1.3;
  const keep = 1 - Math.min(0.4, 0.004 + into * 0.014);
  car.vx *= keep;
  car.vz *= keep;
  car.h += turnTo(car.h, heading[i]) * Math.min(0.5, 0.06 + into * 0.03);
  car.hurt = Math.max(car.hurt, Math.min(1, 0.25 + into / 16));
  if (into > 14 && car.spin === 0) {
    car.spin = 1.05;
    car.yaw = way * 7;
    car.slide = 0;
    tell(race, 'crash', seat, -1, into);
  } else if (into > 2.5) tell(race, 'wall', seat, -1, into);
}

// ---- The computer drivers ----

function think(race, car, seat, lead) {
  const { track, cars } = race;
  const { n, gap, x, z, tx, tz, line, half } = track;
  const on = Math.hypot(car.vx, car.vz);
  if (car.auto) {
    race.pull ??= [];
    race.pull[seat] = lead < -8 ? 0 : (lead - progress(track, car)) * 0.55;
  }

  const ahead = (car.i + Math.round((7 + on * 0.36) / gap)) % n;
  let want = line[ahead] + ((seat % 3) - 1) * 0.5;
  let isBlocked = false;
  for (const other of cars) {
    if (other === car) continue;
    const far = (((other.i + other.part - car.i - car.part + n * 1.5) % n) - n / 2) * gap;
    const slower = on - Math.hypot(other.vx, other.vz);
    if (far > 0.5 && far < 9 + Math.max(0, slower) * 1.1 && Math.abs(other.d - car.d) < 2.7 && (slower > 1 || car.boost > 0.6 || far < 6)) {
      // Goes past on the side with more room
      want = other.d > (line[ahead] + other.d * 0.2) * 0.5 ? other.d - 3.2 : other.d + 3.2;
      isBlocked = far < 7;
    } else if (Math.abs(far) < 5 && Math.abs(other.d - want) < 2.4) {
      want = other.d + (car.d > other.d ? 2.7 : -2.7);
    }
  }
  const room = half[ahead] - 1.3;
  car.lane += clamp(clamp(want, -room, room) - car.lane, -DT * 7, DT * 7);

  const gx = x[ahead] - tz[ahead] * car.lane - car.x;
  const gz = z[ahead] + tx[ahead] * car.lane - car.z;
  const err = turnTo(car.h, Math.atan2(gx, gz));
  const reach = Math.max(6, Math.hypot(gx, gz));
  // The turn that leads through the point ahead, as a part of the sharpest one the tyres allow
  const need = (2 * Math.sin(err) * Math.max(6, on)) / reach;
  const most = Math.min(Math.max(2, on) * 0.16, FEEL.grip / Math.max(9, on));
  car.hand = Math.round(clamp((-need / most) * 100, -100, 100));

  let limit = 200;
  for (let k = 1; k <= 4; k++) limit = Math.min(limit, track.speed[(car.i + k * 2) % n]);
  limit *= 0.95 - (seat % 4) * 0.012;
  const isStraight = Math.abs(track.bend[ahead]) < 0.006 && Math.abs(track.bend[(ahead + 14) % n]) < 0.009;
  car.flags &= 16;
  if (car.done) limit = Math.min(limit, 36);
  if (on < limit) car.flags |= GAS;
  if (on > limit + 1.5) car.flags |= BRAKE;
  if (!car.done && isStraight && !isBlocked && limit > on + 6 && (car.boost > 0.55 || (car.flags & 16) !== 0)) car.flags |= BOOST;
}

/** Drives one lap alone, to prove that a track can be driven. */
export function tryOut(track) {
  const race = newRace(track, 1, 1);
  const trial = { isDone: false, time: 0, walls: 0, crashes: 0, slowest: 99 };
  for (let k = 0; k < RATE * 110 && !trial.isDone; k++) {
    step(race);
    for (const event of race.events) {
      if (event.type === 'wall') trial.walls++;
      if (event.type === 'crash') trial.crashes++;
    }
    const car = race.cars[0];
    if (race.t > GO + RATE * 4) trial.slowest = Math.min(trial.slowest, Math.hypot(car.vx, car.vz));
    if (car.done) {
      trial.isDone = true;
      trial.time = car.done;
    }
  }
  return trial;
}

// ---- Moving cars between the server and the browsers ----

/** Every car as numbers, one after another. */
export function save(race) {
  const out = [];
  for (const car of race.cars) for (const field of FIELDS) out.push(car[field]);
  return out;
}

export function load(race, t, numbers) {
  race.t = t;
  race.cars = [];
  for (let k = 0; k + FIELDS.length <= numbers.length; k += FIELDS.length) {
    const car = {};
    FIELDS.forEach((field, j) => (car[field] = numbers[k + j]));
    race.cars.push(car);
  }
}

/** What the server needs to know of each car: progress, time at the finish, speed, tow, boost, and how to draw it later. */
export function look(race) {
  const out = [];
  for (const car of race.cars) out.push(progress(race.track, car), car.done, Math.hypot(car.vx, car.vz), car.draft, (car.flags & 16) !== 0 ? 1 : 0, car.x, car.y, car.z, car.h, car.steer, car.slide);
  return out;
}

export function sit(race, seat, auto) {
  const car = race.cars[seat];
  car.auto = auto ? 1 : 0;
  car.lane = car.d;
  if (!auto) {
    car.hand = 0;
    car.flags = 0;
  }
}

export function hold(race, seat, hand, flags) {
  const car = race.cars[seat];
  if (car.auto || car.done) return;
  car.hand = clamp(Math.round(hand), -100, 100);
  car.flags = (car.flags & 16) | (flags & 15);
}
