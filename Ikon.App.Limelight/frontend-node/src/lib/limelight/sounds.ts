type Note = { from: number; to?: number; at?: number; long: number; loud: number; wave: OscillatorType };

const chord = (tones: number[], step: number, long: number, loud: number): Note[] => tones.map((from, i) => ({ from, at: i * step, long, loud, wave: 'triangle' }));

const TONES: Record<string, Note[]> = {
  join: chord([659, 988], 0.07, 0.25, 0.14),
  question: [{ from: 196, to: 392, long: 0.35, loud: 0.12, wave: 'sawtooth' }, ...chord([392, 523, 659], 0, 0.5, 0.08)],
  reveal: chord([523, 659, 784, 1047], 0.06, 0.5, 0.13),
  win: chord([523, 659, 784, 1047, 784, 1047, 1319, 1568], 0.12, 0.6, 0.15),
  tick: [{ from: 1200, to: 700, long: 0.035, loud: 0.06, wave: 'square' }],
};

/** The small sounds of the show, made in the browser. */
export class Sounds {
  private context: AudioContext | null = null;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    this.context ??= new AudioContext();
    if (this.context.state === 'suspended') void this.context.resume();
  }

  play(name: string) {
    const c = this.context;
    if (c?.state !== 'running') return;
    for (const note of TONES[name] ?? []) {
      const start = c.currentTime + (note.at ?? 0);
      const tone = c.createOscillator();
      const loud = c.createGain();
      tone.type = note.wave;
      tone.frequency.setValueAtTime(note.from, start);
      if (note.to) tone.frequency.exponentialRampToValueAtTime(note.to, start + note.long);
      loud.gain.setValueAtTime(0.0001, start);
      loud.gain.exponentialRampToValueAtTime(note.loud, start + 0.01);
      loud.gain.exponentialRampToValueAtTime(0.0001, start + note.long);
      tone.connect(loud).connect(c.destination);
      tone.start(start);
      tone.stop(start + note.long);
    }
  }

  close() {
    void this.context?.close();
  }
}
