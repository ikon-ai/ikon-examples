//! The frame executor: one command stream in, one picture and one register
//! file out.
//!
//! It paints a framebuffer through the copper's bands and folds the stream's
//! audio writes into the same register frame, because the wire carries picture
//! and sound interleaved — one frame of a cart is one datagram, and splitting
//! it into two would let them arrive apart.
//!
//! **Audio registers are immediate mode.** A voice a frame does not write gates
//! off into its release; that is the semantics, not an oversight. The one
//! documented exception is the effects board's program blocks, which hold — see
//! [`crate::vox::regs::EfxRegs`].
//!
//! Order within a frame is last-write-wins per register, and folding the stream
//! sequentially gives exactly that, because no two opcodes write the same
//! register: `VOX`/`VOX2` own the sound registers, `VOX_VFILT` a voice's own
//! filter, `VOX_SEND` its channel strip.

use crate::iris::command::{Command, Decoder, LegacyVox};
use crate::iris::copper::Copper;
use crate::iris::raster::{Banks, Framebuffer};
use crate::iris::blend::Mode as Blend;
use crate::iris::vram::{LayerKind, Vram, MAX_LAYERS};
use crate::spec::{EMPTY_TILE, HEIGHT, VOICES, WIDTH};
use crate::vox::regs::{Frame as AudioFrame, VoiceRegs};

/// Sprites the chip can draw in one frame. The 129th is not drawn — the same
/// budget an 8-bit machine ran out of, in the same place.
pub const MAX_SPRITES: u32 = 128;

/// The wire's name for the speech channel's channel strip.
const SPEECH_VOICE: u8 = 5;

/// What the chip did with a frame.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Stats {
    /// Sprites drawn.
    pub sprites: u32,
    /// Sprites the per-frame budget refused.
    pub sprites_dropped: u32,
    /// Copper writes that ran off the end of the list RAM.
    pub copper_dropped: u32,
    /// Bands the copper cut the screen into.
    pub bands: u32,
    /// Whether the stream hit an opcode it could not skip and stopped early.
    pub desynced: bool,
}

/// The video chip's per-frame working state.
///
/// Reused frame to frame: every buffer in here is cleared and refilled rather
/// than reallocated, so a busy frame costs no allocator traffic at all.
pub struct Executor {
    copper: Copper,
    /// How each tile layer combines with what is under it. Immediate mode like
    /// the audio registers: a layer a frame does not name draws opaque.
    pub layer_blend: [Blend; MAX_LAYERS],
    seq: u32,
    /// Each layer's base scroll from its LAYER command this frame — what the
    /// host's surface pass aligns its world coordinates with.
    pub scrolls: [(i16, i16); MAX_LAYERS],
    /// Bit N set = layer N received a LAYER command this frame. A layer the
    /// cart did not name is not part of the picture, on any renderer.
    pub enabled: u16,
    /// The BEND table: eight of (ox Q16 px, oy Q16 px, inverse scale Q16,
    /// angle turns Q16), resolved — a derived bend already has bend 0's
    /// offset folded in by its ratio. What every draw is seen through.
    pub bends: [[i32; 4]; 8],
    /// The raw registers a BEND write carries, kept so derivation resolves
    /// against the CURRENT bend 0 even when writes arrive out of order.
    raw_bends: [(bool, i16, i16, u16, u16, u16); 8],
    /// The FORM registers, resolved to Q16 world pixels:
    /// [shape|op<<2, layers, ax, ay, bx, by, r] per form. Layers 0 = off.
    pub forms: [[i32; 7]; 16],
    audio: AudioFrame,
}

impl Executor {
    /// A chip at power-on.
    pub fn new() -> Self {
        Self {
            copper: Copper::new(),
            layer_blend: [Blend::Opaque; MAX_LAYERS],
            seq: 0,
            scrolls: [(0, 0); MAX_LAYERS],
            enabled: 0,
            bends: [[0, 0, 65536, 0]; 8],
            raw_bends: [(false, 0, 0, 4096, 0, 0); 8],
            forms: [[0; 7]; 16],
            audio: AudioFrame::silent(0),
        }
    }

    /// The audio registers folded out of the last frame.
    pub fn audio(&self) -> &AudioFrame {
        &self.audio
    }

    /// A world position back through a bend to the screen: the inverse of
    /// the layer transform, about the same centre.
    fn unbend(&self, bend: u8, wx: i32, wy: i32) -> (i32, i32) {
        let b = self.bends[usize::from(bend & 7)];
        let scale = ((65536i64 * 65536) / i64::from(b[2].max(1))) as i32;
        let ex = ((i64::from(wx) << 16) - i64::from(b[0]) - (192i64 << 16)) as i32;
        let ey = ((i64::from(wy) << 16) - i64::from(b[1]) - (108i64 << 16)) as i32;
        let ca = crate::iris::fx::sin_turns(b[3].wrapping_add(16384));
        let sa = crate::iris::fx::sin_turns(-b[3]);
        let rx = crate::iris::fx::mul(crate::iris::fx::mul(ex, ca).wrapping_sub(crate::iris::fx::mul(ey, sa)), scale);
        let ry = crate::iris::fx::mul(crate::iris::fx::mul(ex, sa).wrapping_add(crate::iris::fx::mul(ey, ca)), scale);
        (((rx >> 16) + 192), ((ry >> 16) + 108))
    }

    /// Fold the raw bend registers into resolved transforms: Q16 offsets,
    /// Q16 inverse scale, Q16 turns. A derived bend takes bend 0's offset
    /// through its ratio — one camera register, seven depths.
    fn resolve_bends(&mut self) {
        let zero = self.raw_bends[0];
        let zox = i32::from(zero.1) << 12;
        let zoy = i32::from(zero.2) << 12;

        for i in 0..8 {
            let (derived, ox, oy, inv, angle, ratio) = self.raw_bends[i];
            let mut ex = i32::from(ox) << 12;
            let mut ey = i32::from(oy) << 12;

            if derived && i != 0 {
                ex = ex.wrapping_add(((i64::from(zox) * i64::from(ratio)) >> 12) as i32);
                ey = ey.wrapping_add(((i64::from(zoy) * i64::from(ratio)) >> 12) as i32);
            }

            self.bends[i] = [ex, ey, i32::from(inv.max(1)) << 4, i32::from(angle)];
        }
    }

    /// Sprite mode: paint the framebuffer.
    ///
    /// `banks` is the console's palette RAM and is written in place, because
    /// `PAL` writes persist across frames.
    pub fn raster(
        &mut self,
        commands: &[u8],
        vram: &mut Vram,
        banks: &mut Banks,
        fb: &mut Framebuffer,
        seq: u32,
    ) -> Stats {
        self.audio = AudioFrame::silent(seq);
        self.seq = seq;
        self.enabled = 0;
        self.layer_blend = [Blend::Opaque; MAX_LAYERS];
        // Bends are immediate-mode registers like every other: a frame that
        // does not restate a bend means the identity.
        self.raw_bends = [(false, 0, 0, 4096, 0, 0); 8];
        self.bends = [[0, 0, 65536, 0]; 8];
        // Forms are immediate-mode like everything else: a frame that does
        // not restate a form means it is gone.
        self.forms = [[0; 7]; 16];
        self.copper.collect(commands, banks);

        let mut stats = Stats {
            copper_dropped: self.copper.dropped(),
            bands: self.copper.splits().len() as u32,
            ..Stats::default()
        };

        let mut decoder = Decoder::new(commands);

        for command in decoder.by_ref() {
            match command {
                Command::Cls(color) => fb.clear(color),

                Command::Copper(bands) => {
                    let mut y = 0i32;

                    for band in bands.chunks_exact(2) {
                        fb.rect(0, y, WIDTH as u16, band[0] as u16, band[1], true);
                        y += band[0] as i32;
                    }
                }

                Command::LayerBlend { layer, blend } => {
                    if (layer as usize) < MAX_LAYERS {
                        self.layer_blend[layer as usize] = blend;
                    }
                }

                Command::LayerTrim { layer, width, ink, orn, period } => {
                    if (layer as usize) < MAX_LAYERS {
                        vram.set_layer_trim(layer as usize, width, ink, orn, period);
                    }
                }

                Command::LayerMeta { layer, kind, fill, mask_layer, mask_set, bend } => {
                    if (layer as usize) < MAX_LAYERS {
                        let mask = if mask_layer == 0xFF { -1 } else { i32::from(mask_layer) };
                        vram.set_layer_meta(
                            layer as usize,
                            LayerKind::from_wire(kind),
                            fill,
                            mask,
                            mask_set,
                            bend,
                        );
                    }
                }

                Command::Form { index, flags, ax, ay, bx, by, r, layers } => {
                    if (index as usize) < 16 {
                        // The raster fallback does not evaluate forms — the
                        // host pass is where coverage is computed per pixel;
                        // the registers are held here for it to read.
                        self.forms[index as usize] = [
                            i32::from(flags & 15),
                            i32::from(layers),
                            i32::from(ax) << 12,
                            i32::from(ay) << 12,
                            i32::from(bx) << 12,
                            i32::from(by) << 12,
                            i32::from(r) << 12,
                        ];
                    }
                }

                Command::Bend { index, derived, ox, oy, inv_scale, angle, ratio } => {
                    if (index as usize) < 8 {
                        self.raw_bends[index as usize] = (derived, ox, oy, inv_scale, angle, ratio);
                        self.resolve_bends();
                    }
                }

                Command::Layer { layer, scroll_x, scroll_y } => {
                    if (layer as usize) < MAX_LAYERS {
                        self.scrolls[layer as usize] = (scroll_x, scroll_y);
                        self.enabled |= 1 << layer;
                    }

                    self.draw_layer(fb, vram, layer as usize, (scroll_x, scroll_y));
                }

                Command::Spr { tile, x, y, flip_x, flip_y, bank, blend } => {
                    if stats.sprites >= MAX_SPRITES {
                        stats.sprites_dropped += 1;
                        continue;
                    }

                    let Some(slots) = vram.tile(tile) else {
                        continue;
                    };

                    stats.sprites += 1;
                    // 0xFF means "whatever the tile says"; anything else names
                    // a bank and overrides it.
                    let bank = if bank == 0xFF { vram.default_bank(tile) } else { bank & 0x1f };
                    // A sprite takes the registers standing when the beam
                    // reaches its first scanline — one sprite cannot straddle
                    // two colourways.
                    let state = self.copper.banks_at(y.max(0) as u16);
                    fb.blit(slots, vram.tile_size(), x as i32, y as i32, flip_x, flip_y, bank, state, blend);
                }

                Command::SprS { fill, x, y, size, phase, blend, bend } => {
                    if stats.sprites >= MAX_SPRITES {
                        stats.sprites_dropped += 1;
                        continue;
                    }

                    stats.sprites += 1;
                    // A bent sprite's x,y are WORLD pixels; the anchor comes
                    // back through the bend's inverse to land on the screen.
                    // The art itself stays screen-aligned — the law of
                    // memory holds for the raster path either way.
                    let (x, y) = if bend == 0 {
                        (i32::from(x), i32::from(y))
                    } else {
                        self.unbend(bend, i32::from(x), i32::from(y))
                    };
                    // The sprite's own frame: the program spans 0..1 across its
                    // size, so `rad` is a disc at its centre — and its own
                    // clock: phase offsets t, so two explosions born apart
                    // burn apart. Nothing here was ever stored.
                    let t = (self.seq as i32)
                        .wrapping_add(i32::from(phase))
                        .wrapping_mul(1092);
                    let side = (size as usize).clamp(4, 64);
                    let bank = ((fill >> 5) & 0x1f) as u8;
                    let state = self.copper.banks_at(y.max(0) as u16);

                    let Some(pixels) = vram.sprite_pixels(fill, side, t) else {
                        continue;
                    };

                    fb.blit(pixels, side, x, y, false, false, bank, state, blend);
                }

                Command::Rect { x, y, w, h, color, filled } => {
                    fb.rect(x as i32, y as i32, w, h, color, filled);
                }

                Command::Line { x1, y1, x2, y2, color } => {
                    fb.line(x1 as i32, y1 as i32, x2 as i32, y2 as i32, color);
                }

                Command::Circ { x, y, r, color, filled } => {
                    fb.circle(x as i32, y as i32, r, color, filled);
                }

                Command::Print { x, y, color, text, small } => {
                    if small {
                        fb.print_small(text, x as i32, y as i32, color);
                    } else {
                        fb.print(text, x as i32, y as i32, color);
                    }
                }

                other => self.fold_audio(other),
            }
        }

        stats.desynced = decoder.desynced();
        stats
    }

    /// Draw one tile layer, band by band.
    fn draw_layer(&mut self, fb: &mut Framebuffer, vram: &mut Vram, layer: usize, base: (i16, i16)) {
        // The raster fallback sees the bend's integer offset only; scale and
        // angle live on the host pass, where the fields are. Stored tiles
        // under a bent camera stay exact regardless.
        let bend = self.bends[usize::from(vram.layer_meta(layer).bend & 7)];
        let base = (
            base.0.wrapping_add((bend[0] >> 16) as i16),
            base.1.wrapping_add((bend[1] >> 16) as i16),
        );
        if layer >= vram.layer_count() || vram.map_width() == 0 || vram.map_height() == 0 {
            return;
        }

        // When the host paints a surface layer, the raster must still honour
        // what painting it would have done: a full-bleed opaque surface
        // overwrites every pixel, so everything beneath it is discarded.
        // Without this, a cart whose base layer is a surface never clears,
        // and every sprite ever drawn survives as a permanent smear.
        {
            let meta = vram.layer_meta(layer);

            if fb.gpu_underlay
                && meta.kind == LayerKind::Surface
                && meta.mask_layer.is_none()
                && self.layer_blend[layer] == Blend::Opaque
            {
                let base = fb.cleared_to();
                fb.clear(base);
                return;
            }
        }

        let banded = self.copper.is_banded();
        let splits = self.copper.splits();

        for index in 0..splits.len() {
            let top = splits[index] as i32;
            let bottom =
                if index + 1 < splits.len() { splits[index + 1] as i32 } else { HEIGHT as i32 };

            if bottom <= top {
                continue;
            }

            let (sx, sy) = self.copper.scroll_at(layer, top as u16, base);
            let (sx, sy) = (sx as i32, sy as i32);
            let state = self.copper.banks_at(top as u16);

            if banded {
                fb.set_clip(top as usize, bottom as usize);
            }

            // Sixty frames to the second, in Q16.16 seconds. Time is the third
            // coordinate: an animated surface is the domain moving, and it is
            // recomputed every frame because computing is what this machine is.
            let t = (self.seq as i32).wrapping_mul(1092);

            // Only the cells the band can actually show. Per-line scroll
            // multiplies the number of layer passes, so drawing off-screen
            // columns stops being free.
            let ts = vram.tile_size() as i32;
            let first_row = (top + sy).div_euclid(ts);
            let last_row = (bottom - 1 + sy).div_euclid(ts);
            let first_col = sx.div_euclid(ts);
            let last_col = (sx + WIDTH as i32 - 1).div_euclid(ts);

            let meta = vram.layer_meta(layer);

            // A region layer is the world's logical truth, not a picture —
            // and when the host renders surface layers itself, the raster
            // leaves them to it entirely.
            if meta.kind == LayerKind::Region || (fb.gpu_underlay && meta.kind == LayerKind::Surface) {
                continue;
            }

            for cell_y in first_row..=last_row {
                for cell_x in first_col..=last_col {
                    // A surface layer has no map: every cell IS the fill,
                    // bounded only by its mask. A tile layer reads its map.
                    let tile = match meta.kind {
                        LayerKind::Surface => meta.fill,
                        _ => vram.cell(layer, cell_x, cell_y),
                    };

                    if tile == EMPTY_TILE {
                        continue;
                    }

                    let bank = vram.cell_bank(tile);
                    let size = vram.tile_size();

                    let Some(slots) = vram.cell_pixels(tile, cell_x, cell_y, t) else {
                        continue;
                    };

                    if meta.kind == LayerKind::Surface && meta.mask_layer.is_some() {
                        // Carve the mask into the woven tile: outside pixels go
                        // to slot zero, which the blitter already treats as
                        // "no pixel". One mechanism for every transparency.
                        let mut masked = [0u8; 256];
                        masked[..slots.len()].copy_from_slice(slots);

                        for py in 0..size as i32 {
                            for px in 0..size as i32 {
                                if !vram.mask_covers(&meta, cell_x * ts + px, cell_y * ts + py) {
                                    masked[(py * size as i32 + px) as usize] = 0;
                                }
                            }
                        }

                        fb.blit(
                            &masked[..size * size],
                            size,
                            cell_x * ts - sx,
                            cell_y * ts - sy,
                            false,
                            false,
                            bank,
                            state,
                            self.layer_blend[layer],
                        );
                        continue;
                    }

                    fb.blit(
                        slots,
                        size,
                        cell_x * ts - sx,
                        cell_y * ts - sy,
                        false,
                        false,
                        bank,
                        state,
                        self.layer_blend[layer],
                    );
                }
            }
        }

        if banded {
            fb.clear_clip();
        }
    }

    /// Fold one audio command into this frame's register file.
    fn fold_audio(&mut self, command: Command<'_>) {
        match command {
            Command::Vox(LegacyVox { voice, vol, freq_q, wave, shape, ad, sr }) => {
                if let Some(regs) = self.voice(voice) {
                    regs.gate = true;
                    regs.vol = vol;
                    regs.freq_q = freq_q;
                    regs.wave = wave;
                    regs.shape = shape;
                    regs.ad = ad;
                    regs.sr = sr;
                }
            }

            Command::Vox2 { voice, vol, freq_q, wave, shape, flags, ad, sr, detune } => {
                if let Some(regs) = self.voice(voice) {
                    regs.gate = true;
                    regs.vol = vol;
                    regs.freq_q = freq_q;
                    regs.wave = wave;
                    regs.shape = shape;
                    regs.flags = flags;
                    regs.ad = ad;
                    regs.sr = sr;
                    regs.detune = detune;
                }
            }

            Command::VoxVoiceFilt { voice, cutoff_q, resonance, mode } => {
                if let Some(regs) = self.voice(voice) {
                    regs.own_cutoff_q = cutoff_q;
                    regs.own_resonance = resonance;
                    regs.own_mode = mode;
                }
            }

            // The channel strip is its own register file: a voice keeps its
            // place on the board whether or not it sounded this frame.
            Command::VoxSend { voice, pan, level, filter, reverb, chorus } => {
                if voice == SPEECH_VOICE {
                    self.audio.speech.pan = pan;
                    self.audio.speech.level = level;
                    self.audio.speech.reverb_send = reverb;
                    self.audio.speech.chorus_send = chorus;
                } else if let Some(regs) = self.voice(voice) {
                    regs.pan = pan;
                    regs.level = level;
                    regs.filter_send = filter;
                    regs.reverb_send = reverb;
                    regs.chorus_send = chorus;
                }
            }

            Command::VoxFilt { cutoff_hz, resonance, mode, routing } => {
                self.audio.filter = Some(crate::vox::regs::FilterRegs {
                    cutoff_hz,
                    resonance,
                    mode,
                    wet: routing,
                });
            }

            Command::VoxReverb { program, wet } => {
                let mut block = [0u8; crate::vox::efx::REVERB_BYTES];
                let take = program.len().min(block.len());
                block[..take].copy_from_slice(&program[..take]);
                self.audio.efx.reverb = Some(block);
                self.audio.efx.reverb_wet = wet;
            }

            Command::VoxChorus { program, wet } => {
                let mut block = [0u8; crate::vox::efx::CHORUS_BYTES];
                let take = program.len().min(block.len());
                block[..take].copy_from_slice(&program[..take]);
                self.audio.efx.chorus = Some(block);
                self.audio.efx.chorus_wet = wet;
            }

            _ => {}
        }
    }

    fn voice(&mut self, voice: u8) -> Option<&mut VoiceRegs> {
        if voice as usize >= VOICES {
            return None;
        }

        Some(&mut self.audio.voices[voice as usize])
    }
}

impl Default for Executor {
    fn default() -> Self {
        Self::new()
    }
}

#[cfg(test)]
mod tests {
    use crate::iris::command;
    use crate::iris::raster;
    use alloc::vec;
        use super::*;
        use crate::iris::blend::Palette;

    fn at(fb: &Framebuffer, x: usize, y: usize) -> u8 {
        fb.pixels()[y * WIDTH + x]
    }

    /// A cart with four solid 2x2 tiles and one two-layer map.
    fn vram() -> Vram {
        let mut vram = Vram::new(2, 4, 3, 2);
        let mut pixels = Vec::new();

        for slot in 0..4u8 {
            pixels.extend([slot; 4]);
        }

        vram.load_tiles(&pixels, &[0, 0, 0, 0]);
        vram
    }

    /// Bank 0 with every slot a distinct master index.
    fn banks() -> Banks {
        let mut banks = Banks::new();
        banks.set_bank(0, &[0, 11, 22, 33, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        banks
    }

    fn sprite(tile: u16, x: i16, y: i16) -> Vec<u8> {
        let mut bytes = vec![0x10];
        bytes.extend(tile.to_le_bytes());
        bytes.extend(x.to_le_bytes());
        bytes.extend(y.to_le_bytes());
        bytes.extend([0x00, 0xFF]);
        bytes
    }

    #[test]
    fn a_sprite_lands_where_it_was_asked_for() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        let stats = exec.raster(&sprite(1, 10, 20), &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(stats.sprites, 1);
        assert_eq!(at(&fb, 10, 20), 11, "slot 1 did not resolve through bank 0");
        assert_eq!(at(&fb, 11, 21), 11);
        assert_eq!(at(&fb, 12, 20), 0, "the sprite is wider than its tile");
    }

    #[test]
    fn an_additive_sprite_lights_what_is_under_it() {
        let mut exec = Executor::new();
        let mut vram = vram();
        let mut banks = banks();
        let mut fb = Framebuffer::new();
        let palette = Palette::new();

        // Bank 0 slot 1 is master colour 11; lay it down, then add it to
        // itself and the result must be brighter than either.
        let mut stream = sprite(1, 0, 0);
        let mut lit = sprite(1, 0, 0);
        // Blend rides bits two and three of the sprite's flag byte.
        lit[7] |= 1 << 2;
        stream.extend(lit);

        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        let mut rgba = vec![0u8; WIDTH * HEIGHT * 4];
        fb.to_rgba(&palette, &mut rgba);
        let lit_sum: u16 = rgba[..3].iter().map(|c| *c as u16).sum();
        let plain: u16 = raster::color(banks.resolve(0, 1)).iter().map(|c| *c as u16).sum();

        assert!(lit_sum > plain, "adding a sprite to itself did not brighten: {lit_sum} vs {plain}");
    }

    #[test]
    fn a_sprite_with_no_blend_bits_is_untouched() {
        let mut exec = Executor::new();
        let mut vram = vram();
        let mut banks = banks();
        let mut fb = Framebuffer::new();

        exec.raster(&sprite(1, 0, 0), &mut vram, &mut banks, &mut fb, 0);

        // The whole point of tagging blended pixels: an ordinary picture never
        // meets the snap and comes out exactly as it always did.
        assert_eq!(at(&fb, 0, 0), banks.resolve(0, 1));
    }

    #[test]
    fn slot_zero_stays_transparent() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        // Tile 0 is all slot 0. Over a cleared screen it must leave no mark.
        let mut stream = vec![0x01, 0x07];
        stream.extend(sprite(0, 4, 4));
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(at(&fb, 4, 4), 7, "slot 0 painted over the background");
    }

    #[test]
    fn a_gpu_drawn_opaque_surface_still_erases_what_it_covers() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        fb.gpu_underlay = true;

        // Frame one: a sprite lands.
        exec.raster(&sprite(1, 10, 20), &mut vram, &mut banks, &mut fb, 0);
        assert_eq!(at(&fb, 10, 20), 11);

        // Frame two: a full-bleed opaque surface layer under new sprites. The
        // host paints the surface itself, but the raster must still discard
        // everything the surface would have overwritten — otherwise frame
        // one's sprite survives forever as a smear.
        let mut stream = vec![command::op::LAYER_META, 8, 0, 1, 5, 0, 0xFF, 0, 0, 0];
        stream.extend([command::op::LAYER, 0]);
        stream.extend(0i16.to_le_bytes());
        stream.extend(0i16.to_le_bytes());
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 1);

        assert_eq!(at(&fb, 10, 20), 0, "last frame's sprite survived the surface layer");

        let palette = Palette::new();
        let mut rgba = vec![0u8; WIDTH * HEIGHT * 4];
        fb.to_rgba(&palette, &mut rgba);
        assert_eq!(rgba[(20 * WIDTH + 10) * 4 + 3], 0, "stale pixel still opaque over the underlay");
    }

    #[test]
    fn the_sprite_budget_runs_out() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        let mut stream = Vec::new();

        for index in 0..MAX_SPRITES + 5 {
            stream.extend(sprite(1, (index as i16 % 190) * 2, 0));
        }

        let stats = exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(stats.sprites, MAX_SPRITES);
        assert_eq!(stats.sprites_dropped, 5, "the 129th sprite was drawn");
    }

    #[test]
    fn a_layer_tiles_the_screen() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        vram.load_layer(0, &[1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3]);

        // LAYER 0, no scroll.
        exec.raster(&[0x04, 0x00, 0, 0, 0, 0], &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(at(&fb, 0, 0), 11);
        assert_eq!(at(&fb, 0, 2), 22, "the second map row is not the second tile row");
        assert_eq!(at(&fb, 0, 4), 33);
        // The plane repeats, so the whole screen is covered by a 4x3 map.
        assert_eq!(at(&fb, 0, 6), 11, "the map did not wrap vertically");
        assert_eq!(at(&fb, WIDTH - 1, HEIGHT - 1), at(&fb, (WIDTH - 1) % 8, (HEIGHT - 1) % 6));
    }

    #[test]
    fn a_layer_scrolls() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        vram.load_layer(0, &[1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3]);

        let mut stream = vec![0x04, 0x00];
        stream.extend(0i16.to_le_bytes());
        stream.extend(2i16.to_le_bytes());
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        // Scrolling down by one tile brings the second map row to the top.
        assert_eq!(at(&fb, 0, 0), 22);
    }

    #[test]
    fn a_negative_scroll_does_not_tear_a_hole() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        vram.load_layer(0, &[1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3]);

        // The classic sign bug: a truncating divide leaves row -1 unfilled and
        // the top scanline of the screen empty.
        let mut stream = vec![0x04, 0x00];
        stream.extend((-3i16).to_le_bytes());
        stream.extend((-3i16).to_le_bytes());
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        for x in 0..WIDTH {
            assert_ne!(at(&fb, x, 0), 0, "column {x} of the top scanline was never written");
        }
    }

    #[test]
    fn the_copper_recolours_below_its_line_and_not_above() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        vram.load_layer(0, &[1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]);

        // COPPER_PAL at line 100, bank 0 slot 1 -> 44, then draw the layer.
        let mut stream = vec![0x06, 100, 0x00];
        stream.extend([44u8; 16]);
        stream.extend([0x04, 0x00, 0, 0, 0, 0]);
        let stats = exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(stats.bands, 2);
        assert_eq!(at(&fb, 0, 99), 11, "the copper write ran early");
        assert_eq!(at(&fb, 0, 100), 44, "the copper write did not take effect");
        assert_eq!(at(&fb, 0, HEIGHT - 1), 44);
    }

    #[test]
    fn a_band_writes_only_its_own_scanlines() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        // A 2px tile grid against a split at 101 — an odd line, so the band
        // boundary falls inside a tile row and the clip is what keeps the
        // recoloured tile from painting the scanline above it.
        vram.load_layer(0, &[1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]);

        let mut stream = vec![0x06, 101, 0x00];
        stream.extend([44u8; 16]);
        stream.extend([0x04, 0x00, 0, 0, 0, 0]);
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(at(&fb, 0, 100), 11, "the lower band bled up into the upper one");
        assert_eq!(at(&fb, 0, 101), 44);
    }

    #[test]
    fn the_copper_can_scroll_a_layer_mid_screen() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        vram.load_layer(0, &[1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3]);

        // COPPER_SCROLL at line 108: layer 0 to y = 2.
        let mut stream = vec![0x07, 108, 0x00];
        stream.extend(0i16.to_le_bytes());
        stream.extend(2i16.to_le_bytes());
        stream.extend([0x04, 0x00, 0, 0, 0, 0]);
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        // Line 108 is a multiple of 6, so the unscrolled map starts a fresh
        // repeat there; the scrolled one starts one tile row in.
        assert_eq!(at(&fb, 0, 108), 22, "the mid-screen scroll did not take");
        assert_eq!(at(&fb, 0, 107), 33, "the scroll ran early");
    }

    #[test]
    fn the_clip_is_released_after_a_banded_layer() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        vram.load_layer(0, &[1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]);

        // A layer inside a banded frame, then a sprite above the last band. A
        // clip left standing would swallow it.
        let mut stream = vec![0x06, 200, 0x00];
        stream.extend([44u8; 16]);
        stream.extend([0x04, 0x00, 0, 0, 0, 0]);
        stream.extend(sprite(2, 300, 10));
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(at(&fb, 300, 10), 22, "the sprite was clipped to the last copper band");
    }

    #[test]
    fn text_lands_at_fixed_pitch() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        // PRINT at (0,0), colour 5, "II" — the glyph's top row is all five
        // columns lit, so the cell pitch is directly measurable.
        let mut stream = vec![0x30, 0, 0, 0, 0, 5, 2];
        stream.extend(b"II");
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(at(&fb, 0, 0), 5);
        assert_eq!(at(&fb, 4, 0), 5);
        assert_eq!(at(&fb, 5, 0), 0, "the glyph is wider than five columns");
        assert_eq!(at(&fb, 6, 0), 5, "the second cell is not six pixels along");
    }

    #[test]
    fn an_unknown_character_keeps_its_place() {
        let (mut exec, mut fb) = (Executor::new(), Framebuffer::new());
        let (mut vram, mut banks) = (vram(), banks());
        let mut stream = vec![0x30, 0, 0, 0, 0, 5, 3];
        stream.extend(b"I~I");
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        // The tilde draws nothing but still takes its cell, so the third
        // character stays where the cart put it.
        assert_eq!(at(&fb, 6, 0), 0);
        assert_eq!(at(&fb, 12, 0), 5, "the line reflowed around a missing glyph");
    }

    #[test]
    fn a_vox_write_gates_its_voice_and_nothing_else() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        // VOX2 voice 1: vol 200, 1760 quarter-hertz, saw, no shape, no flags.
        let mut stream = vec![0x51, 0x01, 200];
        stream.extend(1760u16.to_le_bytes());
        stream.extend([0x04, 0x00, 0x00, 0x28, 0xA4, 0x00]);
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 7);

        let audio = exec.audio();
        assert_eq!(audio.seq, 7);
        assert!(audio.voices[1].gate);
        assert_eq!(audio.voices[1].freq_q, 1760);
        assert_eq!(audio.voices[1].sr, 0xA4);
        // Immediate mode: every voice the frame did not name is gated off.
        assert!(!audio.voices[0].gate);
        assert!(!audio.voices[4].gate);
    }

    #[test]
    fn a_legacy_write_keeps_the_old_envelope() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        // VOX channel 2, param 0, 440 Hz, volume 180.
        let mut stream = vec![0x50, 0x02, 0x00];
        stream.extend(440u16.to_le_bytes());
        stream.push(180);
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        let voice = exec.audio().voices[2];
        assert!(voice.gate);
        assert_eq!(voice.freq_q, 1760, "legacy pitch is hertz, the register is quarter-hertz");
        // Instant on, full sustain, quick release. A sustain of zero here would
        // kill every note every pre-VOX2 cart plays, on the frame it starts.
        assert_eq!(voice.ad, 0x00);
        assert_eq!(voice.sr, 0xF1);
        assert!(voice.sustain() > 0, "the legacy envelope has no sustain");
    }

    #[test]
    fn the_channel_strip_survives_a_silent_voice() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        // VOXSEND voice 3 alone: pan hard left, fader 100, sends trimmed.
        exec.raster(&[0x53, 0x03, 0x00, 100, 200, 50, 25], &mut vram, &mut banks, &mut fb, 0);

        let voice = exec.audio().voices[3];
        assert!(!voice.gate, "a channel strip is not a note");
        assert_eq!(voice.pan, 0);
        assert_eq!(voice.level, 100);
        assert_eq!(voice.reverb_send, 50);
    }

    #[test]
    fn voice_five_is_the_narrator() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        exec.raster(&[0x53, 0x05, 0x20, 90, 200, 60, 30], &mut vram, &mut banks, &mut fb, 0);

        let speech = exec.audio().speech;
        assert_eq!(speech.pan, 0x20);
        assert_eq!(speech.level, 90);
        assert_eq!(speech.reverb_send, 60);
        assert_eq!(speech.chorus_send, 30);
    }

    #[test]
    fn an_unwritten_narrator_is_wide_open() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        exec.raster(&[0x01, 0x00], &mut vram, &mut banks, &mut fb, 0);

        let speech = exec.audio().speech;
        // A cart that turns the board on but never writes the speech strip
        // still hears the narrator through it, as it always has.
        assert_eq!(speech.reverb_send, 255);
        assert_eq!(speech.level, 255);
        assert_eq!(speech.pan, 128);
    }

    #[test]
    fn the_board_holds_its_program_and_gates_its_send() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        let mut stream = vec![0x54, 200];
        stream.extend([9u8; crate::vox::efx::REVERB_BYTES]);
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(exec.audio().efx.reverb_wet, 200);
        assert!(exec.audio().efx.reverb.is_some());

        // A frame that does not mention the board closes the gate but must not
        // re-tune the tank — that is the documented exception to immediate mode.
        exec.raster(&[0x01, 0x00], &mut vram, &mut banks, &mut fb, 1);
        assert_eq!(exec.audio().efx.reverb, None);
        assert_eq!(exec.audio().efx.reverb_wet, 0);
    }

    #[test]
    fn drawing_and_sound_ride_the_same_frame() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        let mut stream = vec![0x01, 0x03];
        stream.extend(sprite(1, 8, 8));
        stream.extend([0x51, 0x00, 255]);
        stream.extend(880u16.to_le_bytes());
        stream.extend([0x01, 0x80, 0x00, 0x00, 0xF0, 0x00]);
        let stats = exec.raster(&stream, &mut vram, &mut banks, &mut fb, 3);

        assert_eq!(stats.sprites, 1);
        assert_eq!(at(&fb, 8, 8), 11);
        assert!(exec.audio().voices[0].gate);
        assert!(!stats.desynced);
    }

    #[test]
    fn a_truncated_frame_keeps_what_it_managed_to_read() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        let mut stream = vec![0x01, 0x03];
        stream.extend(sprite(1, 8, 8));
        // Half a sprite. Losing the tail of a datagram is a normal event.
        stream.extend([0x10, 0x01, 0x00]);
        let stats = exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);

        assert_eq!(stats.sprites, 1, "the whole frame was thrown away over a torn tail");
        assert_eq!(at(&fb, 8, 8), 11);
    }

    #[test]
    fn a_frame_starts_from_silence_not_from_the_last_one() {
        let mut exec = Executor::new();
        let (mut vram, mut banks, mut fb) = (vram(), banks(), Framebuffer::new());
        let mut stream = vec![0x51, 0x00, 255];
        stream.extend(440u16.to_le_bytes());
        stream.extend([0x01, 0x80, 0x00, 0x00, 0xF0, 0x00]);
        exec.raster(&stream, &mut vram, &mut banks, &mut fb, 0);
        assert!(exec.audio().voices[0].gate);

        exec.raster(&[0x01, 0x00], &mut vram, &mut banks, &mut fb, 1);
        assert!(!exec.audio().voices[0].gate, "the voice never released");
    }
}
