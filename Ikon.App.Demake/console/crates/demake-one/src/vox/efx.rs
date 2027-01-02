//! The EFX board: reverb and chorus, answering to the EMU8000's register
//! geometry.
//!
//! The chorus block *is* the 8000's — delay, lfo_depth, lfo_freq, feedback,
//! delay_offset — because those five fields are exactly a modulated delay line
//! and there was nothing to improve. The reverb block is 28 bytes with the tank
//! itself on the pins: eight delay-line lengths, four diffuser gains, four
//! branch feedbacks. The 8000's own 28 words addressed silicon Creative never
//! published, so the geometry is theirs and the meanings are ours.
//!
//! Two rules the DSP is built around:
//!
//! - **Nothing diverges, everything can run away.** A feedback loop with a
//!   saturator *inside* it settles into a limit cycle rather than exploding, so
//!   echo feedback is allowed past unity on purpose — a howling delay is a
//!   register you are meant to find.
//! - **Program changes bend, they do not click.** Every delay read offset is
//!   smoothed, so sweeping a length register per frame warbles like tape
//!   instead of glitching. That is what makes register abuse musical rather
//!   than merely loud.
//!
//! # The one exception to immediate mode
//!
//! Everywhere else on this console, a register a frame does not assert is
//! un-asserted. Here the **program bytes hold** and only the gates move. The
//! register stream rides an unreliable channel, and re-tuning 28 coefficients
//! because one datagram went missing would warble the tail on every packet
//! loss. A real effects board's coefficient RAM holds too; only its sends are
//! gated. Both gates are smoothed over ~50 ms, so one lost frame is inaudible
//! while a genuine un-assert still closes.

use alloc::vec;
use alloc::vec::Vec;

use crate::math;
use crate::spec::MAX_BLOCK;

/// Registers in a reverb program.
pub const REVERB_BYTES: usize = 28;

/// Registers in a chorus program.
pub const CHORUS_BYTES: usize = 8;

/// Below this a value is flushed to zero. Not for accuracy — it is inaudible
/// either way — but for speed: a float that decays past about 1.2e-38 becomes
/// denormal, and denormal arithmetic runs one to two orders of magnitude
/// slower. A reverb tail decays through that floor and then sits there, so a
/// dozen delay lines full of denormals will peg the audio thread and take the
/// page with it. Every value that persists between samples gets flushed.
const FLOOR: f32 = 1.0e-25;

#[inline]
fn flush(x: f32) -> f32 {
    if (-FLOOR..=FLOOR).contains(&x) {
        0.0
    } else {
        x
    }
}

/// A register byte across a linear range — gains and mixes, where the ear is not
/// logarithmic.
#[inline]
fn lin(b: u8, lo: f32, hi: f32) -> f32 {
    lo + (hi - lo) * (b as f32 / 255.0)
}

/// A register byte across an exponential range — times and frequencies.
#[inline]
fn exp(b: u8, lo: f32, ratio: f32) -> f32 {
    lo * math::powf(ratio, b as f32 / 255.0)
}

/// Bounded, cheap and odd-symmetric. Inside a feedback loop this is what turns
/// a gain above one into a limit cycle instead of an explosion.
#[inline]
fn sat(x: f32) -> f32 {
    flush(math::saturate(x))
}

/// A delay line with a smoothed fractional read pointer.
///
/// The smoothing is the feature: move the length register and the pointer
/// glides, which is a tape machine changing speed rather than a buffer jumping.
struct Line {
    buf: Vec<f32>,
    write: usize,
    delay: f32,
    target: f32,
}

impl Line {
    fn new(max_samples: usize) -> Self {
        let size = max_samples.max(4);
        Self {
            buf: vec![0.0; size],
            write: 0,
            delay: 1.0,
            target: 1.0,
        }
    }

    #[inline]
    fn size(&self) -> usize {
        self.buf.len()
    }

    fn set_target(&mut self, samples: f32) {
        self.target = samples.clamp(1.0, self.size() as f32 - 2.0);
    }

    /// Park the pointer immediately. Used at construction for the fixed-length
    /// diffusers, which have no register and so nothing to glide towards.
    fn park(&mut self, samples: f32) {
        self.set_target(samples);
        self.delay = self.target;
    }

    /// Slew toward the target once per block. Eighty milliseconds of glide is
    /// slow enough to read as pitch bend and fast enough to feel responsive.
    fn glide(&mut self, k: f32) {
        self.delay += (self.target - self.delay) * k;
    }

    #[inline]
    fn read(&self, offset: f32) -> f32 {
        let size = self.size();
        let d = (self.delay + offset).clamp(1.0, size as f32 - 2.0);

        let mut pos = self.write as f32 - d;

        while pos < 0.0 {
            pos += size as f32;
        }

        let i = pos as usize % size;
        let frac = pos - (pos as usize) as f32;
        let j = if i + 1 >= size { 0 } else { i + 1 };

        self.buf[i] + (self.buf[j] - self.buf[i]) * frac
    }

    #[inline]
    fn push(&mut self, x: f32) {
        let size = self.size();
        self.buf[self.write] = flush(x);
        self.write += 1;

        if self.write >= size {
            self.write = 0;
        }
    }

    /// Allpass around the line: diffusion without colouring the magnitude.
    #[inline]
    fn allpass(&mut self, x: f32, g: f32, offset: f32) -> f32 {
        let delayed = self.read(offset);
        let v = x + g * delayed;
        self.push(v);
        delayed - g * v
    }

    fn clear(&mut self) {
        self.buf.fill(0.0);
        self.write = 0;
    }
}

/// Coefficients solved once per block. Nothing in here runs per sample.
#[derive(Clone, Copy, Default)]
struct Solved {
    diffuse: [f32; 4],
    damp_l: f32,
    damp_r: f32,
    bass_mult: f32,
    bass_k: f32,
    feedback_a: f32,
    feedback_b: f32,
    tank_diffuse_1: f32,
    tank_diffuse_2: f32,
    echo_feedback: f32,
    crossfeed: f32,
    echo_level: f32,
    band_k: f32,
    width: f32,
    reverb_level: f32,
    dc_k: f32,

    chorus_taps: usize,
    chorus_norm: f32,
    chorus_feedback: f32,
    chorus_sweep: f32,
    chorus_to_reverb: f32,
    chorus_level: f32,
}

/// The effects board.
pub struct EfxBoard {
    rate: f32,

    echo_l: Line,
    echo_r: Line,
    diff: [Line; 4],
    tank: [Line; 8],
    chorus_l: Line,
    chorus_r: Line,

    reverb: [u8; REVERB_BYTES],
    chorus: [u8; CHORUS_BYTES],
    reverb_gate: f32,
    chorus_gate: f32,
    reverb_target_gate: f32,
    chorus_target_gate: f32,
    reverb_wet: f32,
    chorus_wet: f32,

    solved: Solved,

    last_l: f32,
    last_r: f32,
    damp_l: f32,
    damp_r: f32,
    bass_l: f32,
    bass_r: f32,
    dc_l: f32,
    dc_r: f32,
    in_lp: f32,
    in_hp: f32,

    mod_phase: f32,
    chorus_phase: f32,
    sample_hold: f32,
    hold_counter: u32,
    lfsr: u32,
    chorus_lfo: [f32; 8],

    scratch_reverb: Vec<f32>,
}

impl EfxBoard {
    /// A powered-on board: programs zeroed, gates shut, lines empty.
    pub fn new(sample_rate: f32) -> Self {
        let ms = |t: f32| -> usize { (math::ceil(t * sample_rate / 1000.0) as usize).max(4) };

        // Input diffusers: fixed lengths, mutually incommensurate. Only their
        // gains are on the register block, so they are parked, never glided.
        let diff_len = [ms(4.77), ms(3.6), ms(12.73), ms(9.31)];
        let mut diff: [Line; 4] = [
            Line::new(ms(6.0)),
            Line::new(ms(5.0)),
            Line::new(ms(15.0)),
            Line::new(ms(12.0)),
        ];

        for (line, len) in diff.iter_mut().zip(diff_len) {
            line.park(len as f32);
        }

        Self {
            rate: sample_rate,
            // The echo line doubles as pre-delay and as the Delay programs' own
            // regenerating tap, which is why it is the longest buffer here.
            echo_l: Line::new(ms(520.0)),
            echo_r: Line::new(ms(520.0)),
            diff,
            tank: core::array::from_fn(|_| Line::new(ms(175.0))),
            chorus_l: Line::new(ms(220.0)),
            chorus_r: Line::new(ms(220.0)),
            reverb: [0; REVERB_BYTES],
            chorus: [0; CHORUS_BYTES],
            reverb_gate: 0.0,
            chorus_gate: 0.0,
            reverb_target_gate: 0.0,
            chorus_target_gate: 0.0,
            reverb_wet: 0.0,
            chorus_wet: 0.0,
            solved: Solved::default(),
            last_l: 0.0,
            last_r: 0.0,
            damp_l: 0.0,
            damp_r: 0.0,
            bass_l: 0.0,
            bass_r: 0.0,
            dc_l: 0.0,
            dc_r: 0.0,
            in_lp: 0.0,
            in_hp: 0.0,
            mod_phase: 0.0,
            chorus_phase: 0.0,
            sample_hold: 0.0,
            hold_counter: 0,
            lfsr: 0x2b1f,
            chorus_lfo: [0.0; 8],
            scratch_reverb: vec![0.0; MAX_BLOCK],
        }
    }

    /// Load program blocks. Passing `None` holds the block that is already
    /// loaded — see the module docs for why this one register file holds.
    pub fn set_programs(&mut self, reverb: Option<&[u8]>, chorus: Option<&[u8]>) {
        if let Some(bytes) = reverb {
            for (slot, byte) in self.reverb.iter_mut().zip(bytes) {
                *slot = *byte;
            }
        }

        if let Some(bytes) = chorus {
            for (slot, byte) in self.chorus.iter_mut().zip(bytes) {
                *slot = *byte;
            }
        }
    }

    /// Each processor's return level — the fader the whole console runs into.
    pub fn set_wet(&mut self, reverb: u8, chorus: u8) {
        self.reverb_wet = reverb as f32 / 255.0;
        self.chorus_wet = chorus as f32 / 255.0;
    }

    /// The gates are what immediate mode acts on.
    pub fn set_gates(&mut self, reverb_open: bool, chorus_open: bool) {
        self.reverb_target_gate = f32::from(reverb_open);
        self.chorus_target_gate = f32::from(chorus_open);
    }

    /// Empty every line and zero every filter. The way back from a fault.
    pub fn silence(&mut self) {
        self.echo_l.clear();
        self.echo_r.clear();
        self.chorus_l.clear();
        self.chorus_r.clear();

        for line in &mut self.diff {
            line.clear();
        }

        for line in &mut self.tank {
            line.clear();
        }

        self.last_l = 0.0;
        self.last_r = 0.0;
        self.damp_l = 0.0;
        self.damp_r = 0.0;
        self.bass_l = 0.0;
        self.bass_r = 0.0;
        self.dc_l = 0.0;
        self.dc_r = 0.0;
        self.in_lp = 0.0;
        self.in_hp = 0.0;
    }

    /// Whether any persistent state has gone non-finite. One NaN in a delay
    /// line never leaves on its own.
    pub fn is_faulted(&self) -> bool {
        !(self.last_l.is_finite()
            && self.last_r.is_finite()
            && self.damp_l.is_finite()
            && self.damp_r.is_finite()
            && self.bass_l.is_finite()
            && self.bass_r.is_finite()
            && self.in_lp.is_finite())
    }

    fn one_pole_k(&self, hz: f32) -> f32 {
        let k = 1.0 - math::exp(-2.0 * core::f32::consts::PI * hz / self.rate);
        k.clamp(0.00002, 1.0)
    }

    /// Solve every coefficient the block needs.
    pub fn prepare(&mut self, block_size: usize) {
        let rate = self.rate;
        let r = self.reverb;
        let c = self.chorus;

        let gate_k = 1.0 - math::exp(-(block_size as f32) / (0.05 * rate));
        self.reverb_gate += (self.reverb_target_gate - self.reverb_gate) * gate_k;
        self.chorus_gate += (self.chorus_target_gate - self.chorus_gate) * gate_k;

        let glide = 1.0 - math::exp(-(block_size as f32) / (0.08 * rate));

        self.mod_phase +=
            (core::f32::consts::TAU * exp(r[25], 0.05, 80.0) * block_size as f32) / rate;

        if self.mod_phase > core::f32::consts::TAU {
            self.mod_phase -= core::f32::consts::TAU;
        }

        let modulation = math::sin(self.mod_phase) * lin(r[24], 0.0, 24.0) * (rate / 48_000.0);

        for (i, line) in self.tank.iter_mut().enumerate() {
            let length_ms = exp(r[4 + i], 2.0, 80.0);
            // Only the two modulated allpasses breathe; the plain delays hold,
            // or the whole tank would chorus instead of bloom.
            let sweep = match i {
                0 => modulation,
                4 => -modulation,
                _ => 0.0,
            };
            line.set_target((length_ms * rate) / 1000.0 + sweep);
            line.glide(glide);
        }

        let predelay = (lin(r[19], 0.0, 500.0) * rate) / 1000.0;
        self.echo_l.set_target(predelay);
        self.echo_r.set_target(predelay);
        self.echo_l.glide(glide);
        self.echo_r.glide(glide);

        let mut solved = Solved {
            diffuse: [
                lin(r[0], 0.0, 0.78),
                lin(r[1], 0.0, 0.78),
                lin(r[2], 0.0, 0.78),
                lin(r[3], 0.0, 0.78),
            ],
            damp_l: self.one_pole_k(exp(r[12], 20_000.0, 0.025)),
            damp_r: self.one_pole_k(exp(r[13], 20_000.0, 0.025)),
            bass_mult: lin(r[14], 0.25, 2.0),
            bass_k: self.one_pole_k(250.0),
            feedback_a: lin(r[15], 0.0, 1.0),
            feedback_b: lin(r[16], 0.0, 1.0),
            tank_diffuse_1: lin(r[17], 0.0, 0.78),
            tank_diffuse_2: lin(r[18], 0.0, 0.78),
            echo_feedback: lin(r[20], 0.0, 1.35),
            crossfeed: lin(r[21], 0.0, 1.0),
            echo_level: lin(r[22], 0.0, 1.0),
            band_k: self.one_pole_k(exp(r[23], 500.0, 40.0)),
            width: lin(r[26], 0.0, 2.0),
            reverb_level: lin(r[27], 0.0, 1.5) * self.reverb_gate * self.reverb_wet,
            dc_k: self.one_pole_k(10.0),
            ..Default::default()
        };

        // Chorus: bytes 0-4 are the EMU8000's own five words.
        let base_ms = exp(c[0], 0.5, 200.0);
        let depth = lin(c[1], 0.0, 1.0);
        solved.chorus_taps = ((c[5] & 0x0f) as usize).clamp(1, 4);
        // Taps sit at different delays and so add by power, not amplitude:
        // dividing by their count would make a four-tap ensemble quieter than a
        // one-tap vibrato, which is backwards.
        solved.chorus_norm = 1.0 / math::sqrt(solved.chorus_taps as f32);
        let invert = c[3] & 0x80 != 0;
        solved.chorus_feedback =
            ((c[3] & 0x7f) as f32 / 127.0) * 0.97 * if invert { -1.0 } else { 1.0 };
        solved.chorus_to_reverb = lin(c[6], 0.0, 1.0);
        solved.chorus_level = lin(c[7], 0.0, 1.5) * self.chorus_gate * self.chorus_wet;

        self.chorus_phase +=
            (core::f32::consts::TAU * exp(c[2], 0.05, 240.0) * block_size as f32) / rate;

        if self.chorus_phase > core::f32::consts::TAU {
            self.chorus_phase -= core::f32::consts::TAU;
        }

        let base_samples = (base_ms * rate) / 1000.0;
        solved.chorus_sweep = base_samples * depth * 0.9;

        let shape = (c[5] >> 4) & 0x0f;
        let spread = lin(c[4], 0.0, core::f32::consts::PI);

        for t in 0..solved.chorus_taps {
            let phase = self.chorus_phase + spread * (t as f32 / solved.chorus_taps as f32);
            self.chorus_lfo[t * 2] = self.lfo_at(shape, phase);
            self.chorus_lfo[t * 2 + 1] = self.lfo_at(shape, phase + spread);
        }

        self.chorus_l.set_target(base_samples);
        self.chorus_r.set_target(base_samples);
        self.chorus_l.glide(glide);
        self.chorus_r.glide(glide);

        self.solved = solved;
    }

    fn lfo_at(&mut self, shape: u8, phase: f32) -> f32 {
        match shape {
            // Triangle: the cheap classic, and the one that sounds most like a
            // bucket-brigade part.
            0 => {
                let mut p = (phase / core::f32::consts::TAU) % 1.0;

                if p < 0.0 {
                    p += 1.0;
                }

                if p < 0.5 {
                    p * 4.0 - 1.0
                } else {
                    3.0 - p * 4.0
                }
            }
            1 => math::sin(phase),
            // Sample and hold: stepped, random, and the reason a register
            // nobody documents is worth having.
            _ => {
                self.hold_counter += 1;

                if self.hold_counter > 6 {
                    self.hold_counter = 0;
                    let bit = ((self.lfsr >> 15) ^ (self.lfsr >> 13)) & 1;
                    self.lfsr = ((self.lfsr << 1) | bit) & 0xffff;
                    self.sample_hold = (self.lfsr & 0xff) as f32 / 127.5 - 1.0;
                }

                self.sample_hold
            }
        }
    }

    /// Render one block's return and **add** it to the output.
    ///
    /// The two sends are mono because that is what an aux send was on period
    /// hardware, and it keeps the tank's input authentically single.
    pub fn render(
        &mut self,
        send_reverb: &[f32],
        send_chorus: &[f32],
        out_l: &mut [f32],
        out_r: &mut [f32],
    ) {
        let n = send_reverb
            .len()
            .min(send_chorus.len())
            .min(out_l.len())
            .min(out_r.len())
            .min(self.scratch_reverb.len());

        if n == 0 {
            return;
        }

        let s = self.solved;
        self.scratch_reverb[..n].copy_from_slice(&send_reverb[..n]);

        // Chorus first: its output can feed the reverb, which is the serial
        // path the 8000 had and the classic way to get a wide plate.
        if s.chorus_level > 0.0001 || self.chorus_gate > 0.001 {
            for i in 0..n {
                let input = send_chorus[i] * self.chorus_gate;
                let mut wet_l = 0.0;
                let mut wet_r = 0.0;

                for t in 0..s.chorus_taps {
                    wet_l += self.chorus_l.read(s.chorus_sweep * self.chorus_lfo[t * 2]);
                    wet_r += self
                        .chorus_r
                        .read(s.chorus_sweep * self.chorus_lfo[t * 2 + 1]);
                }

                wet_l *= s.chorus_norm;
                wet_r *= s.chorus_norm;
                self.chorus_l.push(sat(input + s.chorus_feedback * wet_l));
                self.chorus_r.push(sat(input + s.chorus_feedback * wet_r));

                let left = wet_l * s.chorus_level;
                let right = wet_r * s.chorus_level;
                out_l[i] += left;
                out_r[i] += right;
                self.scratch_reverb[i] += (left + right) * 0.5 * s.chorus_to_reverb;
            }
        }

        if s.reverb_level <= 0.0001 && self.reverb_gate <= 0.001 {
            return;
        }

        for i in 0..n {
            let mut x = self.scratch_reverb[i] * self.reverb_gate;

            // A fixed cut ahead of the tank: bass in a reverb is mud, and no
            // program ever wants it.
            self.in_hp += (x - self.in_hp) * s.dc_k;
            x -= self.in_hp;
            self.in_lp += (x - self.in_lp) * s.band_k;
            x = self.in_lp;

            // The echo line: pre-delay for the reverbs, a regenerating stereo
            // tap for the Delay programs, and with full crossfeed a ping-pong.
            let echo_l = self.echo_l.read(0.0);
            let echo_r = self.echo_r.read(0.0);
            let fb_l = echo_l * (1.0 - s.crossfeed) + echo_r * s.crossfeed;
            let fb_r = echo_r * (1.0 - s.crossfeed) + echo_l * s.crossfeed;
            self.echo_l.push(sat(x + fb_l * s.echo_feedback));
            self.echo_r.push(sat(x + fb_r * s.echo_feedback));

            let mut tank_in = (echo_l + echo_r) * 0.5;

            for d in 0..4 {
                tank_in = self.diff[d].allpass(tank_in, s.diffuse[d], 0.0);
            }

            // Figure-8: each branch is fed by the other's tail, so the two
            // sides decorrelate on their own and the stereo image is structural
            // rather than a widening trick.
            let mut a = tank_in + self.last_r;
            a = self.tank[0].allpass(a, s.tank_diffuse_1, 0.0);
            self.tank[1].push(a);
            a = self.tank[1].read(0.0);
            self.damp_l += (a - self.damp_l) * s.damp_l;
            self.bass_l += (self.damp_l - self.bass_l) * s.bass_k;
            a = (self.damp_l - self.bass_l) + self.bass_l * s.bass_mult;
            a = self.tank[2].allpass(a, s.tank_diffuse_2, 0.0);
            self.tank[3].push(a);
            // Saturated on the way round, like every other loop on the board:
            // the bass multiplier can push a branch past unity, and when it
            // does the tank has to hold a note rather than climb.
            self.last_l = sat(self.tank[3].read(0.0) * s.feedback_a);

            let mut b = tank_in + self.last_l;
            b = self.tank[4].allpass(b, s.tank_diffuse_1, 0.0);
            self.tank[5].push(b);
            b = self.tank[5].read(0.0);
            self.damp_r += (b - self.damp_r) * s.damp_r;
            self.bass_r += (self.damp_r - self.bass_r) * s.bass_k;
            b = (self.damp_r - self.bass_r) + self.bass_r * s.bass_mult;
            b = self.tank[6].allpass(b, s.tank_diffuse_2, 0.0);
            self.tank[7].push(b);
            self.last_r = sat(self.tank[7].read(0.0) * s.feedback_b);

            // Taps cross the branches: the left output listens to the right tank.
            let tap_l = self.tank[5].read(-self.tank[5].delay * 0.37)
                + self.tank[7].read(-self.tank[7].delay * 0.61)
                - self.tank[6].read(-self.tank[6].delay * 0.23);
            let tap_r = self.tank[1].read(-self.tank[1].delay * 0.41)
                + self.tank[3].read(-self.tank[3].delay * 0.67)
                - self.tank[2].read(-self.tank[2].delay * 0.29);
            let tap_l = tap_l * 0.4 + echo_l * s.echo_level;
            let tap_r = tap_r * 0.4 + echo_r * s.echo_level;

            // Width in mid/side: 0 collapses to mono, 1 is the tank as built.
            let mid = (tap_l + tap_r) * 0.5;
            let side = (tap_l - tap_r) * 0.5 * s.width;

            // DC blockers last: the saturators are odd-symmetric but the tank
            // is not, and an unblocked offset eats headroom and then clicks.
            let y_l = mid + side;
            let y_r = mid - side;
            self.dc_l += (y_l - self.dc_l) * s.dc_k;
            self.dc_r += (y_r - self.dc_r) * s.dc_k;
            out_l[i] += (y_l - self.dc_l) * s.reverb_level;
            out_r[i] += (y_r - self.dc_r) * s.reverb_level;
        }
    }
}

/// The factory reverb programs, carrying the AWE32's own names.
///
/// These are the sane path. Everything else is fair game: nothing documents
/// what happens when one line runs at three milliseconds beside a neighbour at
/// a hundred and fifty, and finding out is the point. Values are never
/// validated, only bounded by physics — every feedback path saturates, so a
/// runaway howls instead of tearing the speaker off the board.
pub mod reverb {
    use super::REVERB_BYTES;

    /// A small bright room.
    pub const ROOM_1: [u8; REVERB_BYTES] = [
        203, 203, 203, 203, 53, 163, 110, 153, 70, 160, 133, 143, 93, 96, 109, 102, 102, 229, 163,
        2, 0, 0, 0, 200, 32, 104, 115, 144,
    ];

    /// A larger room.
    pub const ROOM_2: [u8; REVERB_BYTES] = [
        209, 209, 209, 209, 75, 185, 132, 174, 92, 182, 155, 165, 102, 105, 109, 105, 105, 229,
        163, 4, 0, 0, 0, 192, 42, 96, 128, 150,
    ];

    /// A large room.
    pub const ROOM_3: [u8; REVERB_BYTES] = [
        216, 216, 216, 216, 96, 206, 153, 195, 113, 203, 176, 186, 111, 115, 117, 112, 112, 229,
        163, 7, 0, 0, 0, 182, 53, 86, 134, 153,
    ];

    /// A hall.
    pub const HALL_1: [u8; REVERB_BYTES] = [
        170, 170, 170, 170, 127, 237, 184, 226, 144, 233, 207, 217, 133, 137, 136, 128, 128, 235,
        180, 12, 0, 0, 0, 159, 85, 60, 147, 162,
    ];

    /// Four and a half seconds of dark, wide room — the program the tank exists for.
    pub const HALL_2: [u8; REVERB_BYTES] = [
        154, 154, 154, 154, 141, 251, 198, 241, 159, 248, 221, 231, 150, 154, 146, 148, 148, 235,
        180, 21, 0, 0, 0, 140, 106, 40, 159, 170,
    ];

    /// Bright, dense and bass-light: short lines, high diffusion, no pre-delay.
    pub const PLATE: [u8; REVERB_BYTES] = [
        242, 242, 242, 242, 91, 201, 148, 190, 108, 197, 171, 181, 62, 65, 73, 150, 150, 248, 203,
        0, 0, 0, 0, 237, 64, 140, 198, 162,
    ];

    /// Discrete repeats out of the echo line, with a small tank behind them.
    pub const DELAY: [u8; REVERB_BYTES] = [
        180, 180, 180, 180, 71, 181, 128, 171, 89, 178, 151, 161, 108, 111, 109, 120, 120, 212,
        147, 153, 136, 0, 217, 172, 42, 81, 115, 179,
    ];

    /// The same echo line with its regeneration crossed over: repeats alternate
    /// channels.
    pub const PANNING_DELAY: [u8; REVERB_BYTES] = [
        180, 180, 180, 180, 71, 181, 128, 171, 89, 178, 151, 161, 108, 111, 109, 120, 120, 212,
        147, 191, 147, 255, 230, 172, 42, 81, 255, 179,
    ];

    /// Every factory program, for tests and for a shelf menu.
    pub const ALL: [(&str, [u8; REVERB_BYTES]); 8] = [
        ("Room 1", ROOM_1),
        ("Room 2", ROOM_2),
        ("Room 3", ROOM_3),
        ("Hall 1", HALL_1),
        ("Hall 2", HALL_2),
        ("Plate", PLATE),
        ("Delay", DELAY),
        ("Panning Delay", PANNING_DELAY),
    ];
}

/// The factory chorus programs, also carrying the AWE32's names.
///
/// Feedback's top bit inverts: that one bit is the whole difference between a
/// flanger and a resonator, and it is why [`chorus::FLANGER`] sounds like one.
pub mod chorus {
    use super::CHORUS_BYTES;

    /// The stock chorus.
    pub const CHORUS_1: [u8; CHORUS_BYTES] = [120, 46, 119, 0, 128, 0x02, 26, 153];
    /// Wider and slower.
    pub const CHORUS_2: [u8; CHORUS_BYTES] = [123, 66, 131, 0, 150, 0x12, 41, 162];
    /// Wider still.
    pub const CHORUS_3: [u8; CHORUS_BYTES] = [139, 92, 144, 0, 190, 0x13, 51, 162];
    /// The widest of the four.
    pub const CHORUS_4: [u8; CHORUS_BYTES] = [153, 122, 102, 0, 255, 0x14, 61, 162];
    /// Chorus with positive regeneration.
    pub const FEEDBACK: [u8; CHORUS_BYTES] = [123, 71, 129, 72, 136, 0x12, 41, 153];
    /// Short delay with the invert bit set — a comb, not a resonator.
    pub const FLANGER: [u8; CHORUS_BYTES] = [42, 217, 91, 228, 40, 0x11, 0, 195];
    /// A fixed short delay.
    pub const SHORT_DELAY: [u8; CHORUS_BYTES] = [241, 0, 0, 0, 0, 0x01, 0, 187];
    /// The same with regeneration.
    pub const SHORT_DELAY_FEEDBACK: [u8; CHORUS_BYTES] = [241, 0, 0, 81, 0, 0x01, 31, 187];

    /// Every factory program, for tests and for a shelf menu.
    pub const ALL: [(&str, [u8; CHORUS_BYTES]); 8] = [
        ("Chorus 1", CHORUS_1),
        ("Chorus 2", CHORUS_2),
        ("Chorus 3", CHORUS_3),
        ("Chorus 4", CHORUS_4),
        ("Feedback", FEEDBACK),
        ("Flanger", FLANGER),
        ("Short Delay", SHORT_DELAY),
        ("Short Delay + Feedback", SHORT_DELAY_FEEDBACK),
    ];
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;
    const BLOCK: usize = 128;

    struct Bench {
        board: EfxBoard,
        left: Vec<f32>,
        right: Vec<f32>,
        reverb: Vec<f32>,
        chorus: Vec<f32>,
    }

    impl Bench {
        fn new(reverb_program: Option<&[u8]>, chorus_program: Option<&[u8]>) -> Self {
            let mut board = EfxBoard::new(SR);
            board.set_programs(reverb_program, chorus_program);
            board.set_wet(255, 255);
            board.set_gates(reverb_program.is_some(), chorus_program.is_some());

            Self {
                board,
                left: vec![0.0; BLOCK],
                right: vec![0.0; BLOCK],
                reverb: vec![0.0; BLOCK],
                chorus: vec![0.0; BLOCK],
            }
        }

        /// Render `blocks` quanta, feeding whatever `input` returns into both
        /// send buses, and collect the stereo return.
        fn run(&mut self, blocks: usize, mut input: impl FnMut(usize) -> f32) -> (Vec<f32>, Vec<f32>) {
            let mut out_l = Vec::with_capacity(blocks * BLOCK);
            let mut out_r = Vec::with_capacity(blocks * BLOCK);
            let mut sample = 0usize;

            for _ in 0..blocks {
                for i in 0..BLOCK {
                    let x = input(sample);
                    self.reverb[i] = x;
                    self.chorus[i] = x;
                    sample += 1;
                }

                self.left.fill(0.0);
                self.right.fill(0.0);
                self.board.prepare(BLOCK);
                self.board
                    .render(&self.reverb, &self.chorus, &mut self.left, &mut self.right);

                out_l.extend_from_slice(&self.left);
                out_r.extend_from_slice(&self.right);
            }

            (out_l, out_r)
        }
    }

    fn peak(samples: &[f32]) -> f32 {
        samples.iter().fold(0.0f32, |a, &b| a.max(math::abs(b)))
    }

    fn rms(samples: &[f32]) -> f32 {
        math::sqrt(samples.iter().map(|s| s * s).sum::<f32>() / samples.len() as f32)
    }

    /// When the impulse fires, in samples.
    ///
    /// Not at sample zero: the send gates are smoothed over about fifty
    /// milliseconds, so an impulse at power-on arrives while the gate is still
    /// shut and barely reaches the tank at all. That is the board behaving
    /// correctly and a test that ignores it measures nothing.
    const STRIKE: usize = 9600;

    /// One impulse, then silence — the classic way to look at a reverb.
    fn impulse(sample: usize) -> f32 {
        if (STRIKE..STRIKE + 8).contains(&sample) {
            1.0
        } else {
            0.0
        }
    }

    /// Seconds from the tail's peak until it falls 60 dB below it.
    ///
    /// Measured forward from the loudest window rather than from sample zero,
    /// so the silence before the strike and the reverb's own build-up do not
    /// count towards the decay.
    fn rt60(tail: &[f32]) -> f32 {
        let window = 2048;
        let energies: Vec<f32> = tail.chunks(window).map(rms).collect();

        let (loudest_at, loudest) = energies
            .iter()
            .enumerate()
            .fold((0usize, 0.0f32), |acc, (i, &e)| if e > acc.1 { (i, e) } else { acc });

        if loudest <= 0.0 {
            return 0.0;
        }

        let floor = loudest * 0.001;

        for (i, &e) in energies.iter().enumerate().skip(loudest_at) {
            if e < floor {
                return ((i - loudest_at) * window) as f32 / SR;
            }
        }

        // Never fell that far inside the render — report the window it had, so
        // a caller comparing two programs still gets an ordering.
        ((energies.len() - loudest_at) * window) as f32 / SR
    }

    #[test]
    fn every_factory_reverb_renders_finite_and_bounded() {
        for (name, program) in reverb::ALL {
            let mut bench = Bench::new(Some(&program), None);
            let (left, right) = bench.run(400, impulse);

            assert!(left.iter().all(|s| s.is_finite()), "{name} went non-finite");
            assert!(right.iter().all(|s| s.is_finite()), "{name} went non-finite");
            assert!(peak(&left) < 8.0, "{name} peaked at {}", peak(&left));
            assert!(peak(&left) > 0.001, "{name} produced nothing");
            assert!(!bench.board.is_faulted(), "{name} faulted");
        }
    }

    #[test]
    fn every_factory_chorus_renders_finite_and_bounded() {
        for (name, program) in chorus::ALL {
            let mut bench = Bench::new(None, Some(&program));
            let (left, right) = bench.run(200, |s| math::sin(s as f32 * 0.05) * 0.5);

            assert!(left.iter().all(|s| s.is_finite()), "{name} went non-finite");
            assert!(right.iter().all(|s| s.is_finite()), "{name} went non-finite");
            assert!(peak(&left) < 8.0, "{name} peaked at {}", peak(&left));
            assert!(peak(&left) > 0.001, "{name} produced nothing");
        }
    }

    #[test]
    fn hall_and_plate_are_audibly_different_programs() {
        // If these measure the same, the tank is not reading its own registers
        // and the whole 28-byte block is decoration.
        let mut hall = Bench::new(Some(&reverb::HALL_2), None);
        let (hall_out, _) = hall.run(3000, impulse);

        let mut plate = Bench::new(Some(&reverb::PLATE), None);
        let (plate_out, _) = plate.run(3000, impulse);

        let hall_tail = rt60(&hall_out);
        let plate_tail = rt60(&plate_out);

        assert!(
            hall_tail > plate_tail * 1.3,
            "Hall 2 ({hall_tail:.2}s) did not outlast Plate ({plate_tail:.2}s)"
        );
    }

    #[test]
    fn a_bigger_room_rings_longer_than_a_smaller_one() {
        let mut small = Bench::new(Some(&reverb::ROOM_1), None);
        let (small_out, _) = small.run(3000, impulse);

        let mut big = Bench::new(Some(&reverb::HALL_2), None);
        let (big_out, _) = big.run(3000, impulse);

        assert!(
            rt60(&big_out) > rt60(&small_out),
            "Hall 2 ({:.2}s) did not outlast Room 1 ({:.2}s)",
            rt60(&big_out),
            rt60(&small_out)
        );
    }

    #[test]
    fn the_tank_makes_stereo_out_of_a_mono_send() {
        // The figure-8 is supposed to decorrelate the two branches on its own.
        // Identical channels would mean the tapping is wrong.
        let mut bench = Bench::new(Some(&reverb::HALL_2), None);
        let (left, right) = bench.run(400, impulse);

        let difference: f32 = left
            .iter()
            .zip(&right)
            .map(|(l, r)| math::abs(l - r))
            .sum::<f32>()
            / left.len() as f32;

        assert!(difference > 1.0e-4, "the tank returned mono: {difference}");
    }

    #[test]
    fn runaway_echo_feedback_howls_but_stays_bounded() {
        // Feedback maps past unity ON PURPOSE. With a saturator inside the loop
        // that is a limit cycle, not an explosion — a register you are meant to
        // find rather than a fault.
        let mut program = reverb::DELAY;
        program[20] = 255;
        program[21] = 255;

        let mut bench = Bench::new(Some(&program), None);
        let (left, _) = bench.run(2000, impulse);

        assert!(left.iter().all(|s| s.is_finite()), "runaway went non-finite");
        assert!(peak(&left) < 20.0, "runaway reached {}", peak(&left));
        assert!(!bench.board.is_faulted());

        // And it must genuinely still be ringing long after the impulse.
        let tail = &left[left.len() - 48_000..];
        assert!(rms(tail) > 1.0e-4, "the runaway died out: {}", rms(tail));
    }

    #[test]
    fn absurd_registers_do_not_break_the_board() {
        // The premise of a 28-byte tank is that anything can be written to it.
        for pattern in [0u8, 1, 127, 254, 255] {
            let program = [pattern; REVERB_BYTES];
            let chorus_program = [pattern; CHORUS_BYTES];
            let mut bench = Bench::new(Some(&program), Some(&chorus_program));
            let (left, right) = bench.run(300, |s| math::sin(s as f32 * 0.03));

            assert!(
                left.iter().all(|s| s.is_finite()) && right.iter().all(|s| s.is_finite()),
                "a board of {pattern} went non-finite"
            );
            assert!(peak(&left) < 40.0, "a board of {pattern} reached {}", peak(&left));
        }
    }

    #[test]
    fn a_closed_gate_lets_the_tail_ring_out_rather_than_cutting_it() {
        let mut bench = Bench::new(Some(&reverb::HALL_2), None);
        bench.run(200, impulse);

        // Close the send. The lines stop being fed and decay on their own.
        bench.board.set_gates(false, false);
        let (during, _) = bench.run(20, |_| 0.0);
        let (after, _) = bench.run(600, |_| 0.0);

        assert!(rms(&during) > 0.0, "the tail was cut dead");
        assert!(
            rms(&after) < rms(&during),
            "the tail did not decay: {} then {}",
            rms(&during),
            rms(&after)
        );
    }

    #[test]
    fn programs_hold_while_the_gate_moves() {
        // The documented exception to immediate mode. A frame that asserts no
        // board closes the sends; it must NOT re-tune 28 coefficients, or every
        // dropped datagram would warble the tail.
        let mut bench = Bench::new(Some(&reverb::HALL_2), None);
        bench.run(100, impulse);

        let before = bench.board.reverb;
        bench.board.set_programs(None, None);
        bench.board.set_gates(false, false);
        bench.run(10, |_| 0.0);

        assert_eq!(bench.board.reverb, before, "a closed gate re-tuned the tank");
    }

    #[test]
    fn silence_clears_every_line() {
        let mut bench = Bench::new(Some(&reverb::HALL_2), None);
        bench.run(200, impulse);

        bench.board.silence();
        let (left, right) = bench.run(1, |_| 0.0);

        assert_eq!(peak(&left), 0.0, "silence left something in the lines");
        assert_eq!(peak(&right), 0.0);
    }

    #[test]
    fn the_flanger_bit_changes_the_sound() {
        // Bit 7 of the feedback register inverts. That one bit is the whole
        // difference between a flanger and a resonator.
        let mut positive = chorus::FLANGER;
        positive[3] &= 0x7f;

        let mut inverted = Bench::new(None, Some(&chorus::FLANGER));
        let (a, _) = inverted.run(200, |s| math::sin(s as f32 * 0.02) * 0.5);

        let mut plain = Bench::new(None, Some(&positive));
        let (b, _) = plain.run(200, |s| math::sin(s as f32 * 0.02) * 0.5);

        let difference: f32 =
            a.iter().zip(&b).map(|(x, y)| math::abs(x - y)).sum::<f32>() / a.len() as f32;

        assert!(difference > 1.0e-3, "the invert bit did nothing: {difference}");
    }

    #[test]
    fn the_chorus_modulates_rather_than_merely_delaying() {
        // A chorus whose LFO is dead is a delay. Look for the sweep.
        let mut bench = Bench::new(None, Some(&chorus::CHORUS_3));
        let (left, _) = bench.run(400, |s| math::sin(s as f32 * 0.04) * 0.5);

        let window = 4096;
        let energies: Vec<f32> = left[left.len() / 2..].chunks(window).map(rms).collect();
        let loud = energies.iter().fold(0.0f32, |a, &b| a.max(b));
        let quiet = energies.iter().fold(f32::MAX, |a, &b| a.min(b));

        assert!(loud > quiet * 1.05, "no modulation: {quiet} to {loud}");
    }

    #[test]
    fn an_empty_block_is_not_a_crash() {
        let mut board = EfxBoard::new(SR);
        board.prepare(0);
        board.render(&[], &[], &mut [], &mut []);
    }

    #[test]
    fn a_board_nobody_asserts_returns_nothing() {
        let mut bench = Bench::new(None, None);
        let (left, right) = bench.run(100, |s| math::sin(s as f32 * 0.05));

        assert_eq!(peak(&left), 0.0, "a shut board returned {}", peak(&left));
        assert_eq!(peak(&right), 0.0);
    }
}
