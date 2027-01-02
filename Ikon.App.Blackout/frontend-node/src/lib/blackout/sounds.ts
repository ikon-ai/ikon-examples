/** Every sound of the room but the voice on the intercom, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private noise!: AudioBuffer;
  private last = new Map<string, number>();

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  close() {
    void this.context?.close();
    this.context = null;
  }

  /** The torch clicks on a thing. */
  click() {
    if (this.running('click', 0.04)) this.tone('square', 1400, 600, 0.03, 0.05);
  }

  key() {
    if (this.running('key', 0.03)) this.tone('sine', 880, 860, 0.06, 0.08);
  }

  /** The camera's eye looks. */
  scan() {
    if (!this.running('scan', 0.3)) return;
    this.tone('sine', 520, 1560, 0.35, 0.07);
    this.tone('sine', 780, 2340, 0.35, 0.03, 0.05);
  }

  right() {
    if (!this.running('right', 0.1)) return;
    this.tone('triangle', 660, 660, 0.12, 0.16);
    this.tone('triangle', 990, 990, 0.2, 0.14, 0.1);
  }

  wrong() {
    if (!this.running('wrong', 0.2)) return;
    this.tone('sawtooth', 130, 90, 0.45, 0.2);
    this.tone('square', 97, 70, 0.45, 0.08);
  }

  /** A lock gives: a bolt, then two notes. */
  open() {
    if (!this.running('open', 0.3)) return;
    this.tone('triangle', 170, 70, 0.14, 0.35);
    this.hiss(1200, 0.06, 0.2);
    [523, 784].forEach((note, i) => this.tone('triangle', note, note, 0.5, 0.13, 0.16 + i * 0.13));
  }

  /** The mains die. */
  lightsOut() {
    if (!this.running('out', 1)) return;
    this.tone('sawtooth', 110, 28, 1.3, 0.22);
    this.tone('triangle', 220, 40, 1.1, 0.1);
    this.hiss(500, 0.9, 0.12);
  }

  /** The breaker goes over and the mains come back. */
  lightsOn() {
    if (!this.running('on', 1)) return;
    this.tone('triangle', 150, 60, 0.12, 0.4);
    this.tone('sawtooth', 40, 100, 0.9, 0.12, 0.1);
    [392, 523, 659, 784].forEach((note, i) => this.tone('triangle', note, note, 0.9, 0.11, 0.5 + i * 0.11));
  }

  lost() {
    if (!this.running('lost', 1)) return;
    [330, 262, 196].forEach((note, i) => this.tone('triangle', note, note * 0.97, 0.7, 0.13, i * 0.28));
  }

  /** The clock, once a second in the last minute. */
  tick(isLast: boolean) {
    if (this.running('tick', 0.5)) this.tone('square', isLast ? 1000 : 700, isLast ? 1000 : 700, 0.04, 0.05);
  }

  private running(name: string, gap: number): AudioContext | null {
    const c = this.context;
    if (!c || c.state !== 'running') return null;
    if (gap > 0 && c.currentTime - (this.last.get(name) ?? -9) < gap) return null;
    this.last.set(name, c.currentTime);
    return c;
  }

  private build() {
    const c = new AudioContext();
    this.context = c;
    this.all = c.createGain();
    this.all.gain.value = 0.8;
    this.all.connect(c.destination);
    this.noise = c.createBuffer(1, c.sampleRate, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
  }

  private tone(type: OscillatorType, from: number, to: number, seconds: number, volume: number, delay = 0) {
    const c = this.context!;
    const at = c.currentTime + delay;
    const tone = c.createOscillator();
    const gain = c.createGain();
    tone.type = type;
    tone.frequency.setValueAtTime(from, at);
    tone.frequency.exponentialRampToValueAtTime(Math.max(20, to), at + seconds);
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(volume, at + 0.01);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + seconds);
    tone.connect(gain).connect(this.all);
    tone.start(at);
    tone.stop(at + seconds + 0.05);
  }

  private hiss(frequency: number, seconds: number, volume: number) {
    const c = this.context!;
    const source = c.createBufferSource();
    const filter = c.createBiquadFilter();
    const gain = c.createGain();
    source.buffer = this.noise;
    filter.type = 'bandpass';
    filter.frequency.value = frequency;
    gain.gain.setValueAtTime(volume, c.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + seconds);
    source.connect(filter).connect(gain).connect(this.all);
    source.start();
    source.stop(c.currentTime + seconds + 0.05);
  }
}
