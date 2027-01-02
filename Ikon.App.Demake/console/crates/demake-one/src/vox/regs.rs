//! The VOX2 register file.
//!
//! The prototype shipped a voice as a bare array of seventeen numbers, and its
//! own comment called widening that array a trap: a row written by older code
//! is short, `row[n]` past the end is `undefined`, and one `undefined` reaching
//! a delay line turns the chip silent until reload with nothing in the console.
//! Named fields with a [`Default`] make that class of bug unrepresentable — a
//! register added tomorrow gets its documented power-on value everywhere,
//! including in every frame ever encoded before it existed.

/// Waveform select bits. Any voice can select any wave, and the first bit set
/// wins in the order pulse, triangle, saw, noise.
pub mod wave {
    /// Pulse, width from the shape register.
    pub const PULSE: u8 = 1;
    /// Triangle, the ring modulator's carrier.
    pub const TRI: u8 = 2;
    /// Sawtooth.
    pub const SAW: u8 = 4;
    /// The 23-bit LFSR, clocked from the frequency register.
    pub const NOISE: u8 = 8;
}

/// Per-voice behaviour bits.
pub mod flag {
    /// Restart the envelope even though the voice was already gated.
    pub const RETRIG: u8 = 1;
    /// Reset this voice's phase whenever the previous voice wraps — hard sync.
    pub const SYNC: u8 = 2;
    /// Multiply a triangle by the sign of the previous voice's phase.
    pub const RING: u8 = 4;
}

/// Filter response bits. Low and high asserted together sum to a notch, exactly
/// as they did on the SID.
pub mod filter_mode {
    /// Filter bypassed.
    pub const OFF: u8 = 0;
    /// Low pass.
    pub const LOW: u8 = 1;
    /// Band pass.
    pub const BAND: u8 = 2;
    /// High pass.
    pub const HIGH: u8 = 4;
    /// Low and high summed.
    pub const NOTCH: u8 = 5;
}

/// Pan register value for dead centre. The equal-power law returns unity gain
/// in both channels here, so a centred voice sums to exactly the level a mono
/// chip produced and the analog stage past it stays tuned.
pub const PAN_CENTRE: u8 = 128;

/// One voice's registers for one frame.
///
/// Every field is immediate mode: what a frame does not say, it un-says. The
/// one exception is documented on [`Frame::efx`].
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct VoiceRegs {
    /// Whether the voice is asserted this frame. Dropping the gate starts the
    /// release; it does not cut the voice off.
    pub gate: bool,
    /// Voice volume, full scale at 255.
    pub vol: u8,
    /// Pitch in quarter-hertz, so 440 Hz is 1760.
    pub freq_q: u16,
    /// Waveform select bits, from [`wave`].
    pub wave: u8,
    /// Pulse width, 128 being square. Read only when the pulse wave is selected.
    pub shape: u8,
    /// Behaviour bits, from [`flag`].
    pub flags: u8,
    /// Attack in the high nibble, decay in the low — the SID's own packing.
    pub ad: u8,
    /// Sustain in the high nibble, release in the low.
    pub sr: u8,
    /// Stereo position, [`PAN_CENTRE`] being centre.
    pub pan: u8,
    /// How much of this voice the console-wide filter is allowed to have.
    pub filter_send: u8,
    /// Reverb send, multiplied against the board's global reverb wet.
    pub reverb_send: u8,
    /// Chorus send, multiplied against the board's global chorus wet.
    pub chorus_send: u8,
    /// The channel fader, after the filter and before the pan.
    pub level: u8,
    /// Detune in cents around 128, so 138 is ten cents. Zero switches the
    /// second oscillator off, which is what a voice that never mentions it wants.
    pub detune: u8,
    /// This voice's own filter cutoff in quarter-hertz. Zero means the voice has
    /// no opinion and reads the console-wide filter instead.
    pub own_cutoff_q: u16,
    /// Resonance for this voice's own filter.
    pub own_resonance: u8,
    /// Response bits for this voice's own filter, from [`filter_mode`].
    pub own_mode: u8,
}

impl Default for VoiceRegs {
    /// Power-on state: silent, centred, everything downstream wide open. A
    /// voice nobody mentions still runs correctly through whatever the
    /// processors are doing.
    fn default() -> Self {
        Self {
            gate: false,
            vol: 0,
            freq_q: 0,
            wave: 0,
            shape: 0,
            flags: 0,
            ad: 0,
            sr: 0,
            pan: PAN_CENTRE,
            filter_send: 255,
            reverb_send: 255,
            chorus_send: 255,
            level: 255,
            detune: 0,
            own_cutoff_q: 0,
            own_resonance: 0,
            own_mode: 0,
        }
    }
}

impl VoiceRegs {
    /// Attack nibble, 0-15.
    #[inline]
    pub fn attack(&self) -> usize {
        (self.ad >> 4) as usize
    }

    /// Decay nibble, 0-15.
    #[inline]
    pub fn decay(&self) -> usize {
        (self.ad & 15) as usize
    }

    /// Sustain nibble, 0-15.
    #[inline]
    pub fn sustain(&self) -> usize {
        (self.sr >> 4) as usize
    }

    /// Release nibble, 0-15.
    #[inline]
    pub fn release(&self) -> usize {
        (self.sr & 15) as usize
    }
}

/// The console-wide filter, which voices read when they have no filter setting
/// of their own.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct FilterRegs {
    /// Cutoff in hertz, clamped to 30..12000 by the chip.
    pub cutoff_hz: u16,
    /// Resonance, full at 255.
    pub resonance: u8,
    /// Response bits, from [`filter_mode`].
    pub mode: u8,
    /// How much of the filtered signal reaches the output.
    pub wet: u8,
}

/// The speech channel's place on the send matrix. Its dry path never enters the
/// sound chip, so it has no oscillator here — only a channel strip.
///
/// The wire calls this voice 5, and it takes the same channel-strip registers
/// every other voice does. What it does not have is an oscillator, an envelope
/// or a routing bit, which is why it is a type of its own rather than a sixth
/// entry in `voices` carrying three registers it must never read.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct SpeechRegs {
    /// Reverb send, multiplied against the board's global reverb wet.
    pub reverb_send: u8,
    /// Chorus send, multiplied against the board's global chorus wet.
    pub chorus_send: u8,
    /// Stereo position, [`PAN_CENTRE`] being centre.
    pub pan: u8,
    /// The narrator's fader.
    pub level: u8,
}

impl Default for SpeechRegs {
    /// Centred and wide open, exactly like a voice nobody has written to. What
    /// gates the effects is the board's own wet, not the channel's send.
    fn default() -> Self {
        Self { reverb_send: 255, chorus_send: 255, pan: PAN_CENTRE, level: 255 }
    }
}

/// The effects board's registers for one frame.
///
/// This is the console's one documented exception to immediate mode. The
/// program blocks HOLD: `None` means "this frame did not mention the board",
/// which closes its gate and lets the tail ring out — it does not re-tune the
/// tank. The register stream rides an unreliable channel, and re-tuning 28
/// coefficients because one datagram went missing would warble the tail on
/// every packet loss. A real effects board's coefficient RAM holds too; only
/// its sends are gated.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct EfxRegs {
    /// The 28-byte reverb program, or `None` to leave the tank as it is.
    pub reverb: Option<[u8; crate::vox::efx::REVERB_BYTES]>,
    /// The reverb return level.
    pub reverb_wet: u8,
    /// The 8-byte chorus program, or `None` to leave it as it is.
    pub chorus: Option<[u8; crate::vox::efx::CHORUS_BYTES]>,
    /// The chorus return level.
    pub chorus_wet: u8,
}

/// One displayed frame's worth of audio registers.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Frame {
    /// The console's frame counter, counting up from power-on and never reused.
    ///
    /// This is what makes the playback clock honest. The register stream rides
    /// an unreliable channel, so frames arrive jittered and occasionally not at
    /// all; without a sequence number a lost frame lets its successor take the
    /// empty slot and the whole stream creeps early by one tick. With it, a lost
    /// frame leaves a hole and everything after it still lands where it was
    /// written to land.
    pub seq: u32,
    /// The five sound voices.
    pub voices: [VoiceRegs; crate::spec::VOICES],
    /// The console-wide filter, or `None` to bypass it.
    pub filter: Option<FilterRegs>,
    /// The speech channel's sends.
    pub speech: SpeechRegs,
    /// The effects board.
    pub efx: EfxRegs,
}

impl Frame {
    /// A frame that asserts nothing: every voice gated off, no filter. Sending
    /// this is how a cart goes quiet.
    pub fn silent(seq: u32) -> Self {
        Self {
            seq,
            voices: [VoiceRegs::default(); crate::spec::VOICES],
            filter: None,
            speech: SpeechRegs::default(),
            efx: EfxRegs::default(),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn power_on_voice_is_silent_but_wide_open() {
        let regs = VoiceRegs::default();
        assert!(!regs.gate);
        assert_eq!(regs.vol, 0);
        assert_eq!(regs.pan, PAN_CENTRE);
        // A voice nobody configures must still pass through the mixer at full
        // scale, or every cart would have to write the channel strip to be heard.
        assert_eq!(regs.level, 255);
        assert_eq!(regs.reverb_send, 255);
        assert_eq!(regs.chorus_send, 255);
        assert_eq!(regs.filter_send, 255);
    }

    #[test]
    fn adsr_nibbles_unpack() {
        let regs = VoiceRegs {
            ad: 0xA4,
            sr: 0xC9,
            ..Default::default()
        };
        assert_eq!(regs.attack(), 10);
        assert_eq!(regs.decay(), 4);
        assert_eq!(regs.sustain(), 12);
        assert_eq!(regs.release(), 9);
    }
}
