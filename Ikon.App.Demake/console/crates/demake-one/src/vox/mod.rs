//! VOX2: the sound chip.
//!
//! Five free-waveform voices with hardware envelopes, continuous pulse width,
//! hard sync and ring modulation on the neighbour chain, a 23-bit LFSR noise
//! source, and a resonant multimode filter **per voice**. The register file
//! arrives once per displayed frame and is applied on the audio clock, not on
//! arrival — see [`clock`], which is where the difference between steady and
//! unsteady playing lives.
//!
//! The chip is stereo from the voice up: every voice carries a pan register and
//! is filtered before it is panned, so a centred voice sums to exactly the level
//! a mono chip produced and the analog stage past it stays tuned.

pub mod chip;
pub mod clock;
pub mod efx;
pub mod env;
pub mod filter;
pub mod osc;
pub mod regs;
pub mod speech;
pub mod voice;
pub mod wire;

pub use chip::VoxChip;
pub use efx::EfxBoard;
pub use speech::{SpeechChip, SpeechVoice};
pub use clock::{ClockStats, FrameClock};
pub use regs::{filter_mode, flag, wave, FilterRegs, Frame, SpeechRegs, VoiceRegs, PAN_CENTRE};
pub use wire::REGISTER_PAGE_BYTES;
