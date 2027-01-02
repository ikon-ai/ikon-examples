/** The sounds of the machine and of the phone, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private noise: AudioBuffer | null = null;
  private ringer = 0;

  close() {
    this.ring(false);
    void this.context?.close();
    this.context = null;
  }

  ring(on: boolean) {
    window.clearInterval(this.ringer);
    this.ringer = 0;
    if (!on) return;
    const once = () => {
      for (const at of [0, 0.22]) {
        this.tone(660, at, 0.18, 0.06);
        this.tone(880, at + 0.09, 0.2, 0.05);
      }
    };
    once();
    this.ringer = window.setInterval(once, 1900);
  }

  play(effect: string) {
    switch (effect) {
      case 'on':
        this.tone(520, 0, 0.1, 0.05);
        this.tone(780, 0.1, 0.16, 0.05);
        break;
      case 'off':
        this.tone(520, 0, 0.1, 0.05);
        this.tone(350, 0.1, 0.16, 0.05);
        break;
      case 'locked':
        this.tone(240, 0, 0.09, 0.08);
        this.tone(240, 0.14, 0.09, 0.08);
        break;
      case 'click':
        this.hush(0, 0.04, 2600, 0.3);
        this.tone(170, 0, 0.07, 0.12);
        break;
      case 'clunk':
      case 'lift':
        this.hush(0, 0.07, 900, 0.3);
        this.tone(120, 0, 0.1, 0.12);
        break;
      case 'stone':
        for (const at of [0, 0.12, 0.2]) this.tone(1900 - at * 1500, at, 0.05, 0.07);
        break;
      case 'scream':
        this.grind(1.3, 940, 0.09);
        break;
      case 'hum':
        this.tone(100, 0, 1.4, 0.16, 'sawtooth');
        break;
      case 'cough':
        for (const at of [0, 0.3, 0.45]) this.hush(at, 0.16, 700, 0.35);
        break;
      case 'spit':
        for (const at of [0, 0.2, 0.34, 0.6]) this.hush(at, 0.13, 1500, 0.35);
        this.hush(0.8, 1.3, 4200, 0.12);
        break;
      case 'hiss':
        this.hush(0, 1.5, 4200, 0.12);
        break;
      case 'water':
        this.hush(0, 1.6, 1100, 0.14);
        break;
      case 'brew':
        this.grind(0.9, 190, 0.05);
        this.tone(100, 1, 2.4, 0.07, 'sawtooth');
        this.hush(1.2, 2.3, 1000, 0.09);
        break;
      case 'drink':
        this.hush(0, 0.25, 1700, 0.16);
        this.tone(440, 0.45, 0.25, 0.05);
        break;
    }
  }

  private ready(): AudioContext {
    this.context ??= new AudioContext();
    // Until the person has pressed something, the browser keeps the page silent
    if (this.context.state === 'suspended') void this.context.resume().catch(() => undefined);
    return this.context;
  }

  private tone(pitch: number, after: number, length: number, volume: number, shape: OscillatorType = 'sine') {
    const c = this.ready();
    const at = c.currentTime + after;
    const source = c.createOscillator();
    const gain = c.createGain();
    source.type = shape;
    source.frequency.value = pitch;
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(volume, at + 0.01);
    gain.gain.setValueAtTime(volume, at + length * 0.7);
    gain.gain.linearRampToValueAtTime(0, at + length);
    source.connect(gain).connect(c.destination);
    source.start(at);
    source.stop(at + length + 0.02);
  }

  private hush(after: number, length: number, pitch: number, volume: number) {
    const c = this.ready();
    if (!this.noise) {
      this.noise = c.createBuffer(1, c.sampleRate * 2, c.sampleRate);
      const data = this.noise.getChannelData(0);
      for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    }
    const at = c.currentTime + after;
    const source = c.createBufferSource();
    const filter = c.createBiquadFilter();
    const gain = c.createGain();
    source.buffer = this.noise;
    source.loop = true;
    filter.type = 'bandpass';
    filter.frequency.value = pitch;
    filter.Q.value = 0.8;
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(volume, at + 0.02);
    gain.gain.linearRampToValueAtTime(0, at + length);
    source.connect(filter).connect(gain).connect(c.destination);
    source.start(at);
    source.stop(at + length + 0.02);
  }

  private grind(length: number, pitch: number, volume: number) {
    this.tone(pitch, 0, length, volume, 'sawtooth');
    this.tone(pitch * 1.07, 0, length, volume * 0.7, 'square');
    this.hush(0, length, 2400, volume * 2);
  }
}
