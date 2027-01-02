//! The framebuffer: 384x216 palette indices, and the primitives that write it.
//!
//! This is a **rewrite, not a port**. The prototype drew through Canvas 2D and
//! kept a cache of one small `<canvas>` per tile per palette colourway, because
//! Canvas cannot blit indexed pixels — a cache that existed only to work around
//! the API, had to be cleared whenever it reached four thousand entries, and
//! quietly re-rendered every tile on any cart that cycled its palette. A
//! software rasteriser writing palette indices needs none of it.
//!
//! The framebuffer holds **master palette indices**, not colour. A pixel is
//! resolved through the bank registers as it is written, because the copper can
//! change those registers part-way down the screen and a pixel written above
//! the split must keep the colour it had. Converting to RGBA happens once, at
//! the very end, on the way to the host.

use alloc::vec;
use alloc::vec::Vec;

use crate::iris::blend::{Mode, Palette};
use crate::iris::font;
use crate::spec::{HEIGHT, WIDTH};

/// The master palette: row-major 8x8 — neutrals, earth, then hue ramps.
///
/// This is the model number. Carts cannot change it, only pick from it. The
/// darkest colour on the console is a blue-slate and never black, which is the
/// daylight rule.
///
/// Each family sits in the lightness band where ITS hue can hold the most
/// colour rather than in one band shared by all eight: sRGB carries the most
/// chroma for yellow-green up near L* 0.93 and for red down at 0.65, and a
/// single band either bleaches the reds or turns the yellows to mud.
pub const PALETTE: [[u8; 3]; 128] = [
    [0xFF, 0xFF, 0xFF], [0xEA, 0xAD, 0xED], [0x9B, 0xAB, 0xB2], [0x96, 0x6C, 0x6C],
    [0x69, 0x4F, 0x62], [0x62, 0x55, 0x65], [0x3E, 0x35, 0x46], [0x2E, 0x22, 0x2F],
    [0xED, 0x80, 0x99], [0xE6, 0x90, 0x4E], [0xA2, 0x4B, 0x6F], [0x75, 0x3C, 0x54],
    [0x4C, 0x3E, 0x24], [0x9E, 0x45, 0x39], [0xCD, 0x68, 0x3D], [0xF5, 0x7D, 0x4A],
    [0xF6, 0x81, 0x81], [0xEA, 0x4F, 0x36], [0xE8, 0x3B, 0x3B], [0xAE, 0x23, 0x34],
    [0x7A, 0x30, 0x45], [0x6E, 0x27, 0x27], [0xF0, 0x4F, 0x78], [0xC3, 0x24, 0x54],
    [0xFD, 0xCB, 0xB0], [0xFB, 0xB9, 0x54], [0xFB, 0x6B, 0x1D], [0xB3, 0x38, 0x31],
    [0x67, 0x66, 0x33], [0xF7, 0x96, 0x17], [0xF9, 0xC2, 0x2B], [0xFC, 0xA7, 0x90],
    [0xFB, 0xFF, 0x86], [0xCD, 0xDF, 0x6C], [0xAB, 0x94, 0x7A], [0x92, 0xA9, 0x84],
    [0xA2, 0xA9, 0x47], [0x16, 0x5A, 0x4C], [0x91, 0xDB, 0x69], [0xD5, 0xE0, 0x4B],
    [0xC7, 0xDC, 0xD0], [0xB2, 0xBA, 0x90], [0x0E, 0xAF, 0x9B], [0x1E, 0xBC, 0x73],
    [0x23, 0x90, 0x63], [0x54, 0x7E, 0x64], [0x30, 0xE1, 0xB9], [0x8F, 0xF8, 0xE2],
    [0x8F, 0xD3, 0xFF], [0x37, 0x4E, 0x4A], [0x0B, 0x8A, 0x8F], [0x0B, 0x5E, 0x65],
    [0x31, 0x36, 0x38], [0x32, 0x33, 0x53], [0x4D, 0x65, 0xB4], [0x4D, 0x9B, 0xE6],
    [0x7F, 0x70, 0x8A], [0xA8, 0x84, 0xF3], [0x6B, 0x3E, 0x75], [0x48, 0x4A, 0x77],
    [0x45, 0x29, 0x3F], [0x83, 0x1C, 0x5D], [0x90, 0x5E, 0xA9], [0xCF, 0x65, 0x7F],
    // 64..127: the shadow half — chosen, not derived. index | 0x40 lands here.
    [0xA8, 0xA8, 0xA8], [0x9C, 0x6A, 0xA9], [0x5F, 0x6E, 0x78], [0x65, 0x3F, 0x48],
    [0x43, 0x2D, 0x42], [0x3D, 0x32, 0x43], [0x24, 0x1C, 0x2E], [0x1A, 0x0F, 0x1D],
    [0xA3, 0x45, 0x70], [0xA9, 0x4B, 0x32], [0x6D, 0x22, 0x51], [0x4D, 0x1C, 0x3B],
    [0x36, 0x1F, 0x0D], [0x6F, 0x19, 0x2B], [0x94, 0x2E, 0x2D], [0xB2, 0x39, 0x39],
    [0xAD, 0x43, 0x5F], [0xA7, 0x00, 0x34], [0x9E, 0x00, 0x3C], [0x72, 0x00, 0x30],
    [0x52, 0x0F, 0x32], [0x4B, 0x05, 0x1D], [0xA7, 0x07, 0x5F], [0x7F, 0x00, 0x45],
    [0xB2, 0x7D, 0x73], [0xBF, 0x66, 0x27], [0xB8, 0x1E, 0x25], [0x7D, 0x00, 0x2B],
    [0x51, 0x38, 0x03], [0xBB, 0x48, 0x04], [0xBE, 0x6D, 0x05], [0xB2, 0x61, 0x63],
    [0x71, 0xB6, 0x5E], [0x4D, 0x9F, 0x51], [0x78, 0x59, 0x4A], [0x48, 0x72, 0x5A],
    [0x3B, 0x78, 0x33], [0x00, 0x36, 0x36], [0x03, 0x96, 0x63], [0x47, 0xA2, 0x3D],
    [0x78, 0x92, 0x8D], [0x60, 0x7E, 0x5F], [0x05, 0x6F, 0x72], [0x06, 0x77, 0x66],
    [0x03, 0x5A, 0x50], [0x18, 0x53, 0x48], [0x0A, 0x91, 0x8D], [0x2D, 0xA6, 0xA8],
    [0x52, 0x88, 0xB7], [0x16, 0x30, 0x31], [0x00, 0x56, 0x64], [0x01, 0x38, 0x45],
    [0x1A, 0x1E, 0x21], [0x1C, 0x1A, 0x39], [0x2D, 0x39, 0x84], [0x25, 0x5F, 0xA9],
    [0x51, 0x44, 0x5E], [0x6E, 0x4B, 0xB2], [0x45, 0x1E, 0x54], [0x2A, 0x29, 0x54],
    [0x2A, 0x12, 0x2A], [0x54, 0x00, 0x45], [0x5E, 0x33, 0x7A], [0x8E, 0x32, 0x5E],
];

/// The bit that takes a colour at half brightness.
pub const HALF_BRITE: u8 = 0x40;

/// The same instruction, in a TILE PIXEL rather than a colour: bit four asks
/// for that slot's colour halved. Shifting it up two lands it on [`HALF_BRITE`].
///
/// Fifteen slots therefore carry thirty colours — fifteen hues and their own
/// shadows. The per-tile discipline that gives this console its look is a limit
/// on HUES, and a colour beside its own half is still one hue.
pub const PIXEL_HALF_BRITE: u8 = 0x10;

/// Every colour the chip can put on screen: the palette, and the palette again
/// at half brightness.
pub const MASTER_COLORS: usize = 128;

/// Palette banks. Thirty-two banks of sixteen slots is 512 bytes of palette RAM.
///
/// Slot 0 of every bank is transparent in tile and sprite data, which is why a
/// bank only ever supplies fifteen usable colours — that is the discipline the
/// console's look rests on. The bank COUNT is only a working set, and generated
/// art arrives one palette per sheet, so it has to scale with how many sheets a
/// game has rather than with how it looks.
pub const BANKS: usize = 32;

/// Master index of a bank slot, as stored: six bits of colour and the
/// half-brite bit.
const COLOR_MASK: u8 = 0x7f;

/// Palette RAM: [`BANKS`] banks of sixteen slots, each holding a master index.
#[derive(Clone, Copy, Debug)]
pub struct Banks {
    slots: [u8; BANKS * 16],
}

impl Banks {
    /// All banks pointing at index 0.
    pub fn new() -> Self {
        Self { slots: [0; BANKS * 16] }
    }

    /// The live registers, for a host reading them per frame.
    pub fn registers(&self) -> &[u8] {
        &self.slots
    }

    /// Seed from a cart's bank block, taking as much as it supplies.
    pub fn load(&mut self, bytes: &[u8]) {
        let take = bytes.len().min(self.slots.len());
        self.slots[..take].copy_from_slice(&bytes[..take]);
    }

    /// Write one bank's sixteen slots.
    pub fn set_bank(&mut self, bank: u8, colors: &[u8]) {
        let base = (bank as usize % BANKS) * 16;

        for (slot, byte) in colors.iter().take(16).enumerate() {
            self.slots[base + slot] = byte & COLOR_MASK;
        }
    }

    /// Resolve a bank slot to a master palette index.
    #[inline]
    pub fn resolve(&self, bank: u8, slot: u8) -> u8 {
        self.slots[(bank as usize % BANKS) * 16 + (slot as usize & 0x0f)] & COLOR_MASK
    }
}

/// The screen colour of a master index, half-brite bit included.
///
/// Halving is a shift per channel, which is what the hardware this borrows the
/// idea from did. It also means the second sixty-four cost nothing to author
/// and every colour has a shadow in its own hue — which is what tile art wants,
/// and what a hand-picked second sixty-four would spend its entries failing to
/// provide.
#[inline]
pub fn color(index: u8) -> [u8; 3] {
    // One flat table. The old half-brite bit selects the shadow half, which is
    // a CHOSEN colour now, not a halving — nothing is derived at runtime.
    PALETTE[(index & 0x7f) as usize]
}

impl Default for Banks {
    fn default() -> Self {
        Self::new()
    }
}

/// The index a pixel carries when it is the result of a blend and its exact
/// colour lives in the colour plane instead.
pub const BLENDED: u8 = 0xFF;

/// The visible raster: one master palette index per pixel, and a true-colour
/// plane for the pixels that are a COMBINATION of two.
///
/// Unblended pixels keep their index and never go near the snap, so an ordinary
/// picture comes out exactly as it was written. Blended ones composite in full
/// RGB and meet the palette once, at the glass — which is what makes stacking
/// linear instead of compounding error through the palette on every operation.
///
/// The colour plane is a quarter-megabyte of working store, which is the
/// resource this machine made cheap. Nothing about it reaches the wire.
pub struct Framebuffer {
    pixels: [u8; WIDTH * HEIGHT],
    color: Vec<[u8; 3]>,
    /// True where anything has been WRITTEN since the clear. When the host
    /// renders surface layers itself, unwritten pixels leave the raster with
    /// alpha zero so the host's underlay shows through — the clear colour and
    /// the surface layers are the host's to paint.
    written: Vec<bool>,
    /// The colour the last clear filled with — the host's underlay base.
    cleared_to: u8,
    /// The host has taken the surface layers; tag unwritten pixels for it.
    pub gpu_underlay: bool,
    /// Rows outside this are not written. The copper clips bands to it.
    clip_top: usize,
    clip_bottom: usize,
}

impl Framebuffer {
    /// A cleared framebuffer.
    pub fn new() -> Self {
        Self {
            pixels: [0; WIDTH * HEIGHT],
            color: vec![[0, 0, 0]; WIDTH * HEIGHT],
            written: vec![false; WIDTH * HEIGHT],
            cleared_to: 0,
            gpu_underlay: false,
            clip_top: 0,
            clip_bottom: HEIGHT,
        }
    }

    /// What is already at a pixel, in full colour.
    #[inline]
    fn under(&self, at: usize) -> [u8; 3] {
        let index = self.pixels[at];

        if index == BLENDED {
            self.color[at]
        } else {
            color(index)
        }
    }

    /// Write one pixel through a blend mode.
    #[inline]
    pub fn plot_blend(&mut self, x: i32, y: i32, src: u8, mode: Mode) {
        if mode == Mode::Opaque {
            self.plot(x, y, src);
            return;
        }

        if x < 0 || y < 0 || x >= WIDTH as i32 || y >= HEIGHT as i32 {
            return;
        }

        let (x, y) = (x as usize, y as usize);

        if y < self.clip_top || y >= self.clip_bottom {
            return;
        }

        let at = y * WIDTH + x;
        self.color[at] = mode.apply(color(src & COLOR_MASK), self.under(at));
        self.pixels[at] = BLENDED;
        self.written[at] = true;
    }

    /// The raw indices, row-major.
    pub fn pixels(&self) -> &[u8] {
        &self.pixels
    }

    /// Restrict writes to a band of scanlines — what the copper clips to.
    pub fn set_clip(&mut self, top: usize, bottom: usize) {
        self.clip_top = top.min(HEIGHT);
        self.clip_bottom = bottom.min(HEIGHT);
    }

    /// Let writes reach the whole screen again.
    pub fn clear_clip(&mut self) {
        self.clip_top = 0;
        self.clip_bottom = HEIGHT;
    }

    /// Fill the whole screen, ignoring the clip. A clear is not a WRITE: the
    /// background is the underlay's to paint when the host draws it.
    pub fn clear(&mut self, color: u8) {
        self.pixels.fill(color & COLOR_MASK);
        self.written.fill(false);
        self.cleared_to = color & COLOR_MASK;
    }

    /// The colour of the last clear — what the host's underlay starts from.
    pub fn cleared_to(&self) -> u8 {
        self.cleared_to
    }

    /// Write one pixel, if it is on screen and inside the clip.
    #[inline]
    pub fn plot(&mut self, x: i32, y: i32, color: u8) {
        if x < 0 || y < 0 || x >= WIDTH as i32 || y >= HEIGHT as i32 {
            return;
        }

        let (x, y) = (x as usize, y as usize);

        if y < self.clip_top || y >= self.clip_bottom {
            return;
        }

        self.pixels[y * WIDTH + x] = color & COLOR_MASK;
        self.written[y * WIDTH + x] = true;
    }

    /// A horizontal run — the inner loop of every fill.
    #[inline]
    pub fn span(&mut self, x1: i32, x2: i32, y: i32, color: u8) {
        if y < 0 || y >= HEIGHT as i32 {
            return;
        }

        let row = y as usize;

        if row < self.clip_top || row >= self.clip_bottom {
            return;
        }

        let from = x1.max(0) as usize;
        let to = (x2.min(WIDTH as i32 - 1) + 1).max(0) as usize;

        if from >= to {
            return;
        }

        self.pixels[row * WIDTH + from..row * WIDTH + to].fill(color & COLOR_MASK);
        self.written[row * WIDTH + from..row * WIDTH + to].fill(true);
    }

    /// A rectangle, filled or outlined.
    pub fn rect(&mut self, x: i32, y: i32, w: u16, h: u16, color: u8, filled: bool) {
        if w == 0 || h == 0 {
            return;
        }

        let right = x + w as i32 - 1;
        let bottom = y + h as i32 - 1;

        if filled {
            for row in y..=bottom {
                self.span(x, right, row, color);
            }

            return;
        }

        self.span(x, right, y, color);
        self.span(x, right, bottom, color);

        for row in y..=bottom {
            self.plot(x, row, color);
            self.plot(right, row, color);
        }
    }

    /// A line, by Bresenham.
    pub fn line(&mut self, x1: i32, y1: i32, x2: i32, y2: i32, color: u8) {
        let dx = (x2 - x1).abs();
        let dy = -(y2 - y1).abs();
        let step_x = if x1 < x2 { 1 } else { -1 };
        let step_y = if y1 < y2 { 1 } else { -1 };
        let mut error = dx + dy;
        let (mut x, mut y) = (x1, y1);

        loop {
            self.plot(x, y, color);

            if x == x2 && y == y2 {
                return;
            }

            let doubled = error * 2;

            if doubled >= dy {
                // A line entirely off screen still has to terminate.
                if x == x2 {
                    return;
                }

                error += dy;
                x += step_x;
            }

            if doubled <= dx {
                if y == y2 {
                    return;
                }

                error += dx;
                y += step_y;
            }
        }
    }

    /// A circle, by the midpoint algorithm.
    pub fn circle(&mut self, cx: i32, cy: i32, r: u16, color: u8, filled: bool) {
        if r == 0 {
            self.plot(cx, cy, color);
            return;
        }

        let mut x = r as i32;
        let mut y = 0i32;
        let mut error = 1 - x;

        while x >= y {
            if filled {
                self.span(cx - x, cx + x, cy + y, color);
                self.span(cx - x, cx + x, cy - y, color);
                self.span(cx - y, cx + y, cy + x, color);
                self.span(cx - y, cx + y, cy - x, color);
            } else {
                for (px, py) in [
                    (cx + x, cy + y), (cx - x, cy + y), (cx + x, cy - y), (cx - x, cy - y),
                    (cx + y, cy + x), (cx - y, cy + x), (cx + y, cy - x), (cx - y, cy - x),
                ] {
                    self.plot(px, py, color);
                }
            }

            y += 1;

            if error < 0 {
                error += 2 * y + 1;
            } else {
                x -= 1;
                error += 2 * (y - x) + 1;
            }
        }
    }

    /// Blit one tile's 4-bit slots, resolving them through a palette bank.
    ///
    /// Slot 0 is transparent — that is what makes a sprite a sprite.
    #[allow(clippy::too_many_arguments)]
    pub fn blit(
        &mut self,
        slots: &[u8],
        size: usize,
        x: i32,
        y: i32,
        flip_x: bool,
        flip_y: bool,
        bank: u8,
        banks: &Banks,
        mode: Mode,
    ) {
        if size == 0 || slots.len() < size * size {
            return;
        }

        for row in 0..size {
            let src_row = if flip_y { size - 1 - row } else { row };

            for col in 0..size {
                let src_col = if flip_x { size - 1 - col } else { col };
                let pixel = slots[src_row * size + src_col];
                let slot = pixel & 0x0f;

                if slot == 0 {
                    continue;
                }

                // The fifth bit takes this slot's colour at half brightness, so
                // fifteen slots carry fifteen colours AND their fifteen
                // shadows. It costs nothing: a sheet already spends a whole
                // byte on a four-bit slot.
                let color = banks.resolve(bank, slot) | (pixel & PIXEL_HALF_BRITE) << 2;
                self.plot_blend(x + col as i32, y + row as i32, color, mode);
            }
        }
    }

    /// Draw text in the 5x7 face, at fixed pitch.
    ///
    /// `x` and `y` are the top left of the first cell. A character the ROM does
    /// not have leaves its cell blank rather than closing the gap, so a string
    /// with one odd character in it stays aligned with the ones around it.
    pub fn print(&mut self, text: &[u8], x: i32, y: i32, color: u8) {
        self.draw_text(text, x, y, color, false);
    }

    /// Draw text in the 3x5 face.
    pub fn print_small(&mut self, text: &[u8], x: i32, y: i32, color: u8) {
        self.draw_text(text, x, y, color, true);
    }

    fn draw_text(&mut self, text: &[u8], x: i32, y: i32, color: u8, small: bool) {
        let (cell, width) = if small {
            (font::TINY_CELL_WIDTH, font::TINY_GLYPH_WIDTH)
        } else {
            (font::CELL_WIDTH, font::GLYPH_WIDTH)
        };

        for (index, ch) in text.iter().enumerate() {
            let left = x + (index * cell) as i32;

            // Whole cells off either edge are the common case for a long
            // string, and skipping them beats clipping every pixel.
            if left + cell as i32 <= 0 || left >= WIDTH as i32 {
                continue;
            }

            let rows: &[u8] = if small {
                match font::tiny_glyph(*ch) {
                    Some(rows) => rows,
                    None => continue,
                }
            } else {
                match font::glyph(*ch) {
                    Some(rows) => rows,
                    None => continue,
                }
            };

            for (row, bits) in rows.iter().enumerate() {
                for col in 0..width {
                    if font::lit(*bits, col, width) {
                        self.plot(left + col as i32, y + row as i32, color);
                    }
                }
            }
        }
    }

    /// Convert to RGBA for the host. Four bytes per pixel, alpha always opaque.
    ///
    /// The one place colour exists. Everything upstream is an index, which is
    /// what lets the copper repaint a whole screen by rewriting sixteen bytes.
    pub fn to_rgba(&self, palette: &Palette, out: &mut [u8]) {
        let n = (out.len() / 4).min(self.pixels.len());

        for i in 0..n {
            let index = self.pixels[i];
            // Only a blended pixel meets the palette. An ordinary one keeps
            // the index it was written with, so a picture with no colour math
            // in it comes out bit for bit as it always did.
            let rgb = if index == BLENDED { color(palette.snap(self.color[i])) } else { color(index) };
            out[i * 4] = rgb[0];
            out[i * 4 + 1] = rgb[1];
            out[i * 4 + 2] = rgb[2];
            // With the host drawing the underlay, an untouched pixel is a
            // window onto it rather than the clear colour.
            out[i * 4 + 3] = if self.gpu_underlay && !self.written[i] { 0 } else { 255 };
        }
    }
}

impl Default for Framebuffer {
    fn default() -> Self {
        Self::new()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn at(fb: &Framebuffer, x: usize, y: usize) -> u8 {
        fb.pixels()[y * WIDTH + x]
    }

    fn lit(fb: &Framebuffer) -> usize {
        fb.pixels().iter().filter(|&&p| p != 0).count()
    }

    #[test]
    fn clear_fills_the_whole_screen() {
        let mut fb = Framebuffer::new();
        fb.clear(9);
        assert!(fb.pixels().iter().all(|&p| p == 9));
        assert_eq!(fb.pixels().len(), WIDTH * HEIGHT);
    }

    #[test]
    fn colour_is_seven_bits_everywhere() {
        // The palette IS the colour space. Anything wider must fold, not index
        // past the end of the table.
        let mut fb = Framebuffer::new();
        fb.clear(0xFF);
        assert_eq!(at(&fb, 0, 0), 127);

        fb.plot(5, 5, 0xC1);
        assert_eq!(at(&fb, 5, 5), 0x41);
    }

    #[test]
    fn the_half_brite_bit_reaches_the_framebuffer() {
        // It has to survive STORAGE, not just decoding: masking it off on the
        // way into the raster loses it somewhere no test of the wire can see.
        let mut fb = Framebuffer::new();
        fb.plot(1, 1, HALF_BRITE | 20);
        assert_eq!(at(&fb, 1, 1), HALF_BRITE | 20);

        fb.span(4, 8, 2, HALF_BRITE | 33);
        assert_eq!(at(&fb, 6, 2), HALF_BRITE | 33);
    }

    #[test]
    fn every_colour_has_a_darker_chosen_shadow() {
        // The shadow half is CURATED, not derived: index | 0x40 is that
        // colour in shade — genuinely darker, and its own table entry rather
        // than an arithmetic halving.
        for index in 0..64u8 {
            let full = color(index);
            let shade = color(index | HALF_BRITE);
            let full_sum: u32 = full.iter().map(|c| *c as u32).sum();
            let shade_sum: u32 = shade.iter().map(|c| *c as u32).sum();

            assert!(shade_sum < full_sum, "colour {index} has no darker shadow");
        }
    }

    #[test]
    fn drawing_off_screen_is_silently_dropped() {
        let mut fb = Framebuffer::new();
        fb.plot(-1, 5, 7);
        fb.plot(5, -1, 7);
        fb.plot(WIDTH as i32, 5, 7);
        fb.plot(5, HEIGHT as i32, 7);
        assert_eq!(lit(&fb), 0);

        // And a shape that only partly overlaps is clipped, not dropped.
        fb.rect(-10, -10, 20, 20, 7, true);
        assert_eq!(at(&fb, 0, 0), 7);
        assert_eq!(at(&fb, 9, 9), 7);
        assert_eq!(at(&fb, 10, 10), 0);
    }

    #[test]
    fn a_filled_rect_covers_exactly_its_area() {
        let mut fb = Framebuffer::new();
        fb.rect(10, 20, 30, 40, 5, true);

        assert_eq!(lit(&fb), 30 * 40);
        assert_eq!(at(&fb, 10, 20), 5);
        assert_eq!(at(&fb, 39, 59), 5);
        assert_eq!(at(&fb, 40, 60), 0);
        assert_eq!(at(&fb, 9, 19), 0);
    }

    #[test]
    fn an_outlined_rect_is_hollow() {
        let mut fb = Framebuffer::new();
        fb.rect(10, 10, 20, 20, 5, false);

        assert_eq!(at(&fb, 10, 10), 5, "corner missing");
        assert_eq!(at(&fb, 29, 29), 5, "corner missing");
        assert_eq!(at(&fb, 20, 20), 0, "the outline was filled");
        assert_eq!(lit(&fb), 20 * 2 + 18 * 2, "the border is the wrong size");
    }

    #[test]
    fn a_zero_sized_rect_draws_nothing() {
        let mut fb = Framebuffer::new();
        fb.rect(10, 10, 0, 5, 7, true);
        fb.rect(10, 10, 5, 0, 7, true);
        assert_eq!(lit(&fb), 0);
    }

    #[test]
    fn a_line_reaches_both_ends() {
        let mut fb = Framebuffer::new();
        fb.line(10, 10, 100, 60, 3);

        assert_eq!(at(&fb, 10, 10), 3, "the line missed its start");
        assert_eq!(at(&fb, 100, 60), 3, "the line missed its end");
    }

    #[test]
    fn a_line_is_connected() {
        // Every lit pixel must touch the next: a gap means the error term is
        // stepping both axes when it should step one.
        let mut fb = Framebuffer::new();
        fb.line(5, 5, 200, 100, 4);

        for y in 0..HEIGHT {
            let row: Vec<usize> = (0..WIDTH).filter(|&x| at(&fb, x, y) != 0).collect();

            if row.is_empty() {
                continue;
            }

            for pair in row.windows(2) {
                assert_eq!(pair[1] - pair[0], 1, "gap in row {y}");
            }
        }
    }

    #[test]
    fn a_degenerate_line_is_one_pixel() {
        let mut fb = Framebuffer::new();
        fb.line(50, 50, 50, 50, 2);
        assert_eq!(lit(&fb), 1);
        assert_eq!(at(&fb, 50, 50), 2);
    }

    #[test]
    fn a_line_entirely_off_screen_terminates() {
        // The loop is bounded by reaching the endpoint, not by the clip, so an
        // off-screen line has to end on its own or it never returns.
        let mut fb = Framebuffer::new();
        fb.line(-5000, -5000, -4000, -4500, 1);
        fb.line(9000, 9000, 9500, 9200, 1);
        assert_eq!(lit(&fb), 0);
    }

    #[test]
    fn a_filled_circle_is_round_and_solid() {
        let mut fb = Framebuffer::new();
        fb.circle(100, 100, 20, 6, true);

        assert_eq!(at(&fb, 100, 100), 6, "hollow centre");
        assert_eq!(at(&fb, 119, 100), 6, "short of the right edge");
        assert_eq!(at(&fb, 100, 119), 6, "short of the bottom edge");
        assert_eq!(at(&fb, 100, 122), 0, "spilled past the radius");

        // Area within a few percent of pi r squared.
        let area = lit(&fb) as f32;
        let expected = core::f32::consts::PI * 400.0;
        assert!((area - expected).abs() < expected * 0.1, "area {area}, wanted {expected}");
    }

    #[test]
    fn an_outlined_circle_is_hollow() {
        let mut fb = Framebuffer::new();
        fb.circle(100, 100, 20, 6, false);
        assert_eq!(at(&fb, 100, 100), 0, "the outline was filled");
        assert!(lit(&fb) > 40, "the outline is too sparse");
    }

    #[test]
    fn a_zero_radius_circle_is_a_dot() {
        let mut fb = Framebuffer::new();
        fb.circle(50, 50, 0, 8, true);
        assert_eq!(lit(&fb), 1);
    }

    #[test]
    fn the_clip_holds_writes_to_a_band() {
        // What the copper needs: a band that repaints without touching the
        // scanlines above or below it.
        let mut fb = Framebuffer::new();
        fb.set_clip(50, 100);
        fb.rect(0, 0, WIDTH as u16, HEIGHT as u16, 7, true);

        assert_eq!(at(&fb, 10, 49), 0, "the clip leaked upwards");
        assert_eq!(at(&fb, 10, 50), 7);
        assert_eq!(at(&fb, 10, 99), 7);
        assert_eq!(at(&fb, 10, 100), 0, "the clip leaked downwards");

        fb.clear_clip();
        fb.plot(10, 10, 3);
        assert_eq!(at(&fb, 10, 10), 3);
    }

    #[test]
    fn banks_resolve_slots_to_master_indices() {
        let mut banks = Banks::new();
        banks.set_bank(2, &[0, 9, 18, 27, 36, 45, 54, 63, 1, 2, 3, 4, 5, 6, 7, 8]);

        assert_eq!(banks.resolve(2, 1), 9);
        assert_eq!(banks.resolve(2, 7), 63);
        // Banks wrap at thirty-two and slots at sixteen: the wire is not trusted.
        assert_eq!(banks.resolve(2 + BANKS as u8, 1), 9, "the bank index did not wrap");
        assert_eq!(banks.resolve(2, 0x11), 9, "the slot index did not wrap");
    }

    #[test]
    fn a_bank_write_masks_to_seven_bits() {
        let mut banks = Banks::new();
        banks.set_bank(0, &[0xFF; 16]);
        assert_eq!(banks.resolve(0, 3), 127);
    }

    #[test]
    fn a_tile_pixel_can_ask_for_its_slot_halved() {
        // Fifteen slots, thirty colours: the same slot, lit and shadowed, in
        // one tile and without a second bank.
        let mut fb = Framebuffer::new();
        let mut banks = Banks::new();
        banks.set_bank(0, &[0, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        let mut tile = [0u8; 4];
        tile[0] = 1;
        tile[1] = 1 | PIXEL_HALF_BRITE;
        fb.blit(&tile, 2, 0, 0, false, false, 0, &banks, Mode::Opaque);

        assert_eq!(at(&fb, 0, 0), 20, "the lit pixel takes the slot as written");
        assert_eq!(at(&fb, 1, 0), 20 | HALF_BRITE, "the shadowed pixel takes the shadow entry");
        assert_eq!(color(at(&fb, 1, 0)), PALETTE[20 + 64]);
    }

    #[test]
    fn a_halved_tile_pixel_is_still_transparent_at_slot_zero() {
        // Bit four must not turn "no pixel" into a black one.
        let mut fb = Framebuffer::new();
        fb.clear(9);
        let banks = Banks::new();
        let tile = [PIXEL_HALF_BRITE; 4];
        fb.blit(&tile, 2, 0, 0, false, false, 0, &banks, Mode::Opaque);
        assert_eq!(at(&fb, 0, 0), 9, "slot 0 stayed transparent");
    }

    #[test]
    fn a_bank_slot_can_hold_a_half_brite_colour() {
        // The register path is the one that matters: a cart repaints a bank
        // mid-frame, and that is where a colourway picks up its shadows.
        let mut banks = Banks::new();
        banks.set_bank(3, &[0, HALF_BRITE | 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        assert_eq!(banks.resolve(3, 1), HALF_BRITE | 20);
        assert_eq!(banks.resolve(3, 2), 20);
    }

    #[test]
    fn there_are_thirty_two_banks() {
        let mut banks = Banks::new();
        banks.set_bank(31, &[0, 42, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        assert_eq!(banks.resolve(31, 1), 42, "the last bank is addressable");
        assert_eq!(banks.resolve(31 + BANKS as u8, 1), 42, "the bank index did not wrap");
    }

    #[test]
    fn slot_zero_is_transparent_in_a_blit() {
        // What makes a sprite a sprite rather than a rectangle.
        let mut fb = Framebuffer::new();
        fb.clear(1);

        let mut banks = Banks::new();
        banks.set_bank(0, &[0, 20, 21, 22, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        // A 2x2 tile: one opaque pixel, three transparent.
        let slots = [1u8, 0, 0, 0];
        fb.blit(&slots, 2, 10, 10, false, false, 0, &banks, Mode::Opaque);

        assert_eq!(at(&fb, 10, 10), 20, "the opaque pixel did not land");
        assert_eq!(at(&fb, 11, 10), 1, "slot 0 painted over the background");
        assert_eq!(at(&fb, 10, 11), 1, "slot 0 painted over the background");
    }

    #[test]
    fn a_blit_flips_on_both_axes() {
        let mut banks = Banks::new();
        banks.set_bank(0, &[0, 11, 12, 13, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        // Top-left is slot 1, everything else slot 2.
        let slots = [1u8, 2, 2, 2];

        let corner = |flip_x: bool, flip_y: bool| {
            let mut fb = Framebuffer::new();
            fb.blit(&slots, 2, 0, 0, flip_x, flip_y, 0, &banks, Mode::Opaque);
            [at(&fb, 0, 0), at(&fb, 1, 0), at(&fb, 0, 1), at(&fb, 1, 1)]
        };

        assert_eq!(corner(false, false), [11, 12, 12, 12]);
        assert_eq!(corner(true, false), [12, 11, 12, 12], "flip x");
        assert_eq!(corner(false, true), [12, 12, 11, 12], "flip y");
        assert_eq!(corner(true, true), [12, 12, 12, 11], "flip both");
    }

    #[test]
    fn a_short_tile_is_refused_rather_than_read_past() {
        let banks = Banks::new();
        let mut fb = Framebuffer::new();
        fb.blit(&[1, 2], 16, 0, 0, false, false, 0, &banks, Mode::Opaque);
        assert_eq!(lit(&fb), 0);
    }

    #[test]
    fn rgba_conversion_is_opaque_and_matches_the_palette() {
        let mut fb = Framebuffer::new();
        fb.clear(0);
        fb.plot(1, 0, 7);

        let mut rgba = alloc::vec![0u8; WIDTH * HEIGHT * 4];
        fb.to_rgba(&Palette::new(), &mut rgba);

        assert_eq!(&rgba[0..4], &[0xFF, 0xFF, 0xFF, 255], "index 0 is the paper white");
        assert_eq!(&rgba[4..8], &[0x2E, 0x22, 0x2F, 255], "index 7 is the darkest plum");
        assert!(rgba.chunks(4).all(|p| p[3] == 255), "the raster is never transparent");
    }

    #[test]
    fn rgba_conversion_survives_a_short_buffer() {
        let mut fb = Framebuffer::new();
        fb.clear(3);
        let mut small = [0u8; 40];
        fb.to_rgba(&Palette::new(), &mut small);
        assert_eq!(&small[0..3], &PALETTE[3]);
    }

    #[test]
    fn the_darkest_colour_is_never_black() {
        // The daylight rule. If this ever fails somebody has "fixed" the
        // palette by making its bottom end black, and the whole console will
        // look like every other pixel-art machine.
        let darkest = PALETTE
            .iter()
            .map(|c| c[0] as u32 + c[1] as u32 + c[2] as u32)
            .min()
            .unwrap();
        // The shadow half reaches deeper than the bright half ever did — that
        // is what it is FOR — but the floor still holds above true black.
        assert!(darkest > 40, "the palette bottoms out at {darkest}");
    }
}
