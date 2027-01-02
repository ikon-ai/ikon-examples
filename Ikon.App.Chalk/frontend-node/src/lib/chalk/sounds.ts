let ctx: AudioContext | null = null;
let chalk: GainNode | null = null;

/** A browser plays sound only after somebody has pressed something. */
export function wake() {
  if (ctx) return;
  ctx = new AudioContext();
  const noise = ctx.createBuffer(1, ctx.sampleRate, ctx.sampleRate);
  const samples = noise.getChannelData(0);
  for (let i = 0; i < samples.length; i++) samples[i] = Math.random() * 2 - 1;
  const source = ctx.createBufferSource();
  source.buffer = noise;
  source.loop = true;
  const band = ctx.createBiquadFilter();
  band.type = 'bandpass';
  band.frequency.value = 3400;
  band.Q.value = 0.9;
  chalk = ctx.createGain();
  chalk.gain.value = 0;
  source.connect(band).connect(chalk).connect(ctx.destination);
  source.start();
}

/** The sound of chalk on stone, from 0 to 1 by how fast it goes. It stays well under the voice. */
export function scratch(fast: number) {
  if (ctx && chalk) chalk.gain.setTargetAtTime(fast * 0.022, ctx.currentTime, 0.03);
}

/** Three notes for something that was found out. */
export function chime() {
  if (!ctx) return;
  [523.25, 659.25, 783.99].forEach((note, i) => {
    const [tone, loud] = [ctx!.createOscillator(), ctx!.createGain()];
    const at = ctx!.currentTime + i * 0.09;
    tone.type = 'triangle';
    tone.frequency.value = note;
    loud.gain.setValueAtTime(0, at);
    loud.gain.linearRampToValueAtTime(0.09, at + 0.01);
    loud.gain.exponentialRampToValueAtTime(0.0001, at + 0.7);
    tone.connect(loud).connect(ctx!.destination);
    tone.start(at);
    tone.stop(at + 0.75);
  });
}
