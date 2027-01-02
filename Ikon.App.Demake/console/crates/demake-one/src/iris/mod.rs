//! IRIS: the video chip. It paints a 384x216 raster from tiles, sprites and
//! primitives, and it is the only way this console makes a picture.
//!
//! Three units, one chip, and the division is by WHEN each one runs rather than
//! by what it draws. [`surface`] runs at load: a material program becomes a
//! tile's pixels, once. [`raster`] runs at draw: tiles, sprites and primitives
//! become a frame. [`copper`] runs during the sweep: the registers change
//! between one scanline and the next. A cart reaches all three through the same
//! command stream, which is the point — a surface synthesiser that cannot put
//! its bytes on the bus is a build step wearing a chip's name.
//!
//! There was a second display mode: a beam, two deflection amplifiers and a
//! phosphor, with no framebuffer at all. It went because a display mode is a
//! LOOK baked into silicon — the same mistake as an opcode that knows what a
//! brick wall is, one level up — and a glowing wireframe reads as a different
//! machine from a different decade rather than as another cart for this one.
//! The look survives as a look: a bright ramp and the tube's own bleed.
//!
//! The boundary with the host is an RGBA framebuffer, never a GPU call. What
//! the tube then does to that image — the composite bleed, the halation, the
//! mask — is a shader and stays with whoever owns the screen.

pub mod blend;
pub mod command;
pub mod copper;
pub mod field;
pub mod font;
pub mod frame;
pub mod fx;
pub mod raster;
pub mod surface;
pub mod vram;

pub use blend::{Mode as BlendMode, Palette};
pub use command::{op, Command, Decoder};
pub use copper::Copper;
pub use frame::{Executor, Stats};
pub use raster::{Banks, Framebuffer, PALETTE};
pub use surface::Program as Surface;
pub use vram::Vram;
