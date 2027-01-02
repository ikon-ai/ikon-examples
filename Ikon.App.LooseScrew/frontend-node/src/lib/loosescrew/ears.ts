/**
 * Hands-free listening. The microphone's sound stays on this device, where it is cut into pieces: a piece begins when it gets louder than the room and ends
 * after a short silence. Only such a piece is handed on, as 16-bit samples at 16,000 a second, and never more than a few seconds of it.
 */
const RATE = 16000;
// A quick "no" or "back" is about a fifth of a second of loud sound. A knock or a click is shorter
const SHORTEST = 0.15;
const LONGEST = 7.5;
const SILENCE = 0.65;
const BEFORE = 0.3;

export type EarEvent = { kind: 'piece'; sound: string } | { kind: 'level'; level: number; isHearing: boolean } | { kind: 'toolong' } | { kind: 'failed' };

function base64(samples: Int16Array): string {
  const bytes = new Uint8Array(samples.buffer, samples.byteOffset, samples.byteLength);
  let text = '';
  for (let at = 0; at < bytes.length; at += 0x8000) text += String.fromCharCode(...bytes.subarray(at, at + 0x8000));
  return btoa(text);
}

export class Ears {
  private stream: MediaStream | null = null;
  private context: AudioContext | null = null;
  private node: AudioWorkletNode | null = null;
  private isClosed = false;
  private deafUntil = 0;
  private floor = 0.004;
  private piece: number[] = [];
  private before: number[] = [];
  private isHearing = false;
  private quiet = 0;
  private carry = 0;
  private carried = 0;
  private count = 0;

  constructor(private readonly tell: (event: EarEvent) => void) {}

  /** Stops listening while the app's own voice is talking. What was being heard is dropped. */
  deafFor(milliseconds: number): void {
    this.deafUntil = Math.max(this.deafUntil, performance.now() + milliseconds);
    this.reset();
  }

  async open(): Promise<void> {
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true, channelCount: 1 }, video: false });
      if (this.isClosed) {
        stream.getTracks().forEach((track) => track.stop());
        return;
      }
      this.stream = stream;
      const context = new AudioContext();
      this.context = context;
      const source = context.createMediaStreamSource(stream);
      // The worklet (public/loosescrew-ear.js) only passes the samples on, in blocks
      await context.audioWorklet.addModule('/loosescrew-ear.js');
      if (this.isClosed) return;
      const node = new AudioWorkletNode(context, 'loosescrew-ear', { numberOfInputs: 1, numberOfOutputs: 0 });
      this.node = node;
      node.port.onmessage = (event: MessageEvent<Float32Array>) => this.hear(event.data, context.sampleRate);
      source.connect(node);
      await context.resume();
    } catch {
      // No microphone, the person said no, or the browser can't run the listener: the page says so and the buttons go on working
      this.tell({ kind: 'failed' });
    }
  }

  close(): void {
    this.isClosed = true;
    if (this.node) this.node.port.onmessage = null;
    this.node?.disconnect();
    this.stream?.getTracks().forEach((track) => track.stop());
    void this.context?.close().catch(() => undefined); // Closing twice throws, and there is nothing left to close
    this.stream = null;
    this.context = null;
    this.node = null;
  }

  private reset(): void {
    this.piece = [];
    this.isHearing = false;
    this.quiet = 0;
  }

  private hear(block: Float32Array, rate: number): void {
    if (this.isClosed) return;
    const step = rate / RATE;
    const samples: number[] = [];
    let sum = 0;

    // Down to 16,000 samples a second, by the mean of the samples that fall into each one
    for (const sample of block) {
      sum += sample * sample;
      this.carry += sample;
      this.carried++;
      this.count += 1;
      if (this.count >= step) {
        samples.push(this.carry / this.carried);
        this.count -= step;
        this.carry = 0;
        this.carried = 0;
      }
    }

    const level = Math.sqrt(sum / block.length);
    const seconds = block.length / rate;

    if (performance.now() < this.deafUntil) {
      this.tell({ kind: 'level', level: 0, isHearing: false });
      return;
    }

    const threshold = Math.max(0.014, this.floor * 3.2);
    const isLoud = level > threshold;
    if (!this.isHearing) this.floor = this.floor * 0.95 + Math.min(level, 0.05) * 0.05;

    if (!this.isHearing && isLoud) {
      this.isHearing = true;
      this.piece = [...this.before];
      this.quiet = 0;
    }

    if (this.isHearing) {
      this.piece.push(...samples);
      this.quiet = isLoud ? 0 : this.quiet + seconds;
      const length = this.piece.length / RATE;

      if (length > LONGEST) {
        // Sound without a pause is a machine or a conversation, and no command: none of it is sent
        this.reset();
        this.floor = Math.min(0.05, level);
        this.tell({ kind: 'toolong' });
      } else if (this.quiet >= SILENCE) {
        const spoken = length - this.quiet - BEFORE;
        const piece = this.piece;
        this.reset();
        if (spoken >= SHORTEST) {
          const sound = new Int16Array(piece.length);
          piece.forEach((sample, i) => (sound[i] = Math.max(-1, Math.min(1, sample)) * 32767));
          this.tell({ kind: 'piece', sound: base64(sound) });
        }
      }
    }

    this.before = [...this.before, ...samples].slice(-Math.round(BEFORE * RATE));
    this.tell({ kind: 'level', level: Math.min(1, level / 0.12), isHearing: this.isHearing });
  }
}
