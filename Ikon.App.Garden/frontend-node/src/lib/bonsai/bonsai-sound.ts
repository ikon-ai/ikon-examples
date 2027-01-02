// The tree's sounds, all made in the browser from shaped noise: rain, wind, and a soft rustle or thud
// for each thing that happens to the tree. No tones: a synthesised chirp or beep sounds like an alarm.
// A browser plays nothing before the person has touched the page, so the engine is built on the first press.

export interface Ambience {
  rain: number;
  wind: number;
  night: number;
}

const MUSIC_LEVEL = 0.32;

export class BonsaiSound {
  private readonly context: AudioContext;
  private readonly master: GainNode;
  private readonly rainGain: GainNode;
  private readonly windGain: GainNode;
  private readonly windFilter: BiquadFilterNode;
  private readonly noise: AudioBuffer;
  private readonly music: HTMLAudioElement;

  constructor() {
    this.context = new AudioContext();
    this.master = this.context.createGain();
    this.master.gain.value = 0.4;
    this.master.connect(this.context.destination);

    this.noise = this.context.createBuffer(1, this.context.sampleRate * 2, this.context.sampleRate);
    const data = this.noise.getChannelData(0);

    for (let i = 0; i < data.length; i++) {
      data[i] = Math.random() * 2 - 1;
    }

    this.rainGain = this.loop(1800, 'highpass', 0.6);
    const [windGain, windFilter] = this.shaped(420, 'lowpass', 0.9);
    this.windGain = windGain;
    this.windFilter = windFilter;

    // The music is a recording in the app's public folder, played round and round under the weather
    this.music = new Audio('/garden-music.mp3');
    this.music.loop = true;
    this.music.volume = MUSIC_LEVEL;
  }

  resume(): void {
    void this.context.resume();

    if (this.music.paused && !this.music.muted) {
      // A browser that refuses to play yet lets the next press try again
      this.music.play().catch(() => undefined);
    }
  }

  setMuted(muted: boolean): void {
    this.master.gain.setTargetAtTime(muted ? 0 : 0.4, this.context.currentTime, 0.2);
    this.music.muted = muted;

    if (muted) {
      this.music.pause();
    } else if (this.context.state === 'running') {
      // A browser that refuses to play yet lets the next press try again
      this.music.play().catch(() => undefined);
    }
  }

  /** Called every frame with how the weather stands. */
  ambience({ rain, wind }: Ambience): void {
    const now = this.context.currentTime;
    this.rainGain.gain.setTargetAtTime(0.16 * rain, now, 0.4);
    this.windGain.gain.setTargetAtTime(0.04 + 0.22 * wind * (0.75 + 0.25 * Math.sin(now * 0.7)), now, 0.3);
    this.windFilter.frequency.setTargetAtTime(300 + 500 * wind, now, 0.5);
  }

  /** The sound of one thing that happened: a cut, a pinch, a bend, watering, a snap, a fallen trunk. */
  play(what: string): void {
    const now = this.context.currentTime;

    switch (what) {
      case 'cut':
        this.burst(now, 0.05, 2600, 'bandpass', 0.16);
        this.burst(now + 0.08, 0.06, 1900, 'bandpass', 0.14);
        break;
      case 'pinch':
        this.burst(now, 0.04, 3000, 'bandpass', 0.08);
        break;
      case 'bend':
        this.burst(now, 0.35, 500, 'bandpass', 0.07);
        break;
      case 'water':
        this.burst(now, 1.4, 1400, 'bandpass', 0.12);
        break;
      case 'snap':
        this.burst(now, 0.12, 700, 'lowpass', 0.3);
        break;
      case 'fell':
        this.burst(now, 0.7, 220, 'lowpass', 0.45);
        break;
      default:
        break;
    }
  }

  dispose(): void {
    this.music.pause();
    this.music.src = '';
    void this.context.close();
  }

  private shaped(frequency: number, type: BiquadFilterType, q: number): [GainNode, BiquadFilterNode] {
    const source = this.context.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = this.context.createBiquadFilter();
    filter.type = type;
    filter.frequency.value = frequency;
    filter.Q.value = q;
    const gain = this.context.createGain();
    gain.gain.value = 0;
    source.connect(filter).connect(gain).connect(this.master);
    source.start();
    return [gain, filter];
  }

  private loop(frequency: number, type: BiquadFilterType, q: number): GainNode {
    return this.shaped(frequency, type, q)[0];
  }

  private burst(at: number, length: number, frequency: number, type: BiquadFilterType, level: number): void {
    const source = this.context.createBufferSource();
    source.buffer = this.noise;
    const filter = this.context.createBiquadFilter();
    filter.type = type;
    filter.frequency.value = frequency;
    const gain = this.context.createGain();
    // A soft start and a long tail: a rustle, never a click
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(level, at + Math.min(0.03, length / 3));
    gain.gain.exponentialRampToValueAtTime(0.0001, at + length);
    source.connect(filter).connect(gain).connect(this.master);
    source.start(at, Math.random());
    source.stop(at + length + 0.05);
  }
}
