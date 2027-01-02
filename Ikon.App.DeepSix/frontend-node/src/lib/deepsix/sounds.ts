/** Every sound of the boat but the captain's voice, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private noise!: AudioBuffer;
  private hum!: { tone: OscillatorNode; gain: GainNode };
  private ear!: GainNode;
  private thrum!: GainNode;
  private last = new Map<string, number>();
  private heard = -1;
  private timer: ReturnType<typeof setInterval> | null = null;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  close() {
    if (this.timer) clearInterval(this.timer);
    void this.context?.close();
  }

  /** The motors, from a murmur at rest to a whine at flank. */
  engine(speed: number, isOver: boolean) {
    const c = this.running('engine', 0);
    if (!c) return;
    this.hum.tone.frequency.setTargetAtTime(46 + speed * 5, c.currentTime, 0.4);
    this.hum.gain.gain.setTargetAtTime(isOver ? 0 : 0.035 + speed * 0.004, c.currentTime, 0.4);
  }

  /** What the hydrophone points at: a Kind, or -1 for the open sea. strength: 0 to 1. */
  listen(kind: number, strength: number) {
    const c = this.running('listen', 0);
    if (!c) return;
    this.heard = kind;
    this.ear.gain.setTargetAtTime(kind < 0 ? 0 : 0.15 + strength * 0.5, c.currentTime, 0.12);
    this.thrum.gain.setTargetAtTime(kind === 0 ? 1 : 0, c.currentTime, 0.1);
  }

  click() {
    if (!this.running('click', 0.04)) return;
    this.tone('square', 1500, 700, 0.03, 0.05);
  }

  clunk() {
    if (!this.running('clunk', 0.08)) return;
    this.tone('triangle', 190, 80, 0.12, 0.3);
    this.hiss(900, 0.05, 0.15);
  }

  ping() {
    if (!this.running('ping', 0.5)) return;
    this.tone('sine', 1320, 1300, 1.4, 0.28);
    this.tone('sine', 1320, 1290, 1.2, 0.07, 0.9);
  }

  alarm() {
    if (!this.running('alarm', 1.2)) return;
    for (let i = 0; i < 3; i++) {
      this.tone('sawtooth', 520, 520, 0.16, 0.12, i * 0.36);
      this.tone('sawtooth', 390, 390, 0.16, 0.12, i * 0.36 + 0.18);
    }
  }

  spray() {
    if (!this.running('spray', 0.3)) return;
    this.hiss(2600, 0.7, 0.3, 1200);
  }

  whoosh() {
    if (!this.running('whoosh', 0.3)) return;
    this.hiss(700, 0.5, 0.22);
  }

  good() {
    if (!this.running('good', 0.2)) return;
    this.tone('sine', 660, 660, 0.14, 0.14);
    this.tone('sine', 990, 990, 0.3, 0.14, 0.12);
  }

  bad() {
    if (!this.running('bad', 0.2)) return;
    this.tone('square', 220, 150, 0.3, 0.1);
  }

  groan(stress: number) {
    if (!this.running('groan', 1)) return;
    this.tone('sawtooth', 70 + stress * 30, 48, 1.3, 0.16 + stress * 0.2);
    this.tone('sine', 310, 180, 0.7, 0.05, 0.3);
  }

  boom(close: number) {
    if (!this.running('boom', 0.3)) return;
    this.tone('sine', 120, 28, 1.1, 0.7 + close * 0.25);
    this.hiss(300, 1.2, 0.5, 60);
  }

  crush() {
    if (!this.running('crush', 2)) return;
    this.tone('sawtooth', 90, 22, 2.6, 0.7);
    this.hiss(500, 3, 0.7, 50);
    for (let i = 0; i < 6; i++) this.tone('square', 400 - i * 40, 90, 0.2, 0.2, i * 0.22);
  }

  sunlight() {
    if (!this.running('sunlight', 2)) return;
    [523, 659, 784, 1047].forEach((f, i) => this.tone('sine', f, f, 1.6, 0.13, i * 0.16));
    this.hiss(1800, 1.6, 0.25, 500);
  }

  private build() {
    const c = new AudioContext();
    this.context = c;
    this.all = c.createGain();
    this.all.gain.value = 0.7;
    this.all.connect(c.destination);
    this.noise = c.createBuffer(1, c.sampleRate * 2, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;

    const tone = c.createOscillator();
    tone.type = 'sawtooth';
    tone.frequency.value = 50;
    const soft = c.createBiquadFilter();
    soft.type = 'lowpass';
    soft.frequency.value = 160;
    const gain = c.createGain();
    gain.gain.value = 0;
    tone.connect(soft).connect(gain).connect(this.all);
    tone.start();
    this.hum = { tone, gain };

    // What the headphones play. A patrol boat's screw is there all the time and only let through when it is listened to
    this.ear = c.createGain();
    this.ear.gain.value = 0;
    this.ear.connect(this.all);
    const screw = c.createBufferSource();
    screw.buffer = this.noise;
    screw.loop = true;
    const band = c.createBiquadFilter();
    band.type = 'bandpass';
    band.frequency.value = 170;
    const beat = c.createGain();
    beat.gain.value = 0.5;
    const pulse = c.createOscillator();
    pulse.type = 'square';
    pulse.frequency.value = 3.4;
    const depth = c.createGain();
    depth.gain.value = 0.5;
    pulse.connect(depth).connect(beat.gain);
    this.thrum = c.createGain();
    this.thrum.gain.value = 0;
    screw.connect(band).connect(beat).connect(this.thrum).connect(this.ear);
    screw.start();
    pulse.start();
    this.timer = setInterval(() => this.signature(), 220);
  }

  /** The other things in the sea make their sounds now and then. */
  private signature() {
    const c = this.context;
    if (!c || c.state !== 'running' || this.heard < 1) return;
    if (this.heard === 1 && Math.random() < 0.12) {
      // A whale sings in long slides
      const from = 180 + Math.random() * 260;
      this.tone('sine', from, from * (Math.random() < 0.5 ? 1.9 : 0.55), 1.4 + Math.random(), 0.5, 0, this.ear);
    } else if (this.heard === 2 && Math.random() < 0.22) {
      // A wreck ticks and groans as the current moves its plates
      this.tone('triangle', 820 + Math.random() * 300, 600, 0.06, 0.5, 0, this.ear);
      if (Math.random() < 0.3) this.tone('sawtooth', 90, 60, 0.9, 0.25, 0.1, this.ear);
    } else if (this.heard === 3) {
      // Rocks crackle with the snapping of small shrimp
      for (let i = 0; i < 4; i++) if (Math.random() < 0.7) this.tone('square', 2600 + Math.random() * 2400, 2000, 0.012, 0.3, Math.random() * 0.2, this.ear);
    }
  }

  private running(name: string, gap: number): AudioContext | null {
    const c = this.context;
    if (!c || c.state !== 'running') return null;
    if (gap > 0) {
      if (c.currentTime - (this.last.get(name) ?? -9) < gap) return null;
      this.last.set(name, c.currentTime);
    }
    return c;
  }

  private tone(type: OscillatorType, from: number, to: number, seconds: number, loud: number, delay = 0, into: AudioNode = this.all) {
    const c = this.context!;
    const at = c.currentTime + delay;
    const o = c.createOscillator();
    const g = c.createGain();
    o.type = type;
    o.frequency.setValueAtTime(from, at);
    o.frequency.exponentialRampToValueAtTime(Math.max(20, to), at + seconds);
    g.gain.setValueAtTime(0.0001, at);
    g.gain.exponentialRampToValueAtTime(loud, at + Math.min(0.02, seconds / 4));
    g.gain.exponentialRampToValueAtTime(0.0001, at + seconds);
    o.connect(g).connect(into);
    o.start(at);
    o.stop(at + seconds + 0.05);
  }

  private hiss(frequency: number, seconds: number, loud: number, to = frequency) {
    const c = this.context!;
    const at = c.currentTime;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    const filter = c.createBiquadFilter();
    filter.type = 'bandpass';
    filter.frequency.setValueAtTime(frequency, at);
    filter.frequency.exponentialRampToValueAtTime(Math.max(30, to), at + seconds);
    const g = c.createGain();
    g.gain.setValueAtTime(loud, at);
    g.gain.exponentialRampToValueAtTime(0.0001, at + seconds);
    source.connect(filter).connect(g).connect(this.all);
    source.start(at, Math.random());
    source.stop(at + seconds + 0.05);
  }
}
