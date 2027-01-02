// Turns what the microphone heard into a tune: notes on a beat, in a key.
import { findBars, findBeat, STEPS } from './beat.js';
import { findKey, settle } from './key.js';
import { findKnocks, findNotes } from './notes.js';

const FEWEST = 2;
const LENGTHS = [2, 4, 8, 16];

/** The notes on the beat: { at, long, pitch, loud }, places and lengths in sixteenths. loud goes from 0 to 1. */
function place(heard, places, step) {
  const loudest = Math.max(...heard.map((n) => n.loud));
  return heard.map((n, i) => {
    const room = i + 1 < heard.length ? places[i + 1] - places[i] : 64;
    const gap = i + 1 < heard.length ? heard[i + 1].from - n.to : 0;
    let long = Math.max(1, Math.round((n.to - n.from) / step));
    // A small gap is a breath or a consonant, and not a rest
    if (gap < Math.max(0.14, step * 1.4)) long = room;
    return { at: places[i], long: Math.min(long, room, 16), pitch: n.pitch, loud: Math.max(0.3, 1 + (n.loud - loudest) / 24) };
  });
}

/** Gives { tempo, meter, tonic, isMinor, bars, isSwung, isTapped, notes } or null when there was no tune to hear. */
export function hearTune(frames) {
  const { notes: sung } = findNotes(frames);
  const isTapped = sung.length < FEWEST;
  const heard = isTapped ? findKnocks(frames) : sung;
  if (heard.length < (isTapped ? 3 : FEWEST)) return null;

  const { beat, places, isSwung } = findBeat(heard.map((n) => n.from));
  const step = beat / STEPS;
  let notes = place(heard, places, step);
  const { meter, lead } = findBars(notes);
  const bar = meter * STEPS;
  // Notes before the first bar line lead into the tune
  const shift = lead === 0 ? 0 : lead - bar;
  notes = notes.map((n) => ({ ...n, at: n.at + shift }));

  const key = isTapped ? { tonic: 0, isMinor: false } : findKey(notes);
  notes = notes.map((n) => ({ ...n, pitch: isTapped ? 0 : settle(n.pitch, n.long, key) }));

  // The tune goes round, so what leads into it is played at the end of its last bar
  const pickup = Math.min(0, notes[0].at);
  const last = notes[notes.length - 1];
  const bars = LENGTHS.find((l) => l * bar + pickup > last.at) ?? LENGTHS[LENGTHS.length - 1];
  const end = bars * bar + pickup;
  notes = notes.filter((n) => n.at < end).map((n) => ({ ...n, long: Math.min(n.long, end - n.at) }));
  return { tempo: 60 / beat, meter, ...key, bars, isSwung, isTapped, notes };
}

/**
 * Puts a second tune, sung while the band kept the beat, into the bars it was sung in.
 * start: the sixteenth of the tune at which the recording began, which need not be whole.
 */
export function hearPart(frames, beat, start) {
  const { notes: heard } = findNotes(frames);
  if (heard.length === 0) return null;
  const step = beat / STEPS;
  // A voice comes a little late through the microphone and the speaker, all of it by the same amount
  let best = { cost: Infinity, late: 0 };
  for (let late = -0.03; late <= 0.16; late += 0.01) {
    let cost = Math.abs(late - 0.05) * 2;
    for (const n of heard) {
      const at = start + (n.from - late) / step;
      cost += Math.abs(at / 2 - Math.round(at / 2)) / heard.length;
    }
    if (cost < best.cost) best = { cost, late };
  }
  const places = [];
  for (const n of heard) {
    const at = start + (n.from - best.late) / step;
    const eighth = Math.round(at / 2) * 2;
    const spot = Math.abs(at - eighth) < 0.75 ? eighth : Math.round(at);
    places.push(Math.max(spot, places.length ? places[places.length - 1] + 1 : -999));
  }
  return place(heard, places, step).map((n) => ({ ...n, pitch: Math.round(n.pitch) }));
}
