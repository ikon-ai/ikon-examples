//! Tile ROM and map RAM — what the cart supplies and what the frame edits.
//!
//! A cart ships a sheet of tiles (four bits per pixel, one byte each, tile
//! major) and a default palette bank per tile. On top of that sit up to four
//! map layers of tile indices, which are **RAM**: `MAP_SET`, `MAP_ROW` and
//! `MAP_SHIFT` write them and the writes persist across frames.
//!
//! That persistence is why the map ops are applied the moment a frame arrives
//! rather than when it is drawn. The render path coalesces to the newest frame,
//! which is right for registers — a scroll position that arrives twice is the
//! same scroll position — and fatally wrong for RAM: a coalesced-away
//! `MAP_SHIFT` desyncs the world from the cart's idea of it until something
//! rewrites every row.

use alloc::vec;
use alloc::vec::Vec;

use crate::iris::command::{Command, Decoder};
use crate::iris::surface;
use crate::spec::EMPTY_TILE;

/// What a layer IS. A cell never decides this; the layer does.
///
/// A tile layer carries a map of sheet indices — authored art, structures,
/// objects. A surface layer carries no map at all: one material evaluated at
/// every world coordinate it covers, masked or not. A region layer is never
/// drawn — it is the world's logical truth, and the mask source surface
/// layers carve their extent from.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum LayerKind {
    /// A map of sheet indices: authored art, structures, objects.
    Tiles,
    /// One material, evaluated at every world coordinate it covers. No map.
    Surface,
    /// Never drawn: the world's logical truth, and the mask source.
    Region,
}

/// A layer's declaration: its kind, and for a surface layer the material it
/// fills with and the region mask that bounds it.
#[derive(Clone, Copy)]
pub struct LayerMeta {
    /// What this layer is.
    pub kind: LayerKind,
    /// The material cell (bit 15 | bank | surface) a surface layer fills with.
    pub fill: u16,
    /// Index of the region layer that masks this one, or none.
    pub mask_layer: Option<u8>,
    /// Bit N set = draw where the region id is N. Sixteen region classes.
    pub mask_set: u16,
    /// TRIM: ink band width at the mask edge, in coverage units (0 = off).
    pub trim_width: u8,
    /// TRIM: the bank slot the band draws with.
    pub trim_ink: u8,
    /// TRIM: ornament amplitude modulating the band's threshold.
    pub trim_orn: u8,
    /// TRIM: ornament wavelength in tiles.
    pub trim_period: u8,
    /// Which bend this layer is seen through.
    pub bend: u8,
}

impl LayerKind {
    /// The wire's byte for a kind; anything unknown lands on `Tiles`, which
    /// draws nothing surprising.
    pub fn from_wire(kind: u8) -> Self {
        match kind {
            1 => LayerKind::Surface,
            2 => LayerKind::Region,
            _ => LayerKind::Tiles,
        }
    }
}

impl LayerMeta {
    fn tiles() -> Self {
        Self {
            kind: LayerKind::Tiles,
            fill: 0,
            mask_layer: None,
            mask_set: 0,
            trim_width: 0,
            trim_ink: 0,
            trim_orn: 0,
            trim_period: 0,
            bend: 0,
        }
    }
}

/// Map layers IRIS can hold. The cart message refuses to carry more.
///
/// Eight, and the surfaces paid for it. A layer is map RAM — two hundred
/// squares of it is eighty kilobytes — so layers were always the expensive
/// resource, not the cheap one. Weaving materials at world coordinates deleted
/// a quarter megabyte of sprite sheet, which buys three more layers and leaves
/// change.
///
/// Eight is also what terrain-as-a-STACK needs to be worth having: a coast is
/// water, sand and grass before anything stands on it, and four left nothing
/// for the things that do. It stays a power of two because the copper masks
/// the layer index rather than branching on it.
pub const MAX_LAYERS: usize = 8;

/// A cell whose top bit is set does not index the sheet. It names a SURFACE and
/// a bank, and IRIS weaves it at that cell's own world coordinate — which is
/// the whole point of carrying a surface unit, and what it was not doing.
///
/// Low five bits are the surface, the next five the bank. A cart ships
/// thirty-two surfaces of sixty-four bytes; a two-hundred-square world is
/// forty thousand cells, and no sheet of a thousand tiles was ever going to
/// hold it.
pub const PROCEDURAL: u16 = 0x8000;

/// Surfaces a cart may hold, matching the authoring side's own limit.
pub const MAX_SURFACES: usize = 32;


/// The cart's graphics memory.
pub struct Vram {
    tile_size: usize,
    tile_count: usize,
    pixels: Vec<u8>,
    tile_banks: Vec<u8>,
    map_width: usize,
    map_height: usize,
    layers: Vec<Vec<u16>>,
    /// Scratch for [`Vram::shift`], so a shifting layer never allocates.
    scratch: Vec<u16>,
    meta: Vec<LayerMeta>,
    surfaces: Vec<Option<surface::Program>>,
    /// One tile of weave, overwritten per cell per frame. IRIS computes; it
    /// does not remember. A cache here would spend the timeline's scarce
    /// resource to save its free one, and an animated surface would defeat it
    /// by construction anyway.
    weave: Vec<u8>,
}

impl Vram {
    /// Empty memory with a given geometry. Every cell starts empty, not tile 0
    /// — an unwritten map has to be see-through or every layer above the
    /// bottom one would paint over the ones below it.
    pub fn new(tile_size: usize, map_width: usize, map_height: usize, layers: usize) -> Self {
        let cells = map_width * map_height;
        let layers = layers.min(MAX_LAYERS);

        Self {
            tile_size,
            tile_count: 0,
            pixels: Vec::new(),
            tile_banks: Vec::new(),
            map_width,
            map_height,
            layers: vec![vec![EMPTY_TILE; cells]; layers],
            scratch: vec![0; cells],
            meta: vec![LayerMeta::tiles(); layers],
            surfaces: (0..MAX_SURFACES).map(|_| None).collect(),
            weave: vec![0; tile_size * tile_size],
        }
    }

    /// Load the tile sheet and each tile's default palette bank.
    ///
    /// The tile count follows from how much sheet there is, not from a field
    /// that could disagree with it.
    pub fn load_tiles(&mut self, pixels: &[u8], banks: &[u8]) {
        let per_tile = self.tile_size * self.tile_size;
        self.pixels.clear();
        self.pixels.extend_from_slice(pixels);
        self.tile_banks.clear();
        self.tile_banks.extend_from_slice(banks);
        self.tile_count = pixels.len().checked_div(per_tile).unwrap_or(0);
    }

    /// Seed one layer's cells.
    pub fn load_layer(&mut self, layer: usize, cells: &[u16]) {
        if let Some(target) = self.layers.get_mut(layer) {
            let take = cells.len().min(target.len());
            target[..take].copy_from_slice(&cells[..take]);
        }
    }

    /// Tile edge in pixels.
    pub fn tile_size(&self) -> usize {
        self.tile_size
    }

    /// How many tiles the sheet holds.
    pub fn tile_count(&self) -> usize {
        self.tile_count
    }

    /// Map width in cells.
    pub fn map_width(&self) -> usize {
        self.map_width
    }

    /// Map height in cells.
    pub fn map_height(&self) -> usize {
        self.map_height
    }

    /// How many layers this cart has.
    pub fn layer_count(&self) -> usize {
        self.layers.len()
    }

    /// One tile's palette slots, or `None` past the end of the sheet.
    pub fn tile(&self, index: u16) -> Option<&[u8]> {
        let index = index as usize;

        if index >= self.tile_count {
            return None;
        }

        let per_tile = self.tile_size * self.tile_size;
        self.pixels.get(index * per_tile..(index + 1) * per_tile)
    }

    /// Load the cart's surface programs: a count, then each program's length
    /// and bytes. A thousand bytes of arithmetic in place of a sheet.
    pub fn load_surfaces(&mut self, blob: &[u8]) {
        for slot in self.surfaces.iter_mut() {
            *slot = None;
        }

        let Some((&count, mut rest)) = blob.split_first() else {
            return;
        };

        for index in 0..(count as usize).min(MAX_SURFACES) {
            let Some((&len, tail)) = rest.split_first() else {
                return;
            };

            let len = len as usize;

            if tail.len() < len {
                return;
            }

            // A surface the unit refuses is left empty rather than faulting the
            // frame: a cart from a later chip should lose a material, not its
            // picture.
            self.surfaces[index] = surface::Program::load(&tail[..len]).ok();
            rest = &tail[len..];
        }
    }

    /// A layer's live cells, empty when it holds none.
    pub fn layer_cells(&self, layer: usize) -> &[u16] {
        self.layers.get(layer).map(|cells| cells.as_slice()).unwrap_or(&[])
    }

    /// Declare what a layer is. The wire calls this once per layer at load.
    /// Rewrite a layer's TRIM registers. Kept apart from the meta write so a
    /// copper-style per-frame trim change does not have to restate the mask.
    pub fn set_layer_trim(&mut self, layer: usize, width: u8, ink: u8, orn: u8, period: u8) {
        if layer < self.meta.len() {
            self.meta[layer].trim_width = width;
            self.meta[layer].trim_ink = ink;
            self.meta[layer].trim_orn = orn;
            self.meta[layer].trim_period = period;
        }
    }

    /// Declare a layer: its kind, the material a surface fills with, the
    /// region mask that bounds it (negative for none), and its bend.
    pub fn set_layer_meta(&mut self, layer: usize, kind: LayerKind, fill: u16, mask_layer: i32, mask_set: u16, bend: u8) {
        if layer < self.meta.len() {
            // A meta rewrite keeps the trim: the two are separate register
            // sets, and a scene that redresses its layers restates trim
            // itself.
            self.meta[layer] = LayerMeta {
                kind,
                fill,
                mask_layer: (mask_layer >= 0).then_some(mask_layer as u8),
                mask_set,
                bend: bend & 7,
                ..self.meta[layer]
            };
        }
    }

    /// A layer's declaration, tile-kind when it was never declared.
    pub fn layer_meta(&self, layer: usize) -> LayerMeta {
        self.meta.get(layer).copied().unwrap_or_else(LayerMeta::tiles)
    }

    /// Whether a surface layer covers this PIXEL, by its region mask.
    ///
    /// The indicator — "is this cell's region in the set" — is sampled at the
    /// four nearest cell centres and interpolated, so the mask edge lands
    /// between cells with sub-cell precision instead of on the cell grid. The
    /// surface's own transparent ramp slots then texture that edge.
    pub fn mask_covers(&self, meta: &LayerMeta, px: i32, py: i32) -> bool {
        let Some(mask_layer) = meta.mask_layer else {
            return true;
        };

        let Some(cells) = self.layers.get(mask_layer as usize) else {
            return true;
        };

        let ts = self.tile_size as i32;
        let w = self.map_width as i32;
        let h = self.map_height as i32;
        // Pixel centre in cell space, minus half a cell so the four samples
        // straddle it. Q16.16.
        let fx = ((px * 2 + 1) << 15) / ts - (1 << 15);
        let fy = ((py * 2 + 1) << 15) / ts - (1 << 15);
        let cx = fx >> 16;
        let cy = fy >> 16;
        let ux = fx & 0xFFFF;
        let uy = fy & 0xFFFF;
        let inside = |x: i32, y: i32| -> i64 {
            let x = x.rem_euclid(w);
            let y = y.rem_euclid(h);
            let region = cells[(y * w + x) as usize] & 0x0F;
            i64::from(meta.mask_set >> region & 1)
        };
        let top = inside(cx, cy) * i64::from(0x10000 - ux) + inside(cx + 1, cy) * i64::from(ux);
        let bottom =
            inside(cx, cy + 1) * i64::from(0x10000 - ux) + inside(cx + 1, cy + 1) * i64::from(ux);
        let cover = (top * i64::from(0x10000 - uy) + bottom * i64::from(uy)) >> 16;

        cover >= 0x8000
    }

    /// True when this cell is woven rather than looked up.
    pub fn is_procedural(cell: u16) -> bool {
        cell != EMPTY_TILE && cell & PROCEDURAL != 0
    }

    /// The pixels a cell shows — the sheet for an ordinary tile, and for a
    /// procedural one the surface woven AT THAT CELL'S WORLD COORDINATE.
    ///
    /// This is what the surface unit is for, and until now nothing called it:
    /// the authoring side wove a handful of tiles and shipped the pixels, so a
    /// forty-thousand-cell world showed a few hundred distinct tiles and every
    /// coastline repeated. Woven here, no two cells are alike.
    pub fn cell_pixels(&mut self, cell: u16, cell_x: i32, cell_y: i32, t: i32) -> Option<&[u8]> {
        if !Self::is_procedural(cell) {
            return self.tile(cell);
        }

        let program = self.surfaces.get((cell & 0x1F) as usize)?.as_ref()?;

        // The unit takes world coordinates in Q16.16, not tile indices: a raw
        // index puts every cell within one unit of the origin, and every tile
        // on the map weaves the same pixels.
        program.weave_at(
            self.tile_size,
            cell_x.wrapping_mul(crate::iris::fx::ONE),
            cell_y.wrapping_mul(crate::iris::fx::ONE),
            t,
            &mut self.weave,
        );

        // The weave emits ramp POSITIONS — the frozen ABI says so, because a
        // ramp may name one colour twice and reading it back by value would
        // lose the repeat. The blitter wants bank slots; the ramp's own table
        // maps one to the other here, at the boundary.
        let slots = self.surfaces[(cell & 0x1F) as usize].as_ref()?.slots();

        for slot in self.weave.iter_mut() {
            *slot = slots.get(*slot as usize).copied().unwrap_or(0);
        }

        Some(&self.weave)
    }

    /// A computed sprite's pixels: the surface woven in the sprite's OWN
    /// frame — 0..1 across its side — at its own moment.
    pub fn sprite_pixels(&mut self, fill: u16, side: usize, t: i32) -> Option<&[u8]> {
        let program = self.surfaces.get((fill & 0x1F) as usize)?.as_ref()?;

        if self.weave.len() < side * side {
            self.weave.resize(side * side, 0);
        }

        program.weave_at(side, 0, 0, t, &mut self.weave[..side * side]);
        let slots = self.surfaces[(fill & 0x1F) as usize].as_ref()?.slots();

        for px in self.weave[..side * side].iter_mut() {
            *px = slots.get(*px as usize).copied().unwrap_or(0);
        }

        Some(&self.weave[..side * side])
    }

    /// The bank a cell colours through — carried in the cell for a procedural
    /// one, since it has no entry in the sheet's bank table.
    pub fn cell_bank(&self, cell: u16) -> u8 {
        if Self::is_procedural(cell) {
            ((cell >> 5) & 0x1F) as u8
        } else {
            self.default_bank(cell)
        }
    }

    /// The palette bank a tile uses when a sprite does not name one.
    pub fn default_bank(&self, index: u16) -> u8 {
        self.tile_banks.get(index as usize).copied().unwrap_or(0) & 0x1f
    }

    /// The tile at a map cell, wrapping in both axes.
    ///
    /// The plane repeats because scroll is unbounded: a layer that ran out of
    /// map would tear a hole in the picture instead of scrolling, and per-line
    /// parallax would be unusable.
    pub fn cell(&self, layer: usize, x: i32, y: i32) -> u16 {
        if self.map_width == 0 || self.map_height == 0 {
            return EMPTY_TILE;
        }

        let Some(cells) = self.layers.get(layer) else {
            return EMPTY_TILE;
        };

        let tx = x.rem_euclid(self.map_width as i32) as usize;
        let ty = y.rem_euclid(self.map_height as i32) as usize;
        cells.get(ty * self.map_width + tx).copied().unwrap_or(EMPTY_TILE)
    }

    /// Write one cell. Out-of-range writes are dropped, not wrapped — a cart
    /// addressing past its own map has a bug, and wrapping would hide it.
    pub fn set_cell(&mut self, layer: usize, x: usize, y: usize, tile: u16) {
        if x >= self.map_width || y >= self.map_height {
            return;
        }

        let width = self.map_width;

        if let Some(cells) = self.layers.get_mut(layer) {
            if let Some(cell) = cells.get_mut(y * width + x) {
                *cell = tile;
            }
        }
    }

    /// Write a run of cells starting at the left edge of a row.
    pub fn set_row(&mut self, layer: usize, y: usize, row: &[u16]) {
        if y >= self.map_height {
            return;
        }

        let width = self.map_width;

        if let Some(cells) = self.layers.get_mut(layer) {
            let take = row.len().min(width);
            let at = y * width;
            cells[at..at + take].copy_from_slice(&row[..take]);
        }
    }

    /// Roll a whole layer, wrapping at both edges.
    pub fn shift(&mut self, layer: usize, dx: i32, dy: i32) {
        if layer >= self.layers.len() || self.map_width == 0 || self.map_height == 0 {
            return;
        }

        let (w, h) = (self.map_width as i32, self.map_height as i32);
        let cells = &self.layers[layer];

        for y in 0..h {
            let sy = (y - dy).rem_euclid(h) as usize;

            for x in 0..w {
                let sx = (x - dx).rem_euclid(w) as usize;
                self.scratch[y as usize * self.map_width + x as usize] =
                    cells[sy * self.map_width + sx];
            }
        }

        self.layers[layer].copy_from_slice(&self.scratch);
    }

    /// Apply a frame's map RAM traffic, and nothing else.
    ///
    /// Call this on arrival, once per frame, before any coalescing.
    pub fn apply_map_ops(&mut self, commands: &[u8]) {
        for command in Decoder::new(commands) {
            match command {
                Command::MapSet { layer, x, y, tile } => {
                    self.set_cell(layer as usize, x as usize, y as usize, tile);
                }

                Command::MapRow { layer, y, cells } => {
                    let count = (cells.len() / 2).min(self.map_width);

                    for index in 0..count {
                        let tile = u16::from_le_bytes([cells[index * 2], cells[index * 2 + 1]]);
                        self.set_cell(layer as usize, index, y as usize, tile);
                    }
                }

                Command::MapShift { layer, dx, dy } => {
                    self.shift(layer as usize, dx as i32, dy as i32);
                }

                _ => {}
            }
        }
    }
}

#[cfg(test)]
mod tests {
    /// `x`, scaled so one ramp step spans a tile, then a four-slot ramp:
    /// x · 0.25 → ramp{1,2,3,4}, dither 0, probes 1. Assembled by hand because
    /// programs arrive as bytes — the assembler lives on the authoring side.
    fn ramp_of_x() -> alloc::vec::Vec<u8> {
        alloc::vec![0x00, 0x32, 8, 0x70, 4, 1, 2, 3, 4, 0, 1]
    }

    fn with_surface() -> Vram {
        let mut vram = Vram::new(16, 8, 8, 1);
        let code = ramp_of_x();
        let mut blob = alloc::vec![1u8, code.len() as u8];
        blob.extend_from_slice(&code);
        vram.load_surfaces(&blob);
        vram
    }

    #[test]
    fn a_region_mask_bounds_a_surface_layer_between_cell_centres() {
        let mut vram = Vram::new(16, 8, 8, 2);
        // Left half of the world is region 1, right half region 0.
        let mut regions = [0u16; 64];

        for y in 0..8 {
            for x in 0..4 {
                regions[y * 8 + x] = 1;
            }
        }

        vram.load_layer(0, &regions);
        vram.set_layer_meta(0, LayerKind::Region, 0, -1, 0, 0);
        vram.set_layer_meta(1, LayerKind::Surface, PROCEDURAL, 0, 1 << 1, 0);
        let meta = vram.layer_meta(1);

        assert!(vram.mask_covers(&meta, 8, 64), "deep inside the region");
        assert!(!vram.mask_covers(&meta, 120, 64), "deep outside it");
        // The edge falls between the centres of cells 3 and 4 — at pixel 56
        // the indicator is half of each, and the boundary sits there rather
        // than snapping to the cell grid.
        assert!(vram.mask_covers(&meta, 55, 64));
        assert!(!vram.mask_covers(&meta, 72, 64));
    }

    #[test]
    fn a_procedural_cell_is_woven_at_its_own_world_coordinate() {
        // The whole point of carrying a surface unit, and what it did not do:
        // the authoring side wove a handful of tiles and shipped the pixels, so
        // a forty-thousand-cell world showed a few hundred distinct tiles.
        let mut vram = with_surface();
        let near = vram.cell_pixels(PROCEDURAL, 0, 0, 0).expect("weaves").to_vec();
        let far = vram.cell_pixels(PROCEDURAL, 3, 0, 0).expect("weaves").to_vec();

        assert_ne!(near, far, "two cells three tiles apart wove the same pixels");
    }

    #[test]
    fn recomputing_a_cell_is_deterministic() {
        // There is no cache to hit: the same cell at the same time weaves the
        // same bytes because the arithmetic does, or a still screen shimmers.
        let mut vram = with_surface();
        let first = vram.cell_pixels(PROCEDURAL, 2, 5, 7).expect("weaves").to_vec();
        let again = vram.cell_pixels(PROCEDURAL, 2, 5, 7).expect("weaves").to_vec();

        assert_eq!(first, again);
    }

    #[test]
    fn time_is_a_coordinate() {
        // t, ramp{1,2}: at t=0 the accumulator is zero, deep past one second it
        // clamps high — the same cell at two times weaves differently, which is
        // what an animation is.
        let mut vram = Vram::new(16, 8, 8, 1);
        let code = [0x03u8, 0x70, 2, 1, 2, 0, 1];
        let mut blob = alloc::vec![1u8, code.len() as u8];
        blob.extend_from_slice(&code);
        vram.load_surfaces(&blob);
        let before = vram.cell_pixels(PROCEDURAL, 0, 0, 0).expect("weaves").to_vec();
        let after = vram.cell_pixels(PROCEDURAL, 0, 0, 2 << 16).expect("weaves").to_vec();

        assert_ne!(before, after, "time moved and nothing changed");
    }

    #[test]
    fn a_cell_carries_its_own_bank() {
        assert_eq!(Vram::cell_bank(&Vram::new(16, 1, 1, 1), PROCEDURAL | (9 << 5) | 3), 9);
        assert!(Vram::is_procedural(PROCEDURAL));
        assert!(!Vram::is_procedural(EMPTY_TILE));
        assert!(!Vram::is_procedural(7));
    }

    use super::*;

    fn vram() -> Vram {
        let mut vram = Vram::new(2, 4, 3, 2);
        // Four 2x2 tiles: slots 0..3 filled so a tile is identifiable.
        vram.load_tiles(&[0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3], &[0, 1, 2, 7]);
        vram
    }

    #[test]
    fn the_tile_count_follows_the_sheet() {
        let vram = vram();
        assert_eq!(vram.tile_count(), 4);
        assert_eq!(vram.tile(1), Some(&[1u8, 1, 1, 1][..]));
        assert!(vram.tile(4).is_none(), "read past the end of the sheet");
    }

    #[test]
    fn a_tile_bank_is_three_bits() {
        let vram = vram();
        assert_eq!(vram.default_bank(3), 7);
        // Past the sheet there is no attribute either — bank 0, not a panic.
        assert_eq!(vram.default_bank(99), 0);
    }

    #[test]
    fn an_unwritten_map_is_empty_not_tile_zero() {
        let vram = vram();

        for y in 0..3 {
            for x in 0..4 {
                assert_eq!(vram.cell(0, x, y), EMPTY_TILE);
            }
        }
    }

    #[test]
    fn the_plane_repeats_in_both_axes() {
        let mut vram = vram();
        vram.set_cell(0, 0, 0, 9);

        assert_eq!(vram.cell(0, 0, 0), 9);
        assert_eq!(vram.cell(0, 4, 3), 9, "did not wrap forwards");
        assert_eq!(vram.cell(0, -4, -3), 9, "did not wrap backwards");
        // The classic sign bug: -1 % 4 is -1 in C, and indexing with it either
        // panics or reads the wrong row.
        assert_eq!(vram.cell(0, -1, 0), vram.cell(0, 3, 0));
    }

    #[test]
    fn a_write_past_the_map_is_dropped() {
        let mut vram = vram();
        vram.set_cell(0, 4, 0, 9);
        vram.set_cell(0, 0, 3, 9);

        // Nothing wrapped into a cell that a later read would find.
        assert_eq!(vram.cell(0, 0, 0), EMPTY_TILE);
        assert_eq!(vram.cell(0, 0, 1), EMPTY_TILE);
    }

    #[test]
    fn the_layers_are_independent() {
        let mut vram = vram();
        vram.set_cell(0, 1, 1, 5);

        assert_eq!(vram.cell(0, 1, 1), 5);
        assert_eq!(vram.cell(1, 1, 1), EMPTY_TILE);
        // A cart with two layers writing a third writes nothing at all.
        vram.set_cell(2, 1, 1, 5);
        assert_eq!(vram.layer_count(), 2);
    }

    #[test]
    fn a_row_write_stops_at_the_map_edge() {
        let mut vram = vram();
        vram.set_row(0, 1, &[1, 2, 3, 4, 5, 6]);

        assert_eq!(vram.cell(0, 0, 1), 1);
        assert_eq!(vram.cell(0, 3, 1), 4);
        // The overflow must not have run into the next row.
        assert_eq!(vram.cell(0, 0, 2), EMPTY_TILE);
    }

    #[test]
    fn a_shift_rolls_and_wraps() {
        let mut vram = vram();
        vram.set_row(0, 0, &[1, 2, 3, 4]);
        vram.shift(0, 1, 0);

        assert_eq!(vram.cell(0, 0, 0), 4, "the right edge did not come round");
        assert_eq!(vram.cell(0, 1, 0), 1);
        assert_eq!(vram.cell(0, 3, 0), 3);
    }

    #[test]
    fn a_shift_moves_rows_too() {
        let mut vram = vram();
        vram.set_row(0, 0, &[1, 2, 3, 4]);
        vram.shift(0, 0, -1);

        assert_eq!(vram.cell(0, 0, 2), 1, "the row did not wrap to the bottom");
        assert_eq!(vram.cell(0, 0, 0), EMPTY_TILE);
    }

    #[test]
    fn a_shift_of_nothing_changes_nothing() {
        let mut vram = vram();
        vram.set_row(0, 0, &[1, 2, 3, 4]);
        vram.shift(0, 0, 0);

        assert_eq!(vram.cell(0, 2, 0), 3);
    }

    #[test]
    fn map_ops_come_off_the_wire() {
        let mut vram = vram();
        // MAP_SET layer 0, (2,1) = tile 7, then MAP_SHIFT layer 0 by (1,0).
        let stream = [0x08, 0x00, 0x02, 0x01, 0x07, 0x00, 0x0A, 0x00, 0x01, 0x00];
        vram.apply_map_ops(&stream);

        assert_eq!(vram.cell(0, 3, 1), 7, "the set did not land, or the shift did not move it");
    }

    #[test]
    fn a_row_op_lands_whole_or_not_at_all() {
        let mut vram = vram();
        // MAP_ROW layer 0, y 0, three cells promised, two supplied. Half a row
        // of a scrolling world is worse than none: the missing cells would read
        // as solid ground the player then falls through.
        let stream = [0x09, 0x00, 0x00, 0x03, 0x01, 0x00, 0x02, 0x00];
        vram.apply_map_ops(&stream);

        assert_eq!(vram.cell(0, 0, 0), EMPTY_TILE, "a truncated row was applied");

        let stream = [0x09, 0x00, 0x00, 0x03, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00];
        vram.apply_map_ops(&stream);

        assert_eq!(vram.cell(0, 0, 0), 1);
        assert_eq!(vram.cell(0, 2, 0), 3);
        assert_eq!(vram.cell(0, 3, 0), EMPTY_TILE, "the row ran past what it promised");
    }

    #[test]
    fn drawing_commands_are_not_map_ops() {
        let mut vram = vram();
        // A CLS in front of the map op must not stop it being seen.
        let stream = [0x01, 0x05, 0x08, 0x00, 0x01, 0x01, 0x02, 0x00];
        vram.apply_map_ops(&stream);

        assert_eq!(vram.cell(0, 1, 1), 2);
    }
}
