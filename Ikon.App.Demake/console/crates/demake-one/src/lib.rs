//! # DEMAKE ONE
//!
//! The silicon of the DEMAKE ONE console, as a portable library. The Demake 64
//! was the breadboard — its chips were written twice, once in C# for the server
//! and once in TypeScript for the browser, and the two drifted. This crate is
//! the single implementation both sides call, and the one that phones and
//! native shells will call too.
//!
//! Three properties are load bearing, and every design choice below serves one
//! of them:
//!
//! - **Deterministic.** Given the same register stream a frame renders to the
//!   same bytes and the same samples on every platform. Transcendentals go
//!   through [`math`] (libm), never the host's, because a host libm is free to
//!   differ in the last bit and a console that sounds different on Android is
//!   not one machine.
//! - **Portable.** `no_std` with no allocator in the hot path: the chip owns
//!   fixed buffers sized at construction. It runs in an AudioWorklet through
//!   wasm, in a native shell, and on hardware small enough to have neither.
//! - **Testable.** The chips are plain state machines over plain registers with
//!   no I/O anywhere, so the whole console is exercised from `cargo test`. The
//!   prototype's audio path had no automated coverage at all; every probe that
//!   was written by hand against the browser lives here as a test instead.

#![cfg_attr(not(test), no_std)]
#![forbid(unsafe_code)]

// The delay lines are the only heap on the console. They are sized by the
// sample rate, which is not known until power-on, and they are allocated once
// there and never resized — so a host without an allocator can still run
// everything except the effects board.
extern crate alloc;

pub mod analog;
pub mod iris;
pub mod math;
pub mod vox;

/// Display geometry, timing and the master palette — the numbers that make a
/// DEMAKE ONE that machine and not another. Carts read them; nothing writes them.
pub mod spec {
    /// Visible raster width in pixels.
    pub const WIDTH: usize = 384;

    /// Visible raster height in pixels.
    pub const HEIGHT: usize = 216;

    /// Displayed frames per second. The register stream is one frame per tick.
    pub const TICKS_PER_SECOND: u32 = 60;

    /// Sound voices on the VOX2 chip.
    pub const VOICES: usize = 5;

    /// The largest render quantum any chip will size a buffer for. WebAudio
    /// promises 128; nothing else does, and a host asking for more is clamped
    /// rather than triggering a reallocation it has no way to find out about.
    pub const MAX_BLOCK: usize = 2048;

    /// Square tile edge in pixels.
    pub const TILE_SIZE: usize = 16;

    /// Save memory per player per cart, in bytes — the SRAM rule.
    pub const SAVE_BYTES: usize = 256;

    /// Palette index meaning "no pixel" in sprite sheets.
    pub const TRANSPARENT: u8 = 0xFF;

    /// Tile id meaning "empty cell" in map layers.
    pub const EMPTY_TILE: u16 = 0xFFFF;
}
