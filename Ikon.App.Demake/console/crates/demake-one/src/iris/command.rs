//! The command stream: what a cart writes and what IRIS reads.
//!
//! One frame is a flat byte stream of opcodes and their arguments, little
//! endian, no framing and no length prefix. This module is the **compatibility
//! contract**: every cart ever written emits exactly these bytes, and they have
//! to keep meaning exactly this. Nothing here may change except by adding.
//!
//! Two rules the stream is built around, both of which are about surviving a
//! client that is older than the chip:
//!
//! - **Opcodes at or above [`op::EXTENDED_FIRST`] carry a length byte**, so an
//!   unknown one costs a single skipped command rather than the rest of the
//!   frame — including every draw command behind it. Every register added from
//!   here on belongs up there.
//! - **An unknown opcode below that range stops the stream.** There is no way
//!   to know how many bytes it took, so everything after it is garbage, and
//!   drawing garbage is worse than drawing nothing.
//!
//! The decoder never allocates and never panics on malformed input: a truncated
//! command simply ends the stream. A frame arrives over an unreliable channel
//! and half a frame is a normal event, not an error.

use crate::iris::blend::Mode as Blend;
use crate::vox::efx::{CHORUS_BYTES, REVERB_BYTES};

/// Opcode values. Hardware — never renumber, only append (above
/// [`op::EXTENDED_FIRST`]).
pub mod op {
    /// Clear the screen.
    pub const CLS: u8 = 0x01;
    /// Horizontal colour bands.
    pub const COPPER: u8 = 0x02;
    /// A tile layer's scroll.
    pub const LAYER: u8 = 0x04;
    /// Load a 16-colour palette bank.
    pub const PAL: u8 = 0x05;
    /// Load a palette bank from a given scanline down.
    pub const COPPER_PAL: u8 = 0x06;
    /// Change a layer's scroll from a given scanline down.
    pub const COPPER_SCROLL: u8 = 0x07;
    /// Set one map cell.
    pub const MAP_SET: u8 = 0x08;
    /// Set a run of map cells.
    pub const MAP_ROW: u8 = 0x09;
    /// Shift a whole map layer.
    pub const MAP_SHIFT: u8 = 0x0A;
    /// Draw a sprite.
    pub const SPR: u8 = 0x10;

    /// A COMPUTED sprite: a surface evaluated in the sprite's own frame.
    pub const SPR_S: u8 = 0x11;
    /// Draw a rectangle.
    pub const RECT: u8 = 0x20;
    /// Draw a line.
    pub const LINE: u8 = 0x21;
    /// Draw a circle.
    pub const CIRC: u8 = 0x22;
    /// Draw text.
    pub const PRINT: u8 = 0x30;
    /// Draw small text.
    pub const PRINT_SMALL: u8 = 0x31;
    /// The original fixed-role voice write.
    pub const VOX: u8 = 0x50;
    /// The VOX2 free-waveform voice write.
    pub const VOX2: u8 = 0x51;
    /// The console-wide filter.
    pub const VOX_FILT: u8 = 0x52;
    /// One voice's channel strip.
    pub const VOX_SEND: u8 = 0x53;
    /// A reverb program.
    pub const VOX_REV: u8 = 0x54;
    /// A chorus program.
    pub const VOX_CHO: u8 = 0x55;
    /// One voice's own filter.
    pub const VOX_VFILT: u8 = 0x56;

    /// Opcodes at or above this carry a length byte.
    pub const EXTENDED_FIRST: u8 = 0x80;

    /// Set a tile layer's blend mode. Extended, so a client older than colour
    /// math skips it and draws the layer opaque rather than desyncing — which
    /// is why this is its own register write instead of a wider `LAYER`.
    pub const LAYER_BLEND: u8 = 0x80;

    /// Rewire what a layer IS — kind, fill and mask — mid-session. A scene
    /// change swaps materials by rewriting these registers, the way a scroll
    /// register rewrites where a layer looks.
    pub const LAYER_META: u8 = 0x81;

    /// TRIM: how a masked layer's edge is dressed — an ink band of `width`,
    /// its threshold modulated by an ornament wave of `orn` × `period`. The
    /// register set that turns a region boundary into a drawn line: surf on a
    /// coast, a bank on a river, worn edges on a road.
    pub const LAYER_TRIM: u8 = 0x82;

    /// A FORM: a transient shape CSG'd into layers' coverage — subtract
    /// carves, intersect reveals, union adds. Sixteen of them, re-asserted
    /// every frame like all registers; anything that should persist is the
    /// cart's job to fold into the region map. TRIM and the boundary pair
    /// dress a form's rim exactly as they dress a mask's.
    pub const FORM: u8 = 0x84;

    /// A BEND: where a draw is seen from. Eight of them; offset in Q12.4
    /// pixels, INVERSE scale in Q4.12 (the register is what the datapath
    /// multiplies by), angle in turns Q0.16, and optionally a ratio deriving
    /// the offset from bend 0 — which is how one camera register moves seven
    /// parallax depths.
    pub const BEND: u8 = 0x83;
}

/// One horizontal colour band.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Band {
    /// How many scanlines the band covers.
    pub height: u8,
    /// Palette index.
    pub color: u8,
}

/// A legacy [`op::VOX`] write, already normalised into VOX2 registers.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct LegacyVox {
    /// Which voice.
    pub voice: u8,
    /// Volume.
    pub vol: u8,
    /// Pitch in quarter-hertz.
    pub freq_q: u16,
    /// Waveform bits.
    pub wave: u8,
    /// Pulse width.
    pub shape: u8,
    /// Attack and decay nibbles.
    pub ad: u8,
    /// Sustain and release nibbles.
    pub sr: u8,
}

/// One decoded command.
///
/// Variable-length payloads borrow from the stream rather than being copied:
/// the decoder runs sixty times a second and allocating per command is how a
/// console starts stuttering.
///
/// The fields are undocumented individually on purpose: they are the wire
/// format, one for one, and `/// The x coordinate.` on `x: i16` is noise that
/// hides the variant docs that do say something.
#[allow(missing_docs)]
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Command<'a> {
    /// Clear to a palette index.
    Cls(u8),
    /// Horizontal colour bands, as `[height, colour]` pairs.
    Copper(&'a [u8]),
    /// Scroll a tile layer.
    Layer { layer: u8, scroll_x: i16, scroll_y: i16 },
    /// Load a palette bank.
    Pal { bank: u8, colors: &'a [u8] },
    /// Load a palette bank from `line` down.
    CopperPal { line: u8, bank: u8, colors: &'a [u8] },
    /// Change a layer's scroll from `line` down.
    CopperScroll { line: u8, layer: u8, scroll_x: i16, scroll_y: i16 },
    /// Set one map cell.
    MapSet { layer: u8, x: u8, y: u8, tile: u16 },
    /// Set a run of map cells, little-endian `u16` each.
    MapRow { layer: u8, y: u8, cells: &'a [u8] },
    /// Shift a whole map layer.
    MapShift { layer: u8, dx: i8, dy: i8 },
    /// Draw a sprite.
    Spr { tile: u16, x: i16, y: i16, flip_x: bool, flip_y: bool, bank: u8, blend: Blend },
    /// Draw a COMPUTED sprite: a surface program evaluated in the sprite's own
    /// local frame — coordinates 0..1 across its size, so `rad` is a disc at
    /// its centre — with a per-sprite phase added to time. Every instance is
    /// its own picture; none is ever stored.
    SprS { fill: u16, x: i16, y: i16, size: u8, phase: u16, blend: Blend, bend: u8 },
    /// How a tile layer combines with what is under it, until the next frame.
    LayerBlend { layer: u8, blend: Blend },
    /// Rewire a layer's kind, fill and mask registers.
    LayerMeta { layer: u8, kind: u8, fill: u16, mask_layer: u8, mask_set: u16, bend: u8 },
    /// Set a bend: offset (Q12.4 px), inverse scale (Q4.12), angle (turns),
    /// and a ratio from bend 0 when the derived flag is set.
    Bend { index: u8, derived: bool, ox: i16, oy: i16, inv_scale: u16, angle: u16, ratio: u16 },
    /// Set a form: shape and op in flags, two world points and a radius in
    /// Q12.4 pixels, and the layer set it applies to.
    Form { index: u8, flags: u8, ax: i16, ay: i16, bx: i16, by: i16, r: u16, layers: u16 },
    /// Dress a masked layer's edge: ink band width, bank slot, ornament.
    LayerTrim { layer: u8, width: u8, ink: u8, orn: u8, period: u8 },
    /// Draw a rectangle.
    Rect { x: i16, y: i16, w: u16, h: u16, color: u8, filled: bool },
    /// Draw a line.
    Line { x1: i16, y1: i16, x2: i16, y2: i16, color: u8 },
    /// Draw a circle.
    Circ { x: i16, y: i16, r: u16, color: u8, filled: bool },
    /// Draw text.
    Print { x: i16, y: i16, color: u8, text: &'a [u8], small: bool },
    /// A legacy voice write, normalised.
    Vox(LegacyVox),
    /// A VOX2 voice write.
    Vox2 { voice: u8, vol: u8, freq_q: u16, wave: u8, shape: u8, flags: u8, ad: u8, sr: u8, detune: u8 },
    /// The console-wide filter.
    VoxFilt { cutoff_hz: u16, resonance: u8, mode: u8, routing: u8 },
    /// One voice's channel strip.
    VoxSend { voice: u8, pan: u8, level: u8, filter: u8, reverb: u8, chorus: u8 },
    /// One voice's own filter.
    VoxVoiceFilt { voice: u8, cutoff_q: u16, resonance: u8, mode: u8 },
    /// A reverb program and its return level.
    VoxReverb { program: &'a [u8], wet: u8 },
    /// A chorus program and its return level.
    VoxChorus { program: &'a [u8], wet: u8 },
    /// An opcode from a chip newer than this decoder, already skipped.
    Unknown { op: u8, len: u8 },
}

/// Walks a command stream.
pub struct Decoder<'a> {
    bytes: &'a [u8],
    at: usize,
    /// Set once the stream desyncs; nothing more is read after that.
    stopped: bool,
}

impl<'a> Decoder<'a> {
    /// Start reading a frame.
    pub fn new(bytes: &'a [u8]) -> Self {
        Self { bytes, at: 0, stopped: false }
    }

    /// How many bytes have been consumed.
    pub fn position(&self) -> usize {
        self.at
    }

    /// Whether the stream desynced on an unknown opcode.
    pub fn desynced(&self) -> bool {
        self.stopped
    }

    fn u8(&mut self) -> Option<u8> {
        let byte = *self.bytes.get(self.at)?;
        self.at += 1;
        Some(byte)
    }

    fn i8(&mut self) -> Option<i8> {
        self.u8().map(|b| b as i8)
    }

    fn u16(&mut self) -> Option<u16> {
        let lo = self.u8()? as u16;
        let hi = self.u8()? as u16;
        Some((hi << 8) | lo)
    }

    fn i16(&mut self) -> Option<i16> {
        self.u16().map(|v| v as i16)
    }

    /// The palette IS the colour space: seven bits, nothing else exists.
    /// Six choose the colour and the seventh halves its brightness.
    fn color(&mut self) -> Option<u8> {
        self.u8().map(|b| b & 0x7f)
    }

    fn take(&mut self, len: usize) -> Option<&'a [u8]> {
        let slice = self.bytes.get(self.at..self.at + len)?;
        self.at += len;
        Some(slice)
    }
}

impl<'a> Iterator for Decoder<'a> {
    type Item = Command<'a>;

    fn next(&mut self) -> Option<Command<'a>> {
        if self.stopped {
            return None;
        }

        // Every argument is read before the command is built. A half-read
        // command returns None and ends the stream rather than being acted on
        // with whatever bytes happened to follow.
        let op = self.u8()?;

        let command = match op {
            op::CLS => Command::Cls(self.color()?),
            op::COPPER => {
                let count = self.u8()? as usize;
                Command::Copper(self.take(count * 2)?)
            }
            op::LAYER => Command::Layer {
                layer: self.u8()?,
                scroll_x: self.i16()?,
                scroll_y: self.i16()?,
            },
            op::PAL => Command::Pal {
                bank: self.u8()? & 0x1f,
                colors: self.take(16)?,
            },
            op::COPPER_PAL => Command::CopperPal {
                line: self.u8()?,
                bank: self.u8()? & 0x1f,
                colors: self.take(16)?,
            },
            op::COPPER_SCROLL => Command::CopperScroll {
                line: self.u8()?,
                layer: self.u8()? & 0x03,
                scroll_x: self.i16()?,
                scroll_y: self.i16()?,
            },
            op::MAP_SET => Command::MapSet {
                layer: self.u8()?,
                x: self.u8()?,
                y: self.u8()?,
                tile: self.u16()?,
            },
            op::MAP_ROW => {
                let layer = self.u8()?;
                let y = self.u8()?;
                let count = self.u8()? as usize;
                Command::MapRow { layer, y, cells: self.take(count * 2)? }
            }
            op::MAP_SHIFT => Command::MapShift {
                layer: self.u8()?,
                dx: self.i8()?,
                dy: self.i8()?,
            },
            op::SPR => {
                let tile = self.u16()?;
                let x = self.i16()?;
                let y = self.i16()?;
                let flags = self.u8()?;
                Command::Spr {
                    tile,
                    x,
                    y,
                    flip_x: flags & 1 != 0,
                    flip_y: flags & 2 != 0,
                    // Bits two and three were spare, so colour math needed no
                    // new opcode and no length byte. A client older than
                    // blending masks them off and draws the sprite opaque,
                    // which is a far better degradation than skipping it.
                    blend: Blend::from_wire((flags >> 2) & 3),
                    bank: self.u8()?,
                }
            }

            op::SPR_S => {
                let fill = self.u16()?;
                let x = self.i16()?;
                let y = self.i16()?;
                let size = self.u8()?;
                let phase = self.u16()?;
                let flags = self.u8()?;
                // Bits two to four carry the sprite's bend — 0 means the
                // screen itself, so every cart written before bends is
                // unchanged; 1..7 anchor the sprite in that bend's world.
                Command::SprS {
                    fill,
                    x,
                    y,
                    size,
                    phase,
                    blend: Blend::from_wire(flags & 3),
                    bend: (flags >> 2) & 7,
                }
            }
            op::RECT => {
                let x = self.i16()?;
                let y = self.i16()?;
                let w = self.u16()?;
                let h = self.u16()?;
                let color = self.color()?;
                Command::Rect { x, y, w, h, color, filled: self.u8()? & 1 != 0 }
            }
            op::LINE => {
                let x1 = self.i16()?;
                let y1 = self.i16()?;
                let x2 = self.i16()?;
                let y2 = self.i16()?;
                let color = self.color()?;
                Command::Line { x1, y1, x2, y2, color }
            }
            op::CIRC => {
                let x = self.i16()?;
                let y = self.i16()?;
                let r = self.u16()?;
                let color = self.color()?;
                let flags = self.u8()?;
                Command::Circ { x, y, r, color, filled: flags & 1 != 0 }
            }
            op::PRINT | op::PRINT_SMALL => {
                let x = self.i16()?;
                let y = self.i16()?;
                let color = self.color()?;
                let len = self.u8()? as usize;
                Command::Print { x, y, color, text: self.take(len)?, small: op == op::PRINT_SMALL }
            }
            op::VOX => {
                let channel = self.u8()?.min(4);
                let param = self.u8()?;
                let freq = self.u16()?;
                let vol = self.u8()?;
                Command::Vox(normalise_legacy(channel, param, freq, vol))
            }
            op::VOX2 => Command::Vox2 {
                voice: self.u8()?.min(4),
                vol: self.u8()?,
                freq_q: self.u16()?,
                wave: self.u8()?,
                shape: self.u8()?,
                flags: self.u8()?,
                ad: self.u8()?,
                sr: self.u8()?,
                detune: self.u8()?,
            },
            op::VOX_FILT => Command::VoxFilt {
                cutoff_hz: self.u16()?,
                resonance: self.u8()?,
                mode: self.u8()?,
                routing: self.u8()?,
            },
            op::VOX_SEND => Command::VoxSend {
                voice: self.u8()?.min(5),
                pan: self.u8()?,
                level: self.u8()?,
                filter: self.u8()?,
                reverb: self.u8()?,
                chorus: self.u8()?,
            },
            op::VOX_VFILT => Command::VoxVoiceFilt {
                voice: self.u8()?.min(4),
                cutoff_q: self.u16()?,
                resonance: self.u8()?,
                mode: self.u8()?,
            },
            op::VOX_REV => {
                let wet = self.u8()?;
                Command::VoxReverb { program: self.take(REVERB_BYTES)?, wet }
            }
            op::VOX_CHO => {
                let wet = self.u8()?;
                Command::VoxChorus { program: self.take(CHORUS_BYTES)?, wet }
            }
            op::LAYER_BLEND => {
                let len = self.u8()?;
                let body = self.take(len as usize)?;

                if body.len() < 2 {
                    Command::Unknown { op, len }
                } else {
                    Command::LayerBlend { layer: body[0], blend: Blend::from_wire(body[1]) }
                }
            }
            op::LAYER_META => {
                let len = self.u8()?;
                let body = self.take(len as usize)?;

                if body.len() < 7 {
                    Command::Unknown { op, len }
                } else {
                    Command::LayerMeta {
                        layer: body[0],
                        kind: body[1],
                        fill: u16::from_le_bytes([body[2], body[3]]),
                        mask_layer: body[4],
                        mask_set: u16::from_le_bytes([body[5], body[6]]),
                        // The eighth byte arrived with IRIS 3; a seven-byte
                        // write means bend 0.
                        bend: if body.len() >= 8 { body[7] } else { 0 },
                    }
                }
            }
            op::BEND => {
                let len = self.u8()?;
                let body = self.take(len as usize)?;

                if body.len() < 12 {
                    Command::Unknown { op, len }
                } else {
                    Command::Bend {
                        index: body[0],
                        derived: body[1] & 1 != 0,
                        ox: i16::from_le_bytes([body[2], body[3]]),
                        oy: i16::from_le_bytes([body[4], body[5]]),
                        inv_scale: u16::from_le_bytes([body[6], body[7]]),
                        angle: u16::from_le_bytes([body[8], body[9]]),
                        ratio: u16::from_le_bytes([body[10], body[11]]),
                    }
                }
            }
            op::FORM => {
                let len = self.u8()?;
                let body = self.take(len as usize)?;

                if body.len() < 14 {
                    Command::Unknown { op, len }
                } else {
                    Command::Form {
                        index: body[0],
                        flags: body[1],
                        ax: i16::from_le_bytes([body[2], body[3]]),
                        ay: i16::from_le_bytes([body[4], body[5]]),
                        bx: i16::from_le_bytes([body[6], body[7]]),
                        by: i16::from_le_bytes([body[8], body[9]]),
                        r: u16::from_le_bytes([body[10], body[11]]),
                        layers: u16::from_le_bytes([body[12], body[13]]),
                    }
                }
            }
            op::LAYER_TRIM => {
                let len = self.u8()?;
                let body = self.take(len as usize)?;

                if body.len() < 5 {
                    Command::Unknown { op, len }
                } else {
                    Command::LayerTrim {
                        layer: body[0],
                        width: body[1],
                        ink: body[2],
                        orn: body[3],
                        period: body[4],
                    }
                }
            }

            _ if op >= op::EXTENDED_FIRST => {
                let len = self.u8()?;
                self.take(len as usize)?;
                Command::Unknown { op, len }
            }
            _ => {
                // No way to know how many bytes it took, so everything after it
                // is garbage. Drawing garbage is worse than drawing nothing.
                self.stopped = true;
                return None;
            }
        };

        Some(command)
    }
}

/// Pulse widths the four legacy duty settings meant.
const LEGACY_DUTY: [u8; 4] = [32, 64, 128, 192];

/// Turn a legacy [`op::VOX`] write into VOX2 registers.
///
/// The fixed channel roles become default wave assignments and the four duties
/// become pulse widths. This is what keeps every cart written before VOX2
/// sounding the way it did.
fn normalise_legacy(channel: u8, param: u8, freq: u16, vol: u8) -> LegacyVox {
    use crate::vox::regs::wave;

    let wave_bits = match channel {
        0 | 1 => wave::PULSE,
        2 => wave::TRI,
        3 => wave::SAW,
        _ => wave::NOISE,
    };

    let shape = if channel <= 1 {
        LEGACY_DUTY[(param as usize).min(3)]
    } else {
        0
    };

    // Legacy noise pitch 0-15 becomes an LFSR clock in the frequency register,
    // matching the old playback-rate spectrum at every step.
    let freq_q = if channel == 4 {
        let hz = 26_000.0 * crate::math::powf(2.0, (param as f32 - 8.0) / 3.0);
        hz.clamp(0.0, 65_535.0) as u16
    } else {
        freq.saturating_mul(4)
    };

    // The envelope every pre-VOX2 cart was written against: instant on, full
    // sustain, and about twenty milliseconds of release. There is no register
    // for it in the legacy opcode, so leaving it at zero would give every one
    // of those carts a sustain of nothing — the note would appear and die on
    // the same frame.
    LegacyVox { voice: channel, vol, freq_q, wave: wave_bits, shape, ad: 0x00, sr: 0xF1 }
}

#[cfg(test)]
mod tests {
    use super::*;
    use alloc::vec::Vec;

    fn decode(bytes: &[u8]) -> Vec<Command<'_>> {
        Decoder::new(bytes).collect()
    }

    /// Little-endian, the way the C# writer emits it.
    fn le16(v: i32) -> [u8; 2] {
        [(v & 0xff) as u8, ((v >> 8) & 0xff) as u8]
    }

    #[test]
    fn cls_carries_seven_bits_of_colour() {
        // The palette is the colour space. A cart writing 0xFF gets index 127 —
        // the last colour at half brightness — not a broken frame.
        assert_eq!(decode(&[op::CLS, 7]), [Command::Cls(7)]);
        assert_eq!(decode(&[op::CLS, 0xFF]), [Command::Cls(127)]);
        // The seventh bit survives the decoder; it is what half-brite rides on.
        assert_eq!(decode(&[op::CLS, 0x47]), [Command::Cls(0x47)]);
    }

    #[test]
    fn sixteen_bit_arguments_are_little_endian_and_signed_where_they_should_be() {
        let mut bytes = alloc::vec![op::LAYER, 1];
        bytes.extend_from_slice(&le16(-300));
        bytes.extend_from_slice(&le16(1000));

        assert_eq!(
            decode(&bytes),
            [Command::Layer { layer: 1, scroll_x: -300, scroll_y: 1000 }]
        );
    }

    #[test]
    fn a_sprite_unpacks_its_flip_bits() {
        let mut bytes = alloc::vec![op::SPR];
        bytes.extend_from_slice(&le16(0x1234));
        bytes.extend_from_slice(&le16(-8));
        bytes.extend_from_slice(&le16(200));
        bytes.push(0b11);
        bytes.push(3);

        assert_eq!(
            decode(&bytes),
            [Command::Spr { tile: 0x1234, x: -8, y: 200, flip_x: true, flip_y: true, bank: 3, blend: Blend::Opaque }]
        );
    }

    #[test]
    fn a_circle_reads_its_fill_out_of_the_flag_byte() {
        let build = |flags: u8| {
            let mut bytes = alloc::vec![op::CIRC];
            bytes.extend_from_slice(&le16(10));
            bytes.extend_from_slice(&le16(20));
            bytes.extend_from_slice(&le16(5));
            bytes.push(9);
            bytes.push(flags);
            bytes
        };

        assert_eq!(
            decode(&build(0b01)),
            [Command::Circ { x: 10, y: 20, r: 5, color: 9, filled: true }]
        );
        // The high bits used to ask the beam to linger. Nothing reads them now,
        // and a cart that still sets one gets an ordinary unfilled circle.
        assert_eq!(
            decode(&build(0b10)),
            [Command::Circ { x: 10, y: 20, r: 5, color: 9, filled: false }]
        );
    }

    #[test]
    fn print_and_print_small_share_a_shape() {
        let build = |op: u8| {
            let mut bytes = alloc::vec![op];
            bytes.extend_from_slice(&le16(4));
            bytes.extend_from_slice(&le16(8));
            bytes.push(1);
            bytes.push(2);
            bytes.extend_from_slice(b"HI");
            bytes
        };

        assert_eq!(
            decode(&build(op::PRINT)),
            [Command::Print { x: 4, y: 8, color: 1, text: b"HI", small: false }]
        );
        assert_eq!(
            decode(&build(op::PRINT_SMALL)),
            [Command::Print { x: 4, y: 8, color: 1, text: b"HI", small: true }]
        );
    }

    #[test]
    fn variable_length_commands_borrow_their_payload() {
        let mut bytes = alloc::vec![op::COPPER, 2, 10, 5, 20, 6];
        bytes.extend_from_slice(&[op::CLS, 0]);

        assert_eq!(
            decode(&bytes),
            [Command::Copper(&[10, 5, 20, 6]), Command::Cls(0)]
        );
    }

    #[test]
    fn a_map_row_carries_its_cells_raw() {
        let mut bytes = alloc::vec![op::MAP_ROW, 1, 3, 2];
        bytes.extend_from_slice(&le16(0x0102));
        bytes.extend_from_slice(&le16(0xFFFF));

        assert_eq!(
            decode(&bytes),
            [Command::MapRow { layer: 1, y: 3, cells: &[0x02, 0x01, 0xFF, 0xFF] }]
        );
    }

    #[test]
    fn map_shift_is_signed() {
        assert_eq!(
            decode(&[op::MAP_SHIFT, 0, 0xFF, 1]),
            [Command::MapShift { layer: 0, dx: -1, dy: 1 }]
        );
    }

    #[test]
    fn effects_programs_are_the_right_length() {
        let mut bytes = alloc::vec![op::VOX_REV, 200];
        bytes.extend_from_slice(&[7u8; REVERB_BYTES]);
        bytes.push(op::VOX_CHO);
        bytes.push(100);
        bytes.extend_from_slice(&[9u8; CHORUS_BYTES]);

        assert_eq!(
            decode(&bytes),
            [
                Command::VoxReverb { program: &[7u8; REVERB_BYTES], wet: 200 },
                Command::VoxChorus { program: &[9u8; CHORUS_BYTES], wet: 100 },
            ]
        );
    }

    #[test]
    fn an_extended_opcode_is_skipped_by_its_own_length() {
        // A chip newer than this decoder costs one skipped command, not the
        // rest of the frame.
        let bytes = [0x9A, 3, 1, 2, 3, op::CLS, 5];

        assert_eq!(
            decode(&bytes),
            [Command::Unknown { op: 0x9A, len: 3 }, Command::Cls(5)]
        );
    }

    #[test]
    fn an_unknown_opcode_below_the_extended_range_stops_the_stream() {
        // There is no way to know its length, so everything after it is
        // garbage — including draw commands that would otherwise look valid.
        let bytes = [op::CLS, 1, 0x42, op::CLS, 2];
        let mut decoder = Decoder::new(&bytes);

        assert_eq!(decoder.next(), Some(Command::Cls(1)));
        assert_eq!(decoder.next(), None);
        assert!(decoder.desynced());
        assert_eq!(decoder.next(), None, "the decoder resumed after desyncing");
    }

    #[test]
    fn a_truncated_command_ends_the_stream_without_panicking() {
        // Half a frame is a normal event on an unreliable channel.
        for cut in 1..12usize {
            let mut bytes = alloc::vec![op::SPR];
            bytes.extend_from_slice(&le16(1));
            bytes.extend_from_slice(&le16(2));
            bytes.extend_from_slice(&le16(3));
            bytes.push(0);
            bytes.push(0);
            bytes.truncate(bytes.len().saturating_sub(cut));

            let decoded = decode(&bytes);
            assert!(decoded.len() <= 1, "a truncated sprite decoded to {decoded:?}");
        }
    }

    #[test]
    fn a_truncated_payload_does_not_read_past_the_end() {
        // The length byte says four bytes of copper; only two are present.
        assert!(decode(&[op::COPPER, 2, 10, 5]).is_empty());
        assert!(decode(&[op::PRINT, 0, 0, 0, 0, 1, 9]).len() <= 1);
    }

    #[test]
    fn an_empty_stream_decodes_to_nothing() {
        assert!(decode(&[]).is_empty());
    }

    #[test]
    fn a_legacy_voice_write_keeps_its_old_voice() {
        use crate::vox::regs::wave;

        // Channels 0 and 1 were pulse, with four duties.
        let bytes = [op::VOX, 0, 2, 0x10, 0x00, 200];
        let decoded = decode(&bytes);

        assert_eq!(
            decoded,
            [Command::Vox(LegacyVox {
                voice: 0,
                vol: 200,
                freq_q: 0x10 * 4,
                wave: wave::PULSE,
                shape: 128,
                ad: 0x00,
                sr: 0xF1,
            })]
        );

        // Channel 4 was noise, and its pitch was an LFSR clock, not a frequency.
        let noise = decode(&[op::VOX, 4, 8, 0, 0, 255]);

        match noise[0] {
            Command::Vox(v) => {
                assert_eq!(v.wave, wave::NOISE);
                assert!((v.freq_q as i32 - 26_000).abs() < 10, "clock was {}", v.freq_q);
            }
            other => panic!("expected a legacy write, got {other:?}"),
        }
    }

    #[test]
    fn a_legacy_channel_past_the_end_is_clamped() {
        // Voice ids are trusted from the wire nowhere else either.
        match decode(&[op::VOX, 99, 0, 0, 0, 0])[0] {
            Command::Vox(v) => assert_eq!(v.voice, 4),
            other => panic!("expected a legacy write, got {other:?}"),
        }

        match decode(&[op::VOX2, 99, 0, 0, 0, 0, 0, 0, 0, 0, 0])[0] {
            Command::Vox2 { voice, .. } => assert_eq!(voice, 4),
            other => panic!("expected a VOX2 write, got {other:?}"),
        }

        match decode(&[op::VOX_SEND, 99, 0, 0, 0, 0, 0])[0] {
            Command::VoxSend { voice, .. } => assert_eq!(voice, 5, "speech is voice 5"),
            other => panic!("expected a send write, got {other:?}"),
        }
    }

    #[test]
    fn a_whole_frame_decodes_in_order() {
        // The shape a real cart emits: clear, palette, some tiles, some
        // sprites, some primitives, then its register writes.
        let mut bytes = alloc::vec![op::CLS, 6, op::PAL, 1];
        bytes.extend_from_slice(&[0u8; 16]);
        bytes.push(op::MAP_SET);
        bytes.extend_from_slice(&[0, 4, 5]);
        bytes.extend_from_slice(&le16(12));
        bytes.push(op::SPR);
        bytes.extend_from_slice(&le16(3));
        bytes.extend_from_slice(&le16(40));
        bytes.extend_from_slice(&le16(50));
        bytes.extend_from_slice(&[0, 0]);
        bytes.push(op::RECT);
        bytes.extend_from_slice(&le16(0));
        bytes.extend_from_slice(&le16(0));
        bytes.extend_from_slice(&le16(384));
        bytes.extend_from_slice(&le16(8));
        bytes.extend_from_slice(&[2, 1]);
        bytes.push(op::VOX2);
        bytes.extend_from_slice(&[0, 255]);
        bytes.extend_from_slice(&le16(1760));
        bytes.extend_from_slice(&[4, 0, 0, 0, 0xF0, 0]);

        let decoded = decode(&bytes);

        assert_eq!(decoded.len(), 6, "decoded {decoded:?}");
        assert!(matches!(decoded[0], Command::Cls(6)));
        assert!(matches!(decoded[1], Command::Pal { bank: 1, .. }));
        assert!(matches!(decoded[2], Command::MapSet { tile: 12, .. }));
        assert!(matches!(decoded[3], Command::Spr { tile: 3, x: 40, y: 50, .. }));
        assert!(matches!(decoded[4], Command::Rect { w: 384, h: 8, filled: true, .. }));
        assert!(matches!(decoded[5], Command::Vox2 { freq_q: 1760, .. }));
    }
}
