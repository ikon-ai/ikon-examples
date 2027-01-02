//! Q16.16 fixed point — the only arithmetic a surface program evaluates in.
//!
//! Every other chip on this console is allowed floating point because [`math`]
//! routes it through libm and libm is reproducible. A surface program is not allowed even
//! that, because it is destined for a fragment shader as well, and GPU floating
//! point is not bit-exact across vendors. Integer arithmetic is exact
//! everywhere, so a material weaves the same bytes in this crate, in the C#
//! reference, in the JS witness, and eventually on a GPU.
//!
//! It is also what a 1985 texture ALU would have been built from.
//!
//! [`math`]: crate::math

/// 1.0.
pub const ONE: i32 = 1 << 16;

/// 0.5.
pub const HALF: i32 = ONE / 2;

/// A Q16.16 product. The intermediate is 64-bit because two Q16.16 values
/// multiply to Q32.32, and the shift is arithmetic so negatives floor the same
/// way every target floors them.
#[inline]
pub const fn mul(a: i32, b: i32) -> i32 {
    (((a as i64) * (b as i64)) >> 16) as i32
}

/// Hold a value inside 0..1.
#[inline]
pub const fn clamp01(a: i32) -> i32 {
    if a < 0 {
        0
    } else if a > ONE {
        ONE
    } else {
        a
    }
}

/// Integer part, rounding toward negative infinity — a lattice index.
#[inline]
pub const fn floor(a: i32) -> i32 {
    a >> 16
}

/// Fractional part, always positive, which is what a lattice offset needs.
#[inline]
pub const fn frac(a: i32) -> i32 {
    a & 0xFFFF
}

/// Linear interpolation, `t` in 0..1.
#[inline]
pub const fn lerp(a: i32, b: i32, t: i32) -> i32 {
    a + mul(b - a, t)
}

/// The 6t⁵-15t⁴+10t³ ease every lattice noise interpolates with.
#[inline]
pub const fn smooth(t: i32) -> i32 {
    let t2 = mul(t, t);
    let t3 = mul(t2, t);
    mul(t3, ONE * 10 - mul(t, ONE * 15 - mul(t, ONE * 6)))
}

/// A parameter byte as a fraction of one.
///
/// Written as integer arithmetic rather than `b as f32 / 255.0` deliberately:
/// the scaling is part of the ABI, and a rounding mode is exactly the kind of
/// thing two implementations disagree about silently.
#[inline]
pub const fn unit(b: u8) -> i32 {
    ((b as i32) * ONE + 127) / 255
}

/// A signed parameter byte over -1 to 1 — offsets and light directions.
#[inline]
pub const fn signed(b: u8) -> i32 {
    let v = b as i8 as i32;
    if v < 0 {
        -((-v * ONE + 63) / 127)
    } else {
        (v * ONE + 63) / 127
    }
}

/// Sine of a phase in TURNS rather than radians, so no caller needs pi.
///
/// A parabola refined once: about two parts in a thousand, far finer than a
/// fifteen-colour ramp can show, and no table to keep in step across four
/// implementations.
#[inline]
pub const fn sin_turns(turns: i32) -> i32 {
    let mut t = frac(turns);

    if t >= HALF {
        t -= ONE;
    }

    let abs = if t < 0 { -t } else { t };
    let q = mul(t * 8, ONE - abs * 2);
    let q_abs = if q < 0 { -q } else { q };

    // 0.775q + 0.225q|q| — the correction that takes the parabola from six
    // percent error to a fifth of one.
    mul(q, 50790) + mul(mul(q, q_abs), 14746)
}

/// Square root of a Q16.16 value, bit by bit so every target agrees.
pub const fn sqrt(value: i32) -> i32 {
    if value <= 0 {
        return 0;
    }

    let mut n = (value as u64) << 16;
    let mut root: u64 = 0;
    let mut bit: u64 = 1 << 62;

    while bit > n {
        bit >>= 2;
    }

    while bit != 0 {
        if n >= root + bit {
            n -= root + bit;
            root = (root >> 1) + bit;
        } else {
            root >>= 1;
        }

        bit >>= 2;
    }

    root as i32
}
