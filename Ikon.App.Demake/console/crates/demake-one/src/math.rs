//! Every transcendental the console uses, in one place.
//!
//! `f32::sin` and friends do not exist in `no_std`, which is reason enough for
//! this module to exist — but it would exist anyway. The host's libm is allowed
//! to differ in the last bit between platforms, and a chip whose filter
//! coefficients differ between platforms is not one chip. Routing every call
//! through `libm` makes a rendered frame reproducible everywhere, which is what
//! lets a test assert a sample value rather than a tolerance band.

/// Sine.
#[inline]
pub fn sin(x: f32) -> f32 {
    libm::sinf(x)
}

/// Cosine.
#[inline]
pub fn cos(x: f32) -> f32 {
    libm::cosf(x)
}

/// e raised to `x`.
#[inline]
pub fn exp(x: f32) -> f32 {
    libm::expf(x)
}

/// Square root.
#[inline]
pub fn sqrt(x: f32) -> f32 {
    libm::sqrtf(x)
}

/// `base` raised to `exp`.
#[inline]
pub fn powf(base: f32, exp: f32) -> f32 {
    libm::powf(base, exp)
}

/// Round up. Not in `core` — `f32::ceil` is a std method, which is exactly the
/// kind of thing that only shows up when the crate is built for a real target.
#[inline]
pub fn ceil(x: f32) -> f32 {
    libm::ceilf(x)
}

/// Length of the hypotenuse. `f32::hypot` is std, and it is the vector
/// generator's inner loop.
#[inline]
pub fn hypot(x: f32, y: f32) -> f32 {
    libm::hypotf(x, y)
}

/// Absolute value.
#[inline]
pub fn abs(x: f32) -> f32 {
    libm::fabsf(x)
}

/// Hyperbolic tangent — the saturating curve in the voice filter's integrators.
#[inline]
pub fn tanh(x: f32) -> f32 {
    libm::tanhf(x)
}

/// A cheap saturator: monotonic, smooth, bounded to ±1, and about thirty times
/// the speed of [`tanh`]. Used inside feedback loops, which need a limit far
/// more than they need a particular curve.
#[inline]
pub fn saturate(x: f32) -> f32 {
    x / (1.0 + abs(x))
}

/// Clamp into an inclusive range. `f32::clamp` is core, but spelling it here
/// keeps the call sites reading the same as the rest of the maths.
#[inline]
pub fn clamp(x: f32, lo: f32, hi: f32) -> f32 {
    if x < lo {
        lo
    } else if x > hi {
        hi
    } else {
        x
    }
}

/// The one-pole coefficient that decays to 1/e of a step in `seconds`.
///
/// Every smoothed register on the chip uses this: a register that steps
/// zippers, a register that slews sweeps.
#[inline]
pub fn smoothing_k(seconds: f32, sample_rate: f32) -> f32 {
    1.0 - exp(-1.0 / (seconds * sample_rate))
}

/// The one-pole coefficient for an envelope segment that should reach -60 dB
/// after `ms` — the convention the SID rate tables are written in.
#[inline]
pub fn envelope_k(ms: f32, sample_rate: f32) -> f32 {
    1.0 - exp(-6.9 / ((ms / 1000.0) * sample_rate))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn saturate_is_bounded_and_odd() {
        // Bounded, not strictly under: past about 2^24 the denominator rounds to
        // the numerator in f32 and the result is exactly 1. That is still a
        // bound, which is all a feedback loop needs.
        for x in [1.0e3, 1.0e10, 1.0e30, f32::MAX] {
            assert!(
                saturate(x) <= 1.0 && saturate(x).is_finite(),
                "saturate({x})"
            );
            assert!(
                saturate(-x) >= -1.0 && saturate(-x).is_finite(),
                "saturate(-{x})"
            );
        }

        assert!(
            saturate(4.0) < 1.0,
            "a merely loud signal must stay under the bound"
        );
        assert!((saturate(0.5) + saturate(-0.5)).abs() < 1.0e-7);
        assert!(saturate(0.0).abs() < 1.0e-9);
    }

    #[test]
    fn saturate_is_near_identity_when_quiet() {
        // Small signals must pass essentially untouched or every voice would be
        // audibly compressed at rest.
        assert!((saturate(0.001) - 0.001).abs() < 1.0e-5);
    }

    #[test]
    fn envelope_k_hits_minus_60db_on_schedule() {
        let sample_rate = 48_000.0;
        let k = envelope_k(100.0, sample_rate);
        let mut level = 1.0f32;

        for _ in 0..4800 {
            level += (0.0 - level) * k;
        }

        // -60 dB is 0.001; allow the discrete-time approximation its error.
        assert!(
            (level - 0.001).abs() < 1.0e-4,
            "level after 100ms was {level}"
        );
    }

    #[test]
    fn smoothing_k_is_in_range() {
        let k = smoothing_k(0.012, 48_000.0);
        assert!(k > 0.0 && k < 1.0);
    }
}
