//! The memory-mapped register page.
//!
//! One frame of audio registers is 128 bytes at a fixed layout. The producer —
//! the cloud CPU, a local cart, a test — writes the page and commits it with a
//! sequence number; the chip reads it. Nothing is serialised, nothing is
//! parsed, and both sides address the same offsets, which is what a register
//! file has always been.
//!
//! **The law of the page: a zeroed page decodes to the power-on chip.** Every
//! byte is encoded so that zero is its documented default, which is why the
//! fader and the three sends are stored as *attenuation* and the pan as a
//! signed offset from centre rather than as the values they carry in the
//! register file. That is not a trick — it is how a trim control on real
//! hardware reads, and it buys the property that matters: a register added next
//! year reaches a producer that has never heard of it as its default rather
//! than as silence or as hard left. The prototype's row had the opposite
//! property and its own comment called widening it "a trap".

use crate::spec::VOICES;
use crate::vox::efx::{CHORUS_BYTES, REVERB_BYTES};
use crate::vox::regs::{EfxRegs, FilterRegs, Frame, SpeechRegs, VoiceRegs, PAN_CENTRE};

/// The size of one frame's register page, in bytes.
pub const REGISTER_PAGE_BYTES: usize = 192;

/// Bytes per voice within the page.
pub const VOICE_STRIDE: usize = 20;

/// Where voice 0's registers begin.
pub const VOICE_BASE: usize = 0;

/// Where the console-wide filter's registers begin.
pub const FILTER_BASE: usize = VOICE_BASE + VOICES * VOICE_STRIDE;

/// Where the speech channel's sends begin.
pub const SPEECH_BASE: usize = FILTER_BASE + 8;

/// Where the effects board's registers begin.
pub const EFX_BASE: usize = SPEECH_BASE + 4;

/// Reverb: 28 program bytes, a presence bit, then the return level.
pub const REVERB_BASE: usize = EFX_BASE;
const REVERB_PRESENT: usize = REVERB_BASE + REVERB_BYTES;
const REVERB_WET: usize = REVERB_PRESENT + 1;

/// Chorus: 8 program bytes, a presence bit, then the return level.
pub const CHORUS_BASE: usize = REVERB_WET + 1;
const CHORUS_PRESENT: usize = CHORUS_BASE + CHORUS_BYTES;
const CHORUS_WET: usize = CHORUS_PRESENT + 1;

/// Read a big-endian u16 at `at`, or zero past the end of a short page.
#[inline]
fn u16_at(page: &[u8], at: usize) -> u16 {
    let hi = *page.get(at).unwrap_or(&0) as u16;
    let lo = *page.get(at + 1).unwrap_or(&0) as u16;
    (hi << 8) | lo
}

#[inline]
fn put_u16(page: &mut [u8], at: usize, value: u16) {
    page[at] = (value >> 8) as u8;
    page[at + 1] = value as u8;
}

/// Decode a register page into a frame.
///
/// A short or absent page decodes to power-on defaults rather than failing: the
/// chip must always have registers to run, and a truncated read is a wire
/// problem that the silicon should survive rather than diagnose.
pub fn decode(page: &[u8], seq: u32) -> Frame {
    let mut frame = Frame::silent(seq);

    for (index, voice) in frame.voices.iter_mut().enumerate() {
        let at = VOICE_BASE + index * VOICE_STRIDE;
        let byte = |offset: usize| *page.get(at + offset).unwrap_or(&0);

        *voice = VoiceRegs {
            gate: byte(0) != 0,
            vol: byte(1),
            freq_q: u16_at(page, at + 2),
            wave: byte(4),
            shape: byte(5),
            flags: byte(6),
            ad: byte(7),
            sr: byte(8),
            // Offset from centre, so an untouched byte is centred.
            pan: byte(9).wrapping_add(PAN_CENTRE),
            // Attenuation, so an untouched byte is wide open.
            filter_send: 255 - byte(10),
            reverb_send: 255 - byte(11),
            chorus_send: 255 - byte(12),
            level: 255 - byte(13),
            detune: byte(14),
            own_cutoff_q: u16_at(page, at + 15),
            own_resonance: byte(17),
            own_mode: byte(18),
        };
    }

    // A filter is present only when it says so. Immediate mode: a frame that
    // does not assert the filter collapses it to bypass.
    if page.get(FILTER_BASE + 5).copied().unwrap_or(0) != 0 {
        frame.filter = Some(FilterRegs {
            cutoff_hz: u16_at(page, FILTER_BASE),
            resonance: *page.get(FILTER_BASE + 2).unwrap_or(&0),
            mode: *page.get(FILTER_BASE + 3).unwrap_or(&0),
            wet: *page.get(FILTER_BASE + 4).unwrap_or(&0),
        });
    }

    // The narrator's channel strip, encoded like every other: sends and fader
    // as attenuation, pan as an offset from centre, so a page of zeroes is a
    // centred, wide-open channel rather than a muted hard-left one.
    frame.speech = SpeechRegs {
        reverb_send: 255 - *page.get(SPEECH_BASE).unwrap_or(&0),
        chorus_send: 255 - *page.get(SPEECH_BASE + 1).unwrap_or(&0),
        pan: page.get(SPEECH_BASE + 2).unwrap_or(&0).wrapping_add(PAN_CENTRE),
        level: 255 - *page.get(SPEECH_BASE + 3).unwrap_or(&0),
    };

    // The board's programs hold when un-asserted; only the presence bits move.
    frame.efx = EfxRegs {
        reverb: block::<REVERB_BYTES>(page, REVERB_BASE, REVERB_PRESENT),
        reverb_wet: *page.get(REVERB_WET).unwrap_or(&0),
        chorus: block::<CHORUS_BYTES>(page, CHORUS_BASE, CHORUS_PRESENT),
        chorus_wet: *page.get(CHORUS_WET).unwrap_or(&0),
    };

    frame
}

/// Read a fixed-size program block, or `None` when its presence bit is clear.
fn block<const N: usize>(page: &[u8], at: usize, present: usize) -> Option<[u8; N]> {
    if *page.get(present).unwrap_or(&0) == 0 {
        return None;
    }

    let mut bytes = [0u8; N];

    for (i, slot) in bytes.iter_mut().enumerate() {
        *slot = *page.get(at + i).unwrap_or(&0);
    }

    Some(bytes)
}

/// Write a frame into a register page. The page must be at least
/// [`REGISTER_PAGE_BYTES`] long; anything already in it is overwritten.
pub fn encode(frame: &Frame, page: &mut [u8]) {
    page[..REGISTER_PAGE_BYTES].fill(0);

    for (index, voice) in frame.voices.iter().enumerate() {
        let at = VOICE_BASE + index * VOICE_STRIDE;
        page[at] = u8::from(voice.gate);
        page[at + 1] = voice.vol;
        put_u16(page, at + 2, voice.freq_q);
        page[at + 4] = voice.wave;
        page[at + 5] = voice.shape;
        page[at + 6] = voice.flags;
        page[at + 7] = voice.ad;
        page[at + 8] = voice.sr;
        page[at + 9] = voice.pan.wrapping_sub(PAN_CENTRE);
        page[at + 10] = 255 - voice.filter_send;
        page[at + 11] = 255 - voice.reverb_send;
        page[at + 12] = 255 - voice.chorus_send;
        page[at + 13] = 255 - voice.level;
        page[at + 14] = voice.detune;
        put_u16(page, at + 15, voice.own_cutoff_q);
        page[at + 17] = voice.own_resonance;
        page[at + 18] = voice.own_mode;
    }

    if let Some(filter) = frame.filter {
        put_u16(page, FILTER_BASE, filter.cutoff_hz);
        page[FILTER_BASE + 2] = filter.resonance;
        page[FILTER_BASE + 3] = filter.mode;
        page[FILTER_BASE + 4] = filter.wet;
        page[FILTER_BASE + 5] = 1;
    }

    page[SPEECH_BASE] = 255 - frame.speech.reverb_send;
    page[SPEECH_BASE + 1] = 255 - frame.speech.chorus_send;
    page[SPEECH_BASE + 2] = frame.speech.pan.wrapping_sub(PAN_CENTRE);
    page[SPEECH_BASE + 3] = 255 - frame.speech.level;

    if let Some(program) = frame.efx.reverb {
        page[REVERB_BASE..REVERB_BASE + REVERB_BYTES].copy_from_slice(&program);
        page[REVERB_PRESENT] = 1;
    }

    page[REVERB_WET] = frame.efx.reverb_wet;

    if let Some(program) = frame.efx.chorus {
        page[CHORUS_BASE..CHORUS_BASE + CHORUS_BYTES].copy_from_slice(&program);
        page[CHORUS_PRESENT] = 1;
    }

    page[CHORUS_WET] = frame.efx.chorus_wet;
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::vox::regs::{filter_mode, wave};

    fn busy_frame() -> Frame {
        let mut frame = Frame::silent(4242);

        for (index, voice) in frame.voices.iter_mut().enumerate() {
            *voice = VoiceRegs {
                gate: index % 2 == 0,
                vol: 200 - index as u8,
                freq_q: 1760 + index as u16 * 97,
                wave: wave::PULSE,
                shape: 90,
                flags: 3,
                ad: 0xA4,
                sr: 0xC9,
                pan: 30 + index as u8 * 40,
                filter_send: 111,
                reverb_send: 222,
                chorus_send: 33,
                level: 240,
                detune: 138,
                own_cutoff_q: 4000 + index as u16,
                own_resonance: 77,
                own_mode: filter_mode::BAND,
            };
        }

        frame.filter = Some(FilterRegs {
            cutoff_hz: 9000,
            resonance: 180,
            mode: filter_mode::NOTCH,
            wet: 250,
        });
        frame.speech = SpeechRegs {
            reverb_send: 12,
            chorus_send: 34,
            pan: 200,
            level: 90,
        };
        frame.efx = EfxRegs {
            reverb: Some(crate::vox::efx::reverb::HALL_2),
            reverb_wet: 200,
            chorus: Some(crate::vox::efx::chorus::FLANGER),
            chorus_wet: 90,
        };

        frame
    }

    #[test]
    fn a_frame_survives_the_round_trip() {
        let frame = busy_frame();
        let mut page = [0u8; REGISTER_PAGE_BYTES];
        encode(&frame, &mut page);

        assert_eq!(decode(&page, frame.seq), frame);
    }

    // Checked when the crate compiles, not when the tests run: a register added
    // past the end of the page would otherwise be silently truncated on the wire.
    const _: () = assert!(CHORUS_WET < REGISTER_PAGE_BYTES);
    const _: () = assert!(SPEECH_BASE + 2 <= EFX_BASE);
    const _: () = assert!(VOICES * VOICE_STRIDE <= FILTER_BASE);
    const _: () = assert!(FILTER_BASE + 6 <= SPEECH_BASE);

    #[test]
    fn a_zeroed_page_is_exactly_the_power_on_chip() {
        // The law of the page. Every default the register file documents has to
        // fall out of a cleared page, or a producer that has not heard of a
        // register silently un-asserts it.
        assert_eq!(decode(&[0u8; REGISTER_PAGE_BYTES], 7), Frame::silent(7));
    }

    #[test]
    fn a_cleared_page_leaves_the_chip_centred_and_open() {
        // The same law read the other way round, spelled out so a future change
        // to the encoding has to argue with something concrete.
        let frame = decode(&[0u8; REGISTER_PAGE_BYTES], 0);
        assert!(frame.filter.is_none(), "a cleared page asserted a filter");

        for voice in &frame.voices {
            assert!(!voice.gate);
            assert_eq!(voice.pan, PAN_CENTRE, "cleared page panned hard left");
            assert_eq!(voice.level, 255, "cleared page muted the fader");
            assert_eq!(voice.reverb_send, 255);
            assert_eq!(voice.chorus_send, 255);
            assert_eq!(voice.filter_send, 255);
        }
    }

    #[test]
    fn an_empty_page_decodes_instead_of_panicking() {
        // A truncated read is a wire problem. The chip must survive it, not
        // diagnose it — there is nowhere on a console to report it to.
        let frame = decode(&[], 1);
        assert!(!frame.voices[0].gate);
        assert_eq!(frame.voices[0].pan, PAN_CENTRE);
    }

    #[test]
    fn a_page_from_a_decoder_that_predates_a_register_still_runs() {
        // Simulate an old producer: it writes only the first nine bytes of each
        // voice, because that was the whole register set when it was written.
        let mut page = [0u8; REGISTER_PAGE_BYTES];

        for index in 0..VOICES {
            let at = index * VOICE_STRIDE;
            page[at] = 1;
            page[at + 1] = 255;
            put_u16(&mut page, at + 2, 1760);
            page[at + 4] = wave::SAW;
        }

        let frame = decode(&page, 0);

        for voice in &frame.voices {
            assert!(voice.gate);
            assert_eq!(voice.pan, PAN_CENTRE, "old page did not default the pan");
            assert_eq!(voice.level, 255, "old page did not default the fader");
            assert_eq!(voice.reverb_send, 255);
            assert_eq!(voice.detune, 0, "old page invented a detune");
        }
    }

    #[test]
    fn the_filter_presence_bit_is_what_asserts_it() {
        let mut page = [0u8; REGISTER_PAGE_BYTES];
        put_u16(&mut page, FILTER_BASE, 800);
        page[FILTER_BASE + 4] = 255;

        assert!(
            decode(&page, 0).filter.is_none(),
            "filter registers without the presence bit asserted the filter"
        );

        page[FILTER_BASE + 5] = 1;
        assert_eq!(decode(&page, 0).filter.unwrap().cutoff_hz, 800);
    }

    #[test]
    fn sixteen_bit_registers_are_big_endian_both_ways() {
        let mut page = [0u8; REGISTER_PAGE_BYTES];
        put_u16(&mut page, 0, 0xBEEF);
        assert_eq!(page[0], 0xBE);
        assert_eq!(page[1], 0xEF);
        assert_eq!(u16_at(&page, 0), 0xBEEF);
    }
}
