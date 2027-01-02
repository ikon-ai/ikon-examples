// Runs beside the page and passes on what the microphone hears, a fiftieth of a second at a time
class HumEar extends AudioWorkletProcessor {
  constructor() {
    super();
    this.piece = new Float32Array(1024);
    this.at = 0;
  }

  process([input]) {
    const sound = input[0];
    if (!sound) return true;
    for (let i = 0; i < sound.length; i++) {
      this.piece[this.at++] = sound[i];
      if (this.at === this.piece.length) {
        this.port.postMessage(this.piece.slice());
        this.at = 0;
      }
    }
    return true;
  }
}

registerProcessor('hum-ear', HumEar);
