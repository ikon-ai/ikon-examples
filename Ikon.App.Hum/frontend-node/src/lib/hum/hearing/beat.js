// Finds the beat somebody had in mind, and puts their notes on it. Places are counted in sixteenth notes.

export const STEPS = 4;
const SLOWEST = 58;
const FASTEST = 184;
const USUAL = 104;
const KEPT = 28;

// How unusual it is that the next note comes after so many sixteenths
const DISTANCE = [9, 0.38, 0.1, 0.38, 0, 0.9, 0.2, 0.9, 0.05, 1, 0.5, 1, 0.12, 1, 0.5, 1, 0.12];
// How unusual it is that a note starts here within a beat
const PLACE = [0, 0.95, 0.22, 0.95];

/** Where a sixteenth is in time when the eighths are swung: long, short. */
const swung = (place, isSwung) => {
  const beat = Math.floor(place / 4) * 4;
  return isSwung ? beat + [0, 1.33, 2.67, 3.33][place - beat] : place;
};

function follow(times, step, isSwung) {
  let ways = [
    { cost: 0, step, places: [0] },
    { cost: 0.8, step, places: [2] },
  ];
  for (let i = 1; i < times.length; i++) {
    const gap = times[i] - times[i - 1];
    const next = [];
    for (const way of ways) {
      const last = way.places[way.places.length - 1];
      const near = Math.max(1, Math.round(gap / way.step));
      for (let n = Math.max(1, near - 1); n <= near + 1; n++) {
        const place = last + n;
        const wide = swung(place, isSwung) - swung(last, isSwung);
        const miss = (gap - wide * way.step) / (0.022 + 0.045 * gap);
        const cost = way.cost + 0.5 * miss * miss + (DISTANCE[n] ?? 0.4) + PLACE[place % 4];
        // People speed up and slow down, so the beat goes along a little
        const pulled = way.step + Math.max(-0.06, Math.min(0.06, (gap / wide / way.step - 1) * 0.3)) * way.step;
        next.push({ cost, step: pulled, places: [...way.places, place] });
      }
    }
    next.sort((a, b) => a.cost - b.cost);
    ways = next.slice(0, KEPT);
  }
  return ways[0];
}

/** The beat behind the times when notes start: { beat, places, isSwung }. beat is in seconds. */
export function findBeat(times) {
  if (times.length < 2) return { beat: 60 / USUAL, places: times.map(() => 0), isSwung: false };
  let best = null;
  for (let tempo = SLOWEST; tempo <= FASTEST; tempo *= 1.025) {
    for (const isSwung of [false, true]) {
      const way = follow(times, 60 / tempo / STEPS, isSwung);
      const first = way.places[0];
      const last = way.places[way.places.length - 1];
      const beat = ((times[times.length - 1] - times[0]) / (swung(last, isSwung) - swung(first, isSwung))) * STEPS;
      const unusual = (Math.log2(60 / beat / USUAL) / 0.55) ** 2 * 0.8;
      const drift = Math.abs(Math.log2(beat / (60 / tempo))) * 12;
      const usesSwing = way.places.some((p) => p % 4 === 2);
      if (isSwung && !usesSwing) continue;
      const cost = (way.cost / (times.length - 1)) * 6 + unusual + drift + (isSwung ? 0.7 : 0);
      if (!best || cost < best.cost) best = { cost, beat, places: way.places, isSwung };
    }
  }
  return best;
}

// How much each beat of a bar carries
const WEIGHTS = { 4: [1, 0.18, 0.55, 0.18], 3: [1, 0.2, 0.25] };

/** Finds how many beats a bar has and where the first bar starts. notes: { at, long, loud, pitch }, at in sixteenths. */
export function findBars(notes) {
  const loudest = Math.max(...notes.map((n) => n.loud));
  let best = null;
  for (const meter of [4, 3]) {
    const bar = meter * STEPS;
    const usual = WEIGHTS[meter].reduce((a, b) => a + b) / meter;
    for (let beat = 0; beat < meter; beat++) {
      // The bar line is before the first note by so many sixteenths, or just at it
      const lead = beat * STEPS;
      let score = 0;
      let weight = 0;
      for (const n of notes) {
        const place = (((n.at + lead) % bar) + bar) % bar;
        const heavy = place % 4 === 0 ? WEIGHTS[meter][place / 4] : 0.05;
        const w = Math.sqrt(Math.min(12, n.long)) * (1 + Math.max(0, 6 + n.loud - loudest) / 14);
        score += w * (heavy - usual);
        weight += w;
      }
      score /= weight;
      score += alike(notes, bar) * 0.5;
      if (beat === 0) score += 0.22;
      const last = notes[notes.length - 1];
      if ((last.at + lead) % bar === 0) score += 0.12;
      if (meter === 4) score += 0.12;
      if (!best || score > best.score) best = { score, meter, lead };
    }
  }
  return best;
}

/** How much the rhythm comes back after one bar or two. */
function alike(notes, bar) {
  const long = new Map(notes.map((n) => [n.at, n.long]));
  const last = notes[notes.length - 1].at;
  let most = 0;
  for (const lag of [bar, bar * 2]) {
    let same = 0;
    let all = 0;
    for (const n of notes) {
      if (n.at + lag > last) continue;
      all++;
      if (long.has(n.at + lag)) same += Math.abs(long.get(n.at + lag) - n.long) <= 1 ? 1 : 0.6;
    }
    if (all >= 3) most = Math.max(most, same / all);
  }
  return most;
}
