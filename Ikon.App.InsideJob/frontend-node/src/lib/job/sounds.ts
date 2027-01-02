// Every sound is made here from noise and tones, so there are no recordings to load or to credit.

/** How each ground sounds under a shoe: tone and how hard. */
const GROUND: Record<string, [number, number]> = { wood: [420, 1], tiles: [1500, 0.8], checker: [1300, 0.8], stone: [950, 0.8], metal: [2100, 1], carpet: [240, 0.45], grass: [650, 0.4] };

// A tiptoeing bass in D minor and a few notes above it. 0 is a rest, the rest are half tones from D
const BASS = [1, 0, 0, 8, 0, 0, 6, 0, 4, 0, 0, 3, 0, 1, 0, 0, 1, 0, 0, 8, 0, 0, 9, 0, 11, 0, 9, 0, 8, 0, 0, 0];
const TUNE = [0, 0, 0, 0, 13, 0, 16, 0, 0, 0, 20, 0, 0, 19, 0, 0, 0, 0, 0, 0, 13, 0, 16, 0, 21, 0, 0, 20, 0, 0, 0, 0];

export class Sounds {
  private readonly context = new AudioContext();
  private readonly out = this.context.createGain();
  private readonly band = this.context.createGain();
  private readonly noise = this.makeNoise();
  private isQuiet = false;
  private beat = 0;
  private nextBeat = 0;
  private nextCricket = 1;

  constructor() {
    const soft = this.context.createDynamicsCompressor();
    soft.threshold.value = -18;
    this.out.gain.value = 0;
    this.out.connect(soft).connect(this.context.destination);
    this.band.gain.value = 0.5;
    this.band.connect(this.out);
  }

  /** Browsers let a page make a sound only after its first touch or key. */
  wake() {
    if (this.context.state === 'running') return;
    void this.context.resume().then(() => this.quiet(this.isQuiet));
  }

  quiet(isQuiet: boolean) {
    this.isQuiet = isQuiet;
    this.out.gain.setTargetAtTime(isQuiet || document.hidden ? 0 : 0.85, this.context.currentTime, 0.2);
  }

  close() {
    void this.context.close();
  }

  /**
   * The night goes on: crickets in the garden, and the band.
   * tension: 0 to 1, how close the sneaker is to being seen. It quickens the band. calm: the band steps back for a talk.
   */
  update(dt: number, tension: number, isOutside: boolean, calm: boolean) {
    if (this.context.state !== 'running') return;
    this.band.gain.setTargetAtTime(calm ? 0.12 : 0.42 + tension * 0.35, this.context.currentTime, 0.3);
    this.nextCricket -= dt;
    if (this.nextCricket < 0) {
      this.nextCricket = 0.7 + Math.random() * 1.6;
      const loud = isOutside ? 0.014 : 0.004;
      const pan = Math.random() * 1.6 - 0.8;
      for (let i = 0; i < 4; i++) this.tone(4300, 4200, 0.035, loud, 'sine', i * 0.055, pan);
    }
    this.nextBeat -= dt;
    if (this.nextBeat > 0) return;
    // A little swing
    this.nextBeat += (this.beat % 2 ? 0.8 : 1.2) * (0.21 - tension * 0.075);
    const i = this.beat++ % 32;
    if (BASS[i]) this.pluck(73.42 * 2 ** ((BASS[i] - 1) / 12), 0.3);
    const verse = Math.floor(this.beat / 32) % 4;
    if (TUNE[i] && verse % 2 === 1) this.pluck(146.83 * 2 ** ((TUNE[i] - 1) / 12), 0.1);
    if (i % 8 === 4) this.puff(5200, 0.035, 0.016 + tension * 0.02, this.band);
  }

  private pluck(tone: number, loud: number) {
    const t = this.context.currentTime;
    const filter = this.context.createBiquadFilter();
    const gain = this.context.createGain();
    filter.type = 'lowpass';
    filter.frequency.setValueAtTime(tone * 9, t);
    filter.frequency.exponentialRampToValueAtTime(tone * 1.5, t + 0.18);
    gain.gain.setValueAtTime(0.0001, t);
    gain.gain.exponentialRampToValueAtTime(loud, t + 0.006);
    gain.gain.exponentialRampToValueAtTime(0.0001, t + 0.42);
    filter.connect(gain).connect(this.band);
    for (const [type, k] of [['triangle', 1], ['sawtooth', 1.003]] as const) {
      const o = this.context.createOscillator();
      o.type = type;
      o.frequency.value = tone * k;
      o.connect(filter);
      o.start(t);
      o.stop(t + 0.45);
    }
  }

  /** loud: 0 to 1. A tiptoe is hardly there. */
  step(ground: string, loud: number, pan = 0) {
    const [tone, hard] = GROUND[ground] ?? GROUND.wood;
    this.puff(tone * (0.9 + Math.random() * 0.2), 0.07, loud * hard * 0.13, this.out, pan);
    if (loud > 0.3) this.tone(105, 58, 0.08, loud * hard * 0.14, 'sine', 0, pan);
  }

  /** Somebody mumbles: a few notes in the pitch of their voice. */
  mumble(who: number, letters: number, pan = 0) {
    const base = [118, 176, 232, 146][who % 4];
    for (let i = 0; i < Math.min(9, 2 + letters / 5); i++) this.tone(base * (0.9 + Math.random() * 0.35), base * (0.85 + Math.random() * 0.3), 0.085, 0.05, 'triangle', i * 0.1, pan);
  }

  door() {
    this.tone(190, 290, 0.2, 0.014, 'sawtooth');
    this.puff(700, 0.08, 0.05);
  }

  click() {
    this.puff(2600, 0.025, 0.14);
    this.tone(320, 260, 0.04, 0.06, 'square');
  }

  unlock() {
    this.puff(3100, 0.03, 0.12);
    this.tone(880, 860, 0.05, 0.05, 'square', 0.07);
    this.tone(1320, 1320, 0.16, 0.05, 'triangle', 0.13);
  }

  whistle() {
    this.tone(1250, 1750, 0.16, 0.12);
    this.tone(1750, 1320, 0.24, 0.12, 'sine', 0.17);
  }

  ding() {
    this.tone(1175, 1175, 0.9, 0.12);
    this.tone(932, 932, 1.1, 0.1, 'sine', 0.24);
  }

  /** The radio comes on. */
  squelch() {
    this.puff(1900, 0.1, 0.07);
    this.tone(1450, 1450, 0.05, 0.035, 'square', 0.1);
  }

  hm() {
    this.tone(330, 415, 0.16, 0.08, 'triangle');
  }

  seen() {
    this.tone(233, 233, 0.5, 0.15, 'sawtooth');
    this.tone(330, 330, 0.5, 0.12, 'sawtooth');
    this.tone(92, 46, 0.7, 0.4, 'triangle');
  }

  phew() {
    [440, 554, 659].forEach((f, i) => this.tone(f, f, 0.5, 0.09, 'triangle', i * 0.09));
    this.puff(900, 0.35, 0.05);
  }

  take() {
    this.tone(523, 784, 0.12, 0.1, 'triangle');
    this.tone(1047, 1047, 0.25, 0.05, 'sine', 0.08);
  }

  goal() {
    [587, 740, 880, 1175, 1480].forEach((f, i) => {
      this.tone(f, f, 1.2, 0.11, 'triangle', i * 0.08);
      this.tone(f * 2, f * 2, 0.8, 0.03, 'sine', i * 0.08);
    });
  }

  done() {
    [294, 370, 440, 587, 740, 880].forEach((f, i) => this.tone(f, f, 0.45, 0.12, 'triangle', i * 0.11));
    [587, 740, 880, 1175].forEach((f) => this.tone(f, f, 2.4, 0.07, 'triangle', 0.72));
    this.tone(2100, 2080, 0.5, 0.06, 'sine', 1.1);
    this.tone(2100, 2080, 0.7, 0.06, 'sine', 1.24);
  }

  sorry() {
    [392, 370, 349, 294].forEach((f, i) => this.tone(f, f * 0.98, 0.32, 0.11, 'triangle', i * 0.24));
  }

  private puff(tone: number, long: number, loud: number, to: AudioNode = this.out, pan = 0) {
    // Until the first touch the clock stands still, and every sound would wait and then play at once
    if (this.context.state !== 'running') return;
    const t = this.context.currentTime;
    const source = this.context.createBufferSource();
    const filter = this.context.createBiquadFilter();
    const gain = this.context.createGain();
    const side = this.context.createStereoPanner();
    source.buffer = this.noise;
    filter.type = 'bandpass';
    filter.frequency.value = tone;
    filter.Q.value = 1.6;
    side.pan.value = Math.max(-0.9, Math.min(0.9, pan));
    gain.gain.setValueAtTime(loud * 4, t);
    gain.gain.exponentialRampToValueAtTime(0.0001, t + long);
    source.connect(filter).connect(gain).connect(side).connect(to);
    source.start(t, Math.random(), long + 0.02);
  }

  private tone(from: number, to: number, long: number, loud: number, type: OscillatorType = 'sine', at = 0, pan = 0) {
    if (this.context.state !== 'running') return;
    const t = this.context.currentTime + at;
    const o = this.context.createOscillator();
    const gain = this.context.createGain();
    const side = this.context.createStereoPanner();
    o.type = type;
    side.pan.value = Math.max(-0.9, Math.min(0.9, pan));
    o.frequency.setValueAtTime(from, t);
    o.frequency.exponentialRampToValueAtTime(to, t + long);
    gain.gain.setValueAtTime(0.0001, t);
    gain.gain.exponentialRampToValueAtTime(loud, t + 0.008);
    gain.gain.exponentialRampToValueAtTime(0.0001, t + long);
    o.connect(gain).connect(side).connect(this.out);
    o.start(t);
    o.stop(t + long + 0.05);
  }

  private makeNoise() {
    const n = this.context.sampleRate * 2;
    const buffer = this.context.createBuffer(1, n, this.context.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < n; i++) data[i] = Math.random() * 2 - 1;
    return buffer;
  }
}
