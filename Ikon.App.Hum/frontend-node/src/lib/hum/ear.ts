import { makePitchFinder, makeResampler, RATE, type Frame } from './hearing/pitch';

export type EarProblem = 'denied' | 'missing' | 'broken';

const LONGEST_SECONDS = 22;

/** Opens the microphone for one hum. The sound is read here, in the browser, and goes nowhere. */
export class Ear {
  onFrames: ((frames: Frame[]) => void) | null = null;
  readonly frames: Frame[] = [];
  /** performance.now() of the first sound. */
  startedAt = 0;
  private readonly pieces: Float32Array[] = [];
  private stream: MediaStream | null = null;
  private source: MediaStreamAudioSourceNode | null = null;
  private tap: AudioWorkletNode | null = null;
  private isClosed = false;

  constructor(private readonly context: AudioContext) {}

  get isFull() {
    return this.frames.length >= LONGEST_SECONDS * 100;
  }

  /** The hum itself, at RATE samples a second. */
  get sound(): Float32Array {
    const all = new Float32Array(this.pieces.reduce((n, p) => n + p.length, 0));
    let at = 0;
    for (const piece of this.pieces) {
      all.set(piece, at);
      at += piece.length;
    }
    return all;
  }

  /** isWithBand: the band goes on playing, so its sound has to be taken out of the microphone's. */
  async open(isWithBand: boolean): Promise<EarProblem | null> {
    if (!navigator.mediaDevices) return 'missing';
    try {
      // What makes speech clearer cuts a hum to pieces, so it is off
      this.stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: isWithBand, noiseSuppression: false, autoGainControl: false, channelCount: 1 } });
    } catch (e) {
      const name = e instanceof DOMException ? e.name : '';
      return name === 'NotAllowedError' ? 'denied' : name === 'NotFoundError' ? 'missing' : 'broken';
    }
    try {
      await this.context.resume();
      await this.context.audioWorklet.addModule('/hum-ear.js');
      if (this.isClosed) {
        this.close();
        return null;
      }
      this.source = this.context.createMediaStreamSource(this.stream);
      this.tap = new AudioWorkletNode(this.context, 'hum-ear', { numberOfOutputs: 0 });
      const resample = makeResampler(this.context.sampleRate);
      const find = makePitchFinder();
      this.tap.port.onmessage = ({ data }: MessageEvent<Float32Array>) => {
        if (this.isClosed || this.isFull) return;
        if (this.startedAt === 0) this.startedAt = performance.now() - (data.length / this.context.sampleRate) * 1000;
        const piece = resample(data);
        this.pieces.push(piece);
        const frames = find(piece);
        this.frames.push(...frames);
        this.onFrames?.(frames);
      };
      this.source.connect(this.tap);
      return null;
    } catch (e) {
      console.warn('The microphone could not be read:', e);
      this.close();
      return 'broken';
    }
  }

  close() {
    this.isClosed = true;
    this.source?.disconnect();
    if (this.tap) this.tap.port.onmessage = null;
    this.stream?.getTracks().forEach((t) => t.stop());
  }

  static readonly rate = RATE;
}
