/** Small sounds made on the spot: feet, paper, a door bell. Nothing is heard before the person has touched the page. */
export class Sounds {
  private context: AudioContext | null = null;
  private out: GainNode | null = null;
  private noise: AudioBuffer | null = null;
  isQuiet = false;

  wake() {
    if (this.context) return void this.context.resume();
    this.context = new AudioContext();
    this.out = this.context.createGain();
    this.out.gain.value = 0.32;
    this.out.connect(this.context.destination);
    this.noise = this.context.createBuffer(1, this.context.sampleRate * 0.5, this.context.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
  }

  close() {
    void this.context?.close();
    this.context = null;
  }

  step(runner: number) {
    this.brush(0.045, 700 + runner * 180, 0.05, 'lowpass');
  }

  /** A house unfolds. */
  pop() {
    this.tone(190, 420, 0.16, 0.22, 'triangle');
    this.brush(0.12, 2600, 0.09, 'bandpass');
  }

  note() {
    this.tone(660, 670, 0.1, 0.16, 'sine');
    this.tone(990, 1000, 0.22, 0.14, 'sine', 0.07);
  }

  /** Paper is crumpled up. */
  toss() {
    for (let i = 0; i < 5; i++) this.brush(0.035, 1800 + ((i * 977) % 1900), 0.13, 'bandpass', i * 0.045);
  }

  shut() {
    this.tone(150, 90, 0.16, 0.25, 'sine');
  }

  whistle() {
    this.tone(1400, 2100, 0.16, 0.1, 'sine');
    this.tone(2100, 1500, 0.24, 0.1, 'sine', 0.18);
  }

  done() {
    [523, 659, 784, 1047].forEach((f, i) => this.tone(f, f, 0.5, 0.15, 'triangle', i * 0.1));
  }

  private tone(from: number, to: number, long: number, loud: number, type: OscillatorType, later = 0) {
    if (!this.context || !this.out || this.isQuiet) return;
    const [o, g, t] = [this.context.createOscillator(), this.context.createGain(), this.context.currentTime + later];
    o.type = type;
    o.frequency.setValueAtTime(from, t);
    o.frequency.exponentialRampToValueAtTime(to, t + long);
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(loud, t + 0.012);
    g.gain.exponentialRampToValueAtTime(0.0001, t + long);
    o.connect(g).connect(this.out);
    o.start(t);
    o.stop(t + long + 0.05);
  }

  private brush(long: number, pitch: number, loud: number, type: BiquadFilterType, later = 0) {
    if (!this.context || !this.out || !this.noise || this.isQuiet) return;
    const [s, f, g, t] = [this.context.createBufferSource(), this.context.createBiquadFilter(), this.context.createGain(), this.context.currentTime + later];
    s.buffer = this.noise;
    f.type = type;
    f.frequency.value = pitch;
    g.gain.setValueAtTime(loud, t);
    g.gain.exponentialRampToValueAtTime(0.0001, t + long);
    s.connect(f).connect(g).connect(this.out);
    s.start(t, Math.random() * 0.3, long + 0.05);
  }
}
