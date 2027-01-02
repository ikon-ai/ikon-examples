/** The sound effects, made in the browser. Each one gets the context, where to play and when to start. The names are those of the enum Sound in Game.cs. */
type Effect = (c: AudioContext, out: AudioNode, at: number) => void;

let noise: AudioBuffer | null = null;

function noiseOf(c: AudioContext): AudioBuffer {
  if (!noise) {
    noise = c.createBuffer(1, c.sampleRate * 2, c.sampleRate);
    const data = noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
  }
  return noise;
}

/** A level that rises at once and dies away. */
function fading(c: AudioContext, out: AudioNode, at: number, loud: number, long: number, rise = 0.008): GainNode {
  const level = c.createGain();
  level.gain.setValueAtTime(0.0001, at);
  level.gain.exponentialRampToValueAtTime(loud, at + rise);
  level.gain.exponentialRampToValueAtTime(0.0001, at + long);
  level.connect(out);
  return level;
}

/** A tone that slides through the given pitches in equal steps. */
function tone(c: AudioContext, out: AudioNode, at: number, wave: OscillatorType, pitches: number[], long: number, loud: number, rise?: number): OscillatorNode {
  const osc = c.createOscillator();
  osc.type = wave;
  osc.frequency.setValueAtTime(pitches[0], at);
  pitches.slice(1).forEach((pitch, i) => osc.frequency.exponentialRampToValueAtTime(pitch, at + (long * (i + 1)) / (pitches.length - 1)));
  osc.connect(fading(c, out, at, loud, long, rise));
  osc.start(at);
  osc.stop(at + long + 0.05);
  return osc;
}

/** Noise through a filter that slides through the given pitches. */
function hiss(c: AudioContext, out: AudioNode, at: number, kind: BiquadFilterType, pitches: number[], long: number, loud: number, q = 1, rise?: number): void {
  const source = c.createBufferSource();
  source.buffer = noiseOf(c);
  source.loop = true;
  const filter = c.createBiquadFilter();
  filter.type = kind;
  filter.Q.value = q;
  filter.frequency.setValueAtTime(pitches[0], at);
  pitches.slice(1).forEach((pitch, i) => filter.frequency.exponentialRampToValueAtTime(pitch, at + (long * (i + 1)) / (pitches.length - 1)));
  source.connect(filter).connect(fading(c, out, at, loud, long, rise));
  source.start(at, Math.random());
  source.stop(at + long + 0.05);
}

/** Makes a tone tremble by so many cents. */
function tremble(c: AudioContext, osc: OscillatorNode, at: number, speed: number, cents: number, long: number): void {
  const shake = c.createOscillator();
  const depth = c.createGain();
  shake.frequency.value = speed;
  depth.gain.setValueAtTime(cents, at);
  depth.gain.linearRampToValueAtTime(cents * 0.15, at + long);
  shake.connect(depth).connect(osc.detune);
  shake.start(at);
  shake.stop(at + long + 0.05);
}

/** A brass note: a saw behind a filter that opens and closes. */
function brass(c: AudioContext, out: AudioNode, at: number, pitches: number[], long: number, loud: number, wobble = 0): void {
  const mouth = c.createBiquadFilter();
  mouth.type = 'lowpass';
  mouth.Q.value = 4;
  mouth.frequency.setValueAtTime(350, at);
  mouth.frequency.linearRampToValueAtTime(1500, at + Math.min(0.12, long * 0.4));
  mouth.frequency.linearRampToValueAtTime(450, at + long);
  mouth.connect(out);
  const osc = tone(c, mouth, at, 'sawtooth', pitches, long, loud, 0.03);
  if (wobble > 0) tremble(c, osc, at, 5.5, wobble, long * 4);
}

const EFFECTS: Record<string, Effect> = {
  Boing: (c, out, at) => {
    tremble(c, tone(c, out, at, 'triangle', [130, 330, 260], 1, 0.5), at, 13, 420, 1);
    tone(c, out, at, 'sine', [90, 60], 0.12, 0.5);
  },
  Splash: (c, out, at) => {
    hiss(c, out, at, 'bandpass', [1800, 500, 300], 1, 0.7, 0.6);
    tone(c, out, at, 'sine', [160, 50], 0.25, 0.5);
    for (let i = 0; i < 7; i++) tone(c, out, at + 0.2 + i * 0.09 * (0.6 + Math.random()), 'sine', [380 + Math.random() * 300, 900 + Math.random() * 500], 0.07, 0.12);
  },
  Crash: (c, out, at) => {
    hiss(c, out, at, 'highpass', [900, 2500], 0.7, 0.5);
    tone(c, out, at, 'sine', [140, 38], 0.35, 0.8);
    for (let i = 0; i < 9; i++) tone(c, out, at + 0.05 + i * 0.07 * (0.7 + Math.random() * 0.6), 'square', [700 + Math.random() * 1900, 500], 0.09, 0.05);
  },
  Pop: (c, out, at) => void tone(c, out, at, 'sine', [280, 950], 0.09, 0.45),
  Whoosh: (c, out, at) => hiss(c, out, at, 'bandpass', [300, 2600, 400], 0.55, 0.5, 1.4, 0.22),
  SlideUp: (c, out, at) => tremble(c, tone(c, out, at, 'sine', [320, 1500], 0.75, 0.32, 0.05), at, 7, 60, 0.75),
  SlideDown: (c, out, at) => tremble(c, tone(c, out, at, 'sine', [1500, 260], 0.95, 0.32, 0.05), at, 7, 60, 0.95),
  Trombone: (c, out, at) => {
    [233, 220, 208].forEach((pitch, i) => brass(c, out, at + i * 0.3, [pitch, pitch * 0.97], 0.28, 0.32));
    brass(c, out, at + 0.9, [196, 185], 1.1, 0.36, 45);
  },
  Tada: (c, out, at) => {
    [196, 262, 330, 392].forEach((pitch) => brass(c, out, at, [pitch, pitch], 0.16, 0.13));
    [262, 330, 392, 523, 659].forEach((pitch) => brass(c, out, at + 0.2, [pitch, pitch], 1.1, 0.13, 12));
    hiss(c, out, at + 0.2, 'highpass', [5000, 7000], 0.9, 0.1);
  },
  Splat: (c, out, at) => {
    hiss(c, out, at, 'lowpass', [2200, 200], 0.28, 0.9, 5);
    tone(c, out, at, 'sine', [320, 70], 0.2, 0.7);
    tone(c, out, at + 0.35, 'sine', [500, 900], 0.06, 0.15);
  },
  Squeak: (c, out, at) => [0, 0.2].forEach((later) => tone(c, out, at + later, 'triangle', [1300, 2100, 1600], 0.15, 0.2, 0.03)),
  Rumble: (c, out, at) => {
    hiss(c, out, at, 'lowpass', [110, 180, 70], 1.5, 1, 2, 0.3);
    tremble(c, tone(c, out, at, 'triangle', [48, 40], 1.5, 0.7, 0.2), at, 17, 300, 1.5);
  },
  Ding: (c, out, at) => [1568, 3136, 4390].forEach((pitch, i) => tone(c, out, at, 'sine', [pitch, pitch], 1.2 / (i + 1), 0.25 / (i + 1))),
  Honk: (c, out, at) => [0, 0.24].forEach((later) => [233, 294].forEach((pitch) => brass(c, out, at + later, [pitch, pitch * 0.96], 0.18, 0.24))),
  Tiptoe: (c, out, at) => [330, 392, 370, 440, 415, 494].forEach((pitch, i) => tone(c, out, at + i * 0.16, 'triangle', [pitch, pitch], 0.12, 0.3)),
  Drumroll: (c, out, at) => {
    for (let i = 0; i < 26; i++) hiss(c, out, at + i * 0.04, 'bandpass', [1700, 1100], 0.05, 0.1 + i * 0.012, 0.8);
    hiss(c, out, at + 1.06, 'highpass', [4000, 6500], 0.9, 0.35);
  },
};

let shared: AudioContext | null = null;
let master: AudioNode | null = null;

/** The one audio context of the page. A browser lets it sound only after a press, so any press or key wakes it. */
function context(): AudioContext {
  shared ??= new AudioContext();
  return shared;
}

/** Everything goes through one limiter, so that an effect under the narrator doesn't crackle. */
function output(c: AudioContext): AudioNode {
  if (!master) {
    const limiter = c.createDynamicsCompressor();
    limiter.threshold.value = -10;
    limiter.knee.value = 4;
    limiter.ratio.value = 16;
    limiter.attack.value = 0.002;
    limiter.release.value = 0.15;
    const level = c.createGain();
    level.gain.value = 0.75;
    limiter.connect(level).connect(c.destination);
    master = limiter;
  }
  return master;
}

if (typeof document !== 'undefined') {
  const wake = () => {
    if (context().state === 'suspended') void context().resume();
  };
  document.addEventListener('pointerdown', wake, { capture: true });
  document.addEventListener('keydown', wake, { capture: true });
}

const voices = new Map<string, Promise<AudioBuffer | null>>();

/** Loads what the narrator says, so that it starts at once when its turn comes. */
export function prepare(url: string): Promise<AudioBuffer | null> {
  const known = voices.get(url);
  if (known) return known;
  const loading = fetch(url)
    .then(async (response) => {
      if (!response.ok) throw new Error(`${url} answered ${response.status}`);
      return context().decodeAudioData(await response.arrayBuffer());
    })
    .catch((error: unknown) => {
      // The words are on the page, so the comic goes on without this line. Another play tries again
      console.warn('A line of the narrator did not load', error);
      voices.delete(url);
      return null;
    });
  voices.set(url, loading);
  return loading;
}

/** A voice that comes later than this has missed its moment. */
const LATEST_VOICE = 3;

/** Plays an effect and then the narrator over what is left of it. Returns how to stop them. */
export function play(effect: string, voice: string, beforeWords: number): () => void {
  const c = context();
  if (c.state === 'closed') return () => undefined;
  const effects = c.createGain();
  effects.gain.value = 0.8;
  effects.connect(output(c));
  const words = c.createGain();
  words.gain.value = 1.1;
  words.connect(output(c));
  let isStopped = false;
  const start = c.currentTime + 0.03;
  if (c.state === 'running') EFFECTS[effect]?.(c, effects, start);
  if (voice) {
    void prepare(voice).then((buffer) => {
      if (isStopped || !buffer || c.currentTime > start + LATEST_VOICE) return;
      const source = c.createBufferSource();
      source.buffer = buffer;
      source.connect(words);
      const at = Math.max(c.currentTime, start + beforeWords);
      source.start(at);
      effects.gain.setTargetAtTime(0.3, at, 0.08);
    });
  }
  return () => {
    isStopped = true;
    [effects, words].forEach((bus) => {
      bus.gain.setTargetAtTime(0, c.currentTime, 0.05);
      setTimeout(() => bus.disconnect(), 400);
    });
  };
}
