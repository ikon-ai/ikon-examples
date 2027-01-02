/**
 * The station's music. Nothing is recorded: every page builds the same notes from the track's numbers and the server's clock,
 * so everybody hears the same bar at the same moment.
 */
export interface TrackSpec {
  seed: number;
  bpm: number;
  key: number;
  mood: number;
  /** When the track began, in milliseconds of the server's clock. */
  began: number;
}

interface Note {
  /** Where in the bar it starts, in sixteenths. */
  step: number;
  voice: 'keys' | 'bass' | 'bell' | 'hat' | 'brush' | 'kick';
  midi: number;
  /** Length in sixteenths. */
  length: number;
  loudness: number;
}

/** Chords as semitones above the track's key, and their kind: 0 major seventh, 1 minor seventh, 2 seventh, 3 open. */
const PROGRESSIONS: number[][][][] = [
  [[[0, 0], [9, 1], [2, 1], [7, 2]], [[2, 1], [7, 2], [0, 0], [5, 0]]],
  [[[0, 1], [5, 1], [10, 2], [3, 0]], [[0, 1], [8, 0], [3, 0], [10, 2]]],
  [[[0, 0], [2, 1], [7, 2], [0, 0]], [[0, 0], [4, 1], [5, 0], [7, 2]]],
  [[[0, 3], [5, 3], [9, 1], [7, 3]], [[0, 0], [5, 0], [0, 3], [7, 3]]],
];
const TONES = [[0, 4, 7, 11], [0, 3, 7, 10], [0, 4, 7, 10], [0, 2, 7, 9]];
const SCALES = [[0, 2, 4, 7, 9], [0, 3, 5, 7, 10], [0, 2, 4, 7, 10], [0, 2, 5, 7, 9]];
const STEPS = 16;

function random(seed: number) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const pitch = (midi: number) => 440 * 2 ** ((midi - 69) / 12);

/** The notes of one bar of a track. The same numbers always give the same notes. */
export function barOf(track: TrackSpec, bar: number): Note[] {
  const mood = ((track.mood % 4) + 4) % 4;
  const whole = random(track.seed);
  const progression = PROGRESSIONS[mood][Math.floor(whole() * PROGRESSIONS[mood].length)];
  const [degree, kind] = progression[bar % progression.length];
  const next = random((track.seed ^ Math.imul(bar + 1, 0x9e3779b1)) >>> 0);
  const root = 48 + ((track.key + degree) % 12);
  const notes: Note[] = [];
  const swing = mood === 0 ? 0.5 : 0;

  // The chord, low and soft, and again off the beat now and then
  TONES[kind].forEach((tone, i) => notes.push({ step: i * 0.12, voice: 'keys', midi: root + 12 + tone, length: mood === 3 ? 15 : 9, loudness: mood === 3 ? 0.9 : 0.6 }));
  if (mood !== 3 && next() < 0.6) {
    const at = next() < 0.5 ? 10 + swing : 6 + swing;
    TONES[kind].slice(1).forEach((tone) => notes.push({ step: at, voice: 'keys', midi: root + 12 + tone, length: 3, loudness: 0.3 }));
  }

  notes.push({ step: 0, voice: 'bass', midi: root - 12, length: mood === 3 ? 14 : 6, loudness: 0.9 });
  if (mood !== 3) {
    notes.push({ step: mood === 2 ? 6 : 8, voice: 'bass', midi: root - 12 + (next() < 0.5 ? 7 : 0), length: 4, loudness: 0.7 });
    if (next() < 0.4) notes.push({ step: 14 + swing, voice: 'bass', midi: root - 13 + Math.floor(next() * 3), length: 2, loudness: 0.5 });
  }

  // A few notes of a tune that wanders, and rests every fourth bar
  const scale = SCALES[kind];
  let at = Math.floor(next() * scale.length);
  const rests = bar % 4 === 3;
  for (let step = 0; step < STEPS; step += 2) {
    if (next() > (rests ? 0.12 : mood === 3 ? 0.22 : 0.4)) continue;
    at = Math.max(0, Math.min(scale.length * 2 - 1, at + Math.floor(next() * 5) - 2));
    const midi = root + 24 + scale[at % scale.length] + 12 * Math.floor(at / scale.length);
    notes.push({ step: step + (step % 4 === 2 ? swing : 0), voice: 'bell', midi, length: 4, loudness: 0.35 + next() * 0.25 });
  }

  if (mood === 0 || mood === 2) {
    for (let step = 0; step < STEPS; step += 2) notes.push({ step: step + (step % 4 === 2 ? swing : 0), voice: 'hat', midi: 0, length: 1, loudness: step % 4 === 0 ? 0.5 : 0.3 });
    notes.push({ step: 4, voice: 'brush', midi: 0, length: 2, loudness: 0.5 }, { step: 12, voice: 'brush', midi: 0, length: 2, loudness: 0.5 });
    notes.push({ step: 0, voice: 'kick', midi: 0, length: 2, loudness: 0.8 });
    if (mood === 2) notes.push({ step: 6, voice: 'kick', midi: 0, length: 2, loudness: 0.5 }, { step: 10, voice: 'kick', midi: 0, length: 2, loudness: 0.6 });
    else if (next() < 0.5) notes.push({ step: 10 + swing, voice: 'kick', midi: 0, length: 2, loudness: 0.5 });
  } else if (mood === 1) {
    notes.push({ step: 0, voice: 'kick', midi: 0, length: 2, loudness: 0.6 }, { step: 8, voice: 'hat', midi: 0, length: 1, loudness: 0.25 }, { step: 12, voice: 'brush', midi: 0, length: 2, loudness: 0.3 });
  }
  return notes;
}

export class Music {
  private context: AudioContext | null = null;
  private mix!: GainNode;
  private level!: GainNode;
  private out!: GainNode;
  private echo!: DelayNode;
  private noise!: AudioBuffer;
  private meter!: AnalyserNode;
  private samples = new Float32Array(1024);
  private timer: ReturnType<typeof setInterval> | null = null;
  private track: TrackSpec | null = null;
  private nextStep = 0;
  private isOn = false;
  private wanted = 1;
  private cached: { track: TrackSpec; bar: number; notes: Note[] } | null = null;

  /** How far the server's clock is ahead of this device's, in milliseconds. */
  offset = 0;

  /** A browser lets a page be heard only after a press or a key, so this is called from one. */
  unlock() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  close() {
    if (this.timer) clearInterval(this.timer);
    void this.context?.close();
    this.context = null;
  }

  turn(isOn: boolean) {
    this.isOn = isOn;
    if (!this.context) return;
    if (isOn && this.context.state === 'suspended') void this.context.resume();
    this.out.gain.setTargetAtTime(isOn ? 0.9 : 0, this.context.currentTime, 0.25);
    if (isOn && this.track) this.seek();
  }

  /** 1 for music alone, less under the host's voice. */
  setLevel(level: number) {
    this.wanted = level;
    this.level?.gain.setTargetAtTime(level, this.context!.currentTime, level < this.level.gain.value ? 0.12 : 0.6);
  }

  play(track: TrackSpec) {
    const isNew = !this.track || this.track.seed !== track.seed || this.track.began !== track.began;
    this.track = track;
    if (isNew) this.seek();
  }

  /** How loud the music is right now, 0 to 1, for the needle. */
  loudness() {
    if (!this.context || !this.isOn || this.context.state !== 'running') return 0;
    this.meter.getFloatTimeDomainData(this.samples);
    let sum = 0;
    for (const sample of this.samples) sum += sample * sample;
    return Math.min(1, Math.sqrt(sum / this.samples.length) * 7);
  }

  private stepSeconds() {
    return 60 / this.track!.bpm / 4;
  }

  /** The next sixteenth that has not sounded yet. */
  private seek() {
    if (!this.track) return;
    const passed = (Date.now() + this.offset - this.track.began) / 1000;
    this.nextStep = Math.max(0, Math.ceil(passed / this.stepSeconds()));
  }

  private build() {
    const context = new AudioContext();
    this.context = context;
    this.mix = context.createGain();
    this.level = context.createGain();
    this.level.gain.value = this.wanted;
    this.out = context.createGain();
    this.out.gain.value = this.isOn ? 0.9 : 0;
    const warmth = context.createBiquadFilter();
    warmth.type = 'lowpass';
    warmth.frequency.value = 5200;
    const press = context.createDynamicsCompressor();
    this.meter = context.createAnalyser();
    this.meter.fftSize = 1024;
    this.mix.connect(warmth).connect(this.level).connect(press).connect(this.out).connect(context.destination);

    // The meter listens before the fader, as a studio's does: it shows the music also while it is turned down under a voice
    warmth.connect(this.meter);

    this.echo = context.createDelay(1.5);
    this.echo.delayTime.value = 0.42;
    const back = context.createGain();
    back.gain.value = 0.32;
    const dull = context.createBiquadFilter();
    dull.type = 'lowpass';
    dull.frequency.value = 2200;
    this.echo.connect(dull).connect(back).connect(this.echo);
    back.connect(this.mix);

    this.noise = context.createBuffer(1, context.sampleRate * 2, context.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;

    // The hiss of an old tape, under everything
    const hiss = context.createBufferSource();
    hiss.buffer = this.noise;
    hiss.loop = true;
    const band = context.createBiquadFilter();
    band.type = 'bandpass';
    band.frequency.value = 3200;
    band.Q.value = 0.4;
    const quiet = context.createGain();
    quiet.gain.value = 0.012;
    hiss.connect(band).connect(quiet).connect(this.mix);
    hiss.start();

    this.timer = setInterval(() => this.schedule(), 80);
  }

  private schedule() {
    const context = this.context;
    const track = this.track;
    if (!context || !track || !this.isOn || context.state !== 'running') return;
    const step = this.stepSeconds();
    const sinceBegan = (Date.now() + this.offset - track.began) / 1000;

    // A page that was asleep does not play what it missed
    if (this.nextStep * step < sinceBegan - 0.05) this.seek();

    while (this.nextStep * step < sinceBegan + 0.4) {
      const bar = Math.floor(this.nextStep / STEPS);
      const inBar = this.nextStep % STEPS;
      if (this.cached?.track !== track || this.cached.bar !== bar) this.cached = { track, bar, notes: barOf(track, bar) };
      for (const note of this.cached.notes) {
        if (Math.floor(note.step) !== inBar) continue;
        const at = context.currentTime + Math.max(0, (bar * STEPS + note.step) * step - sinceBegan);
        this.sound(note, at, note.length * step);
      }
      this.nextStep++;
    }
  }

  private sound(note: Note, at: number, length: number) {
    switch (note.voice) {
      case 'keys':
        this.tone('sine', pitch(note.midi), at, length, 0.085 * note.loudness, 0.03, false);
        this.tone('triangle', pitch(note.midi) * 2.003, at, length * 0.6, 0.02 * note.loudness, 0.01, false);
        break;
      case 'bass':
        this.tone('sine', pitch(note.midi), at, length, 0.3 * note.loudness, 0.02, false);
        this.tone('triangle', pitch(note.midi), at, length * 0.7, 0.07 * note.loudness, 0.02, false);
        break;
      case 'bell':
        this.tone('sine', pitch(note.midi), at, 1.4, 0.09 * note.loudness, 0.005, true);
        this.tone('sine', pitch(note.midi) * 4, at, 0.25, 0.018 * note.loudness, 0.002, true);
        break;
      case 'hat':
        this.hiss(at, 7500, 'highpass', 0.05, 0.05 * note.loudness);
        break;
      case 'brush':
        this.hiss(at, 2400, 'bandpass', 0.16, 0.07 * note.loudness);
        break;
      default:
        this.thump(at, 0.32 * note.loudness);
    }
  }

  private tone(type: OscillatorType, frequency: number, at: number, length: number, loudness: number, attack: number, hasEcho: boolean) {
    const context = this.context!;
    const oscillator = context.createOscillator();
    oscillator.type = type;
    oscillator.frequency.value = frequency;
    const gain = context.createGain();
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(loudness, at + attack);
    gain.gain.exponentialRampToValueAtTime(Math.max(0.0001, loudness * 0.45), at + Math.min(0.4, length * 0.5));
    gain.gain.exponentialRampToValueAtTime(0.0001, at + length);
    oscillator.connect(gain).connect(this.mix);
    if (hasEcho) gain.connect(this.echo);
    oscillator.start(at);
    oscillator.stop(at + length + 0.05);
  }

  private hiss(at: number, frequency: number, type: BiquadFilterType, length: number, loudness: number) {
    const context = this.context!;
    const source = context.createBufferSource();
    source.buffer = this.noise;
    const filter = context.createBiquadFilter();
    filter.type = type;
    filter.frequency.value = frequency;
    const gain = context.createGain();
    gain.gain.setValueAtTime(loudness, at);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + length);
    source.connect(filter).connect(gain).connect(this.mix);
    source.start(at, Math.random());
    source.stop(at + length + 0.02);
  }

  private thump(at: number, loudness: number) {
    const context = this.context!;
    const oscillator = context.createOscillator();
    oscillator.frequency.setValueAtTime(105, at);
    oscillator.frequency.exponentialRampToValueAtTime(42, at + 0.16);
    const gain = context.createGain();
    gain.gain.setValueAtTime(loudness, at);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + 0.22);
    oscillator.connect(gain).connect(this.mix);
    oscillator.start(at);
    oscillator.stop(at + 0.25);
  }
}
