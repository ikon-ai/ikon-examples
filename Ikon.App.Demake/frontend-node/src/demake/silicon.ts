/**
 * The browser's side of DEMAKE ONE.
 *
 * The console is one Rust crate compiled to wasm, and this file is everything
 * the web needs to hold it: fetch the module once, instantiate it twice — the
 * video chip here on the main thread, the sound chip on the audio thread — and
 * read and write registers straight out of its memory.
 *
 * Nothing here implements any of the hardware. If you find yourself about to
 * add DSP, a palette, a font or a decoder to this file, it belongs in the
 * crate: the whole reason it exists is that the browser and the server used to
 * carry a copy each and the two drifted.
 */

import wasmUrl from './demake-one.wasm?url';

/** The console's picture, in console pixels. */
export const SCREEN_W = 384;
export const SCREEN_H = 216;

/** The audio register page, as the crate lays it out. */
const PAGE_BYTES = 192;

/** The command stream buffer, matching `MAX_COMMAND_BYTES` in the crate. */
const MAX_COMMAND_BYTES = 65536;

/** The cart staging buffer, matching `MAX_UPLOAD_BYTES` in the crate. */
const MAX_UPLOAD_BYTES = 524288;

/** The exports this file uses. The crate is the authority on what they do. */
interface Silicon extends WebAssembly.Exports {
  memory: WebAssembly.Memory;
  demake_iris_init(): void;
  demake_iris_cart(tileSize: number, mapWidth: number, mapHeight: number, layers: number): void;
  demake_iris_tiles(pixelBytes: number, bankBytes: number): void;
  demake_iris_surfaces(len: number): void;
  demake_iris_layer_meta(layer: number, kind: number, fill: number, maskLayer: number, maskSet: number): void;
  demake_iris_layer_meta_fill(layer: number): number;
  demake_iris_layer_meta_mask(layer: number): number;
  demake_iris_layer_trim(layer: number): number;
  demake_iris_bend(index: number, component: number): number;
  demake_iris_form(index: number, component: number): number;
  demake_iris_gpu(enable: number): void;
  demake_iris_cleared_to(): number;
  demake_iris_layer_scroll(layer: number): number;
  demake_iris_layer_cells_ptr(layer: number): number;
  demake_iris_banks_ptr(): number;
  demake_iris_master_ptr(): number;
  demake_iris_layer_blend(layer: number): number;
  demake_iris_layers_enabled(): number;
  demake_iris_palette(len: number): void;
  demake_iris_layer(layer: number, cells: number): void;
  demake_iris_commands(): number;
  demake_iris_upload(): number;
  demake_iris_map_ops(len: number): void;
  demake_iris_frame(len: number, seq: number): number;
  demake_iris_rgba(): number;
  demake_iris_page(): number;
  demake_iris_stats(): number;
}

let bytesPromise: Promise<ArrayBuffer> | null = null;

/**
 * The compiled console, fetched once and shared.
 *
 * The audio thread needs the raw bytes rather than a URL: an
 * `AudioWorkletGlobalScope` has no `fetch` and no module loader, so the only
 * way silicon reaches it is a `postMessage` from here.
 */
export function siliconBytes(): Promise<ArrayBuffer> {
  bytesPromise ??= fetch(wasmUrl).then((response) => {
    if (!response.ok) {
      throw new Error(`the console did not load: ${response.status}`);
    }

    return response.arrayBuffer();
  });

  return bytesPromise;
}

/**
 * The video chip: a cart, a command stream, and a picture.
 *
 * Also the source of the audio register page. IRIS folds the sound registers
 * out of the same command stream it draws from, which is what keeps a frame's
 * picture and its sound the same frame — see `demake_iris_page`.
 */
export class IrisChip {
  private readonly api: Silicon;
  private readonly commandsPtr: number;
  private readonly uploadPtr: number;
  private readonly pagePtr: number;
  private readonly statsPtr: number;

  /**
   * The buffer the cached views were made from. Loading a cart allocates
   * inside the module, and a wasm memory that grows DETACHES every view a host
   * is holding — reads through one then silently return zero. Comparing the
   * buffer identity is the cheapest way to notice.
   */
  private buffer: ArrayBufferLike;
  private commands: Uint8Array;
  private upload: Uint8Array;
  private page: Uint8Array;
  private stats: Uint32Array;
  private rgbaView: Uint8Array | null = null;

  private constructor(api: Silicon) {
    this.api = api;
    api.demake_iris_init();

    this.commandsPtr = api.demake_iris_commands();
    this.uploadPtr = api.demake_iris_upload();
    this.pagePtr = api.demake_iris_page();
    this.statsPtr = api.demake_iris_stats();

    this.buffer = api.memory.buffer;
    this.commands = new Uint8Array(this.buffer, this.commandsPtr, MAX_COMMAND_BYTES);
    this.upload = new Uint8Array(this.buffer, this.uploadPtr, MAX_UPLOAD_BYTES);
    this.page = new Uint8Array(this.buffer, this.pagePtr, PAGE_BYTES);
    this.stats = new Uint32Array(this.buffer, this.statsPtr, 8);
  }

  static async create(): Promise<IrisChip> {
    const module = await WebAssembly.instantiate(await siliconBytes(), {});
    return new IrisChip(module.instance.exports as Silicon);
  }

  /** Insert a cart: the tile sheet, the palette RAM and the map layers. */
  loadCart(cart: {
    tileSize: number;
    tilePixels: Uint8Array;
    tileBanks: Uint8Array;
    banks: Uint8Array;
    surfaces: Uint8Array;
    mapWidth: number;
    mapHeight: number;
    layers: { tiles: Uint8Array; kind: number; fill: number; maskLayer: number; maskSet: number }[];
  }) {
    this.api.demake_iris_cart(cart.tileSize, cart.mapWidth, cart.mapHeight, cart.layers.length);
    this.rebind();

    // The sheet and its per-tile default banks go up together, back to back:
    // the chip derives the tile count from how much sheet there is, so the two
    // can never disagree about how many tiles a cart has.
    const pixels = Math.min(cart.tilePixels.length, MAX_UPLOAD_BYTES);
    const banks = Math.min(cart.tileBanks.length, MAX_UPLOAD_BYTES - pixels);
    this.upload.set(cart.tilePixels.subarray(0, pixels), 0);
    this.upload.set(cart.tileBanks.subarray(0, banks), pixels);
    this.api.demake_iris_tiles(pixels, banks);
    this.rebind();

    // The material programs, which cells with bit 15 set name. They go up
    // before the layers, or the first frame would weave against nothing.
    const surfaces = Math.min(cart.surfaces.length, MAX_UPLOAD_BYTES);
    this.upload.set(cart.surfaces.subarray(0, surfaces));
    this.api.demake_iris_surfaces(surfaces);
    this.rebind();

    const palette = Math.min(cart.banks.length, MAX_UPLOAD_BYTES);
    this.upload.set(cart.banks.subarray(0, palette));
    this.api.demake_iris_palette(palette);
    this.rebind();

    for (let layer = 0; layer < cart.layers.length; layer++) {
      const spec = cart.layers[layer];
      // The layer declares what it is; a surface layer ships no map at all.
      this.api.demake_iris_layer_meta(layer, spec.kind, spec.fill, spec.maskLayer, spec.maskSet);

      const cells = Math.min(spec.tiles.length, MAX_UPLOAD_BYTES);

      if (cells > 0) {
        this.upload.set(spec.tiles.subarray(0, cells));
        this.api.demake_iris_layer(layer, cells >> 1);
      }

      this.rebind();
    }
  }

  /**
   * Take one frame off the wire.
   *
   * `mapOps` applies the frame's tile RAM traffic, and is the caller's choice
   * because RAM ops are stateful: a frame arriving out of order must not
   * re-apply a shift the world already took. Everything else is idempotent.
   *
   * Returns the audio register page this frame carried. It is a live view into
   * wasm memory — copy it before it crosses a thread.
   */
  frame(commands: Uint8Array, seq: number, mapOps: boolean): Uint8Array {
    this.rebind();
    const len = Math.min(commands.length, MAX_COMMAND_BYTES);
    this.commands.set(commands.subarray(0, len));

    if (mapOps) {
      this.api.demake_iris_map_ops(len);
    }

    this.api.demake_iris_frame(len, seq >>> 0);
    // A frame busy enough to grow the copper list grows wasm memory with it,
    // and the page view taken before the call would then be detached — reads
    // through it return zero, which is a console that goes silent on exactly
    // the frames that had the most going on.
    this.rebind();
    return this.page;
  }

  /**
   * The framebuffer as RGBA, top row first, refreshed by this call.
   *
   * Worth calling only when a frame has actually landed: the picture is held
   * between frames exactly as a raster is, so the tube can keep presenting the
   * same bytes while the phosphor decays over them.
   */
  /** Hand the surface layers to the host renderer, or take them back. */
  gpu(enable: boolean) {
    this.api.demake_iris_gpu(enable ? 1 : 0);
  }

  /** The colour of the last clear — the underlay's base. */
  clearedTo(): number {
    return this.api.demake_iris_cleared_to();
  }

  /** A layer's base scroll this frame, sign-extended from the packed export. */
  layerScroll(layer: number): [number, number] {
    const packed = this.api.demake_iris_layer_scroll(layer);
    return [(packed >> 16 << 16) >> 16, (packed << 16) >> 16];
  }

  /** A live view of the palette bank registers. Re-taken per frame: growth detaches views. */
  banksView(): Uint8Array {
    return new Uint8Array(this.api.memory.buffer, this.api.demake_iris_banks_ptr(), 512);
  }

  /** The master palette's 128 sRGB triplets. */
  masterView(): Uint8Array {
    return new Uint8Array(this.api.memory.buffer, this.api.demake_iris_master_ptr(), 128 * 3);
  }

  /** Which layers received a LAYER command this frame, as a bitmask. */
  layersEnabled(): number {
    return this.api.demake_iris_layers_enabled();
  }

  /** A layer's blend register this frame. */
  layerBlend(layer: number): number {
    return this.api.demake_iris_layer_blend(layer);
  }

  /** A layer's live TRIM registers: `(width << 24) | (ink << 16) | (orn << 8) | period`. */
  layerTrim(layer: number): number {
    return this.api.demake_iris_layer_trim(layer) >>> 0;
  }

  /** A layer's LIVE meta registers — LAYER_META rewires them mid-session. */
  layerMeta(layer: number): { kind: number; fill: number; maskLayer: number; maskSet: number; bend: number } {
    const fillHalf = this.api.demake_iris_layer_meta_fill(layer);
    const maskHalf = this.api.demake_iris_layer_meta_mask(layer);
    const maskLayer = (maskHalf >> 16) & 0xff;
    return {
      kind: (fillHalf >> 16) & 3,
      fill: fillHalf & 0xffff,
      maskLayer: maskLayer === 0xff ? -1 : maskLayer,
      maskSet: maskHalf & 0xffff,
      bend: (maskHalf >>> 24) & 7,
    };
  }

  /** One resolved BEND component: 0..3 of (ox, oy, inverse scale, angle), Q16. */
  bend(index: number, component: number): number {
    return this.api.demake_iris_bend(index, component);
  }

  /** One FORM component: 0..6 of [shape|op, layers, ax, ay, bx, by, r], Q16 px. */
  form(index: number, component: number): number {
    return this.api.demake_iris_form(index, component);
  }

  /** A live view of a layer's cells, or null when it holds none. */
  layerCellsView(layer: number, cells: number): Uint16Array | null {
    const ptr = this.api.demake_iris_layer_cells_ptr(layer);
    return ptr === 0 ? null : new Uint16Array(this.api.memory.buffer, ptr, cells);
  }

  rgba(): Uint8Array {
    const ptr = this.api.demake_iris_rgba();

    if (this.rgbaView === null || this.rgbaView.buffer !== this.api.memory.buffer) {
      this.rgbaView = new Uint8Array(this.api.memory.buffer, ptr, SCREEN_W * SCREEN_H * 4);
    }

    return this.rgbaView;
  }

  /**
   * Sprites drawn, sprites dropped, strokes, strokes dropped, copper writes
   * dropped, copper bands, whether the stream desynced, and the beam's refresh
   * time in hundredths of a millisecond.
   */
  counters(): Uint32Array {
    this.rebind();
    return this.stats;
  }

  private rebind() {
    if (this.buffer === this.api.memory.buffer) {
      return;
    }

    this.buffer = this.api.memory.buffer;
    this.commands = new Uint8Array(this.buffer, this.commandsPtr, MAX_COMMAND_BYTES);
    this.upload = new Uint8Array(this.buffer, this.uploadPtr, MAX_UPLOAD_BYTES);
    this.page = new Uint8Array(this.buffer, this.pagePtr, PAGE_BYTES);
    this.stats = new Uint32Array(this.buffer, this.statsPtr, 8);
  }
}

/**
 * What the audio thread is told, and what it says back.
 *
 * The worklet is plain JavaScript in a string — it has to be, a worklet loads a
 * URL rather than a module — so this type is the only place the two sides of
 * that port can be held to the same contract. Post through it, not around it.
 */
export type ToChip =
  | { t: 'wasm'; bytes: ArrayBuffer }
  | { t: 'page'; page: Uint8Array; seq: number }
  | { t: 'say'; script: Uint8Array; voice: Float32Array; interrupt: boolean }
  | { t: 'analog'; params: Float32Array; bypass: boolean };

export type FromChip =
  | { t: 'meters'; levels: Uint8Array }
  | { t: 'fault'; reason: string };
