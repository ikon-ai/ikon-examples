import { type AnalogParams } from './analog';
import { SCREEN_H, SCREEN_W } from './silicon';

/**
 * The tube. The silicon hands over a 384x216 raster and this file is what the
 * glass does to it — genuinely the host's part of the machine, because the
 * boundary the crate offers is an RGBA framebuffer, never a GPU call.
 *
 * The signal stays at console resolution; the GLASS does not. Everything from
 * the phosphor inwards runs at the size of the displayed picture, so bleed,
 * halation and persistence have room to be smooth while the pixels themselves
 * stay hard-edged. A low-resolution game does not require a low-resolution tube.
 *
 * None of this is reachable from the wire, so no cart in any language can turn
 * it off.
 */

const CONSOLE_W = SCREEN_W;
const CONSOLE_H = SCREEN_H;

/**
 * The glass is a FIXED size, not the display's. A tube that tracked the monitor
 * would sample the analog stage differently for every user, and the game would
 * not look the same twice. Instead the entire stage — spot, bleed, halation,
 * scanlines, mask — is rendered at this one resolution and scaled to the
 * display exactly once, at the end.
 *
 * The FLOOR is 8x the console grid: the aperture mask is three phosphor stripes
 * per console pixel, so it needs at least six samples per console pixel to
 * exist at all, and the Gaussian spot wants about eight. Below that the mask
 * moires instead of resolving.
 *
 * Above the floor the tube tracks the picture. That does not cost consistency,
 * because every feature of the stage is measured in console pixels — a bigger
 * tube draws the same image with more samples, so a denser display buys less
 * aliasing rather than a different picture. A retina laptop asks for roughly
 * 3840 across, and rendering below that is what makes the whole stage look
 * soft.
 */
// Six times the 384x216 grid: below this the aperture mask moires; above,
// the tube tracks the display up to the 10x ceiling (exactly 4K).
const TUBE_MIN_W = CONSOLE_W * 6;
const TUBE_MIN_H = CONSOLE_H * 6;
const TUBE_QUANTUM = 64;

/** The backing store is capped here purely for fill rate; it cannot change the look. */
export const TUBE_MAX_W = 3840;
export const TUBE_MAX_H = 2160;

const QUAD = new Float32Array([-1, -1, 3, -1, -1, 3]);

/** aPos(2) aSeg(4) aColor(3) aEnergy(1) */

const VERT = `
attribute vec2 aPos;
varying vec2 vUv;
void main() {
  vUv = aPos * 0.5 + 0.5;
  gl_Position = vec4(aPos, 0.0, 1.0);
}
`;

// Phosphor decays, it does not average: a lit pixel keeps glowing and new light
// simply wins. max() rather than mix() is what stops persistence washing the
// whole picture toward grey.
const FRAG_PERSIST = `
precision highp float;
varying vec2 vUv;
uniform sampler2D uSrc;
uniform sampler2D uUnder;
uniform sampler2D uPrev;
uniform float uPersistence;
void main() {
  vec4 s = texture2D(uSrc, vUv);
  // Where the raster wrote nothing, the host-computed underlay shows —
  // sampled at the tube's own resolution, so its detail is finer than a
  // console pixel. The phosphor then decays over the merged picture.
  vec3 under = texture2D(uUnder, vec2(vUv.x, 1.0 - vUv.y)).rgb;
  vec3 src = mix(under, s.rgb, s.a);
  vec3 prev = texture2D(uPrev, vUv).rgb * uPersistence;
  gl_FragColor = vec4(max(src, prev), 1.0);
}
`;

const FRAG_BLUR = `
precision highp float;
varying vec2 vUv;
uniform sampler2D uSrc;
uniform vec2 uStep;
uniform float uThreshold;
void main() {
  vec3 sum = vec3(0.0);
  float weight = 0.0;
  for (int i = -6; i <= 6; i++) {
    float f = float(i);
    float w = exp(-(f * f) / 18.0);
    vec3 c = texture2D(uSrc, vUv + uStep * f).rgb;
    sum += max(c - uThreshold, 0.0) * w;
    weight += w;
  }
  gl_FragColor = vec4(sum / weight, 1.0);
}
`;

// Composite video gave chroma far less bandwidth than luma. Sampling luma at a
// console-pixel-snapped point and chroma from a spread of taps is that signal
// path, and it is why the built-in font stays readable while colored art
// smears.
const FRAG_COMPOSITE = `
precision highp float;
varying vec2 vUv;
uniform sampler2D uScene;
uniform sampler2D uBloom;
uniform vec2 uConsole;
uniform float uSnap;
uniform float uChromaBleed;
uniform float uHalation;
uniform float uScanline;
uniform float uMask;
uniform float uSaturation;
uniform float uBrightness;
uniform float uLines;

vec3 rgb2yiq(vec3 c) {
  return vec3(
    dot(c, vec3(0.299, 0.587, 0.114)),
    dot(c, vec3(0.596, -0.274, -0.322)),
    dot(c, vec3(0.211, -0.523, 0.312)));
}

vec3 yiq2rgb(vec3 c) {
  return vec3(
    c.x + 0.956 * c.y + 0.621 * c.z,
    c.x - 0.272 * c.y - 0.647 * c.z,
    c.x - 1.106 * c.y + 1.703 * c.z);
}

void main() {
  vec2 snapped = mix(vUv, (floor(vUv * uConsole) + 0.5) / uConsole, uSnap);
  vec3 core = texture2D(uScene, snapped).rgb;

  vec3 color;

  if (uChromaBleed > 0.001) {
    float luma = rgb2yiq(core).x;
    vec2 chroma = vec2(0.0);
    float weight = 0.0;

    for (int i = -4; i <= 4; i++) {
      float f = float(i);
      float w = exp(-(f * f) / 8.0);
      vec3 c = texture2D(uScene, vUv + vec2(f * uChromaBleed / uConsole.x, 0.0)).rgb;
      chroma += rgb2yiq(c).yz * w;
      weight += w;
    }

    color = yiq2rgb(vec3(luma, chroma / weight));
  } else {
    color = core;
  }

  color += texture2D(uBloom, vUv).rgb * uHalation;

  float grey = dot(color, vec3(0.299, 0.587, 0.114));
  color = mix(vec3(grey), color, uSaturation) * uBrightness;

  float line = 0.5 + 0.5 * cos(6.28318530718 * vUv.y * uLines);
  color *= mix(1.0 - uScanline, 1.0, line);

  // One phosphor triad per console pixel, so the mask is the same fraction of
  // the picture on a laptop and on a television.
  float grille = 0.5 + 0.5 * cos(6.28318530718 * vUv.x * uConsole.x * 3.0);
  color *= mix(1.0 - uMask, 1.0, grille);

  gl_FragColor = vec4(color, 1.0);
}
`;

// Bypass has to be the honest comparison: the signal with no machine in front
// of it.
const FRAG_PASSTHROUGH = `
precision highp float;
varying vec2 vUv;
uniform sampler2D uScene;
uniform sampler2D uUnder;
uniform vec2 uConsole;
uniform float uSnap;
void main() {
  vec2 snapped = mix(vUv, (floor(vUv * uConsole) + 0.5) / uConsole, uSnap);
  vec4 s = texture2D(uScene, snapped);
  vec3 under = texture2D(uUnder, vec2(vUv.x, 1.0 - vUv.y)).rgb;
  gl_FragColor = vec4(mix(under, s.rgb, s.a), 1.0);
}
`;

// The spot is a Gaussian all the way down. Drawing a crisp core and bolting a
// halo onto it is the neon-sign recipe; a real spot has no edge to find.
interface Target {
  texture: WebGLTexture;
  framebuffer: WebGLFramebuffer;
  width: number;
  height: number;
}

export interface PresentOptions {
  params: AnalogParams;
  bypass: boolean;
  rect: { x: number; y: number; width: number; height: number };
}

export class AnalogVideo {
  private readonly gl: WebGLRenderingContext | null;
  readonly gl2: WebGL2RenderingContext | null;
  private readonly programs = new Map<string, WebGLProgram>();

  /// A pass that would not build. It is a flag rather than a count of the
  /// programs, because a count is a number that has to be edited every time
  /// the stage gains or loses a pass — and when the beam went, it was not,
  /// so every cart drew to a black screen with nothing logged anywhere.
  private brokenProgram = false;
  private readonly uniforms = new Map<string, Map<string, WebGLUniformLocation | null>>();
  private quad: WebGLBuffer | null = null;
  private sceneTexture: WebGLTexture | null = null;
  private fallbackUnder: WebGLTexture | null = null;
  /// The host-rendered underlay for this frame, when the surface pass ran.
  underlay: WebGLTexture | null = null;
  private accum: [Target, Target] | null = null;
  private bloom: [Target, Target] | null = null;
  private faceplate: Target | null = null;
  private accumIndex = 0;
  private tubeWidth = 0;
  private tubeHeight = 0;

  constructor(canvas: HTMLCanvasElement) {
    const attrs = {
      alpha: false,
      antialias: false,
      depth: false,
      stencil: false,
      premultipliedAlpha: false,
      preserveDrawingBuffer: false,
    };
    this.gl2 = canvas.getContext('webgl2', attrs) as WebGL2RenderingContext | null;
    this.gl = this.gl2 ?? (canvas.getContext('webgl', attrs) as WebGLRenderingContext | null);

    if (!this.gl) {
      return;
    }

    const gl = this.gl;
    this.quad = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.quad);
    gl.bufferData(gl.ARRAY_BUFFER, QUAD, gl.STATIC_DRAW);

    this.compile('persist', VERT, FRAG_PERSIST, ['uSrc', 'uUnder', 'uPrev', 'uPersistence']);
    this.compile('blur', VERT, FRAG_BLUR, ['uSrc', 'uStep', 'uThreshold']);
    this.compile('composite', VERT, FRAG_COMPOSITE, [
      'uScene',
      'uBloom',
      'uConsole',
      'uSnap',
      'uChromaBleed',
      'uHalation',
      'uScanline',
      'uMask',
      'uSaturation',
      'uBrightness',
      'uLines',
    ]);
    this.compile('passthrough', VERT, FRAG_PASSTHROUGH, ['uScene', 'uUnder', 'uConsole', 'uSnap']);

    this.sceneTexture = this.createTexture(gl.NEAREST);
    this.fallbackUnder = this.createTexture(gl.NEAREST);
    gl.bindTexture(gl.TEXTURE_2D, this.fallbackUnder);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array([0, 0, 0, 255]));
    gl.disable(gl.DEPTH_TEST);
  }

  get ok(): boolean {
    return this.gl !== null && !this.brokenProgram;
  }

  /**
   * Mode S: the chip's framebuffer arrives as RGBA and is nearest-upscaled onto
   * the glass. Top row first, as the silicon writes it — the tube flips it on
   * upload rather than asking the chip to draw upside down.
   */
  present(rgba: Uint8Array, options: PresentOptions) {
    const gl = this.gl;

    if (!gl || !this.ok || rgba.length < CONSOLE_W * CONSOLE_H * 4) {
      return;
    }

    this.ensureTube(options.rect);

    gl.bindTexture(gl.TEXTURE_2D, this.sceneTexture);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, CONSOLE_W, CONSOLE_H, 0, gl.RGBA, gl.UNSIGNED_BYTE, rgba);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);

    this.runTube(this.sceneTexture!, options);
  }

  dispose() {
    const gl = this.gl;

    if (!gl) {
      return;
    }

    for (const program of this.programs.values()) {
      gl.deleteProgram(program);
    }

    this.programs.clear();
    this.release();

    if (this.quad) {
      gl.deleteBuffer(this.quad);
    }

    if (this.sceneTexture) {
      gl.deleteTexture(this.sceneTexture);
      this.sceneTexture = null;
    }

    this.quad = null;
  }

  private runTube(source: WebGLTexture, options: PresentOptions) {
    const gl = this.gl!;
    const { params, bypass, rect } = options;
    const canvas = gl.canvas as HTMLCanvasElement;

    // The bezel: everything the 16:9 picture does not cover.
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.viewport(0, 0, canvas.width, canvas.height);
    gl.clearColor(0.04, 0.05, 0.08, 1);
    gl.clear(gl.COLOR_BUFFER_BIT);

    if (bypass) {
      gl.viewport(rect.x, rect.y, rect.width, rect.height);
      const pass = this.use('passthrough', this.quad);
      this.bindTexture(0, source, pass.get('uScene'));
      this.bindTexture(1, this.underlay ?? this.fallbackUnder!, pass.get('uUnder'));
      gl.uniform2f(pass.get('uConsole') ?? null, CONSOLE_W, CONSOLE_H);
      gl.uniform1f(pass.get('uSnap') ?? null, 1);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      return;
    }

    const persistence = params.persistence;
    const bloomAmount = params.halation;
    const bloomRadius = params.halationRadius;
    const brightness = params.brightness;

    const accum = this.accum!;
    const bloom = this.bloom!;
    const previous = accum[this.accumIndex];
    const current = accum[1 - this.accumIndex];
    this.accumIndex = 1 - this.accumIndex;

    this.bindTarget(current);
    const persist = this.use('persist', this.quad);
    this.bindTexture(0, source, persist.get('uSrc'));
    this.bindTexture(1, previous.texture, persist.get('uPrev'));
    this.bindTexture(2, this.underlay ?? this.fallbackUnder!, persist.get('uUnder'));
    gl.uniform1f(persist.get('uPersistence') ?? null, persistence);
    gl.drawArrays(gl.TRIANGLES, 0, 3);

    this.bindTarget(bloom[0]);
    let blur = this.use('blur', this.quad);
    this.bindTexture(0, current.texture, blur.get('uSrc'));
    gl.uniform2f(blur.get('uStep') ?? null, bloomRadius / CONSOLE_W, 0);
    gl.uniform1f(blur.get('uThreshold') ?? null, 0.45);
    gl.drawArrays(gl.TRIANGLES, 0, 3);

    this.bindTarget(bloom[1]);
    blur = this.use('blur', this.quad);
    this.bindTexture(0, bloom[0].texture, blur.get('uSrc'));
    gl.uniform2f(blur.get('uStep') ?? null, 0, bloomRadius / CONSOLE_H);
    gl.uniform1f(blur.get('uThreshold') ?? null, 0);
    gl.drawArrays(gl.TRIANGLES, 0, 3);

    // The finished picture is assembled on the faceplate at the tube's own
    // resolution — mask and scanlines included — so the display never sees a
    // partially-built image at its own scale. No fade is needed: at 8x the
    // console grid the stripes always resolve, and a small window simply
    // downsamples them away instead of aliasing.
    this.bindTarget(this.faceplate!);

    const composite = this.use('composite', this.quad);
    this.bindTexture(0, current.texture, composite.get('uScene'));
    this.bindTexture(1, bloom[1].texture, composite.get('uBloom'));
    gl.uniform2f(composite.get('uConsole') ?? null, CONSOLE_W, CONSOLE_H);
    gl.uniform1f(composite.get('uSnap') ?? null, 1);
    gl.uniform1f(composite.get('uChromaBleed') ?? null, params.chromaBleed);
    gl.uniform1f(composite.get('uHalation') ?? null, bloomAmount);
    gl.uniform1f(composite.get('uScanline') ?? null, params.scanline);
    gl.uniform1f(composite.get('uMask') ?? null, params.mask);
    gl.uniform1f(composite.get('uSaturation') ?? null, params.saturation);
    gl.uniform1f(composite.get('uBrightness') ?? null, brightness);
    gl.uniform1f(composite.get('uLines') ?? null, CONSOLE_H);
    gl.drawArrays(gl.TRIANGLES, 0, 3);

    // The one and only rescale between the console and the viewer.
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.viewport(rect.x, rect.y, rect.width, rect.height);
    const toGlass = this.use('passthrough', this.quad);
    this.bindTexture(0, this.faceplate!.texture, toGlass.get('uScene'));
    gl.uniform2f(toGlass.get('uConsole') ?? null, CONSOLE_W, CONSOLE_H);
    gl.uniform1f(toGlass.get('uSnap') ?? null, 0);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  }

  private compile(name: string, vertexSource: string, fragmentSource: string, names: string[]) {
    const gl = this.gl!;
    const vertex = this.shader(gl.VERTEX_SHADER, vertexSource);
    const fragment = this.shader(gl.FRAGMENT_SHADER, fragmentSource);

    if (!vertex || !fragment) {
      this.brokenProgram = true;
      return;
    }

    const program = gl.createProgram();

    if (!program) {
      this.brokenProgram = true;
      return;
    }

    gl.attachShader(program, vertex);
    gl.attachShader(program, fragment);
    gl.bindAttribLocation(program, 0, 'aPos');
    gl.bindAttribLocation(program, 1, 'aSeg');
    gl.bindAttribLocation(program, 2, 'aColor');
    gl.bindAttribLocation(program, 3, 'aEnergy');
    gl.linkProgram(program);
    gl.deleteShader(vertex);
    gl.deleteShader(fragment);

    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
      console.error(`Demake analog stage: ${name} failed to link`, gl.getProgramInfoLog(program));
      gl.deleteProgram(program);
      this.brokenProgram = true;
      return;
    }

    const locations = new Map<string, WebGLUniformLocation | null>();

    for (const uniform of names) {
      locations.set(uniform, gl.getUniformLocation(program, uniform));
    }

    this.programs.set(name, program);
    this.uniforms.set(name, locations);
  }

  private shader(type: number, source: string): WebGLShader | null {
    const gl = this.gl!;
    const shader = gl.createShader(type);

    if (!shader) {
      return null;
    }

    gl.shaderSource(shader, source);
    gl.compileShader(shader);

    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) {
      console.error('Demake analog stage: shader failed to compile', gl.getShaderInfoLog(shader));
      gl.deleteShader(shader);
      return null;
    }

    return shader;
  }

  private use(name: string, buffer: WebGLBuffer | null): Map<string, WebGLUniformLocation | null> {
    const gl = this.gl!;
    gl.useProgram(this.programs.get(name)!);
    gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
    gl.enableVertexAttribArray(0);
    gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);

    return this.uniforms.get(name)!;
  }

  private bindTexture(unit: number, texture: WebGLTexture | null, location: WebGLUniformLocation | null | undefined) {
    const gl = this.gl!;
    gl.activeTexture(gl.TEXTURE0 + unit);
    gl.bindTexture(gl.TEXTURE_2D, texture);
    gl.uniform1i(location ?? null, unit);
  }

  private bindTarget(target: Target) {
    const gl = this.gl!;
    gl.bindFramebuffer(gl.FRAMEBUFFER, target.framebuffer);
    gl.viewport(0, 0, target.width, target.height);
  }

  private createTexture(filter: number): WebGLTexture | null {
    const gl = this.gl!;
    const texture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, texture);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, filter);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, filter);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    return texture;
  }

  private createTarget(width: number, height: number): Target {
    const gl = this.gl!;
    const texture = this.createTexture(gl.LINEAR)!;
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);

    const framebuffer = gl.createFramebuffer()!;
    gl.bindFramebuffer(gl.FRAMEBUFFER, framebuffer);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, texture, 0);
    gl.clearColor(0, 0, 0, 1);
    gl.clear(gl.COLOR_BUFFER_BIT);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);

    return { texture, framebuffer, width, height };
  }

  private ensureTube(rect: { width: number; height: number }) {
    // Round UP: a tube even slightly short of the picture is upscaled, which is
    // the softness this sizing exists to prevent.
    const fit = (value: number, min: number, max: number) =>
      Math.max(min, Math.min(max, Math.ceil(value / TUBE_QUANTUM) * TUBE_QUANTUM));

    const width = fit(rect.width, TUBE_MIN_W, TUBE_MAX_W);
    const height = fit(rect.height, TUBE_MIN_H, TUBE_MAX_H);

    if (this.accum && this.tubeWidth === width && this.tubeHeight === height) {
      return;
    }

    this.release();
    this.tubeWidth = width;
    this.tubeHeight = height;
    this.accum = [this.createTarget(width, height), this.createTarget(width, height)];
    this.bloom = [
      this.createTarget(Math.max(1, width >> 1), Math.max(1, height >> 1)),
      this.createTarget(Math.max(1, width >> 1), Math.max(1, height >> 1)),
    ];
    this.faceplate = this.createTarget(width, height);

    // Debug/validation handle: a tube smaller than the picture means every
    // pixel of the stage is being upscaled on its way to the viewer.
    (window as unknown as { __demakeTube?: object }).__demakeTube = {
      tubeWidth: width,
      tubeHeight: height,
      rectWidth: Math.round(rect.width),
      rectHeight: Math.round(rect.height),
      covered: width >= Math.round(rect.width) && height >= Math.round(rect.height),
    };
  }

  private release() {
    const gl = this.gl;

    if (!gl) {
      return;
    }

    const targets = [
      ...(this.accum ?? []),
      ...(this.bloom ?? []),
      ...(this.faceplate ? [this.faceplate] : []),
    ];

    for (const target of targets) {
      gl.deleteTexture(target.texture);
      gl.deleteFramebuffer(target.framebuffer);
    }

    this.accum = null;
    this.bloom = null;
    this.faceplate = null;
  }
}
