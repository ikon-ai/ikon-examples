//! A state-variable filter, one per voice.
//!
//! The SID had one filter for three voices, so a loud bass drove the lead's
//! integrators through a filter the lead never asked for. That was a pin count
//! limitation, not a feature, and DEMAKE ONE does not share it: a linear filter
//! over a sum equals the sum of the filtered voices, so giving every voice its
//! own changes nothing about the tone and everything about the *saturation*.
//!
//! The saturation is the part worth keeping. At low levels the curve is
//! identity; as resonance and signal rise the band integrator compresses and
//! grows harmonics, so a pushed resonance growls instead of ringing clean —
//! the 6581 misbehaving hardest exactly where players loved it.

use crate::math;

/// The highest cutoff the topology stays stable at, as a fraction of the sample
/// rate. Past roughly a quarter the one-sample delay in the loop stops being
/// small and the filter blows up rather than opening.
const MAX_CUTOFF_RATIO: f32 = 0.22;

/// One voice's filter.
#[derive(Clone, Copy, Debug)]
pub struct Filter {
    low: f32,
    band: f32,
    cutoff: f32,
    f: f32,
    damp: f32,
    drive: f32,
    mode: u8,
}

impl Filter {
    /// A filter at rest, bypassed, parked at a mid cutoff so the first sweep
    /// does not start from a corner.
    pub fn new() -> Self {
        Self {
            low: 0.0,
            band: 0.0,
            cutoff: 1000.0,
            f: 0.0,
            damp: 1.5,
            drive: 0.6,
            mode: 0,
        }
    }

    /// Slew the cutoff towards `target_hz` and solve the coefficients.
    ///
    /// Called once per block rather than per sample: an 8 ms time constant
    /// sampled every 2.7 ms is still smooth, and it retires forty-eight thousand
    /// sine calls a second.
    pub fn set_target(
        &mut self,
        target_hz: f32,
        resonance: f32,
        mode: u8,
        block_k: f32,
        sample_rate: f32,
    ) {
        self.cutoff += (target_hz - self.cutoff) * block_k;
        let corner = self.cutoff.min(MAX_CUTOFF_RATIO * sample_rate);
        self.f = 2.0 * math::sin(core::f32::consts::PI * corner / sample_rate);
        self.damp = 1.5 - resonance * 1.45;
        self.drive = 0.6 + resonance * 1.3;
        self.mode = mode;
    }

    /// The response bits currently loaded.
    #[inline]
    pub fn mode(&self) -> u8 {
        self.mode
    }

    /// Whether the filter is doing anything. A bypassed filter costs nothing.
    #[inline]
    pub fn is_active(&self) -> bool {
        self.mode != 0
    }

    /// Zero the integrators. Used when a voice goes idle so a note does not
    /// inherit the ring of the note before it.
    pub fn reset(&mut self) {
        self.low = 0.0;
        self.band = 0.0;
    }

    /// Whether the integrators have gone non-finite. One NaN in a filter would
    /// otherwise propagate through every send and delay line on the board and
    /// silence the console for good.
    #[inline]
    pub fn is_faulted(&self) -> bool {
        !self.low.is_finite() || !self.band.is_finite()
    }

    /// Filter one sample and return the selected response.
    #[inline]
    pub fn process(&mut self, input: f32) -> f32 {
        self.low += self.f * self.band;
        let high = input - self.low - self.damp * self.band;
        self.band += self.f * high;

        self.band = math::tanh(self.band * self.drive) / self.drive;
        self.low = math::tanh(self.low * 0.8) / 0.8;

        let mut picked = 0.0;

        if self.mode & 1 != 0 {
            picked += self.low;
        }

        if self.mode & 2 != 0 {
            picked += self.band;
        }

        if self.mode & 4 != 0 {
            picked += high;
        }

        picked
    }
}

impl Default for Filter {
    fn default() -> Self {
        Self::new()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::vox::regs::filter_mode;

    const SR: f32 = 48_000.0;

    /// Drive a sine at `hz` through the filter and return the settled peak.
    fn response(filter: &mut Filter, hz: f32) -> f32 {
        let step = core::f32::consts::TAU * hz / SR;
        let mut phase = 0.0f32;
        let mut peak = 0.0f32;

        // Two passes: the first settles the integrators, the second measures.
        for pass in 0..2 {
            for _ in 0..(SR as usize / 10) {
                let out = filter.process(math::sin(phase) * 0.1);
                phase += step;

                if pass == 1 {
                    peak = peak.max(math::abs(out));
                }
            }
        }

        peak
    }

    fn low_pass_at(cutoff: f32) -> Filter {
        let mut filter = Filter::new();

        // Slew all the way to the target before measuring.
        for _ in 0..200 {
            filter.set_target(cutoff, 0.0, filter_mode::LOW, 1.0, SR);
        }

        filter
    }

    #[test]
    fn low_pass_passes_below_and_stops_above() {
        let mut filter = low_pass_at(1000.0);
        let passband = response(&mut filter, 200.0);

        let mut filter = low_pass_at(1000.0);
        let stopband = response(&mut filter, 8000.0);

        assert!(
            passband > stopband * 4.0,
            "low pass barely filtered: {passband} passband vs {stopband} stopband"
        );
    }

    #[test]
    fn high_pass_is_the_mirror() {
        let mut filter = Filter::new();

        for _ in 0..200 {
            filter.set_target(4000.0, 0.0, filter_mode::HIGH, 1.0, SR);
        }

        let stopband = response(&mut filter, 200.0);

        let mut filter = Filter::new();

        for _ in 0..200 {
            filter.set_target(4000.0, 0.0, filter_mode::HIGH, 1.0, SR);
        }

        let passband = response(&mut filter, 12000.0);

        assert!(
            passband > stopband * 4.0,
            "high pass barely filtered: {passband} passband vs {stopband} stopband"
        );
    }

    #[test]
    fn resonance_lifts_the_corner() {
        let mut dry = Filter::new();
        let mut wet = Filter::new();

        for _ in 0..200 {
            dry.set_target(2000.0, 0.0, filter_mode::LOW, 1.0, SR);
            wet.set_target(2000.0, 0.9, filter_mode::LOW, 1.0, SR);
        }

        let flat = response(&mut dry, 2000.0);
        let peaked = response(&mut wet, 2000.0);

        assert!(
            peaked > flat * 1.5,
            "resonance did nothing: {flat} -> {peaked}"
        );
    }

    #[test]
    fn a_screaming_input_stays_bounded() {
        // The saturator is the whole reason this filter can be driven. Full
        // resonance and a signal far past full scale must not diverge.
        let mut filter = Filter::new();

        for _ in 0..200 {
            filter.set_target(3000.0, 1.0, filter_mode::BAND, 1.0, SR);
        }

        let mut peak = 0.0f32;

        for i in 0..(SR as usize) {
            let out = filter.process(if i % 2 == 0 { 40.0 } else { -40.0 });
            peak = peak.max(math::abs(out));
        }

        assert!(peak.is_finite(), "filter went non-finite");
        assert!(peak < 10.0, "filter did not saturate, peaked at {peak}");
        assert!(!filter.is_faulted());
    }

    #[test]
    fn cutoff_is_clamped_below_nyquist() {
        // Asking for 40kHz at a 48kHz rate must open the filter, not detonate it.
        let mut filter = Filter::new();

        for _ in 0..200 {
            filter.set_target(40_000.0, 0.9, filter_mode::LOW, 1.0, SR);
        }

        let mut peak = 0.0f32;

        for i in 0..1000 {
            let out = filter.process(math::sin(i as f32 * 0.1) * 0.5);
            peak = peak.max(math::abs(out));
        }

        assert!(
            peak.is_finite() && peak < 10.0,
            "unstable at an absurd cutoff: {peak}"
        );
    }

    #[test]
    fn notch_is_low_plus_high() {
        assert_eq!(filter_mode::NOTCH, filter_mode::LOW | filter_mode::HIGH);
    }
}
