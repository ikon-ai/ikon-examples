// Finds the pitch of a voice, a hundred times a second. Runs in the browser and, for the tests, on the server,
// so it uses nothing but numbers.

/** Samples a second that the finder works with. */
export const RATE = 16000;
/** Seconds from one frame to the next. */
export const FRAME = 0.01;

const HOP = RATE * FRAME;
const LOWEST = 65;
const HIGHEST = 2400;
const LONGEST_PERIOD = Math.floor(RATE / LOWEST);
const SPAN = 640;
const NEEDED = SPAN + LONGEST_PERIOD + 2;
/** The first strong repeat is the pitch. Later ones are the same tone counted two or three times. */
const STRONG = 0.88;

const toNumber = (hertz) => 69 + 12 * Math.log2(hertz / 440);

/** Turns sound of any rate into sound of RATE, piece by piece. */
export function makeResampler(from) {
  const step = from / RATE;
  let kept = new Float32Array(0);
  let at = 0;
  return (piece) => {
    const all = new Float32Array(kept.length + piece.length);
    all.set(kept);
    all.set(piece, kept.length);
    const out = [];
    // Each new sample is the mean of the old ones around it, which also removes what the new rate can not hold
    for (; at + step + 1 < all.length; at += step) {
      let sum = 0;
      let weight = 0;
      for (let i = Math.floor(at); i < at + step; i++) {
        const w = Math.min(i + 1, at + step) - Math.max(i, at);
        sum += all[i] * w;
        weight += w;
      }
      out.push(sum / weight);
    }
    const used = Math.floor(at);
    kept = all.slice(used);
    at -= used;
    return Float32Array.from(out);
  };
}

/** Takes sound at RATE and gives a frame for each hundredth of a second: { pitch, clear, loud }. */
export function makePitchFinder() {
  let kept = new Float32Array(0);
  let before = 0;
  let high = 0;
  return (piece) => {
    const all = new Float32Array(kept.length + piece.length);
    all.set(kept);
    for (let i = 0; i < piece.length; i++) {
      // Takes away the rumble below a voice
      high = 0.975 * (high + piece[i] - before);
      before = piece[i];
      all[kept.length + i] = high;
    }
    const frames = [];
    let at = 0;
    for (; at + NEEDED <= all.length; at += HOP) frames.push(frameAt(all, at));
    kept = all.slice(at);
    return frames;
  };
}

const nsdf = new Float64Array(LONGEST_PERIOD + 2);

function frameAt(x, at) {
  // How loud: only the middle, so that a new note is seen at once
  const middle = at + (NEEDED >> 1);
  let power = 0;
  for (let i = middle - 160; i < middle + 160; i++) power += x[i] * x[i];
  const loud = 10 * Math.log10(power / 320 + 1e-10);
  if (loud < -72) return { pitch: 0, clear: 0, loud };

  // The normalised square difference of McLeod and Wyvill: 1 where the sound repeats itself exactly
  const start = at + ((LONGEST_PERIOD + 2) >> 1);
  nsdf[0] = 1;
  for (let lag = 1; lag <= LONGEST_PERIOD + 1; lag++) {
    const from = start - (lag >> 1);
    let same = 0;
    let both = 0;
    for (let i = 0; i < SPAN; i++) {
      const a = x[from + i];
      const b = x[from + i + lag];
      same += a * b;
      both += a * a + b * b;
    }
    nsdf[lag] = both > 1e-9 ? (2 * same) / both : 0;
  }

  const shortest = Math.floor(RATE / HIGHEST);
  const tops = [];
  let highest = 0;
  let lag = 1;
  while (lag <= LONGEST_PERIOD && nsdf[lag] > 0) lag++;
  while (lag <= LONGEST_PERIOD) {
    while (lag <= LONGEST_PERIOD && nsdf[lag] <= 0) lag++;
    let top = 0;
    for (; lag <= LONGEST_PERIOD && nsdf[lag] > 0; lag++) if (lag >= shortest && nsdf[lag] > (top ? nsdf[top] : 0)) top = lag;
    if (top > 0 && top <= LONGEST_PERIOD) {
      tops.push(top);
      highest = Math.max(highest, nsdf[top]);
    }
  }
  const first = tops.find((t) => nsdf[t] >= STRONG * highest);
  if (!first) return { pitch: 0, clear: 0, loud };

  // A high tone has a period of a few samples, so it is measured over as many periods as fit
  let period = peak(first);
  for (let times = 2; period * times < LONGEST_PERIOD && times <= 12; times++) {
    let near = Math.round(period * times);
    if (nsdf[near + 1] > nsdf[near]) near++;
    else if (nsdf[near - 1] > nsdf[near]) near--;
    if (nsdf[near] < 0.8 * nsdf[first]) break;
    period = peak(near) / times;
  }
  return { pitch: toNumber(RATE / period), clear: Math.min(1, nsdf[first]), loud };
}

function peak(lag) {
  const [a, b, c] = [nsdf[lag - 1], nsdf[lag], nsdf[lag + 1]];
  const bend = a - 2 * b + c;
  return bend < 0 ? lag + (0.5 * (a - c)) / bend : lag;
}
