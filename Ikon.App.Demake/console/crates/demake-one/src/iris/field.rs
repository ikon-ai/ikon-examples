//! The lattice: the one thing a surface program cannot express for itself.
//!
//! Value noise, Perlin, fBm and Worley all need a hash, four corner samples and
//! an interpolation, which is far more than a few bytes of coordinate
//! arithmetic. Everything else with a shape — a brick, a checker, a disc — is
//! arithmetic and belongs to the cart. These four are silicon.
//!
//! They live here rather than inside one unit because two copies of a hash is
//! precisely the drift this crate exists to prevent.

use super::fx::{clamp01, floor, frac, lerp, mul, smooth, sqrt, unit, HALF, ONE};

/// The eight gradient directions a lattice corner may take. A table rather than
/// an angle because four implementations have to agree bit for bit, and a
/// transcendental is what they would disagree about.
const GRAD_X: [i32; 8] = [1, -1, 1, -1, 1, -1, 0, 0];
const GRAD_Y: [i32; 8] = [1, 1, -1, -1, 0, 0, 1, -1];

const fn wrap(i: i32, n: i32) -> i32 {
    ((i % n) + n) % n
}

fn hash_bits(x: i32, y: i32, period: i32, seed: i32) -> i32 {
    let h = wrap(x, period)
        .wrapping_mul(374761393)
        .wrapping_add(wrap(y, period).wrapping_mul(668265263))
        .wrapping_add(seed.wrapping_mul(1274126177));
    let h = (h ^ (h >> 13)).wrapping_mul(1274126177);
    h ^ (h >> 16)
}

/// Sixteen bits of hash for a lattice corner, wrapped to the period so a
/// surface can repeat on its own boundary.
pub fn hash(x: i32, y: i32, period: i32, seed: i32) -> i32 {
    hash_bits(x, y, period, seed) & 0xFFFF
}

fn dot(x: i32, y: i32, period: i32, seed: i32, dx: i32, dy: i32) -> i32 {
    let g = (hash_bits(x, y, period, seed) & 7) as usize;
    GRAD_X[g] * dx + GRAD_Y[g] * dy
}

/// Parameter bytes after the opcode. `ramp` is variable and handled at load.

/// Value noise: hashed corners, smoothly interpolated. `period` is the
/// feature SCALE: the lattice spans `period` tiles and holds `cells` cells,
/// so features are `period/cells` tiles apart and the field repeats every
/// `period` tiles. Structure larger than a tile is the entire reason a
/// world-coordinate surface exists.
pub fn value(cells: u8, seed: u8, period: u8, x: i32, y: i32) -> i32 {
    let n = (cells as i32).max(1);
    let per = (period as i32).max(1);
    let w = n;
    let (fx, fy) = (x / per * n, y / per * n);
    let (ix, iy) = (floor(fx), floor(fy));
    let tx = smooth(frac(fx));
    let ty = smooth(frac(fy));
    let seed = seed as i32;

    lerp(
        lerp(hash(ix, iy, w, seed), hash(ix + 1, iy, w, seed), tx),
        lerp(hash(ix, iy + 1, w, seed), hash(ix + 1, iy + 1, w, seed), tx),
        ty,
    )
}

/// Gradient noise. The gradient comes from a table indexed by three bits of
/// the hash, never from an angle — a transcendental is what implementations
/// disagree about in the last bit.
pub fn perlin(cells: i32, seed: i32, period: i32, x: i32, y: i32) -> i32 {
    let n = cells.max(1);
    let per = period.max(1);
    let w = n;
    let (fx, fy) = (x / per * n, y / per * n);
    let (ix, iy) = (floor(fx), floor(fy));
    let (dx, dy) = (frac(fx), frac(fy));
    let tx = smooth(dx);
    let ty = smooth(dy);

    let v = lerp(
        lerp(dot(ix, iy, w, seed, dx, dy), dot(ix + 1, iy, w, seed, dx - ONE, dy), tx),
        lerp(
            dot(ix, iy + 1, w, seed, dx, dy - ONE),
            dot(ix + 1, iy + 1, w, seed, dx - ONE, dy - ONE),
            tx,
        ),
        ty,
    );

    clamp01(mul(v, 45875) + HALF)
}

/// Octaves of [`perlin`] at doubling frequency and falling weight. The one
/// composite that stays in silicon: a fixed loop over the irreducible
/// primitive rather than a shape, and the workhorse of every real surface.
pub fn fbm(p: &[u8], x: i32, y: i32) -> i32 {
    let (cells, seed, octaves, period) = (p[0], p[1], p[2], p[4]);
    let count = (octaves as usize).clamp(1, 6);
    let gain = unit(p[3]);
    let mut weight = ONE;
    let mut total: i64 = 0;
    let mut sum: i64 = 0;

    for i in 0..count {
        let layer = perlin(
            (cells as i32).max(1) << i,
            seed as i32 + i as i32 * 7919,
            period as i32,
            x,
            y,
        );
        sum += (layer as i64 * weight as i64) >> 16;
        total += weight as i64;
        weight = mul(weight, gain);
    }

    (sum * ONE as i64 / total) as i32
}

/// Worley distance: how far this point is from the nearest jittered cell
/// centre. The cell is HASHED wrapped and MEASURED unwrapped, so the surface
/// repeats on its period while the distance stays continuous across the join.
pub fn cells(cells: u8, seed: u8, jitter: u8, period: u8, x: i32, y: i32) -> i32 {
    let n = (cells as i32).max(1);
    let per = (period as i32).max(1);
    let w = n;
    let jitter = jitter as i32 * (ONE / 128);
    let seed = seed as i32;
    let (fx, fy) = (x / per * n, y / per * n);
    let (ix, iy) = (floor(fx), floor(fy));
    let mut nearest = i32::MAX;

    for oy in -1..=1 {
        for ox in -1..=1 {
            let cx = ix + ox;
            let cy = iy + oy;

            // Hash the WRAPPED cell so the material repeats on its own
            // period, but measure to the unwrapped position so the distance
            // stays continuous across the join.
            let px = (cx << 16) + HALF + mul(hash(cx, cy, w, seed) - HALF, jitter);
            let py = (cy << 16) + HALF + mul(hash(cx, cy, w, seed + 6151) - HALF, jitter);
            let ax = fx - px;
            let ay = fy - py;
            let d = mul(ax, ax) + mul(ay, ay);

            if d < nearest {
                nearest = d;
            }
        }
    }

    clamp01(sqrt(nearest))
}
