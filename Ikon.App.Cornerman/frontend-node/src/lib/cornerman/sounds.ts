/** Every sound of the hall but the voices, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private noise!: AudioBuffer;
  private crowd!: { gain: GainNode; filter: BiquadFilterNode };
  private last = new Map<string, number>();

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  close() {
    void this.context?.close();
  }

  /** cheer: 0 for a hall that waits to 1 for one that stands. isQuiet: somebody is talking to their fighter. */
  hall(cheer: number, isQuiet: boolean) {
    const c = this.running('hall', 0);
    if (!c) return;
    this.crowd.gain.gain.setTargetAtTime((isQuiet ? 0.012 : 0.028) + cheer * 0.11, c.currentTime, 0.25);
    this.crowd.filter.frequency.setTargetAtTime(520 + cheer * 700, c.currentTime, 0.25);
  }

  bell(times: number) {
    const c = this.running('bell', 0.5);
    if (!c) return;
    for (let i = 0; i < times; i++) for (const [ratio, loud] of [[1, 0.2], [2.76, 0.09], [5.4, 0.04]]) this.tone('sine', 690 * ratio, 690 * ratio, 1.5 / ratio ** 0.4, loud, i * 0.24);
  }

  /** Two big bellies meet. */
  thud(power: number) {
    if (!this.running('thud', 0.05)) return;
    this.tone('sine', 150, 42, 0.32, 0.55 + power * 0.25);
    this.tone('triangle', 92 + power * 30, 230, 0.36, 0.16, 0.05);
    this.hiss(700, 0.09, 0.28);
  }

  boing(pitch = 1) {
    const c = this.running('boing', 0.1);
    if (!c) return;
    const at = c.currentTime;
    const o = c.createOscillator();
    const g = c.createGain();
    o.type = 'triangle';
    o.frequency.setValueAtTime(130 * pitch, at);
    for (let i = 0; i < 14; i++) o.frequency.linearRampToValueAtTime((130 + (i % 2 ? 150 : 40) * Math.exp(-i * 0.17) + i * 7) * pitch, at + (i + 1) * 0.036);
    g.gain.setValueAtTime(0.22, at);
    g.gain.exponentialRampToValueAtTime(0.001, at + 0.55);
    o.connect(g).connect(this.all);
    o.start(at);
    o.stop(at + 0.6);
  }

  splat() {
    if (!this.running('splat', 0.1)) return;
    this.hiss(1500, 0.16, 0.5, 300);
    this.tone('sine', 420, 90, 0.18, 0.3);
    this.hiss(500, 0.35, 0.16, 180, 0.12);
  }

  whoosh(isUp = true) {
    if (!this.running('whoosh', 0.12)) return;
    this.hiss(isUp ? 500 : 1500, 0.24, 0.16, isUp ? 1900 : 450);
  }

  /** The voice of a creature without words: a grunt, a squeak or a giggle. */
  squeak(tone: number, mood: 'effort' | 'hurt' | 'giggle' | 'happy') {
    if (!this.running(`squeak${tone}`, 0.18)) return;
    const f = 190 * tone;
    if (mood === 'effort') this.voice(f * 0.8, f * 1.5, 0.5, 0.13);
    if (mood === 'hurt') this.voice(f * 2.1, f * 0.9, 0.34, 0.16);
    if (mood === 'happy') for (const i of [0, 1]) this.voice(f * 1.4, f * 2.3, 0.2, 0.13, i * 0.2);
    if (mood === 'giggle') for (let i = 0; i < 6; i++) this.voice(f * (2.2 - i * 0.08), f * 1.7, 0.09, 0.12, i * 0.13);
  }

  dizzy() {
    if (!this.running('dizzy', 1)) return;
    for (let i = 0; i < 7; i++) this.tone('sine', 1650 + (i % 3) * 260, 1850 + (i % 3) * 260, 0.13, 0.05, 0.35 + i * 0.16);
    this.tone('triangle', 520, 110, 0.9, 0.18, 0.05);
  }

  cheer(power: number) {
    if (!this.running('cheer', 0.25)) return;
    this.hiss(900, 1.1 + power, 0.1 + power * 0.14, 1300);
    for (let i = 0; i < 4 + power * 8; i++) this.voice(300 + Math.random() * 380, 480 + Math.random() * 420, 0.5 + Math.random() * 0.4, 0.022, Math.random() * 0.4);
  }

  gasp() {
    if (!this.running('gasp', 1.2)) return;
    this.hiss(2400, 0.5, 0.05, 900);
  }

  tap() {
    if (this.running('tap', 0.02)) this.tone('sine', 620, 880, 0.07, 0.07);
  }

  /** The fighter does what was shouted. */
  yes() {
    if (!this.running('yes', 0.15)) return;
    this.tone('sine', 784, 784, 0.12, 0.09);
    this.tone('sine', 1175, 1175, 0.2, 0.09, 0.08);
  }

  no() {
    if (this.running('no', 0.3)) this.tone('triangle', 230, 170, 0.26, 0.12);
  }

  private running(name: string, every: number) {
    const c = this.context;
    if (c?.state !== 'running') return null;
    if (every > 0 && c.currentTime - (this.last.get(name) ?? -9) < every) return null;
    this.last.set(name, c.currentTime);
    return c;
  }

  private build() {
    const c = (this.context = new AudioContext());
    this.all = c.createGain();
    this.all.gain.value = 0.75;
    const press = c.createDynamicsCompressor();
    this.all.connect(press).connect(c.destination);
    this.noise = c.createBuffer(1, c.sampleRate * 2, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = c.createBiquadFilter();
    filter.type = 'bandpass';
    filter.Q.value = 0.7;
    const gain = c.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.all);
    source.start();
    this.crowd = { gain, filter };
  }

  private tone(type: OscillatorType, from: number, to: number, seconds: number, loud: number, wait = 0) {
    const c = this.context!;
    const at = c.currentTime + wait;
    const o = c.createOscillator();
    const g = c.createGain();
    o.type = type;
    o.frequency.setValueAtTime(from, at);
    o.frequency.exponentialRampToValueAtTime(to, at + seconds);
    g.gain.setValueAtTime(0.0001, at);
    g.gain.linearRampToValueAtTime(loud, at + 0.006);
    g.gain.exponentialRampToValueAtTime(0.0005, at + seconds);
    o.connect(g).connect(this.all);
    o.start(at);
    o.stop(at + seconds + 0.02);
  }

  private voice(from: number, to: number, seconds: number, loud: number, wait = 0) {
    const c = this.context!;
    const at = c.currentTime + wait;
    const o = c.createOscillator();
    o.type = 'sawtooth';
    o.frequency.setValueAtTime(from, at);
    o.frequency.exponentialRampToValueAtTime(to, at + seconds);
    const g = c.createGain();
    g.gain.setValueAtTime(0.0001, at);
    g.gain.linearRampToValueAtTime(loud, at + seconds * 0.2);
    g.gain.exponentialRampToValueAtTime(0.0005, at + seconds);
    // Two resonances of a mouth
    for (const [f, q] of [[620, 5], [1180, 7]]) {
      const mouth = c.createBiquadFilter();
      mouth.type = 'bandpass';
      mouth.frequency.value = f * (0.7 + Math.min(1.6, from / 420) * 0.4);
      mouth.Q.value = q;
      o.connect(mouth).connect(g);
    }
    g.connect(this.all);
    o.start(at);
    o.stop(at + seconds + 0.02);
  }

  private hiss(from: number, seconds: number, loud: number, to = from, wait = 0) {
    const c = this.context!;
    const at = c.currentTime + wait;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    const filter = c.createBiquadFilter();
    filter.type = 'bandpass';
    filter.Q.value = 0.9;
    filter.frequency.setValueAtTime(from, at);
    filter.frequency.exponentialRampToValueAtTime(to, at + seconds);
    const g = c.createGain();
    g.gain.setValueAtTime(0.0001, at);
    g.gain.linearRampToValueAtTime(loud, at + Math.min(0.12, seconds * 0.25));
    g.gain.exponentialRampToValueAtTime(0.0005, at + seconds);
    source.connect(filter).connect(g).connect(this.all);
    source.start(at, Math.random());
    source.stop(at + seconds + 0.02);
  }
}
