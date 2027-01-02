// The slope and how a board rides it. The browser rides with this file, and the server rides the same
// file with the same input to decide the race, so it has no imports and reads no clock and no random source.
//
// Metres and seconds. s runs down the slope from the start, x to the rider's right, y up.

export const TICK = 1 / 60;
export const KNOBS = {
  gravity: 9.8,
  turning: 1.55, // how hard a full lean turns the board
  grip: 0.55, // how strongly the board seeks the way down by itself
  dragUpright: 0.0088,
  dragCrouched: 0.0044,
  pop: 1.9, // upward speed of a jump, in m/s
  charge: 1.5, // what a full crouch before it adds
  spin: 7.4, // radians a second with the arms out
  boost: 4.2, // extra push after a gate or a clean landing, in m/s²
  topSpeed: 38,
};

/** Snow beyond the edge of the run that can still be ridden. */
export const EDGE = 12;
/** Flat snow after the finish. */
export const RUNOUT = 130;
export const LONGEST_SECONDS = 200;

const clamp = (v, low, high) => (v < low ? low : v > high ? high : v);
const ease = (t) => (t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t));
const RAD = Math.PI / 180;

export function randomFrom(seed) {
  let at = seed | 0;
  return () => {
    at = (at + 0x6d2b79f5) | 0;
    let t = Math.imul(at ^ (at >>> 15), 1 | at);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Builds the slope of a mountain. The mountain is the server's Mountain record as JSON. */
export function makeSlope(mountain) {
  const { length, bumps, shape } = mountain;
  const random = randomFrom(mountain.seed);
  const phase = [0, 1, 2, 3, 4, 5].map(() => random() * 6.28);
  const end = length + RUNOUT;
  const count = end + 2;
  const drop = new Float64Array(count);
  const middle = new Float64Array(count);
  const wide = new Float64Array(count);

  const along = (s, field) => {
    const at = clamp(s / length, 0, 1) * (shape.length - 1);
    const i = Math.min(shape.length - 2, Math.floor(at));
    return shape[i][field] + (shape[i + 1][field] - shape[i][field]) * ease(at - i);
  };

  for (let s = 0; s < count; s++) {
    // Gentle at the start, and nearly flat after the finish
    const calm = ease(s / 30) * (1 - ease((s - length) / 50));
    const pitch = 5 + (along(s, 'pitch') - 5) * calm - (s > length ? 3 * ease((s - length) / 60) : 0);
    const turn = along(s, 'turn') * ease(s / 60) * (1 - ease((s - length + 60) / 60));
    drop[s] = s === 0 ? 0 : drop[s - 1] - Math.tan(pitch * RAD);
    middle[s] = s === 0 ? 0 : middle[s - 1] + Math.tan(turn * RAD);
    wide[s] = along(s, 'width') / 2 + (s > length ? 8 * ease((s - length) / 40) : 0);
  }

  const read = (table, s) => {
    const at = clamp(s, 0, end);
    const i = Math.floor(at);
    return table[i] + (table[i + 1] - table[i]) * (at - i);
  };
  const center = (s) => read(middle, s);
  const half = (s) => read(wide, s);

  const jumps = mountain.jumps.map((j) => {
    const s = Math.round(j.at * length);
    const reach = Math.max(0, half(s) - 6);
    return { s, x: center(s) + j.side * reach, half: 4.6, long: 9 + 7 * j.size, high: 1 + 1.4 * j.size };
  });
  const jumpAt = new Int8Array(count).fill(-1);
  jumps.forEach((j, i) => {
    for (let s = Math.floor(j.s - j.long); s <= j.s; s++) if (s >= 0) jumpAt[s] = i;
  });

  // One side of the valley is often open, so that the view is seen over the edge
  const wallSlope = (s, side) => 0.32 + 0.5 * Math.sin(s * 0.0068 + phase[side < 0 ? 4 : 5]);

  /** The snow without the jumps. */
  const terrain = (x, s) => {
    const off = x - center(s);
    const d = Math.abs(off) - half(s);
    let y = read(drop, s) + bumps * (0.34 * Math.sin(s * 0.21 + phase[0]) * Math.sin(x * 0.17 + phase[1]) + 0.55 * Math.sin(s * 0.085 + phase[2]));
    if (d > 0) {
      const near = d < EDGE + 2 ? d : EDGE + 2;
      y += 0.02 * near * near;
      if (d > EDGE + 2) {
        const far = d - EDGE - 2;
        const wild = ease(far / 70);
        const slant = wallSlope(s, off);
        y += slant > 0 ? 55 * (1 - Math.exp((-far * slant) / 55)) : far * slant;
        y += wild * (9 * Math.sin(x * 0.021 + phase[3]) * Math.sin(s * 0.017 + phase[1]) + 3.2 * Math.sin(x * 0.061 + s * 0.043 + phase[2]) + 1.1 * Math.sin(x * 0.15 - s * 0.12 + phase[0]));
      }
    }
    // Above the start the mountain goes on, and after the finish it falls into the valley
    if (s < 0) y -= s * 0.35;
    else if (s > end) y -= Math.min(0.004 * (s - end) * (s - end), (s - end) * 0.7);
    return y;
  };

  const rampOf = (j, x, s) => {
    const t = (s - (j.s - j.long)) / j.long;
    if (t <= 0 || t > 1) return 0;
    const side = 1 - ease((Math.abs(x - j.x) - j.half) / 0.7);
    return side <= 0 ? 0 : j.high * t * t * side;
  };

  const ground = (x, s) => {
    const i = jumpAt[clamp(Math.floor(s), 0, end)];
    return i < 0 ? terrain(x, s) : terrain(x, s) + rampOf(jumps[i], x, s);
  };

  const gates = mountain.gates.map((g) => {
    const s = Math.round(g.at * length);
    return { s, x: center(s) + g.side * Math.max(0, half(s) - 5), half: 3.4 };
  });

  // A way down that is always clear of trees: through every gate and over every jump
  const knots = [{ s: 0, off: 0 }, { s: length, off: 0 }];
  for (const g of gates) knots.push({ s: g.s, off: g.x - center(g.s) });
  for (const j of jumps) knots.push({ s: j.s - j.long - 8, off: j.x - center(j.s) }, { s: j.s + 34, off: j.x - center(j.s) });
  knots.sort((a, b) => a.s - b.s);
  const way = new Float64Array(count);
  for (let s = 0, k = 0; s < count; s++) {
    while (k < knots.length - 2 && s >= knots[k + 1].s) k++;
    const from = knots[k];
    const to = knots[k + 1];
    way[s] = middle[s] + from.off + (to.off - from.off) * ease((s - from.s) / Math.max(1, to.s - from.s));
  }
  const line = (s) => read(way, s);

  const trees = [];
  const plant = (s, x, near) => trees.push({ s, x, near, size: 0.65 + random() * 0.75, turn: random() * 6.28, shade: random() });
  const { amount, onSlope } = mountain.trees;
  for (let s = 26; s < end - 4; s += 2) {
    const w = half(s);
    const mid = center(s);
    if (s < length - 30 && random() < onSlope * 0.16) {
      const x = mid + (random() * 2 - 1) * (w - 1);
      const clear = jumps.some((j) => s > j.s - j.long - 30 && s < j.s + 75) ? 10 : 5.5;
      if (Math.abs(x - line(s)) > clear) plant(s, x, true);
    }
    for (const side of [-1, 1]) {
      const open = clamp((wallSlope(s, side) + 0.15) * 1.6, 0.12, 1);
      // Trees stand in groves, with clearings between them
      const grove = 0.35 + 0.65 * ease(0.5 + Math.sin(s * 0.035 + phase[side < 0 ? 2 : 3]));
      if (random() < amount * open * grove * 0.8) plant(s + random() * 2, mid + side * (w + 1.8 + random() * (EDGE - 2)), true);
      for (let i = 0; i < 2; i++) {
        if (random() < amount * open * 0.75) plant(s + random() * 2, mid + side * (w + EDGE + 2 + 105 * random() * random()), false);
      }
    }
  }

  // Only trees that can be reached, sorted into 8 metre stretches
  const rows = Array.from({ length: Math.ceil(end / 8) + 1 }, () => []);
  for (const t of trees) if (t.near) rows[Math.floor(t.s / 8)].push(t);

  return { length, end, center, half, terrain, ground, rampOf, line, gates, jumps, trees, rows };
}

export function newRide(slope) {
  return {
    t: 0, x: 0, s: 2, y: slope.ground(0, 2), v: 5, vy: 0, heading: 0, edge: 0, crouch: 0,
    air: false, vx: 0, vs: 0, flown: 0, flight: 0, slow: 1, spun: 0, spinning: 0,
    boost: 0, fallen: 0, safe: 0, charged: 0, gate: 0, jump: 0,
    gates: 0, longest: 0, spins: 0, falls: 0, done: false, time: 0,
    /** What happened: gate, miss, jump, land, touch, fall, tree, finish. play() starts it afresh. */
    events: [],
  };
}

const fall = (r, why) => {
  r.fallen = 1.15;
  r.safe = 2.4;
  r.falls++;
  r.v *= 0.3;
  r.boost = 0;
  r.spun = 0;
  r.spinning = 0;
  r.events.push(why);
};

const takeOff = (slope, r, up) => {
  r.air = true;
  r.vx = r.v * Math.sin(r.heading);
  r.vs = r.v * Math.cos(r.heading);
  r.vy = up;
  r.flown = 0;
  r.spun = 0;
  r.spinning = 0;
  // How long the flight will be, so that a big one can slow down in the middle and be ready to land
  let { x, s, y } = r;
  let vy = up;
  let time = 0;
  while (time < 5) {
    time += 0.06;
    x += r.vx * 0.06;
    s += r.vs * 0.06;
    vy -= KNOBS.gravity * 0.06;
    y += vy * 0.06;
    if (y <= slope.ground(x, s)) break;
  }
  r.flight = time;
};

const land = (slope, r, down) => {
  r.air = false;
  r.slow = 1;
  const turned = Math.abs(r.spun);
  const halves = Math.round(turned / Math.PI);
  const off = Math.abs(turned - halves * Math.PI);
  r.heading = Math.atan2(r.vx, r.vs);
  r.v = Math.min(KNOBS.topSpeed, Math.hypot(r.vx, r.vs));
  r.vy = 0;
  if (off > 0.95) {
    fall(r, 'fall');
    return;
  }
  if (r.flown > r.longest) r.longest = r.flown;
  if (halves > r.spins) r.spins = halves;
  if (r.flown > 0.55) {
    r.boost = Math.min(4.5, r.boost + 0.7 * r.flown + 0.75 * halves);
    r.events.push('land');
  } else if (down > 2.5) r.events.push('touch');
  r.spun = 0;
  r.spinning = 0;
};

/**
 * One 60th of a second.
 * lean: -1 left to 1 right. crouch: 0 to 1. jump: true in the step that jumps. spin: -1 to 1, only used in the air.
 */
export function step(slope, r, lean, crouch, jump, spin) {
  const dt = TICK;
  const { gravity } = KNOBS;
  r.t++;

  if (r.done) {
    lean *= 0.4;
    crouch = 0;
    jump = false;
  }
  if (r.fallen > 0) {
    r.fallen -= dt;
    lean = 0;
    crouch = 0;
    jump = false;
  }
  if (r.safe > 0) r.safe -= dt;
  r.edge += (lean - r.edge) * Math.min(1, dt * 11);
  r.crouch += (crouch - r.crouch) * Math.min(1, dt * 12);
  r.charged = Math.max(r.crouch, r.charged - dt * 2.2);

  const fromS = r.s;
  const fromX = r.x;

  if (r.air) {
    const isBig = r.flight > 0.95;
    r.slow = isBig ? 1 - 0.5 * ease((r.flown - 0.1) / 0.3) * ease((r.flight - r.flown - 0.05) / 0.3) : 1;
    const step = dt * r.slow;
    r.flown += step;
    r.vx += r.edge * 4 * step;
    r.x += r.vx * step;
    r.s += r.vs * step;
    r.vy -= gravity * step;
    r.y += r.vy * step;
    if (spin !== 0 && r.flight - r.flown > 0.22) {
      r.spinning += (spin * KNOBS.spin - r.spinning) * Math.min(1, step * 14);
      r.spun += r.spinning * step;
    } else {
      // Let go, and the board finds the nearest way to land
      const target = Math.round(r.spun / Math.PI) * Math.PI;
      r.spun += (target - r.spun) * Math.min(1, step * 11);
      r.spinning = 0;
    }
    const floor = slope.ground(r.x, r.s);
    if (r.y <= floor) {
      r.y = floor;
      land(slope, r, -r.vy);
    }
  } else {
    r.slow = 1;
    const e = 0.7;
    const here = slope.ground(r.x, r.s);
    const slantX = (slope.terrain(r.x + e, r.s) - slope.terrain(r.x - e, r.s)) / (2 * e);
    // Looking back, because ahead of the lip of a jump there is nothing
    const slantS = (here - slope.ground(r.x, r.s - e)) / e;
    const sin = Math.sin(r.heading);
    const cos = Math.cos(r.heading);
    const slant = slantX * sin + slantS * cos;

    const turn = r.edge * KNOBS.turning * (1 - 0.3 * r.crouch) * (0.35 + 9 / (r.v + 9));
    const down = Math.atan2(-slantX, Math.max(0.05, -slantS));
    r.heading += (turn + (down - r.heading) * KNOBS.grip * (r.v < 6 ? 3 : 1)) * dt;
    r.heading = clamp(r.heading, -1.35, 1.35);

    const drag = KNOBS.dragUpright + (KNOBS.dragCrouched - KNOBS.dragUpright) * r.crouch;
    const beyond = clamp(Math.abs(r.x - slope.center(r.s)) - slope.half(r.s), 0, EDGE);
    let push = (-gravity * slant) / Math.sqrt(1 + slant * slant) - drag * r.v * r.v - 0.35;
    push -= r.edge * r.edge * r.v * 0.055 + beyond * 0.0016 * r.v * r.v;
    if (r.boost > 0) {
      r.boost -= dt;
      push += KNOBS.boost;
    }
    if (r.done) push -= 5 + r.v * 0.25;
    else if (r.v < 4.5) push += 4;
    if (r.fallen > 0) push -= r.v * 1.4;
    r.v = clamp(r.v + push * dt, r.done ? 0 : 1.5, KNOBS.topSpeed);

    r.x += r.v * sin * dt;
    r.s = Math.min(slope.end - 2, r.s + r.v * cos * dt);
    const floor = slope.ground(r.x, r.s);
    const rising = r.v * slant;
    if (jump && r.fallen <= 0) {
      r.y = here;
      takeOff(slope, r, rising + KNOBS.pop + KNOBS.charge * r.charged);
      r.charged = 0;
      r.events.push('jump');
    } else if (here + rising * dt > floor + 0.16 && r.v > 7) {
      r.y = here + rising * dt;
      takeOff(slope, r, rising);
      r.events.push('jump');
    } else r.y = floor;
  }

  // The deep snow at the edge turns everybody back
  const mid = slope.center(r.s);
  const reach = slope.half(r.s) + EDGE;
  if (Math.abs(r.x - mid) > reach) {
    const side = r.x > mid ? 1 : -1;
    r.x = mid + side * reach;
    if (r.air) r.vx = -side * 1.5;
    else if (r.heading * side > -0.25) r.heading -= side * 5 * dt;
  }

  if (r.safe <= 0 && !r.done) {
    const row = Math.floor(r.s / 8);
    for (let i = row; i <= row + 1 && i < slope.rows.length; i++) {
      for (const tree of slope.rows[i]) {
        const dx = tree.x - r.x;
        const ds = tree.s - r.s;
        if (dx * dx + ds * ds < 0.5 && r.y - slope.terrain(tree.x, tree.s) < 4 * tree.size) {
          if (r.air) {
            r.vx *= 0.2;
            r.vs *= 0.3;
            r.v *= 0.4;
          }
          r.heading = clamp(-dx * 1.2, -0.7, 0.7);
          fall(r, 'tree');
          i = slope.rows.length;
          break;
        }
      }
    }
  }

  while (r.gate < slope.gates.length && r.s >= slope.gates[r.gate].s) {
    const gate = slope.gates[r.gate++];
    const x = fromX + (r.x - fromX) * ((gate.s - fromS) / Math.max(1e-6, r.s - fromS));
    if (Math.abs(x - gate.x) <= gate.half) {
      r.gates++;
      r.boost = Math.min(4.5, r.boost + 0.6);
      r.events.push('gate');
    } else r.events.push('miss');
  }

  if (!r.done && r.s >= slope.length) {
    r.done = true;
    r.time = (r.t - 1 + (slope.length - fromS) / Math.max(1e-6, r.s - fromS)) * dt;
    r.events.push('finish');
  }
}

/** The bits of the third number of an input. */
export const JUMP = 1;
export const SPIN_RIGHT = 2;
export const SPIN_LEFT = 4;

/**
 * Rides one step with an input of whole numbers, so that the browser and the server ride with exactly the same.
 * lean: -100 to 100. crouch: 0 to 100.
 */
export function play(slope, r, lean, crouch, flags) {
  r.events.length = 0;
  const spin = (flags & SPIN_RIGHT ? 1 : 0) - (flags & SPIN_LEFT ? 1 : 0);
  step(slope, r, clamp(lean, -100, 100) / 100, clamp(crouch, 0, 100) / 100, (flags & JUMP) !== 0, spin);
}

/** What the server keeps and passes on of a ride. */
export const mark = (r) => [r.t, r.x, r.y, r.s, r.heading, r.edge, r.crouch, r.spun, r.v, r.air ? 1 : 0, r.fallen > 0 ? 1 : 0, r.done ? 1 : 0, r.time, r.gates, r.spins, r.longest];

/**
 * Rides by itself: for the opening picture, and to prove that a new run can be finished.
 * sway: metres of wide turns to each side of the way down.
 */
export function pilot(slope, r, sway = 0) {
  const nextJump = slope.jumps.find((j) => j.s >= r.s);
  const toLip = nextJump ? nextJump.s - r.s : 999;
  const isLining = toLip < 45 || r.s - (slope.jumps.findLast((j) => j.s < r.s)?.s ?? -99) < 30;
  const ahead = 7 + r.v * 0.65;
  const wave = isLining ? 0 : sway * Math.sin(r.s * 0.058);
  const x = slope.line(Math.min(slope.end - 3, r.s + ahead)) + wave;
  const want = Math.atan2(x - r.x, ahead);
  const lean = clamp((want - r.heading) * 3.2, -1, 1);
  const turned = Math.abs(r.spun);
  const canSpin = r.air && r.flight > 1.35 && turned < Math.PI * 2 - 0.55 && r.flight - r.flown > 0.3;
  return {
    lean: r.air ? 0 : lean,
    crouch: r.air ? 0.45 : toLip < 30 || Math.abs(lean) < 0.25 ? 1 : 0.2,
    jump: !r.air && toLip < Math.max(0.7, r.v / 45),
    spin: canSpin ? 1 : 0,
  };
}

/** Rides the whole run with the pilot. What it returns proves that the run can be finished. */
export function tryOut(slope) {
  const r = newRide(slope);
  let fastest = 0;
  while (!r.done && r.t < LONGEST_SECONDS * 60) {
    const p = pilot(slope, r);
    r.events.length = 0;
    step(slope, r, p.lean, p.crouch, p.jump, p.spin);
    fastest = Math.max(fastest, r.v);
  }
  return { done: r.done, time: r.time, gates: r.gates, falls: r.falls, longest: r.longest, fastest };
}
