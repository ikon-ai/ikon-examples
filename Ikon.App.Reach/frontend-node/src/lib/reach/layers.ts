import type { CustomLayerInterface, CustomRenderMethodInput, Map as MapLibreMap } from 'maplibre-gl';
import type { Field } from './field';

function program(gl: WebGL2RenderingContext, vertex: string, fragment: string): WebGLProgram {
  const made = gl.createProgram();
  for (const [type, source] of [
    [gl.VERTEX_SHADER, vertex],
    [gl.FRAGMENT_SHADER, fragment],
  ] as const) {
    const shader = gl.createShader(type)!;
    gl.shaderSource(shader, `#version 300 es\nprecision highp float;\n${source}`);
    gl.compileShader(shader);
    if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(shader) ?? 'A shader did not compile');
    gl.attachShader(made, shader);
  }
  gl.linkProgram(made);
  return made;
}

/** The map's matrix moved to an origin, so that places near it keep their precision as 32-bit numbers. */
function around(matrix: ArrayLike<number>, [x, y]: [number, number]): Float32Array {
  const out = Float32Array.from(matrix);
  for (let i = 0; i < 4; i++) out[12 + i] = matrix[i] * x + matrix[4 + i] * y + matrix[12 + i];
  return out;
}

/** The area within reach, in three steps of time, with what the changes gained and lost. */
export class ReachLayer implements CustomLayerInterface {
  readonly id = 'reach';
  readonly type = 'custom' as const;
  /** Seconds after the start up to which the area is shown. */
  front = 0;
  limit = 1800;
  private gl!: WebGL2RenderingContext;
  private draw!: WebGLProgram;
  private texture!: WebGLTexture;
  private corners!: WebGLBuffer;
  private dirty = true;

  constructor(private readonly field: Field) {}

  refresh(): void {
    this.dirty = true;
  }

  onAdd(_: MapLibreMap, context: WebGLRenderingContext | WebGL2RenderingContext): void {
    const gl = (this.gl = context as WebGL2RenderingContext);
    this.draw = program(
      gl,
      `uniform mat4 matrix; uniform vec2 size; in vec2 corner; out vec2 at;
       void main() { at = corner; gl_Position = matrix * vec4(corner * size, 0.0, 1.0); }`,
      `uniform sampler2D field; uniform float limit; uniform float front; in vec2 at; out vec4 color;
       float inside(float seconds, float edge) { float w = max(fwidth(seconds), 1.0); return 1.0 - smoothstep(edge - w, edge + w, seconds); }
       void main() {
         vec2 seconds = texture(field, at).rg;
         float shown = min(front, limit);
         float now = inside(seconds.g, shown);
         float today = inside(seconds.r, shown);
         vec3 far = vec3(0.737, 0.678, 0.984), middle = vec3(0.514, 0.400, 0.949), near = vec3(0.294, 0.169, 0.839);
         vec3 base = mix(far, mix(middle, near, inside(seconds.g, limit / 3.0)), inside(seconds.g, limit * 2.0 / 3.0));
         vec3 gained = vec3(0.698, 0.925, 0.180), lost = vec3(0.976, 0.557, 0.463);
         vec3 fill = mix(base, gained, 1.0 - today);
         float cover = max(now, today);
         float edge = front < limit ? now * (1.0 - inside(seconds.g, shown - 45.0)) : 0.0;
         vec3 paint = mix(mix(lost, fill, now), vec3(1.0), edge * 0.7);
         float alpha = cover * 0.8;
         color = vec4(paint * alpha, alpha);
       }`,
    );
    this.texture = gl.createTexture();
    this.corners = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, this.corners);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 0, 1, 1, 1]), gl.STATIC_DRAW);
  }

  render(_: WebGLRenderingContext | WebGL2RenderingContext, { defaultProjectionData }: CustomRenderMethodInput): void {
    const { gl, field, draw } = this;
    gl.useProgram(draw);
    gl.activeTexture(gl.TEXTURE0);
    gl.bindTexture(gl.TEXTURE_2D, this.texture);
    if (this.dirty) {
      gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
      gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RG16F, field.width, field.height, 0, gl.RG, gl.FLOAT, field.seconds);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      this.dirty = false;
    }
    gl.uniformMatrix4fv(gl.getUniformLocation(draw, 'matrix'), false, around(defaultProjectionData.mainMatrix as unknown as number[], [field.west, field.north]));
    gl.uniform2f(gl.getUniformLocation(draw, 'size'), field.width * field.cell, field.height * field.cell);
    gl.uniform1f(gl.getUniformLocation(draw, 'limit'), this.limit);
    gl.uniform1f(gl.getUniformLocation(draw, 'front'), this.front);
    gl.uniform1i(gl.getUniformLocation(draw, 'field'), 0);
    const corner = gl.getAttribLocation(draw, 'corner');
    gl.bindBuffer(gl.ARRAY_BUFFER, this.corners);
    gl.enableVertexAttribArray(corner);
    gl.vertexAttribPointer(corner, 2, gl.FLOAT, false, 0, 0);
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
    gl.disable(gl.DEPTH_TEST);
    gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
  }
}

/** Every vehicle on its way, as a dot. */
export class VehicleLayer implements CustomLayerInterface {
  readonly id = 'vehicles';
  readonly type = 'custom' as const;
  /** x, y from the origin and size of each vehicle. */
  readonly dots = new Float32Array(3 * 6000);
  count = 0;
  private gl!: WebGL2RenderingContext;
  private draw!: WebGLProgram;
  private buffer!: WebGLBuffer;
  private map!: MapLibreMap;

  constructor(readonly origin: [number, number]) {}

  onAdd(map: MapLibreMap, context: WebGLRenderingContext | WebGL2RenderingContext): void {
    const gl = (this.gl = context as WebGL2RenderingContext);
    this.map = map;
    this.draw = program(
      gl,
      `uniform mat4 matrix; uniform float scale; in vec3 dot3; out float size;
       void main() { gl_Position = matrix * vec4(dot3.xy, 0.0, 1.0); size = dot3.z * scale; gl_PointSize = size; }`,
      `in float size; out vec4 color;
       void main() {
         float d = length(gl_PointCoord - 0.5) * size;
         float dot1 = 1.0 - smoothstep(size * 0.5 - 1.0, size * 0.5, d);
         float core = 1.0 - smoothstep(size * 0.31 - 0.5, size * 0.31 + 0.5, d);
         color = vec4(mix(vec3(1.0), vec3(0.106, 0.075, 0.251), core) * dot1, dot1);
       }`,
    );
    this.buffer = gl.createBuffer();
  }

  render(_: WebGLRenderingContext | WebGL2RenderingContext, { defaultProjectionData }: CustomRenderMethodInput): void {
    if (this.count === 0) return;
    const { gl, draw } = this;
    gl.useProgram(draw);
    gl.uniformMatrix4fv(gl.getUniformLocation(draw, 'matrix'), false, around(defaultProjectionData.mainMatrix as unknown as number[], this.origin));
    gl.uniform1f(gl.getUniformLocation(draw, 'scale'), Math.min(9, Math.max(3, (this.map.getZoom() - 7.5) * 1.3)) * devicePixelRatio);
    const dot = gl.getAttribLocation(draw, 'dot3');
    gl.bindBuffer(gl.ARRAY_BUFFER, this.buffer);
    gl.bufferData(gl.ARRAY_BUFFER, this.dots.subarray(0, this.count * 3), gl.STREAM_DRAW);
    gl.enableVertexAttribArray(dot);
    gl.vertexAttribPointer(dot, 3, gl.FLOAT, false, 0, 0);
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
    gl.disable(gl.DEPTH_TEST);
    gl.drawArrays(gl.POINTS, 0, this.count);
  }
}
