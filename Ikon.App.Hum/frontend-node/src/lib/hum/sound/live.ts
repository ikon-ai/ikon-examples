import { beginOf, TICKS_PER_BEAT, type Cue } from '../cue';
import type { Clock } from '../clock';
import { DRUMS } from '../players';
import { Bank } from './bank';
import { Mixer, type Playing } from './mixer';

/** Something that sounds at a moment, for the stage to show. */
export interface Hit {
  at: number;
  long: number;
  player: number;
  pitch: number;
  loud: number;
  /** The person who played it, or 0 for the band. */
  who: number;
}

type Mode = 'soft' | 'full' | 'silent' | 'beat';

const AHEAD_MS = 220;
/** A page in the background is woken once a second at most. */
const AHEAD_HIDDEN_MS = 1600;
const STICK = 18;
const LEVELS: Record<Mode, number[]> = {
  soft: [0.42, 0.5, 0.5, 0.5, 0.46],
  full: [1, 1, 1, 1, 1],
  silent: [0, 0, 0, 0, 0],
  // Somebody hums along: only the drums stay, because they have no pitch that could get into the microphone
  beat: [0.5, 0, 0, 0, 0],
};

/** Plays the cues of the band on this device, in time with all others. */
export class Live {
  onHit: ((hit: Hit) => void) | null = null;
  onSound: ((isOn: boolean) => void) | null = null;
  readonly context = new AudioContext({ latencyHint: 'interactive' });
  private readonly bank = new Bank(this.context);
  private readonly mixer = new Mixer(this.context, this.bank);
  private readonly volume: GainNode;
  private cues: Cue[] = [];
  private playedTo = 0;
  private playing: Playing[] = [];
  private mode: Mode = 'soft';
  private isMuted = false;
  private ahead: number | null = null;
  private voice: AudioBuffer | null = null;
  /** The recorded humming that sounds now. */
  private voiceSource: AudioBufferSourceNode | null = null;
  private readonly timer: number;

  constructor(private readonly clock: Clock) {
    this.volume = this.mixer.out;
    this.mixer.setLevels(LEVELS.soft, 0.01);
    this.timer = window.setInterval(() => this.tick(), 40);
    this.context.onstatechange = () => this.onSound?.(this.isOn);
  }

  /** Whether this browser lets the page be heard. */
  get isOn() {
    return this.context.state === 'running';
  }

  /** The cue that plays at a moment. */
  cueAt(now: number): Cue | null {
    for (let i = this.cues.length - 1; i >= 0; i--) if (beginOf(this.cues[i]) <= now) return this.cues[i];
    return this.cues[0] ?? null;
  }

  get latest(): Cue | null {
    return this.cues[this.cues.length - 1] ?? null;
  }

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (this.context.state !== 'running') void this.context.resume();
  }

  setMode(mode: Mode) {
    if (mode === this.mode) return;
    const isQuick = mode === 'silent' || mode === 'beat';
    this.mode = mode;
    this.mixer.setLevels(LEVELS[mode], isQuick ? 0.06 : 0.3);
    // Somebody hums now, and the recording must not get into the open microphone
    if (isQuick) this.stopVoice();
  }

  setMuted(isMuted: boolean) {
    this.isMuted = isMuted;
    this.volume.gain.setTargetAtTime(isMuted ? 0 : 1, this.context.currentTime, 0.03);
  }

  setVoice(sound: Uint8Array, rate: number) {
    const buffer = this.context.createBuffer(1, Math.max(1, sound.length), rate);
    buffer.copyToChannel(fromMuLaw(sound), 0);
    this.voice = buffer;
  }

  setCue(cue: Cue) {
    void this.bank.need(cue.sounds).catch((e: unknown) => console.warn('An instrument could not be loaded:', e));
    if (this.latest && cue.number <= this.latest.number) return;
    const begin = beginOf(cue) - cue.voiceMs;
    this.cues = [...this.cues.filter((c) => beginOf(c) < begin), cue].slice(-4);
    // What was planned beyond the change is taken back, and what still sounds is let go
    const cut = this.toContext(begin);
    if (cut !== null) for (const p of this.playing) if (p.endsAt > cut) p.stop(cut, p.startsAt >= cut - 0.005 ? 0 : 0.12);
    this.playing = this.playing.filter((p) => p.startsAt < (cut ?? 0));
    this.playedTo = Math.min(this.playedTo, begin);
    // The recording belongs to the cue before
    this.stopVoice();
    if (cue.voiceMs > 0 && this.voice && cut !== null) {
      const source = this.context.createBufferSource();
      source.buffer = this.voice;
      const gain = this.context.createGain();
      gain.gain.value = 1.5;
      source.connect(gain).connect(this.mixer.out);
      source.onended = () => {
        if (this.voiceSource === source) this.voiceSource = null;
      };
      source.start(Math.max(this.context.currentTime, cut));
      this.voiceSource = source;
    }
  }

  private stopVoice() {
    this.voiceSource?.stop();
    this.voiceSource = null;
  }

  /** Plays a note right now, for the finger that pressed it. */
  press(player: number, pitches: number[], loud: number, long = 0.45) {
    const cue = this.cueAt(this.clock.now);
    if (!cue) return;
    for (const pitch of pitches) this.mixer.play(cue.sounds[player], player, pitch, this.context.currentTime, long, loud, true);
  }

  /** Plays a note at a moment of the band's clock. */
  plan(player: number, pitches: number[], at: number, loud: number, who: number, long = 0.45) {
    const when = this.toContext(at);
    const cue = this.cueAt(at);
    if (!cue) return;
    for (const pitch of pitches) {
      if (when !== null) this.mixer.play(cue.sounds[player], player, pitch, when, long, loud, true);
      this.onHit?.({ at, long: long * 1000, player, pitch, loud, who });
    }
  }

  close() {
    window.clearInterval(this.timer);
    this.context.onstatechange = null;
    void this.context.close();
  }

  /** Seconds of the audio context at which something has to start to be heard at a moment of the band's clock. */
  private toContext(at: number): number | null {
    if (!this.isOn || this.ahead === null) return null;
    const late = this.context.outputLatency || this.context.baseLatency || 0;
    return (at - this.clock.now + performance.now()) / 1000 + this.ahead - late;
  }

  private tick() {
    if (this.isOn) {
      const ahead = this.context.currentTime - performance.now() / 1000;
      this.ahead = this.ahead === null || Math.abs(ahead - this.ahead) > 0.03 ? ahead : this.ahead + (ahead - this.ahead) * 0.03;
    } else {
      this.ahead = null;
    }
    if (!this.clock.isSet) return;
    const now = this.clock.now;
    // A device that slept goes on where the band is now
    const from = Math.max(this.playedTo, now - 60);
    const to = now + (document.hidden ? AHEAD_HIDDEN_MS : AHEAD_MS);
    if (to <= from) return;
    this.cues.forEach((cue, i) => {
      const next = this.cues[i + 1];
      this.playCue(cue, Math.max(from, beginOf(cue)), next ? Math.min(to, beginOf(next) - next.voiceMs) : to);
    });
    this.playedTo = to;
    this.playing = this.playing.filter((p) => p.endsAt > this.context.currentTime);
    if (this.cues.length > 1 && beginOf(this.cues[1]) < now - 4000) this.cues.shift();
  }

  private playCue(cue: Cue, from: number, to: number) {
    if (to <= from) return;
    if (from < cue.startsAt) this.countIn(cue, from, to);
    const first = cue.fromBar * cue.barTicks;
    const begin = Math.max(0, (from - cue.startsAt) / cue.tickMs) + first;
    const end = (to - cue.startsAt) / cue.tickMs + first;
    for (let round = Math.floor(begin / cue.loopTicks); round * cue.loopTicks < end; round++) {
      const shift = round * cue.loopTicks;
      for (let i = firstFrom(cue, begin - shift); i < cue.notes.length && cue.notes[i].start + shift < end; i++) this.sound(cue, cue.notes[i], cue.startsAt + (cue.notes[i].start + shift - first) * cue.tickMs);
    }
  }

  /** The drummer counts, and notes that lead into the tune are played already. */
  private countIn(cue: Cue, from: number, to: number) {
    const beat = TICKS_PER_BEAT * cue.tickMs;
    for (let k = cue.countIn; k > 0; k--) {
      const at = cue.startsAt - k * beat;
      if (at >= from && at < to) this.sound(cue, { player: DRUMS, pitch: STICK, start: 0, long: 24, loud: 0.62, isPickup: false }, at);
    }
    for (const note of cue.notes) {
      const at = cue.startsAt + (note.start - cue.loopTicks) * cue.tickMs;
      if (note.isPickup && at >= from && at < to) this.sound(cue, note, at);
    }
  }

  private sound(cue: Cue, note: Cue['notes'][number], at: number) {
    const long = note.long * cue.tickMs;
    const round = Math.floor((note.start / cue.loopTicks) * cue.rounds);
    const when = this.toContext(at);
    if (when !== null && !this.isMuted) {
      const playing = this.mixer.play(cue.sounds[note.player], note.player, note.pitch, when, long / 1000, note.loud, cue.leads[round] === note.player);
      if (playing) this.playing.push(playing);
    }
    this.onHit?.({ at, long, player: note.player, pitch: note.pitch, loud: note.loud, who: 0 });
  }
}

function firstFrom(cue: Cue, tick: number) {
  let low = 0;
  let high = cue.notes.length;
  while (low < high) {
    const middle = (low + high) >> 1;
    if (cue.notes[middle].start < tick) low = middle + 1;
    else high = middle;
  }
  return low;
}

// The telephone's way to keep a voice in one byte a sample (mu-law)
const MU = 255;

export function toMuLaw(sound: Float32Array): Uint8Array {
  return Uint8Array.from(sound, (x) => Math.round(((Math.sign(x) * Math.log1p(MU * Math.min(1, Math.abs(x)))) / Math.log1p(MU) + 1) * 127.5));
}

function fromMuLaw(bytes: Uint8Array): Float32Array<ArrayBuffer> {
  const sound = new Float32Array(bytes.length);
  bytes.forEach((b, i) => {
    const y = b / 127.5 - 1;
    sound[i] = (Math.sign(y) * (Math.exp(Math.abs(y) * Math.log1p(MU)) - 1)) / MU;
  });
  return sound;
}
