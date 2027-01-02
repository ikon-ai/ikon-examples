/**
 * The console's sound chip on the audio thread.
 *
 * There is no DSP in this file. Everything that makes a sound — the five
 * voices, the effects board, the narrator, the amplifier and its supply rail —
 * is the Rust crate, instantiated here and driven a render quantum at a time.
 * What this file is, is the twenty lines of plumbing a worklet needs: take the
 * module's bytes over the port, keep the register page fed, and copy two
 * buffers out.
 *
 * The source is a string because a worklet loads a URL, not a module: it is
 * turned into a Blob and handed to `addModule`. Nothing in here may reference
 * anything outside it — a worklet global scope has no DOM, no `fetch`, no
 * bundler and no imports.
 */

export const DEMAKE_PROCESSOR = String.raw`
class DemakeChip extends AudioWorkletProcessor {
  constructor() {
    super();
    this.api = null;
    this.bytes = null;
    this.buffer = null;
    this.left = null;
    this.right = null;
    this.page = null;
    this.script = null;
    this.analogParams = null;
    this.speechVoice = null;
    this.meters = null;
    this.blocks = 0;
    this.reboots = 0;
    this.dead = false;
    this.port.onmessage = (event) => this.receive(event.data);
  }

  receive(msg) {
    if (msg.t === 'wasm') {
      this.bytes = msg.bytes;
      this.boot();
      return;
    }

    if (!this.api || this.dead) {
      return;
    }

    if (msg.t === 'page') {
      // The page IS the message. IRIS folded these registers out of the same
      // command stream it drew the picture from, so committing them under the
      // frame's own sequence number is what keeps the two the same frame.
      this.rebind();
      this.page.set(msg.page);
      this.api.demake_vox_commit(msg.seq >>> 0);
      return;
    }

    if (msg.t === 'say') {
      this.rebind();
      this.script.set(msg.script.subarray(0, this.script.length));
      this.speechVoice.set(msg.voice.subarray(0, this.speechVoice.length));
      this.api.demake_speech_say(msg.script.length >> 1, msg.interrupt ? 1 : 0);
      this.rebind();
      return;
    }

    if (msg.t === 'analog') {
      this.rebind();
      this.analogParams.set(msg.params.subarray(0, this.analogParams.length));
      this.api.demake_analog_apply();
      this.api.demake_analog_bypass(msg.bypass ? 1 : 0);
    }
  }

  boot() {
    const instance = new WebAssembly.Instance(new WebAssembly.Module(this.bytes));
    this.api = instance.exports;
    this.api.demake_vox_init(sampleRate);
    this.buffer = null;
    this.dead = false;
    this.rebind();
  }

  /**
   * Re-derive every view if wasm memory has grown. An utterance allocates, and
   * a memory that grows DETACHES every view held across it — reads through one
   * then return zero, which is a chip that goes quiet for no visible reason.
   */
  rebind() {
    if (this.buffer === this.api.memory.buffer) {
      return;
    }

    const memory = this.api.memory.buffer;
    this.buffer = memory;
    this.left = new Float32Array(memory, this.api.demake_vox_left(), 2048);
    this.right = new Float32Array(memory, this.api.demake_vox_right(), 2048);
    this.page = new Uint8Array(memory, this.api.demake_vox_page(), this.api.demake_vox_page_bytes());
    this.script = new Uint8Array(memory, this.api.demake_speech_script(), 1024);
    this.speechVoice = new Float32Array(memory, this.api.demake_speech_voice(), 6);
    this.analogParams = new Float32Array(memory, this.api.demake_analog_params(), 11);
    this.meters = new Uint8Array(memory, this.api.demake_vox_meters(), 5);
  }

  process(inputs, outputs) {
    const output = outputs[0];

    if (!output || output.length === 0) {
      return true;
    }

    const outL = output[0];
    // A blind output[1] is undefined on a mono node and every write past it
    // throws — which disables the processor for the lifetime of the node.
    const outR = output[1] || outL;
    const frames = outL.length;

    if (!this.api || this.dead) {
      outL.fill(0);

      if (outR !== outL) {
        outR.fill(0);
      }

      return true;
    }

    try {
      this.rebind();
      const n = this.api.demake_vox_render(frames);
      this.api.demake_analog_process(n);
      // Again after, not only before: anything inside the chip that allocates
      // grows wasm memory and detaches the buffers taken a line ago, and a
      // detached view reads as zeroes rather than as an error.
      this.rebind();

      for (let i = 0; i < frames; i++) {
        outL[i] = i < n ? this.left[i] : 0;
        outR[i] = i < n ? this.right[i] : 0;
      }
    } catch (error) {
      // A trap poisons the instance for good, so the only recovery is a fresh
      // one. Bounded, because a chip that traps every block would otherwise
      // spend the audio thread rebooting instead of making sound.
      outL.fill(0);

      if (outR !== outL) {
        outR.fill(0);
      }

      if (this.reboots < 3 && this.bytes) {
        this.reboots++;
        this.port.postMessage({ t: 'fault', reason: String(error) });
        this.boot();
      } else {
        this.dead = true;
        this.port.postMessage({ t: 'fault', reason: 'the chip did not come back: ' + String(error) });
      }

      return true;
    }

    this.blocks++;

    if (this.blocks >= 8) {
      this.blocks = 0;
      // A copy, because the view is a window into wasm memory and postMessage
      // would otherwise clone whatever it happens to hold on the far side.
      this.api.demake_vox_meters();
      this.port.postMessage({ t: 'meters', levels: this.meters.slice() });
    }

    return true;
  }
}

registerProcessor('demake-one', DemakeChip);
`;
