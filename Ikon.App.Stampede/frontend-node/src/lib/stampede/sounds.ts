type Note = { from: number; to?: number; at?: number; long: number; loud: number; wave: OscillatorType };

const chord = (tones: number[], step: number, long: number, loud: number, wave: OscillatorType = 'triangle'): Note[] => tones.map((from, i) => ({ from, at: i * step, long, loud, wave }));

const TONES: Record<string, Note[]> = {
  // An ink stamp on paper
  join: [{ from: 150, to: 60, long: 0.09, loud: 0.3, wave: 'sine' }],
  tick: [{ from: 900, to: 600, long: 0.04, loud: 0.08, wave: 'square' }],
  go: chord([523, 784], 0.0, 0.4, 0.12),
  drum: [
    { from: 130, to: 45, long: 0.16, loud: 0.5, wave: 'sine' },
    { from: 300, to: 120, long: 0.04, loud: 0.12, wave: 'triangle' },
  ],
  through: chord([659, 880], 0.07, 0.2, 0.13),
  crash: [{ from: 110, to: 55, long: 0.3, loud: 0.25, wave: 'sawtooth' }],
  lead: chord([440, 554], 0.05, 0.15, 0.08),
  together: chord([523, 659, 784], 0.06, 0.3, 0.13),
  result: chord([392, 523, 659, 784], 0.07, 0.45, 0.12),
  win: chord([523, 659, 784, 1047, 784, 1047, 1319, 1568], 0.12, 0.6, 0.15),
};

/** The small sounds of the big screen, made in the browser. */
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
      loud.gain.exponentialRampToValueAtTime(note.loud, start + 0.008);
      loud.gain.exponentialRampToValueAtTime(0.0001, start + note.long);
      tone.connect(loud).connect(c.destination);
      tone.start(start);
      tone.stop(start + note.long + 0.02);
    }
  }

  close() {
    void this.context?.close();
  }
}
