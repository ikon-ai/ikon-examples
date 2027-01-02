import type { HumCue } from '../../generated/protocol/hum-cue';

export const TICKS_PER_BEAT = 96;
const PADS = 8;
const NOTES_PER_PAD = 3;
const PLAYER_COUNT = 5;

/** One sound of the band. Places and lengths are in ticks. */
export interface ScoreNote {
  player: number;
  pitch: number;
  start: number;
  long: number;
  loud: number;
  isPickup: boolean;
}

/** What the band plays from a moment on, as Timeline.cs decided it. */
export interface Cue {
  number: number;
  meter: number;
  bars: number;
  rounds: number;
  startsAt: number;
  fromBar: number;
  countIn: number;
  voiceMs: number;
  /** Everything that goes round, in order. */
  notes: ScoreNote[];
  /** The last chord, which is heard only when the music ends. */
  ending: ScoreNote[];
  sounds: string[];
  leads: number[];
  pads: Uint8Array;
  tickMs: number;
  barTicks: number;
  loopTicks: number;
}

export function readCue(m: HumCue): Cue {
  const view = new DataView(m.Notes.buffer, m.Notes.byteOffset, m.Notes.byteLength);
  const barTicks = m.Meter * TICKS_PER_BEAT;
  const loopTicks = m.Bars * barTicks;
  const all = Array.from({ length: Math.floor(m.Notes.byteLength / 8) }, (_, i): ScoreNote => {
    const first = view.getUint8(i * 8);
    const last = view.getUint32(i * 8 + 4, true);
    return { player: first & 0x7f, isPickup: (first & 0x80) !== 0, pitch: view.getUint8(i * 8 + 1), long: view.getUint16(i * 8 + 2, true), start: last & 0xffffff, loud: (last >>> 24) / 127 };
  });
  return {
    number: m.Number,
    meter: m.Meter,
    bars: m.Bars,
    rounds: m.Rounds,
    startsAt: m.StartsAt,
    fromBar: m.FromBar,
    countIn: m.CountIn,
    voiceMs: m.VoiceMs,
    notes: all.filter((n) => n.start < loopTicks),
    ending: all.filter((n) => n.start >= loopTicks),
    sounds: m.Sounds,
    leads: m.Leads,
    pads: m.Pads.slice(),
    tickMs: 60000 / m.Tempo / TICKS_PER_BEAT,
    barTicks,
    loopTicks,
  };
}

/** The moment of the first sound of a cue, which may be the drummer's count. */
export const beginOf = (cue: Cue) => cue.startsAt - cue.countIn * TICKS_PER_BEAT * cue.tickMs;

/** Where the music is at a moment, in ticks from the start of the score. Before the start it is below 0. */
export function ticksAt(cue: Cue, now: number): number {
  const ticks = cue.fromBar * cue.barTicks + (now - cue.startsAt) / cue.tickMs;
  return ticks < 0 ? ticks : ticks % cue.loopTicks;
}

/** The pitches of a pad in the bar that sounds at a moment. */
export function padNotes(cue: Cue, now: number, player: number, pad: number): number[] {
  const bar = Math.floor(Math.max(0, ticksAt(cue, now)) / cue.barTicks) % cue.bars;
  const at = ((bar * PLAYER_COUNT + player) * PADS + pad) * NOTES_PER_PAD;
  const notes = [...cue.pads.subarray(at, at + NOTES_PER_PAD)];
  return player === 0 ? notes.slice(0, 1) : notes.filter((n) => n > 0);
}
