import { clamp } from './look';

const KEY = 'whatif.sound';
/** Coins of the two versions ring a third apart, so that they can be told apart. */
const RING = [[1318, 1976], [1046, 1568]];

/** Small sounds made in code: a coin when somebody pays, a low note when somebody leaves, and the rain. */
export class Sound {
  isOn: boolean;
  private context: AudioContext | null = null;
  private rain: GainNode | null = null;
  private free = 0;

  constructor() {
    try {
      this.isOn = window.localStorage.getItem(KEY) !== 'off';
    } catch {
      // A browser that keeps nothing starts with sound each time
      this.isOn = true;
    }
  }

  /** A browser plays nothing before the person has touched the page. */
  wake() {
    if (this.context || !this.isOn) return;
    const context = new AudioContext();
    this.context = context;
    const noise = context.createBuffer(1, context.sampleRate * 2, context.sampleRate);
    const data = noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    const source = context.createBufferSource();
    source.buffer = noise;
    source.loop = true;
    const soft = context.createBiquadFilter();
    soft.type = 'lowpass';
    soft.frequency.value = 1500;
    this.rain = context.createGain();
    this.rain.gain.value = 0;
    source.connect(soft).connect(this.rain).connect(context.destination);
    source.start();
  }

  turn(isOn: boolean) {
    this.isOn = isOn;
    try {
      window.localStorage.setItem(KEY, isOn ? 'on' : 'off');
    } catch {
      // The choice then lasts until the page is closed
    }
    if (isOn) this.wake();
    void (isOn ? this.context?.resume() : this.context?.suspend());
  }

  weather(wet: number) {
    if (this.context && this.rain) this.rain.gain.setTargetAtTime(clamp(wet) * 0.022, this.context.currentTime, 0.4);
  }

  play(kind: 'paid' | 'left', side: number) {
    const { context } = this;
    // At most some ten a second, or a busy day is a rattle
    if (!context || !this.isOn || context.currentTime < this.free) return;
    this.free = context.currentTime + 0.09;
    if (kind === 'paid') RING[side].forEach((f, i) => this.note(f, context.currentTime + i * 0.045, 0.16, 0.022, 'triangle'));
    else this.note(196, context.currentTime, 0.2, 0.035, 'sine', 150);
  }

  private note(from: number, at: number, long: number, loud: number, type: OscillatorType, to = from) {
    const context = this.context!;
    const tone = context.createOscillator();
    const gain = context.createGain();
    tone.type = type;
    tone.frequency.setValueAtTime(from, at);
    tone.frequency.exponentialRampToValueAtTime(to, at + long);
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(loud, at + 0.008);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + long);
    tone.connect(gain).connect(context.destination);
    tone.start(at);
    tone.stop(at + long + 0.02);
  }

  close() {
    void this.context?.close();
    this.context = null;
  }
}
