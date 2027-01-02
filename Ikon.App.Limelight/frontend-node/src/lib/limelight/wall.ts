import { Picture, type Cue } from './picture';

const VERTEX = `attribute vec2 p; void main() { gl_Position = vec4(p, 0.0, 1.0); }`;

// Each square of the wall is one bulb: a brass socket, dark glass, and a wire that glows from red through amber to white as it gets hot
const FRAGMENT = `precision highp float;
uniform sampler2D heat; uniform vec2 count; uniform float cell; uniform vec2 size; uniform float dimFrom;
float hot(vec2 c) { return (c.x < 0.0 || c.y < 0.0 || c.x >= count.x || c.y >= count.y) ? 0.0 : texture2D(heat, (c + 0.5) / count).r; }
vec3 glow(float h) { return mix(vec3(1.0, 0.24, 0.03), vec3(1.0, 0.63, 0.22), smoothstep(0.0, 0.55, h)) * h + vec3(1.0, 0.9, 0.7) * pow(h, 4.0) * 0.7; }
void main() {
  vec2 px = vec2(gl_FragCoord.x, size.y - gl_FragCoord.y);
  vec2 at = (px - 0.5 * (size - count * cell)) / cell;
  vec2 c = floor(at);
  vec2 q = at - c - 0.5;
  float d = length(q);
  float h = hot(c);
  vec3 col = vec3(0.052, 0.034, 0.026) * (1.0 - 0.35 * smoothstep(0.3, 0.7, d));
  col += vec3(0.16, 0.1, 0.05) * smoothstep(0.045, 0.0, abs(d - 0.4)) * (0.55 + 0.45 * -q.y * 2.0);
  float glass = smoothstep(0.37, 0.32, d);
  col = mix(col, vec3(0.085, 0.052, 0.036), glass);
  col += glass * vec3(0.5, 0.42, 0.36) * smoothstep(0.09, 0.0, length(q - vec2(-0.13, -0.15))) * 0.35;
  col += glass * glow(h) * (0.62 + 0.75 * exp(-d * d * 22.0));
  vec3 spill = vec3(0.0);
  for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) {
    vec2 o = vec2(float(x), float(y));
    vec2 r = q - o;
    spill += glow(hot(c + o)) * exp(-dot(r, r) * 1.15);
  }
  col += spill * 0.105;
  // The board in front has words on it, so the wall behind it is turned down
  float low = smoothstep(dimFrom - 0.03, dimFrom + 0.05, px.y / size.y) * step(1.0, c.x) * step(c.x, count.x - 2.0) * step(c.y, count.y - 2.0);
  col *= 1.0 - (dimFrom > 0.0 ? 0.78 : 0.93) * low;
  gl_FragColor = vec4(col, 1.0);
}`;

/** Draws the wall. Bulbs heat up at once and cool slowly, as old ones do. */
export class Wall {
  private readonly picture = new Picture();
  private readonly gl: WebGLRenderingContext;
  private readonly places: Record<string, WebGLUniformLocation | null> = {};
  private readonly texture: WebGLTexture | null;
  private readonly watch: ResizeObserver;
  private heat = new Float32Array(0);
  private bytes = new Uint8Array(0);
  private count = { w: 0, h: 0 };
  private faceHeight = 0.36;

  constructor(private readonly canvas: HTMLCanvasElement) {
    const gl = canvas.getContext('webgl', { alpha: false, antialias: false, powerPreference: 'low-power' });
    if (!gl) throw new Error('This browser cannot draw the wall');
    this.gl = gl;
    const program = gl.createProgram();
    for (const [type, source] of [[gl.VERTEX_SHADER, VERTEX], [gl.FRAGMENT_SHADER, FRAGMENT]] as const) {
      const shader = gl.createShader(type)!;
      gl.shaderSource(shader, source);
      gl.compileShader(shader);
      if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS) && !gl.isContextLost()) throw new Error(`The wall's shader: ${gl.getShaderInfoLog(shader) ?? ''}`);
      gl.attachShader(program, shader);
    }
    gl.linkProgram(program);
    gl.useProgram(program);
    for (const name of ['count', 'cell', 'size', 'dimFrom']) this.places[name] = gl.getUniformLocation(program, name);
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0);
    gl.bindAttribLocation(program, 0, 'p');
    gl.vertexAttribPointer(gl.getAttribLocation(program, 'p'), 2, gl.FLOAT, false, 0, 0);
    this.texture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.texture);
    for (const [name, value] of [[gl.TEXTURE_MIN_FILTER, gl.NEAREST], [gl.TEXTURE_MAG_FILTER, gl.NEAREST], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, name, value);
    gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
    this.watch = new ResizeObserver(() => this.fit());
    this.watch.observe(canvas);
    this.fit();
  }

  private fit() {
    const { canvas, gl } = this;
    const scale = Math.min(2, window.devicePixelRatio || 1);
    const wide = canvas.clientWidth;
    const high = canvas.clientHeight;
    if (wide === 0 || high === 0) return;
    canvas.width = Math.round(wide * scale);
    canvas.height = Math.round(high * scale);
    gl.viewport(0, 0, canvas.width, canvas.height);
    const cell = Math.max(6, Math.sqrt((wide * high) / 7800)) * scale;
    const w = Math.floor(canvas.width / cell);
    const h = Math.floor(canvas.height / cell);
    // A phone on its side has no room for the face above the board
    this.faceHeight = wide > high && high < 500 ? 1 : 0.36;
    this.count = { w, h };
    this.heat = new Float32Array(w * h);
    this.bytes = new Uint8Array(w * h);
    this.picture.size(w, h);
    gl.uniform2f(this.places.count, w, h);
    // A little stretched, so that whole bulbs reach every edge
    gl.uniform1f(this.places.cell, Math.max(canvas.width / w, canvas.height / h));
    gl.uniform2f(this.places.size, canvas.width, canvas.height);
    gl.uniform1f(this.places.dimFrom, this.faceHeight === 1 ? 0 : this.faceHeight);
  }

  draw(t: number, dt: number, cue: Cue) {
    const { gl, heat, bytes, count } = this;
    if (count.w === 0) return;
    const wanted = this.picture.draw(t, dt, cue, this.faceHeight);
    const up = 1 - Math.exp(-dt * 26);
    const down = 1 - Math.exp(-dt * 7);
    for (let i = 0; i < heat.length; i++) {
      const to = wanted[i * 4] / 255;
      heat[i] += (to - heat[i]) * (to > heat[i] ? up : down);
      bytes[i] = heat[i] * 255;
    }
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.LUMINANCE, count.w, count.h, 0, gl.LUMINANCE, gl.UNSIGNED_BYTE, bytes);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  }

  close() {
    this.watch.disconnect();
    this.gl.getExtension('WEBGL_lose_context')?.loseContext();
  }
}
