interface Hiss {
  filter: BiquadFilterNode;
  gain: GainNode;
}

/** The engine, the wind and the bumps, all made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private noise!: AudioBuffer;
  private low!: OscillatorNode;
  private high!: OscillatorNode;
  private beat!: OscillatorNode;
  private engine!: GainNode;
  private tone!: BiquadFilterNode;
  private wind!: Hiss;
  private rush!: Hiss;
  isOn = true;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  /** near: 0 to 1, how close the ground rushes past. isTalking: somebody is on the radio, so the engine goes quiet. */
  play(throttle: number, speed: number, climb: number, near: number, isTalking: boolean) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const soft = (node: AudioParam, to: number, seconds = 0.12) => node.setTargetAtTime(to, c.currentTime, seconds);
    soft(this.all.gain, this.isOn ? (isTalking ? 0.3 : 0.75) : 0, 0.2);
    const revs = 0.25 + 0.6 * throttle + 0.15 * Math.min(1, speed / 74) - climb * 0.004;
    const pitch = 38 + 52 * revs;
    soft(this.low.frequency, pitch);
    soft(this.high.frequency, pitch * 2.004);
    soft(this.beat.frequency, pitch / 4);
    soft(this.tone.frequency, 190 + 520 * throttle);
    soft(this.engine.gain, 0.05 + 0.1 * throttle);
    const fast = Math.min(1.2, speed / 74);
    soft(this.wind.gain.gain, 0.012 + 0.1 * fast ** 2.2);
    soft(this.wind.filter.frequency, 320 + 900 * fast);
    soft(this.rush.gain.gain, 0.1 * near * fast);
  }

  bump(kind: 'touch' | 'bounce' | 'splash' | 'skim' | 'hill', hard: number) {
    if (kind === 'touch') this.puff(1900, 0.12 * hard + 0.05, 0.16, 5);
    if (kind === 'splash' || kind === 'skim') this.puff(700, 0.4 * hard, kind === 'splash' ? 1.3 : 0.5, 0.5);
    if (kind !== 'splash' && kind !== 'skim') this.puff(110, 0.5 * hard, 0.22, 1);
  }

  /** The click of the radio button. */
  click() {
    this.puff(2400, 0.07, 0.05, 1.5);
  }

  camera() {
    this.puff(3200, 0.12, 0.05, 2);
    setTimeout(() => this.puff(2100, 0.1, 0.07, 2), 90);
  }

  close() {
    void this.context?.close();
    this.context = null;
  }

  private puff(tone: number, loud: number, seconds: number, sharp: number) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const { filter, gain } = this.hiss(tone, sharp, false);
    gain.gain.setValueAtTime(loud, c.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + seconds);
    filter.frequency.exponentialRampToValueAtTime(Math.max(60, tone * 0.5), c.currentTime + seconds);
  }

  private hiss(tone: number, sharp: number, isLong = true): Hiss {
    const c = this.context!;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    source.loop = isLong;
    const filter = c.createBiquadFilter();
    filter.type = 'bandpass';
    filter.frequency.value = tone;
    filter.Q.value = sharp;
    const gain = c.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.all);
    source.start(0, Math.random());
    if (!isLong) source.stop(c.currentTime + 1.6);
    return { filter, gain };
  }

  private build() {
    const c = (this.context = new AudioContext());
    this.all = c.createGain();
    this.all.gain.value = 0;
    this.all.connect(c.destination);
    this.noise = c.createBuffer(1, c.sampleRate * 2, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    this.tone = c.createBiquadFilter();
    this.tone.type = 'lowpass';
    this.engine = c.createGain();
    this.engine.gain.value = 0;
    const pulse = c.createGain();
    pulse.gain.value = 0.7;
    const voice = (type: OscillatorType, loud: number) => {
      const o = c.createOscillator();
      o.type = type;
      const g = c.createGain();
      g.gain.value = loud;
      o.connect(g).connect(pulse);
      o.start();
      return o;
    };
    this.low = voice('sawtooth', 0.7);
    this.high = voice('triangle', 0.4);
    // The four cylinders are heard one by one
    this.beat = c.createOscillator();
    const depth = c.createGain();
    depth.gain.value = 0.3;
    this.beat.connect(depth).connect(pulse.gain);
    this.beat.start();
    pulse.connect(this.tone).connect(this.engine).connect(this.all);
    this.wind = this.hiss(500, 0.4);
    this.rush = this.hiss(180, 0.6);
  }
}
