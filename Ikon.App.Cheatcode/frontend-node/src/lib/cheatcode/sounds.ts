type Note = { from: number; to?: number; at?: number; long: number; loud?: number; wave?: OscillatorType };

const TONES: Record<string, Note[]> = {
  jump: [{ from: 300, to: 620, long: 0.13, loud: 0.12, wave: 'triangle' }],
  boing: [{ from: 160, to: 520, long: 0.28, loud: 0.2, wave: 'sine' }],
  pop: [{ from: 520, to: 900, long: 0.07, loud: 0.2, wave: 'sine' }],
  zap: [{ from: 1500, to: 180, long: 0.18, loud: 0.1, wave: 'sawtooth' }],
  coin: [{ from: 988, long: 0.07, loud: 0.14, wave: 'triangle' }, { from: 1319, at: 0.07, long: 0.2, loud: 0.14, wave: 'triangle' }],
  star: [523, 659, 784, 1047, 1319].map((from, i) => ({ from, at: i * 0.075, long: 0.32, loud: 0.17, wave: 'triangle' as const })),
  cheat: [392, 587, 784].map((from, i) => ({ from, at: i * 0.06, long: 0.25, loud: 0.15, wave: 'square' as const })).map((n) => ({ ...n, loud: 0.05 })),
  win: [523, 659, 784, 1047, 784, 1047, 1319, 1568].map((from, i) => ({ from, at: i * 0.12, long: 0.4, loud: 0.17, wave: 'triangle' as const })),
};
const NOISES: Record<string, { from: number; to: number; long: number; loud: number }> = {
  boom: { from: 700, to: 50, long: 0.55, loud: 0.6 },
  splash: { from: 2600, to: 400, long: 0.5, loud: 0.3 },
  whoosh: { from: 300, to: 1900, long: 0.35, loud: 0.2 },
  land: { from: 380, to: 90, long: 0.12, loud: 0.25 },
};

/** Small sounds, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;
  private noise: AudioBuffer | null = null;
  private last = new Map<string, number>();

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    this.context ??= new AudioContext();
    if (this.context.state === 'suspended') void this.context.resume();
  }

  play(name: string, loud = 1) {
    const c = this.context;
    if (c?.state !== 'running' || c.currentTime - (this.last.get(name) ?? -1) < 0.05) return;
    this.last.set(name, c.currentTime);
    const rough = NOISES[name];
    if (rough) {
      this.noise ??= this.makeNoise(c);
      const source = c.createBufferSource();
      source.buffer = this.noise;
      const filter = c.createBiquadFilter();
      filter.type = 'lowpass';
      filter.frequency.setValueAtTime(rough.from, c.currentTime);
      filter.frequency.exponentialRampToValueAtTime(rough.to, c.currentTime + rough.long);
      source.connect(filter).connect(this.fade(c, c.currentTime, rough.long, rough.loud * loud));
      source.start();
      source.stop(c.currentTime + rough.long);
      return;
    }
    for (const note of TONES[name] ?? TONES.pop) {
      const start = c.currentTime + (note.at ?? 0);
      const tone = c.createOscillator();
      tone.type = note.wave ?? 'sine';
      tone.frequency.setValueAtTime(note.from, start);
      if (note.to) tone.frequency.exponentialRampToValueAtTime(note.to, start + note.long);
      tone.connect(this.fade(c, start, note.long, (note.loud ?? 0.15) * loud));
      tone.start(start);
      tone.stop(start + note.long);
    }
  }

  close() {
    void this.context?.close();
  }

  private fade(c: AudioContext, start: number, long: number, loud: number) {
    const gain = c.createGain();
    gain.gain.setValueAtTime(loud, start);
    gain.gain.exponentialRampToValueAtTime(0.001, start + long);
    gain.connect(c.destination);
    return gain;
  }

  private makeNoise(c: AudioContext) {
    const buffer = c.createBuffer(1, c.sampleRate * 0.6, c.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    return buffer;
  }
}
