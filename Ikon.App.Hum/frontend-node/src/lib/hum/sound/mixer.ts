import { BASS, CHORDS, DRUMS, HORN, REED } from '../players';
import type { Bank } from './bank';

// How loud each instrument is beside the others, and how much of the room it gets. Found by measuring each player alone in every style.
const LOUDNESS: Record<string, number> = {
  kit: 0.58, bass: 0.95, deep: 0.62, guitar: 0.44, piano: 0.6, epiano: 0.54, banjo: 0.4, vibes: 0.42, marimba: 0.55, kalimba: 0.95, bells: 0.3, trumpet: 0.62, sax: 0.62, clarinet: 0.66, flute: 0.62,
};
const ROOM: Record<number, number> = { [DRUMS]: 0.1, [BASS]: 0.03, [CHORDS]: 0.2, [HORN]: 0.26, [REED]: 0.3 };
const SIDE: Record<number, number> = { [DRUMS]: 0, [BASS]: -0.08, [CHORDS]: 0.34, [HORN]: -0.24, [REED]: 0.2 };
/** The player who has the tune comes to the front. */
const FRONT = 1.22;
const HELD = new Set(['trumpet', 'sax', 'clarinet', 'flute']);
const DARK = new Set(['trumpet', 'sax', 'piano', 'guitar', 'epiano']);
const HATS = new Set([4, 5, 6, 7]);

export interface Playing {
  startsAt: number;
  endsAt: number;
  stop: (at: number, seconds?: number) => void;
}

/** The mixing desk: a channel for each player, a room, and a limiter at the end. Works live and for a download alike. */
export class Mixer {
  readonly out: GainNode;
  private readonly channels: GainNode[];
  private readonly duck: GainNode[];
  private openHat: Playing | null = null;

  constructor(readonly context: BaseAudioContext, private readonly bank: Bank) {
    const c = context;
    this.out = c.createGain();
    const low = c.createBiquadFilter();
    low.type = 'highpass';
    low.frequency.value = 32;
    const glue = c.createDynamicsCompressor();
    [glue.threshold.value, glue.knee.value, glue.ratio.value, glue.attack.value, glue.release.value] = [-20, 14, 2.2, 0.012, 0.2];
    const level = c.createGain();
    level.gain.value = 0.98;
    this.out.connect(low).connect(glue).connect(level).connect(ceiling(c)).connect(c.destination);

    const room = c.createConvolver();
    room.buffer = makeRoom(c);
    const roomTone = c.createBiquadFilter();
    roomTone.type = 'highpass';
    roomTone.frequency.value = 220;
    roomTone.connect(room).connect(this.out);

    this.duck = [];
    this.channels = [DRUMS, BASS, CHORDS, HORN, REED].map((player) => {
      const channel = c.createGain();
      const duck = c.createGain();
      const side = c.createStereoPanner();
      side.pan.value = SIDE[player];
      const send = c.createGain();
      send.gain.value = ROOM[player];
      channel.connect(duck).connect(side).connect(this.out);
      side.connect(send).connect(roomTone);
      this.duck.push(duck);
      return channel;
    });
  }

  /** Turns single players down, for example while somebody hums. */
  setLevels(levels: number[], seconds: number) {
    this.duck.forEach((d, i) => d.gain.setTargetAtTime(levels[i], this.context.currentTime, seconds / 3));
  }

  /** Plays one note. at and long are in seconds of the audio context. */
  play(sound: string, player: number, pitch: number, at: number, long: number, loud: number, isFront = false): Playing | null {
    const slice = this.bank.find(sound, pitch);
    if (!slice) return null;
    const c = this.context;
    const isDrum = sound === 'kit';
    const rate = isDrum ? 1 : 2 ** ((pitch - slice.pitch) / 12);
    const lag = slice.lag / rate;
    const start = Math.max(c.currentTime, at - lag);
    // What is already late is joined on the way
    const skipped = Math.max(0, start - (at - lag)) * rate;
    if (skipped > slice.long * 0.5) return null;

    const gain = c.createGain();
    const peak = LOUDNESS[sound] * loud ** 1.35 * (isFront ? FRONT : 1);
    const isHeld = HELD.has(sound);
    gain.gain.setValueAtTime(0, start);
    gain.gain.linearRampToValueAtTime(peak, start + (isHeld ? 0.018 : 0.002));

    let last: AudioNode = gain;
    if (DARK.has(sound)) {
      // Softer notes are darker, as on the real instrument
      const tone = c.createBiquadFilter();
      tone.type = 'lowpass';
      tone.frequency.value = 1400 + 11000 * loud * loud;
      gain.connect(tone);
      last = tone;
    }
    last.connect(this.channels[player]);

    const end = isDrum ? start + slice.long : at + long;
    const release = isDrum ? 0.02 : isHeld ? 0.09 : player === BASS ? 0.07 : 0.22;
    const sources = isHeld ? this.hold(slice, rate, start, skipped, end + release * 2, gain) : [this.source(slice, rate, start, slice.start + skipped, slice.long - skipped, gain)];
    const natural = isHeld ? Infinity : start + (slice.long - skipped) / rate;
    const finish = Math.min(natural, end + release * 4);
    if (!isDrum && end < natural) gain.gain.setTargetAtTime(0, Math.max(end, start + 0.03), release);
    sources.forEach((s) => s.stop(finish));

    const playing: Playing = {
      startsAt: start,
      endsAt: finish,
      stop: (when, seconds = 0.05) => {
        const t = Math.max(when, c.currentTime);
        if (t <= start) gain.disconnect();
        else gain.gain.setTargetAtTime(0, t, seconds / 3);
        sources.forEach((s) => s.stop(Math.max(t, start) + seconds * 2));
      },
    };
    if (isDrum && HATS.has(pitch)) {
      // The two hats are one instrument: closing them ends the open sound
      if (this.openHat && this.openHat.startsAt < start && this.openHat.endsAt > start) this.openHat.stop(start, 0.03);
      this.openHat = pitch === 6 ? playing : null;
    }
    return playing;
  }

  private source(slice: { buffer: AudioBuffer }, rate: number, at: number, from: number, long: number, to: AudioNode) {
    const source = this.context.createBufferSource();
    source.buffer = slice.buffer;
    source.playbackRate.value = rate;
    source.connect(to);
    source.start(at, from, long);
    return source;
  }

  /** A breath can be longer than the recording. Then its middle is laid under its end again and again. */
  private hold(slice: { buffer: AudioBuffer; start: number; long: number }, rate: number, at: number, skipped: number, end: number, to: AudioNode) {
    const blend = 0.35;
    const sources: AudioBufferSourceNode[] = [];
    let begin = at;
    let from = skipped;
    for (;;) {
      const usable = (slice.long - 0.3 - from) / rate;
      const isLast = begin + usable >= end;
      const fade = this.context.createGain();
      fade.connect(to);
      if (sources.length) {
        fade.gain.setValueAtTime(0, begin);
        fade.gain.linearRampToValueAtTime(1, begin + blend);
      }
      sources.push(this.source(slice, rate, begin, slice.start + from, slice.long - from, fade));
      if (isLast || sources.length > 8) return sources;
      const next = begin + usable - blend;
      fade.gain.setValueAtTime(1, next);
      fade.gain.linearRampToValueAtTime(0, next + blend);
      begin = next;
      from = slice.long * 0.35;
    }
  }
}

/** Nothing gets louder than this, and what comes near is rounded off gently. */
function ceiling(c: BaseAudioContext) {
  const shaper = c.createWaveShaper();
  const curve = new Float32Array(4097);
  const top = 0.86;
  const knee = 0.6;
  for (let i = 0; i < curve.length; i++) {
    const x = (i / (curve.length - 1)) * 2 - 1;
    const loud = Math.abs(x);
    curve[i] = Math.sign(x) * (loud < knee ? loud : knee + (top - knee) * Math.tanh((loud - knee) / (top - knee)));
  }
  shaper.curve = curve;
  shaper.oversample = '2x';
  return shaper;
}

/** A small wooden hall, calculated: a few early echoes and a tail that loses its brightness. */
function makeRoom(c: BaseAudioContext) {
  const long = 1.5;
  const buffer = c.createBuffer(2, Math.floor(long * c.sampleRate), c.sampleRate);
  let seed = 7;
  const noise = () => {
    seed = (seed * 16807) % 2147483647;
    return (seed / 2147483647) * 2 - 1;
  };
  for (let side = 0; side < 2; side++) {
    const data = buffer.getChannelData(side);
    let dull = 0;
    for (let i = 0; i < data.length; i++) {
      const t = i / c.sampleRate;
      const bright = 0.55 * Math.exp(-t * 2.4) + 0.04;
      dull += bright * (noise() - dull);
      data[i] = t < 0.012 ? 0 : dull * Math.exp(-t * 4.4) * 0.42 * Math.min(1, (t - 0.012) / 0.02);
    }
    for (const [at, loud] of [[0.013, 0.5], [0.019, -0.4], [0.027, 0.36], [0.037, -0.28], [0.051, 0.2]]) data[Math.floor((at + side * 0.0017) * c.sampleRate)] += loud * 0.5;
  }
  return buffer;
}
