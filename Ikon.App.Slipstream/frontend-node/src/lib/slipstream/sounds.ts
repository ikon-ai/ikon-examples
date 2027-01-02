import type { CarLook } from './scene/cars';

/** An engine: how loud it is and how fast it turns. */
interface Engine {
  low: OscillatorNode;
  high: OscillatorNode;
  sub: OscillatorNode;
  filter: BiquadFilterNode;
  gain: GainNode;
  side: StereoPannerNode;
  /** Goes up and down with the gears. */
  revs: number;
  gear: number;
}

interface Hiss {
  filter: BiquadFilterNode;
  gain: GainNode;
}

/** The top speed of each gear, metres a second. */
const GEARS = [13, 23, 34, 46, 60, 84];
const ENGINES = 4;

/** Every sound of the race, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private all!: GainNode;
  private noise!: AudioBuffer;
  private engines: Engine[] = [];
  private wind!: Hiss;
  private skid!: Hiss;
  private burn!: Hiss;
  private crowd!: Hiss;
  private hurt = 0;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    if (!this.context) this.build();
    if (this.context!.state === 'suspended') void this.context!.resume();
  }

  /** heard: the cars that are heard, the nearest first, with how near (0 to 1) and on which side (-1 to 1) each is. */
  play(heard: { car: CarLook; near: number; side: number }[], cheer: number, loud: number) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const now = c.currentTime;
    const soft = (node: AudioParam, to: number, seconds = 0.05) => node.setTargetAtTime(to, now, seconds);
    soft(this.all.gain, loud * 0.8, 0.12);
    this.engines.forEach((engine, i) => {
      const one = heard[i];
      if (!one) {
        soft(engine.gain.gain, 0);
        return;
      }
      const { car, near, side } = one;
      const v = car.speed;
      if (v > GEARS[engine.gear] * 0.985 && engine.gear < GEARS.length - 1) engine.gear++;
      else if (engine.gear > 0 && v < GEARS[engine.gear - 1] * 0.86) engine.gear--;
      const from = engine.gear === 0 ? 0 : GEARS[engine.gear - 1] * 0.55;
      const revs = Math.min(1.05, 0.22 + (0.78 * Math.max(0, v - from)) / (GEARS[engine.gear] - from)) + (car.slide > 0.4 ? 0.06 : 0);
      engine.revs += (revs - engine.revs) * 0.25;
      const tone = 34 + 118 * engine.revs;
      soft(engine.low.frequency, tone);
      soft(engine.high.frequency, tone * 2.012);
      soft(engine.sub.frequency, tone / 2);
      soft(engine.filter.frequency, 260 + 1500 * engine.revs ** 1.6 + (car.isBoosting ? 1300 : 0));
      soft(engine.gain.gain, near * (0.1 + 0.1 * engine.revs) * (i === 0 ? 1 : 0.62));
      soft(engine.side.pan, side * 0.8);
    });
    const lead = heard[0];
    if (!lead) return;
    const { car, near } = lead;
    const fast = Math.min(1.2, car.speed / 60);
    // In the tow the wind drops, and it hits again when the car pulls out
    soft(this.wind.gain.gain, near * 0.2 * fast ** 2.4 * (1 - 0.65 * car.draft), 0.12);
    soft(this.wind.filter.frequency, 420 + 1300 * fast - 500 * car.draft, 0.12);
    soft(this.skid.gain.gain, near * (car.isAir ? 0 : Math.min(0.2, 0.17 * Math.max(car.slide - 0.25, car.spin > 0 ? 0.9 : 0, car.isBraking && car.speed > 25 ? 0.4 : 0))));
    soft(this.skid.filter.frequency, 900 + 240 * Math.sin(now * 21) + car.speed * 7);
    soft(this.burn.gain.gain, near * (car.isBoosting ? 0.2 : 0), car.isBoosting ? 0.03 : 0.16);
    soft(this.crowd.gain.gain, 0.012 + 0.1 * cheer, 0.5);
    if (car.hurt > this.hurt + 0.12) this.hit(Math.min(1, car.hurt) * near);
    this.hurt = car.hurt;
  }

  lamp(isGo: boolean) {
    this.ring(isGo ? 880 : 440, isGo ? 0.2 : 0.14, isGo ? 0.8 : 0.22);
    if (isGo) this.ring(1318.5, 0.1, 0.8);
  }

  lap() {
    this.ring(659.26, 0.12, 0.3);
    this.ring(987.77, 0.12, 0.5, 0.1);
  }

  finish() {
    [523.25, 659.26, 783.99, 1046.5, 1318.5].forEach((tone, i) => this.ring(tone, 0.12, 0.9, i * 0.08));
  }

  close() {
    void this.context?.close();
  }

  private hit(power: number) {
    const c = this.context!;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    const filter = c.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.setValueAtTime(2600 * power + 500, c.currentTime);
    filter.frequency.exponentialRampToValueAtTime(140, c.currentTime + 0.3);
    const gain = c.createGain();
    gain.gain.setValueAtTime(0.7 * power, c.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + 0.38);
    source.connect(filter).connect(gain).connect(this.all);
    source.start(0, Math.random() * 2, 0.4);
    const thump = c.createOscillator();
    const body = c.createGain();
    thump.frequency.setValueAtTime(120, c.currentTime);
    thump.frequency.exponentialRampToValueAtTime(38, c.currentTime + 0.2);
    body.gain.setValueAtTime(0.5 * power, c.currentTime);
    body.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + 0.26);
    thump.connect(body).connect(this.all);
    thump.start();
    thump.stop(c.currentTime + 0.3);
  }

  private ring(tone: number, loud: number, long: number, after = 0) {
    const c = this.context;
    if (c?.state !== 'running') return;
    const start = c.currentTime + after;
    const horn = c.createOscillator();
    const gain = c.createGain();
    horn.type = 'triangle';
    horn.frequency.value = tone;
    gain.gain.setValueAtTime(0.0001, start);
    gain.gain.exponentialRampToValueAtTime(loud, start + 0.01);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + long);
    horn.connect(gain).connect(this.all);
    horn.start(start);
    horn.stop(start + long + 0.05);
  }

  private build() {
    const c = new AudioContext();
    this.context = c;
    this.noise = c.createBuffer(1, c.sampleRate * 3, c.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    this.all = c.createGain();
    this.all.gain.value = 0;
    this.all.connect(c.createDynamicsCompressor()).connect(c.destination);
    // Rough edges in the tone make it an engine and not an organ
    const rough = c.createWaveShaper();
    rough.curve = Float32Array.from({ length: 257 }, (_, i) => Math.tanh(((i - 128) / 128) * 2.6));
    rough.connect(this.all);
    this.engines = Array.from({ length: ENGINES }, (_, i) => {
      const osc = (type: OscillatorType, loud: number, to: AudioNode) => {
        const o = c.createOscillator();
        const g = c.createGain();
        o.type = type;
        g.gain.value = loud;
        o.connect(g).connect(to);
        o.start();
        return o;
      };
      const filter = c.createBiquadFilter();
      filter.type = 'lowpass';
      filter.Q.value = 1.4;
      const gain = c.createGain();
      gain.gain.value = 0;
      const side = c.createStereoPanner();
      filter.connect(gain).connect(side).connect(rough);
      return { low: osc('sawtooth', 0.6, filter), high: osc('square', 0.22, filter), sub: osc('triangle', 0.9, filter), filter, gain, side, revs: 0.2, gear: i % 2 };
    });
    this.wind = this.hiss('bandpass', 0.6);
    this.skid = this.hiss('bandpass', 5);
    this.burn = this.hiss('lowpass', 0.8, 900);
    this.crowd = this.hiss('bandpass', 0.9, 1100);
  }

  private hiss(type: BiquadFilterType, q: number, tone = 800): Hiss {
    const c = this.context!;
    const source = c.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = c.createBiquadFilter();
    filter.type = type;
    filter.Q.value = q;
    filter.frequency.value = tone;
    const gain = c.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.all);
    source.start(0, Math.random() * 2);
    return { filter, gain };
  }
}
