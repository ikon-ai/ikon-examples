import * as K from './kit';

/** Half tones above the lowest A of the tune, for the bass and for the plucked strings over it. */
const BASS = [0, 7, 0, 7, 5, 0, 7, 7, 0, 7, 3, 10, 5, 7, 0, 0];
const TUNE = [12, -1, 15, 16, -1, 19, -1, 15, 17, -1, 20, 17, -1, 19, 14, -1, 12, 15, -1, 19, 24, -1, 22, 19, 17, 20, 19, 14, 12, -1, 12, -1];
const BEAT = 60 / 152;

/** Every sound of the arena but his voice, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private band!: GainNode;
  private noise!: AudioBuffer;
  private hiss!: { filter: BiquadFilterNode; gain: GainNode };
  private nextBeat = 0;
  private beat = 0;
  private isMuted = false;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  mute(isMuted: boolean) {
    this.isMuted = isMuted;
    if (this.context) this.all.gain.setTargetAtTime(isMuted ? 0 : 0.75, this.context.currentTime, 0.05);
  }

  /** Called in every frame. heat: 0 while he preens to 1 near the end. isSpeaking: he talks, so the band is quiet. spray: how near the jet is, 0 to 1. */
  play(isOn: boolean, heat: number, isSpeaking: boolean, spray: number) {
    const c = this.running;
    if (!c) return;
    this.band.gain.setTargetAtTime(isSpeaking ? 0.12 : isOn ? 0.42 : 0.22, c.currentTime, 0.2);
    this.hiss.gain.gain.setTargetAtTime(spray * 0.3, c.currentTime, 0.05);
    const beat = BEAT * (isOn ? 1 - heat * 0.16 : 1.5);
    if (this.nextBeat < c.currentTime) this.nextBeat = c.currentTime + 0.05;
    while (this.nextBeat < c.currentTime + 0.12) {
      const at = this.nextBeat;
      const i = this.beat++;
      this.note(55 * 2 ** (BASS[(i >> 1) % 16] / 12), 0.5, 0.3, at, 'triangle', this.band);
      if (isOn && i % 2 === 1) this.puff(at, 0.12, 5200, 0.05, this.band);
      const tone = TUNE[i % 32];
      if (tone >= 0 && (isOn || i % 4 === 0)) this.note(220 * 2 ** (tone / 12), 0.2, 0.22, at, 'square', this.band, 1500);
      this.nextBeat += beat;
    }
  }

  toss() {
    this.sweep(520, 980, 0.09, 0.1);
    this.puff(0, 0.1, 2600, 0.09);
  }

  dodge() {
    this.puff(0, 0.3, 1500, 0.2);
    this.sweep(300, 620, 0.16, 0.08);
  }

  splat(near: number, isStrong: boolean) {
    this.puff(0, (isStrong ? 0.6 : 0.38) * near, 900 + Math.random() * 500, 0.1);
    this.sweep(isStrong ? 420 : 300, 90, 0.12, 0.3 * near, 'sine');
  }

  /** Something slipped past. */
  close() {
    this.note(1567, 0.16, 0.4);
    this.note(2349, 0.1, 0.5, 0.05);
  }

  flung() {
    this.sweep(980, 170, 0.75, 0.22, 'sine');
    this.puff(0, 0.5, 700, 0.14);
  }

  help() {
    [659, 880, 1318].forEach((tone, i) => this.note(tone, 0.16, 0.35, i * 0.06));
  }

  bounce() {
    this.sweep(150, 520, 0.3, 0.3, 'sine');
  }

  ready() {
    [784, 1175, 1568].forEach((tone, i) => this.note(tone, 0.13, 0.5, i * 0.08));
  }

  yank() {
    this.sweep(260, 760, 0.14, 0.3, 'sawtooth');
    this.puff(0, 0.4, 1800, 0.08);
  }

  sentBack() {
    this.note(2093, 0.2, 0.7);
    this.note(3136, 0.12, 0.8, 0.03);
  }

  /** What each attack sounds like while it is coming, so that it can be told apart with closed eyes. seconds: until it strikes. */
  warn(kind: number, seconds: number, near: number) {
    const loud = 0.1 + 0.16 * near;
    if (kind === K.SLAP) this.sweep(180, 420, seconds, loud, 'triangle');
    else if (kind === K.SWEEP) this.sweep(420, 210, seconds, loud, 'triangle');
    else if (kind === K.STOMP) this.sweep(70, 260, seconds, loud * 1.8, 'sine');
    else if (kind === K.COMB) [0, 0.1, 0.2, 0.3].forEach((after, i) => this.note(520 + i * 90, loud, 0.12, after, 'square'));
    else if (kind === K.PERFUME) [0, 0.22, 0.44].forEach((after) => this.puff(after, loud * 1.4, 3400, 0.1));
    else if (kind === K.MIRROR) [1568, 1976, 2637].forEach((tone, i) => this.note(tone, loud * 0.7, 0.7, i * 0.07));
    else if (kind === K.SPRAY) [0, 0.13, 0.26, 0.39].forEach((after) => this.puff(after, loud * 1.2, 5200, 0.05));
    else if (kind === K.FLOP) this.sweep(140, 900, seconds, loud * 1.2, 'sine');
    else if (kind === K.CURLERS) [0, 0.09, 0.18, 0.27, 0.36, 0.45].forEach((after, i) => this.note(880 - (i % 2) * 220, loud * 0.8, 0.09, after, 'triangle'));
  }

  strike(kind: number, near: number) {
    const big = kind === K.FLOP || kind === K.STOMP ? 1 : kind === K.SLAP ? 0.75 : 0.25;
    this.sweep(big > 0.9 ? 130 : 170, 34, 0.32, 0.9 * big * (0.3 + 0.7 * near), 'sine');
    this.puff(0, 0.7 * big * (0.3 + 0.7 * near), big > 0.9 ? 420 : 900, 0.16);
  }

  began() {
    [196, 196, 311].forEach((tone, i) => this.note(tone, 0.4, i === 2 ? 0.9 : 0.2, i * 0.17, 'sawtooth', this.all, 1400));
  }

  won() {
    [523, 659, 784, 1046, 784, 1046, 1318].forEach((tone, i) => this.note(tone, 0.24, i === 6 ? 1.4 : 0.26, i * 0.13, 'triangle'));
  }

  lost() {
    [392, 370, 349, 330].forEach((tone, i) => this.sweep(tone * 1.02, tone * (i === 3 ? 0.82 : 0.98), i === 3 ? 1 : 0.32, 0.22, 'sawtooth', i * 0.36));
  }

  end() {
    void this.context?.close();
  }

  private get running() {
    return this.context?.state === 'running' && !this.isMuted ? this.context : null;
  }

  /** after: seconds from now, or a time of the audio clock when it is later than now. */
  private when(c: AudioContext, after: number) {
    return after > 0 && after >= c.currentTime - 0.01 ? after : c.currentTime + after;
  }

  private note(tone: number, loud: number, long: number, after = 0, type: OscillatorType = 'triangle', to: AudioNode = this.all, dull = 0) {
    const c = this.running;
    if (!c) return;
    const start = this.when(c, after);
    const one = c.createOscillator();
    const gain = c.createGain();
    one.type = type;
    one.frequency.value = tone;
    gain.gain.setValueAtTime(0.0001, start);
    gain.gain.exponentialRampToValueAtTime(loud, start + 0.008);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + long);
    let from: AudioNode = one;
    if (dull > 0) {
      const filter = c.createBiquadFilter();
      filter.type = 'lowpass';
      filter.frequency.value = dull;
      from = one.connect(filter);
    }
    from.connect(gain).connect(to);
    one.start(start);
    one.stop(start + long + 0.05);
  }

  private sweep(from: number, to: number, long: number, loud: number, type: OscillatorType = 'triangle', after = 0) {
    const c = this.running;
    if (!c) return;
    const start = c.currentTime + after;
    const one = c.createOscillator();
    const gain = c.createGain();
    one.type = type;
    one.frequency.setValueAtTime(from, start);
    one.frequency.exponentialRampToValueAtTime(to, start + long);
    gain.gain.setValueAtTime(0.0001, start);
    gain.gain.exponentialRampToValueAtTime(loud, start + Math.min(0.02, long / 4));
    gain.gain.setValueAtTime(loud, start + long * 0.6);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + long + 0.04);
    one.connect(gain).connect(this.all);
    one.start(start);
    one.stop(start + long + 0.08);
  }

  private puff(after: number, loud: number, tone: number, long: number, to: AudioNode = this.all) {
    const c = this.running;
    if (!c) return;
    const start = this.when(c, after);
    const source = c.createBufferSource();
    source.buffer = this.noise;
    const filter = c.createBiquadFilter();
    filter.type = 'bandpass';
    filter.Q.value = 0.7;
    filter.frequency.setValueAtTime(tone, start);
    filter.frequency.exponentialRampToValueAtTime(tone * 0.4, start + long);
    const gain = c.createGain();
    gain.gain.setValueAtTime(loud, start);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + long);
    source.connect(filter).connect(gain).connect(to);
    source.start(start, Math.random() * 1.5, long + 0.05);
  }

  private build() {
    const c = new AudioContext();
    this.context = c;
    this.noise = c.createBuffer(1, c.sampleRate * 2, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    this.all = c.createGain();
    this.all.gain.value = this.isMuted ? 0 : 0.75;
    this.all.connect(c.createDynamicsCompressor()).connect(c.destination);
    this.band = c.createGain();
    this.band.gain.value = 0;
    this.band.connect(this.all);
    const source = c.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = c.createBiquadFilter();
    filter.type = 'highpass';
    filter.frequency.value = 3200;
    const gain = c.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.all);
    source.start();
    this.hiss = { filter, gain };
  }
}
