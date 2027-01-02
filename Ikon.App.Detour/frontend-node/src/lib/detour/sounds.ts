import { Under } from './city';

// Every sound is made here from noise and tones, so there are no recordings to load or to credit.

/** How each ground sounds under a tyre: tone, loudness, and how much it rattles. */
const TYRE: Record<Under, [number, number, number]> = {
  [Under.Asphalt]: [900, 0.3, 0.05],
  [Under.Cycle]: [1050, 0.26, 0.02],
  [Under.Paving]: [700, 0.32, 0.25],
  [Under.Setts]: [420, 0.55, 0.85],
  [Under.RoadSetts]: [380, 0.6, 1],
  [Under.Grass]: [260, 0.42, 0.1],
};

export class Sounds {
  private readonly context = new AudioContext();
  private readonly out = this.context.createGain();
  private readonly noise = this.makeNoise();
  private readonly wind = this.bed('lowpass', 300, 0.4);
  private readonly rush = this.bed('bandpass', 1900, 0.8);
  private readonly tyre = this.bed('bandpass', 700, 0.7);
  private readonly sea = this.bed('lowpass', 420, 0.3);
  private readonly tram = this.bed('bandpass', 210, 2.5);
  private isQuiet = false;
  private tick = 0;
  private rattle = 0;
  private nextGull = 4;

  constructor() {
    const soft = this.context.createDynamicsCompressor();
    soft.threshold.value = -16;
    this.out.gain.value = 0;
    this.out.connect(soft).connect(this.context.destination);
  }

  /** Browsers let a page make a sound only after its first touch or key. */
  wake() {
    if (this.context.state === 'running') return;
    void this.context.resume().then(() => this.quiet(this.isQuiet));
  }

  quiet(isQuiet: boolean) {
    this.isQuiet = isQuiet;
    this.out.gain.setTargetAtTime(isQuiet || document.hidden ? 0 : 0.8, this.context.currentTime, 0.25);
  }

  close() {
    void this.context.close();
  }

  private makeNoise() {
    const n = this.context.sampleRate * 3;
    const buffer = this.context.createBuffer(1, n, this.context.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < n; i++) data[i] = Math.random() * 2 - 1;
    return buffer;
  }

  private bed(type: BiquadFilterType, tone: number, q: number) {
    const source = this.context.createBufferSource();
    const filter = this.context.createBiquadFilter();
    const gain = this.context.createGain();
    source.buffer = this.noise;
    source.loop = true;
    filter.type = type;
    filter.frequency.value = tone;
    filter.Q.value = q;
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.out);
    source.start(0, Math.random() * 2);
    return { filter, gain };
  }

  /** Called on every picture with how the ride is going. */
  ride(dt: number, r: { speed: number; under: Under; inAir: boolean; pedalling: boolean; skidding: boolean; drafting: boolean; sea: number; tram: number }) {
    const t = this.context.currentTime;
    const set = (p: AudioParam, v: number, s = 0.08) => p.setTargetAtTime(v, t, s);
    const fast = Math.min(1.2, Math.abs(r.speed) / 12);
    const calm = r.drafting ? 0.45 : 1;
    const gust = 0.8 + 0.2 * Math.sin(t * 1.7) * Math.sin(t * 0.61);
    set(this.wind.gain.gain, (0.02 + fast * fast * 0.34) * calm * gust);
    set(this.wind.filter.frequency, 220 + fast * 640);
    set(this.rush.gain.gain, fast ** 3 * 0.055 * calm * gust);
    const [tone, loud, rough] = TYRE[r.under];
    const rolls = r.inAir ? 0 : 1;
    this.rattle += dt * (10 + Math.abs(r.speed) * 3.2);
    set(this.tyre.gain.gain, rolls * loud * Math.min(1, fast * 1.3) * 0.42 * (1 - rough * 0.55 * (0.5 + 0.5 * Math.sin(this.rattle * 6.28))) + (r.skidding ? 0.35 : 0), 0.012);
    set(this.tyre.filter.frequency, r.skidding ? 2100 : tone * (0.75 + fast * 0.6), 0.03);
    set(this.sea.gain.gain, r.sea * 0.16 * (0.65 + 0.35 * Math.sin(t * 0.8)), 0.4);
    set(this.tram.gain.gain, r.tram * 0.75, 0.2);

    // The free wheel ticks while nobody pedals
    if (!r.pedalling && r.speed > 1.5) {
      this.tick += dt * r.speed * 2.6;
      if (this.tick > 1) {
        this.tick %= 1;
        this.click(3300, 0.012, 0.035);
      }
    }

    this.nextGull -= dt;
    if (this.nextGull < 0) {
      this.nextGull = 5 + Math.random() * 13;
      this.gull(0.35 + r.sea * 0.65);
    }
  }

  private click(tone: number, long: number, loud: number) {
    // Until the first touch the clock stands still, and every sound would wait and then play at once
    if (this.context.state !== 'running') return;
    const t = this.context.currentTime;
    const source = this.context.createBufferSource();
    const filter = this.context.createBiquadFilter();
    const gain = this.context.createGain();
    source.buffer = this.noise;
    filter.type = 'bandpass';
    filter.frequency.value = tone;
    filter.Q.value = 2.5;
    gain.gain.setValueAtTime(loud * 5, t);
    gain.gain.exponentialRampToValueAtTime(0.0001, t + long);
    source.connect(filter).connect(gain).connect(this.out);
    source.start(t, Math.random() * 2, long + 0.02);
  }

  private tone(from: number, to: number, long: number, loud: number, type: OscillatorType = 'sine', at = 0, pan = 0) {
    if (this.context.state !== 'running') return;
    const t = this.context.currentTime + at;
    const o = this.context.createOscillator();
    const gain = this.context.createGain();
    const side = this.context.createStereoPanner();
    o.type = type;
    side.pan.value = pan;
    o.frequency.setValueAtTime(from, t);
    o.frequency.exponentialRampToValueAtTime(to, t + long);
    gain.gain.setValueAtTime(0.0001, t);
    gain.gain.exponentialRampToValueAtTime(loud, t + 0.006);
    gain.gain.exponentialRampToValueAtTime(0.0001, t + long);
    o.connect(gain).connect(side).connect(this.out);
    o.start(t);
    o.stop(t + long + 0.05);
  }

  /** A bicycle bell, each rider's a little different. */
  bell(rider: number, loud: number) {
    const base = 1750 * 2 ** (((rider * 5) % 12) / 12 - 0.35);
    for (const at of [0, 0.13]) {
      [1, 2.02, 2.76, 5.4].forEach((k, i) => this.tone(base * k, base * k * 0.998, 1.3 - i * 0.25, (0.15 / (i + 1)) * loud, 'sine', at));
    }
  }

  private gull(loud: number) {
    const pan = Math.random() * 1.6 - 0.8;
    const n = 2 + Math.floor(Math.random() * 3);
    for (let i = 0; i < n; i++) {
      const pitch = 1050 + Math.random() * 180;
      this.tone(pitch * 0.85, pitch * 1.35, 0.12, 0.016 * loud, 'sawtooth', i * 0.34, pan);
      this.tone(pitch * 1.35, pitch * 0.8, 0.26, 0.022 * loud, 'sawtooth', i * 0.34 + 0.1, pan);
    }
  }

  kerb(hard: number) {
    this.tone(130, 55, 0.13, 0.4 * hard, 'triangle');
    this.click(1500, 0.05, 0.05 * hard);
    this.click(2600, 0.09, 0.02 * hard);
  }

  hop() {
    this.tone(210, 390, 0.12, 0.07, 'triangle');
    this.click(600, 0.08, 0.03);
  }

  land(hard: number) {
    this.tone(105, 44, 0.17, 0.25 + 0.4 * hard, 'triangle');
    this.click(900, 0.06, 0.05);
  }

  /** A kerb jumped cleanly. */
  clean() {
    this.tone(660, 660, 0.12, 0.05);
    this.tone(990, 990, 0.2, 0.05, 'sine', 0.06);
  }

  wall(hard: number) {
    this.tone(95, 48, 0.2, 0.5 * hard, 'triangle');
    this.click(480, 0.14, 0.09 * hard);
  }

  found() {
    [523, 659, 784, 1047, 1319].forEach((f, i) => {
      this.tone(f, f, 1.1, 0.12, 'triangle', i * 0.085);
      this.tone(f * 2, f * 2, 0.7, 0.03, 'sine', i * 0.085);
    });
  }

  done() {
    [392, 523, 659, 784, 1047].forEach((f, i) => this.tone(f, f, 0.5, 0.11, 'triangle', i * 0.13));
    [523, 659, 784, 1047, 1319].forEach((f) => this.tone(f, f, 2.6, 0.07, 'triangle', 0.75));
  }
}
