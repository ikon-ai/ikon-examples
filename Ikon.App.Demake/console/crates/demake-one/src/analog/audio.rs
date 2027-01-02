//! The output stage: one saturating amplifier, one supply rail, one converter,
//! one small plastic speaker.
//!
//! VOX itself stays exact — five voices writing registers — and every bit of
//! character happens here, after the mixer, where a cart cannot reach it.
//!
//! The two controls that make the channels interfere are **drive** and **sag**.
//! Drive is a shared nonlinearity, so two voices through it produce sum and
//! difference tones neither one played; sag is a shared supply, so a loud bass
//! note ducks everything above it. That is the console's emergent
//! cross-channel behaviour — not an effect bolted onto each voice, but one
//! amplifier that all of them have to share.
//!
//! # What the prototype could not do
//!
//! This stage was a Web Audio node graph, which meant its filter state belonged
//! to the browser. A single non-finite sample reaching those biquads stayed in
//! them for the lifetime of the page: the console went silent and there was no
//! way back short of a reload, and no way to see it had happened. Owning the
//! state makes that recoverable in three lines — which is the whole argument
//! for the stage living here.

use crate::analog::biquad::Biquad;
use crate::math;

/// Everything the output stage is tuned by.
///
/// The defaults are the shipped console. They were voiced by ear against each
/// other, so moving one in isolation usually sounds worse than moving none.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct AudioParams {
    /// Final output gain, ahead of the limiter.
    pub master_gain: f32,
    /// Amplifier drive, 0 clean to 1 hot.
    pub drive: f32,
    /// How far the supply rail collapses under load.
    pub sag: f32,
    /// How long the rail takes to come back, in milliseconds.
    pub sag_recovery_ms: f32,
    /// The amplifier's own bandwidth limit.
    pub slew_hz: f32,
    /// Centre of the speaker's resonant peak.
    pub resonance_hz: f32,
    /// How much that peak lifts, in decibels.
    pub resonance_db: f32,
    /// Where the little cabinet stops reproducing bass.
    pub highpass_hz: f32,
    /// Converter word length.
    pub crush_bits: f32,
    /// Converter clock.
    pub crush_rate: f32,
    /// Noise floor.
    pub hiss: f32,
}

impl Default for AudioParams {
    fn default() -> Self {
        Self {
            master_gain: 0.22,
            drive: 0.3,
            sag: 0.16,
            sag_recovery_ms: 140.0,
            slew_hz: 7000.0,
            resonance_hz: 900.0,
            resonance_db: 5.0,
            highpass_hz: 140.0,
            crush_bits: 12.0,
            crush_rate: 32_000.0,
            hiss: 0.006,
        }
    }
}

/// Where the drive curve puts its knee, as a fraction of the tanh's own scale.
///
/// The knee has to sit at the top of the range or the stage is not an amplifier
/// running out of headroom, it is a compressor. Normalising a tanh to unity at
/// *full scale* — the obvious way to write this — puts the knee at about a
/// third of full scale and leaves `k/tanh(k)` of gain at the origin, which at
/// the shipped drive is ten decibels of makeup in front of a limiter:
/// everything quiet gets lifted, everything loud gets flattened, and the
/// console sounds squashed no matter what the chip sends it.
const DRIVE_HEADROOM: f32 = 0.3;

/// Where the limiter stops being a wire.
const LIMIT_THRESHOLD: f32 = 0.75;

/// The output stage.
pub struct AnalogAudio {
    sample_rate: f32,
    params: AudioParams,
    bypass: bool,

    slew: Biquad,
    resonance: Biquad,
    highpass: Biquad,

    drive_scale: f32,
    drive_knee: f32,

    // One converter clock and one held sample per channel: a stereo DAC latches
    // both channels together. Two independent phases would double the effective
    // sample rate and quietly change the crush character.
    crush_phase: f32,
    crush_held: [f32; 2],

    sag_gain: f32,
    sag_target: f32,
    sag_k: f32,

    master: f32,
    hiss_level: f32,
    noise: u32,
}

impl AnalogAudio {
    /// A powered-on stage at the shipped settings.
    pub fn new(sample_rate: f32) -> Self {
        let mut stage = Self {
            sample_rate,
            params: AudioParams::default(),
            bypass: false,
            slew: Biquad::new(),
            resonance: Biquad::new(),
            highpass: Biquad::new(),
            drive_scale: 1.0,
            drive_knee: 1.0,
            crush_phase: 1.0,
            crush_held: [0.0; 2],
            sag_gain: 1.0,
            sag_target: 1.0,
            sag_k: 0.0,
            master: 0.22,
            hiss_level: 0.006,
            noise: 0x1234_5678,
        };

        stage.set_params(AudioParams::default());
        stage.sag_gain = 1.0;
        stage.master = stage.params.master_gain;
        stage
    }

    /// Load a new tuning. Coefficients are solved here, never per sample.
    pub fn set_params(&mut self, params: AudioParams) {
        self.params = params;
        let rate = self.sample_rate;

        self.slew.low_pass(params.slew_hz, 1.0, rate);
        self.resonance
            .peaking(params.resonance_hz, 1.1, params.resonance_db, rate);
        self.highpass.high_pass(params.highpass_hz, 1.0, rate);

        let k = 1.0 + params.drive.clamp(0.0, 1.0) * 7.0;
        let slope = k / math::tanh(k);
        self.drive_knee = k * DRIVE_HEADROOM;
        self.drive_scale = slope / self.drive_knee;

        self.hiss_level = params.hiss.max(0.0);
        self.sag_k = 1.0 - math::exp(-1.0 / ((params.sag_recovery_ms.max(5.0) / 1000.0) * rate));
    }

    /// The tuning currently loaded.
    pub fn params(&self) -> AudioParams {
        self.params
    }

    /// Route around the whole stage. The bench's A/B switch.
    pub fn set_bypass(&mut self, bypass: bool) {
        self.bypass = bypass;
    }

    /// Zero every filter and start the rail again.
    pub fn reset(&mut self) {
        self.slew.reset();
        self.resonance.reset();
        self.highpass.reset();
        self.crush_held = [0.0; 2];
        self.crush_phase = 1.0;
        self.sag_gain = 1.0;
        self.sag_target = 1.0;
    }

    /// Whether any filter state has gone non-finite.
    pub fn is_faulted(&self) -> bool {
        self.slew.is_faulted()
            || self.resonance.is_faulted()
            || self.highpass.is_faulted()
            || !self.sag_gain.is_finite()
            || !self.crush_held[0].is_finite()
            || !self.crush_held[1].is_finite()
    }

    /// The supply rail's current gain, 1 being fully recovered.
    pub fn rail(&self) -> f32 {
        self.sag_gain
    }

    /// Run one block through the stage, in place.
    pub fn process(&mut self, left: &mut [f32], right: &mut [f32]) {
        let n = left.len().min(right.len());

        if n == 0 {
            return;
        }

        if self.bypass {
            // Still bounded: the limiter is the one node nothing routes around,
            // because the effects board can produce a runaway and a bypassed
            // stage must not put it on the speaker.
            for i in 0..n {
                left[i] = limit(left[i]);
                right[i] = limit(right[i]);
            }

            return;
        }

        // The rail follows the signal going IN, not the signal coming out —
        // a supply droops from the current the amplifier draws, which is set
        // before any of the shaping downstream.
        let mut sum = 0.0f32;

        for i in 0..n {
            let mono = (left[i] + right[i]) * 0.5;
            sum += mono * mono;
        }

        let rms = math::sqrt(sum / n as f32);

        if rms.is_finite() {
            self.sag_target = 1.0 - self.params.sag * (rms * 3.2).min(1.0);
        }

        let crush_levels = math::powf(2.0, self.params.crush_bits.max(2.0)) - 1.0;
        let crush_step = (self.params.crush_rate / self.sample_rate).min(1.0);
        let master = self.params.master_gain;

        for i in 0..n {
            self.sag_gain += (self.sag_target - self.sag_gain) * self.sag_k;

            let mut l = left[i] + self.hiss();
            let mut r = right[i] + self.hiss();

            l = self.shape(l);
            r = self.shape(r);

            l = self.slew.process(0, l);
            r = self.slew.process(1, r);
            l = self.resonance.process(0, l);
            r = self.resonance.process(1, r);
            l = self.highpass.process(0, l);
            r = self.highpass.process(1, r);

            // The converter, latching both channels on one clock.
            self.crush_phase += crush_step;

            if self.crush_phase >= 1.0 {
                self.crush_phase -= 1.0;
                self.crush_held[0] = quantise(l, crush_levels);
                self.crush_held[1] = quantise(r, crush_levels);
            }

            l = self.crush_held[0] * self.sag_gain * master;
            r = self.crush_held[1] * self.sag_gain * master;

            left[i] = limit(l);
            right[i] = limit(r);
        }

        // One NaN anywhere upstream would live in these filters forever. The
        // prototype had no way back from that at all; here it costs a reset and
        // one silent block.
        if self.is_faulted() || left[..n].iter().any(|s| !s.is_finite()) {
            self.reset();
            left[..n].fill(0.0);
            right[..n].fill(0.0);
        }
    }

    /// The amplifier's soft clip.
    ///
    /// Deliberately exceeds unity on the way: the shaper is mid-chain, not the
    /// output, and the master gain lands the asymptote just under the limiter's
    /// threshold — which is what makes the stage self-limiting rather than
    /// limited. The input is clamped first because the prototype's waveshaper
    /// clamped its domain, and that bound is part of the voicing.
    #[inline]
    fn shape(&self, x: f32) -> f32 {
        self.drive_scale * math::tanh(self.drive_knee * x.clamp(-1.0, 1.0))
    }

    /// One sample of noise floor.
    ///
    /// Drawn per channel from one generator, so the two sides are uncorrelated.
    /// A single buffer up-mixed would put perfectly correlated hiss dead centre,
    /// which reads as a fault rather than as a noise floor.
    #[inline]
    fn hiss(&mut self) -> f32 {
        self.noise ^= self.noise << 13;
        self.noise ^= self.noise >> 17;
        self.noise ^= self.noise << 5;
        ((self.noise & 0xffff) as f32 / 32768.0 - 1.0) * self.hiss_level
    }
}

/// Quantise to a converter word length.
#[inline]
fn quantise(x: f32, levels: f32) -> f32 {
    let clamped = x.clamp(-1.0, 1.0);
    let stepped = clamped * levels;
    // `round` is std; nearest-integer by hand keeps the crate on core.
    let rounded = if stepped >= 0.0 {
        (stepped + 0.5) as i32 as f32
    } else {
        (stepped - 0.5) as i32 as f32
    };
    rounded / levels
}

/// Exactly linear to the threshold, then a soft knee that cannot exceed unity.
///
/// This is the one stage nothing routes around: the converter's own clamp is
/// bypassable and the effects board can genuinely run away, so the speaker's
/// ceiling lives here.
#[inline]
fn limit(x: f32) -> f32 {
    if !x.is_finite() {
        return 0.0;
    }

    let magnitude = math::abs(x);

    if magnitude <= LIMIT_THRESHOLD {
        return x;
    }

    let range = 1.0 - LIMIT_THRESHOLD;
    let sign = if x < 0.0 { -1.0 } else { 1.0 };
    sign * (LIMIT_THRESHOLD + range * math::tanh((magnitude - LIMIT_THRESHOLD) / range))
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;

    fn stage() -> AnalogAudio {
        AnalogAudio::new(SR)
    }

    /// Push a sine through and return the settled stereo.
    fn run(stage: &mut AnalogAudio, hz: f32, amplitude: f32, blocks: usize) -> (Vec<f32>, Vec<f32>) {
        let mut out_l = Vec::new();
        let mut out_r = Vec::new();
        let step = core::f32::consts::TAU * hz / SR;
        let mut phase = 0.0f32;

        for _ in 0..blocks {
            let mut l = [0.0f32; 128];
            let mut r = [0.0f32; 128];

            for i in 0..128 {
                let s = math::sin(phase) * amplitude;
                phase += step;
                l[i] = s;
                r[i] = s;
            }

            stage.process(&mut l, &mut r);
            out_l.extend_from_slice(&l);
            out_r.extend_from_slice(&r);
        }

        (out_l, out_r)
    }

    fn peak(samples: &[f32]) -> f32 {
        samples.iter().fold(0.0f32, |a, &b| a.max(math::abs(b)))
    }

    fn settled(samples: &[f32]) -> &[f32] {
        &samples[samples.len() / 2..]
    }

    #[test]
    fn a_signal_comes_out_quieter_and_finite() {
        let mut stage = stage();
        let (left, right) = run(&mut stage, 440.0, 0.5, 100);

        assert!(left.iter().all(|s| s.is_finite()));
        let out = peak(settled(&left));
        assert!(out > 0.001, "the stage swallowed the signal: {out}");
        assert!(out < 0.5, "the stage did not attenuate: {out}");
        assert!(
            (peak(settled(&left)) - peak(settled(&right))).abs() < 0.01,
            "the channels diverged"
        );
    }

    #[test]
    fn the_limiter_bounds_anything() {
        // The effects board can genuinely run away. Whatever it produces, the
        // speaker sees something under unity.
        let mut stage = stage();
        let (left, _) = run(&mut stage, 220.0, 40.0, 100);

        assert!(left.iter().all(|s| s.is_finite()));
        assert!(peak(&left) <= 1.0, "the limiter let {} through", peak(&left));
    }

    #[test]
    fn a_bypassed_stage_is_still_bounded() {
        let mut stage = stage();
        stage.set_bypass(true);
        let (left, _) = run(&mut stage, 220.0, 40.0, 20);

        assert!(peak(&left) <= 1.0, "bypass let {} through", peak(&left));
    }

    #[test]
    fn a_bypassed_stage_passes_a_quiet_signal_untouched() {
        let mut stage = stage();
        stage.set_bypass(true);
        let (left, _) = run(&mut stage, 440.0, 0.3, 20);

        assert!(
            (peak(settled(&left)) - 0.3).abs() < 0.01,
            "bypass altered the signal: {}",
            peak(settled(&left))
        );
    }

    #[test]
    fn the_rail_sags_under_load_and_recovers() {
        let mut stage = stage();
        run(&mut stage, 110.0, 0.9, 200);
        let under_load = stage.rail();

        assert!(under_load < 0.99, "the rail did not droop: {under_load}");

        run(&mut stage, 110.0, 0.0, 400);
        let recovered = stage.rail();

        assert!(
            recovered > under_load + 0.01,
            "the rail did not recover: {under_load} then {recovered}"
        );
    }

    #[test]
    fn the_converter_quantises() {
        // Low word length must produce visibly fewer distinct values than high.
        //
        // The rail has to be held still to see it: the converter quantises
        // BEFORE the sag gain and the master fader, so a drooping rail turns a
        // discrete held value back into a continuum of floats. That is the
        // correct signal order, not a bug — it just makes distinct-value
        // counting meaningless unless the rail is nailed down.
        let count_levels = |bits: f32| {
            let mut stage = stage();
            stage.set_params(AudioParams {
                crush_bits: bits,
                hiss: 0.0,
                sag: 0.0,
                ..Default::default()
            });
            let (left, _) = run(&mut stage, 300.0, 0.8, 60);
            let mut seen = Vec::new();

            for &s in settled(&left) {
                let key = (s * 1.0e6) as i64;

                if !seen.contains(&key) {
                    seen.push(key);
                }
            }

            seen.len()
        };

        let coarse = count_levels(3.0);
        let fine = count_levels(14.0);
        assert!(coarse * 3 < fine, "crush did nothing: {coarse} vs {fine} levels");
    }

    #[test]
    fn the_highpass_removes_what_the_cabinet_cannot_make() {
        let mut stage = stage();
        let (low, _) = run(&mut stage, 25.0, 0.5, 200);

        let mut stage = AnalogAudio::new(SR);
        let (mid, _) = run(&mut stage, 800.0, 0.5, 200);

        assert!(
            peak(settled(&mid)) > peak(settled(&low)) * 2.0,
            "no bass rolloff: {} at 25Hz vs {} at 800Hz",
            peak(settled(&low)),
            peak(settled(&mid))
        );
    }

    #[test]
    fn drive_creates_intermodulation_between_voices() {
        // The whole point of a SHARED nonlinearity. Two tones through one
        // amplifier must produce energy at frequencies neither one played.
        //
        // Which frequencies is not a free choice: the shaper is a tanh, which
        // is an ODD function, so it makes only odd-order products. 700 and 1100
        // give 2f1-f2 = 300 and 2f2-f1 = 1500. The simple difference at 400
        // would need EVEN-order distortion, which this stage deliberately does
        // not have — looking for it there finds nothing and proves nothing.
        let mut stage = stage();
        stage.set_params(AudioParams {
            drive: 1.0,
            crush_bits: 16.0,
            hiss: 0.0,
            sag: 0.0,
            ..Default::default()
        });

        let mut out = Vec::new();
        let mut a = 0.0f32;
        let mut b = 0.0f32;

        for _ in 0..400 {
            let mut l = [0.0f32; 128];
            let mut r = [0.0f32; 128];

            for i in 0..128 {
                let s = math::sin(a) * 0.45 + math::sin(b) * 0.45;
                a += core::f32::consts::TAU * 700.0 / SR;
                b += core::f32::consts::TAU * 1100.0 / SR;
                l[i] = s;
                r[i] = s;
            }

            stage.process(&mut l, &mut r);
            out.extend_from_slice(&l);
        }

        let tail = settled(&out);
        let energy_at = |hz: f32| {
            let mut re = 0.0f32;
            let mut im = 0.0f32;

            for (i, &s) in tail.iter().enumerate() {
                let w = core::f32::consts::TAU * hz * i as f32 / SR;
                re += s * math::cos(w);
                im += s * math::sin(w);
            }

            math::sqrt(re * re + im * im) / tail.len() as f32
        };

        let lower = energy_at(300.0);
        let upper = energy_at(1500.0);
        // Not a product of anything: no combination of 700 and 1100 lands here.
        let nowhere = energy_at(830.0);

        assert!(
            lower > nowhere * 3.0,
            "no 2f1-f2 product: {lower} at 300Hz vs {nowhere} at nothing"
        );
        assert!(
            upper > nowhere * 3.0,
            "no 2f2-f1 product: {upper} at 1500Hz vs {nowhere} at nothing"
        );
    }

    #[test]
    fn a_non_finite_input_does_not_poison_the_stage() {
        // THE fault the prototype could not recover from. Its filters belonged
        // to the browser, so one NaN silenced the console until reload.
        let mut stage = stage();
        let mut l = [f32::NAN; 128];
        let mut r = [f32::INFINITY; 128];
        stage.process(&mut l, &mut r);

        assert!(l.iter().all(|s| s.is_finite()), "the faulted block escaped");
        assert!(!stage.is_faulted(), "the stage stayed poisoned");

        let (left, _) = run(&mut stage, 440.0, 0.5, 60);
        assert!(left.iter().all(|s| s.is_finite()));
        assert!(peak(settled(&left)) > 0.001, "the stage never came back");
    }

    #[test]
    fn hiss_is_present_but_uncorrelated() {
        let mut stage = stage();
        let (left, right) = run(&mut stage, 0.0, 0.0, 200);

        let floor = peak(settled(&left));
        assert!(floor > 0.0, "no noise floor at all");
        assert!(floor < 0.05, "the noise floor is deafening: {floor}");

        let identical = settled(&left)
            .iter()
            .zip(settled(&right))
            .filter(|(a, b)| a == b)
            .count();
        assert!(
            identical < settled(&left).len() / 2,
            "the two channels got the same noise"
        );
    }

    #[test]
    fn an_empty_block_is_not_a_crash() {
        stage().process(&mut [], &mut []);
    }

    #[test]
    fn absurd_parameters_do_not_break_the_stage() {
        for params in [
            AudioParams { drive: 1.0, sag: 1.0, crush_bits: 2.0, crush_rate: 2000.0, slew_hz: 20.0, highpass_hz: 20_000.0, resonance_db: 40.0, ..Default::default() },
            AudioParams { drive: 0.0, sag: 0.0, crush_bits: 16.0, crush_rate: 192_000.0, slew_hz: 100_000.0, highpass_hz: 1.0, resonance_db: -40.0, ..Default::default() },
        ] {
            let mut stage = AnalogAudio::new(SR);
            stage.set_params(params);
            let (left, _) = run(&mut stage, 440.0, 0.8, 60);

            assert!(left.iter().all(|s| s.is_finite()), "{params:?} broke the stage");
            assert!(peak(&left) <= 1.0, "{params:?} reached {}", peak(&left));
        }
    }
}
