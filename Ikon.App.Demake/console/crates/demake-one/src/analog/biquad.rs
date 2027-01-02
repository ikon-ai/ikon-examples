//! Two-pole filters, in the shapes the output stage needs.
//!
//! The coefficient formulas are the Audio EQ Cookbook's, in the **Web Audio
//! spelling** — which for low-pass and high-pass reads `Q` in decibels
//! (`10^(Q/20)`) while peaking reads it linearly. That is a genuine quirk of
//! that spec rather than a mistake, and it matters here: the prototype's output
//! stage was voiced by ear against those exact curves, so spelling them the
//! textbook way would quietly re-tune every setting the console ships with.

use crate::math;

/// One filter: coefficients shared, state per channel.
#[derive(Clone, Copy, Debug)]
pub struct Biquad {
    b0: f32,
    b1: f32,
    b2: f32,
    a1: f32,
    a2: f32,
    /// Direct form I history, `[x1, x2, y1, y2]` per channel.
    state: [[f32; 4]; 2],
}

impl Biquad {
    /// A filter passing everything, untouched.
    pub fn new() -> Self {
        Self {
            b0: 1.0,
            b1: 0.0,
            b2: 0.0,
            a1: 0.0,
            a2: 0.0,
            state: [[0.0; 4]; 2],
        }
    }

    /// Low pass. `q` is in decibels, as Web Audio reads it.
    pub fn low_pass(&mut self, hz: f32, q_db: f32, sample_rate: f32) {
        let (w0, cos_w0, alpha) = Self::corner(hz, sample_rate, db_alpha_divisor(q_db));
        let _ = w0;
        let b1 = 1.0 - cos_w0;
        self.normalise(b1 * 0.5, b1, b1 * 0.5, 1.0 + alpha, -2.0 * cos_w0, 1.0 - alpha);
    }

    /// High pass. `q` is in decibels, as Web Audio reads it.
    pub fn high_pass(&mut self, hz: f32, q_db: f32, sample_rate: f32) {
        let (w0, cos_w0, alpha) = Self::corner(hz, sample_rate, db_alpha_divisor(q_db));
        let _ = w0;
        let b1 = -(1.0 + cos_w0);
        self.normalise(
            (1.0 + cos_w0) * 0.5,
            b1,
            (1.0 + cos_w0) * 0.5,
            1.0 + alpha,
            -2.0 * cos_w0,
            1.0 - alpha,
        );
    }

    /// Band pass with unity gain at the centre. `q` is linear.
    ///
    /// The speech chip's formant resonators are these.
    pub fn band_pass(&mut self, hz: f32, q: f32, sample_rate: f32) {
        let (_, cos_w0, alpha) = Self::corner(hz, sample_rate, 2.0 * q.max(0.0001));
        self.normalise(alpha, 0.0, -alpha, 1.0 + alpha, -2.0 * cos_w0, 1.0 - alpha);
    }

    /// Peaking bell. `q` is linear here and `gain_db` is the lift at the centre.
    pub fn peaking(&mut self, hz: f32, q: f32, gain_db: f32, sample_rate: f32) {
        let (w0, cos_w0, alpha) = Self::corner(hz, sample_rate, 2.0 * q.max(0.0001));
        let _ = w0;
        let a = math::powf(10.0, gain_db / 40.0);
        self.normalise(
            1.0 + alpha * a,
            -2.0 * cos_w0,
            1.0 - alpha * a,
            1.0 + alpha / a,
            -2.0 * cos_w0,
            1.0 - alpha / a,
        );
    }

    /// `w0`, `cos(w0)` and `alpha` for a corner frequency.
    fn corner(hz: f32, sample_rate: f32, alpha_divisor: f32) -> (f32, f32, f32) {
        // Below Nyquist by a margin: a corner at or past it makes the
        // coefficients meaningless and the filter unstable rather than open.
        let f = hz.clamp(10.0, sample_rate * 0.45);
        let w0 = core::f32::consts::TAU * f / sample_rate;
        (w0, math::cos(w0), math::sin(w0) / alpha_divisor)
    }

    fn normalise(&mut self, b0: f32, b1: f32, b2: f32, a0: f32, a1: f32, a2: f32) {
        // A zero here would be a division by zero straight into every sample.
        let a0 = if a0.abs() < 1.0e-12 { 1.0e-12 } else { a0 };
        self.b0 = b0 / a0;
        self.b1 = b1 / a0;
        self.b2 = b2 / a0;
        self.a1 = a1 / a0;
        self.a2 = a2 / a0;
    }

    /// Filter one sample on one channel.
    #[inline]
    pub fn process(&mut self, channel: usize, x: f32) -> f32 {
        let s = &mut self.state[channel & 1];
        let y = self.b0 * x + self.b1 * s[0] + self.b2 * s[1] - self.a1 * s[2] - self.a2 * s[3];
        s[1] = s[0];
        s[0] = x;
        s[3] = s[2];
        s[2] = y;
        y
    }

    /// Zero the history.
    ///
    /// The prototype had no way to do this: its filters were Web Audio nodes,
    /// so a non-finite sample that reached them stayed in their state for the
    /// lifetime of the page and the console never made a sound again. Owning
    /// the state is the whole fix.
    pub fn reset(&mut self) {
        self.state = [[0.0; 4]; 2];
    }

    /// Whether the history has gone non-finite.
    pub fn is_faulted(&self) -> bool {
        self.state
            .iter()
            .flatten()
            .any(|v| !v.is_finite())
    }
}

impl Default for Biquad {
    fn default() -> Self {
        Self::new()
    }
}

/// Web Audio reads low-pass and high-pass `Q` in decibels.
fn db_alpha_divisor(q_db: f32) -> f32 {
    2.0 * math::powf(10.0, q_db / 20.0)
}

#[cfg(test)]
mod tests {
    use super::*;

    const SR: f32 = 48_000.0;

    /// Settled peak of a sine at `hz` through the filter.
    fn response(filter: &mut Biquad, hz: f32) -> f32 {
        let step = core::f32::consts::TAU * hz / SR;
        let mut phase = 0.0f32;
        let mut peak = 0.0f32;

        for pass in 0..2 {
            for _ in 0..4800 {
                let out = filter.process(0, math::sin(phase) * 0.5);
                phase += step;

                if pass == 1 {
                    peak = peak.max(math::abs(out));
                }
            }
        }

        peak
    }

    #[test]
    fn low_pass_passes_below_and_stops_above() {
        let mut filter = Biquad::new();
        filter.low_pass(1000.0, 1.0, SR);
        let pass = response(&mut filter, 100.0);

        let mut filter = Biquad::new();
        filter.low_pass(1000.0, 1.0, SR);
        let stop = response(&mut filter, 10_000.0);

        assert!(pass > stop * 10.0, "{pass} passband vs {stop} stopband");
        assert!((pass - 0.5).abs() < 0.05, "passband was not unity: {pass}");
    }

    #[test]
    fn high_pass_is_the_mirror() {
        let mut filter = Biquad::new();
        filter.high_pass(1000.0, 1.0, SR);
        let stop = response(&mut filter, 60.0);

        let mut filter = Biquad::new();
        filter.high_pass(1000.0, 1.0, SR);
        let pass = response(&mut filter, 10_000.0);

        assert!(pass > stop * 10.0, "{pass} passband vs {stop} stopband");
    }

    #[test]
    fn peaking_lifts_its_centre_and_leaves_the_rest() {
        let mut filter = Biquad::new();
        filter.peaking(1000.0, 1.1, 6.0, SR);
        let centre = response(&mut filter, 1000.0);

        let mut filter = Biquad::new();
        filter.peaking(1000.0, 1.1, 6.0, SR);
        let far = response(&mut filter, 60.0);

        // +6 dB is a factor of two.
        assert!((centre / 0.5 - 2.0).abs() < 0.2, "centre lift was {}", centre / 0.5);
        assert!((far - 0.5).abs() < 0.05, "the shelf moved too: {far}");
    }

    #[test]
    fn band_pass_keeps_its_centre_and_rejects_the_rest() {
        let mut filter = Biquad::new();
        filter.band_pass(1000.0, 6.0, SR);
        let centre = response(&mut filter, 1000.0);

        let mut filter = Biquad::new();
        filter.band_pass(1000.0, 6.0, SR);
        let low = response(&mut filter, 100.0);

        let mut filter = Biquad::new();
        filter.band_pass(1000.0, 6.0, SR);
        let high = response(&mut filter, 8000.0);

        assert!((centre - 0.5).abs() < 0.05, "centre was not unity: {centre}");
        assert!(centre > low * 5.0 && centre > high * 5.0, "{low} / {centre} / {high}");
    }

    #[test]
    fn the_channels_are_independent() {
        // Shared state would mean the left channel filtering the right one.
        let mut filter = Biquad::new();
        filter.low_pass(500.0, 1.0, SR);

        for _ in 0..1000 {
            filter.process(0, 1.0);
        }

        let right = filter.process(1, 0.0);
        assert!(math::abs(right) < 1.0e-6, "channel 1 saw channel 0's signal: {right}");
    }

    #[test]
    fn a_corner_past_nyquist_is_clamped_not_unstable() {
        let mut filter = Biquad::new();
        filter.low_pass(200_000.0, 1.0, SR);

        let mut peak = 0.0f32;

        for i in 0..4800 {
            peak = peak.max(math::abs(filter.process(0, math::sin(i as f32 * 0.3) * 0.5)));
        }

        assert!(peak.is_finite() && peak < 4.0, "unstable past Nyquist: {peak}");
    }

    #[test]
    fn a_reset_clears_a_poisoned_filter() {
        let mut filter = Biquad::new();
        filter.low_pass(1000.0, 1.0, SR);
        filter.process(0, f32::NAN);

        assert!(filter.is_faulted(), "a NaN did not register as a fault");

        filter.reset();
        assert!(!filter.is_faulted());
        assert!(filter.process(0, 0.5).is_finite(), "the filter stayed poisoned");
    }
}
