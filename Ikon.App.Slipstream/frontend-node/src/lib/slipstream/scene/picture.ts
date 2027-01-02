import * as THREE from 'three';

const SCREEN = /* glsl */ `varying vec2 vUv; void main() { vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }`;

const pass = (fragmentShader: string, uniforms: Record<string, THREE.IUniform>) => new THREE.ShaderMaterial({ uniforms, vertexShader: SCREEN, fragmentShader, depthTest: false, depthWrite: false });

/** Turns the light of the scene into the finished picture: glow around what is bright, speed at the edges, and the colours of film. */
export class Picture {
  /** The scene is drawn into this first, with light brighter than white. */
  readonly full: THREE.WebGLRenderTarget;
  private readonly steps: THREE.WebGLRenderTarget[];
  private readonly scene = new THREE.Scene();
  private readonly eye = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  private readonly sheet = new THREE.Mesh(new THREE.PlaneGeometry(2, 2));
  private readonly down = pass(DOWN, { uFrom: { value: null }, uPixel: { value: new THREE.Vector2() }, uFirst: { value: 0 } });
  private readonly up = pass(UP, { uFrom: { value: null }, uPixel: { value: new THREE.Vector2() } });
  private readonly last = pass(LAST, { uFrom: { value: null }, uGlow: { value: null }, uFast: { value: 0 }, uTime: { value: 0 }, uEdge: { value: 1 } });

  constructor(private readonly renderer: THREE.WebGLRenderer, samples: number) {
    const half = { type: THREE.HalfFloatType, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter };
    this.full = new THREE.WebGLRenderTarget(4, 4, { ...half, samples });
    this.steps = Array.from({ length: 5 }, () => new THREE.WebGLRenderTarget(4, 4, { ...half, depthBuffer: false }));
    this.up.blending = THREE.AdditiveBlending;
    this.up.transparent = true;
    this.sheet.frustumCulled = false;
    this.scene.add(this.sheet);
  }

  resize(width: number, height: number) {
    this.full.setSize(width, height);
    this.steps.forEach((t, i) => t.setSize(Math.max(2, width >> (i + 1)), Math.max(2, height >> (i + 1))));
  }

  /** fast: 0 to 1, how much the edges rush past. isWhole: one view fills the picture. */
  finish(fast: number, time: number, isWhole: boolean) {
    const { steps } = this;
    let from = this.full;
    steps.forEach((to, i) => {
      this.down.uniforms.uFrom.value = from.texture;
      this.down.uniforms.uPixel.value.set(1 / from.width, 1 / from.height);
      this.down.uniforms.uFirst.value = i === 0 ? 1 : 0;
      this.run(this.down, to);
      from = to;
    });
    this.renderer.autoClear = false;
    for (let i = steps.length - 1; i > 0; i--) {
      this.up.uniforms.uFrom.value = steps[i].texture;
      this.up.uniforms.uPixel.value.set(1 / steps[i].width, 1 / steps[i].height);
      this.run(this.up, steps[i - 1]);
    }
    const u = this.last.uniforms;
    u.uFrom.value = this.full.texture;
    u.uGlow.value = steps[0].texture;
    u.uFast.value = isWhole ? fast : 0;
    u.uEdge.value = isWhole ? 1 : 0;
    u.uTime.value = time;
    this.run(this.last, null);
    this.renderer.autoClear = true;
  }

  close() {
    [this.full, ...this.steps].forEach((t) => t.dispose());
    [this.down, this.up, this.last].forEach((m) => m.dispose());
    this.sheet.geometry.dispose();
  }

  private run(material: THREE.ShaderMaterial, to: THREE.WebGLRenderTarget | null) {
    this.sheet.material = material;
    this.renderer.setRenderTarget(to);
    this.renderer.render(this.scene, this.eye);
  }
}

const DOWN = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform vec2 uPixel;
uniform float uFirst;
vec3 take(vec2 off) {
  vec3 c = min(texture2D(uFrom, vUv + off * uPixel).rgb, vec3(20.0));
  if (uFirst > 0.5) {
    float l = max(c.r, max(c.g, c.b));
    c *= smoothstep(0.9, 2.2, l);
  }
  return c;
}
void main() {
  vec3 c = take(vec2(0.0)) * 0.25;
  c += (take(vec2(1.0, 1.0)) + take(vec2(-1.0, 1.0)) + take(vec2(1.0, -1.0)) + take(vec2(-1.0, -1.0))) * 0.125;
  c += (take(vec2(2.0, 0.0)) + take(vec2(-2.0, 0.0)) + take(vec2(0.0, 2.0)) + take(vec2(0.0, -2.0))) * 0.0625;
  gl_FragColor = vec4(c, 1.0);
}`;

const UP = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform vec2 uPixel;
void main() {
  vec3 c = texture2D(uFrom, vUv).rgb * 0.25;
  for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) {
    if (x == 0 && y == 0) continue;
    c += texture2D(uFrom, vUv + vec2(float(x), float(y)) * uPixel).rgb * (x == 0 || y == 0 ? 0.125 : 0.0625);
  }
  gl_FragColor = vec4(c * 0.8, 1.0);
}`;

const LAST = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform sampler2D uGlow;
uniform float uFast;
uniform float uTime;
uniform float uEdge;
// Stephen Hill's fit of the ACES film curve, as in three.js
vec3 film(vec3 c) {
  const mat3 into = mat3(0.59719, 0.07600, 0.02840, 0.35458, 0.90834, 0.13383, 0.04823, 0.01566, 0.83777);
  const mat3 back = mat3(1.60475, -0.10208, -0.00327, -0.53108, 1.10813, -0.07276, -0.07367, -0.00605, 1.07602);
  c = into * c;
  c = (c * (c + 0.0245786) - 0.000090537) / (c * (0.983729 * c + 0.4329510) + 0.238081);
  return clamp(back * c, 0.0, 1.0);
}
void main() {
  vec2 out_ = vUv - vec2(0.5, 0.52);
  float edge = length(out_ * vec2(1.15, 1.0));
  vec3 c = texture2D(uFrom, vUv).rgb;
  float blur = uFast * smoothstep(0.22, 0.72, edge);
  if (blur > 0.01) {
    float start = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453);
    for (int i = 1; i < 8; i++) c += texture2D(uFrom, vUv - out_ * (float(i) - start) * 0.014 * blur).rgb;
    c /= 8.0;
  }
  c += texture2D(uGlow, vUv).rgb * 0.11;
  c = film(c * 1.5);
  float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
  c = mix(vec3(grey), c, 1.2);
  c *= 1.0 - 0.26 * uEdge * smoothstep(0.42, 0.95, edge);
  c = mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
  c += (fract(sin(dot(gl_FragCoord.xy + fract(uTime) * 61.0, vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 180.0;
  gl_FragColor = vec4(c, 1.0);
}`;
