import type { Film } from './film';

const MUSIC = 0.75;
const MUSIC_UNDER_VOICE = 0.28;

let shared: AudioContext | null = null;

/** The one audio context of the page. A browser lets it sound only after a press, so any press wakes it. */
function context(): AudioContext {
  shared ??= new AudioContext();
  return shared;
}

if (typeof document !== 'undefined') document.addEventListener('pointerdown', () => void context().resume(), { capture: true });

async function load(url: string): Promise<AudioBuffer> {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url} answered ${response.status}`);
  return context().decodeAudioData(await response.arrayBuffer());
}

/** The narrator and the music of one film, and the clock its pictures follow. */
export class Sound {
  private startedAt = 0;
  private from = 0;
  private out: GainNode | null = null;
  playing = false;

  private constructor(
    private readonly film: Film,
    private readonly music: AudioBuffer | null,
    private readonly voices: AudioBuffer[],
  ) {}

  static async load(film: Film): Promise<Sound> {
    const [music, ...voices] = await Promise.all([film.music ? load(film.music) : null, ...film.voices.map((v) => load(v.url))]);
    return new Sound(film, music, voices as AudioBuffer[]);
  }

  get time(): number {
    return this.playing ? Math.min(this.film.seconds, this.from + context().currentTime - this.startedAt) : this.from;
  }

  /** Resolves to false when the browser wants a press first. */
  async play(from: number): Promise<boolean> {
    const ctx = context();
    // Without a press before it, resume never settles in some browsers
    await Promise.race([ctx.resume(), new Promise((resolve) => setTimeout(resolve, 300))]);
    if (ctx.state !== 'running') return false;
    this.pause();

    const now = ctx.currentTime + 0.05;
    const out = (this.out = ctx.createGain());
    out.connect(ctx.destination);
    if (this.music) {
      const level = ctx.createGain();
      level.connect(out);
      const at = (second: number) => now + Math.max(0, second - from);
      const speaking = this.film.voices.some((v) => from >= v.at && from < v.at + v.seconds);
      level.gain.setValueAtTime(speaking ? MUSIC_UNDER_VOICE : MUSIC, now);
      for (const voice of this.film.voices) {
        if (voice.at + voice.seconds <= from) continue;
        level.gain.setTargetAtTime(MUSIC_UNDER_VOICE, at(voice.at - 0.15), 0.06);
        level.gain.setTargetAtTime(MUSIC, at(voice.at + voice.seconds), 0.18);
      }
      this.schedule(this.music, level, 0, from, now);
    }
    this.film.voices.forEach((voice, i) => this.schedule(this.voices[i], out, voice.at, from, now));
    this.startedAt = now;
    this.from = from;
    this.playing = true;
    return true;
  }

  pause(): void {
    this.from = this.time;
    this.playing = false;
    this.out?.disconnect();
    this.out = null;
  }

  private schedule(buffer: AudioBuffer, to: AudioNode, at: number, from: number, now: number): void {
    const into = from - at;
    if (into >= buffer.duration) return;
    const source = context().createBufferSource();
    source.buffer = buffer;
    source.connect(to);
    source.start(now + Math.max(0, -into), Math.max(0, into));
  }
}
