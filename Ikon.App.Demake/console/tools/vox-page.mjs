/**
 * The DEMAKE ONE register page, from the host side.
 *
 * These offsets are the other half of `demake_one::vox::wire` and must move
 * with it. They are written once here rather than in each host: the bench and
 * the AudioWorklet both import this file.
 *
 * The page's law is that a cleared page is the power-on chip, which is why the
 * fader and the three sends are stored as ATTENUATION and the pan as an offset
 * from centre. Write through the helpers and that stays true for free; poke the
 * bytes by hand and it is on you.
 */

export const PAGE_BYTES = 192;
export const VOICE_STRIDE = 20;
export const VOICE_BASE = 0;
export const VOICES = 5;
export const FILTER_BASE = VOICE_BASE + VOICES * VOICE_STRIDE;
export const SPEECH_BASE = FILTER_BASE + 8;
export const EFX_BASE = SPEECH_BASE + 4;
export const REVERB_BASE = EFX_BASE;
export const REVERB_BYTES = 28;
export const CHORUS_BASE = REVERB_BASE + REVERB_BYTES + 2;
export const CHORUS_BYTES = 8;

/** Selector for {@link Console#preset}. */
export const PRESET_REVERB = 0;
export const PRESET_CHORUS = 1;

export const WAVE_PULSE = 1;
export const WAVE_TRI = 2;
export const WAVE_SAW = 4;
export const WAVE_NOISE = 8;

export const FLAG_RETRIG = 1;
export const FLAG_SYNC = 2;
export const FLAG_RING = 4;

export const FILTER_OFF = 0;
export const FILTER_LOW = 1;
export const FILTER_BAND = 2;
export const FILTER_HIGH = 4;
export const FILTER_NOTCH = 5;

function putU16(page, at, value) {
  page[at] = (value >> 8) & 0xff;
  page[at + 1] = value & 0xff;
}

/** Clear the page. A cleared page is a silent, centred, wide-open chip. */
export function clearPage(page) {
  page.fill(0, 0, PAGE_BYTES);
}

/**
 * Write one voice. Everything but `gate` is optional and defaults to the
 * power-on value, so a caller states only what it means.
 */
export function writeVoice(page, index, regs) {
  const at = VOICE_BASE + index * VOICE_STRIDE;
  const {
    gate = false,
    vol = 0,
    freqQ = 0,
    wave = 0,
    shape = 0,
    flags = 0,
    ad = 0,
    sr = 0,
    pan = 128,
    filterSend = 255,
    reverbSend = 255,
    chorusSend = 255,
    level = 255,
    detune = 0,
    ownCutoffQ = 0,
    ownResonance = 0,
    ownMode = 0,
  } = regs;

  page[at] = gate ? 1 : 0;
  page[at + 1] = vol;
  putU16(page, at + 2, freqQ);
  page[at + 4] = wave;
  page[at + 5] = shape;
  page[at + 6] = flags;
  page[at + 7] = ad;
  page[at + 8] = sr;
  page[at + 9] = (pan - 128) & 0xff;
  page[at + 10] = 255 - filterSend;
  page[at + 11] = 255 - reverbSend;
  page[at + 12] = 255 - chorusSend;
  page[at + 13] = 255 - level;
  page[at + 14] = detune;
  putU16(page, at + 15, ownCutoffQ);
  page[at + 17] = ownResonance;
  page[at + 18] = ownMode;
}

/** Assert the console-wide filter. Not calling this leaves it bypassed. */
export function writeFilter(page, { cutoffHz, resonance = 0, mode = FILTER_LOW, wet = 255 }) {
  putU16(page, FILTER_BASE, cutoffHz);
  page[FILTER_BASE + 2] = resonance;
  page[FILTER_BASE + 3] = mode;
  page[FILTER_BASE + 4] = wet;
  page[FILTER_BASE + 5] = 1;
}

/**
 * The narrator's channel strip. It has no oscillator — only a place on the
 * matrix — but it is encoded exactly like a voice's: sends and fader as
 * attenuation, pan as an offset from centre, so a page of zeroes decodes to a
 * centred, wide-open channel rather than a muted hard-left one. The defaults
 * are that power-on state, which is why they read 255 rather than 0.
 */
export function writeSpeech(page, { reverbSend = 255, chorusSend = 255, pan = 128, level = 255 } = {}) {
  page[SPEECH_BASE] = 255 - reverbSend;
  page[SPEECH_BASE + 1] = 255 - chorusSend;
  page[SPEECH_BASE + 2] = (pan - 128) & 0xff;
  page[SPEECH_BASE + 3] = 255 - level;
}

/**
 * Assert the reverb, which both loads the program and opens its gate.
 *
 * Not calling this closes the gate and lets the tail ring out — it does NOT
 * re-tune the tank. That is the board's documented exception to immediate mode:
 * re-tuning 28 coefficients because one datagram went missing would warble the
 * tail on every packet loss.
 */
export function writeReverb(page, program, wet = 255) {
  page.set(program.subarray(0, REVERB_BYTES), REVERB_BASE);
  page[REVERB_BASE + REVERB_BYTES] = 1;
  page[REVERB_BASE + REVERB_BYTES + 1] = wet;
}

/** Assert the chorus. Same hold-versus-gate rule as the reverb. */
export function writeChorus(page, program, wet = 255) {
  page.set(program.subarray(0, CHORUS_BYTES), CHORUS_BASE);
  page[CHORUS_BASE + CHORUS_BYTES] = 1;
  page[CHORUS_BASE + CHORUS_BYTES + 1] = wet;
}

/** Pack four ADSR nibbles the way the chip reads them. */
export function adsr(attack, decay, sustain, release) {
  return { ad: ((attack & 15) << 4) | (decay & 15), sr: ((sustain & 15) << 4) | (release & 15) };
}

/** Equal-tempered pitch in the chip's quarter-hertz units. A4 = 69. */
export function note(midi) {
  return Math.round(440 * Math.pow(2, (midi - 69) / 12) * 4);
}

/**
 * Instantiate the console and return a small host handle.
 *
 * Views over `memory.buffer` are re-derived on every access rather than cached:
 * nothing here grows wasm memory after power-on, but a detached buffer is a
 * silent all-zeroes read and that is not a failure worth risking for a
 * property lookup.
 */
export function createConsole(wasmBytes, sampleRate) {
  const instance = new WebAssembly.Instance(new WebAssembly.Module(wasmBytes));
  const api = instance.exports;
  api.demake_vox_init(sampleRate);

  const pagePtr = api.demake_vox_page();
  const leftPtr = api.demake_vox_left();
  const rightPtr = api.demake_vox_right();
  const reverbPtr = api.demake_vox_reverb_send();
  const chorusPtr = api.demake_vox_chorus_send();
  const scriptPtr = api.demake_speech_script();
  const voicePtr = api.demake_speech_voice();
  const metersPtr = api.demake_vox_meters();
  const statsPtr = api.demake_vox_stats();

  const bytes = (ptr, len) => new Uint8Array(api.memory.buffer, ptr, len);
  const floats = (ptr, len) => new Float32Array(api.memory.buffer, ptr, len);

  return {
    api,
    page: () => bytes(pagePtr, PAGE_BYTES),
    commit: (seq) => api.demake_vox_commit(seq >>> 0),
    render: (n) => api.demake_vox_render(n),
    /** The speech script buffer: `[phoneme id, duration frames]` pairs. */
    speechScript: () => bytes(scriptPtr, 1024),
    /** Pitch Hz, throat, mouth, breath, droop, wobble. */
    speechVoice: () => floats(voicePtr, 6),
    say: (phonemes, interrupt = true) => api.demake_speech_say(phonemes, interrupt ? 1 : 0),
    speaking: () => api.demake_speech_active() !== 0,
    left: (n) => floats(leftPtr, n),
    right: (n) => floats(rightPtr, n),
    reverbSend: (n) => floats(reverbPtr, n),
    chorusSend: (n) => floats(chorusPtr, n),
    meters: () => {
      api.demake_vox_meters();
      return bytes(metersPtr, VOICES);
    },
    /** The analog stage's knobs, in the order the ABI documents. */
    analogParams: () => new Float32Array(api.memory.buffer, api.demake_analog_params(), 11),
    applyAnalog: () => api.demake_analog_apply(),
    analogBypass: (on) => api.demake_analog_bypass(on ? 1 : 0),
    /** Run the output buffers through the amplifier, rail, converter and speaker. */
    analog: (n) => api.demake_analog_process(n),
    preset: (kind, index) => {
      const ptr = api.demake_efx_preset(kind, index);
      const len = kind === PRESET_REVERB ? REVERB_BYTES : CHORUS_BYTES;
      // Copied out: the scratch buffer is reused by the next call.
      return new Uint8Array(api.memory.buffer, ptr, len).slice();
    },
    stats: () => {
      api.demake_vox_stats();
      const s = new Uint32Array(api.memory.buffer, statsPtr, 7);
      return {
        queued: s[0],
        applied: s[1],
        overflowed: s[2],
        late: s[3],
        resyncs: s[4],
        holes: s[5],
        depth: s[6] / 100,
      };
    },
  };
}
