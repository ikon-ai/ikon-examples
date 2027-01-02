// The rules of the lump. The browser shapes with this file and the server judges with the same file (Rules/Lump.cs, through Jint),
// so it reads no clock and no random source, imports nothing and uses plain arrays.
//
// The lump is a fixed number of grains of hot glass. Grains never overlap and never drift apart, which is what keeps the volume.
// Tools move grains: a grab carries them, a push shoves them aside, a cut parts one piece into two, a turn spins everything.

/** How far apart two grains rest. */
export const D = 0.17;
/** Grains closer than this belong to one piece. */
export const LINK = 1.45 * D;
/** Two pieces closer than this pull together and join. */
export const JOIN = 1.9 * D;
const NEAR = 2.05 * D;
const CLOSE = 1.62 * D;
/** A piece of fewer grains is a crumb, and crumbs go back to the lump. */
export const MIN_PIECE = 10;
export const MOST_PIECES = 2;
/** The room the lump floats in: half its width, height and depth. */
export const ROOM = [1.7, 1.15, 0.95];
/** The farthest a tool may travel in one tick. */
export const REACH = 0.45;
/** How many grains a lump has. */
export const GRAINS = 141;
/** World units are sent as whole numbers of this many to one. */
export const FINE = 8192;

/** The most tools one message may carry: two hands, each a palm and five fingertips, for two pictures. */
const MOST_TOOLS = 32;

export const GRAB = 1;
export const MOVE = 2;
export const END = 3;
export const PUSH = 4;
export const CUT = 5;
export const TURN = 6;

const clamp = (v, low, high) => (v < low ? low : v > high ? high : v);
const fine = (v) => (Number.isFinite(v) ? v : 0);

/** A lump whose grains all lie in one place. `unpack` puts them where they belong. */
export function blankLump() {
  const lump = { n: GRAINS, x: [], y: [], z: [], heat: [], piece: [], touched: [], pin: [], soft: [], pieces: 1, sizes: [GRAINS], pa: [], pb: [], age: 99, holds: {}, held: 0, moved: 0, tick: 0, scratch: { deg: [], sx: [], sy: [], sz: [], bx: [], by: [], bz: [] } };
  for (let i = 0; i < GRAINS; i++) {
    for (const key of Object.keys(lump.scratch)) lump.scratch[key].push(0);
    lump.x.push(0);
    lump.y.push(0);
    lump.z.push(0);
    lump.heat.push(0);
    lump.piece.push(0);
    lump.touched.push(0);
    lump.pin.push(0);
    lump.soft.push(0);
  }
  return lump;
}

/** A new round lump, always the same one. */
export function newLump() {
  const lump = blankLump();
  for (let i = 0; i < lump.n; i++) {
    lump.x[i] = REST[i * 3] / FINE;
    lump.y[i] = REST[i * 3 + 1] / FINE;
    lump.z[i] = REST[i * 3 + 2] / FINE;
  }
  look(lump);
  return lump;
}

/** Finds which grains are near each other and which pieces they make. */
function look(lump) {
  const { n, x, y, z } = lump;
  const ca = [];
  const cb = [];
  const cd = [];
  const root = [];
  for (let i = 0; i < n; i++) root.push(i);
  const find = (i) => {
    while (root[i] !== i) {
      root[i] = root[root[i]];
      i = root[i];
    }
    return i;
  };
  const near2 = NEAR * NEAR;
  const link2 = LINK * LINK;
  for (let i = 0; i < n; i++) {
    const xi = x[i];
    const yi = y[i];
    const zi = z[i];
    for (let j = i + 1; j < n; j++) {
      const dx = x[j] - xi;
      if (dx > NEAR || dx < -NEAR) continue;
      const dy = y[j] - yi;
      const dz = z[j] - zi;
      const d2 = dx * dx + dy * dy + dz * dz;
      if (d2 > near2) continue;
      ca.push(i);
      cb.push(j);
      cd.push(d2);
      if (d2 <= link2) {
        const a = find(i);
        const b = find(j);
        if (a !== b) root[a] = b;
      }
    }
  }
  const count = {};
  for (let i = 0; i < n; i++) {
    const r = find(i);
    count[r] = (count[r] || 0) + 1;
  }
  // The largest group of grains is a piece, and so is the second largest when it has enough grains. All others are crumbs, also a large
  // third one
  const roots = Object.keys(count).map(Number).sort((a, b) => count[b] - count[a] || a - b);
  const name = {};
  const sizes = [];
  for (let k = 0; k < roots.length; k++) {
    const isPiece = k === 0 || (k < MOST_PIECES && count[roots[k]] >= MIN_PIECE);
    name[roots[k]] = isPiece ? k : MOST_PIECES;
    if (isPiece) sizes.push(count[roots[k]]);
  }
  for (let i = 0; i < n; i++) lump.piece[i] = name[find(i)];
  // Grains of one piece only matter to each other while they are close. Those of two pieces pull from farther away.
  const pa = [];
  const pb = [];
  const close2 = CLOSE * CLOSE;
  for (let k = 0; k < ca.length; k++) {
    if (cd[k] > close2 && lump.piece[ca[k]] === lump.piece[cb[k]]) continue;
    pa.push(ca[k]);
    pb.push(cb[k]);
  }
  lump.pa = pa;
  lump.pb = pb;
  lump.pieces = sizes.length;
  lump.sizes = sizes;
  lump.age = 0;
}

/** Lets the glass find its rest: grains part where they overlap, close gaps, sharp tips sink, and crumbs fly home. */
export function settle(lump, iterations) {
  const { n, x, y, z, pin, soft, piece } = lump;
  let moved = 0;
  for (let it = 0; it < iterations; it++) {
    if (lump.age >= 4) look(lump);
    lump.age++;
    const { pa, pb } = lump;
    const { deg, sx, sy, sz, bx, by, bz } = lump.scratch;
    for (let i = 0; i < n; i++) {
      deg[i] = 0;
      sx[i] = 0;
      sy[i] = 0;
      sz[i] = 0;
      bx[i] = x[i];
      by[i] = y[i];
      bz[i] = z[i];
    }
    const pairs = pa.length;
    const join2 = JOIN * JOIN;
    for (let k = 0; k < pairs; k++) {
      const i = pa[k];
      const j = pb[k];
      const dx = x[j] - x[i];
      const dy = y[j] - y[i];
      const dz = z[j] - z[i];
      const d2 = dx * dx + dy * dy + dz * dz;
      if (d2 > join2) continue;
      const d = Math.sqrt(d2);
      if (d <= LINK) {
        deg[i]++;
        deg[j]++;
        sx[i] += x[j];
        sy[i] += y[j];
        sz[i] += z[j];
        sx[j] += x[i];
        sy[j] += y[i];
        sz[j] += z[i];
      }
      let pull = 0;
      if (d < D) pull = (d - D) * 0.9;
      else if (piece[i] !== piece[j]) pull = (d - D) * 0.14;
      else if (d < 1.35 * D) pull = (d - D) * 0.22;
      if (pull === 0) continue;
      const wi = pin[i] > 0 ? 0 : 1;
      const wj = pin[j] > 0 ? 0 : 1;
      if (wi + wj === 0) continue;
      // Two grains in the very same place part along a line of their own
      const ux = d > 1e-9 ? dx / d : ((i * 7 + j) % 3) - 1;
      const uy = d > 1e-9 ? dy / d : 0.5;
      const uz = d > 1e-9 ? dz / d : ((i + j * 5) % 3) - 1;
      const each = pull / (wi + wj);
      x[i] += ux * each * wi;
      y[i] += uy * each * wi;
      z[i] += uz * each * wi;
      x[j] -= ux * each * wj;
      y[j] -= uy * each * wj;
      z[j] -= uz * each * wj;
    }
    for (let i = 0; i < n; i++) {
      if (pin[i] > 0 || soft[i] > 0 || deg[i] === 0) continue;
      const ox = sx[i] / deg[i] - x[i];
      const oy = sy[i] / deg[i] - y[i];
      const oz = sz[i] / deg[i] - z[i];
      const far = Math.sqrt(ox * ox + oy * oy + oz * oz);
      // A sharp tip sinks until it lies among the grains around it
      if (far <= 0.8 * D) continue;
      const k = (1 - (0.8 * D) / far) * 0.5;
      x[i] += ox * k;
      y[i] += oy * k;
      z[i] += oz * k;
    }
    crumbsHome(lump);
    for (let i = 0; i < n; i++) lump.heat[i] *= 0.992;
    stay(lump);
    for (let i = 0; i < n; i++) {
      x[i] = clamp(x[i], -ROOM[0], ROOM[0]);
      y[i] = clamp(y[i], -ROOM[1], ROOM[1]);
      z[i] = clamp(z[i], -ROOM[2], ROOM[2]);
      const m = Math.abs(x[i] - bx[i]) + Math.abs(y[i] - by[i]) + Math.abs(z[i] - bz[i]);
      if (m > moved) moved = m;
    }
  }
  lump.moved = moved;
  lump.tick++;
}

function middles(lump) {
  const at = [];
  for (let k = 0; k <= MOST_PIECES; k++) at.push([0, 0, 0, 0]);
  for (let i = 0; i < lump.n; i++) {
    const m = at[lump.piece[i]];
    m[0] += lump.x[i];
    m[1] += lump.y[i];
    m[2] += lump.z[i];
    m[3]++;
  }
  for (const m of at) {
    if (m[3] > 0) {
      m[0] /= m[3];
      m[1] /= m[3];
      m[2] /= m[3];
    }
  }
  return at;
}

/** Left alone, the glass floats slowly back to the middle of the room. */
function stay(lump) {
  if (lump.held > 0) return;
  const { n, x, y, z } = lump;
  const now = middles(lump);
  const all = [0, 0, 0];
  for (let k = 0; k < MOST_PIECES; k++) for (let a = 0; a < 3; a++) all[a] += (now[k][a] * now[k][3]) / n;
  for (let i = 0; i < n; i++) {
    x[i] -= all[0] * 0.012;
    y[i] -= all[1] * 0.012;
    z[i] -= all[2] * 0.012;
  }
}

function crumbsHome(lump) {
  const { n, x, y, z, piece, pin, soft } = lump;
  let isHeld = false;
  let has = false;
  for (let i = 0; i < n; i++) {
    if (piece[i] !== MOST_PIECES) continue;
    has = true;
    if (pin[i] > 0 || soft[i] > 0) isHeld = true;
  }
  // A crumb in somebody's fingers stays there until they let go
  if (!has || isHeld) return;
  for (let i = 0; i < n; i++) {
    if (piece[i] !== MOST_PIECES) continue;
    let best = -1;
    let bestD = 1e9;
    for (let j = 0; j < n; j++) {
      if (piece[j] === MOST_PIECES) continue;
      const dx = x[j] - x[i];
      const dy = y[j] - y[i];
      const dz = z[j] - z[i];
      const d2 = dx * dx + dy * dy + dz * dz;
      if (d2 < bestD) {
        bestD = d2;
        best = j;
      }
    }
    if (best < 0) continue;
    const d = Math.sqrt(bestD);
    const go = d > D ? Math.min(0.3, (d - D) / d) : 0;
    x[i] += (x[best] - x[i]) * go;
    y[i] += (y[best] - y[i]) * go;
    z[i] += (z[best] - z[i]) * go;
  }
}

/** The grains a grab at this place takes, nearest first. */
export function grabSet(lump, gx, gy, gz, r, isThrough) {
  const found = [];
  for (let i = 0; i < lump.n; i++) {
    const dx = lump.x[i] - gx;
    const dy = lump.y[i] - gy;
    // A whole hand takes the glass through and through, and two fingertips take what is between them
    const dz = isThrough ? 0 : lump.z[i] - gz;
    const d = Math.sqrt(dx * dx + dy * dy + dz * dz);
    if (d <= r) found.push([d, i]);
  }
  found.sort((a, b) => a[0] - b[0] || a[1] - b[1]);
  return found.slice(0, 40).map((f) => f[1]);
}

/** The grain nearest the viewer under a place on the picture, or null where there is no glass. */
export function frontAt(lump, px, py, r) {
  let best = -1;
  for (let i = 0; i < lump.n; i++) {
    const dx = lump.x[i] - px;
    const dy = lump.y[i] - py;
    if (dx * dx + dy * dy > r * r) continue;
    if (best < 0 || lump.z[i] > lump.z[best]) best = i;
  }
  return best < 0 ? null : { i: best, z: lump.z[best] };
}

function touch(lump, i) {
  lump.heat[i] = 1;
  lump.touched[i] = lump.tick + 1;
}

function grab(lump, t) {
  const r = clamp(fine(t.r), 0.05, 0.36);
  const gx = clamp(fine(t.x), -ROOM[0], ROOM[0]);
  const gy = clamp(fine(t.y), -ROOM[1], ROOM[1]);
  const gz = clamp(fine(t.z), -ROOM[2], ROOM[2]);
  release(lump, t.id);
  const members = [];
  const seen = {};
  for (const raw of (t.set || []).slice(0, 40)) {
    const i = raw | 0;
    if (i < 0 || i >= lump.n || seen[i]) continue;
    seen[i] = true;
    const ox = lump.x[i] - gx;
    const oy = lump.y[i] - gy;
    const oz = lump.z[i] - gz;
    const d = Math.sqrt(ox * ox + oy * oy);
    // Nobody holds glass that is out of their reach, whatever they claim
    if (d > r + 0.25) continue;
    const w = d <= 0.75 * r ? 1 : clamp(1 - (d - 0.75 * r) / (0.25 * r), 0.2, 1);
    members.push({ i, ox, oy, oz, w });
    if (w >= 1) lump.pin[i]++;
    else lump.soft[i]++;
    touch(lump, i);
  }
  if (members.length === 0) return;
  lump.holds[t.id] = { x: gx, y: gy, z: gz, r, turn: 0, members };
  lump.held++;
}

function release(lump, id) {
  const hold = lump.holds[id];
  if (!hold) return;
  for (const m of hold.members) {
    if (m.w >= 1) lump.pin[m.i]--;
    else lump.soft[m.i]--;
  }
  delete lump.holds[id];
  lump.held--;
}

function carry(lump, t) {
  const hold = lump.holds[t.id];
  if (!hold) return;
  const from = [hold.x, hold.y, hold.z];
  hold.x = clamp(hold.x + clamp(fine(t.x) - hold.x, -REACH, REACH), -ROOM[0], ROOM[0]);
  hold.y = clamp(hold.y + clamp(fine(t.y) - hold.y, -REACH, REACH), -ROOM[1], ROOM[1]);
  hold.z = clamp(hold.z + clamp(fine(t.z) - hold.z, -REACH, REACH), -ROOM[2], ROOM[2]);
  const rolled = clamp(fine(t.roll), -0.6, 0.6);
  hold.turn += rolled;
  drag(lump, hold, from, rolled);
  const c = Math.cos(hold.turn);
  const s = Math.sin(hold.turn);
  for (const m of hold.members) {
    const tx = hold.x + m.ox * c - m.oy * s;
    const ty = hold.y + m.ox * s + m.oy * c;
    const tz = hold.z + m.oz;
    // The grains in the fingers are where the fingers are, in the same tick
    const k = m.w >= 1 ? 1 : m.w * 0.5;
    lump.x[m.i] += (tx - lump.x[m.i]) * k;
    lump.y[m.i] += (ty - lump.y[m.i]) * k;
    lump.z[m.i] += (tz - lump.z[m.i]) * k;
    touch(lump, m.i);
  }
}

/**
 * The glass around a hold goes along with it, less and less the farther away it is. That is what draws a neck out of the lump
 * instead of tearing a bit off it, and what lets two hands stretch and twist the whole of it.
 */
function drag(lump, hold, from, rolled) {
  const mx = hold.x - from[0];
  const my = hold.y - from[1];
  const mz = hold.z - from[2];
  if (mx === 0 && my === 0 && mz === 0 && rolled === 0) return;
  const inner = hold.r;
  // Two fingertips draw out what is near them, and a whole hand takes half the lump along
  const outer = hold.r * (hold.r >= 0.28 ? 2.7 : 2.4);
  for (let i = 0; i < lump.n; i++) {
    if (lump.pin[i] > 0 || lump.soft[i] > 0) continue;
    const dx = lump.x[i] - from[0];
    const dy = lump.y[i] - from[1];
    const dz = lump.z[i] - from[2];
    const d = Math.sqrt(dx * dx + dy * dy + dz * dz);
    if (d >= outer) continue;
    const t = d <= inner ? 1 : 1 - (d - inner) / (outer - inner);
    const w = t * t * (3 - 2 * t);
    // Turned about the hold by a part of its turn, then moved by a part of its move
    const a = rolled * w;
    const ca = rolled === 0 ? 1 : Math.cos(a);
    const sa = rolled === 0 ? 0 : Math.sin(a);
    lump.x[i] = from[0] + dx * ca - dy * sa + mx * w;
    lump.y[i] = from[1] + dx * sa + dy * ca + my * w;
    lump.z[i] += mz * w;
    if (w > 0.5) touch(lump, i);
  }
}

function push(lump, t) {
  const r = clamp(fine(t.r), 0.03, 0.5) + 0.3 * D;
  const tx = clamp(fine(t.x), -ROOM[0] - 1, ROOM[0] + 1);
  const ty = clamp(fine(t.y), -ROOM[1] - 1, ROOM[1] + 1);
  const tz = clamp(fine(t.z), -ROOM[2] - 1, ROOM[2] + 1);
  let mx = clamp(fine(t.px) - tx, -REACH, REACH);
  let my = clamp(fine(t.py) - ty, -REACH, REACH);
  let mz = clamp(fine(t.pz) - tz, -REACH, REACH);
  const far = Math.sqrt(mx * mx + my * my + mz * mz);
  // A fast hand is taken in small moves, so that it can't jump through the glass
  const moves = Math.max(1, Math.ceil(far / (r * 0.5)));
  for (let m = 1; m <= moves; m++) {
    const back = 1 - m / moves;
    const cx = tx + mx * back;
    const cy = ty + my * back;
    const cz = tz + mz * back;
    for (let i = 0; i < lump.n; i++) {
      if (lump.pin[i] > 0) continue;
      const dx = lump.x[i] - cx;
      const dy = lump.y[i] - cy;
      const dz = lump.z[i] - cz;
      const d2 = dx * dx + dy * dy + dz * dz;
      if (d2 >= r * r) continue;
      const d = Math.sqrt(d2);
      // A grain right at the middle goes the way the hand is going
      const ux = d > 1e-6 ? dx / d : far > 1e-6 ? -mx / far : 0;
      const uy = d > 1e-6 ? dy / d : far > 1e-6 ? -my / far : 1;
      const uz = d > 1e-6 ? dz / d : far > 1e-6 ? -mz / far : 0;
      lump.x[i] = cx + ux * r;
      lump.y[i] = cy + uy * r;
      lump.z[i] = cz + uz * r;
      touch(lump, i);
    }
  }
}

/** Parts the piece under the blade in two, along the blade. It refuses when a part would be a crumb, or when there are two pieces already. */
function cut(lump, t) {
  if (lump.age > 0) look(lump);
  if (lump.pieces >= MOST_PIECES) return false;
  let nx = fine(t.nx);
  let ny = fine(t.ny);
  let nz = fine(t.nz);
  const long = Math.sqrt(nx * nx + ny * ny + nz * nz);
  if (long < 1e-6) return false;
  nx /= long;
  ny /= long;
  nz /= long;
  const side = [];
  let above = 0;
  let below = 0;
  for (let i = 0; i < lump.n; i++) {
    const s = (lump.x[i] - fine(t.x)) * nx + (lump.y[i] - fine(t.y)) * ny + (lump.z[i] - fine(t.z)) * nz;
    side.push(lump.piece[i] === 0 ? (s >= 0 ? 1 : -1) : 0);
    if (side[i] > 0) above++;
    if (side[i] < 0) below++;
  }
  if (above < MIN_PIECE || below < MIN_PIECE) return false;
  for (const id of Object.keys(lump.holds)) release(lump, id);
  for (let i = 0; i < lump.n; i++) {
    lump.x[i] += nx * side[i] * 1.15 * D;
    lump.y[i] += ny * side[i] * 1.15 * D;
    lump.z[i] += nz * side[i] * 1.15 * D;
    if (side[i] !== 0) touch(lump, i);
  }
  lump.age = 99;
  return true;
}

function turn(lump, t) {
  const a = clamp(fine(t.a), -0.5, 0.5);
  const c = Math.cos(a);
  const s = Math.sin(a);
  for (const id of Object.keys(lump.holds)) release(lump, id);
  for (let i = 0; i < lump.n; i++) {
    const px = lump.x[i];
    const pz = lump.z[i];
    lump.x[i] = px * c + pz * s;
    lump.z[i] = -px * s + pz * c;
  }
  lump.age = 99;
  lump.moved = Math.max(lump.moved, Math.abs(a));
}

/** Does what the hands did during one tick. Each tool is a small record: { k, id, ... }. */
export function apply(lump, tools) {
  for (const t of tools.slice(0, MOST_TOOLS)) {
    if (t.k === GRAB) grab(lump, t);
    else if (t.k === MOVE) carry(lump, t);
    else if (t.k === END) release(lump, t.id);
    else if (t.k === PUSH) push(lump, t);
    else if (t.k === CUT) cut(lump, t);
    else if (t.k === TURN) turn(lump, t);
  }
  if (tools.length > 0) lump.moved = Math.max(lump.moved, 1e-3);
}

/** Lets go of everything a person held, for when they leave. Their holds are numbered from `first`. */
export function letGo(lump, first, count) {
  for (let id = first; id < first + count; id++) release(lump, id);
}

const whole = (v) => Math.round(clamp(v, -3.9, 3.9) * FINE);

/** Tools as whole numbers, for the network. */
export function packTools(tools) {
  const out = [];
  for (const t of tools) {
    if (t.k === GRAB) out.push(GRAB, t.id, whole(t.x), whole(t.y), whole(t.z), Math.round(t.r * 100), t.set.length, ...t.set);
    else if (t.k === MOVE) out.push(MOVE, t.id, whole(t.x), whole(t.y), whole(t.z), Math.round(clamp(t.roll, -3, 3) * 10000));
    else if (t.k === END) out.push(END, t.id);
    else if (t.k === PUSH) out.push(PUSH, t.id, whole(t.x), whole(t.y), whole(t.z), whole(t.px), whole(t.py), whole(t.pz), Math.round(t.r * 100));
    else if (t.k === CUT) out.push(CUT, t.id, whole(t.x), whole(t.y), whole(t.z), Math.round(t.nx * 100), Math.round(t.ny * 100), Math.round(t.nz * 100));
    else if (t.k === TURN) out.push(TURN, t.id, Math.round(clamp(t.a, -3, 3) * 10000));
  }
  return out;
}

/** Reads what packTools wrote. Each person's holds get numbers of their own, from `first`. Whatever makes no sense ends the list. */
export function unpackTools(numbers, first) {
  const tools = [];
  let at = 0;
  const next = () => fine(numbers[at++]);
  while (at < numbers.length && tools.length < MOST_TOOLS) {
    const k = next();
    const id = first + (clamp(next(), 0, 3) | 0);
    if (k === GRAB) {
      const t = { k, id, x: next() / FINE, y: next() / FINE, z: next() / FINE, r: next() / 100, set: [] };
      const count = clamp(next(), 0, 40);
      for (let c = 0; c < count; c++) t.set.push(next());
      tools.push(t);
    } else if (k === MOVE) tools.push({ k, id, x: next() / FINE, y: next() / FINE, z: next() / FINE, roll: next() / 10000 });
    else if (k === END) tools.push({ k, id });
    else if (k === PUSH) tools.push({ k, id, x: next() / FINE, y: next() / FINE, z: next() / FINE, px: next() / FINE, py: next() / FINE, pz: next() / FINE, r: next() / 100 });
    else if (k === CUT) tools.push({ k, id, x: next() / FINE, y: next() / FINE, z: next() / FINE, nx: next() / 100, ny: next() / 100, nz: next() / 100 });
    else if (k === TURN) tools.push({ k, id, a: next() / 10000 });
    else break;
  }
  return tools;
}

/** The lump as whole numbers: for each grain x, y, z, heat (0 to 255) and piece. */
export function pack(lump) {
  if (lump.age > 0) look(lump);
  const out = [];
  for (let i = 0; i < lump.n; i++) out.push(whole(lump.x[i]), whole(lump.y[i]), whole(lump.z[i]), Math.round(clamp(lump.heat[i], 0, 1) * 255), lump.piece[i]);
  return out;
}

/** Makes a lump what pack wrote. Nobody holds it afterwards. */
export function unpack(lump, numbers) {
  for (const id of Object.keys(lump.holds)) release(lump, id);
  for (let i = 0; i < lump.n; i++) {
    lump.x[i] = clamp(fine(numbers[i * 5]) / FINE, -ROOM[0], ROOM[0]);
    lump.y[i] = clamp(fine(numbers[i * 5 + 1]) / FINE, -ROOM[1], ROOM[1]);
    lump.z[i] = clamp(fine(numbers[i * 5 + 2]) / FINE, -ROOM[2], ROOM[2]);
    lump.heat[i] = clamp(fine(numbers[i * 5 + 3]) / 255, 0, 1);
  }
  lump.age = 99;
  look(lump);
}

/** How far a grain's glass reaches, and how much of it makes a surface. */
export const FIELD_REACH = 1.6 * D;
export const FIELD_LEVEL = 0.5;

// ---- From a hand to tools ----

/** How far a hand moves in depth for each unit of `hand.depth`, the logarithm of its size. A hand that looks a tenth larger comes about 0.2 nearer. */
const DEPTH = 2.2;
const CHOP_SPEED = 1.6;
const PINCH_REACH = 0.24;
const GRIP_REACH = 0.3;
const PALM_BALL = 0.34;

/** What a hand remembers from tick to tick. `first` is the number of its hold and its other tools. */
export function newHandMemory(first) {
  return { id: first, holding: false, turning: false, z: 0, depth0: 0, turnX: 0, lift: 0, mode: '', zFront: 0, way: null, prev: null, cutAt: -99, at: [0, 0, 0] };
}

/**
 * Turns what a hand does into tools for this tick, and says where the hand is in the room.
 * `hand` comes from gestures.js, or from a mouse or a finger that plays a hand.
 */
export function handTools(lump, hand, mem) {
  const tools = [];
  if (!hand || !hand.seen) {
    if (mem.holding) tools.push({ k: END, id: mem.id });
    mem.holding = mem.turning = false;
    mem.mode = '';
    mem.way = null;
    mem.prev = null;
    return tools;
  }
  if (hand.pinch || hand.grip) {
    mem.prev = null;
    mem.mode = '';
    if (!mem.holding && !mem.turning) {
      const r = hand.grip ? GRIP_REACH : PINCH_REACH;
      const front = frontAt(lump, hand.x, hand.y, r * 0.75);
      if (front) {
        const z = hand.grip ? 0 : front.z - 0.6 * D;
        const set = grabSet(lump, hand.x, hand.y, z, r, hand.grip);
        tools.push({ k: GRAB, id: mem.id, x: hand.x, y: hand.y, z, r, set });
        mem.holding = true;
        mem.z = z;
        // The glove is drawn on the glass it holds, not inside it
        mem.lift = front.z - z + 0.3;
        mem.depth0 = hand.depth;
      } else {
        // A hand that closes on air takes hold of the air, and turns the lump with it
        mem.turning = true;
        mem.turnX = hand.x;
      }
      mem.at = [hand.x, hand.y, front ? front.z + 0.3 : 0.3];
    } else if (mem.holding) {
      const z = clamp(mem.z - (hand.depth - mem.depth0) * DEPTH, -ROOM[2], ROOM[2]);
      tools.push({ k: MOVE, id: mem.id, x: hand.x, y: hand.y, z, roll: hand.rolled });
      mem.at = [hand.x, hand.y, z + mem.lift];
    } else {
      tools.push({ k: TURN, id: mem.id, a: (hand.x - mem.turnX) * 2.2 });
      mem.turnX = hand.x;
      mem.at = [hand.x, hand.y, 0.3];
    }
    return tools;
  }
  if (mem.holding) tools.push({ k: END, id: mem.id });
  mem.holding = mem.turning = false;
  if (hand.chop) {
    mem.prev = null;
    mem.mode = '';
    mem.at = [hand.x, hand.y, 0.2];
    const speed = Math.sqrt(hand.vx * hand.vx + hand.vy * hand.vy);
    if (speed > CHOP_SPEED && lump.tick - mem.cutAt > 20 && frontAt(lump, hand.x, hand.y, 0.12)) {
      // The blade stands on the picture, along the way the hand goes
      tools.push({ k: CUT, id: mem.id, x: hand.x, y: hand.y, z: 0, nx: -hand.vy / speed, ny: hand.vx / speed, nz: 0 });
      mem.cutAt = lump.tick;
    }
    return tools;
  }
  if (!hand.open) {
    mem.prev = null;
    mem.mode = '';
    mem.at = [hand.x, hand.y, 0.35];
    return tools;
  }
  // An open hand pushes. One that shows up over the glass hovers in front of it and presses in as it comes nearer.
  // One that comes from beside the glass is level with it and shoves it sideways.
  const palmR = clamp(hand.size * 0.42, 0.07, 0.2);
  const over = frontAt(lump, hand.x, hand.y, palmR);
  if (mem.mode === '') {
    mem.mode = over ? 'front' : 'side';
    mem.depth0 = hand.depth;
    mem.zFront = over ? over.z : 0;
    mem.prev = null;
  } else if (mem.mode === 'front' && !over) {
    mem.mode = 'side';
    mem.depth0 = hand.depth;
    mem.prev = null;
  }
  const pressed = (hand.depth - mem.depth0) * DEPTH;
  const z = mem.mode === 'front' ? mem.zFront + palmR + 0.5 * D + 0.06 - Math.max(0, pressed) : clamp(-pressed * 0.5, -0.4, 0.4);
  // A palm is flat. It is played by a ball much larger than itself that lies behind it, on the side of the arm,
  // so that the glass is pressed in ahead of it and can't close around it.
  const touches = nearGlass(lump, hand.x, hand.y, z, palmR + 0.5 * D + 0.05);
  if (mem.mode === 'front') mem.way = [0, 0, -1];
  else if (!touches || !mem.way) {
    const to = nearestMiddle(lump, hand.x, hand.y);
    const long = Math.hypot(to[0] - hand.x, to[1] - hand.y);
    mem.way = long > 1e-6 ? [(to[0] - hand.x) / long, (to[1] - hand.y) / long, 0] : [1, 0, 0];
  }
  const back = PALM_BALL - palmR;
  const balls = [[hand.x - mem.way[0] * back, hand.y - mem.way[1] * back, z - mem.way[2] * back, PALM_BALL]];
  for (const tip of hand.tips || []) balls.push([tip[0], tip[1], z, clamp(hand.size * 0.16, 0.03, 0.08)]);
  if (mem.prev && mem.prev.length === balls.length) {
    for (let b = 0; b < balls.length; b++) {
      const [bx, by, bz, r] = balls[b];
      const [px, py, pz] = mem.prev[b];
      // Only a ball that is near the glass is worth telling the server about
      if (nearGlass(lump, bx, by, bz, r + REACH)) tools.push({ k: PUSH, id: mem.id, x: bx, y: by, z: bz, px, py, pz, r });
    }
  }
  mem.prev = balls;
  mem.at = [hand.x, hand.y, z];
  return tools;
}

/** The middle of the piece that is nearest to a place on the picture. */
function nearestMiddle(lump, px, py) {
  const at = middles(lump);
  let best = at[0];
  for (let k = 1; k < MOST_PIECES; k++) if (at[k][3] > 0 && Math.hypot(at[k][0] - px, at[k][1] - py) < Math.hypot(best[0] - px, best[1] - py)) best = at[k];
  return best;
}

function nearGlass(lump, bx, by, bz, r) {
  for (let i = 0; i < lump.n; i++) {
    const dx = lump.x[i] - bx;
    const dy = lump.y[i] - by;
    const dz = lump.z[i] - bz;
    if (dx * dx + dy * dy + dz * dz < r * r) return true;
  }
  return false;
}

// Where the grains of a new lump lie: a ball at rest, x, y and z for each grain in FINE parts of a unit. It was found once by letting
// 141 grains on four shells settle until nothing moved. It is written down, so that a new lump costs nothing to make and is the same
// in every browser and on the server. A test checks that it is at rest.
const REST = [
  16, 94, -11, 535, 1321, 198, -985, 885, 91, 979, 437, -704, -252, 686, 1124, -309, 733, -1062, 1254, 208, 568, -1170, -381, 529,
  373, -516, -1159, 231, -535, 1118, -868, -402, -930, 965, -919, -30, -274, -1222, 64, -359, 2122, 737, -536, 2060, -734, 1106, 2346, 744,
  -1590, 2053, 249, 733, 1665, -1122, 424, 1747, 1706, -1780, 1604, -977, 1904, 1563, -174, -1318, 1479, 1434, -114, 1454, -2116, 1691, 1239, 1460,
  -2302, 774, -38, 1848, 1047, -1498, -184, 924, 2494, -1516, 730, -1955, 2553, 622, 495, -2063, 432, 1247, 737, 502, -2186, 889, 283, 1988,
  -2212, -11, -1064, 2220, 52, -666, -1036, -17, 1963, -525, -60, -2224, 2135, -23, 1545, -2543, -532, 357, 1659, -373, -1810, 10, -665, 2478,
  -1697, -752, -2051, 2385, -866, 302, -1967, -886, 1512, 452, -972, -2395, 1425, -1128, 1505, -1815, -1188, -612, 1799, -1423, -990, -689, -1367, 1667,
  -734, -1457, -1790, 1528, -1988, 351, -1461, -1792, 599, 531, -1822, -1291, 389, -1887, 1038, -821, -2152, -686, 409, -2534, -137, -742, 3297, 196,
  524, 2874, -423, 116, 3070, 1583, -873, 3322, -1143, 1894, 3117, -19, -1325, 2885, 1374, 228, 2756, -1804, 1447, 2607, 2025, -2138, 3090, -361,
  1729, 2560, -1304, -714, 2217, 2412, -1227, 2270, -2055, 2529, 2172, 941, -2583, 2361, 1089, 1209, 1928, -2397, 468, 2463, 3008, -2657, 2509, -1501,
  2917, 2425, -614, -2096, 2317, 2389, -148, 2424, -3087, 2486, 1834, 2453, -2996, 1944, -191, 2738, 1850, -2085, -429, 1446, 3701, -2343, 1617, -2540,
  3577, 1531, 306, -2850, 1177, 1993, 518, 1247, -3368, 1216, 1373, 2754, -2988, 1104, -1360, 3085, 1087, -889, -1528, 1102, 2722, -933, 1165, -3131,
  3170, 930, 1651, -3422, 660, 693, 1882, 814, -2851, 641, 275, 3397, -2706, 193, -2429, 3563, 14, -153, -2296, -23, 2602, 93, -65, -3445,
  2211, 394, 2803, -3490, -55, -551, 2883, 264, -1997, -802, 28, 3346, -1548, -80, -3239, 3404, -491, 1179, -3220, -348, 1637, 1498, -524, -3192,
  1390, -714, 2813, -3041, -929, -1646, 3062, -947, -1087, -1459, -1057, 2784, -653, -1148, -3165, 2581, -1143, 2166, -3879, -815, 535, 2626, -1078, -2406,
  247, -1133, 3693, -2588, -1204, -2933, 3724, -1332, 141, -2832, -1395, 2450, 634, -1530, -3618, 1877, -2018, 2943, -3135, -1564, -424, 2641, -2276, -1701,
  -636, -2131, 2902, -1500, -2139, -2800, 2781, -1947, 1030, -2800, -1833, 947, 1452, -1878, -2312, 607, -1892, 2379, -2202, -1986, -1602, 2734, -2213, -321,
  -1784, -2180, 1951, -15, -2328, -2536, 1685, -2464, 1639, -2108, -2594, -371, 1496, -2768, -968, -550, -2725, 1586, -1225, -2963, -1685, 1909, -3226, 337,
  -1789, -3089, 874, 99, -3135, -1334, 707, -3252, 1020, -793, -3442, -270, 708, -3851, -290,
];
