import { PaperSounds } from './paper-sounds';

/** Plays the song, and knows to the millisecond which moment of it is heard now. */
export class Player {
  readonly audio = new AudioContext({ latencyHint: 'playback' });
  private readonly out = this.audio.createGain();
  readonly paper: PaperSounds;
  private buffer: AudioBuffer | null = null;
  private source: AudioBufferSourceNode | null = null;
  /** The time of the audio clock, or of the page's clock while there is no sound, at which the song began. */
  private beganAt = 0;
  private isSilent = true;
  private seconds = 0;
  isPlaying = false;
  onEnd: () => void = () => {};

  constructor() {
    this.out.connect(this.audio.destination);
    this.paper = new PaperSounds(this.audio, this.out);
  }

  get hasSong() {
    return this.buffer !== null;
  }

  get hasSound() {
    return this.audio.state === 'running';
  }

  async load(bytes: ArrayBuffer) {
    this.buffer = await this.audio.decodeAudioData(bytes);
  }

  /** Forgets the sound of a song that isn't on the card any more. */
  unload() {
    this.buffer = null;
  }

  /** Browsers are silent until somebody touches the page. */
  async wake() {
    if (this.audio.state === 'running') return true;
    // Without a touch the promise waits for one, so it is not waited for long
    await Promise.race([this.audio.resume(), new Promise((done) => window.setTimeout(done, 250))]);
    return (this.audio.state as string) === 'running';
  }

  /** What is heard now lies this far behind the audio clock. */
  private get late() {
    return Math.min(0.4, this.audio.outputLatency || this.audio.baseLatency || 0);
  }

  /** Seconds of the song that have been heard. */
  get position() {
    if (!this.isPlaying) return 0;
    return this.isSilent ? performance.now() / 1000 - this.beganAt : this.audio.currentTime - this.late - this.beganAt;
  }

  /**
   * @param from The second of the song to begin at.
   * @param seconds How long the song is, for a page that shows it without sound.
   * @param delay Seconds until it begins.
   */
  play(from: number, seconds: number, delay = 0) {
    this.stop();
    this.seconds = seconds;
    this.isPlaying = true;
    this.isSilent = !this.buffer || this.audio.state !== 'running';
    if (this.isSilent) {
      this.beganAt = performance.now() / 1000 - from + delay;
      return;
    }
    const source = this.audio.createBufferSource();
    source.buffer = this.buffer;
    source.connect(this.out);
    const at = this.audio.currentTime + 0.04 + delay;
    source.start(at, Math.max(0, from));
    this.beganAt = at - from;
    this.source = source;
  }

  /** Called once a frame. */
  update() {
    if (!this.isPlaying || this.position < Math.max(this.seconds, this.isSilent ? 0 : (this.buffer?.duration ?? 0))) return;
    this.stop();
    this.onEnd();
  }

  stop() {
    this.source?.stop();
    this.source?.disconnect();
    this.source = null;
    this.isPlaying = false;
  }

  setMuted(isMuted: boolean) {
    this.out.gain.setTargetAtTime(isMuted ? 0 : 1, this.audio.currentTime, 0.02);
  }

  close() {
    this.stop();
    void this.audio.close();
  }
}
