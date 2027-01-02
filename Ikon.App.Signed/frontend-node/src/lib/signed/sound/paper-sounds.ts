/** Paper, a pen cap and a small bell, calculated in the browser. */
export class PaperSounds {
  private noise: AudioBuffer | null = null;

  constructor(private readonly audio: AudioContext, private readonly out: AudioNode) {}

  private rustle(at: number, seconds: number, from: number, to: number, loud: number) {
    const { audio } = this;
    if (!this.noise) {
      this.noise = audio.createBuffer(1, audio.sampleRate * 2, audio.sampleRate);
      const d = this.noise.getChannelData(0);
      let crackle = 0;
      for (let i = 0; i < d.length; i++) {
        if (Math.random() < 0.004) crackle = Math.random();
        crackle *= 0.994;
        d[i] = (Math.random() * 2 - 1) * (0.35 + crackle);
      }
    }
    const source = audio.createBufferSource();
    source.buffer = this.noise;
    const band = audio.createBiquadFilter();
    band.type = 'bandpass';
    band.Q.value = 0.8;
    band.frequency.setValueAtTime(from, at);
    band.frequency.exponentialRampToValueAtTime(to, at + seconds);
    const gain = audio.createGain();
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(loud, at + seconds * 0.35);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + seconds);
    source.connect(band).connect(gain).connect(this.out);
    source.start(at, Math.random());
    source.stop(at + seconds);
  }

  turn(isCover: boolean) {
    const at = this.audio.currentTime;
    this.rustle(at, isCover ? 0.9 : 0.6, 900, isCover ? 2100 : 3400, 0.13);
    this.rustle(at + (isCover ? 1 : 0.75), 0.16, 700, 380, 0.17);
  }

  unwrap() {
    const at = this.audio.currentTime;
    this.rustle(at, 0.8, 600, 1500, 0.12);
    this.rustle(at + 1.05, 0.55, 1600, 4200, 0.17);
    this.rustle(at + 1.75, 1.1, 1200, 2600, 0.14);
  }

  popper() {
    const at = this.audio.currentTime;
    this.rustle(at, 0.22, 2600, 500, 0.5);
    this.rustle(at + 0.1, 1.6, 5200, 2600, 0.06);
  }
}
