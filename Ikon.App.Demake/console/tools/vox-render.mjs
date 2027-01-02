#!/usr/bin/env node
/**
 * The offline bench: drives the wasm console exactly as the AudioWorklet will,
 * with no browser anywhere.
 *
 * `cargo test` proves the silicon against itself. This proves the thing a host
 * actually gets — the compiled module, its ABI, and the register page as a host
 * has to write it. A bug in the page layout on this side is invisible to the
 * Rust tests, and it is the most likely bug there is.
 *
 *   node tools/vox-render.mjs              run the checks
 *   node tools/vox-render.mjs --wav out.wav  also render something to listen to
 */

import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

import {
  createConsole,
  clearPage,
  writeVoice,
  adsr,
  note,
  WAVE_SAW,
  WAVE_PULSE,
  WAVE_TRI,
  writeReverb,
  PRESET_REVERB,
} from './vox-page.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const WASM = join(HERE, '..', 'target', 'wasm32-unknown-unknown', 'release', 'demake_wasm.wasm');
const SAMPLE_RATE = 48000;
const BLOCK = 128;
const SAMPLES_PER_FRAME = SAMPLE_RATE / 60;

let failures = 0;

function check(name, condition, detail = '') {
  const mark = condition ? 'ok  ' : 'FAIL';

  if (!condition) {
    failures++;
  }

  console.log(`${mark} ${name}${detail ? ` — ${detail}` : ''}`);
}

function wasmBytes() {
  try {
    return readFileSync(WASM);
  } catch {
    console.error(`No module at ${WASM}\nBuild it: cargo build --release --target wasm32-unknown-unknown -p demake-wasm`);
    process.exit(2);
  }
}

/**
 * Run the console for `seconds`, calling `onFrame(page, seq)` once per 60Hz
 * tick to write registers. Returning `false` from it drops that frame on the
 * floor, which is what the wire does and what the frame clock has to survive.
 * Returns the rendered stereo and the clock stats.
 */
function run(demake, seconds, onFrame, throughAnalog = false) {
  const total = Math.floor(seconds * SAMPLE_RATE);
  const left = new Float32Array(total);
  const right = new Float32Array(total);
  let written = 0;
  let carry = 0;
  let seq = 0;

  while (written + BLOCK <= total) {
    carry += BLOCK / SAMPLES_PER_FRAME;

    while (carry >= 1) {
      carry -= 1;

      if (onFrame(demake.page(), seq) !== false) {
        demake.commit(seq);
      }

      seq++;
    }

    demake.render(BLOCK);

    if (throughAnalog) {
      demake.analog(BLOCK);
    }

    left.set(demake.left(BLOCK), written);
    right.set(demake.right(BLOCK), written);
    written += BLOCK;
  }

  return { left: left.subarray(0, written), right: right.subarray(0, written), stats: demake.stats() };
}

const peak = (a) => a.reduce((m, s) => Math.max(m, Math.abs(s)), 0);
const finite = (a) => a.every(Number.isFinite);

/**
 * The settled second half of a render.
 *
 * `peak` over a whole run answers "was this ever audible", not "is it audible
 * now" — and the two differ wherever a slew, a release or a frame-clock cushion
 * is involved, which is nearly everywhere. Reach for this whenever the question
 * is about where the chip ENDED.
 */
const settled = (a) => a.subarray(a.length >> 1);

/**
 * Sample indices where the signal rises out of silence.
 *
 * Measured off an envelope follower, never off raw magnitude: a 440Hz wave
 * passes through zero 880 times a second, so a bare `Math.abs` gate re-arms
 * inside every cycle and reports the waveform instead of the notes.
 */
function onsets(samples, threshold = 0.02) {
  const found = [];
  const release = Math.exp(-1 / (0.005 * SAMPLE_RATE));
  let envelope = 0;
  let quiet = true;

  for (let i = 0; i < samples.length; i++) {
    envelope = Math.max(Math.abs(samples[i]), envelope * release);
    const level = envelope;

    if (quiet && level > threshold) {
      found.push(i);
      quiet = false;
    } else if (!quiet && level < threshold * 0.25) {
      quiet = true;
    }
  }

  return found;
}

function spread(values) {
  const mean = values.reduce((a, b) => a + b, 0) / values.length;
  const variance = values.reduce((a, b) => a + (b - mean) ** 2, 0) / values.length;
  return { mean, sd: Math.sqrt(variance), worst: Math.max(...values.map((v) => Math.abs(v - mean))) };
}

function writeWav(path, left, right) {
  const n = left.length;
  const buffer = Buffer.alloc(44 + n * 4);
  buffer.write('RIFF', 0);
  buffer.writeUInt32LE(36 + n * 4, 4);
  buffer.write('WAVEfmt ', 8);
  buffer.writeUInt32LE(16, 16);
  buffer.writeUInt16LE(1, 20);
  buffer.writeUInt16LE(2, 22);
  buffer.writeUInt32LE(SAMPLE_RATE, 24);
  buffer.writeUInt32LE(SAMPLE_RATE * 4, 28);
  buffer.writeUInt16LE(4, 32);
  buffer.writeUInt16LE(16, 34);
  buffer.write('data', 36);
  buffer.writeUInt32LE(n * 4, 40);

  const clip = (s) => Math.max(-32768, Math.min(32767, Math.round(s * 32767)));

  for (let i = 0; i < n; i++) {
    buffer.writeInt16LE(clip(left[i]), 44 + i * 4);
    buffer.writeInt16LE(clip(right[i]), 46 + i * 4);
  }

  writeFileSync(path, buffer);
}

// ---------------------------------------------------------------------------

const bytes = wasmBytes();
console.log(`DEMAKE ONE — VOX2 bench (${(bytes.length / 1024).toFixed(1)} KB module, ${SAMPLE_RATE} Hz)\n`);

// A voice nobody asserts must make no sound at all.
{
  const { left, stats } = run(createConsole(bytes, SAMPLE_RATE), 0.5, (page) => clearPage(page));
  check('an unasserted chip is silent', peak(left) === 0, `peak ${peak(left)}`);
  check('a silent run still commits frames', stats.queued > 25, `${stats.queued} frames`);
}

// A gated voice reaches the output, bounded and finite.
{
  const env = adsr(0, 0, 15, 4);
  const { left, right } = run(createConsole(bytes, SAMPLE_RATE), 0.5, (page) => {
    clearPage(page);
    writeVoice(page, 0, { gate: true, vol: 255, freqQ: note(57), wave: WAVE_SAW, ...env });
  });

  check('a gated voice is audible', peak(left) > 0.05, `peak ${peak(left).toFixed(3)}`);
  check('the output is finite', finite(left) && finite(right));
  check('the output is bounded', peak(left) < 4, `peak ${peak(left).toFixed(3)}`);
  check(
    'a centred voice sums equally',
    Math.abs(peak(left) - peak(right)) < 0.01,
    `L ${peak(left).toFixed(3)} R ${peak(right).toFixed(3)}`
  );
}

// Pan is a register, and it reaches the buffers.
{
  const env = adsr(0, 0, 15, 4);
  const { left, right } = run(createConsole(bytes, SAMPLE_RATE), 0.5, (page) => {
    clearPage(page);
    writeVoice(page, 0, { gate: true, vol: 255, freqQ: note(57), wave: WAVE_SAW, pan: 0, ...env });
  });

  // Measured on the settled tail: pan is slewed from centre, so the head of the
  // render is the voice still crossing the room.
  const l = peak(settled(left));
  const r = peak(settled(right));

  check('hard left stays left', l > 0.05 && r < l * 0.02, `L ${l.toFixed(3)} R ${r.toFixed(4)}`);
}

// THE headline property, and the reason the frame clock exists.
//
// The prototype's queue stepped one slot per pop, so a frame lost on the wire
// let its successor take the empty slot and EVERY onset after it moved a tick
// earlier — permanently, cumulatively, always in the same direction. That is
// what "like a junior piano player" sounded like.
//
// So the test is not "are the gaps even" — loss genuinely costs information,
// and a note whose first gate frame is missing does start a frame late. The
// test is that the error does not ACCUMULATE: the hundredth note must sit where
// the lossless run put it, not sixty frames ahead of it.
function playNotes(lossPercent) {
  const demake = createConsole(bytes, SAMPLE_RATE);
  const env = adsr(0, 3, 0, 3);
  const NOTE_EVERY = 8;
  const GATE_FRAMES = 3;
  let dropped = 0;
  // Which notes had their gate-ON frame actually delivered. A note that lost it
  // starts late because the information arrived late — that is the wire, and no
  // clock can undo it. Those notes are excluded from the drift measurement so
  // what remains is the clock's own error and nothing else.
  const gateOnArrived = new Set();

  const { left, stats } = run(demake, 6, (page, seq) => {
    // Deterministic pseudo-loss: no Math.random, so a failure reproduces.
    if (lossPercent > 0 && (seq * 7919) % 100 < lossPercent) {
      dropped++;
      return false;
    }

    clearPage(page);
    const step = seq % NOTE_EVERY;

    // Gated for three frames, as a real cart holds a note. A single-frame gate
    // would make one lost frame delete the note outright, which measures the
    // wire rather than the clock.
    if (step < GATE_FRAMES) {
      writeVoice(page, 0, { gate: true, vol: 255, freqQ: note(69), wave: WAVE_PULSE, shape: 128, ...env });

      if (step === 0) {
        gateOnArrived.add(Math.floor(seq / NOTE_EVERY));
      }
    }

    return true;
  });

  return { hits: onsets(left), stats, dropped, gateOnArrived };
}

const ms = (s) => ((s / SAMPLE_RATE) * 1000).toFixed(2);
const clean = playNotes(0);

{
  const gaps = clean.hits.slice(1).map((h, i) => h - clean.hits[i]);
  const { mean, sd, worst } = spread(gaps);

  // Spread is the sensitive statistic and the worst case is not: an onset can
  // only land on a block boundary, so the GAP between two of them carries a
  // full quantum of quantisation plus whatever the envelope follower adds.
  // Systematic unsteadiness shows up in sd long before it shows up in worst.
  check(
    'a clean stream plays on an even grid',
    clean.hits.length > 30 && sd <= SAMPLE_RATE * 0.001 && worst <= BLOCK * 1.5,
    `${clean.hits.length} onsets, mean ${ms(mean)}ms, sd ${ms(sd)}ms, worst ${ms(worst)}ms`
  );
}

for (const lossPercent of [5, 15, 30]) {
  const lossy = playNotes(lossPercent);

  // Index-matching only means anything while both runs have every note. If loss
  // ever deletes one outright, say so rather than silently comparing note N
  // against note N+1.
  const sameNotes = lossy.hits.length === clean.hits.length;
  const drift = [];

  for (let i = 0; i < Math.min(clean.hits.length, lossy.hits.length); i++) {
    if (lossy.gateOnArrived.has(i)) {
      drift.push(lossy.hits[i] - clean.hits[i]);
    }
  }

  const worst = Math.max(...drift.map(Math.abs));
  const early = drift.slice(0, 5).reduce((a, b) => a + b, 0) / 5;
  const late = drift.slice(-5).reduce((a, b) => a + b, 0) / 5;

  check(
    `${lossPercent}% loss leaves surviving notes where they were`,
    sameNotes && drift.length > 15 && worst <= BLOCK,
    `${lossy.dropped} dropped, ${lossy.stats.holes} holes, ` +
      `worst drift ${ms(worst)}ms over ${drift.length} intact notes`
  );

  check(
    `${lossPercent}% loss does not accumulate drift`,
    Math.abs(late - early) <= BLOCK,
    `first five ${ms(early)}ms, last five ${ms(late)}ms`
  );
}

// The effects board, end to end: one register page carries the voice, its send
// and the 28-byte tank program, and the tail outlives the note.
{
  const demake = createConsole(bytes, SAMPLE_RATE);
  const hall = demake.preset(PRESET_REVERB, 4);
  const env = adsr(0, 0, 15, 0);

  check('the ABI hands out real preset bytes', hall.length === 28 && hall.some((b) => b !== 0));

  // Two seconds of tone through the hall, then the voice stops but the board
  // stays asserted — the gate is smoothed, so the tank needs time to fill.
  run(demake, 2, (page) => {
    clearPage(page);
    writeVoice(page, 0, { gate: true, vol: 255, freqQ: note(57), wave: WAVE_SAW, reverbSend: 255, ...env });
    writeReverb(page, hall, 255);
  });

  const { left } = run(demake, 0.4, (page) => {
    clearPage(page);
    writeReverb(page, hall, 255);
  });

  // Settled: the head of this render is the voice still releasing, which says
  // nothing about whether the TANK is still ringing.
  const ringing = peak(settled(left));
  check('the reverb tail outlives the note', ringing > 0.002, `tail peak ${ringing.toFixed(4)}`);
  check('the tail is finite', finite(left));

  // And a frame that never mentions the board must be bone dry.
  const dry = createConsole(bytes, SAMPLE_RATE);
  run(dry, 2, (page) => {
    clearPage(page);
    writeVoice(page, 0, { gate: true, vol: 255, freqQ: note(57), wave: WAVE_SAW, ...env });
  });
  const silent = run(dry, 0.4, (page) => clearPage(page));

  const residue = peak(settled(silent.left));
  check('an unasserted board returns nothing', residue < 1e-4, `peak ${residue.toExponential(2)}`);
}

// The analog stage: one amplifier, one rail, one converter, one small speaker.
{
  const demake = createConsole(bytes, SAMPLE_RATE);
  const env = adsr(0, 0, 15, 4);
  const play = (page) => {
    clearPage(page);
    writeVoice(page, 0, { gate: true, vol: 255, freqQ: note(57), wave: WAVE_SAW, ...env });
  };

  const { left: dry } = run(demake, 1, play);

  const wet = createConsole(bytes, SAMPLE_RATE);
  const { left: cooked } = run(wet, 1, play, true);

  check('the analog stage is finite', finite(cooked));
  check(
    'the analog stage attenuates and bounds',
    peak(cooked) <= 1 && peak(settled(cooked)) < peak(settled(dry)),
    `${peak(settled(dry)).toFixed(3)} raw -> ${peak(settled(cooked)).toFixed(3)} through the stage`
  );

  // Whatever the effects board can produce, the speaker sees something under
  // unity. The limiter is the one node nothing routes around.
  const loud = createConsole(bytes, SAMPLE_RATE);
  const hall = loud.preset(PRESET_REVERB, 4);
  const { left: hot } = run(loud, 1.5, (page) => {
    clearPage(page);

    for (let v = 0; v < 5; v++) {
      writeVoice(page, v, { gate: true, vol: 255, freqQ: note(45 + v * 5), wave: WAVE_SAW, ...env });
    }

    const program = hall.slice();
    program[20] = 255;
    program[21] = 255;
    writeReverb(page, program, 255);
  }, true);

  check('a runaway never leaves the speaker', peak(hot) <= 1 && finite(hot), `peak ${peak(hot).toFixed(4)}`);
}

// The speech channel, which is its own chip: a glottal saw through three
// formant resonators, driven by phoneme ids off the same ROM the server reads.
{
  const demake = createConsole(bytes, SAMPLE_RATE);
  const AA = 6;
  const S = 28;
  const script = demake.speechScript();
  script.set([AA, 30, S, 12, AA, 20]);
  demake.speechVoice().set([110, 1, 1, 0, 0.06, 0]);
  demake.say(3, true);

  check('the chip reports it is speaking', demake.speaking());

  // The script is 62 frames — a little over a second — plus a release tail, so
  // the render has to outlast it or "did it stop" measures it still talking.
  const { left } = run(demake, 2.5, (page) => clearPage(page));
  const spoken = left.subarray(0, left.length / 3);
  const after = left.subarray((left.length * 3) / 4 | 0);

  check('the utterance is audible', peak(spoken) > 0.002, `peak ${peak(spoken).toFixed(4)}`);
  check('the utterance is finite', finite(left));
  check(
    'the utterance ends',
    peak(after) < peak(spoken) * 0.05 && !demake.speaking(),
    `${peak(spoken).toFixed(4)} while speaking -> ${peak(after).toExponential(2)} after`
  );
}

// Meters follow the chip rather than the wire.
{
  const demake = createConsole(bytes, SAMPLE_RATE);
  const env = adsr(0, 0, 15, 4);
  run(demake, 0.5, (page, seq) => {
    clearPage(page);
    writeVoice(page, 2, { gate: true, vol: 255, freqQ: note(45), wave: WAVE_TRI, ...env });
  });

  const meters = demake.meters();
  check('the meters track the gated voice', meters[2] > 40, `[${Array.from(meters).join(', ')}]`);
  check('silent voices meter zero', meters[0] === 0 && meters[4] === 0);
}

// Something to listen to.
const wavAt = process.argv.indexOf('--wav');

if (wavAt >= 0) {
  const path = process.argv[wavAt + 1] || 'demake-one.wav';
  const demake = createConsole(bytes, SAMPLE_RATE);
  const melody = [69, 72, 76, 74, 72, 69, 67, 69];
  const lead = adsr(2, 6, 9, 6);
  const bass = adsr(0, 7, 6, 5);

  const hall = demake.preset(PRESET_REVERB, 4);
  const { left, right } = run(demake, 4, (page, seq) => {
    clearPage(page);
    writeReverb(page, hall, 150);
    const step = Math.floor(seq / 15) % melody.length;

    writeVoice(page, 0, {
      gate: true,
      vol: 200,
      freqQ: note(melody[step]),
      wave: WAVE_PULSE,
      shape: 96,
      detune: 138,
      pan: 96,
      ownCutoffQ: 9000,
      ownResonance: 120,
      ownMode: 1,
      ...lead,
    });

    writeVoice(page, 2, {
      gate: true,
      vol: 255,
      freqQ: note(melody[step] - 24),
      wave: WAVE_TRI,
      pan: 160,
      ...bass,
    });
  }, true);

  writeWav(path, left, right);
  console.log(`\nwrote ${path} (4s, peak ${peak(left).toFixed(3)})`);
}

console.log(failures === 0 ? '\nAll checks passed.' : `\n${failures} check(s) failed.`);
process.exit(failures === 0 ? 0 : 1);
