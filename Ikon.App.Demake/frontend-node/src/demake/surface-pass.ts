/**
 * The surface unit, on the GPU — IRIS computing where a modern host computes.
 *
 * A cart's materials are 64-byte straight-line programs in Q16.16 integer
 * arithmetic, bounded so that exactly this is possible: no loops, no calls,
 * re-entry ≤ 2 on warp. This file transpiles them to GLSL ES 3.00, where
 * unsigned arithmetic is defined modular, so the shader runs the SAME integer
 * math as the Rust reference — not an approximation of it.
 *
 * The pass renders the underlay — clear colour plus every surface layer — at
 * the TUBE's resolution, not the console's. A field has no native resolution;
 * the fraction of a console pixel a device pixel sits at becomes low bits of
 * the Q16.16 world coordinate. The CPU raster stays chunky at 384×216 above
 * it, and the CRT gets genuinely sub-console-pixel detail to work with. The
 * unit sees between pixels; this is where it shows.
 *
 * Nothing here caches. An animated surface is recomputed every frame because
 * computing is what this machine is — affordable precisely because it happens
 * here.
 */

const CONSOLE_W = 384;
const CONSOLE_H = 216;

interface Program {
  code: Uint8Array;
  rampAt: number;
  slots: number[];
  dither: number;
}

const OP = {
  X: 0x00, Y: 0x01, RAD: 0x02, T: 0x03, SX: 0x45, SY: 0x46, EDGE: 0x4a, ALONG: 0x4b, DX: 0x48, DY: 0x49,
  LD: 0x04, ST: 0x08,
  ADD: 0x10, SUB: 0x14, MUL: 0x18, MIN: 0x1c, MAX: 0x20, STEP: 0x24,
  ADD_K: 0x30, SUB_K: 0x31, MUL_K: 0x32, STEP_K: 0x33,
  ABS: 0x40, FLOOR: 0x41, FRAC: 0x42, SQRT: 0x43, SIN: 0x44,
  NOISE: 0x50, CELLS: 0x51, FBM: 0x52,
  WARP: 0x60, RAMP: 0x70,
};

const ADD_SCALE = 65536 / 128;
const MUL_SCALE = 65536 / 32;

/** `unit(b)` — a parameter byte as a fraction of one, the ABI's own rounding. */
const unit = (b: number) => Math.floor((b * 65536 + 127) / 255);

const signedByte = (b: number) => (b << 24) >> 24;

/** Parse the cart's surface blob: a count, then length-prefixed programs. */
export function parseSurfaces(blob: Uint8Array): Program[] {
  const out: Program[] = [];

  if (blob.length === 0) {
    return out;
  }

  const count = blob[0];
  let at = 1;

  for (let i = 0; i < count; i++) {
    const len = blob[at];
    const code = blob.slice(at + 1, at + 1 + len);
    at += 1 + len;
    // A program that fails to parse still holds its slot — the fill word
    // indexes this array by BLOB position, and skipping one would shift
    // every material after it onto the wrong program.
    out.push(parseProgram(code) ?? { code: new Uint8Array(0), rampAt: 0, slots: [0], dither: 0 });
  }

  return out;
}

function parseProgram(code: Uint8Array): Program | null {
  let at = 0;

  while (at < code.length) {
    const op = code[at];

    if (op === OP.RAMP) {
      const count = code[at + 1];
      return {
        code,
        rampAt: at,
        slots: [...code.slice(at + 2, at + 2 + count)],
        dither: unit(code[at + 2 + count]),
      };
    }

    at += 1 + operandBytes(code, at);
  }

  return null;
}

export function operandBytes(code: Uint8Array, at: number): number {
  switch (code[at]) {
    case OP.ADD_K:
    case OP.SUB_K:
    case OP.MUL_K:
    case OP.STEP_K:
      return 1;
    case OP.NOISE:
      return 3;
    case OP.CELLS:
      return 4;
    case OP.FBM:
      return 5;
    case OP.WARP:
      // Operands: amount, srcLen, bodyLen, then the two bodies — at[at] is
      // the opcode itself, so the lengths sit at +2 and +3. Reading amount
      // as a length silently desynced the walk, the program failed to parse,
      // and every program AFTER it dispatched one index off.
      return 3 + code[at + 2] + code[at + 3];
    default:
      return 0;
  }
}

/**
 * Transpile one code range into a GLSL function. Warp bodies become their own
 * functions evaluated at displaced coordinates — exactly the unrolling the
 * re-entry bound was designed to permit.
 */
export function emitRange(code: Uint8Array, from: number, to: number, name: string, fns: string[]): void {
  let body = '  int a = 0;\n  int v0 = 0, v1 = 0, v2 = 0, v3 = 0;\n';
  let at = from;
  let warp = 0;
  const reg = (op: number) => `v${op & 3}`;

  while (at < to) {
    const op = code[at];
    at += 1;

    switch (op & ~3) {
      case OP.LD:
        body += `  a = ${reg(op)};\n`;
        continue;
      case OP.ST:
        body += `  ${reg(op)} = a;\n`;
        continue;
      case OP.ADD:
        body += `  a = wadd(a, ${reg(op)});\n`;
        continue;
      case OP.SUB:
        body += `  a = wsub(a, ${reg(op)});\n`;
        continue;
      case OP.MUL:
        body += `  a = fx_mul(a, ${reg(op)});\n`;
        continue;
      case OP.MIN:
        body += `  a = min(a, ${reg(op)});\n`;
        continue;
      case OP.MAX:
        body += `  a = max(a, ${reg(op)});\n`;
        continue;
      case OP.STEP:
        body += `  a = a < ${reg(op)} ? 0 : FX_ONE;\n`;
        continue;
      default:
        break;
    }

    switch (op) {
      case OP.X:
        body += '  a = x;\n';
        break;
      case OP.Y:
        body += '  a = y;\n';
        break;
      case OP.T:
        body += '  a = t;\n';
        break;
      case OP.SX:
        body += '  a = sxq;\n';
        break;
      case OP.SY:
        body += '  a = syq;\n';
        break;
      case OP.EDGE:
        body += '  a = edq;\n';
        break;
      case OP.ALONG:
        body += '  a = alq;\n';
        break;
      case OP.DX:
        body += '  x = wadd(x, a);\n';
        break;
      case OP.DY:
        body += '  y = wadd(y, a);\n';
        break;
      case OP.RAD:
        body += '  a = fx_rad(x, y);\n';
        break;
      case OP.ADD_K:
        body += `  a = wadd(a, ${signedByte(code[at]) * ADD_SCALE});\n`;
        at += 1;
        break;
      case OP.SUB_K:
        body += `  a = wsub(a, ${signedByte(code[at]) * ADD_SCALE});\n`;
        at += 1;
        break;
      case OP.MUL_K:
        body += `  a = fx_mul(a, ${signedByte(code[at]) * MUL_SCALE});\n`;
        at += 1;
        break;
      case OP.STEP_K:
        body += `  a = a < ${unit(code[at])} ? 0 : FX_ONE;\n`;
        at += 1;
        break;
      case OP.ABS:
        body += '  a = a < 0 ? -a : a;\n';
        break;
      case OP.FLOOR:
        body += '  a = (a >> 16) << 16;\n';
        break;
      case OP.FRAC:
        body += '  a = int(uint(a) & 0xFFFFu);\n';
        break;
      case OP.SQRT:
        body += '  a = fx_sqrt(max(a, 0));\n';
        break;
      case OP.SIN:
        body += '  a = fx_sin(a);\n';
        break;
      case OP.NOISE:
        body += `  a = fd_value(${code[at]}, ${code[at + 1]}, ${code[at + 2]}, x, y);\n`;
        at += 3;
        break;
      case OP.CELLS:
        body += `  a = fd_cells(${code[at]}, ${code[at + 1]}, ${code[at + 2]}, ${code[at + 3]}, x, y);\n`;
        at += 4;
        break;
      case OP.FBM:
        body += `  a = fd_fbm(${code[at]}, ${code[at + 1]}, ${code[at + 2]}, ${unit(code[at + 3])}, ${code[at + 4]}, x, y);\n`;
        at += 5;
        break;
      case OP.WARP: {
        const amount = signedByte(code[at]) * MUL_SCALE;
        const source = code[at + 1];
        const bodyLen = code[at + 2];
        at += 3;
        const src = `${name}_w${warp}s`;
        const bod = `${name}_w${warp}b`;
        warp += 1;
        emitRange(code, at, at + source, src, fns);
        emitRange(code, at + source, at + source + bodyLen, bod, fns);
        body += `  {
    int dx = fx_mul(wsub(${src}(x, y, t, sxq, syq, edq, alq), FX_HALF), ${amount});
    int dy = fx_mul(wsub(${src}(wadd(y, 24248), wadd(x, 7208), t, sxq, syq, edq, alq), FX_HALF), ${amount});
    a = ${bod}(wadd(x, dx), wadd(y, dy), t, sxq, syq, edq, alq);
  }\n`;
        at += source + bodyLen;
        break;
      }
      default:
        break;
    }
  }

  fns.push(`int ${name}(int x, int y, int t, int sxq, int syq, int edq, int alq) {\n${body}  return a;\n}\n`);
}

/**
 * The fixed-point and lattice library, bit for bit against fx.rs and
 * field.rs, in defined-modular unsigned arithmetic.
 */
export const PREAMBLE = `#version 300 es
precision highp float;
precision highp int;
precision highp usampler2D;

const int FX_ONE = 65536;
const int FX_HALF = 32768;

int wadd(int a, int b) { return int(uint(a) + uint(b)); }
int wsub(int a, int b) { return int(uint(a) - uint(b)); }
int wmul(int a, int b) { return int(uint(a) * uint(b)); }

int fx_mul(int a, int b) {
  uint al = uint(a) & 0xFFFFu;
  uint bl = uint(b) & 0xFFFFu;
  uint ah = uint(a >> 16);
  uint bh = uint(b >> 16);
  return int(((ah * bh) << 16) + ah * bl + al * bh + ((al * bl) >> 16));
}

int fx_clamp01(int a) { return clamp(a, 0, FX_ONE); }

int fx_lerp(int a, int b, int t) { return wadd(a, fx_mul(wsub(b, a), t)); }

int fx_smooth(int t) {
  int t2 = fx_mul(t, t);
  int t3 = fx_mul(t2, t);
  return fx_mul(t3, wsub(FX_ONE * 10, fx_mul(t, wsub(FX_ONE * 15, fx_mul(t, FX_ONE * 6)))));
}

int fx_sin(int turns) {
  int t = int(uint(turns) & 0xFFFFu);
  if (t >= FX_HALF) { t -= FX_ONE; }
  int ab = t < 0 ? -t : t;
  int q = fx_mul(t * 8, wsub(FX_ONE, ab * 2));
  int qa = q < 0 ? -q : q;
  return wadd(fx_mul(q, 50790), fx_mul(fx_mul(q, qa), 14746));
}

// 48-bit square root, bit by bit in two 32-bit limbs, so every target agrees.
int fx_sqrt(int value) {
  if (value <= 0) { return 0; }
  uint nh = uint(value) >> 16;
  uint nl = uint(value) << 16;
  uint rh = 0u; uint rl = 0u;
  uint bh = 1073741824u; uint bl = 0u;
  for (int i = 0; i < 32; i++) {
    if (bh > nh || (bh == nh && bl > nl)) {
      bl = (bl >> 2) | (bh << 30);
      bh = bh >> 2;
    } else { break; }
  }
  for (int i = 0; i < 32; i++) {
    if (bh == 0u && bl == 0u) { break; }
    uint sl = rl + bl;
    uint sh = rh + bh + ((sl < rl) ? 1u : 0u);
    if (nh > sh || (nh == sh && nl >= sl)) {
      uint borrow = (nl < sl) ? 1u : 0u;
      nl = nl - sl;
      nh = nh - sh - borrow;
      rl = (rl >> 1) | (rh << 31);
      rh = rh >> 1;
      uint nrl = rl + bl;
      rh = rh + bh + ((nrl < rl) ? 1u : 0u);
      rl = nrl;
    } else {
      rl = (rl >> 1) | (rh << 31);
      rh = rh >> 1;
    }
    bl = (bl >> 2) | (bh << 30);
    bh = bh >> 2;
  }
  return int(rl);
}

int fd_wrap(int i, int n) {
  int r = i - (i / n) * n;
  return r < 0 ? r + n : r;
}

int fd_hash_bits(int x, int y, int period, int seed) {
  uint h = uint(fd_wrap(x, period)) * 374761393u
    + uint(fd_wrap(y, period)) * 668265263u
    + uint(seed) * 1274126177u;
  h = uint(int(h) ^ (int(h) >> 13)) * 1274126177u;
  return int(h) ^ (int(h) >> 16);
}

int fd_hash(int x, int y, int period, int seed) { return fd_hash_bits(x, y, period, seed) & 0xFFFF; }

const int GRAD_X[8] = int[8](1, -1, 1, -1, 1, -1, 0, 0);
const int GRAD_Y[8] = int[8](1, 1, -1, -1, 0, 0, 1, -1);

int fd_dot(int x, int y, int period, int seed, int dx, int dy) {
  int g = fd_hash_bits(x, y, period, seed) & 7;
  return wadd(wmul(GRAD_X[g], dx), wmul(GRAD_Y[g], dy));
}

int fd_value(int cells, int seed, int period, int x, int y) {
  int n = max(cells, 1);
  int per = max(period, 1);
  int w = n;
  int fxx = wmul(x / per, n);
  int fyy = wmul(y / per, n);
  int ix = fxx >> 16;
  int iy = fyy >> 16;
  int tx = fx_smooth(int(uint(fxx) & 0xFFFFu));
  int ty = fx_smooth(int(uint(fyy) & 0xFFFFu));
  return fx_lerp(
    fx_lerp(fd_hash(ix, iy, w, seed), fd_hash(ix + 1, iy, w, seed), tx),
    fx_lerp(fd_hash(ix, iy + 1, w, seed), fd_hash(ix + 1, iy + 1, w, seed), tx),
    ty);
}

int fd_perlin(int cells, int seed, int period, int x, int y) {
  int n = max(cells, 1);
  int per = max(period, 1);
  int w = n;
  int fxx = wmul(x / per, n);
  int fyy = wmul(y / per, n);
  int ix = fxx >> 16;
  int iy = fyy >> 16;
  int dx = int(uint(fxx) & 0xFFFFu);
  int dy = int(uint(fyy) & 0xFFFFu);
  int tx = fx_smooth(dx);
  int ty = fx_smooth(dy);
  int v = fx_lerp(
    fx_lerp(fd_dot(ix, iy, w, seed, dx, dy), fd_dot(ix + 1, iy, w, seed, dx - FX_ONE, dy), tx),
    fx_lerp(fd_dot(ix, iy + 1, w, seed, dx, dy - FX_ONE), fd_dot(ix + 1, iy + 1, w, seed, dx - FX_ONE, dy - FX_ONE), tx),
    ty);
  return fx_clamp01(wadd(fx_mul(v, 45875), FX_HALF));
}

// sum * ONE / total, exactly, without a 64-bit intermediate: quotient, then
// the remainder refined ten bits at a time.
int fd_div_one(int sum, int total) {
  int q = sum / total;
  int r = sum - q * total;
  int r1 = (r * 1024) / total;
  int rem = (r * 1024) - r1 * total;
  int r2 = (rem * 64) / total;
  return q * 65536 + r1 * 64 + r2;
}

int fd_fbm(int cells, int seed, int octaves, int gain, int period, int x, int y) {
  int count = clamp(octaves, 1, 6);
  int weight = FX_ONE;
  int total = 0;
  int sum = 0;
  for (int i = 0; i < 6; i++) {
    if (i >= count) { break; }
    int layer = fd_perlin(max(cells, 1) << i, seed + i * 7919, period, x, y);
    sum += fx_mul(layer, weight);
    total += weight;
    weight = fx_mul(weight, gain);
  }
  return fd_div_one(sum, total);
}

int fd_cells(int cells, int seed, int jitter, int period, int x, int y) {
  int n = max(cells, 1);
  int per = max(period, 1);
  int w = n;
  int jit = jitter * (FX_ONE / 128);
  int fxx = wmul(x / per, n);
  int fyy = wmul(y / per, n);
  int ix = fxx >> 16;
  int iy = fyy >> 16;
  int nearest = 2147483647;
  for (int oy = -1; oy <= 1; oy++) {
    for (int ox = -1; ox <= 1; ox++) {
      int cx = ix + ox;
      int cy = iy + oy;
      int px = wadd(wadd(cx << 16, FX_HALF), fx_mul(fd_hash(cx, cy, w, seed) - FX_HALF, jit));
      int py = wadd(wadd(cy << 16, FX_HALF), fx_mul(fd_hash(cx, cy, w, seed + 6151) - FX_HALF, jit));
      int ax = wsub(fxx, px);
      int ay = wsub(fyy, py);
      int d = wadd(fx_mul(ax, ax), fx_mul(ay, ay));
      nearest = min(nearest, d);
    }
  }
  return fx_clamp01(fx_sqrt(nearest));
}

int fx_rad(int x, int y) {
  int dx = int(uint(x) & 0xFFFFu) - FX_HALF;
  int dy = int(uint(y) & 0xFFFFu) - FX_HALF;
  return fx_sqrt(wadd(fx_mul(dx, dx), fx_mul(dy, dy)));
}

const int BAYER[16] = int[16](0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);

int floordiv(int a, int b) {
  int q = a / b;
  return (a - q * b) < 0 ? q - 1 : q;
}

// Integer square root of a small non-negative int — nine fixed rounds, the
// same nine on every implementation.
int isqrt_small(int v) {
  int r = 0;
  for (int b = 8; b >= 0; b--) {
    int c = r | (1 << b);
    if (c * c <= v) { r = c; }
  }
  return r;
}

// Fifteen fixed rounds, for form distances in Q4 pixels.
int isqrt15(int v) {
  int r = 0;
  for (int b = 14; b >= 0; b--) {
    int c = r | (1 << b);
    if (c * c <= v && c * c >= 0) { r = c; }
  }
  return r;
}

// Q16 pixels to Q16 tiles, floored — truncation toward zero would put a
// seam one sub-pixel wide at world zero.
int q16_div_floor(int a, int b) {
  int q = a / b;
  return (a - q * b) < 0 ? q - 1 : q;
}
`;

const VERT = `#version 300 es
in vec2 aPos;
out vec2 vUv;
void main() {
  vUv = aPos * 0.5 + 0.5;
  gl_Position = vec4(aPos, 0.0, 1.0);
}
`;

/** Build the whole fragment shader for one cart's material set. */
export function buildFragment(
  programs: Program[],
  tileSize: number,
): string {
  const fns: string[] = [];
  // The gradient taps cost four extra cover evaluations per fragment; a cart
  // whose formulas never read edge or along never pays for them.
  const usesBoundary = programs.some((program) => {
    for (let at = 0; at < program.code.length; ) {
      const op = program.code[at];
      if (op === OP.EDGE || op === OP.ALONG) { return true; }
      if (op === OP.RAMP) { break; }
      at += 1 + operandBytes(program.code, at);
    }
    return false;
  });

  for (let i = 0; i < programs.length; i++) {
    emitRange(programs[i].code, 0, programs[i].rampAt, `prog_${i}`, fns);
  }

  // One slot function per program — its own dither strength and ramp — then a
  // dispatcher, so a LAYER_META write can point any layer at any material
  // without recompiling. The programs are the specialization; the wiring is
  // registers.
  const slotFns = programs
    .map((program, i) => {
      const slots = `int[16](${Array.from({ length: 16 }, (_, s) => program.slots[s] ?? 0).join(', ')})`;
      const dither = Math.floor(program.dither / Math.max(1, program.slots.length));
      return `int slot_${i}(int x, int y, int t, int sxq, int syq, int edq, int alq) {
  int a = prog_${i}(x, y, t, sxq, syq, edq, alq);
  a = wadd(a, fx_mul(BAYER[(int(gl_FragCoord.y) & 3) * 4 + (int(gl_FragCoord.x) & 3)] * (FX_ONE / 16) - 30720, ${dither}));
  int level = min((fx_clamp01(clamp(a, 0, FX_ONE - 1)) * ${program.slots.length}) >> 16, ${program.slots.length - 1});
  return ${slots}[level];
}`;
    })
    .join('\n');

  const dispatch = `int surf_slot(int prog, int x, int y, int t, int sxq, int syq, int edq, int alq) {
  switch (prog) {
${programs.map((_, i) => `    case ${i}: return slot_${i}(x, y, t, sxq, syq, edq, alq);`).join('\n')}
    default: return 0;
  }
}`;

  const compose = `  for (int i = 0; i < 8; i++) {
    if ((uEnabled & (1 << i)) == 0 || uKind[i] != 1) {
      continue;
    }
    // This layer's world coordinate: the screen position seen THROUGH the
    // layer's bend — offset, inverse scale and angle about the screen
    // centre, scroll already folded into the offset by the host — then
    // converted to tiles in Q16.16.
    ivec4 bend = uBendT[i];
    int ex = wsub(wadd(basePx << 16, subX), ${(CONSOLE_W / 2) * 65536});
    int ey = wsub(wadd(basePy << 16, subY), ${(CONSOLE_H / 2) * 65536});
    int ca = fx_sin(wadd(bend.w, 16384));
    int sa = fx_sin(bend.w);
    int rx = fx_mul(wsub(fx_mul(ex, ca), fx_mul(ey, sa)), bend.z);
    int ry = fx_mul(wadd(fx_mul(ex, sa), fx_mul(ey, ca)), bend.z);
    int wxq = wadd(wadd(bend.x, ${(CONSOLE_W / 2) * 65536}), rx);
    int wyq = wadd(wadd(bend.y, ${(CONSOLE_H / 2) * 65536}), ry);
    int tileFx = q16_div_floor(wxq, ${tileSize});
    int tileFy = q16_div_floor(wyq, ${tileSize});
    int cover = 256;
    int edq = 0;
    int alq = 0;
    int hasMask = uMaskLayer[i] >= 0 ? 1 : 0;
    int formsHere = uFormLayers & (1 << i);
    if (hasMask != 0 || formsHere != 0) {
      uint mset = uint(uMaskSet[i]);
      cover = layer_cover(hasMask, mset, 1 << i, wxq, wyq);
      if (cover < 128) {
        continue;
      }
      // The boundary pair: signed coverage distance, and the world position
      // projected onto the edge tangent from the cover gradient — of the
      // TOTAL cover, so a form's rim is a boundary like any other. Emitted
      // only when some formula in this cart reads it.
      edq = (cover - 128) << 9;
${usesBoundary ? `      int htile = ${tileSize} << 15;
      int gx = layer_cover(hasMask, mset, 1 << i, wadd(wxq, htile), wyq)
             - layer_cover(hasMask, mset, 1 << i, wsub(wxq, htile), wyq);
      int gy = layer_cover(hasMask, mset, 1 << i, wxq, wadd(wyq, htile))
             - layer_cover(hasMask, mset, 1 << i, wxq, wsub(wyq, htile));
      int glen = isqrt_small(gx * gx + gy * gy);
      alq = ((-gy * (tileFx >> 6) + gx * (tileFy >> 6)) / max(glen, 1)) << 6;` : ''}
    }
    int fill = uFill[i];
    // The screen's own tile coordinate — the one no bend or warp moves.
    int sxq = q16_div_floor(wadd(basePx << 16, subX), ${tileSize});
    int syq = q16_div_floor(wadd(basePy << 16, subY), ${tileSize});
    int slot = surf_slot(fill & 0x1f, tileFx, tileFy, uTime, sxq, syq, edq, alq);
    // TRIM: inside the band along the mask edge, the ink slot draws instead
    // of the fill — the ornament wave breathes the band's width along the
    // boundary, which is how a coastline grows surf.
    ivec4 trim = uTrim[i];
    if (trim.x > 0 && uMaskLayer[i] >= 0) {
      int wave = fx_sin(wadd(tileFx, tileFy) / max(trim.w, 1));
      int weff = trim.x + ((wave * trim.z) >> 16);
      if (cover - 128 < weff) {
        slot = trim.y & 15;
      }
    }
    if (slot != 0) {
      vec3 src = uPalette[uBanks[((fill >> 5) & 0x1f) * 16 + slot]];
      color = blendMode(uBlend[i], src, color);
    }
  }\n`;

  fns.push(slotFns, dispatch);

  return `${PREAMBLE}

uniform ivec2 uScroll[8];
uniform ivec4 uBendT[8];
uniform int uBlend[8];
uniform int uKind[8];
uniform int uFill[8];
uniform int uMaskLayer[8];
uniform int uMaskSet[8];
uniform ivec4 uTrim[8];
uniform ivec4 uFormA[16];
uniform ivec4 uFormB[16];
uniform int uFormLayers;
uniform int uFormCount;
uniform int uEnabled;
uniform int uTime;
uniform int uBanks[512];
uniform vec3 uPalette[128];
uniform int uClear;
uniform ivec2 uMapSize;
uniform usampler2D uRegion;
uniform highp sampler3D uSnap;
in vec2 vUv;
out vec4 outColor;

vec3 blendMode(int mode, vec3 s, vec3 d) {
  if (mode == 1) { return min(s + d, 1.0); }
  if (mode == 2) { return (s + d) * 0.5; }
  if (mode == 3) { return max(d - s, 0.0); }
  if (mode == 4) { return s * d; }
  if (mode == 5) { return 1.0 - (1.0 - s) * (1.0 - d); }
  return s;
}

// The output stage, exactly where the silicon puts it: composite in true
// colour, meet the palette ONCE at the glass. The nearest-in-Oklab decision
// is baked into a 3D LUT at cart load — one fetch instead of 128 distances
// per fragment — and the ordered dither perturbs the colour BEFORE the
// lookup, so gradients still break into texture instead of banding.
vec3 snapToPalette(vec3 c, float jitter) {
  vec3 q = clamp(c + vec3(jitter), 0.0, 1.0);
  return texture(uSnap, q * (31.0 / 32.0) + (0.5 / 32.0)).rgb;
}

// The silicon's own rule: the region indicator sampled at the four nearest
// cell centres and interpolated, so the boundary falls BETWEEN cells. The raw
// value doubles as the edge's signed distance proxy — TRIM dresses it.
int mask_cover_raw(uint set, int tileFx, int tileFy) {
  int cellFx = wsub(tileFx, FX_HALF);
  int cellFy = wsub(tileFy, FX_HALF);
  int cx = cellFx >> 16;
  int cy = cellFy >> 16;
  int ux = int(uint(cellFx) & 0xFFFFu);
  int uy = int(uint(cellFy) & 0xFFFFu);
  int w = uMapSize.x;
  int h = uMapSize.y;
  int c00 = int((set >> (texelFetch(uRegion, ivec2(fd_wrap(cx, w), fd_wrap(cy, h)), 0).r & 15u)) & 1u);
  int c10 = int((set >> (texelFetch(uRegion, ivec2(fd_wrap(cx + 1, w), fd_wrap(cy, h)), 0).r & 15u)) & 1u);
  int c01 = int((set >> (texelFetch(uRegion, ivec2(fd_wrap(cx, w), fd_wrap(cy + 1, h)), 0).r & 15u)) & 1u);
  int c11 = int((set >> (texelFetch(uRegion, ivec2(fd_wrap(cx + 1, w), fd_wrap(cy + 1, h)), 0).r & 15u)) & 1u);
  // c is 0 or 1, so scaled-down products stay well inside 32 bits: the
  // coverage lands on an eight-bit scale and the threshold is its midpoint.
  int top = c00 * ((65536 - ux) >> 4) + c10 * (ux >> 4);
  int bottom = c01 * ((65536 - ux) >> 4) + c11 * (ux >> 4);
  return (top * ((65536 - uy) >> 8) + bottom * (uy >> 8)) >> 12;
}

// A layer's total coverage: its region mask, then every form that names
// it CSG'd in — subtract carves, intersect reveals, union adds. The gate,
// TRIM and the boundary pair all read THIS, which is why a crater's rim
// arrives dressed. Coordinates are world pixels Q16.
int layer_cover(int hasMask, uint mset, int lbit, int pxq, int pyq) {
  int cover = 256;
  if (hasMask != 0) {
    cover = mask_cover_raw(mset, q16_div_floor(pxq, ${tileSize}), q16_div_floor(pyq, ${tileSize}));
  }
  for (int f = 0; f < 16; f++) {
    if (f >= uFormCount) { break; }
    ivec4 fa = uFormA[f];
    if ((fa.y & lbit) == 0) { continue; }
    ivec4 fb = uFormB[f];
    int d;
    if ((fa.x & 3) == 1) {
      // Box: the smallest of the four edge distances.
      d = min(min(wsub(pxq, fa.z), wsub(fb.x, pxq)), min(wsub(pyq, fa.w), wsub(fb.y, pyq)));
    } else if ((fa.x & 3) == 2) {
      // Capsule: radius minus the distance to the segment A..B. The one
      // division is tamed the constant-time way: eight conditional
      // quarter-shifts bring both dot products under eighteen bits, so the
      // Q12 quotient can never overflow — the same eight steps on every
      // pixel, exactly as the law of time demands.
      int pax = clamp(wsub(pxq, fa.z) >> 12, -16384, 16384);
      int pay = clamp(wsub(pyq, fa.w) >> 12, -16384, 16384);
      int bax = clamp(wsub(fb.x, fa.z) >> 12, -16384, 16384);
      int bay = clamp(wsub(fb.y, fa.w) >> 12, -16384, 16384);
      int num = pax * bax + pay * bay;
      int den = bax * bax + bay * bay;
      for (int s = 0; s < 8; s++) {
        if ((abs(num) | den) >= (1 << 18)) { num = num >> 2; den = den >> 2; }
      }
      int t = clamp((num << 12) / max(den, 1), 0, 4096);
      int nx = pax - ((bax * t) >> 12);
      int ny = pay - ((bay * t) >> 12);
      d = wsub(fb.z, isqrt15(nx * nx + ny * ny) << 12);
    } else {
      // Disc: radius minus distance, Q4-pixel exact.
      int dx4 = clamp(wsub(pxq, fa.z) >> 12, -16384, 16384);
      int dy4 = clamp(wsub(pyq, fa.w) >> 12, -16384, 16384);
      d = wsub(fb.z, isqrt15(dx4 * dx4 + dy4 * dy4) << 12);
    }
    int fc = clamp((d >> 8) + 128, 0, 256);
    int fop = (fa.x >> 2) & 3;
    if (fop == 0) { cover = min(cover, 256 - fc); }
    else if (fop == 1) { cover = min(cover, fc); }
    else { cover = max(cover, fc); }
  }
  return cover;
}

${fns.join('\n')}

void main() {
  // Console-space position with sub-console-pixel precision: the integer
  // console pixel, and the 16-bit fraction of it this device pixel sits at.
  // vUv.y maps straight to world y so the target texture holds world-top at
  // v=0, the same orientation as the CPU frame upload — the video pass flips
  // both identically when it samples.
  float cxF = vUv.x * float(${CONSOLE_W});
  float cyF = vUv.y * float(${CONSOLE_H});
  int basePx = int(floor(cxF));
  int basePy = int(floor(cyF));
  int subX = int(fract(cxF) * 65536.0);
  int subY = int(fract(cyF) * 65536.0);
  vec3 color = uPalette[uClear];
${compose}
  float jitter = (float(BAYER[(int(gl_FragCoord.y) & 3) * 4 + (int(gl_FragCoord.x) & 3)]) / 16.0 - 0.5) * 0.024;
  outColor = vec4(snapToPalette(color, jitter), 1.0);
}
`;
}

/** The GL plumbing: one specialized program per cart, one underlay texture. */
export class SurfacePass {
  private gl: WebGL2RenderingContext;
  private program: WebGLProgram | null = null;
  private quad: WebGLBuffer;
  private fbo: WebGLFramebuffer;
  private target: WebGLTexture;
  private region: WebGLTexture;
  private snap: WebGLTexture;
  private width = 0;
  private height = 0;
  private uniforms = new Map<string, WebGLUniformLocation | null>();
  private mapW = 0;
  private mapH = 0;

  constructor(gl: WebGL2RenderingContext) {
    this.gl = gl;
    this.quad = gl.createBuffer()!;
    gl.bindBuffer(gl.ARRAY_BUFFER, this.quad);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
    this.fbo = gl.createFramebuffer()!;
    this.target = gl.createTexture()!;
    this.region = gl.createTexture()!;
    this.snap = gl.createTexture()!;
  }

  /** True when the cart carries materials the pass can draw. */
  get active(): boolean {
    return this.program !== null;
  }

  /** Compile the cart's specialized shader. Returns false when it has none. */
  setCart(
    surfaces: Uint8Array,
    palette: string[],
    tileSize: number,
    mapW: number,
    mapH: number,
  ): boolean {
    const gl = this.gl;
    this.dropProgram();
    this.mapW = mapW;
    this.mapH = mapH;

    const programs = parseSurfaces(surfaces);

    if (programs.length === 0) {
      return false;
    }

    const source = buildFragment(programs, tileSize);
    const program = this.link(VERT, source);

    if (!program) {
      return false;
    }

    this.program = program;

    for (const name of ['uScroll', 'uBlend', 'uKind', 'uFill', 'uMaskLayer', 'uMaskSet', 'uTrim', 'uBendT', 'uFormA', 'uFormB', 'uFormLayers', 'uFormCount', 'uEnabled', 'uTime', 'uBanks', 'uPalette', 'uClear', 'uMapSize', 'uRegion', 'uSnap']) {
      this.uniforms.set(name, gl.getUniformLocation(program, name));
    }

    gl.useProgram(program);
    const rgb = palette.flatMap((hex) => [
      parseInt(hex.slice(1, 3), 16) / 255,
      parseInt(hex.slice(3, 5), 16) / 255,
      parseInt(hex.slice(5, 7), 16) / 255,
    ]);
    gl.uniform3fv(this.uniforms.get('uPalette')!, new Float32Array(rgb));
    const lab: number[] = [];

    for (let i = 0; i < 128; i++) {
      const lin = [0, 1, 2].map((c) => Math.pow(Math.max(rgb[i * 3 + c], 0), 2.2));
      const l = Math.cbrt(0.4122214708 * lin[0] + 0.5363325363 * lin[1] + 0.0514459929 * lin[2]);
      const m = Math.cbrt(0.2119034982 * lin[0] + 0.6806995451 * lin[1] + 0.1073969566 * lin[2]);
      const s2 = Math.cbrt(0.0883024619 * lin[0] + 0.2817188376 * lin[1] + 0.6299787005 * lin[2]);
      lab.push(
        0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s2,
        1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s2,
        0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s2,
      );
    }

    gl.uniform2i(this.uniforms.get('uMapSize')!, mapW, mapH);
    // Bake the glass: nearest-in-Oklab of the 128 for every 32x32x32 colour
    // bin, once per cart. The fragment shader then snaps with one fetch.
    const lut = new Uint8Array(32 * 32 * 32 * 4);

    for (let bi = 0; bi < 32; bi++) {
      for (let gi = 0; gi < 32; gi++) {
        for (let ri = 0; ri < 32; ri++) {
          const want = [0, 1, 2].map((c) => Math.pow((([ri, gi, bi][c] + 0.5) / 32), 2.2));
          const l = Math.cbrt(0.4122214708 * want[0] + 0.5363325363 * want[1] + 0.0514459929 * want[2]);
          const m = Math.cbrt(0.2119034982 * want[0] + 0.6806995451 * want[1] + 0.1073969566 * want[2]);
          const s2 = Math.cbrt(0.0883024619 * want[0] + 0.2817188376 * want[1] + 0.6299787005 * want[2]);
          const wl = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s2;
          const wa = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s2;
          const wb = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s2;
          let best = 0;
          let closest = Infinity;

          for (let i = 0; i < 128; i++) {
            const dl = lab[i * 3] - wl;
            const da = lab[i * 3 + 1] - wa;
            const db = lab[i * 3 + 2] - wb;
            const dist = dl * dl + da * da + db * db;

            if (dist < closest) {
              closest = dist;
              best = i;
            }
          }

          const o = ((bi * 32 + gi) * 32 + ri) * 4;
          lut[o] = Math.round(rgb[best * 3] * 255);
          lut[o + 1] = Math.round(rgb[best * 3 + 1] * 255);
          lut[o + 2] = Math.round(rgb[best * 3 + 2] * 255);
          lut[o + 3] = 255;
        }
      }
    }

    gl.activeTexture(gl.TEXTURE6);
    gl.bindTexture(gl.TEXTURE_3D, this.snap);
    gl.texImage3D(gl.TEXTURE_3D, 0, gl.RGBA, 32, 32, 32, 0, gl.RGBA, gl.UNSIGNED_BYTE, lut);
    gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
    gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
    gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_3D, gl.TEXTURE_WRAP_R, gl.CLAMP_TO_EDGE);
    gl.uniform1i(this.uniforms.get('uSnap')!, 6);
    // The region sampler is an integer sampler and must ALWAYS see an R16UI
    // texture, even for a cart or scene with no masked layer — a default
    // float texture on the unit rejects the whole draw call.
    gl.activeTexture(gl.TEXTURE7);
    gl.bindTexture(gl.TEXTURE_2D, this.region);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.R16UI, 1, 1, 0, gl.RED_INTEGER, gl.UNSIGNED_SHORT, new Uint16Array(1));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
    gl.uniform1i(this.uniforms.get('uRegion')!, 7);
    return true;
  }

  /**
   * Draw the underlay for this frame and hand back its texture. Scrolls are
   * per layer in pixels; layer meta is the LIVE register state — a LAYER_META
   * write shows the next frame; region is the mask layer's live cells or null.
   */
  render(
    width: number,
    height: number,
    time: number,
    clear: number,
    enabled: number,
    scrolls: Int32Array,
    blends: Int32Array,
    meta: { kinds: Int32Array; fills: Int32Array; maskLayers: Int32Array; maskSets: Int32Array; trims: Int32Array; bends: Int32Array; formA: Int32Array; formB: Int32Array; formLayers: number; formCount: number },
    banks: Uint8Array,
    regionCells: Uint16Array | null,
  ): WebGLTexture | null {
    const gl = this.gl;

    if (!this.program) {
      return null;
    }

    if (width !== this.width || height !== this.height) {
      this.width = width;
      this.height = height;
      gl.bindTexture(gl.TEXTURE_2D, this.target);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    }

    gl.useProgram(this.program);

    gl.activeTexture(gl.TEXTURE6);
    gl.bindTexture(gl.TEXTURE_3D, this.snap);
    gl.uniform1i(this.uniforms.get('uSnap')!, 6);
    gl.activeTexture(gl.TEXTURE7);
    gl.bindTexture(gl.TEXTURE_2D, this.region);

    if (regionCells && this.mapW > 0) {
      gl.pixelStorei(gl.UNPACK_ALIGNMENT, 2);
      gl.texImage2D(
        gl.TEXTURE_2D, 0, gl.R16UI, this.mapW, this.mapH, 0,
        gl.RED_INTEGER, gl.UNSIGNED_SHORT, regionCells,
      );
      gl.pixelStorei(gl.UNPACK_ALIGNMENT, 4);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
    }

    gl.uniform1i(this.uniforms.get('uRegion')!, 7);

    gl.uniform2iv(this.uniforms.get('uScroll')!, scrolls);
    gl.uniform1iv(this.uniforms.get('uBlend')!, blends);
    gl.uniform1iv(this.uniforms.get('uKind')!, meta.kinds);
    gl.uniform1iv(this.uniforms.get('uFill')!, meta.fills);
    gl.uniform1iv(this.uniforms.get('uMaskLayer')!, meta.maskLayers);
    gl.uniform1iv(this.uniforms.get('uMaskSet')!, meta.maskSets);
    gl.uniform4iv(this.uniforms.get('uTrim')!, meta.trims);
    gl.uniform4iv(this.uniforms.get('uBendT')!, meta.bends);
    gl.uniform4iv(this.uniforms.get('uFormA')!, meta.formA);
    gl.uniform4iv(this.uniforms.get('uFormB')!, meta.formB);
    gl.uniform1i(this.uniforms.get('uFormLayers')!, meta.formLayers);
    gl.uniform1i(this.uniforms.get('uFormCount')!, meta.formCount);
    gl.uniform1i(this.uniforms.get('uEnabled')!, enabled);
    gl.uniform1i(this.uniforms.get('uTime')!, time | 0);
    gl.uniform1iv(this.uniforms.get('uBanks')!, new Int32Array(banks));
    gl.uniform1i(this.uniforms.get('uClear')!, clear & 0x7f);

    gl.bindFramebuffer(gl.FRAMEBUFFER, this.fbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, this.target, 0);
    gl.viewport(0, 0, width, height);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.quad);
    const pos = gl.getAttribLocation(this.program, 'aPos');
    gl.enableVertexAttribArray(pos);
    gl.vertexAttribPointer(pos, 2, gl.FLOAT, false, 0, 0);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    return this.target;
  }

  private link(vert: string, frag: string): WebGLProgram | null {
    const gl = this.gl;
    const compile = (kind: number, source: string) => {
      const shader = gl.createShader(kind)!;
      gl.shaderSource(shader, source);
      gl.compileShader(shader);

      if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) {
        // A surface program the transpiler mishandles must be loud: the cart
        // will render without its fills, and this names why.
        console.error('surface pass shader:', gl.getShaderInfoLog(shader));
        return null;
      }

      return shader;
    };

    const vs = compile(gl.VERTEX_SHADER, vert);
    const fs = compile(gl.FRAGMENT_SHADER, frag);

    if (!vs || !fs) {
      return null;
    }

    const program = gl.createProgram()!;
    gl.attachShader(program, vs);
    gl.attachShader(program, fs);
    gl.linkProgram(program);

    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
      console.error('surface pass link:', gl.getProgramInfoLog(program));
      return null;
    }

    return program;
  }

  private dropProgram() {
    if (this.program) {
      this.gl.deleteProgram(this.program);
      this.program = null;
    }
  }
}
