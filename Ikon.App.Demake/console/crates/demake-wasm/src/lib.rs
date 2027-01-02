//! The DEMAKE ONE silicon behind a flat ABI.
//!
//! No wasm-bindgen. The host that matters most is an `AudioWorkletGlobalScope`,
//! which has no module loader, no `fetch` and no DOM — bindgen's generated glue
//! assumes all three. What a worklet does have is `WebAssembly.Instance` and a
//! `memory` export, so that is the entire interface: the host instantiates the
//! module, asks once for the addresses of the register page and the audio
//! buffers, and from then on reads and writes memory directly.
//!
//! Which is the honest shape anyway. A console is a register file and some
//! buffers at fixed addresses; this is that, with the addresses handed out at
//! power-on instead of soldered.
//!
//! # Contract
//!
//! 1. [`demake_vox_init`] once. Every buffer is allocated there and never
//!    resized, so **every pointer stays valid for the lifetime of the module**
//!    — ask once and cache. (Growing wasm memory can move the whole heap, so a
//!    host that caches a `Float32Array` view must still re-derive it whenever
//!    `memory.buffer` is detached. Nothing here grows memory after init.)
//! 2. Per displayed frame: write [`demake_vox_page`], then
//!    [`demake_vox_commit`] with the console's frame counter.
//! 3. Per render quantum: optionally fill [`demake_vox_speech`], then
//!    [`demake_vox_render`], then read the four output buffers.
//!
//! Committing and rendering are deliberately separate. Frames arrive off a
//! network and are committed the moment they land; the chip applies them on the
//! audio clock some way behind. That gap is the whole point — see
//! `demake_one::vox::clock`.
//!
//! # Two instances, not two modules
//!
//! The video chip's exports ([`demake_iris_init`] and friends) live in the same
//! module but in a **separate instance**: one on the audio thread holding VOX,
//! one wherever the pictures are drawn holding IRIS. Nothing is shared between
//! them, because nothing can be — a worklet's memory is its own.
//!
//! What crosses is the register page and nothing else. IRIS decodes a frame's
//! command stream, folds out the audio registers it carries, and hands back an
//! encoded page ([`demake_iris_page`]); the host copies those 192 bytes to the
//! audio thread and commits them there. The wire between the two halves of the
//! console is the same wire that runs between the console and its host, which
//! is why there is only one of it to get wrong.

#![allow(clippy::too_many_arguments)]

#![deny(unsafe_code)]

use core::cell::RefCell;

use demake_one::analog::{AnalogAudio, AudioParams};
use demake_one::iris::{Banks, Executor, Framebuffer, Palette, Vram};
use demake_one::iris::vram::LayerKind;
use demake_one::spec::{HEIGHT, VOICES, WIDTH};
use demake_one::vox::speech::SpeechVoice;
use demake_one::vox::{efx, wire, VoxChip};

/// The largest render quantum the console will allocate for. A host asking for
/// more gets clamped rather than a reallocation that would move every pointer
/// it has cached.
pub use demake_one::spec::MAX_BLOCK;

/// How many `u32` counters [`demake_vox_stats`] exposes.
pub const STAT_COUNT: usize = 7;

/// How many `f32` knobs the analog stage exposes, in the order documented on
/// [`abi::demake_analog_params`].
pub const ANALOG_PARAM_COUNT: usize = 11;

/// How many `f32` knobs the speech voice exposes.
pub const SPEECH_VOICE_COUNT: usize = 6;

/// The longest utterance the script buffer holds, in phonemes.
pub const SPEECH_MAX_PHONEMES: usize = 512;

/// One powered-on console.
struct Console {
    chip: VoxChip,
    page: Vec<u8>,
    left: Vec<f32>,
    right: Vec<f32>,
    reverb: Vec<f32>,
    chorus: Vec<f32>,
    meters: Vec<u8>,
    stats: Vec<u32>,
    preset: Vec<u8>,
    analog: AnalogAudio,
    analog_params: Vec<f32>,
    speech_script: Vec<u8>,
    speech_voice: Vec<f32>,
}

impl Console {
    fn new(sample_rate: f32) -> Self {
        Self {
            chip: VoxChip::new(sample_rate),
            page: vec![0; wire::REGISTER_PAGE_BYTES],
            left: vec![0.0; MAX_BLOCK],
            right: vec![0.0; MAX_BLOCK],
            reverb: vec![0.0; MAX_BLOCK],
            chorus: vec![0.0; MAX_BLOCK],
            meters: vec![0; VOICES],
            stats: vec![0; STAT_COUNT],
            preset: vec![0; efx::REVERB_BYTES],
            analog: AnalogAudio::new(sample_rate),
            analog_params: vec![0.0; ANALOG_PARAM_COUNT],
            speech_script: vec![0; SPEECH_MAX_PHONEMES * 2],
            speech_voice: vec![0.0; SPEECH_VOICE_COUNT],
        }
    }
}

/// The longest command stream one frame may carry. The server's own per-frame
/// budgets — sprites, copper writes, map writes — put a real frame an order of
/// magnitude under this; the clamp is here so a corrupt length cannot ask for
/// an allocation instead of being dropped.
pub const MAX_COMMAND_BYTES: usize = 65_536;

/// Staging for one cart blob: a tile sheet, a palette, or one map layer.
pub const MAX_UPLOAD_BYTES: usize = 524_288;

/// How many `u32` counters [`abi::demake_iris_stats`] exposes.
pub const IRIS_STAT_COUNT: usize = 8;

/// One powered-on video chip.
///
/// Deliberately separate from [`Console`]: the two run on different threads and
/// share nothing but the register page that passes between them.
struct Video {
    vram: Vram,
    banks: Banks,
    fb: Framebuffer,
    executor: Executor,
    /// The output stage's snap table, built once at power-on.
    palette: Palette,
    commands: Vec<u8>,
    upload: Vec<u8>,
    cells: Vec<u16>,
    rgba: Vec<u8>,
    page: Vec<u8>,
    stats: Vec<u32>,
}

impl Video {
    fn new() -> Self {
        Self {
            vram: Vram::new(16, 0, 0, 0),
            banks: Banks::new(),
            fb: Framebuffer::new(),
            executor: Executor::new(),
            palette: Palette::new(),
            commands: vec![0; MAX_COMMAND_BYTES],
            upload: vec![0; MAX_UPLOAD_BYTES],
            cells: vec![0; MAX_UPLOAD_BYTES / 2],
            rgba: vec![0; WIDTH * HEIGHT * 4],
            page: vec![0; wire::REGISTER_PAGE_BYTES],
            stats: vec![0; IRIS_STAT_COUNT],
        }
    }
}

thread_local! {
    static CONSOLE: RefCell<Option<Console>> = const { RefCell::new(None) };
    static VIDEO: RefCell<Option<Video>> = const { RefCell::new(None) };
}

/// Run `f` against the console, or return `fallback` if it is not powered on.
///
/// A host that calls out of order gets a defined no-op rather than a trap. On
/// an audio thread a trap is not a diagnostic — it is silence for the lifetime
/// of the node, which is exactly the failure the prototype could not see.
fn with<R>(fallback: R, f: impl FnOnce(&mut Console) -> R) -> R {
    CONSOLE.with(|cell| match cell.borrow_mut().as_mut() {
        Some(console) => f(console),
        None => fallback,
    })
}

/// Run `f` against the video chip, or return `fallback` if it is not powered on.
fn with_video<R>(fallback: R, f: impl FnOnce(&mut Video) -> R) -> R {
    VIDEO.with(|cell| match cell.borrow_mut().as_mut() {
        Some(video) => f(video),
        None => fallback,
    })
}

/// The exported ABI.
///
/// This module carries the crate's one `allow(unsafe_code)`, and it is worth
/// being precise about what that buys. `#[unsafe(no_mangle)]` places a symbol in a
/// namespace the compiler cannot check for collisions — that is the whole of
/// the unsafety here. There is not a raw-pointer dereference anywhere in the
/// crate: the addresses handed out are made safely from `Vec` and are read by
/// the host, never by us. The silicon underneath forbids unsafe outright.
mod abi {
    #![allow(unsafe_code)]

    use super::*;

    /// Power on at the given sample rate. Safe to call again; it resets the chip.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_init(sample_rate: f32) {
        // A host that hands us a nonsense rate would otherwise poison every
        // coefficient on the chip with an infinity or a divide by zero.
        let sample_rate = if sample_rate.is_finite() && sample_rate >= 8000.0 {
            sample_rate
        } else {
            48_000.0
        };

        CONSOLE.with(|cell| *cell.borrow_mut() = Some(Console::new(sample_rate)));
    }

    /// The address of the register page. Write registers here, then commit.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_page() -> *mut u8 {
        with(core::ptr::null_mut(), |console| console.page.as_mut_ptr())
    }

    /// How many bytes the register page is.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_page_bytes() -> u32 {
        wire::REGISTER_PAGE_BYTES as u32
    }

    /// Commit whatever is currently in the register page as frame `seq`.
    ///
    /// `seq` is the console's own frame counter, counting up from power-on and
    /// never reused. It is what places the frame on the playback grid, so a lost
    /// frame leaves a hole rather than letting its successor take the slot.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_commit(seq: u32) {
        with((), |console| {
            let frame = wire::decode(&console.page, seq);
            console.chip.push_frame(frame);
        });
    }

    /// The address of the speech script: `[phoneme id, duration in frames]`
    /// pairs. Write it, then call [`demake_speech_say`].
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_speech_script() -> *mut u8 {
        with(core::ptr::null_mut(), |console| {
            console.speech_script.as_mut_ptr()
        })
    }

    /// The address of the speech voice's six knobs: pitch Hz, throat, mouth,
    /// breath, droop, wobble. Zero-initialised at power-on, and any value left
    /// non-finite falls back to the stock announcer's.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_speech_voice() -> *mut f32 {
        with(core::ptr::null_mut(), |console| {
            console.speech_voice.as_mut_ptr()
        })
    }

    /// Say the first `phonemes` pairs of the script.
    ///
    /// `interrupt` is the one-mouth rule: non-zero abandons whatever is being
    /// said, zero queues behind it.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_speech_say(phonemes: u32, interrupt: u32) {
        with((), |console| {
            let count = (phonemes as usize).min(SPEECH_MAX_PHONEMES);
            let v = &console.speech_voice;
            let default = SpeechVoice::default();
            let pick = |i: usize, fallback: f32| if v[i].is_finite() { v[i] } else { fallback };

            let voice = SpeechVoice {
                pitch_hz: pick(0, default.pitch_hz),
                throat: pick(1, default.throat),
                mouth: pick(2, default.mouth),
                breath: pick(3, default.breath),
                droop: pick(4, default.droop),
                wobble: pick(5, default.wobble),
            };

            let mut pairs = Vec::with_capacity(count);

            for i in 0..count {
                pairs.push((console.speech_script[i * 2], console.speech_script[i * 2 + 1]));
            }

            console.chip.speak(&pairs, voice, interrupt != 0);
        })
    }

    /// Whether the speech channel is mid-utterance.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_speech_active() -> u32 {
        with(0, |console| u32::from(console.chip.is_speaking()))
    }

    /// Render one block. Returns how many samples were actually written, which is
    /// `frames` clamped to [`MAX_BLOCK`].
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_render(frames: u32) -> u32 {
        with(0, |console| {
            let n = (frames as usize).min(MAX_BLOCK);

            if n == 0 {
                return 0;
            }

            let Console {
                chip,
                left,
                right,
                reverb,
                chorus,
                ..
            } = console;

            chip.render(
                &mut left[..n],
                &mut right[..n],
                &mut reverb[..n],
                &mut chorus[..n],
            );

            n as u32
        })
    }

    /// The address of the left output buffer.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_left() -> *mut f32 {
        with(core::ptr::null_mut(), |console| console.left.as_mut_ptr())
    }

    /// The address of the right output buffer.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_right() -> *mut f32 {
        with(core::ptr::null_mut(), |console| console.right.as_mut_ptr())
    }

    /// The address of the reverb aux send bus.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_reverb_send() -> *mut f32 {
        with(core::ptr::null_mut(), |console| console.reverb.as_mut_ptr())
    }

    /// The address of the chorus aux send bus.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_chorus_send() -> *mut f32 {
        with(core::ptr::null_mut(), |console| console.chorus.as_mut_ptr())
    }

    /// The address of the five VU meter bytes, refreshed by this call.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_meters() -> *mut u8 {
        with(core::ptr::null_mut(), |console| {
            console.meters.copy_from_slice(&console.chip.meters());
            console.meters.as_mut_ptr()
        })
    }

    /// A factory effects program, copied into a scratch buffer whose address is
    /// returned. `kind` 0 is reverb (28 bytes), anything else chorus (8).
    ///
    /// Exposed so a host never has to carry its own copy of the preset tables.
    /// Two hand-kept copies of a program are two programs, which is the same
    /// drift that made this crate necessary in the first place.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_efx_preset(kind: u32, index: u32) -> *const u8 {
        with(core::ptr::null(), |console| {
            let slot = (index as usize).min(7);

            let bytes: &[u8] = if kind == 0 {
                &efx::reverb::ALL[slot].1
            } else {
                &efx::chorus::ALL[slot].1
            };

            console.preset[..bytes.len()].copy_from_slice(bytes);
            console.preset.as_ptr()
        })
    }

    /// The address of the analog stage's knobs, pre-filled with whatever is
    /// currently loaded. Write them and call [`demake_analog_apply`].
    ///
    /// Order: master gain, drive, sag, sag recovery in milliseconds, slew Hz,
    /// resonance Hz, resonance dB, high-pass Hz, converter bits, converter Hz,
    /// hiss.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_analog_params() -> *mut f32 {
        with(core::ptr::null_mut(), |console| {
            let p = console.analog.params();
            console.analog_params.copy_from_slice(&[
                p.master_gain,
                p.drive,
                p.sag,
                p.sag_recovery_ms,
                p.slew_hz,
                p.resonance_hz,
                p.resonance_db,
                p.highpass_hz,
                p.crush_bits,
                p.crush_rate,
                p.hiss,
            ]);
            console.analog_params.as_mut_ptr()
        })
    }

    /// Load whatever is in the knob block. Non-finite values are ignored rather
    /// than propagated: a NaN reaching a filter coefficient would silence the
    /// stage, which is the fault this whole port exists to make recoverable.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_analog_apply() {
        with((), |console| {
            let v = &console.analog_params;
            let current = console.analog.params();
            let pick = |i: usize, fallback: f32| {
                if v[i].is_finite() {
                    v[i]
                } else {
                    fallback
                }
            };

            console.analog.set_params(AudioParams {
                master_gain: pick(0, current.master_gain),
                drive: pick(1, current.drive),
                sag: pick(2, current.sag),
                sag_recovery_ms: pick(3, current.sag_recovery_ms),
                slew_hz: pick(4, current.slew_hz),
                resonance_hz: pick(5, current.resonance_hz),
                resonance_db: pick(6, current.resonance_db),
                highpass_hz: pick(7, current.highpass_hz),
                crush_bits: pick(8, current.crush_bits),
                crush_rate: pick(9, current.crush_rate),
                hiss: pick(10, current.hiss),
            });
        })
    }

    /// Route around the analog stage. The bench's A/B switch.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_analog_bypass(bypass: u32) {
        with((), |console| console.analog.set_bypass(bypass != 0));
    }

    /// Run the console's output buffers through the analog stage, in place.
    ///
    /// Separate from [`demake_vox_render`] so a host can mix anything else that
    /// shares the amplifier — the speech channel, most of all — into the same
    /// buffers first. On a real board they shared it too.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_analog_process(frames: u32) -> u32 {
        with(0, |console| {
            let n = (frames as usize).min(MAX_BLOCK);
            let Console {
                analog,
                left,
                right,
                ..
            } = console;
            analog.process(&mut left[..n], &mut right[..n]);
            n as u32
        })
    }

    /// The address of the frame-clock counters, refreshed by this call:
    /// queued, applied, overflowed, late, resyncs, holes, and the averaged queue
    /// depth in hundredths of a frame.
    ///
    /// These are the diagnostics the prototype never had. `holes` counts frames
    /// lost on the wire and `late` counts frames that missed their slot — between
    /// them they say whether unsteady playing is the network's fault or the chip's.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_vox_stats() -> *mut u32 {
        with(core::ptr::null_mut(), |console| {
            let stats = console.chip.clock_stats();
            console.stats[0] = stats.queued;
            console.stats[1] = stats.applied;
            console.stats[2] = stats.overflowed;
            console.stats[3] = stats.late;
            console.stats[4] = stats.resyncs;
            console.stats[5] = stats.holes;
            console.stats[6] = (console.chip.clock_depth() * 100.0) as u32;
            console.stats.as_mut_ptr()
        })
    }

    /// Power on the video chip. Safe to call again; it resets everything but
    /// keeps the buffers, so the pointers below stay valid across a reset.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_init() {
        VIDEO.with(|cell| {
            if cell.borrow().is_none() {
                *cell.borrow_mut() = Some(Video::new());
            }
        });

        with_video((), |video| {
            video.vram = Vram::new(16, 0, 0, 0);
            video.banks = Banks::new();
            video.fb = Framebuffer::new();
            video.executor = Executor::new();
        });
    }

    /// The address of the command-stream buffer. Write a frame's commands here,
    /// then call [`demake_iris_map_ops`] and [`demake_iris_frame`].
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_commands() -> *mut u8 {
        with_video(core::ptr::null_mut(), |video| video.commands.as_mut_ptr())
    }

    /// How many bytes the command-stream buffer holds.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_commands_bytes() -> u32 {
        MAX_COMMAND_BYTES as u32
    }

    /// The address of the cart staging buffer, used for tile sheets, palettes
    /// and map layers in turn.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_upload() -> *mut u8 {
        with_video(core::ptr::null_mut(), |video| video.upload.as_mut_ptr())
    }

    /// How many bytes the cart staging buffer holds.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_upload_bytes() -> u32 {
        MAX_UPLOAD_BYTES as u32
    }

    /// Insert a cart: size the tile sheet and the map. Follow it with the
    /// tiles, the palette and each layer.
    ///
    /// There is no tile count here on purpose — it follows from how much sheet
    /// arrives, so a cart whose header disagrees with its own data cannot ask
    /// the chip to read past the end of it.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_cart(
        tile_size: u32,
        map_width: u32,
        map_height: u32,
        layers: u32,
    ) {
        with_video((), |video| {
            video.vram = Vram::new(
                (tile_size as usize).max(1),
                map_width as usize,
                map_height as usize,
                layers as usize,
            );
            video.fb.clear(0);
        });
    }

    /// Load the tile sheet from staging: `pixel_bytes` of indexed pixels
    /// followed immediately by `bank_bytes` of per-tile default banks.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_tiles(pixel_bytes: u32, bank_bytes: u32) {
        with_video((), |video| {
            let Video { upload, vram, .. } = video;
            let split = (pixel_bytes as usize).min(upload.len());
            let (pixels, tail) = upload.split_at(split);
            vram.load_tiles(pixels, &tail[..(bank_bytes as usize).min(tail.len())]);
        });
    }

    /// Declare what a layer IS: 0 tiles, 1 surface fill, 2 region. A surface
    /// layer carries no map — Fill names the material, MaskLayer/MaskSet bound
    /// it by region.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_meta(layer: u32, kind: u32, fill: u32, mask_layer: i32, mask_set: u32) {
        with_video((), |video| {
            let kind = match kind {
                1 => LayerKind::Surface,
                2 => LayerKind::Region,
                _ => LayerKind::Tiles,
            };
            video.vram.set_layer_meta(layer as usize, kind, fill as u16, mask_layer, mask_set as u16, 0);
        });
    }

    /// A FORM register component: 0..6 of [shape|op, layers, ax, ay, bx, by,
    /// r], coordinates Q16 world pixels. Layers 0 means the form is off.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_form(index: u32, component: u32) -> i32 {
        with_video(0, |video| {
            video.executor.forms[(index as usize) & 15][(component as usize) % 7]
        })
    }

    /// A resolved BEND register: component 0..3 of (ox, oy, inverse scale,
    /// angle), all Q16 — what the host's pass sees a draw through.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_bend(index: u32, component: u32) -> i32 {
        with_video(0, |video| {
            video.executor.bends[(index as usize) & 7][(component as usize) & 3]
        })
    }

    /// Read a layer's LIVE meta registers, packed — kind in bits 16..18 of the
    /// first half, fill in its low sixteen; mask layer (0xFF none) in bits
    /// 16..24 of the second, mask set in its low sixteen. Split across two
    /// calls to stay inside a u32 each.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_meta_fill(layer: u32) -> u32 {
        with_video(0, |video| {
            let meta = video.vram.layer_meta(layer as usize);
            let kind = match meta.kind {
                LayerKind::Tiles => 0u32,
                LayerKind::Surface => 1,
                LayerKind::Region => 2,
            };
            (kind << 16) | u32::from(meta.fill)
        })
    }

    /// A layer's live TRIM registers, packed
    /// `(width << 24) | (ink << 16) | (orn << 8) | period`.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_trim(layer: u32) -> u32 {
        with_video(0, |video| {
            let meta = video.vram.layer_meta(layer as usize);
            (u32::from(meta.trim_width) << 24)
                | (u32::from(meta.trim_ink) << 16)
                | (u32::from(meta.trim_orn) << 8)
                | u32::from(meta.trim_period)
        })
    }

    /// The second half of a layer's live meta: `(mask_layer << 16) | mask_set`,
    /// mask layer 0xFF when unmasked.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_meta_mask(layer: u32) -> u32 {
        with_video(0, |video| {
            let meta = video.vram.layer_meta(layer as usize);
            let mask: u32 = meta.mask_layer.map_or(0xFF, u32::from);
            (u32::from(meta.bend) << 24) | (mask << 16) | u32::from(meta.mask_set)
        })
    }

    /// Load the cart's surface programs from staging: a count byte, then each
    /// program's length and bytes.
    ///
    /// These are what a map cell with bit 15 set names, and IRIS weaves them at
    /// each cell's own world coordinate. A kilobyte of arithmetic in place of a
    /// sheet is the trade the machine is built around.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_surfaces(len: u32) {
        with_video((), |video| {
            let Video { upload, vram, .. } = video;
            vram.load_surfaces(&upload[..(len as usize).min(upload.len())]);
        });
    }

    /// Hand the surface layers to the host. The raster stops drawing them,
    /// tags untouched pixels transparent, and the host paints the underlay —
    /// clear colour plus surface layers — with the same integer arithmetic in
    /// a fragment shader. IRIS computes per pixel per frame; a host with a GPU
    /// simply computes in the right place.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_gpu(enable: u32) {
        with_video((), |video| {
            video.fb.gpu_underlay = enable != 0;
        });
    }

    /// The colour of the last clear — the underlay's base.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_cleared_to() -> u32 {
        with_video(0, |video| u32::from(video.fb.cleared_to()))
    }

    /// A layer's base scroll from this frame, packed (x << 16 | y & 0xFFFF).
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_scroll(layer: u32) -> u32 {
        with_video(0, |video| {
            let (x, y) = video.executor.scrolls.get(layer as usize).copied().unwrap_or((0, 0));
            ((x as u16 as u32) << 16) | (y as u16 as u32)
        })
    }

    /// Where a layer's live cells sit in wasm memory, so the host can upload
    /// the region map to the GPU without a copy through staging. Zero when the
    /// layer holds no cells.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_cells_ptr(layer: u32) -> u32 {
        with_video(0, |video| {
            let cells = video.vram.layer_cells(layer as usize);
            if cells.is_empty() { 0 } else { cells.as_ptr() as u32 }
        })
    }

    /// Which layers received a LAYER command this frame, as a bitmask.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layers_enabled() -> u32 {
        with_video(0, |video| u32::from(video.executor.enabled))
    }

    /// A layer's blend mode this frame — the LAYERBLEND register, for the
    /// host's compositor to honour.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer_blend(layer: u32) -> u32 {
        with_video(0, |video| {
            use demake_one::iris::blend::Mode;
            match video.executor.layer_blend.get(layer as usize) {
                Some(Mode::Add) => 1,
                Some(Mode::Mix) => 2,
                Some(Mode::Sub) => 3,
                Some(Mode::Multiply) => 4,
                Some(Mode::Screen) => 5,
                _ => 0,
            }
        })
    }

    /// Where the master palette's 128 sRGB triplets sit — static, read once.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_master_ptr() -> u32 {
        demake_one::iris::raster::PALETTE.as_ptr() as u32
    }

    /// Where the live palette bank registers sit — 8 banks of 16 master
    /// indices, mutated by PAL mid-frame, read by the host per frame.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_banks_ptr() -> u32 {
        with_video(0, |video| video.banks.registers().as_ptr() as u32)
    }

    /// Load palette RAM from staging: eight banks of sixteen master indices.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_palette(len: u32) {
        with_video((), |video| {
            let len = (len as usize).min(MAX_UPLOAD_BYTES);
            video.banks.load(&video.upload[..len]);
        });
    }

    /// Load one map layer from staging, as little-endian `u16` cells.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_layer(layer: u32, cells: u32) {
        with_video((), |video| {
            let cells = (cells as usize).min(MAX_UPLOAD_BYTES / 2);

            for i in 0..cells {
                video.cells[i] = u16::from_le_bytes([video.upload[i * 2], video.upload[i * 2 + 1]]);
            }

            video.vram.load_layer(layer as usize, &video.cells[..cells]);
        });
    }

    /// Apply a frame's tile RAM traffic.
    ///
    /// Separate from [`demake_iris_frame`] because the two have different
    /// timing: RAM ops are stateful and must be applied once, in order, the
    /// moment a frame arrives, while the picture only has to be right by the
    /// next refresh. A host that coalesces frames must still call this for
    /// every one of them.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_map_ops(len: u32) {
        with_video((), |video| {
            let len = (len as usize).min(MAX_COMMAND_BYTES);
            let Video { commands, vram, .. } = video;
            vram.apply_map_ops(&commands[..len]);
        });
    }

    /// Execute one frame: draw it in sprite mode or build the display list in
    /// vector mode, and fold out the audio registers it carried.
    ///
    /// Returns non-zero if the stream desynced — an opcode the chip could not
    /// skip, so the rest of the frame was never read.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_frame(len: u32, seq: u32) -> u32 {
        with_video(0, |video| {
            let len = (len as usize).min(MAX_COMMAND_BYTES);

            let Video { commands, vram, banks, fb, executor, .. } = video;
            let stats = executor.raster(&commands[..len], vram, banks, fb, seq);

            wire::encode(executor.audio(), &mut video.page);

            video.stats[0] = stats.sprites;
            video.stats[1] = stats.sprites_dropped;
            video.stats[2] = stats.copper_dropped;
            video.stats[3] = stats.bands;
            video.stats[4] = u32::from(stats.desynced);

            u32::from(stats.desynced)
        })
    }

    /// The address of the framebuffer as RGBA, refreshed by this call.
    ///
    /// The boundary this whole crate offers the screen is exactly this: eight
    /// bits a channel, 384 by 216, top row first. Everything past it — the
    /// tube, its bleed, its mask — belongs to whoever owns the glass.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_rgba() -> *mut u8 {
        with_video(core::ptr::null_mut(), |video| {
            let Video { fb, rgba, palette, .. } = video;
            fb.to_rgba(palette, rgba);
            rgba.as_mut_ptr()
        })
    }

    /// The address of the audio register page the last frame produced. Copy it
    /// to the audio thread and commit it there with the same `seq`.
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_page() -> *const u8 {
        with_video(core::ptr::null(), |video| video.page.as_ptr())
    }

    /// The address of the video counters, in the order documented on
    /// [`demake_one::iris::Stats`].
    #[unsafe(no_mangle)]
    pub extern "C" fn demake_iris_stats() -> *const u32 {
        with_video(core::ptr::null(), |video| video.stats.as_ptr())
    }
}

pub use abi::*;

#[cfg(test)]
mod tests {
    use super::*;
    use demake_one::iris::op;
    use demake_one::vox::{wire, Frame, VoiceRegs};

    /// Read back what the ABI wrote, the way a host would.
    fn output(n: usize) -> (Vec<f32>, Vec<f32>) {
        with((Vec::new(), Vec::new()), |console| {
            (console.left[..n].to_vec(), console.right[..n].to_vec())
        })
    }

    fn write_page(frame: &Frame) {
        with((), |console| wire::encode(frame, &mut console.page));
    }

    fn tone(seq: u32) -> Frame {
        let mut frame = Frame::silent(seq);
        frame.voices[0] = VoiceRegs {
            gate: true,
            vol: 255,
            freq_q: 1760,
            wave: demake_one::vox::wave::SAW,
            sr: 0xF0,
            ..Default::default()
        };
        frame
    }

    /// Power on, then run `blocks` quanta at 60Hz with `frame` committed each tick.
    fn run(frame: Option<Frame>, blocks: usize) -> f32 {
        demake_vox_init(48_000.0);

        let mut seq = 0u32;
        let mut carry = 0.0f64;
        let mut loudest = 0.0f32;

        for _ in 0..blocks {
            carry += 128.0 / (48_000.0 / 60.0);

            while carry >= 1.0 {
                carry -= 1.0;

                if let Some(mut f) = frame {
                    f.seq = seq;
                    write_page(&f);
                    demake_vox_commit(seq);
                    seq += 1;
                }
            }

            assert_eq!(demake_vox_render(128), 128);
            let (left, _) = output(128);
            loudest = loudest.max(left.iter().fold(0.0f32, |a, &b| a.max(b.abs())));
            assert!(left.iter().all(|s| s.is_finite()));
        }

        loudest
    }

    #[test]
    fn calls_before_power_on_are_defined_no_ops() {
        // On an audio thread a trap is not a diagnostic, it is permanent
        // silence. Out-of-order calls must simply do nothing.
        CONSOLE.with(|cell| *cell.borrow_mut() = None);

        assert!(demake_vox_page().is_null());
        assert!(demake_vox_left().is_null());
        assert!(demake_speech_script().is_null());
        assert!(demake_speech_voice().is_null());
        assert_eq!(demake_speech_active(), 0);
        assert!(demake_vox_meters().is_null());
        assert!(demake_vox_stats().is_null());
        assert_eq!(demake_vox_render(128), 0);
        demake_vox_commit(0);
    }

    #[test]
    fn a_committed_tone_reaches_the_output_buffers() {
        assert!(run(Some(tone(0)), 400) > 0.05);
    }

    #[test]
    fn a_console_with_nothing_committed_is_silent() {
        assert_eq!(run(None, 100), 0.0);
    }

    #[test]
    fn pointers_do_not_move_across_renders() {
        // The whole ABI rests on this: a host asks once and caches.
        demake_vox_init(48_000.0);
        let before = (demake_vox_page(), demake_vox_left(), demake_speech_script());

        for seq in 0..500u32 {
            write_page(&tone(seq));
            demake_vox_commit(seq);
            demake_vox_render(128);
        }

        assert_eq!(before.0, demake_vox_page());
        assert_eq!(before.1, demake_vox_left());
        assert_eq!(before.2, demake_speech_script());
    }

    #[test]
    fn an_oversized_block_is_clamped_rather_than_reallocated() {
        // Reallocating would move every pointer the host cached, which it has
        // no way to find out about.
        demake_vox_init(48_000.0);
        let before = demake_vox_left();

        assert_eq!(demake_vox_render(99_999), MAX_BLOCK as u32);
        assert_eq!(before, demake_vox_left());
    }

    #[test]
    fn a_nonsense_sample_rate_does_not_poison_the_chip() {
        for rate in [0.0, -1.0, f32::NAN, f32::INFINITY, 3.0] {
            demake_vox_init(rate);
            write_page(&tone(0));
            demake_vox_commit(0);
            demake_vox_render(128);

            let (left, _) = output(128);
            assert!(
                left.iter().all(|s| s.is_finite()),
                "rate {rate} broke the chip"
            );
        }
    }

    #[test]
    fn the_page_round_trips_through_the_abi() {
        demake_vox_init(48_000.0);
        assert_eq!(demake_vox_page_bytes() as usize, wire::REGISTER_PAGE_BYTES);

        let frame = tone(7);
        write_page(&frame);

        with((), |console| {
            assert_eq!(wire::decode(&console.page, 7), frame);
        });
    }

    #[test]
    fn stats_count_the_holes_a_lost_frame_leaves() {
        demake_vox_init(48_000.0);
        let mut carry = 0.0f64;
        let mut seq = 0u32;

        for _ in 0..1500 {
            carry += 128.0 / (48_000.0 / 60.0);

            while carry >= 1.0 {
                carry -= 1.0;

                // Drop every tenth frame on the floor.
                if seq % 10 != 3 {
                    write_page(&tone(seq));
                    demake_vox_commit(seq);
                }

                seq += 1;
            }

            demake_vox_render(128);
        }

        let holes = with(0, |console| console.chip.clock_stats().holes);
        assert!(holes > 10, "lost frames were not counted as holes: {holes}");

        // And the stats block must actually surface it.
        demake_vox_stats();
        let reported = with(0, |console| console.stats[5]);
        assert_eq!(reported, holes);
    }

    #[test]
    fn an_utterance_reaches_the_mix_and_the_send_bus() {
        demake_vox_init(48_000.0);

        let mut frame = Frame::silent(0);
        frame.speech = demake_one::vox::SpeechRegs::default();

        // Write the script through the ABI exactly as a host would.
        with((), |console| {
            console.speech_script[0] = demake_one::vox::speech::phoneme::AA;
            console.speech_script[1] = 40;
        });
        demake_speech_say(1, 1);
        assert_eq!(demake_speech_active(), 1);

        for seq in 0..200u32 {
            frame.seq = seq;
            write_page(&frame);
            demake_vox_commit(seq);
            demake_vox_render(128);
        }

        let (left, _) = output(128);
        let heard = left.iter().fold(0.0f32, |a, &b| a.max(b.abs()));
        assert!(heard > 0.0001, "the utterance never reached the mix: {heard}");

        let sent = with(0.0f32, |console| {
            console.reverb[..128].iter().fold(0.0f32, |a, &b| a.max(b.abs()))
        });
        assert!(sent > 0.0001, "the utterance never reached the send bus: {sent}");
    }

    /// Write a command stream into the video chip's buffer, the way a host does.
    fn write_commands(bytes: &[u8]) -> u32 {
        with_video(0, |video| {
            video.commands[..bytes.len()].copy_from_slice(bytes);
            bytes.len() as u32
        })
    }

    fn rgba() -> Vec<u8> {
        demake_iris_rgba();
        with_video(Vec::new(), |video| video.rgba.clone())
    }

    /// The page the last frame produced, decoded as the audio side would.
    fn produced_page(seq: u32) -> demake_one::vox::Frame {
        with_video(demake_one::vox::Frame::silent(seq), |video| {
            wire::decode(&video.page, seq)
        })
    }

    #[test]
    fn video_calls_before_power_on_are_defined_no_ops() {
        VIDEO.with(|cell| *cell.borrow_mut() = None);

        assert!(demake_iris_commands().is_null());
        assert!(demake_iris_upload().is_null());
        assert!(demake_iris_rgba().is_null());
        assert!(demake_iris_page().is_null());
        assert!(demake_iris_stats().is_null());
        assert_eq!(demake_iris_frame(0, 0), 0);
        demake_iris_map_ops(0);
    }

    #[test]
    fn a_frame_reaches_the_framebuffer() {
        demake_iris_init();
        demake_iris_cart(16, 0, 0, 0);

        // Palette bank 0 slot 1 names a master colour that is not black, so a
        // filled rect has to change the picture.
        with_video((), |video| {
            video.upload[..2].copy_from_slice(&[0, 0x2A]);
        });
        demake_iris_palette(2);

        #[rustfmt::skip]
        let len = write_commands(&[
            op::CLS, 0,
            op::RECT, 10, 0, 10, 0, 20, 0, 20, 0, 1, 1,
        ]);
        assert_eq!(demake_iris_frame(len, 0), 0);

        let pixels = rgba();
        let at = ((15 * WIDTH) + 15) * 4;
        let corner = &pixels[..4];
        assert_eq!(corner[3], 255, "the framebuffer must be opaque");
        assert_ne!(
            &pixels[at..at + 3],
            &corner[..3],
            "the rect never reached the framebuffer"
        );
    }

    #[test]
    fn the_frame_hands_back_a_page_the_audio_side_can_commit() {
        // This is the whole seam between the two instances: IRIS folds the
        // sound registers out of the command stream and VOX only ever sees a
        // page. If this drifts, the picture and the sound stop being one frame.
        demake_iris_init();
        demake_iris_cart(16, 0, 0, 0);

        #[rustfmt::skip]
        let len = write_commands(&[
            op::VOX2, 2, 200, 0xE0, 0x01, demake_one::vox::wave::SAW, 0, 0, 0x12, 0xF4, 0,
        ]);
        demake_iris_frame(len, 41);

        let frame = produced_page(41);
        let voice = frame.voices[2];
        assert!(voice.gate, "the voice never gated");
        assert_eq!(voice.vol, 200);
        assert_eq!(voice.freq_q, 0x01E0);
        assert_eq!(voice.sr, 0xF4);

        // And a frame that says nothing about sound still round-trips as
        // silence rather than as whatever the last one said.
        let len = write_commands(&[op::CLS, 0]);
        demake_iris_frame(len, 42);
        assert_eq!(produced_page(42), demake_one::vox::Frame::silent(42));
    }

    #[test]
    fn map_ops_are_applied_on_arrival_and_not_by_drawing() {
        // The host coalesces frames to the newest before it draws, so a shift
        // folded into the draw call would silently desync a scrolling world.
        demake_iris_init();
        demake_iris_cart(16, 4, 4, 1);

        with_video((), |video| {
            video.upload[..2].copy_from_slice(&7u16.to_le_bytes());
        });
        demake_iris_layer(0, 1);

        let len = write_commands(&[op::MAP_SHIFT, 0, 1, 0]);
        assert_eq!(
            with_video(0, |video| video.vram.cell(0, 1, 0)),
            demake_one::spec::EMPTY_TILE
        );

        demake_iris_frame(len, 0);
        assert_eq!(
            with_video(0, |video| video.vram.cell(0, 1, 0)),
            demake_one::spec::EMPTY_TILE,
            "drawing must not move the world"
        );

        demake_iris_map_ops(len);
        assert_eq!(with_video(0, |video| video.vram.cell(0, 1, 0)), 7);
    }

    #[test]
    fn video_pointers_do_not_move_once_the_console_is_on() {
        // The whole ABI rests on this: a host asks once and caches. A buffer
        // behind one of these addresses that GROWS breaks the contract without
        // breaking anything the crate can see — the host simply starts reading
        // whatever used to be at the old address, which reads as a chip that
        // does nothing. That is exactly how the vector picture came out black.
        demake_iris_init();
        let before = (
            demake_iris_commands(),
            demake_iris_upload(),
            demake_iris_rgba(),
            demake_iris_page(),
            demake_iris_stats(),
        );

        demake_iris_cart(8, 32, 32, 2);
        demake_iris_tiles(256, 4);

        // Copper writes are the buffer that grows, so a frame full of them
        // asks for as much as a frame can ever ask for.
        let mut commands = Vec::new();

        for line in 0..200u16 {
            commands.push(op::COPPER_PAL);
            commands.extend_from_slice(&line.to_le_bytes());
            commands.extend_from_slice(&[0, 1, 0x2A]);
        }

        let len = write_commands(&commands);

        for seq in 0..90u32 {
            demake_iris_frame(len, seq);
            demake_iris_map_ops(len);
        }

        assert_eq!(
            before,
            (
                demake_iris_commands(),
                demake_iris_upload(),
                demake_iris_rgba(),
                demake_iris_page(),
                demake_iris_stats(),
            )
        );
    }

    #[test]
    fn an_oversized_command_stream_is_clamped_rather_than_read_past() {
        demake_iris_init();
        demake_iris_cart(16, 0, 0, 0);

        // Fill the buffer to its last byte, so a clamp that is off by anything
        // at all either desyncs on the tail or reads past the end.
        let commands = [op::CLS, 1].repeat(MAX_COMMAND_BYTES / 2);
        write_commands(&commands);

        assert_eq!(demake_iris_frame(u32::MAX, 0), 0);
        demake_iris_map_ops(u32::MAX);
    }

    #[test]
    fn a_cart_whose_header_overstates_its_sheet_cannot_read_past_it() {
        // The tile count follows the sheet, so a header claiming more tiles
        // than it shipped simply has fewer tiles, not a window into staging.
        demake_iris_init();
        demake_iris_cart(16, 0, 0, 0);
        demake_iris_tiles(512, 2);

        assert_eq!(with_video(0, |video| video.vram.tile_count()), 2);
        assert!(with_video(false, |video| video.vram.tile(2).is_none()));
    }

    #[test]
    fn a_nonsense_voice_falls_back_rather_than_poisoning_the_chip() {
        demake_vox_init(48_000.0);

        with((), |console| {
            console.speech_voice.fill(f32::NAN);
            console.speech_script[0] = demake_one::vox::speech::phoneme::IY;
            console.speech_script[1] = 20;
        });
        demake_speech_say(1, 1);

        for _ in 0..200 {
            demake_vox_render(128);
        }

        let (left, _) = output(128);
        assert!(left.iter().all(|s| s.is_finite()), "a NaN voice poisoned the chip");
    }
}
