// Hums made-up tunes with a calculated voice and checks what the app hears: node scripts/check-hearing.mjs [how many] [--show]
//
// The voice wobbles, slides between notes, breathes, is out of tune and out of time, and hums in a noisy room.
import { FRAME, makePitchFinder, makeResampler, RATE } from '../frontend-node/src/lib/hum/hearing/pitch.js';
import { hearTune } from '../frontend-node/src/lib/hum/hearing/tune.js';

const MIC = 48000;

export function random(seed) {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const RHYTHMS = {
  4: [[4, 4, 4, 4], [4, 4, 8], [8, 4, 4], [2, 2, 4, 8], [6, 2, 4, 4], [2, 2, 2, 2, 4, 4], [4, 2, 2, 8], [6, 2, 8], [4, 4, 2, 2, 4], [12, 4]],
  3: [[4, 4, 4], [8, 4], [4, 2, 2, 4], [6, 2, 4], [2, 2, 4, 4]],
};
const ENDS = { 4: [[16], [8, 8], [4, 4, 8]], 3: [[12], [8, 4], [12]] };
const SCALES = { major: [0, 2, 4, 5, 7, 9, 11], minor: [0, 2, 3, 5, 7, 8, 10] };

/** A made-up tune of two alike phrases, as people hum them. */
export function makeTune(rnd) {
  const pick = (list) => list[Math.floor(rnd() * list.length)];
  const meter = rnd() < 0.2 ? 3 : 4;
  const isMinor = rnd() < 0.4;
  const tonic = Math.floor(rnd() * 12);
  const scale = SCALES[isMinor ? 'minor' : 'major'];
  const tempo = 72 + rnd() * 70;
  const phrase = [pick(RHYTHMS[meter]), pick(RHYTHMS[meter]), pick(RHYTHMS[meter])];
  const bars = [...phrase, pick(ENDS[meter])];
  const notes = [];
  let degree = pick([0, 2, 4]);
  let at = 0;
  bars.forEach((bar, b) => {
    bar.forEach((long, i) => {
      if (at > 0) degree += pick([-2, -1, -1, 1, 1, 2, 0, i === 0 ? 3 : 1]);
      degree = Math.max(-3, Math.min(8, degree));
      if (i === 0 && degree % 2 !== 0) degree += degree > 4 ? -1 : 1;
      if (b === bars.length - 1 && i === bar.length - 1) degree = degree > 3 ? 7 : 0;
      const octave = Math.floor(degree / 7);
      notes.push({ at, long, pitch: 48 + tonic + (tonic > 7 ? -12 : 0) + 12 * octave + scale[degree - 7 * octave] });
      at += long;
    });
  });
  return { tempo, meter, tonic, isMinor, notes };
}

/** Hums a tune. how: { wobble, slide, off, late, noise, legato, whistle }. */
export function hum(tune, how, rnd) {
  const step = 60 / tune.tempo / 4;
  const normal = () => Math.sqrt(-2 * Math.log(1 - rnd())) * Math.cos(2 * Math.PI * rnd());
  let drift = 0;
  const notes = tune.notes.map((n) => {
    drift += normal() * how.late * 0.35;
    const from = 0.35 + n.at * step + drift + normal() * how.late;
    return { from, to: from + n.long * step * (how.legato ? 1 : 0.86), pitch: n.pitch + how.off + (how.whistle ? 24 : 0) + normal() * 0.09, isBreath: rnd() < 0.12 };
  });
  for (let i = 0; i + 1 < notes.length; i++) notes[i].to = Math.min(notes[i].to, notes[i + 1].from);
  const length = Math.ceil((notes[notes.length - 1].to + 0.4) * MIC);
  const sound = new Float32Array(length);
  let phase = 0;
  let at = 0;
  let breath = 0;
  for (let i = 0; i < length; i++) {
    const t = i / MIC;
    while (at + 1 < notes.length && t >= notes[at + 1].from) at++;
    const n = notes[at];
    const before = notes[at - 1];
    const into = t - n.from;
    let pitch = n.pitch;
    if (into >= 0 && into < how.slide) pitch += ((before && before.to > n.from - 0.05 ? before.pitch : n.pitch - 1.4) - n.pitch) * (0.5 + 0.5 * Math.cos((Math.PI * into) / how.slide));
    if (into > 0.18) pitch += how.wobble * Math.sin(2 * Math.PI * 5.4 * t);
    const hertz = 440 * 2 ** ((pitch - 69) / 12);
    phase += hertz / MIC;
    let loud = 0;
    if (into >= 0 && t < n.to) {
      loud = Math.min(1, into / 0.035) * Math.min(1, (n.to - t) / 0.05);
      // Two notes on one pitch are told apart by a soft consonant
      if (how.legato && before && before.pitch !== undefined && into < 0.035) loud = Math.max(loud, 0.25);
    }
    let voice = 0;
    if (loud > 0) {
      const parts = how.whistle ? 2 : 9;
      for (let k = 1; k <= parts; k++) voice += Math.sin(2 * Math.PI * k * phase) * (how.whistle ? 0.06 ** (k - 1) : [1, 0.62, 0.35, 0.22, 0.1, 0.12, 0.07, 0.03, 0.02][k - 1]);
      voice *= loud * 0.16;
    }
    // A breath before some notes
    if (n.isBreath && t > n.to && at + 1 < notes.length && notes[at + 1].from - t < 0.2) breath = 0.012;
    breath *= 0.9995;
    sound[i] = voice + (rnd() * 2 - 1) * (how.noise + breath);
  }
  return sound;
}

export function framesOf(sound, rate = MIC) {
  const resample = makeResampler(rate);
  const find = makePitchFinder();
  const frames = [];
  for (let i = 0; i < sound.length; i += 2048) frames.push(...find(resample(sound.subarray(i, i + 2048))));
  return frames;
}

/** Compares notes in order: how many were found on the right pitch, one after another. */
export function compare(meant, heard, octaves) {
  const table = Array.from({ length: meant.length + 1 }, () => new Int16Array(heard.length + 1));
  const isSame = (a, b) => a === b || (octaves && (a - b) % 12 === 0);
  for (let i = 1; i <= meant.length; i++) for (let k = 1; k <= heard.length; k++) table[i][k] = isSame(meant[i - 1].pitch, heard[k - 1].pitch) ? table[i - 1][k - 1] + 1 : Math.max(table[i - 1][k], table[i][k - 1]);
  const same = table[meant.length][heard.length];
  return (2 * same) / (meant.length + heard.length);
}

export const VOICES = {
  clean: { wobble: 0, slide: 0.03, off: 0, late: 0, noise: 0.0005, legato: false },
  usual: { wobble: 0.25, slide: 0.07, off: 0.32, late: 0.012, noise: 0.002, legato: false },
  legato: { wobble: 0.3, slide: 0.09, off: -0.38, late: 0.012, noise: 0.002, legato: true },
  shaky: { wobble: 0.5, slide: 0.11, off: 0.45, late: 0.022, noise: 0.004, legato: false },
  noisy: { wobble: 0.3, slide: 0.07, off: 0.2, late: 0.015, noise: 0.02, legato: false },
  whistle: { wobble: 0.2, slide: 0.05, off: -0.2, late: 0.012, noise: 0.002, legato: false, whistle: true },
};

if (process.argv[1] === import.meta.filename) {
  const count = Number(process.argv[2] ?? 40);
  const isShown = process.argv.includes('--show');
  let slowest = 0;
  for (const [name, how] of Object.entries(VOICES)) {
    const sums = { notes: 0, tempo: 0, near: 0, key: 0, relative: 0, meter: 0, bars: 0, rhythm: 0 };
    for (let seed = 1; seed <= count; seed++) {
      const rnd = random(seed * 7919);
      const tune = makeTune(rnd);
      const frames = framesOf(hum(tune, how, rnd));
      const begin = performance.now();
      const heard = hearTune(frames);
      slowest = Math.max(slowest, performance.now() - begin);
      if (!heard) continue;
      const score = compare(tune.notes.map((n) => ({ pitch: n.pitch + (how.whistle ? 24 : 0) })), heard.notes, false);
      const isTempo = Math.abs(heard.tempo / tune.tempo - 1) < 0.05;
      const isDouble = [0.5, 2].some((k) => Math.abs(heard.tempo / tune.tempo / k - 1) < 0.05);
      const isKey = heard.tonic === tune.tonic && heard.isMinor === tune.isMinor;
      const isRelative = heard.isMinor !== tune.isMinor && (heard.tonic - tune.tonic + 24) % 12 === (tune.isMinor ? 3 : 9);
      const isRhythm = isTempo && heard.notes.length === tune.notes.length && heard.notes.every((n, i) => n.at - heard.notes[0].at === tune.notes[i].at - tune.notes[0].at);
      sums.notes += score;
      sums.tempo += isTempo;
      sums.near += isTempo || isDouble;
      sums.key += isKey;
      sums.relative += isKey || isRelative;
      sums.meter += heard.meter === tune.meter;
      sums.bars += heard.meter === tune.meter && heard.notes[0].at === tune.notes[0].at;
      sums.rhythm += isRhythm;
      if (isShown && (score < 0.95 || !isTempo || !isKey || !isRhythm)) {
        const line = (t) => `${t.tempo.toFixed(0)} ${t.meter}/4 key ${t.tonic}${t.isMinor ? 'm' : ''}: ${t.notes.map((n) => `${n.pitch}@${n.at}+${n.long}`).join(' ')}`;
        console.log(`${name} ${seed} ${score.toFixed(2)}\n  meant ${line(tune)}\n  heard ${line(heard)} ${heard.isSwung ? 'swung' : ''}`);
      }
    }
    const share = (n) => `${((n / count) * 100).toFixed(0).padStart(3)}%`;
    console.log(`${name.padEnd(8)} notes ${share(sums.notes)}  tempo ${share(sums.tempo)} (or double ${share(sums.near)})  rhythm ${share(sums.rhythm)}  key ${share(sums.key)} (same notes ${share(sums.relative)})  meter ${share(sums.meter)}  first beat ${share(sums.bars)}`);
  }
  console.log(`Slowest answer ${slowest.toFixed(0)} ms. A frame lasts ${FRAME * 1000} ms at ${RATE} Hz.`);
}
