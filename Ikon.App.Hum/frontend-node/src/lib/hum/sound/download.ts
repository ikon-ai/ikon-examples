import type { Cue } from '../cue';
import { Bank } from './bank';
import { Mixer } from './mixer';

const RATE = 44100;
const TAIL = 3.2;
const PIECE = 4;
const SPARE = 0.5;

/** Plays the whole song once, with its ending, faster than it can be heard, and gives the sound. */
export async function renderSong(cue: Cue): Promise<AudioBuffer> {
  const seconds = ((cue.loopTicks + cue.barTicks) * cue.tickMs) / 1000 + TAIL;
  const context = new OfflineAudioContext(2, Math.ceil(seconds * RATE), RATE);
  const bank = new Bank(context);
  await bank.need(cue.sounds);
  const mixer = new Mixer(context, bank);
  const begin = 0.15;
  const notes = [...cue.notes, ...cue.ending].map((note) => ({ ...note, at: begin + (note.start * cue.tickMs) / 1000 }));
  const playFrom = (from: number, to: number) => {
    for (const note of notes) {
      if (note.at < from || note.at >= to) continue;
      const round = Math.min(cue.rounds - 1, Math.floor((note.start / cue.loopTicks) * cue.rounds));
      mixer.play(cue.sounds[note.player], note.player, note.pitch, note.at, (note.long * cue.tickMs) / 1000, note.loud, cue.leads[round] === note.player);
    }
  };
  // Notes are added a piece at a time, because every one that waits slows down the calculation
  playFrom(0, PIECE + SPARE);
  for (let at = PIECE; at < seconds; at += PIECE) {
    void context.suspend(at).then(() => {
      playFrom(at + SPARE, at + PIECE + SPARE);
      return context.resume();
    });
  }
  return context.startRendering();
}

/** A WAV file of 16 bits, which every program can open. */
export function toWav(sound: AudioBuffer): Blob {
  const [left, right] = [sound.getChannelData(0), sound.getChannelData(sound.numberOfChannels - 1)];
  const bytes = new DataView(new ArrayBuffer(44 + sound.length * 4));
  const text = (at: number, words: string) => [...words].forEach((c, i) => bytes.setUint8(at + i, c.charCodeAt(0)));
  text(0, 'RIFF');
  bytes.setUint32(4, 36 + sound.length * 4, true);
  text(8, 'WAVEfmt ');
  bytes.setUint32(16, 16, true);
  bytes.setUint16(20, 1, true);
  bytes.setUint16(22, 2, true);
  bytes.setUint32(24, sound.sampleRate, true);
  bytes.setUint32(28, sound.sampleRate * 4, true);
  bytes.setUint16(32, 4, true);
  bytes.setUint16(34, 16, true);
  text(36, 'data');
  bytes.setUint32(40, sound.length * 4, true);
  for (let i = 0; i < sound.length; i++) {
    bytes.setInt16(44 + i * 4, Math.round(Math.max(-1, Math.min(1, left[i])) * 32767), true);
    bytes.setInt16(46 + i * 4, Math.round(Math.max(-1, Math.min(1, right[i])) * 32767), true);
  }
  return new Blob([bytes.buffer], { type: 'audio/wav' });
}

export function save(file: Blob, name: string) {
  const link = document.createElement('a');
  link.href = URL.createObjectURL(file);
  link.download = name;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(link.href), 60000);
}
