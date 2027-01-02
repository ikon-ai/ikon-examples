//! The copper: a schedule of register writes keyed to scanlines.
//!
//! The beam takes about sixteen microseconds to cross the screen, and the
//! copper's whole point is that registers can be rewritten while it is on its
//! way down. A palette bank swapped at line 120 recolours everything below it
//! and nothing above it, from a single frame's worth of commands — which is how
//! a console with eight banks of sixteen colours puts a sunset behind a
//! foreground that keeps its own palette.
//!
//! Two consequences shape this module:
//!
//! - **The copper is a schedule, not a draw order.** Where `COPPER_PAL` and
//!   `COPPER_SCROLL` sit in the command stream does not matter; they take
//!   effect at their scanline no matter when they were written. So the list is
//!   gathered in a pass of its own before anything is drawn, rather than being
//!   stumbled into mid-frame.
//! - **Copper writes do not persist.** `PAL` is the frame's initial register
//!   state and survives into the next frame; a copper write is undone by the
//!   vertical blank. The states here are therefore snapshots layered on top of
//!   the live registers, never edits to them.
//!
//! The screen is cut into **bands** at every line any copper write mentions.
//! Between two splits the registers are constant, which is what lets a layer be
//! drawn one band at a time with an ordinary clip.

use alloc::vec::Vec;

use crate::iris::command::{Command, Decoder};
use crate::iris::raster::Banks;
use crate::iris::vram::MAX_LAYERS;
use crate::spec::HEIGHT;

/// Copper list RAM. Writes past this never execute — the list ran off its end.
pub const MAX_WRITES: usize = 256;

/// A scroll write, and the scanline it takes effect on.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
struct ScrollWrite {
    line: u16,
    x: i16,
    y: i16,
}

/// A palette write, and the scanline it takes effect on.
#[derive(Clone, Copy, Debug)]
struct PalWrite {
    line: u16,
    bank: u8,
    colors: [u8; 16],
}

/// One frame's copper schedule.
///
/// Reused across frames: the buffers are cleared and refilled rather than
/// reallocated, so a cart that rewrites the palette every scanline costs the
/// same as one that never touches it.
pub struct Copper {
    /// Bank registers as the beam sees them from each line down, in order.
    /// Always non-empty; entry zero is the frame's state at line 0.
    states: Vec<(u16, Banks)>,
    scrolls: [Vec<ScrollWrite>; MAX_LAYERS],
    splits: Vec<u16>,
    pal_writes: Vec<PalWrite>,
    dropped: u32,
}

impl Copper {
    /// An empty schedule.
    pub fn new() -> Self {
        Self {
            states: Vec::new(),
            scrolls: Default::default(),
            splits: Vec::new(),
            pal_writes: Vec::new(),
            dropped: 0,
        }
    }

    /// Gather a frame's schedule, applying its `PAL` writes to the live banks.
    ///
    /// `banks` is the console's palette RAM and is written in place, because
    /// `PAL` persists. Everything else here is per-frame.
    pub fn collect(&mut self, commands: &[u8], banks: &mut Banks) {
        self.states.clear();
        self.splits.clear();
        self.pal_writes.clear();
        self.dropped = 0;

        for list in &mut self.scrolls {
            list.clear();
        }

        let mut writes = 0;

        for command in Decoder::new(commands) {
            match command {
                Command::Pal { bank, colors } => banks.set_bank(bank, colors),

                Command::CopperPal { line, bank, colors } => {
                    if writes >= MAX_WRITES {
                        self.dropped += 1;
                        continue;
                    }

                    writes += 1;
                    let mut slots = [0u8; 16];
                    let take = colors.len().min(16);
                    slots[..take].copy_from_slice(&colors[..take]);
                    self.pal_writes.push(PalWrite { line: line as u16, bank, colors: slots });
                }

                Command::CopperScroll { line, layer, scroll_x, scroll_y } => {
                    if writes >= MAX_WRITES {
                        self.dropped += 1;
                        continue;
                    }

                    writes += 1;
                    self.scrolls[layer as usize & (MAX_LAYERS - 1)].push(ScrollWrite {
                        line: line as u16,
                        x: scroll_x,
                        y: scroll_y,
                    });
                }

                _ => {}
            }
        }

        self.build(*banks);
    }

    /// Turn the gathered writes into states and splits.
    fn build(&mut self, base: Banks) {
        self.states.push((0, base));
        self.splits.push(0);

        // Stable, so two writes to the same line keep the order the cart wrote
        // them and the later one wins — the same rule as everywhere else.
        self.pal_writes.sort_by_key(|write| write.line);

        let mut current = base;

        for write in &self.pal_writes {
            let mut next = current;
            next.set_bank(write.bank, &write.colors);

            // Several banks changing on one line is one state, not several:
            // the beam sees them all before it reaches the line.
            let same_line = self.states.len() > 1 && self.states[self.states.len() - 1].0 == write.line;

            if same_line {
                let last = self.states.len() - 1;
                self.states[last].1 = next;
            } else {
                self.states.push((write.line, next));
            }

            current = next;
            self.splits.push(write.line);
        }

        for list in &mut self.scrolls {
            list.sort_by_key(|write| write.line);
            self.splits.extend(list.iter().map(|write| write.line));
        }

        self.splits.sort_unstable();
        self.splits.dedup();
        self.splits.retain(|line| (*line as usize) < HEIGHT);

        if self.splits.is_empty() {
            self.splits.push(0);
        }
    }

    /// The scanlines the screen is cut at, ascending. Never empty.
    pub fn splits(&self) -> &[u16] {
        &self.splits
    }

    /// Whether anything is scheduled at all — the common case is nothing, and
    /// a whole-screen draw is cheaper than a banded one.
    pub fn is_banded(&self) -> bool {
        self.splits.len() > 1
    }

    /// Copper writes that ran off the end of the list RAM.
    pub fn dropped(&self) -> u32 {
        self.dropped
    }

    /// The bank registers standing when the beam reaches a scanline.
    pub fn banks_at(&self, line: u16) -> &Banks {
        let mut found = &self.states[0].1;

        for (at, banks) in self.states.iter().skip(1) {
            if *at > line {
                break;
            }

            found = banks;
        }

        found
    }

    /// A layer's scroll when the beam reaches a scanline, given the whole
    /// frame's scroll as the starting point.
    pub fn scroll_at(&self, layer: usize, line: u16, base: (i16, i16)) -> (i16, i16) {
        let Some(list) = self.scrolls.get(layer) else {
            return base;
        };

        let mut scroll = base;

        for write in list {
            if write.line > line {
                break;
            }

            scroll = (write.x, write.y);
        }

        scroll
    }
}

impl Default for Copper {
    fn default() -> Self {
        Self::new()
    }
}

#[cfg(test)]
mod tests {
    use alloc::vec;

    use super::*;

    /// A COPPER_PAL command: one bank of sixteen slots from `line` down.
    fn copper_pal(line: u8, bank: u8, color: u8) -> vec::Vec<u8> {
        let mut bytes = vec![0x06, line, bank];
        bytes.extend([color; 16]);
        bytes
    }

    /// A COPPER_SCROLL command.
    fn copper_scroll(line: u8, layer: u8, x: i16, y: i16) -> vec::Vec<u8> {
        let mut bytes = vec![0x07, line, layer];
        bytes.extend(x.to_le_bytes());
        bytes.extend(y.to_le_bytes());
        bytes
    }

    #[test]
    fn a_quiet_frame_has_one_band() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        copper.collect(&[0x01, 0x05], &mut banks);

        assert_eq!(copper.splits(), [0]);
        assert!(!copper.is_banded());
    }

    #[test]
    fn pal_persists_and_copper_pal_does_not() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();

        // PAL bank 1 = colour 9 everywhere, then COPPER_PAL bank 1 = 20 at 100.
        let mut stream = vec![0x05, 0x01];
        stream.extend([9u8; 16]);
        stream.extend(copper_pal(100, 1, 20));
        copper.collect(&stream, &mut banks);

        // The live registers carry the PAL write into the next frame.
        assert_eq!(banks.resolve(1, 3), 9);
        // And nothing else: the copper write is a snapshot on top of them.
        assert_eq!(copper.banks_at(99).resolve(1, 3), 9);
        assert_eq!(copper.banks_at(100).resolve(1, 3), 20);
    }

    #[test]
    fn a_copper_write_is_gone_by_the_next_frame() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        copper.collect(&copper_pal(50, 2, 31), &mut banks);

        assert_eq!(copper.banks_at(60).resolve(2, 1), 31);

        copper.collect(&[], &mut banks);
        assert_eq!(copper.banks_at(60).resolve(2, 1), 0, "the write survived the vertical blank");
    }

    #[test]
    fn the_beam_carries_a_bank_downwards() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        let mut stream = copper_pal(50, 0, 10);
        stream.extend(copper_pal(150, 1, 20));
        copper.collect(&stream, &mut banks);

        // A write at 50 is still standing at 149, and the write at 150 has not
        // undone it — the states layer, they do not replace.
        assert_eq!(copper.banks_at(149).resolve(0, 1), 10);
        assert_eq!(copper.banks_at(200).resolve(0, 1), 10);
        assert_eq!(copper.banks_at(200).resolve(1, 1), 20);
        assert_eq!(copper.banks_at(149).resolve(1, 1), 0);
    }

    #[test]
    fn writes_arrive_in_any_order() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        // The copper is a schedule: the stream order is not the screen order.
        let mut stream = copper_pal(150, 0, 20);
        stream.extend(copper_pal(50, 0, 10));
        copper.collect(&stream, &mut banks);

        assert_eq!(copper.splits(), [0, 50, 150]);
        assert_eq!(copper.banks_at(100).resolve(0, 1), 10);
        assert_eq!(copper.banks_at(160).resolve(0, 1), 20);
    }

    #[test]
    fn two_banks_on_one_line_are_one_band() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        let mut stream = copper_pal(80, 0, 11);
        stream.extend(copper_pal(80, 1, 22));
        copper.collect(&stream, &mut banks);

        assert_eq!(copper.splits(), [0, 80]);
        let state = copper.banks_at(80);
        assert_eq!(state.resolve(0, 1), 11);
        assert_eq!(state.resolve(1, 1), 22, "the second write to the line was lost");
    }

    #[test]
    fn a_scroll_write_splits_the_screen_too() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        copper.collect(&copper_scroll(120, 0, 40, -8), &mut banks);

        assert_eq!(copper.splits(), [0, 120]);
        assert_eq!(copper.scroll_at(0, 119, (5, 5)), (5, 5), "the write ran early");
        assert_eq!(copper.scroll_at(0, 120, (5, 5)), (40, -8));
        // A layer nobody scheduled keeps the frame's scroll all the way down.
        assert_eq!(copper.scroll_at(1, 200, (5, 5)), (5, 5));
    }

    #[test]
    fn per_line_scroll_is_the_parallax_case() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        let mut stream = vec::Vec::new();

        for line in 0..40u8 {
            stream.extend(copper_scroll(line * 5, 0, line as i16 * 2, 0));
        }

        copper.collect(&stream, &mut banks);

        assert_eq!(copper.splits().len(), 40);
        assert_eq!(copper.scroll_at(0, 100, (0, 0)), (40, 0));
    }

    #[test]
    fn the_list_ram_runs_out() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        let mut stream = vec::Vec::new();

        for index in 0..MAX_WRITES + 10 {
            stream.extend(copper_scroll((index % 216) as u8, 0, index as i16, 0));
        }

        copper.collect(&stream, &mut banks);

        assert_eq!(copper.dropped(), 10, "the list ran past the end of its RAM silently");
    }

    #[test]
    fn a_split_past_the_last_scanline_is_not_a_band() {
        let mut copper = Copper::new();
        let mut banks = Banks::new();
        // The line byte reaches 255 and the screen stops at 216.
        copper.collect(&copper_pal(250, 0, 5), &mut banks);

        assert_eq!(copper.splits(), [0], "a band was opened below the last scanline");
        // The registers still exist; nothing on screen ever reads them.
        assert_eq!(copper.banks_at(250).resolve(0, 1), 5);
    }
}
