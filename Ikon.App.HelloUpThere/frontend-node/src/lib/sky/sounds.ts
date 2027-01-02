/** Every sound of the world but the voices, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private echo!: GainNode;
  private noise!: AudioBuffer;
  private sea!: Steady;
  private wind!: Steady;
  private rain!: Steady;
  private nextNote = 0;
  private nextAnimal = 0;
  private nextBeat = 0;
  private step = 0;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  /** Call often. night, rain and close: 0 to 1. */
  live(night: number, rain: number, close: number, isFeast: boolean) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const now = c.currentTime;
    this.sea.gain.setTargetAtTime(0.028 + 0.012 * Math.sin(now * 0.55), now, 0.5);
    this.wind.gain.setTargetAtTime(0.03 * (1 - close) + 0.008, now, 0.6);
    this.rain.gain.setTargetAtTime(0.085 * rain * (0.4 + 0.6 * close), now, 0.4);

    if (isFeast) {
      if (this.nextBeat < now) this.nextBeat = now + 0.05;
      while (this.nextBeat < now + 0.25) {
        const s = this.step++ % 8;
        if ([0, 3, 6].includes(s)) this.drum(this.nextBeat, s === 0 ? 96 : 140);
        if ([0, 2, 3, 5, 6].includes(s)) this.pluck(LUTE[(this.step * 5) % LUTE.length] * 2, 0.05, 0.5, this.nextBeat);
        this.nextBeat += 0.17;
      }
      return;
    }

    if (now > this.nextNote) {
      // A few slow notes, seldom two alike
      const scale = night > 0.5 ? DARK : LUTE;
      const first = Math.floor(Math.random() * (scale.length - 3));
      [0, 2, 1].slice(0, 1 + Math.floor(Math.random() * 3)).forEach((n, i) => this.pluck(scale[first + n], 0.032, 2.2, now + 0.05 + i * 0.42));
      this.nextNote = now + 2.6 + Math.random() * 4;
    }

    if (now > this.nextAnimal) {
      if (night > 0.6) this.cricket(now);
      else if (rain < 0.2) this.bird(now);
      this.nextAnimal = now + (night > 0.6 ? 1.1 : 2.5) + Math.random() * 3.5;
    }
  }

  lift() {
    this.glide(260, 620, 0.32, 0.07);
  }

  drop() {
    this.glide(520, 170, 0.28, 0.07);
  }

  thunk() {
    if (this.isOn) this.drum(this.context!.currentTime, 90);
  }

  splash() {
    this.hiss(0.2, 1800, 420, 0.5);
    this.glide(300, 720, 0.14, 0.05, 0.08);
  }

  sprout() {
    [0, 2, 4, 5].forEach((n, i) => this.pluck(LUTE[n] * 2, 0.08, 0.9, this.at(i * 0.07)));
  }

  star() {
    [7, 9, 12, 16].forEach((n, i) => this.bell(523.25 * 2 ** (n / 12), 0.06, 2.6, i * 0.08));
  }

  bonk() {
    this.glide(420, 130, 0.22, 0.2);
    this.glide(180, 520, 0.3, 0.06, 0.14);
  }

  harvest() {
    [0, 2, 3, 5].forEach((n, i) => this.pluck(LUTE[n] * 2, 0.07, 0.8, this.at(i * 0.09)));
  }

  /** Somebody up there speaks. */
  answer() {
    [0, 4, 7, 11].forEach((n, i) => this.bell(261.63 * 2 ** (n / 12), 0.045, 2.4, i * 0.03));
  }

  thunder() {
    this.hiss(0.32, 260, 60, 1.9);
  }

  close() {
    void this.context?.close();
  }

  private get isOn() {
    return this.context?.state === 'running';
  }

  private at(after: number) {
    return (this.context?.currentTime ?? 0) + after;
  }

  private build() {
    const c = new AudioContext();
    this.context = c;
    this.noise = c.createBuffer(1, c.sampleRate * 3, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    this.all = c.createGain();
    this.all.gain.value = 0.8;
    this.all.connect(c.createDynamicsCompressor()).connect(c.destination);
    const press = this.all;

    // An echo of soft noise makes the small sounds hang in the air
    const room = c.createConvolver();
    const tail = c.createBuffer(2, c.sampleRate * 2.4, c.sampleRate);
    for (let side = 0; side < 2; side++) {
      const t = tail.getChannelData(side);
      for (let i = 0; i < t.length; i++) t[i] = (Math.random() * 2 - 1) * (1 - i / t.length) ** 3.2;
    }
    room.buffer = tail;
    this.echo = c.createGain();
    this.echo.gain.value = 0.32;
    this.echo.connect(room).connect(press);

    this.sea = this.steady('lowpass', 420, 0.5);
    this.wind = this.steady('bandpass', 620, 1.4);
    this.rain = this.steady('highpass', 2400, 0.4);
  }

  private steady(type: BiquadFilterType, tone: number, q: number): Steady {
    const c = this.context!;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = c.createBiquadFilter();
    [filter.type, filter.frequency.value, filter.Q.value] = [type, tone, q];
    const gain = c.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.all);
    source.start(0, Math.random() * 2);
    return { gain: gain.gain };
  }

  private tone(type: OscillatorType, tone: number, loud: number, long: number, when: number, rise = 0.006) {
    const c = this.context!;
    const o = c.createOscillator();
    const g = c.createGain();
    o.type = type;
    o.frequency.value = tone;
    g.gain.setValueAtTime(0.0001, when);
    g.gain.exponentialRampToValueAtTime(loud, when + rise);
    g.gain.exponentialRampToValueAtTime(0.0001, when + long);
    o.connect(g);
    g.connect(this.all);
    g.connect(this.echo);
    o.start(when);
    o.stop(when + long + 0.05);
    return o;
  }

  /** A thumb piano. */
  private pluck(tone: number, loud: number, long: number, when: number) {
    if (!this.isOn) return;
    this.tone('sine', tone, loud, long, when);
    this.tone('sine', tone * 3.01, loud * 0.22, long * 0.25, when);
    this.tone('triangle', tone * 2, loud * 0.12, long * 0.5, when);
  }

  private bell(tone: number, loud: number, long: number, after: number) {
    if (!this.isOn) return;
    const when = this.at(after);
    this.tone('sine', tone, loud, long, when, 0.02);
    this.tone('sine', tone * 2.76, loud * 0.25, long * 0.4, when);
  }

  private drum(when: number, tone: number) {
    const o = this.tone('sine', tone, 0.17, 0.24, when);
    o.frequency.setValueAtTime(tone * 1.7, when);
    o.frequency.exponentialRampToValueAtTime(tone, when + 0.06);
  }

  private glide(from: number, to: number, long: number, loud: number, after = 0) {
    if (!this.isOn) return;
    const when = this.at(after);
    const o = this.tone('sine', from, loud, long, when, 0.02);
    o.frequency.setValueAtTime(from, when);
    o.frequency.exponentialRampToValueAtTime(to, when + long);
  }

  private hiss(loud: number, from: number, to: number, long: number) {
    if (!this.isOn) return;
    const c = this.context!;
    const now = c.currentTime;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    const filter = c.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.setValueAtTime(from, now);
    filter.frequency.exponentialRampToValueAtTime(to, now + long);
    const g = c.createGain();
    g.gain.setValueAtTime(loud, now);
    g.gain.exponentialRampToValueAtTime(0.0001, now + long);
    source.connect(filter).connect(g).connect(this.all);
    source.start(now, Math.random());
    source.stop(now + long);
  }

  private bird(now: number) {
    const tone = 1900 + Math.random() * 1300;
    const count = 2 + Math.floor(Math.random() * 3);
    for (let i = 0; i < count; i++) {
      const when = now + 0.03 + i * (0.11 + Math.random() * 0.05);
      const o = this.tone('sine', tone, 0.009, 0.1, when, 0.015);
      o.frequency.setValueAtTime(tone * (1 + Math.random() * 0.25), when);
      o.frequency.exponentialRampToValueAtTime(tone * (0.8 + Math.random() * 0.4), when + 0.09);
    }
  }

  private cricket(now: number) {
    for (let i = 0; i < 5; i++) this.tone('sine', 4300, 0.004, 0.04, now + 0.02 + i * 0.055, 0.008);
  }
}

interface Steady {
  gain: AudioParam;
}

const LUTE = [0, 2, 4, 7, 9, 12, 14, 16].map((n) => 261.63 * 2 ** (n / 12));
const DARK = [0, 3, 5, 7, 10, 12, 15, 17].map((n) => 220 * 2 ** (n / 12));
