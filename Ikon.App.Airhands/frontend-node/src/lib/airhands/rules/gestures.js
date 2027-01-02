// Reads what a hand is doing from the 21 points a hand finder gives for it. It knows nothing about cameras,
// so the tests play made-up hands to it. It reads no clock: the time of each picture is handed in.

/** Everything to tune. Distances are in hand sizes: the mean of wrist to index knuckle, wrist to little knuckle and across the knuckles. */
export const FEEL = {
  /** Thumb and forefinger closer than this have pinched, and farther than `pinchOff` have let go. */
  pinchOn: 0.3,
  pinchOff: 0.46,
  /** Fingertips this near the wrist, measured in knuckle distances, make a fist. */
  gripOn: 1.2,
  gripOff: 1.45,
  /** Thumb and forefinger at least this far apart belong to an open hand. */
  openFrom: 0.8,
  /** A palm seen this narrow is seen from its edge. */
  edgeOn: 0.45,
  edgeOff: 0.6,
  /** Seconds a hand may be missing before it is gone. */
  lost: 0.25,
  /** Shaking below this many hand sizes is smoothed away, and faster moves are followed at once. */
  still: 0.05,
};

const WRIST = 0;
const THUMB_TIP = 4;
const KNUCKLES = [5, 9, 13, 17];
const TIPS = [4, 8, 12, 16, 20];

const far = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);

/**
 * One hand. `read` takes its points in the picture (x and y from 0 to 1, x growing to the right of the picture, z as the finder gives it),
 * the time in seconds, and how wide and high the picture is in the room. It returns the hand as the rules of the lump want it.
 * The picture is a mirror: a hand on the right of the picture is on the left of the room.
 */
export function createHand() {
  const hand = { seen: false, x: 0, y: 0, vx: 0, vy: 0, size: 0, depth: 0, pinch: false, grip: false, chop: false, open: false, roll: 0, rolled: 0, tips: [], points: [] };
  let seenAt = -9;
  let at = -9;
  let rest = 0;
  let has = false;

  function read(points, time, wide, high) {
    if (!points || points.length < 21) {
      if (time - seenAt > FEEL.lost) {
        hand.seen = hand.pinch = hand.grip = hand.chop = hand.open = false;
        hand.vx = hand.vy = hand.rolled = 0;
        has = false;
      }
      return hand;
    }
    const p = points.map((q) => [(0.5 - q.x) * wide, (0.5 - q.y) * high, -(q.z || 0) * wide]);
    const size = (far(p[WRIST], p[5]) + far(p[WRIST], p[17]) + far(p[5], p[17]) * 1.4) / 3;
    if (!(size > 1e-4)) return hand;
    const dt = Math.min(0.2, Math.max(0.001, time - at));

    const pinched = far(p[THUMB_TIP], p[8]) / size;
    const knuckle = KNUCKLES.reduce((sum, k) => sum + far(p[k], p[WRIST]), 0) / 4;
    const curl = [8, 12, 16, 20].reduce((sum, t) => sum + far(p[t], p[WRIST]), 0) / 4 / knuckle;
    const narrow = far(p[5], p[17]) / far(p[WRIST], p[9]);
    hand.grip = hand.grip ? curl < FEEL.gripOff : curl < FEEL.gripOn;
    hand.pinch = !hand.grip && (hand.pinch ? pinched < FEEL.pinchOff : pinched < FEEL.pinchOn);
    hand.chop = !hand.grip && !hand.pinch && (hand.chop ? narrow < FEEL.edgeOff : narrow < FEEL.edgeOn);
    // Only a flat, spread hand pushes. One that is closing to pinch must reach the glass without denting it on the way
    hand.open = !hand.chop && pinched > FEEL.openFrom && curl > FEEL.gripOff;

    // A pinch is where the two fingertips meet. Any other hand is where its palm is.
    const palm = [0, 5, 9, 13, 17].reduce((sum, k) => [sum[0] + p[k][0] / 5, sum[1] + p[k][1] / 5], [0, 0]);
    const where = hand.pinch ? [(p[THUMB_TIP][0] + p[8][0]) / 2, (p[THUMB_TIP][1] + p[8][1]) / 2] : palm;
    const roll = Math.atan2(p[9][0] - p[WRIST][0], p[9][1] - p[WRIST][1]);

    if (!has) {
      has = true;
      hand.x = where[0];
      hand.y = where[1];
      hand.vx = hand.vy = hand.rolled = 0;
      hand.size = size;
      rest = size;
    } else {
      const gap = Math.hypot(where[0] - hand.x, where[1] - hand.y);
      const follow = Math.min(1, 0.35 + gap / (FEEL.still * size * 4));
      const nx = hand.x + (where[0] - hand.x) * follow;
      const ny = hand.y + (where[1] - hand.y) * follow;
      hand.vx = (nx - hand.x) / dt;
      hand.vy = (ny - hand.y) / dt;
      hand.x = nx;
      hand.y = ny;
      hand.size += (size - hand.size) * 0.5;
      let turned = roll - hand.roll;
      if (turned > Math.PI) turned -= 2 * Math.PI;
      if (turned < -Math.PI) turned += 2 * Math.PI;
      // The angle is measured clockwise from "up", and the lump counts a turn the other way round
      hand.rolled = -turned;
      // What counts as "not reaching" follows the person slowly, as they shift on their chair
      if (!hand.pinch && !hand.grip) rest += (hand.size - rest) * Math.min(1, dt / 8);
    }
    hand.roll = roll;
    hand.depth = Math.log(hand.size / rest);
    hand.tips = TIPS.map((t) => [p[t][0], p[t][1]]);
    hand.points = p;
    hand.seen = true;
    seenAt = at = time;
    return hand;
  }

  return { read, hand };
}

/**
 * Says which of the hands found in a picture is which of the two hands that are followed, so that a hand keeps its number
 * while it moves. `before` holds where the two were (or null), and `found` the palms of the new ones. Returns for each of the two
 * the index of its new hand, or -1.
 */
export function pairUp(before, found) {
  const cost = (b, f) => (b ? Math.hypot(b[0] - f[0], b[1] - f[1]) : 0.5);
  if (found.length === 0) return [-1, -1];
  if (found.length === 1) {
    // A new hand takes the free place, and a known one stays where it was
    if (before[0] && !before[1]) return cost(before[0], found[0]) < 0.6 ? [0, -1] : [-1, 0];
    if (before[1] && !before[0]) return cost(before[1], found[0]) < 0.6 ? [-1, 0] : [0, -1];
    return cost(before[0], found[0]) <= cost(before[1], found[0]) ? [0, -1] : [-1, 0];
  }
  const straight = cost(before[0], found[0]) + cost(before[1], found[1]);
  const crossed = cost(before[0], found[1]) + cost(before[1], found[0]);
  return straight <= crossed ? [0, 1] : [1, 0];
}
