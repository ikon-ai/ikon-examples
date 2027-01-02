//! The oscillator: one phase accumulator, an optional detuned second, and a
//! 23-bit LFSR for noise.
//!
//! Pulse and saw are band limited with polyBLEP. A naive square at 60 Hz on a
//! 216-line raster aliases into a metallic shimmer that reads as a bug rather
//! than as a chip, and the correction is four lines of arithmetic.

use crate::math;
use crate::vox::regs::{flag, wave};

/// The LFSR clock used when a noise voice leaves its frequency register at
/// zero — the mid "white" setting.
const DEFAULT_NOISE_CLOCK: f32 = 26_000.0;

/// The neighbouring voice, as sync and ring modulation see it.
///
/// Both effects read the voice one place down the chain, which is why they are
/// one argument and not two: a phase without the wrap flag that produced it is
/// half a reading.
#[derive(Clone, Copy, Debug, Default)]
pub struct Neighbour {
    /// The neighbour's oscillator phase, which ring modulation reads the sign of.
    pub phase: f32,
    /// Whether the neighbour's phase wrapped, which hard sync resets on.
    pub wrapped: bool,
}

/// The polyBLEP correction around a discontinuity at phase `t` with step `dt`.
#[inline]
fn poly_blep(t: f32, dt: f32) -> f32 {
    if t < dt {
        let x = t / dt;
        x + x - x * x - 1.0
    } else if t > 1.0 - dt {
        let x = (t - 1.0) / dt;
        x * x + x + x + 1.0
    } else {
        0.0
    }
}

/// One voice's oscillator.
#[derive(Clone, Copy, Debug)]
pub struct Oscillator {
    phase: f32,
    phase2: f32,
    /// True on the sample where the main phase wrapped — what hard sync reads.
    wrapped: bool,
    lfsr: u32,
    lfsr_phase: f32,
    noise_out: f32,
    noise_clock: f32,
    /// Half the detune ratio, precomputed per block.
    det_half: f32,
    detune: f32,
}

impl Oscillator {
    /// A powered-on oscillator. `index` seeds the noise register so the five
    /// voices do not produce identical noise.
    pub fn new(index: usize) -> Self {
        Self {
            phase: 0.0,
            // The second oscillator starts a half cycle out, so a voice detuned
            // to exactly zero cents beats against itself instead of doubling.
            phase2: 0.5,
            wrapped: false,
            lfsr: 0x007f_fff8 ^ (index as u32).wrapping_mul(0x1234),
            lfsr_phase: 0.0,
            noise_out: 0.0,
            noise_clock: DEFAULT_NOISE_CLOCK,
            det_half: 1.0,
            detune: 0.0,
        }
    }

    /// Load the detune register: 0 switches the second oscillator off, otherwise
    /// the byte is cents around 128.
    pub fn set_detune(&mut self, reg: u8) {
        self.detune = if reg == 0 {
            0.0
        } else {
            math::powf(2.0, (reg as f32 - 128.0) / 1200.0)
        };
        self.det_half = if self.detune == 0.0 {
            1.0
        } else {
            math::sqrt(self.detune)
        };
    }

    /// Load the LFSR clock from the frequency register. Raw quarter-hertz units
    /// read as hertz give four times the headroom into the bright-hiss range,
    /// which is the same trick the SID's noise played.
    pub fn set_noise_clock(&mut self, freq_q: u16) {
        self.noise_clock = if freq_q > 0 {
            freq_q as f32
        } else {
            DEFAULT_NOISE_CLOCK
        };
    }

    /// Whether the main phase wrapped on the last sample.
    #[inline]
    pub fn wrapped(&self) -> bool {
        self.wrapped
    }

    /// The main phase, which the next voice's ring modulator reads.
    #[inline]
    pub fn phase(&self) -> f32 {
        self.phase
    }

    /// Force the phase to zero — hard sync.
    #[inline]
    pub fn sync(&mut self) {
        self.phase = 0.0;
    }

    /// Advance one sample and return the waveform.
    #[inline]
    pub fn tick(
        &mut self,
        freq: f32,
        wave_bits: u8,
        flags: u8,
        pulse_width: f32,
        sample_rate: f32,
        neighbour: Neighbour,
    ) -> f32 {
        // Detune splits both ways around the written pitch: one oscillator flat
        // by half of it, the other sharp by half. Detuning only the second
        // upward would leave the pair's perceived pitch sharp by half the
        // setting, so a detuned voice would play out of tune against every
        // voice that is not detuned — which is a wrong note, not a wide sound.
        let dt = freq / sample_rate / self.det_half;
        self.wrapped = false;

        if dt > 0.0 {
            self.phase += dt;

            if self.phase >= 1.0 {
                self.phase -= 1.0;
                self.wrapped = true;
            }
        }

        if flags & flag::SYNC != 0 && neighbour.wrapped {
            self.phase = 0.0;
        }

        let mut out = self.shape(wave_bits, self.phase, dt, pulse_width);

        if wave_bits & wave::TRI != 0 && wave_bits & wave::PULSE == 0 && flags & flag::RING != 0 {
            out *= if neighbour.phase < 0.5 { 1.0 } else { -1.0 };
        }

        if wave_bits & wave::NOISE != 0 && wave_bits & (wave::PULSE | wave::TRI | wave::SAW) == 0 {
            self.lfsr_phase += self.noise_clock / sample_rate;

            while self.lfsr_phase >= 1.0 {
                self.lfsr_phase -= 1.0;
                let bit = ((self.lfsr >> 22) ^ (self.lfsr >> 17)) & 1;
                self.lfsr = ((self.lfsr << 1) | bit) & 0x007f_ffff;
                self.noise_out = (self.lfsr & 0xff) as f32 / 127.5 - 1.0;
            }

            out = self.noise_out;
        }

        // The detune oscillator runs the same waveform a few cents away and is
        // averaged in, so a voice keeps its level and gains the slow beating one
        // oscillator cannot make on its own. It takes no part in sync or ring —
        // those read the neighbouring voice, and there is one of those — and
        // noise has nothing to detune.
        if self.detune != 0.0 && wave_bits & wave::NOISE == 0 {
            let dt2 = dt * self.detune;
            self.phase2 += dt2;

            if self.phase2 >= 1.0 {
                self.phase2 -= 1.0;
            }

            let second = self.shape(wave_bits, self.phase2, dt2, pulse_width);

            // Root two, not a half: the pair is detuned and so sums
            // incoherently, and halving would cost 3 dB the moment detune came on.
            out = (out + second) * core::f32::consts::FRAC_1_SQRT_2;
        }

        out
    }

    /// The waveform at a given phase, before ring modulation and detune mixing.
    #[inline]
    fn shape(&self, wave_bits: u8, phase: f32, dt: f32, pulse_width: f32) -> f32 {
        if wave_bits & wave::PULSE != 0 {
            let edge = if phase < pulse_width { 1.0 } else { -1.0 };
            let fall = (phase - pulse_width + 1.0) % 1.0;
            edge + poly_blep(phase, dt) - poly_blep(fall, dt)
        } else if wave_bits & wave::TRI != 0 {
            if phase < 0.5 {
                phase * 4.0 - 1.0
            } else {
                3.0 - phase * 4.0
            }
        } else if wave_bits & wave::SAW != 0 {
            phase * 2.0 - 1.0 - poly_blep(phase, dt)
        } else {
            0.0
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;

    fn render(osc: &mut Oscillator, freq: f32, bits: u8, n: usize) -> Vec<f32> {
        (0..n)
            .map(|_| osc.tick(freq, bits, 0, 0.5, SR, Neighbour::default()))
            .collect()
    }

    #[test]
    fn every_waveform_stays_in_range() {
        for bits in [wave::PULSE, wave::TRI, wave::SAW, wave::NOISE] {
            let mut osc = Oscillator::new(0);
            let out = render(&mut osc, 440.0, bits, 4800);
            let peak = out.iter().fold(0.0f32, |a, &b| a.max(math::abs(b)));

            assert!(peak.is_finite(), "wave {bits} went non-finite");
            assert!(peak <= 2.0, "wave {bits} peaked at {peak}");
            assert!(peak > 0.4, "wave {bits} was nearly silent at {peak}");
        }
    }

    #[test]
    fn triangle_is_continuous() {
        // The band-limited waves step by design; the triangle must not, and a
        // jump here would mean the phase accumulator is broken.
        let mut osc = Oscillator::new(0);
        let out = render(&mut osc, 440.0, wave::TRI, 2400);
        let biggest = out
            .windows(2)
            .fold(0.0f32, |a, w| a.max(math::abs(w[1] - w[0])));

        assert!(biggest < 0.1, "triangle jumped by {biggest}");
    }

    #[test]
    fn saw_runs_at_the_frequency_it_was_given() {
        let mut osc = Oscillator::new(0);
        let out = render(&mut osc, 100.0, wave::SAW, SR as usize);
        // A saw resets once per cycle; count the resets over one second.
        let resets = out.windows(2).filter(|w| w[1] - w[0] < -1.0).count();

        assert!(
            (99..=101).contains(&resets),
            "counted {resets} cycles, wanted 100"
        );
    }

    #[test]
    fn polyblep_tames_the_pulse_edges() {
        // Without band limiting a pulse steps by exactly 2. The correction must
        // soften that, which is the whole point of carrying it.
        let mut osc = Oscillator::new(0);
        let out = render(&mut osc, 2000.0, wave::PULSE, 4800);
        let biggest = out
            .windows(2)
            .fold(0.0f32, |a, w| a.max(math::abs(w[1] - w[0])));

        assert!(biggest < 1.9, "pulse edge was not band limited: {biggest}");
    }

    #[test]
    fn noise_does_not_repeat_within_a_second() {
        // A 23-bit maximal LFSR runs 8388607 steps before repeating. Catching a
        // short cycle here catches a mistyped tap, which sounds like a buzz.
        let mut osc = Oscillator::new(0);
        osc.set_noise_clock(0);
        let out = render(&mut osc, 0.0, wave::NOISE, 48_000);

        let first = &out[..1000];
        let later = &out[24_000..25_000];
        let same = first.iter().zip(later).filter(|(a, b)| a == b).count();

        assert!(same < 500, "noise repeated: {same} of 1000 samples matched");
    }

    #[test]
    fn noise_voices_differ_from_each_other() {
        // Seeded per voice, so two noise channels are not one louder channel.
        let mut a = Oscillator::new(0);
        let mut b = Oscillator::new(1);
        let left = render(&mut a, 0.0, wave::NOISE, 2000);
        let right = render(&mut b, 0.0, wave::NOISE, 2000);
        let same = left.iter().zip(&right).filter(|(a, b)| a == b).count();

        assert!(same < 1000, "two voices produced the same noise");
    }

    #[test]
    fn hard_sync_resets_the_phase() {
        let mut osc = Oscillator::new(0);
        osc.tick(440.0, wave::SAW, 0, 0.5, SR, Neighbour::default());
        assert!(osc.phase() > 0.0);

        osc.tick(
            440.0,
            wave::SAW,
            flag::SYNC,
            0.5,
            SR,
            Neighbour {
                phase: 0.0,
                wrapped: true,
            },
        );
        assert_eq!(osc.phase(), 0.0);
    }

    #[test]
    fn ring_mod_inverts_against_the_neighbour() {
        let mut osc = Oscillator::new(0);
        let mut mirror = Oscillator::new(0);

        // Same phase, neighbour on each side of its half cycle.
        let up = osc.tick(
            440.0,
            wave::TRI,
            flag::RING,
            0.5,
            SR,
            Neighbour {
                phase: 0.25,
                wrapped: false,
            },
        );
        let down = mirror.tick(
            440.0,
            wave::TRI,
            flag::RING,
            0.5,
            SR,
            Neighbour {
                phase: 0.75,
                wrapped: false,
            },
        );

        assert!(
            (up + down).abs() < 1.0e-6,
            "ring mod did not invert: {up} vs {down}"
        );
    }

    #[test]
    fn detune_holds_its_level() {
        // Root-two normalisation: switching detune on must not change how loud
        // the voice is, or every detuned lead needs its volume rewritten.
        let mut plain = Oscillator::new(0);
        let mut wide = Oscillator::new(0);
        wide.set_detune(138);

        let dry: f32 = render(&mut plain, 220.0, wave::SAW, 48_000)
            .iter()
            .map(|s| s * s)
            .sum();
        let wet: f32 = render(&mut wide, 220.0, wave::SAW, 48_000)
            .iter()
            .map(|s| s * s)
            .sum();

        let ratio = wet / dry;
        assert!(
            (0.8..1.25).contains(&ratio),
            "detune changed the level by {ratio}x"
        );
    }

    #[test]
    fn detune_actually_beats() {
        // Ten cents apart must produce a slow amplitude beat. Without it the
        // register is doing nothing and the lead is not wide.
        let mut osc = Oscillator::new(0);
        osc.set_detune(138);
        let out = render(&mut osc, 220.0, wave::SAW, 48_000);

        let window = 2400;
        let energy: Vec<f32> = out
            .chunks(window)
            .map(|c| c.iter().map(|s| s * s).sum::<f32>() / window as f32)
            .collect();

        let high = energy.iter().fold(0.0f32, |a, &b| a.max(b));
        let low = energy.iter().fold(f32::MAX, |a, &b| a.min(b));

        assert!(high > low * 1.15, "no beating: {low} to {high}");
    }

    #[test]
    fn zero_detune_register_is_off() {
        let mut osc = Oscillator::new(0);
        osc.set_detune(0);
        let a = render(&mut osc, 220.0, wave::SAW, 480);

        let mut plain = Oscillator::new(0);
        let b = render(&mut plain, 220.0, wave::SAW, 480);

        assert_eq!(a, b, "detune 0 changed the sound");
    }
}
