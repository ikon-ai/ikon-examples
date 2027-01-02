// Turns frames of pitch into the notes somebody meant, before anything is known of the beat.
import { FRAME } from './pitch.js';

const SHORTEST = 0.07;
/** A jump to another note has to be worth it for this many frames, so vibrato and slides make no notes. */
const CHANGE = 5.5;
/** Decibels by which a voice drops between two notes on the same pitch. */
const DIP = 5.5;
/** Half a wobble of a voice, in frames. */
const WOBBLE = 9;

const median = (list) => {
  const sorted = [...list].sort((a, b) => a - b);
  return sorted[sorted.length >> 1] ?? 0;
};
const part = (list, share) => [...list].sort((a, b) => a - b)[Math.min(list.length - 1, Math.floor(list.length * share))] ?? 0;

/** Frames that are loud enough to be meant. */
function gateOf(frames) {
  const loud = frames.map((f) => f.loud);
  const peak = part(loud, 0.95);
  return Math.max(-58, Math.min(part(loud, 0.1) + 9, peak - 9), peak - 30);
}

/** How far the voice is from the piano, in semitones from -0.5 to 0.5. */
function tuningOf(pitches) {
  let x = 0;
  let y = 0;
  for (let i = WOBBLE; i < pitches.length - WOBBLE; i++) {
    // The middle of a wobbling note shows only over a whole wobble
    const around = pitches.slice(i - WOBBLE, i + WOBBLE + 1);
    const p = pitches[i];
    if (around.some((q) => !q || Math.abs(q - p) > 1.4)) continue;
    const middle = around.reduce((a, q) => a + q, 0) / around.length;
    x += Math.cos(2 * Math.PI * middle);
    y += Math.sin(2 * Math.PI * middle);
  }
  return Math.atan2(y, x) / (2 * Math.PI);
}

/** The most likely row of semitones behind the pitches of one breath. */
function steps(pitches) {
  const low = Math.floor(Math.min(...pitches)) - 1;
  const count = Math.ceil(Math.max(...pitches)) + 2 - low;
  let cost = new Float64Array(count);
  const from = [];
  for (const p of pitches) {
    let best = 0;
    for (let s = 1; s < count; s++) if (cost[s] < cost[best]) best = s;
    const next = new Float64Array(count);
    const back = new Int16Array(count);
    for (let s = 0; s < count; s++) {
      const stays = cost[s] <= cost[best] + CHANGE;
      const off = Math.min(1.6, Math.abs(p - (low + s)));
      back[s] = stays ? s : best;
      next[s] = (stays ? cost[s] : cost[best] + CHANGE) + off * off;
    }
    from.push(back);
    cost = next;
  }
  let at = 0;
  for (let s = 1; s < count; s++) if (cost[s] < cost[at]) at = s;
  const row = new Array(pitches.length);
  for (let i = pitches.length - 1; i >= 0; i--) {
    row[i] = low + at;
    at = from[i][at];
  }
  return row;
}

/** Notes as { from, to, pitch, loud }: seconds, a number that need not be whole, decibels. And the tuning of the voice. */
export function findNotes(frames) {
  const gate = gateOf(frames);
  const isSung = frames.map((f) => f.pitch > 0 && f.clear > 0.62 && f.loud > gate);
  // A single lost frame does not end a note
  for (let i = 2; i < isSung.length - 2; i++) if (!isSung[i] && frames[i].pitch > 0 && frames[i].loud > gate && (isSung[i - 1] || isSung[i - 2]) && (isSung[i + 1] || isSung[i + 2])) isSung[i] = true;
  const smooth = frames.map((f, i) => (isSung[i] ? median(frames.slice(Math.max(0, i - 2), i + 3).filter((_, k) => isSung[Math.max(0, i - 2) + k]).map((g) => g.pitch)) : 0));
  const tuning = tuningOf(smooth);
  const notes = [];

  for (let start = 0; start < frames.length; start++) {
    if (!isSung[start]) continue;
    let end = start;
    while (end < frames.length && isSung[end]) end++;
    if ((end - start) * FRAME >= SHORTEST * 0.7) notes.push(...breathNotes(frames, smooth, start, end, tuning));
    start = end;
  }

  const loudest = Math.max(...notes.map((n) => n.loud), -99);
  return { tuning, notes: notes.filter((n) => n.to - n.from >= SHORTEST && n.loud > loudest - 26) };
}

function breathNotes(frames, smooth, start, end, tuning) {
  const row = steps(smooth.slice(start, end).map((p) => p - tuning));
  let pieces = [];
  for (let i = 0; i < row.length; ) {
    let to = i;
    while (to < row.length && row[to] === row[i]) to++;
    pieces.push({ from: start + i, to: start + to, pitch: row[i] });
    i = to;
  }

  // What is too short to be a note is the way to the next one, or the end of the last one
  const isWay = (i) => {
    const [before, here, after] = [pieces[i - 1], pieces[i], pieces[i + 1]];
    const long = (here.to - here.from) * FRAME;
    const isBetween = after && (!before || (here.pitch - before.pitch) * (after.pitch - here.pitch) > 0);
    return long < (isBetween ? 0.14 : 0.085);
  };
  for (let i = 0; i < pieces.length && pieces.length > 1; ) {
    if (!isWay(i)) {
      i++;
    } else if (i + 1 < pieces.length) {
      pieces[i + 1].from = pieces[i].from;
      pieces.splice(i, 1);
    } else {
      pieces[i - 1].to = pieces[i].to;
      pieces.splice(i, 1);
    }
  }

  pieces = pieces.flatMap((p) => splitAtDips(frames, p));
  return pieces.map(({ from, to }) => {
    const long = to - from;
    const middle = smooth.slice(from + Math.floor(long * 0.25), Math.max(from + Math.floor(long * 0.25) + 1, to - Math.floor(long * 0.15)));
    return { from: from * FRAME, to: to * FRAME, pitch: median(middle) - tuning, loud: part(frames.slice(from, to).map((f) => f.loud), 0.8) };
  });
}

/** The same pitch sung again shows as a short drop in loudness. */
function splitAtDips(frames, { from, to }) {
  const loud = (i) => (frames[Math.max(from, i - 1)].loud + frames[i].loud + frames[Math.min(to - 1, i + 1)].loud) / 3;
  const pieces = [];
  let begin = from;
  for (let i = from + 6; i < to - 6; i++) {
    const here = loud(i);
    if (i - begin < 7 || here > loud(i - 1) || here > loud(i + 1)) continue;
    let left = here;
    let right = here;
    for (let k = 1; k <= 14; k++) {
      if (i - k >= begin) left = Math.max(left, loud(i - k));
      if (i + k < to) right = Math.max(right, loud(i + k));
    }
    if (Math.min(left, right) - here >= DIP) {
      pieces.push({ from: begin, to: i });
      begin = i;
      i += 6;
    }
  }
  pieces.push({ from: begin, to });
  return pieces;
}

/** Knocks on a table: the moments when it suddenly gets loud. */
export function findKnocks(frames) {
  const gate = gateOf(frames);
  const knocks = [];
  for (let i = 1; i < frames.length; i++) {
    const quiet = Math.min(...frames.slice(Math.max(0, i - 5), i).map((f) => f.loud));
    if (frames[i].loud > gate && frames[i].loud - quiet > 9 && (knocks.length === 0 || i * FRAME - knocks[knocks.length - 1].from > 0.09)) {
      const loud = Math.max(...frames.slice(i, i + 5).map((f) => f.loud));
      knocks.push({ from: i * FRAME, to: i * FRAME + 0.08, pitch: 0, loud });
    }
  }
  const loudest = Math.max(...knocks.map((k) => k.loud), -99);
  return knocks.filter((k) => k.loud > loudest - 18);
}
