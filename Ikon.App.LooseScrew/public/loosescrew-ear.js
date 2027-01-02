// Hands the microphone's samples to the page, block by block. The page decides what is a piece of speech (frontend-node/src/lib/loosescrew/ears.ts); nothing is decided or kept here.
class LooseScrewEar extends AudioWorkletProcessor {
  constructor() {
    super();
    this.block = new Float32Array(2048);
    this.filled = 0;
  }

  process(inputs) {
    const samples = inputs[0] && inputs[0][0];
    if (!samples) return true;
    for (let at = 0; at < samples.length; at++) {
      this.block[this.filled++] = samples[at];
      if (this.filled === this.block.length) {
        this.port.postMessage(this.block.slice(0));
        this.filled = 0;
      }
    }
    return true;
  }
}

registerProcessor('loosescrew-ear', LooseScrewEar);
