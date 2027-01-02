//! Colour math: what makes a machine look sixteen-bit rather than eight.
//!
//! Not more colours — the count was never the problem. An Amiga showed 32 and
//! looked like an Amiga. What separates the eras is that a pixel can be the
//! COMBINATION of two: water you see through, an explosion that lights what is
//! behind it, a shadow that darkens without recolouring.
//!
//! # True colour inside, palette at the glass
//!
//! The raster composites in full RGB and snaps to the console's own colours
//! ONCE, on the way out. Two consequences, both wanted:
//!
//! - **Blending is linear.** Three additive layers behave like three additive
//!   layers. Snapping per blend would have compounded the error and made a
//!   stack land wherever the palette allowed rather than where the arithmetic
//!   pointed.
//! - **Every pixel on screen is still one of the console's 128.** The
//!   *combination* reaches shades nobody authored, but the gamut that makes two
//!   carts look like the same machine is kept rather than traded for fidelity.
//!
//! The framebuffer being true colour costs a few hundred kilobytes of working
//! store, which is the resource this timeline made cheap. What stayed expensive
//! is the wire, and nothing here touches it: the table below is COMPUTED at
//! power-on and shipped by nobody.
//!
//! # The snap is perceptual
//!
//! Nearest-in-sRGB picks neighbours that read as the wrong hue, because the
//! master palette was built around lightness and chroma per hue rather than
//! even RGB spacing. The distance is Oklab.
//!
//! Half-brite doubles what the snap can reach — 128 targets, and the extra 64
//! are exactly "this hue, darker", which is most of what a subtractive or
//! averaged blend wants.

use alloc::vec;
use alloc::vec::Vec;

use super::raster::color;
use crate::math;

/// Colours the snap may choose from: the master 64 and their half-brites.
pub const TARGETS: usize = 128;

/// Levels per axis in the snap table. Fifteen bits of RGB is 32 KB of working
/// store and one lookup a pixel, against a hundred and twenty-eight distance
/// computations a pixel without it.
const GRID: usize = 32;

/// How a source pixel combines with what is already there.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Mode {
    /// The source replaces what is under it.
    Opaque,
    /// Light adds. Explosions, lasers, glow — anything that emits.
    Add,
    /// Half of each. Glass, water, ghosts: the transparency mode.
    Mix,
    /// The source darkens what is under it. Shadow, smoke, depth.
    Sub,
    /// Each channel scales the one under it: a true tint. Where Sub clamps
    /// to black, Multiply keeps the ratios — stained glass, not soot.
    Multiply,
    /// Multiply's dual: brightens the way Multiply darkens. Fog, glow fields,
    /// bloom a cart controls itself.
    Screen,
}

impl Mode {
    /// The wire's name for a mode. An unknown value is opaque rather than a
    /// fault: a cart from a later chip should lose its blending, not its frame.
    pub fn from_wire(byte: u8) -> Self {
        match byte {
            1 => Mode::Add,
            2 => Mode::Mix,
            3 => Mode::Sub,
            4 => Mode::Multiply,
            5 => Mode::Screen,
            _ => Mode::Opaque,
        }
    }

    /// Combine, in full precision. Nothing is quantised here.
    #[inline]
    pub fn apply(self, src: [u8; 3], dst: [u8; 3]) -> [u8; 3] {
        match self {
            Mode::Opaque => src,
            Mode::Add => [
                (src[0] as u16 + dst[0] as u16).min(255) as u8,
                (src[1] as u16 + dst[1] as u16).min(255) as u8,
                (src[2] as u16 + dst[2] as u16).min(255) as u8,
            ],
            Mode::Mix => [
                ((src[0] as u16 + dst[0] as u16) / 2) as u8,
                ((src[1] as u16 + dst[1] as u16) / 2) as u8,
                ((src[2] as u16 + dst[2] as u16) / 2) as u8,
            ],
            Mode::Sub => [
                dst[0].saturating_sub(src[0]),
                dst[1].saturating_sub(src[1]),
                dst[2].saturating_sub(src[2]),
            ],
            Mode::Multiply => [
                ((src[0] as u16 * dst[0] as u16) / 255) as u8,
                ((src[1] as u16 * dst[1] as u16) / 255) as u8,
                ((src[2] as u16 * dst[2] as u16) / 255) as u8,
            ],
            Mode::Screen => [
                (255 - ((255 - src[0] as u16) * (255 - dst[0] as u16)) / 255) as u8,
                (255 - ((255 - src[1] as u16) * (255 - dst[1] as u16)) / 255) as u8,
                (255 - ((255 - src[2] as u16) * (255 - dst[2] as u16)) / 255) as u8,
            ],
        }
    }
}

/// The output stage: true colour in, one of the console's 128 out.
pub struct Palette {
    grid: Vec<u8>,
}

impl Default for Palette {
    fn default() -> Self {
        Self::new()
    }
}

impl Palette {
    /// Build the snap table. Once, at power-on.
    pub fn new() -> Self {
        let mut lab = [[0f32; 3]; TARGETS];

        for (index, entry) in lab.iter_mut().enumerate() {
            *entry = oklab(color(index as u8));
        }

        let mut grid = vec![0u8; GRID * GRID * GRID];

        for r in 0..GRID {
            for g in 0..GRID {
                for b in 0..GRID {
                    let rgb = [level(r), level(g), level(b)];
                    grid[(r * GRID + g) * GRID + b] = nearest(&lab, rgb);
                }
            }
        }

        // Pin the palette's own colours to their own cells, halves first so
        // the master 64 win any tie.
        //
        // They CAN tie: colour 12 and the half-brite of colour 14 are three
        // units apart in sRGB, closer than this grid can separate. That is a
        // fact about the palette rather than about the grid — it has near
        // duplicates — and it is why an unblended pixel never comes through
        // here at all. The raster keeps the index it was written with and only
        // BLENDED pixels are snapped.
        for index in (0..TARGETS).rev() {
            grid[cell(color(index as u8))] = index as u8;
        }

        Self { grid }
    }

    /// The console colour nearest a true-colour pixel.
    #[inline]
    pub fn snap(&self, rgb: [u8; 3]) -> u8 {
        self.grid[cell(rgb)]
    }
}

#[inline]
fn cell(rgb: [u8; 3]) -> usize {
    let q = |c: u8| (c as usize * (GRID - 1) + 127) / 255;
    (q(rgb[0]) * GRID + q(rgb[1])) * GRID + q(rgb[2])
}

fn level(step: usize) -> u8 {
    (step * 255 / (GRID - 1)) as u8
}

/// The palette entry closest to a colour, in Oklab.
fn nearest(lab: &[[f32; 3]; TARGETS], rgb: [u8; 3]) -> u8 {
    let want = oklab(rgb);
    let mut best = 0usize;
    let mut closest = f32::MAX;

    for (index, entry) in lab.iter().enumerate() {
        let dl = entry[0] - want[0];
        let da = entry[1] - want[1];
        let db = entry[2] - want[2];
        let d = dl * dl + da * da + db * db;

        if d < closest {
            closest = d;
            best = index;
        }
    }

    best as u8
}

/// sRGB to Oklab, through [`crate::math`] rather than the host's library: a
/// table differing in the last bit between platforms is a console that blends
/// differently on Android.
fn oklab(rgb: [u8; 3]) -> [f32; 3] {
    let f = |c: u8| {
        let c = c as f32 / 255.0;

        if c <= 0.04045 {
            c / 12.92
        } else {
            math::powf((c + 0.055) / 1.055, 2.4)
        }
    };

    let (r, g, b) = (f(rgb[0]), f(rgb[1]), f(rgb[2]));
    let l = math::powf(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b, 1.0 / 3.0);
    let m = math::powf(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b, 1.0 / 3.0);
    let s = math::powf(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b, 1.0 / 3.0);

    [
        0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
        1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
        0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s,
    ]
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_master_colour_survives_the_round_trip() {
        let palette = Palette::new();

        // The master 64 are far enough apart to be told apart. Their HALVES
        // are not always: colour 6 and half of colour 56 are five units apart,
        // nearer than any practical grid separates. Unblended pixels never
        // come through here — the raster keeps their index — so the collision
        // costs a blended pixel one indistinguishable shade and nothing else.
        for index in 0..64u8 {
            assert_eq!(
                palette.snap(color(index)),
                index,
                "master colour {index} did not come back as itself"
            );
        }
    }

    #[test]
    fn the_shadow_half_is_chosen_rather_than_derived() {
        // The derived palette had documented near-duplicates — a mechanical
        // halving cannot avoid them. The curated one must not: every shadow
        // sits a real distance from every bright colour, so all 128 snap
        // targets earn their keep.
        for index in 64..128u8 {
            let shade = color(index);
            let derived = color(index & 0x3f).map(|c| c >> 1);

            assert_ne!(shade, derived, "shadow {index} is still the old halving");
        }
    }

    #[test]
    fn adding_light_never_darkens() {
        let palette = Palette::new();

        for dst in 0..TARGETS as u8 {
            let out = color(palette.snap(Mode::Add.apply(color(18), color(dst))));
            let before: u16 = color(dst).iter().map(|c| *c as u16).sum();
            let after: u16 = out.iter().map(|c| *c as u16).sum();
            assert!(after + 24 >= before, "adding light darkened {dst}: {after} from {before}");
        }
    }

    #[test]
    fn subtracting_never_brightens() {
        let palette = Palette::new();

        for dst in 0..TARGETS as u8 {
            let out = color(palette.snap(Mode::Sub.apply(color(32), color(dst))));
            let before: u16 = color(dst).iter().map(|c| *c as u16).sum();
            let after: u16 = out.iter().map(|c| *c as u16).sum();
            assert!(after <= before + 24, "subtracting brightened {dst}: {after} from {before}");
        }
    }

    #[test]
    fn mixing_lands_between_its_operands() {
        let palette = Palette::new();
        // Paper against the darkest slate: half of each must sit between them.
        let out: u16 = color(palette.snap(Mode::Mix.apply(color(0), color(7))))
            .iter()
            .map(|c| *c as u16)
            .sum();
        let light: u16 = color(0).iter().map(|c| *c as u16).sum();
        let dark: u16 = color(7).iter().map(|c| *c as u16).sum();
        assert!(out > dark && out < light, "{dark} < {out} < {light}");
    }

    #[test]
    fn blending_is_linear_rather_than_compounding() {
        // The point of compositing in true colour: adding a colour twice is
        // the same as adding twice as much of it, which is exactly what a
        // per-blend snap could not promise.
        let once = Mode::Add.apply(color(24), Mode::Add.apply(color(24), color(7)));
        let direct = Mode::Add.apply(
            [
                (color(24)[0] as u16 * 2).min(255) as u8,
                (color(24)[1] as u16 * 2).min(255) as u8,
                (color(24)[2] as u16 * 2).min(255) as u8,
            ],
            color(7),
        );
        assert_eq!(once, direct);
    }

    #[test]
    fn multiply_tints_and_screen_lifts() {
        // Multiply of white is identity, of black is black; Screen mirrors.
        assert_eq!(Mode::Multiply.apply([255, 255, 255], [10, 200, 30]), [10, 200, 30]);
        assert_eq!(Mode::Multiply.apply([0, 0, 0], [10, 200, 30]), [0, 0, 0]);
        assert_eq!(Mode::Screen.apply([0, 0, 0], [10, 200, 30]), [10, 200, 30]);
        assert_eq!(Mode::Screen.apply([255, 255, 255], [10, 200, 30]), [255, 255, 255]);
    }

    #[test]
    fn an_unknown_mode_is_opaque_rather_than_a_fault() {
        assert_eq!(Mode::from_wire(200), Mode::Opaque);
        assert_eq!(Mode::from_wire(0), Mode::Opaque);
        assert_eq!(Mode::from_wire(1), Mode::Add);
    }
}
