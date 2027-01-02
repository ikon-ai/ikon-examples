// Finds the key of a tune: which of the 24 major and minor scales its notes belong to, and which note is home.

const MAJOR = [0, 2, 4, 5, 7, 9, 11];
const MINOR = [0, 2, 3, 5, 7, 8, 10];

// How much each note of the scale is used in tunes (Temperley's figures)
const IN_MAJOR = [5, 2, 3.5, 2, 4.5, 4, 2, 4.5, 2, 3.5, 1.5, 4];
const IN_MINOR = [5, 2, 3.5, 4.5, 2, 4, 2, 4.5, 3.5, 2, 1.5, 4];

const mod = (n, m) => ((n % m) + m) % m;

function likeness(heard, profile) {
  const mean = (list) => list.reduce((a, b) => a + b) / list.length;
  const [a, b] = [mean(heard), mean(profile)];
  let up = 0;
  let x = 0;
  let y = 0;
  for (let i = 0; i < 12; i++) {
    up += (heard[i] - a) * (profile[i] - b);
    x += (heard[i] - a) ** 2;
    y += (profile[i] - b) ** 2;
  }
  return x > 0 ? up / Math.sqrt(x * y) : 0;
}

/** notes: { pitch, long }, with pitch near a whole number. */
export function findKey(notes) {
  const heard = new Array(12).fill(0);
  for (const n of notes) heard[mod(Math.round(n.pitch), 12)] += Math.sqrt(n.long);
  const home = mod(Math.round(notes[notes.length - 1].pitch), 12);
  const first = mod(Math.round(notes[0].pitch), 12);
  let best = null;
  for (let tonic = 0; tonic < 12; tonic++) {
    for (const isMinor of [false, true]) {
      const profile = isMinor ? IN_MINOR : IN_MAJOR;
      let score = likeness(heard.map((_, i) => heard[mod(i + tonic, 12)]), profile);
      // Tunes like to end at home, and often start from there or a fifth above
      if (home === tonic) score += 0.36;
      else if (mod(home - tonic, 12) === (isMinor ? 3 : 4) || mod(home - tonic, 12) === 7) score += 0.06;
      if (first === tonic) score += 0.1;
      else if (mod(first - tonic, 12) === 7) score += 0.05;
      if (!best || score > best.score) best = { score, tonic, isMinor };
    }
  }
  return { tonic: best.tonic, isMinor: best.isMinor };
}

/** The whole note that was meant. A note between two is pulled to the one in the scale. */
export function settle(pitch, long, key) {
  const near = Math.round(pitch);
  const scale = (key.isMinor ? MINOR : MAJOR).map((s) => mod(s + key.tonic, 12));
  // The raised seventh and sixth belong to a minor tune too
  if (scale.includes(mod(near, 12)) || (key.isMinor && [11, 9].includes(mod(near - key.tonic, 12)))) return near;
  const other = pitch > near ? near + 1 : near - 1;
  const miss = Math.abs(pitch - other);
  return scale.includes(mod(other, 12)) && miss < (long <= 2 ? 0.85 : 0.68) ? other : near;
}
