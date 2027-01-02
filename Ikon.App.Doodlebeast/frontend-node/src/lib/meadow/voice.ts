import { type Voice, random } from './types';

let audio: AudioContext | null = null;

/** Sound needs a press first, so the first touch of the page opens it. A screen nobody touches stays silent. */
export function wake(): void {
  try {
    audio ??= new AudioContext();
    if (audio.state === 'suspended') void audio.resume();
  } catch {
    // A browser without sound still shows the words
  }
}

interface Throat {
  wave: OscillatorType;
  low: number;
  high: number;
  /** Seconds for a syllable. */
  beat: number;
  /** How much each syllable slides, as a share of its pitch. */
  slide: number;
  muffle: number;
}

const THROATS: Record<Voice, Throat> = {
  Squeaky: { wave: 'triangle', low: 620, high: 1050, beat: 0.075, slide: 0.25, muffle: 5000 },
  Growly: { wave: 'sawtooth', low: 85, high: 150, beat: 0.12, slide: -0.2, muffle: 700 },
  Singing: { wave: 'sine', low: 330, high: 660, beat: 0.14, slide: 0, muffle: 4000 },
  Whispery: { wave: 'triangle', low: 420, high: 560, beat: 0.1, slide: 0.05, muffle: 1200 },
  Booming: { wave: 'square', low: 70, high: 115, beat: 0.16, slide: -0.1, muffle: 420 },
  Croaky: { wave: 'square', low: 120, high: 190, beat: 0.09, slide: 0.35, muffle: 900 },
};

const SCALE = [0, 2, 4, 7, 9, 12];

/** A creature says a line: it babbles in its voice, a syllable for every few letters. It reads nothing aloud. */
export function babble(voice: Voice, text: string, seed: number): void {
  if (!audio || audio.state !== 'running') return;
  const throat = THROATS[voice] ?? THROATS.Squeaky;
  const next = random(seed + text.length * 31);
  const count = Math.max(2, Math.min(12, Math.round(text.length / 3.2)));
  const out = audio.createGain();
  const filter = audio.createBiquadFilter();
  filter.type = 'lowpass';
  filter.frequency.value = throat.muffle;
  out.gain.value = voice === 'Whispery' ? 0.035 : 0.06;
  filter.connect(out).connect(audio.destination);
  let at = audio.currentTime + 0.02;

  for (let i = 0; i < count; i++) {
    const tone = audio.createOscillator();
    const gain = audio.createGain();
    const pitch = voice === 'Singing' ? throat.low * 2 ** (SCALE[Math.floor(next() * SCALE.length)]! / 12) : throat.low + next() * (throat.high - throat.low);
    const beat = throat.beat * (0.8 + next() * 0.5);
    tone.type = throat.wave;
    tone.frequency.setValueAtTime(pitch, at);
    tone.frequency.linearRampToValueAtTime(pitch * (1 + throat.slide), at + beat);
    gain.gain.setValueAtTime(0, at);
    gain.gain.linearRampToValueAtTime(1, at + 0.012);
    gain.gain.exponentialRampToValueAtTime(0.001, at + beat);
    tone.connect(gain).connect(filter);
    tone.start(at);
    tone.stop(at + beat + 0.02);
    at += beat * (text[i * 3] === ' ' ? 1.5 : 1.05);
  }
}

/** The pop of a creature that is poked. */
export function pop(): void {
  if (!audio || audio.state !== 'running') return;
  const tone = audio.createOscillator();
  const gain = audio.createGain();
  const at = audio.currentTime;
  tone.type = 'sine';
  tone.frequency.setValueAtTime(320, at);
  tone.frequency.exponentialRampToValueAtTime(720, at + 0.09);
  gain.gain.setValueAtTime(0.09, at);
  gain.gain.exponentialRampToValueAtTime(0.001, at + 0.14);
  tone.connect(gain).connect(audio.destination);
  tone.start(at);
  tone.stop(at + 0.16);
}

/** Paper being peeled off paper, when a creature climbs off its sheet. */
export function rustle(): void {
  if (!audio || audio.state !== 'running') return;
  const length = Math.round(audio.sampleRate * 0.5);
  const buffer = audio.createBuffer(1, length, audio.sampleRate);
  const data = buffer.getChannelData(0);
  const next = random(5);
  for (let i = 0; i < length; i++) data[i] = (next() * 2 - 1) * (1 - i / length) * (0.4 + 0.6 * Math.abs(Math.sin(i / 900)));
  const source = audio.createBufferSource();
  const filter = audio.createBiquadFilter();
  const gain = audio.createGain();
  filter.type = 'bandpass';
  filter.frequency.value = 2600;
  gain.gain.value = 0.05;
  source.buffer = buffer;
  source.connect(filter).connect(gain).connect(audio.destination);
  source.start();
}
