// A made-up hand: 21 points in the places a hand finder would give them, from a few numbers. The first screen's two hands,
// the tests and the test hook of the page are all played by it. Nobody's real hand is in this file.

// A right hand seen from its palm, fingers up, in hand lengths from the wrist
const SHAPE = [
  [0, 0],
  [0.28, 0.18], [0.52, 0.38], [0.66, 0.6], [0.76, 0.8],
  [0.28, 0.92], [0.31, 1.3], [0.33, 1.55], [0.34, 1.77],
  [0.04, 1.0], [0.04, 1.42], [0.04, 1.7], [0.04, 1.94],
  [-0.17, 0.94], [-0.2, 1.32], [-0.21, 1.57], [-0.22, 1.78],
  [-0.36, 0.8], [-0.43, 1.08], [-0.46, 1.27], [-0.48, 1.44],
];
// What gestures.js measures as the size of this shape
const MEASURED = 0.917;
const MEET = [0.52, 1.08];

const mix = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];

/**
 * The points of a hand in the room. `x`, `y` is where its pinch is when it pinches, and its palm otherwise.
 * `size` is in room units, `roll` turns it counter-clockwise, and `pinch`, `curl` and `edge` go from 0 to 1.
 * `flip` makes it the other hand.
 */
export function pose({ x, y, size = 0.19, roll = 0, pinch = 0, curl = 0, edge = 0, flip = false }) {
  const p = SHAPE.map((q) => [q[0], q[1]]);
  for (let knuckle = 5; knuckle <= 17; knuckle += 4) {
    for (let j = 1; j <= 3; j++) {
      const open = p[knuckle + j];
      // A fist from the palm side: the first joint of each finger still stands, and the rest folds down onto the palm
      const first = [p[knuckle][0] + (p[knuckle + 1][0] - p[knuckle][0]) * 0.7, p[knuckle][1] + (p[knuckle + 1][1] - p[knuckle][1]) * 0.7];
      const shut = j === 1 ? first : [first[0] * 0.9, first[1] - 0.17 * (j - 1)];
      p[knuckle + j] = mix(open, shut, curl);
    }
  }
  for (let j = 2; j <= 4; j++) p[j] = mix(p[j], [0.12 + 0.02 * j, 0.62 + 0.04 * j], curl);
  p[4] = mix(p[4], MEET, pinch);
  p[8] = mix(p[8], MEET, pinch);
  p[3] = mix(p[3], [0.6, 0.8], pinch * 0.6);
  p[7] = mix(p[7], [0.42, 1.32], pinch);
  p[6] = mix(p[6], [0.34, 1.25], pinch * 0.6);
  const scale = size / MEASURED;
  const c = Math.cos(roll);
  const s = Math.sin(roll);
  const placed = p.map(([px, py]) => {
    const fx = px * (1 - 0.72 * edge) * (flip ? -1 : 1) * scale;
    const fy = py * scale;
    return [fx * c - fy * s, fx * s + fy * c];
  });
  const palm = [0, 5, 9, 13, 17].reduce((sum, k) => [sum[0] + placed[k][0] / 5, sum[1] + placed[k][1] / 5], [0, 0]);
  const tips = [(placed[4][0] + placed[8][0]) / 2, (placed[4][1] + placed[8][1]) / 2];
  // gestures.js calls it a pinch below a third of a hand size, which is at about 0.72 here
  const at = pinch > 0.72 ? tips : palm;
  return placed.map(([px, py]) => [px - at[0] + x, py - at[1] + y]);
}

/** The same hand as a hand finder would report it from a mirror picture that is `wide` by `high` in the room. */
export function seen(hand, wide, high) {
  return pose(hand).map(([px, py]) => ({ x: 0.5 - px / wide, y: 0.5 - py / high, z: 0 }));
}

const OUT = 1.9;
const HALF = 0.55;
const R = (t, x, y, more) => [t, { x, y, flip: false, ...more }];
const L = (t, x, y, more) => [t, { x, y, flip: true, ...more }];

/** Little films for two hands: for each hand its moments, as [seconds, hand]. A hand is out of the picture before its first moment and after its last. */
export const FILMS = {
  // The first screen: a pull, a dent, then both hands stretch, twist and squash
  demo: {
    length: 17,
    hands: [
      [
        R(0.8, OUT, 0.3, { pinch: HALF }), R(2.0, 0.44, 0.1, { pinch: HALF }), R(2.3, 0.44, 0.1, { pinch: 1 }), R(4.0, 0.74, 0.3, { pinch: 1 }), R(4.3, 0.74, 0.3, { pinch: HALF }), R(5.0, 1.25, 0.1, { pinch: HALF }),
        R(7.0, 0.56, -0.12, { pinch: HALF }), R(7.4, 0.5, -0.12, { curl: 1 }), R(9.0, 0.82, -0.05, { curl: 1 }), R(10.3, 0.82, -0.05, { curl: 1, roll: 0.8 }), R(11.8, 0.5, -0.05, { curl: 1, roll: 0.8 }),
        R(12.2, 0.42, -0.05, { pinch: HALF, roll: 0.5 }), R(13.4, OUT, -0.3, { pinch: HALF }),
      ],
      [
        L(4.2, -OUT, -0.15, {}), L(5.7, -0.36, -0.12, {}), L(6.3, -0.75, -0.1, { pinch: HALF }),
        L(7.0, -0.52, 0.12, { pinch: HALF }), L(7.4, -0.46, 0.12, { curl: 1 }), L(9.0, -0.82, 0.05, { curl: 1 }), L(10.3, -0.82, 0.05, { curl: 1, roll: 0.8 }), L(11.8, -0.5, 0.05, { curl: 1, roll: 0.8 }),
        L(12.2, -0.42, 0.05, { pinch: HALF, roll: 0.5 }), L(13.4, -OUT, 0.3, { pinch: HALF }),
      ],
    ],
  },
  pull: { length: 4, hands: [[R(0, OUT, 0.2, { pinch: HALF }), R(1.0, 0.44, 0.05, { pinch: HALF }), R(1.3, 0.44, 0.05, { pinch: 1 }), R(2.6, 0.82, 0.28, { pinch: 1 }), R(2.9, 0.82, 0.28, { pinch: HALF }), R(3.6, OUT, 0.3, { pinch: HALF })], []] },
  dent: { length: 4, hands: [[], [L(0, -OUT, 0, {}), L(1.6, -0.3, 0, {}), L(2.4, -0.3, 0, {}), L(3.4, -OUT, 0, {})]] },
  stretch: {
    length: 5,
    hands: [
      [R(0, OUT, 0, { pinch: HALF }), R(1.0, 0.5, 0, { pinch: HALF }), R(1.3, 0.46, 0, { curl: 1 }), R(3.0, 0.92, 0, { curl: 1 }), R(3.4, 0.92, 0, { pinch: HALF }), R(4.4, OUT, 0, { pinch: HALF })],
      [L(0, -OUT, 0, { pinch: HALF }), L(1.0, -0.5, 0, { pinch: HALF }), L(1.3, -0.46, 0, { curl: 1 }), L(3.0, -0.92, 0, { curl: 1 }), L(3.4, -0.92, 0, { pinch: HALF }), L(4.4, -OUT, 0, { pinch: HALF })],
    ],
  },
  twist: {
    length: 5,
    hands: [
      [R(0, OUT, 0, { pinch: HALF }), R(1.0, 0.5, 0, { pinch: HALF }), R(1.3, 0.44, 0, { curl: 1 }), R(3.0, 0.44, 0, { curl: 1, roll: 1.3 }), R(3.4, 0.44, 0, { pinch: HALF, roll: 1.3 }), R(4.4, OUT, 0, { pinch: HALF })],
      [L(0, -OUT, 0, { pinch: HALF }), L(1.0, -0.5, 0, { pinch: HALF }), L(1.3, -0.44, 0, { curl: 1 }), L(3.0, -0.44, 0, { curl: 1, roll: 1.3 }), L(3.4, -0.44, 0, { pinch: HALF, roll: 1.3 }), L(4.4, -OUT, 0, { pinch: HALF })],
    ],
  },
  cut: { length: 2.2, hands: [[R(0, 0.75, 1.0, { edge: 1 }), R(0.8, 0.02, 1.0, { edge: 1 }), R(1.15, 0.02, -1.0, { edge: 1 }), R(2.0, 0.9, -1.0, { edge: 1 })], []] },
  // After a cut: a whole hand takes one half and carries it back to the other
  join: { length: 4, hands: [[R(0, OUT, 0, { pinch: HALF }), R(1.0, 0.5, 0, { pinch: HALF }), R(1.3, 0.45, 0, { curl: 1 }), R(2.6, 0.02, 0, { curl: 1 }), R(3.0, 0.02, 0, { pinch: HALF }), R(3.8, OUT, 0, { pinch: HALF })], []] },
  // A try at a duck: a head pulled up, a beak pinched out of it, and a tail
  duck: {
    length: 12,
    hands: [
      [
        R(5.0, OUT, 0.5, { pinch: HALF }), R(6.0, 0.42, 0.02, { pinch: HALF }), R(6.3, 0.42, 0.02, { pinch: 1 }), R(7.6, 0.74, 0.3, { pinch: 1 }), R(7.9, 0.74, 0.3, { pinch: HALF }), R(8.8, OUT, 0.5, { pinch: HALF }),
      ],
      [
        L(0, -OUT, 0.6, { pinch: HALF }), L(1.0, -0.28, 0.34, { pinch: HALF }), L(1.3, -0.24, 0.3, { curl: 1 }), L(2.8, -0.4, 0.62, { curl: 1 }), L(3.1, -0.4, 0.62, { pinch: HALF }),
        L(3.7, -0.6, 0.5, { pinch: HALF }), L(4.0, -0.42, 0.46, { pinch: 1 }), L(4.9, -0.7, 0.44, { pinch: 1 }), L(5.2, -0.7, 0.44, { pinch: HALF }), L(6.0, -OUT, 0.9, { pinch: HALF }),
      ],
    ],
  },
};

const ease = (t) => t * t * (3 - 2 * t);

/** The two hands of a film at a moment, each as the numbers `pose` takes, or null while it is out of the picture. */
export function filmAt(name, seconds) {
  const film = FILMS[name];
  if (!film) return [null, null];
  return film.hands.map((moments) => {
    if (moments.length === 0 || seconds < moments[0][0] || seconds > moments[moments.length - 1][0]) return null;
    let k = 0;
    while (k < moments.length - 2 && seconds > moments[k + 1][0]) k++;
    const [t0, a] = moments[k];
    const [t1, b] = moments[k + 1];
    const t = ease(t1 > t0 ? (seconds - t0) / (t1 - t0) : 1);
    const at = (key) => (a[key] || 0) + ((b[key] || 0) - (a[key] || 0)) * t;
    return { x: at('x'), y: at('y'), size: 0.19, roll: at('roll'), pinch: at('pinch'), curl: at('curl'), edge: at('edge'), flip: a.flip };
  });
}
