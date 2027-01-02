//! The analog stage — everything after the chips.
//!
//! The chips are exact: registers in, samples and pixels out. Everything that
//! makes the console sound and look like an object rather than a simulation
//! happens here, past the point a cart can reach.

pub mod audio;
pub mod biquad;

pub use audio::{AnalogAudio, AudioParams};
pub use biquad::Biquad;
