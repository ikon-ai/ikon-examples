//! The speech channel: a glottal sawtooth through three formant resonators,
//! plus a noise path for fricatives and stop bursts.
//!
//! This is the SAM school, not the ElevenLabs school. Robotic is the goal:
//! three fixed resonators, a monotone glottis, and no smoothing beyond what
//! keeps the filters from clicking. There is no way to make the chip *not*
//! sound robotic — only to choose which robot, which is what the voice
//! parameters are for.
//!
//! The wire carries `[phoneme id, duration in frames]` pairs and nothing else.
//! Ids are hardware: never renumber, only append.
//!
//! # One ROM, not two
//!
//! The prototype held this table twice — once in C# as ids, once in the browser
//! as formant targets, with a comment on the browser copy saying it "mirrors
//! the server's Phoneme table". Nothing made them mirror anything. Here the ids
//! and their formants are the same table, and the server reads it through the
//! same crate the browser runs.

use alloc::vec::Vec;

use crate::analog::biquad::Biquad;
use crate::math;

/// Phoneme ids. Hardware — never renumber, only append.
pub mod phoneme {
    /// Silence.
    pub const PAUSE: u8 = 0;
    /// bEEt.
    pub const IY: u8 = 1;
    /// bIt.
    pub const IH: u8 = 2;
    /// bEt.
    pub const EH: u8 = 3;
    /// bAt.
    pub const AE: u8 = 4;
    /// bUt.
    pub const AH: u8 = 5;
    /// fAther.
    pub const AA: u8 = 6;
    /// bOUght.
    pub const AO: u8 = 7;
    /// bOOk.
    pub const UH: u8 = 8;
    /// bOOt.
    pub const UW: u8 = 9;
    /// bIRd.
    pub const ER: u8 = 10;
    /// Nasal m.
    pub const M: u8 = 11;
    /// Nasal n.
    pub const N: u8 = 12;
    /// Nasal ng.
    pub const NG: u8 = 13;
    /// Liquid l.
    pub const L: u8 = 14;
    /// Liquid r.
    pub const R: u8 = 15;
    /// Glide w.
    pub const W: u8 = 16;
    /// Glide y.
    pub const Y: u8 = 17;
    /// Voiced stop b.
    pub const B: u8 = 18;
    /// Voiced stop d.
    pub const D: u8 = 19;
    /// Voiced stop g.
    pub const G: u8 = 20;
    /// Unvoiced stop p.
    pub const P: u8 = 21;
    /// Unvoiced stop t.
    pub const T: u8 = 22;
    /// Unvoiced stop k.
    pub const K: u8 = 23;
    /// Fricative f.
    pub const F: u8 = 24;
    /// Fricative v.
    pub const V: u8 = 25;
    /// THin.
    pub const TH: u8 = 26;
    /// THis.
    pub const DH: u8 = 27;
    /// Fricative s.
    pub const S: u8 = 28;
    /// Fricative z.
    pub const Z: u8 = 29;
    /// Fricative sh.
    pub const SH: u8 = 30;
    /// meaSure.
    pub const ZH: u8 = 31;
    /// Fricative h.
    pub const HH: u8 = 32;
    /// Affricate ch.
    pub const CH: u8 = 33;
    /// Affricate j.
    pub const JH: u8 = 34;

    /// How many ids the ROM defines.
    pub const COUNT: usize = 35;
}

/// One phoneme's entry in the ROM.
#[derive(Clone, Copy, Debug)]
pub struct Formants {
    /// First formant, in hertz. Zero means unvoiced.
    pub f1: f32,
    /// Second formant — the one `mouth` articulates.
    pub f2: f32,
    /// Third formant.
    pub f3: f32,
    /// How much glottis this phoneme carries, 0 to 1.
    pub voiced: f32,
    /// How much noise it carries.
    pub noise: f32,
    /// Where that noise sits.
    pub noise_hz: f32,
    /// Whether it is a stop: closure silence, then a burst.
    pub stop: bool,
    /// Default duration in 60 Hz frames.
    pub frames: u8,
}

const fn v(f1: f32, f2: f32, f3: f32, voiced: f32, frames: u8) -> Formants {
    Formants { f1, f2, f3, voiced, noise: 0.0, noise_hz: 0.0, stop: false, frames }
}

// Positional on purpose: a ROM row should read like a line of a datasheet, and
// naming eight fields per entry would bury the table in punctuation.
#[allow(clippy::too_many_arguments)]
const fn n(
    f1: f32,
    f2: f32,
    f3: f32,
    voiced: f32,
    noise: f32,
    noise_hz: f32,
    stop: bool,
    frames: u8,
) -> Formants {
    Formants { f1, f2, f3, voiced, noise, noise_hz, stop, frames }
}

/// The phoneme ROM.
pub const ROM: [Formants; phoneme::COUNT] = [
    v(0.0, 0.0, 0.0, 0.0, 4), // PAUSE
    v(270.0, 2290.0, 3010.0, 1.0, 9),
    v(390.0, 1990.0, 2550.0, 1.0, 7),
    v(530.0, 1840.0, 2480.0, 1.0, 8),
    v(660.0, 1720.0, 2410.0, 1.0, 9),
    v(520.0, 1190.0, 2390.0, 1.0, 7),
    v(730.0, 1090.0, 2440.0, 1.0, 10),
    v(570.0, 840.0, 2410.0, 1.0, 10),
    v(440.0, 1020.0, 2240.0, 1.0, 7),
    v(300.0, 870.0, 2240.0, 1.0, 9),
    v(490.0, 1350.0, 1690.0, 1.0, 10),
    v(250.0, 1100.0, 2200.0, 0.6, 6), // M
    v(250.0, 1700.0, 2600.0, 0.6, 6), // N
    v(250.0, 2300.0, 2500.0, 0.6, 7), // NG
    v(380.0, 1200.0, 2600.0, 0.9, 6), // L
    v(420.0, 1300.0, 1600.0, 0.9, 6), // R
    v(300.0, 700.0, 2200.0, 0.9, 6),  // W
    v(270.0, 2200.0, 3000.0, 0.9, 5), // Y
    n(200.0, 900.0, 2200.0, 0.3, 0.5, 500.0, true, 4), // B
    n(200.0, 1700.0, 2600.0, 0.3, 0.5, 3500.0, true, 4), // D
    n(200.0, 1900.0, 2400.0, 0.3, 0.5, 2000.0, true, 4), // G
    n(0.0, 0.0, 0.0, 0.0, 0.6, 500.0, true, 4),  // P
    n(0.0, 0.0, 0.0, 0.0, 0.6, 4000.0, true, 4), // T
    n(0.0, 0.0, 0.0, 0.0, 0.6, 2000.0, true, 4), // K
    n(0.0, 0.0, 0.0, 0.0, 0.35, 1400.0, false, 6), // F
    n(300.0, 1100.0, 2300.0, 0.5, 0.3, 1400.0, false, 6), // V
    n(0.0, 0.0, 0.0, 0.0, 0.3, 6000.0, false, 6), // TH
    n(300.0, 1300.0, 2500.0, 0.5, 0.25, 6000.0, false, 6), // DH
    n(0.0, 0.0, 0.0, 0.0, 0.55, 6500.0, false, 7), // S
    n(300.0, 1500.0, 2500.0, 0.5, 0.45, 6500.0, false, 7), // Z
    n(0.0, 0.0, 0.0, 0.0, 0.55, 2800.0, false, 7), // SH
    n(300.0, 1600.0, 2400.0, 0.5, 0.45, 2800.0, false, 7), // ZH
    n(0.0, 0.0, 0.0, 0.0, 0.3, 2000.0, false, 5), // HH
    n(0.0, 0.0, 0.0, 0.0, 0.6, 2800.0, true, 6),  // CH
    n(250.0, 1700.0, 2500.0, 0.4, 0.5, 2800.0, true, 6), // JH
];

/// How the same ROM is reshaped into a different robot.
///
/// These are SAM's own four knobs — pitch, speed, throat, mouth — plus breath,
/// droop and wobble. Speed never reaches the chip: the producer pre-scales the
/// phoneme durations, because a duration is what rides the wire.
#[derive(Clone, Copy, Debug)]
pub struct SpeechVoice {
    /// Glottis base frequency.
    pub pitch_hz: f32,
    /// Scales every formant — the length of the vocal tract.
    pub throat: f32,
    /// Scales the second formant — how far the mouth articulates.
    pub mouth: f32,
    /// Noise mixed into voiced phonemes; 1 is a whisper.
    pub breath: f32,
    /// Pitch fall per second, as a fraction — the machine running down.
    pub droop: f32,
    /// Slow glottis vibrato.
    pub wobble: f32,
}

impl Default for SpeechVoice {
    /// The stock announcer.
    fn default() -> Self {
        Self {
            pitch_hz: 110.0,
            throat: 1.0,
            mouth: 1.0,
            breath: 0.0,
            droop: 0.06,
            wobble: 0.0,
        }
    }
}

/// Relative level of the three formant resonators.
const FORMANT_GAINS: [f32; 3] = [1.0, 0.7, 0.35];

/// Output level of the whole channel.
const CHANNEL_GAIN: f32 = 0.9;

/// Glottis vibrato rate.
const WOBBLE_HZ: f32 = 5.0;

/// The speech chip.
pub struct SpeechChip {
    sample_rate: f32,
    voice: SpeechVoice,

    /// `[id, duration frames]` pairs, and where we are in them.
    script: Vec<(u8, u8)>,
    index: usize,
    in_phoneme: usize,
    phoneme_samples: usize,
    burst_at: usize,
    burst_fired: bool,
    tail: usize,
    elapsed: f32,

    glottis_phase: f32,
    wobble_phase: f32,
    noise_lfsr: u32,

    formants: [Biquad; 3],
    formant_hz: [f32; 3],
    formant_target: [f32; 3],
    noise_filter: Biquad,
    noise_hz: f32,
    noise_target_hz: f32,

    voiced_gain: f32,
    voiced_target: f32,
    noise_gain: f32,
    noise_target: f32,

    fast_k: f32,
    slow_k: f32,
    burst_k: f32,
}

impl SpeechChip {
    /// A powered-on, silent channel.
    pub fn new(sample_rate: f32) -> Self {
        let mut chip = Self {
            sample_rate,
            voice: SpeechVoice::default(),
            script: Vec::new(),
            index: 0,
            in_phoneme: 0,
            phoneme_samples: 0,
            burst_at: usize::MAX,
            burst_fired: false,
            tail: 0,
            elapsed: 0.0,
            glottis_phase: 0.0,
            wobble_phase: 0.0,
            noise_lfsr: 0x0bad_c0de,
            formants: [Biquad::new(); 3],
            formant_hz: [500.0, 1500.0, 2500.0],
            formant_target: [500.0, 1500.0, 2500.0],
            noise_filter: Biquad::new(),
            noise_hz: 2000.0,
            noise_target_hz: 2000.0,
            voiced_gain: 0.0,
            voiced_target: 0.0,
            noise_gain: 0.0,
            noise_target: 0.0,
            fast_k: 0.0,
            slow_k: 0.0,
            burst_k: 0.0,
        };

        chip.fast_k = math::smoothing_k(0.005, sample_rate);
        chip.burst_k = math::smoothing_k(0.004, sample_rate);
        chip.slow_k = math::smoothing_k(0.02, sample_rate);
        chip.solve_filters();
        chip
    }

    /// Whether anything is being said.
    pub fn is_speaking(&self) -> bool {
        self.index < self.script.len() || self.tail > 0
    }

    /// Start an utterance.
    ///
    /// `interrupt` is the console's "one mouth" rule: the current utterance is
    /// abandoned and this one starts. Without it the new script is queued behind
    /// the current one — the prototype overlapped them by building a second
    /// oscillator graph, which one channel cannot do and arguably should not:
    /// a mouth says one thing at a time.
    pub fn speak(&mut self, pairs: &[(u8, u8)], voice: SpeechVoice, interrupt: bool) {
        self.voice = voice;

        if interrupt || !self.is_speaking() {
            self.script.clear();
            self.index = 0;
            self.in_phoneme = 0;
            self.phoneme_samples = 0;
            self.elapsed = 0.0;
        }

        self.script.extend_from_slice(pairs);
        self.tail = 0;
    }

    /// Abandon whatever is being said and fall silent.
    pub fn stop(&mut self) {
        self.script.clear();
        self.index = 0;
        self.in_phoneme = 0;
        self.phoneme_samples = 0;
        self.voiced_target = 0.0;
        self.noise_target = 0.0;
        self.tail = 0;
    }

    /// Render one mono block, replacing whatever is in it.
    pub fn render(&mut self, out: &mut [f32]) {
        if out.is_empty() {
            return;
        }

        if !self.is_speaking() && self.voiced_gain < 1.0e-5 && self.noise_gain < 1.0e-5 {
            out.fill(0.0);
            return;
        }

        // Formant frequencies are slewed and their coefficients solved once per
        // block: a stepped formant clicks, and solving three biquads per sample
        // would cost more than the rest of the chip put together.
        for i in 0..3 {
            self.formant_hz[i] += (self.formant_target[i] - self.formant_hz[i]) * self.slow_k
                * out.len() as f32;
            self.formant_hz[i] = self.formant_hz[i].clamp(80.0, 8000.0);
        }

        self.noise_hz += (self.noise_target_hz - self.noise_hz) * self.slow_k * out.len() as f32;
        self.noise_hz = self.noise_hz.clamp(120.0, 12_000.0);
        self.solve_filters();

        let rate = self.sample_rate;

        for sample in out.iter_mut() {
            self.advance_script();

            self.voiced_gain += (self.voiced_target - self.voiced_gain) * self.slow_k;
            self.noise_gain += (self.noise_target - self.noise_gain) * self.burst_k;

            // Robotic monotone with the voice's downward drift.
            let mut hz = self.voice.pitch_hz * (1.0 - self.voice.droop * self.elapsed);

            if self.voice.wobble > 0.0 {
                self.wobble_phase += core::f32::consts::TAU * WOBBLE_HZ / rate;

                if self.wobble_phase > core::f32::consts::TAU {
                    self.wobble_phase -= core::f32::consts::TAU;
                }

                hz += self.voice.pitch_hz * 0.04 * self.voice.wobble * math::sin(self.wobble_phase);
            }

            hz = hz.max(50.0);
            self.glottis_phase += hz / rate;

            if self.glottis_phase >= 1.0 {
                self.glottis_phase -= 1.0;
            }

            // A raw sawtooth: the resonators are what make it a voice, and
            // band-limiting it would only file off the buzz that IS the sound.
            let glottis = (self.glottis_phase * 2.0 - 1.0) * self.voiced_gain;

            let mut voiced = 0.0;

            for (filter, gain) in self.formants.iter_mut().zip(FORMANT_GAINS) {
                voiced += filter.process(0, glottis) * gain;
            }

            let white = self.white();
            let noise = self.noise_filter.process(0, white) * self.noise_gain;

            *sample = (voiced + noise) * CHANNEL_GAIN;
            self.elapsed += 1.0 / rate;
        }

        if out.iter().any(|s| !s.is_finite()) {
            self.reset_filters();
            out.fill(0.0);
        }
    }

    /// Move the script on by one sample, applying a phoneme when it comes due.
    fn advance_script(&mut self) {
        if self.index >= self.script.len() {
            if self.tail > 0 {
                self.tail -= 1;
            } else {
                self.voiced_target = 0.0;
                self.noise_target = 0.0;
            }

            return;
        }

        if self.in_phoneme == 0 {
            self.begin_phoneme();
        }

        let entry = ROM[self.script[self.index].0.min(phoneme::COUNT as u8 - 1) as usize];

        if entry.stop && !self.burst_fired && self.in_phoneme >= self.burst_at {
            self.burst_fired = true;
            self.noise_target_hz = (entry.noise_hz * self.voice.throat).max(200.0);
            self.noise_target = entry.noise;
        } else if entry.stop && self.burst_fired {
            // The burst is a spike, not a level: thirty milliseconds after it
            // fires the noise is on its way back down.
            let since = self.in_phoneme - self.burst_at;

            if since as f32 > 0.03 * self.sample_rate {
                self.noise_target = 0.0;
            }
        }

        self.in_phoneme += 1;

        if self.in_phoneme >= self.phoneme_samples {
            self.index += 1;
            self.in_phoneme = 0;

            if self.index >= self.script.len() {
                // A short tail so the last phoneme releases rather than stops.
                self.tail = (0.15 * self.sample_rate) as usize;
                self.voiced_target = 0.0;
                self.noise_target = 0.0;
            }
        }
    }

    /// Load the targets for the phoneme now starting.
    fn begin_phoneme(&mut self) {
        let (id, frames) = self.script[self.index];
        let entry = ROM[id.min(phoneme::COUNT as u8 - 1) as usize];

        self.phoneme_samples =
            ((frames.max(1) as f32 / 60.0) * self.sample_rate) as usize;
        self.phoneme_samples = self.phoneme_samples.max(1);
        self.burst_fired = false;

        // Breath trades voiced power for noise; a full breath is a whisper.
        let voiced_scale = 1.0 - 0.7 * self.voice.breath;
        let breath_floor = self.voice.breath * 0.35;

        if entry.stop {
            // Closure silence, then the burst.
            self.voiced_target = entry.voiced * 0.06 * voiced_scale;
            self.noise_target = 0.0;
            let burst = (0.04 * self.sample_rate) as usize;
            self.burst_at = burst.min(self.phoneme_samples / 2);
            return;
        }

        self.burst_at = usize::MAX;

        if entry.f1 > 0.0 {
            self.formant_target[0] = entry.f1 * self.voice.throat;
        }

        if entry.f2 > 0.0 {
            self.formant_target[1] = entry.f2 * self.voice.throat * self.voice.mouth;
        }

        if entry.f3 > 0.0 {
            self.formant_target[2] = entry.f3 * self.voice.throat;
        }

        self.voiced_target = entry.voiced * 0.5 * voiced_scale;

        if entry.noise > 0.0 {
            self.noise_target_hz = (entry.noise_hz * self.voice.throat).max(200.0);
        }

        self.noise_target = if entry.voiced > 0.0 {
            (entry.noise * 0.5).max(breath_floor)
        } else {
            entry.noise * 0.5
        };
    }

    fn solve_filters(&mut self) {
        for i in 0..3 {
            self.formants[i].band_pass(self.formant_hz[i], 6.0, self.sample_rate);
        }

        self.noise_filter
            .band_pass(self.noise_hz, 1.2, self.sample_rate);
    }

    fn reset_filters(&mut self) {
        for filter in &mut self.formants {
            filter.reset();
        }

        self.noise_filter.reset();
        self.voiced_gain = 0.0;
        self.noise_gain = 0.0;
    }

    #[inline]
    fn white(&mut self) -> f32 {
        self.noise_lfsr ^= self.noise_lfsr << 13;
        self.noise_lfsr ^= self.noise_lfsr >> 17;
        self.noise_lfsr ^= self.noise_lfsr << 5;
        (self.noise_lfsr & 0xffff) as f32 / 32768.0 - 1.0
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;

    fn render(chip: &mut SpeechChip, seconds: f32) -> Vec<f32> {
        let blocks = (seconds * SR / 128.0) as usize;
        let mut out = Vec::new();

        for _ in 0..blocks {
            let mut block = [0.0f32; 128];
            chip.render(&mut block);
            out.extend_from_slice(&block);
        }

        out
    }

    fn peak(samples: &[f32]) -> f32 {
        samples.iter().fold(0.0f32, |a, &b| a.max(math::abs(b)))
    }

    fn rms(samples: &[f32]) -> f32 {
        math::sqrt(samples.iter().map(|s| s * s).sum::<f32>() / samples.len() as f32)
    }

    /// "hello" in phonemes, at default durations. The ROM has no OW, so the
    /// last vowel is UW — which is the kind of robotic mispronunciation this
    /// chip is supposed to make.
    fn hello() -> Vec<(u8, u8)> {
        [phoneme::HH, phoneme::EH, phoneme::L, phoneme::UW]
            .iter()
            .map(|&id| (id, ROM[id as usize].frames))
            .collect()
    }

    #[test]
    fn a_silent_chip_renders_silence() {
        let mut chip = SpeechChip::new(SR);
        let out = render(&mut chip, 0.2);
        assert_eq!(peak(&out), 0.0, "an idle chip made {}", peak(&out));
        assert!(!chip.is_speaking());
    }

    #[test]
    fn an_utterance_makes_sound_and_then_stops() {
        let mut chip = SpeechChip::new(SR);
        chip.speak(&hello(), SpeechVoice::default(), true);

        let out = render(&mut chip, 1.5);
        assert!(out.iter().all(|s| s.is_finite()));

        let spoken = &out[..out.len() / 3];
        let after = &out[out.len() * 2 / 3..];

        assert!(rms(spoken) > 0.001, "the chip said nothing: {}", rms(spoken));
        assert!(
            rms(after) < rms(spoken) * 0.1,
            "the chip never stopped: {} then {}",
            rms(spoken),
            rms(after)
        );
        assert!(!chip.is_speaking());
    }

    #[test]
    fn the_output_stays_bounded() {
        let mut chip = SpeechChip::new(SR);
        chip.speak(&hello(), SpeechVoice { breath: 1.0, wobble: 1.0, ..Default::default() }, true);
        let out = render(&mut chip, 1.5);

        assert!(peak(&out) < 4.0, "speech peaked at {}", peak(&out));
    }

    #[test]
    fn throat_moves_the_formants() {
        // Throat scales every formant DIRECTLY, so a low throat is a big
        // resonant cavity — that is what makes Giant a giant and Gremlin a
        // gremlin. Higher throat, higher formants, more zero crossings.
        let centroid = |throat: f32| {
            let mut chip = SpeechChip::new(SR);
            chip.speak(
                &[(phoneme::AA, 60)],
                SpeechVoice { throat, droop: 0.0, ..Default::default() },
                true,
            );
            let out = render(&mut chip, 0.9);
            let tail = &out[out.len() / 3..out.len() * 2 / 3];

            // Zero crossings are a cheap proxy for spectral centre.
            tail.windows(2).filter(|w| (w[0] < 0.0) != (w[1] < 0.0)).count()
        };

        let low = centroid(0.7);
        let high = centroid(1.4);
        assert!(high > low, "throat did nothing: {low} at 0.7 vs {high} at 1.4");
    }

    #[test]
    fn breath_trades_voicing_for_noise() {
        // Measured as PERIODICITY, not level. A whisper is not quieter — noise
        // through a wide band-pass carries more broadband energy than a saw
        // through three narrow formants — it is less periodic. Breath trades
        // character, and a level test would report the opposite of the truth.
        let periodicity = |breath: f32| {
            let mut chip = SpeechChip::new(SR);
            chip.speak(
                &[(phoneme::AA, 60)],
                SpeechVoice { breath, droop: 0.0, ..Default::default() },
                true,
            );
            let out = render(&mut chip, 0.9);
            let tail = &out[out.len() / 3..out.len() * 2 / 3];

            // Normalised autocorrelation at the glottal period.
            let lag = (SR / SpeechVoice::default().pitch_hz) as usize;
            let mut correlation = 0.0f32;
            let mut energy = 0.0f32;

            for i in 0..tail.len() - lag {
                correlation += tail[i] * tail[i + lag];
                energy += tail[i] * tail[i];
            }

            if energy <= 0.0 {
                return 0.0;
            }

            correlation / energy
        };

        let clear = periodicity(0.0);
        let whisper = periodicity(1.0);

        assert!(clear > 0.3, "a clear vowel was not periodic: {clear}");
        assert!(
            whisper < clear * 0.7,
            "breath did not de-voice: {clear} clear vs {whisper} whispered"
        );
    }

    #[test]
    fn interrupt_replaces_and_queueing_appends() {
        let mut chip = SpeechChip::new(SR);
        chip.speak(&[(phoneme::AA, 60), (phoneme::IY, 60)], SpeechVoice::default(), true);
        render(&mut chip, 0.1);

        // One mouth: interrupting drops what was left.
        chip.speak(&[(phoneme::S, 6)], SpeechVoice::default(), true);
        assert_eq!(chip.script.len(), 1, "interrupt did not replace the script");

        chip.speak(&[(phoneme::T, 6)], SpeechVoice::default(), false);
        assert_eq!(chip.script.len(), 2, "a queued utterance did not append");
    }

    #[test]
    fn stop_falls_silent() {
        let mut chip = SpeechChip::new(SR);
        chip.speak(&hello(), SpeechVoice::default(), true);
        render(&mut chip, 0.1);
        chip.stop();

        let out = render(&mut chip, 0.5);
        assert!(!chip.is_speaking());
        assert!(rms(&out[out.len() / 2..]) < 1.0e-4, "stop left it talking");
    }

    #[test]
    fn an_unknown_phoneme_id_does_not_panic() {
        // Ids are hardware and the wire is not trusted: a producer from the
        // future may name a phoneme this ROM has never heard of.
        let mut chip = SpeechChip::new(SR);
        chip.speak(&[(200, 8), (255, 8), (0, 4)], SpeechVoice::default(), true);
        let out = render(&mut chip, 0.6);
        assert!(out.iter().all(|s| s.is_finite()));
    }

    #[test]
    fn a_zero_duration_phoneme_still_advances() {
        // Otherwise the script would stall forever on it and the chip would
        // hold one sound until the page closed.
        let mut chip = SpeechChip::new(SR);
        chip.speak(&[(phoneme::AA, 0), (phoneme::IY, 0), (phoneme::S, 2)], SpeechVoice::default(), true);
        render(&mut chip, 0.6);
        assert!(!chip.is_speaking(), "a zero-length phoneme stalled the script");
    }

    #[test]
    fn every_rom_entry_renders() {
        for id in 0..phoneme::COUNT as u8 {
            let mut chip = SpeechChip::new(SR);
            chip.speak(&[(id, ROM[id as usize].frames)], SpeechVoice::default(), true);
            let out = render(&mut chip, 0.6);

            assert!(out.iter().all(|s| s.is_finite()), "phoneme {id} went non-finite");
            assert!(peak(&out) < 4.0, "phoneme {id} peaked at {}", peak(&out));

            if id != phoneme::PAUSE {
                assert!(rms(&out) > 1.0e-5, "phoneme {id} was silent");
            }
        }
    }

    #[test]
    fn a_pause_is_silent() {
        let mut chip = SpeechChip::new(SR);
        chip.speak(&[(phoneme::PAUSE, 30)], SpeechVoice::default(), true);
        let out = render(&mut chip, 0.4);
        assert!(rms(&out) < 1.0e-4, "PAUSE made a sound: {}", rms(&out));
    }

    #[test]
    fn an_empty_block_is_not_a_crash() {
        SpeechChip::new(SR).render(&mut []);
    }
}
