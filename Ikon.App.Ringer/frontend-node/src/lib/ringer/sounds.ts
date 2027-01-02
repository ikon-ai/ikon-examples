/** The sound effects, made in the browser. Each one gets the context, where to play and when to start. The names are those of the enum Sound in StageNodes.cs. */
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

/** A plucked note of a vibraphone. */
function bell(c: AudioContext, out: AudioNode, at: number, pitch: number, long: number, loud: number): void {
  tone(c, out, at, 'sine', [pitch, pitch], long, loud);
  tone(c, out, at, 'sine', [pitch * 4, pitch * 4], long * 0.25, loud * 0.35);
}

/** One "ha" of the Ringer: a buzz through two mouth-shaped filters. */
function ha(c: AudioContext, out: AudioNode, at: number, pitch: number, loud: number): void {
  for (const [form, part] of [[760, 1], [1250, 0.55]]) {
    const mouth = c.createBiquadFilter();
    mouth.type = 'bandpass';
    mouth.frequency.value = form;
    mouth.Q.value = 6;
    mouth.connect(out);
    tone(c, mouth, at, 'sawtooth', [pitch * 1.15, pitch * 0.8], 0.15, loud * part, 0.02);
  }
  hiss(c, out, at - 0.02 > 0 ? at - 0.02 : at, 'bandpass', [1500, 900], 0.07, loud * 0.12, 1);
}

const EFFECTS: Record<string, Effect> = {
  Pop: (c, out, at) => void tone(c, out, at, 'sine', [260, 880], 0.09, 0.45),
  Ding: (c, out, at) => [659, 988].forEach((pitch, i) => bell(c, out, at + i * 0.09, pitch, 0.8, 0.3)),
  Whoosh: (c, out, at) => hiss(c, out, at, 'bandpass', [300, 2600, 400], 0.55, 0.45, 1.4, 0.22),
  Drumroll: (c, out, at) => {
    for (let i = 0; i < 44; i++) hiss(c, out, at + i * 0.04, 'bandpass', [1500, 900], 0.05, 0.05 + i * 0.009, 0.8);
    for (let i = 0; i < 4; i++) [0, 0.16].forEach((later) => tone(c, out, at + i * 0.46 + later, 'sine', [78, 44], 0.16, 0.75));
  },
  Fooled: (c, out, at) => {
    tone(c, out, at, 'sine', [150, 42], 0.4, 0.85);
    hiss(c, out, at, 'highpass', [3500, 6500], 1, 0.28);
    [233, 294, 349, 466].forEach((pitch) => brass(c, out, at, [pitch, pitch], 0.5, 0.15, 14));
    [0.55, 0.72, 0.89, 1.06, 1.26].forEach((later, i) => ha(c, out, at + later, 190 - i * 12, 1.3));
  },
  Caught: (c, out, at) => {
    hiss(c, out, at, 'highpass', [3500, 6500], 0.8, 0.22);
    [523, 659, 784, 1047].forEach((pitch, i) => bell(c, out, at + i * 0.07, pitch, 1, 0.24));
    [233, 220, 208].forEach((pitch, i) => brass(c, out, at + 0.45 + i * 0.24, [pitch, pitch * 0.97], 0.22, 0.22));
    brass(c, out, at + 1.17, [185, 165], 0.9, 0.26, 45);
  },
  Start: (c, out, at) => {
    [196, 247, 294, 392, 494].forEach((pitch, i) => bell(c, out, at + i * 0.08, pitch, 0.7, 0.24));
    hiss(c, out, at, 'bandpass', [400, 3200], 0.45, 0.3, 1.2, 0.3);
  },
  Tada: (c, out, at) => {
    [196, 262, 330, 392].forEach((pitch) => brass(c, out, at, [pitch, pitch], 0.16, 0.13));
    [262, 330, 392, 523, 659].forEach((pitch) => brass(c, out, at + 0.2, [pitch, pitch], 1.3, 0.13, 12));
    hiss(c, out, at + 0.2, 'highpass', [5000, 7000], 1.1, 0.12);
  },
};

let shared: AudioContext | null = null;
let master: AudioNode | null = null;
let music: GainNode | null = null;
let isMusicWanted = false;

const MUSIC = '/sounds/caper.mp3';
const MUSIC_LEVEL = 0.16;

/** The one audio context of the page. A browser lets it sound only after a press, so any press or key wakes it. */
function context(): AudioContext {
  shared ??= new AudioContext();
  return shared;
}

/** Everything goes through one limiter, so that an effect under the voice doesn't crackle. */
function output(c: AudioContext): AudioNode {
  if (!master) {
    const limiter = c.createDynamicsCompressor();
    limiter.threshold.value = -10;
    limiter.knee.value = 4;
    limiter.ratio.value = 16;
    limiter.attack.value = 0.002;
    limiter.release.value = 0.15;
    const level = c.createGain();
    level.gain.value = 0.8;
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

const loaded = new Map<string, Promise<AudioBuffer | null>>();

function load(url: string): Promise<AudioBuffer | null> {
  const known = loaded.get(url);
  if (known) return known;
  const loading = fetch(url)
    .then(async (response) => {
      if (!response.ok) throw new Error(`${url} answered ${response.status}`);
      return context().decodeAudioData(await response.arrayBuffer());
    })
    .catch((error: unknown) => {
      // The words are on the page, so the game goes on without this sound. Another play tries again
      console.warn('A sound did not load', error);
      loaded.delete(url);
      return null;
    });
  loaded.set(url, loading);
  return loading;
}

let stopVoice: (() => void) | null = null;

/** Plays an effect, a voice or both. A new voice ends the one before. */
export function play(effect: string, voice: string): void {
  const c = context();
  if (c.state !== 'running') return;
  if (effect) {
    const effects = c.createGain();
    effects.gain.value = 0.75;
    effects.connect(output(c));
    EFFECTS[effect]?.(c, effects, c.currentTime + 0.03);
  }
  if (!voice) return;
  stopVoice?.();
  let isStopped = false;
  let source: AudioBufferSourceNode | null = null;
  stopVoice = () => {
    isStopped = true;
    source?.stop();
  };
  void load(voice).then((buffer) => {
    if (isStopped || !buffer) return;
    source = c.createBufferSource();
    source.buffer = buffer;
    const words = c.createGain();
    words.gain.value = 1.25;
    source.connect(words).connect(output(c));
    source.start(c.currentTime + 0.35);
    music?.gain.setTargetAtTime(MUSIC_LEVEL * 0.3, c.currentTime + 0.25, 0.1);
    source.onended = () => music?.gain.setTargetAtTime(isMusicWanted ? MUSIC_LEVEL : 0, c.currentTime, 0.3);
  });
}

/** The caper under the game. It goes quiet and comes back where it was. */
export function setMusic(isOn: boolean): void {
  isMusicWanted = isOn;
  if (!isOn && !music) return;
  const c = context();
  if (music) {
    music.gain.setTargetAtTime(isOn ? MUSIC_LEVEL : 0, c.currentTime, isOn ? 0.4 : 0.06);
    return;
  }
  const level = c.createGain();
  level.gain.value = 0;
  level.connect(output(c));
  music = level;
  void load(MUSIC).then((buffer) => {
    if (!buffer) return;
    const source = c.createBufferSource();
    source.buffer = buffer;
    source.loop = true;
    source.connect(level);
    source.start();
    level.gain.setTargetAtTime(isMusicWanted ? MUSIC_LEVEL : 0, c.currentTime, 0.4);
  });
}
