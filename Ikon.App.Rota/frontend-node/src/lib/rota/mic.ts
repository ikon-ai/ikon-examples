/**
 * One press of the microphone. The sound stays on this device while it is recorded, as 16-bit samples at 16,000 a second, and is handed on whole when the person stops
 * or when the longest length is reached, cut at that length. Nothing is sent while it records.
 */
const RATE = 16000;

function base64(samples: Int16Array): string {
  const bytes = new Uint8Array(samples.buffer, samples.byteOffset, samples.byteLength);
  let text = '';
  for (let at = 0; at < bytes.length; at += 0x8000) text += String.fromCharCode(...bytes.subarray(at, at + 0x8000));
  return btoa(text);
}

export class Recording {
  private stream: MediaStream | null = null;
  private context: AudioContext | null = null;
  private node: AudioWorkletNode | null = null;
  private samples: number[] = [];
  private isClosed = false;
  private carry = 0;
  private carried = 0;
  private count = 0;

  /**
   * @param longest Seconds after which the recording ends by itself.
   * @param onFull Called once when the longest length is reached.
   * @param onLevel How loud it is now, from 0 to 1.
   */
  constructor(
    private readonly longest: number,
    private readonly onFull: () => void,
    private readonly onLevel: (level: number) => void,
  ) {}

  /** @returns False when there is no microphone, the person said no, or the browser can't record. */
  async open(): Promise<boolean> {
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true, channelCount: 1 }, video: false });
      if (this.isClosed) {
        stream.getTracks().forEach((track) => track.stop());
        return false;
      }
      this.stream = stream;
      const context = new AudioContext();
      this.context = context;
      const source = context.createMediaStreamSource(stream);
      // The worklet (public/rota-ear.js) only passes the samples on, in blocks
      await context.audioWorklet.addModule('/rota-ear.js');
      if (this.isClosed) return false;
      const node = new AudioWorkletNode(context, 'rota-ear', { numberOfInputs: 1, numberOfOutputs: 0 });
      this.node = node;
      node.port.onmessage = (event: MessageEvent<Float32Array>) => this.hear(event.data, context.sampleRate);
      source.connect(node);
      await context.resume();
      return true;
    } catch {
      // The page says that the microphone can't be used, and typing goes on working
      this.close();
      return false;
    }
  }

  /** Stops recording and lets go of the microphone. @returns What was recorded, in base64, or an empty string. */
  close(): string {
    const wasClosed = this.isClosed;
    this.isClosed = true;
    if (this.node) this.node.port.onmessage = null;
    this.node?.disconnect();
    this.stream?.getTracks().forEach((track) => track.stop());
    void this.context?.close().catch(() => undefined); // Closing twice throws, and there is nothing left to close
    this.stream = null;
    this.context = null;
    this.node = null;
    if (wasClosed) return '';
    // The block of sound that reached the longest length ran a little over it: what is handed on ends at the longest
    const kept = this.samples.slice(0, Math.floor(this.longest * RATE));
    const sound = new Int16Array(kept.length);
    kept.forEach((sample, i) => (sound[i] = Math.max(-1, Math.min(1, sample)) * 32767));
    this.samples = [];
    return base64(sound);
  }

  private hear(block: Float32Array, rate: number): void {
    if (this.isClosed) return;
    const step = rate / RATE;
    let sum = 0;

    // Down to 16,000 samples a second, by the mean of the samples that fall into each one
    for (const sample of block) {
      sum += sample * sample;
      this.carry += sample;
      this.carried++;
      this.count += 1;
      if (this.count >= step) {
        this.samples.push(this.carry / this.carried);
        this.count -= step;
        this.carry = 0;
        this.carried = 0;
      }
    }

    this.onLevel(Math.min(1, Math.sqrt(sum / block.length) / 0.12));
    if (this.samples.length >= this.longest * RATE) this.onFull();
  }
}
