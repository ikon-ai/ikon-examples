/** Every sound of the mountain, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private far!: BiquadFilterNode;
  private wind!: Voice;
  private howl!: Voice;
  private carve!: Voice;
  private noise!: AudioBuffer;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  /** v: metres a second. edge: 0 to 1. slow: 1, or less in a big jump. */
  ride(v: number, edge: number, isAir: boolean, slow: number, isFallen: boolean, loud: number) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const fast = Math.min(1, v / 34);
    const soft = (node: AudioParam, to: number, seconds = 0.08) => node.setTargetAtTime(to, c.currentTime, seconds);
    soft(this.wind.gain, loud * (0.03 + 0.3 * fast * fast + (isAir ? 0.07 : 0)));
    soft(this.wind.filter.frequency, 260 + 1500 * fast + (isAir ? 300 : 0));
    soft(this.howl.gain, loud * 0.07 * fast * fast);
    soft(this.howl.filter.frequency, 500 + 900 * fast + 80 * Math.sin(c.currentTime * 1.7), 0.2);
    const cut = isAir ? 0 : loud * Math.min(0.5, (0.05 + 0.55 * edge * edge) * fast * 1.7 + (isFallen ? 0.2 : 0));
    soft(this.carve.gain, cut, 0.035);
    soft(this.carve.filter.frequency, 900 + 2300 * edge * fast + 500 * fast, 0.04);
    // The world goes quiet and deep while time runs slowly
    soft(this.far.frequency, slow > 0.96 ? 16000 : 500 + 9000 * (slow - 0.5), 0.06);
  }

  gate(streak: number) {
    const tone = 523.25 * 2 ** ([0, 2, 4, 7, 9, 12, 14, 16][Math.min(7, streak)] / 12);
    this.ring(tone, 0.12, 0.5);
    this.ring(tone * 2, 0.05, 0.35, 0.03);
  }

  miss() {
    this.ring(196, 0.05, 0.18);
  }

  count(isGo: boolean) {
    this.ring(isGo ? 1046.5 : 523.25, 0.16, isGo ? 0.7 : 0.18);
    if (isGo) this.ring(1568, 0.07, 0.6, 0.02);
  }

  finish() {
    [523.25, 659.26, 783.99, 1046.5].forEach((f, i) => this.ring(f, 0.11, 1.1, i * 0.09));
  }

  jump() {
    this.puff(0.14, 700, 2200, 0.22);
  }

  land(power: number) {
    this.puff(0.25 + 0.3 * power, 900, 220, 0.4);
    const c = this.context;
    if (c?.state !== 'running') return;
    const thump = c.createOscillator();
    const gain = c.createGain();
    thump.frequency.setValueAtTime(110, c.currentTime);
    thump.frequency.exponentialRampToValueAtTime(42, c.currentTime + 0.18);
    gain.gain.setValueAtTime(0.35 * (0.4 + power), c.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + 0.25);
    thump.connect(gain).connect(this.all);
    thump.start();
    thump.stop(c.currentTime + 0.3);
  }

  close() {
    void this.context?.close();
  }

  private build() {
    const c = new AudioContext();
    this.context = c;
    this.noise = c.createBuffer(1, c.sampleRate * 3, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    const press = c.createDynamicsCompressor();
    this.all = c.createGain();
    this.all.gain.value = 0.85;
    this.far = c.createBiquadFilter();
    this.far.type = 'lowpass';
    this.far.frequency.value = 16000;
    this.far.connect(this.all);
    this.all.connect(press).connect(c.destination);
    this.wind = this.voice('lowpass', 0.6);
    this.howl = this.voice('bandpass', 7);
    this.carve = this.voice('bandpass', 0.7);
  }

  private voice(type: BiquadFilterType, q: number): Voice {
    const c = this.context!;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = c.createBiquadFilter();
    filter.type = type;
    filter.Q.value = q;
    const gain = c.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.far);
    source.start(0, Math.random() * 2);
    return { filter, gain: gain.gain };
  }

  private ring(tone: number, loud: number, long: number, after = 0) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const start = c.currentTime + after;
    const bell = c.createOscillator();
    const gain = c.createGain();
    bell.type = 'triangle';
    bell.frequency.value = tone;
    gain.gain.setValueAtTime(0.0001, start);
    gain.gain.exponentialRampToValueAtTime(loud, start + 0.008);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + long);
    bell.connect(gain).connect(this.all);
    bell.start(start);
    bell.stop(start + long + 0.05);
  }

  private puff(loud: number, from: number, to: number, long: number) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    const filter = c.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.setValueAtTime(from, c.currentTime);
    filter.frequency.exponentialRampToValueAtTime(to, c.currentTime + long);
    const gain = c.createGain();
    gain.gain.setValueAtTime(loud, c.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + long);
    source.connect(filter).connect(gain).connect(this.all);
    source.start(0, Math.random() * 2, long + 0.05);
  }
}

interface Voice {
  filter: BiquadFilterNode;
  gain: AudioParam;
}
