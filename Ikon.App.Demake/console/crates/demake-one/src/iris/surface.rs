//! The surface unit: a texture as a program rather than as pixels.
//!
//! An accumulator machine, because silicon has registers. One accumulator and
//! four of them, all Q16.16, every instruction one byte with the register index
//! packed into the opcode the way a 6502 spends opcodes on addressing modes.
//!
//! **The chip knows how to sample noise. It does not know what a thing looks
//! like.** There is no brick opcode, no checker, no radial and no stripe —
//! those are arithmetic on coordinates, and a cart that wants brickwork spends
//! its own bytes on brickwork. That is what stops two carts on this machine
//! looking like each other: the sameness comes from the palette and the budget,
//! never from a shape library soldered in here.
//!
//! **It sees between pixels; the raster does not.** A stored tile is locked to
//! the grid, its finest detail and finest motion both one pixel. A surface
//! carries continuous coordinates all the way through and meets the grid only
//! at the ramp, so it keeps resolving motion far below one screen pixel. The
//! display is coarse; what is drawn across it knows exactly where it is.
//!
//! What bounds a program is three things, and none of them is the register
//! count: [`MAX_PROGRAM`] bytes, STRAIGHT-LINE code with no branch and no loop
//! and no call, and [`MAX_REENTRY`] on `warp`. A raymarch needs a loop at any
//! budget.

use super::field::{cells, fbm, value};
use super::fx::{clamp01, floor, frac, mul, sin_turns, sqrt, unit, HALF, ONE};

/// One surface's register bank. A longer program is not a surface.
pub const MAX_PROGRAM: usize = 64;

/// Surfaces the chip holds at once. Sixteen at 64 bytes is 1 KB a cart.
pub const MAX_SURFACES: usize = 32;

/// Working registers beside the accumulator.
///
/// Measured across a real cart's nine surfaces, seven need one and the hardest
/// — a tree, holding base, foliage and crown mask live at once — needs three.
/// Four is the smallest file that fits the worst real surface with one spare.
pub const REGISTERS: usize = 4;

/// How deeply `warp` may nest. It is the one re-evaluating operator, and a
/// fragment shader cannot recurse at all, so a bound of two is what lets the
/// shader path unroll into three non-recursive passes.
const MAX_REENTRY: u8 = 2;

const X: u8 = 0x00;
const Y: u8 = 0x01;
const RAD: u8 = 0x02;
const T: u8 = 0x03;
const SX: u8 = 0x45;
const SY: u8 = 0x46;
const EDGE: u8 = 0x4A;
const ALONG: u8 = 0x4B;
const DX: u8 = 0x48;
const DY: u8 = 0x49;
const LD: u8 = 0x04;
const ST: u8 = 0x08;
const ADD: u8 = 0x10;
const SUB: u8 = 0x14;
const MUL: u8 = 0x18;
const MIN: u8 = 0x1C;
const MAX: u8 = 0x20;
const STEP: u8 = 0x24;
const ADD_K: u8 = 0x30;
const SUB_K: u8 = 0x31;
const MUL_K: u8 = 0x32;
const STEP_K: u8 = 0x33;
const ABS: u8 = 0x40;
const FLOOR: u8 = 0x41;
const FRAC: u8 = 0x42;
const SQRT: u8 = 0x43;
const SIN: u8 = 0x44;
const NOISE: u8 = 0x50;
const CELLS: u8 = 0x51;
const FBM: u8 = 0x52;
const WARP: u8 = 0x60;
const RAMP: u8 = 0x70;

/// Immediate scaling, and it is ABI. Each range matches what the immediate
/// MEANS rather than sharing one scale: a multiplier must reach past one and an
/// offset never does, so one scale would waste half of each.
const MUL_SCALE: i32 = ONE / 32; // Q3.5: -4 .. +3.97

const ADD_SCALE: i32 = ONE / 128; // Q1.7: -1 .. +0.99

/// Ordered dither thresholds — the console-correct way to fake shades a table
/// does not have.
const BAYER: [i32; 16] = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

/// Why a program was refused. A surface fails loudly at load or not at all;
/// nothing here is checked per pixel.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Fault {
    /// More than [`MAX_PROGRAM`] bytes.
    TooLong,
    /// An opcode the chip does not know.
    BadOpcode(u8),
    /// The program ran off its end mid-instruction.
    Truncated,
    /// No `ramp` terminator.
    NoRamp,
    /// `warp` nested deeper than [`MAX_REENTRY`], or its ranges do not fit.
    BadWarp,
    /// A ramp with no slots, or more than a table holds.
    BadRamp,
}

/// A loaded surface: the program, and how it lands in a table.
#[derive(Clone, Copy, Debug)]
pub struct Program {
    code: [u8; MAX_PROGRAM],
    len: usize,
    ramp_at: usize,
    slots: [u8; 16],
    slot_count: usize,
    dither: i32,
    probes: u8,
}

impl Program {
    /// Load register bytes, validating the whole program once and completely.
    ///
    /// Refusing is part of the contract rather than a courtesy: an
    /// implementation that accepts nonsense agrees with the vectors right up to
    /// the day a cart ships it.
    pub fn load(code: &[u8]) -> Result<Self, Fault> {
        if code.len() > MAX_PROGRAM {
            return Err(Fault::TooLong);
        }

        let mut bank = [0u8; MAX_PROGRAM];
        bank[..code.len()].copy_from_slice(code);

        let mut surface = Self {
            code: bank,
            len: code.len(),
            ramp_at: usize::MAX,
            slots: [0u8; 16],
            slot_count: 0,
            dither: 0,
            probes: 2,
        };

        surface.walk(0, code.len(), 0)?;

        if surface.ramp_at == usize::MAX {
            return Err(Fault::NoRamp);
        }

        Ok(surface)
    }

    /// The ramp's table slots, dark to light.
    pub fn slots(&self) -> &[u8] {
        &self.slots[..self.slot_count]
    }

    /// The ramp's dither strength, Q16.16.
    pub fn dither(&self) -> i32 {
        self.dither
    }

    /// Field probes per pixel per axis, as the surface asked for. It belongs to
    /// the surface because how finely one wants to be sampled is a property OF
    /// it: broad noise loses nothing to supersampling, a brick's mortar is only
    /// resolved WITH it, and a starfield loses four fifths of its contrast TO
    /// it. No single default is right.
    pub fn probes(&self) -> usize {
        self.probes as usize
    }

    /// The raw field at a world position, Q16.16. Coordinates are in tiles.
    /// The screen coordinates default to the world's — the convention the
    /// frozen vectors probe with.
    pub fn field(&self, x: i32, y: i32, t: i32) -> i32 {
        self.run(0, self.ramp_at, x, y, t, (x, y, 0, 0))
    }

    /// The raw field with the full menu supplied — the coordinates no warp
    /// may move: screen position and the mask boundary pair.
    pub fn field_on(&self, x: i32, y: i32, t: i32, ctx: (i32, i32, i32, i32)) -> i32 {
        self.run(0, self.ramp_at, x, y, t, ctx)
    }

    /// Validate `[from, to)`, recording the ramp if this range ends in one.
    fn walk(&mut self, from: usize, to: usize, depth: u8) -> Result<(), Fault> {
        if depth > MAX_REENTRY {
            return Err(Fault::BadWarp);
        }

        let mut at = from;

        while at < to {
            let start = at;
            let op = self.code[at];
            at += 1;

            match op & !3 {
                LD | ST | ADD | SUB | MUL | MIN | MAX | STEP => continue,
                _ => {}
            }

            match op {
                X | Y | RAD | T | SX | SY | EDGE | ALONG | DX | DY | ABS | FLOOR | FRAC | SQRT | SIN => {}
                ADD_K | SUB_K | MUL_K | STEP_K => at += 1,
                NOISE => at += 3,
                CELLS => at += 4,
                FBM => at += 5,

                WARP => {
                    if at + 3 > to {
                        return Err(Fault::Truncated);
                    }

                    let source = self.code[at + 1] as usize;
                    let body = self.code[at + 2] as usize;
                    at += 3;

                    if source == 0 || body == 0 || at + source + body > to {
                        return Err(Fault::BadWarp);
                    }

                    self.walk(at, at + source, depth + 1)?;
                    self.walk(at + source, at + source + body, depth + 1)?;
                    at += source + body;
                }

                RAMP => {
                    if at >= to {
                        return Err(Fault::Truncated);
                    }

                    let count = self.code[at] as usize;
                    at += 1;

                    // Slots, then dither, then PROBES: the last byte is
                    // required, not optional.
                    if count == 0 || count > 16 || at + count + 1 >= to {
                        return Err(Fault::BadRamp);
                    }

                    let mut slots = [0u8; 16];
                    slots[..count].copy_from_slice(&self.code[at..at + count]);
                    self.slots = slots;
                    self.slot_count = count;
                    self.dither = unit(self.code[at + count]);
                    self.probes = self.code[at + count + 1];
                    self.ramp_at = start;
                    return Ok(());
                }

                _ => return Err(Fault::BadOpcode(op)),
            }

            if at > to {
                return Err(Fault::Truncated);
            }
        }

        Ok(())
    }

    /// Execute `[from, to)` and return the accumulator.
    ///
    /// The byte range is the unit of re-evaluation: `warp` needs its
    /// displacement and its body at other coordinates, and both carry their own
    /// length, so the re-entry structure is in the encoding rather than
    /// reconstructed here.
    fn run(&self, from: usize, to: usize, x: i32, y: i32, t: i32, screen: (i32, i32, i32, i32)) -> i32 {
        let (mut x, mut y) = (x, y);
        let code = &self.code[..self.len];
        let mut a = 0i32;
        let mut v = [0i32; REGISTERS];
        let mut at = from;

        while at < to {
            let op = code[at];
            at += 1;
            let reg = (op & 3) as usize;

            match op & !3 {
                LD => {
                    a = v[reg];
                    continue;
                }
                ST => {
                    v[reg] = a;
                    continue;
                }
                ADD => {
                    a = a.wrapping_add(v[reg]);
                    continue;
                }
                SUB => {
                    a = a.wrapping_sub(v[reg]);
                    continue;
                }
                MUL => {
                    a = mul(a, v[reg]);
                    continue;
                }
                MIN => {
                    a = a.min(v[reg]);
                    continue;
                }
                MAX => {
                    a = a.max(v[reg]);
                    continue;
                }
                STEP => {
                    a = if a < v[reg] { 0 } else { ONE };
                    continue;
                }
                _ => {}
            }

            match op {
                X => a = x,
                T => a = t,
                SX => a = screen.0,
                SY => a = screen.1,
                EDGE => a = screen.2,
                ALONG => a = screen.3,
                // Shift the ambient domain: flow is noise(x - t*v, y), and the
                // field ops read the ambient coordinate.
                DX => x = x.wrapping_add(a),
                DY => y = y.wrapping_add(a),
                Y => a = y,

                RAD => {
                    let dx = frac(x) - HALF;
                    let dy = frac(y) - HALF;
                    a = sqrt(mul(dx, dx) + mul(dy, dy));
                }

                ADD_K => {
                    a = a.wrapping_add(code[at] as i8 as i32 * ADD_SCALE);
                    at += 1;
                }
                SUB_K => {
                    a = a.wrapping_sub(code[at] as i8 as i32 * ADD_SCALE);
                    at += 1;
                }
                MUL_K => {
                    a = mul(a, code[at] as i8 as i32 * MUL_SCALE);
                    at += 1;
                }
                STEP_K => {
                    a = if a < unit(code[at]) { 0 } else { ONE };
                    at += 1;
                }

                ABS => a = a.abs(),
                FLOOR => a = floor(a) << 16,
                FRAC => a = frac(a),
                SQRT => a = sqrt(a.max(0)),
                SIN => a = sin_turns(a),

                NOISE => {
                    a = value(code[at], code[at + 1], code[at + 2], x, y);
                    at += 3;
                }
                CELLS => {
                    a = cells(code[at], code[at + 1], code[at + 2], code[at + 3], x, y);
                    at += 4;
                }
                FBM => {
                    a = fbm(&code[at..at + 5], x, y);
                    at += 5;
                }

                WARP => {
                    let amount = code[at] as i8 as i32 * MUL_SCALE;
                    let source = code[at + 1] as usize;
                    let body = code[at + 2] as usize;
                    at += 3;

                    // Sampled twice, the second time at a decorrelated point,
                    // so the warp is isotropic rather than a diagonal shear.
                    let dx = mul(self.run(at, at + source, x, y, t, screen) - HALF, amount);
                    let dy = mul(self.run(at, at + source, y + 24248, x + 7208, t, screen) - HALF, amount);
                    a = self.run(at + source, at + source + body, x + dx, y + dy, t, screen);
                    at += source + body;
                }

                _ => {}
            }
        }

        a
    }

    /// Weave one tile at a world position, writing `size * size` ramp
    /// positions. Averaging happens on the FIELD, before the ramp, so no colour
    /// outside it is ever invented.
    pub fn weave_at(&self, size: usize, world_x: i32, world_y: i32, t: i32, out: &mut [u8]) {
        let n = self.probes().clamp(1, 8) as i32;
        let step = ONE / size as i32;
        let sub = step / n;
        let dither = self.dither / self.slot_count as i32;

        for y in 0..size {
            for x in 0..size {
                let mut sum: i64 = 0;

                for sy in 0..n {
                    for sx in 0..n {
                        let px = world_x + x as i32 * step + sx * sub + sub / 2;
                        let py = world_y + y as i32 * step + sy * sub + sub / 2;
                        // The cell path has no glass to stand on; screen
                        // defaults to world, boundary to zero — the vectors'
                        // own convention.
                        sum += self.run(0, self.ramp_at, px, py, t, (px, py, 0, 0)) as i64;
                    }
                }

                let mut value = (sum / (n * n) as i64) as i32;

                if dither != 0 {
                    value += mul(BAYER[(y & 3) * 4 + (x & 3)] * (ONE / 16) - 30720, dither);
                }

                let level = ((clamp01(value.clamp(0, ONE - 1)) as i64 * self.slot_count as i64) >> 16) as usize;
                out[y * size + x] = level.min(self.slot_count - 1) as u8;
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    extern crate std;
    use std::vec::Vec;

    /// The frozen ABI. Asserted against the FILE, never against the reference —
    /// the file is the authority, and this evaluator agreeing with it is worth
    /// something only because it was written from the spec rather than from the
    /// other implementation.
    const VECTORS: &str = include_str!("../../../../surface-vectors.txt");

    struct Vector {
        name: std::string::String,
        origin: (i32, i32),
        code: Vec<u8>,
        probes: Vec<i32>,
        rows: Vec<Vec<u8>>,
    }

    fn hex(text: &str) -> Vec<u8> {
        text.split_whitespace()
            .map(|b| u8::from_str_radix(b, 16).unwrap())
            .collect()
    }

    fn parse() -> (Vec<Vector>, Vec<Vec<u8>>) {
        let mut vectors: Vec<Vector> = Vec::new();
        let mut rejects: Vec<Vec<u8>> = Vec::new();
        let mut reject_next = false;

        for line in VECTORS.lines() {
            if let Some(head) = line.strip_prefix("[vector ") {
                let (name, rest) = head.split_once(" @").unwrap();
                let (x, y) = rest.trim_end_matches(']').split_once(',').unwrap();
                vectors.push(Vector {
                    name: name.into(),
                    origin: (x.parse().unwrap(), y.parse().unwrap()),
                    code: Vec::new(),
                    probes: Vec::new(),
                    rows: Vec::new(),
                });
                reject_next = false;
            } else if line.starts_with("[reject ") {
                reject_next = true;
            } else if let Some(bytes) = line.strip_prefix("= ") {
                if reject_next {
                    rejects.push(hex(bytes));
                } else {
                    vectors.last_mut().unwrap().code = hex(bytes);
                }
            } else if let Some(values) = line.strip_prefix("~ ") {
                vectors.last_mut().unwrap().probes = values
                    .split_whitespace()
                    .map(|v| u32::from_str_radix(v, 16).unwrap() as i32)
                    .collect();
            } else if let Some(row) = line.strip_prefix(": ") {
                let row = row.chars().map(|c| c.to_digit(16).unwrap() as u8).collect();
                vectors.last_mut().unwrap().rows.push(row);
            }
        }

        (vectors, rejects)
    }

    #[test]
    fn the_silicon_agrees_with_the_frozen_abi() {
        let (vectors, _) = parse();
        assert!(vectors.len() >= 40, "the vector file did not parse: {}", vectors.len());

        for v in &vectors {
            let program = Program::load(&v.code)
                .unwrap_or_else(|e| panic!("{} @{:?} did not load: {e:?}", v.name, v.origin));

            // The raw field is the check with teeth. A woven tile is quantised
            // to a handful of ramp steps, so a drift of 1/65536 rarely crosses
            // a boundary; these catch it.
            let grid = 4;
            for (i, expected) in v.probes.iter().enumerate() {
                let px = (i % grid) as i32;
                let py = (i / grid) as i32;
                let x = (v.origin.0 << 16) + ONE * (2 * px + 1) / (2 * grid as i32);
                let y = (v.origin.1 << 16) + ONE * (2 * py + 1) / (2 * grid as i32);
                assert_eq!(
                    program.field(x, y, 0),
                    *expected,
                    "{} @{:?} field probe {i}",
                    v.name,
                    v.origin
                );
            }

            let mut woven = [0u8; 256];
            program.weave_at(16, v.origin.0 << 16, v.origin.1 << 16, 0, &mut woven);

            for (row, expected) in v.rows.iter().enumerate() {
                assert_eq!(
                    &woven[row * 16..row * 16 + 16],
                    &expected[..],
                    "{} @{:?} row {row}",
                    v.name,
                    v.origin
                );
            }
        }
    }

    #[test]
    fn the_silicon_refuses_what_the_abi_refuses() {
        let (_, rejects) = parse();
        assert_eq!(rejects.len(), 8, "the reject vectors did not parse");

        for code in &rejects {
            assert!(
                Program::load(code).is_err(),
                "accepted a program the ABI refuses: {code:02x?}"
            );
        }
    }

    #[test]
    fn a_program_past_the_budget_is_refused() {
        let long = [X; MAX_PROGRAM + 1];
        assert_eq!(Program::load(&long).err(), Some(Fault::TooLong));
    }
}
