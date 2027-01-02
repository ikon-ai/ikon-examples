/** The few sounds of the workbench, made in the browser: a tick, a shutter, a step forward, a job done. */
export class Sounds {
  private context: AudioContext | null = null;

  wake(): void {
    try {
      this.context ??= new AudioContext();
      void this.context.resume();
    } catch {
      // No sound on this device: everything is on the screen too
      this.context = null;
    }
  }

  close(): void {
    void this.context?.close().catch(() => undefined); // Already closed
    this.context = null;
  }

  private tone(frequency: number, at: number, length: number, volume: number, type: OscillatorType = 'triangle'): void {
    const context = this.context;
    if (!context) return;
    const oscillator = context.createOscillator();
    const gain = context.createGain();
    const start = context.currentTime + at;
    oscillator.type = type;
    oscillator.frequency.value = frequency;
    gain.gain.setValueAtTime(0, start);
    gain.gain.linearRampToValueAtTime(volume, start + 0.006);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + length);
    oscillator.connect(gain).connect(context.destination);
    oscillator.start(start);
    oscillator.stop(start + length + 0.02);
  }

  tick(): void {
    this.tone(1900, 0, 0.04, 0.12, 'square');
  }

  step(): void {
    this.tone(420, 0, 0.09, 0.18);
    this.tone(630, 0.07, 0.12, 0.16);
  }

  shutter(): void {
    this.tone(2400, 0, 0.03, 0.14, 'square');
    this.tone(1200, 0.05, 0.05, 0.12, 'square');
  }

  done(): void {
    [523, 659, 784, 1047].forEach((frequency, i) => this.tone(frequency, i * 0.11, 0.3, 0.16));
  }

  stop(): void {
    this.tone(220, 0, 0.25, 0.2, 'sawtooth');
    this.tone(165, 0.18, 0.4, 0.2, 'sawtooth');
  }
}
