/** The small sounds of the court, made in the browser: the gavel, the reporter's keys and the cheer. */
export class Sounds {
  private context: AudioContext | null = null;
  isOn = true;

  /** A browser lets a page be heard only after a press or a key. */
  wake() {
    this.context ??= new AudioContext();
    if (this.context.state === 'suspended') void this.context.resume();
  }

  private noise(c: AudioContext, long: number): AudioBufferSourceNode {
    const buffer = c.createBuffer(1, Math.ceil(c.sampleRate * long), c.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < data.length; i++) {
      data[i] = (Math.random() * 2 - 1) * (1 - i / data.length);
    }
    const source = c.createBufferSource();
    source.buffer = buffer;
    return source;
  }

  /** A thump of card on felt, with a low knock under it. */
  gavel() {
    const c = this.context;
    if (!this.isOn || c?.state !== 'running') return;
    const now = c.currentTime;
    const knock = c.createOscillator();
    const loud = c.createGain();
    knock.frequency.setValueAtTime(170, now);
    knock.frequency.exponentialRampToValueAtTime(52, now + 0.16);
    loud.gain.setValueAtTime(0.5, now);
    loud.gain.exponentialRampToValueAtTime(0.0001, now + 0.28);
    knock.connect(loud).connect(c.destination);
    knock.start(now);
    knock.stop(now + 0.3);
    const slap = this.noise(c, 0.09);
    const low = c.createBiquadFilter();
    low.type = 'lowpass';
    low.frequency.value = 1400;
    const slapLoud = c.createGain();
    slapLoud.gain.value = 0.28;
    slap.connect(low).connect(slapLoud).connect(c.destination);
    slap.start(now);
  }

  /** A few keys of a typewriter. */
  keys() {
    const c = this.context;
    if (!this.isOn || c?.state !== 'running') return;
    for (let i = 0; i < 7; i++) {
      const at = c.currentTime + i * 0.085 + Math.random() * 0.03;
      const click = this.noise(c, 0.025);
      const high = c.createBiquadFilter();
      high.type = 'bandpass';
      high.frequency.value = 2600 + Math.random() * 900;
      const loud = c.createGain();
      loud.gain.value = 0.07;
      click.connect(high).connect(loud).connect(c.destination);
      click.start(at);
    }
  }

  /** Four rising notes, for the winner. */
  cheer() {
    const c = this.context;
    if (!this.isOn || c?.state !== 'running') return;
    [523, 659, 784, 1047].forEach((tone, i) => {
      const at = c.currentTime + i * 0.09;
      const voice = c.createOscillator();
      const loud = c.createGain();
      voice.type = 'triangle';
      voice.frequency.value = tone;
      loud.gain.setValueAtTime(0.0001, at);
      loud.gain.exponentialRampToValueAtTime(0.1, at + 0.02);
      loud.gain.exponentialRampToValueAtTime(0.0001, at + 0.5);
      voice.connect(loud).connect(c.destination);
      voice.start(at);
      voice.stop(at + 0.55);
    });
  }

  close() {
    void this.context?.close();
  }
}
