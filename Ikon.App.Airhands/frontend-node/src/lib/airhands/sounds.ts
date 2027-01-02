/** The small sounds of glass. They are made here, from plain tones, and need no files. */
export class Sounds {
  private audio: AudioContext | null = null;
  isMuted = false;

  /** Browsers only let a page sound after somebody has touched it. */
  wake() {
    if (!this.audio) {
      try {
        this.audio = new AudioContext();
      } catch {
        // A browser without sound still shapes glass
        return;
      }
    }
    if (this.audio.state === 'suspended') void this.audio.resume();
  }

  private ring(pitch: number, seconds: number, loud: number, later = 0) {
    const audio = this.audio;
    if (!audio || audio.state !== 'running' || this.isMuted) return;
    const at = audio.currentTime + later;
    // A struck glass: a tone and a fainter, slightly sour one high above it
    for (const [times, share] of [[1, 1], [2.76, 0.35], [5.4, 0.12]]) {
      const tone = audio.createOscillator();
      const gain = audio.createGain();
      tone.frequency.value = pitch * times;
      gain.gain.setValueAtTime(0, at);
      gain.gain.linearRampToValueAtTime(loud * share, at + 0.005);
      gain.gain.exponentialRampToValueAtTime(0.0001, at + seconds / times ** 0.5);
      tone.connect(gain).connect(audio.destination);
      tone.start(at);
      tone.stop(at + seconds);
    }
  }

  grab() {
    this.ring(880, 0.25, 0.05);
  }

  cut() {
    this.ring(1560, 0.5, 0.09);
    this.ring(1175, 0.6, 0.07, 0.04);
  }

  join() {
    this.ring(520, 0.5, 0.08);
  }

  glaze() {
    [659, 880, 1109, 1319].forEach((pitch, k) => this.ring(pitch, 1.2, 0.06, k * 0.09));
  }

  keep() {
    this.ring(784, 1.6, 0.1);
    this.ring(1175, 1.8, 0.08, 0.12);
  }

  tick() {
    this.ring(1320, 0.12, 0.04);
  }

  close() {
    void this.audio?.close();
    this.audio = null;
  }
}
