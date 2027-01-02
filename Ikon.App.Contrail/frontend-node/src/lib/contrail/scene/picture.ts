import * as THREE from 'three';

const SCREEN = /* glsl */ `varying vec2 vUv; void main() { vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }`;
const pass = (fragmentShader: string, uniforms: Record<string, THREE.IUniform>) => new THREE.ShaderMaterial({ uniforms, vertexShader: SCREEN, fragmentShader, depthTest: false, depthWrite: false });

/** Puts the world, the clouds and the trails together, and gives them the glow and the colours of film. */
export class Picture {
  /** The world, with light brighter than white, and how far away everything is. */
  readonly world: THREE.WebGLRenderTarget;
  private readonly whole: THREE.WebGLRenderTarget;
  private readonly steps: THREE.WebGLRenderTarget[];
  private readonly scene = new THREE.Scene();
  private readonly eye = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  private readonly sheet = new THREE.Mesh(new THREE.PlaneGeometry(2, 2));
  private readonly lay = pass(LAY, { uWorld: { value: null }, uCloud: { value: null }, uPixel: { value: new THREE.Vector2() } });
  private readonly down = pass(DOWN, { uFrom: { value: null }, uPixel: { value: new THREE.Vector2() }, uFirst: { value: 0 } });
  private readonly up = pass(UP, { uFrom: { value: null }, uPixel: { value: new THREE.Vector2() } });
  private readonly last = pass(LAST, { uFrom: { value: null }, uGlow: { value: null }, uFast: { value: 0 }, uTime: { value: 0 }, uRain: { value: 0 }, uTilt: { value: 0 }, uAspect: { value: 1 }, uNight: { value: 0 } });

  constructor(private readonly renderer: THREE.WebGLRenderer, samples: number) {
    const half = { type: THREE.HalfFloatType, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter } as const;
    this.world = new THREE.WebGLRenderTarget(4, 4, { ...half, samples, depthTexture: new THREE.DepthTexture(4, 4, THREE.FloatType) });
    this.whole = new THREE.WebGLRenderTarget(4, 4, { ...half, depthBuffer: false });
    this.steps = Array.from({ length: 5 }, () => new THREE.WebGLRenderTarget(4, 4, { ...half, depthBuffer: false }));
    this.up.blending = THREE.AdditiveBlending;
    this.up.transparent = true;
    this.sheet.frustumCulled = false;
    this.scene.add(this.sheet);
  }

  resize(width: number, height: number) {
    this.world.setSize(width, height);
    this.whole.setSize(width, height);
    this.steps.forEach((t, i) => t.setSize(Math.max(2, width >> (i + 1)), Math.max(2, height >> (i + 1))));
  }

  /** Lays the clouds over the world. What is drawn next lands on top of both. */
  layClouds(clouds: THREE.WebGLRenderTarget) {
    this.lay.uniforms.uWorld.value = this.world.texture;
    this.lay.uniforms.uCloud.value = clouds.textures[0];
    this.lay.uniforms.uPixel.value.set(1 / clouds.width, 1 / clouds.height);
    this.run(this.lay, this.whole);
  }

  /** fast: 0 to 1, how much the edges rush past. tilt: how the horizon leans, for the rain. */
  finish(fast: number, time: number, rain: number, tilt: number, night: number) {
    const { steps } = this;
    let from = this.whole;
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
    u.uFrom.value = this.whole.texture;
    u.uGlow.value = steps[0].texture;
    u.uFast.value = fast;
    u.uTime.value = time;
    u.uRain.value = rain;
    u.uTilt.value = tilt;
    u.uNight.value = night;
    u.uAspect.value = this.whole.width / this.whole.height;
    this.run(this.last, null);
    this.renderer.autoClear = true;
  }

  close() {
    this.world.depthTexture?.dispose();
    [this.world, this.whole, ...this.steps].forEach((t) => t.dispose());
    [this.lay, this.down, this.up, this.last].forEach((m) => m.dispose());
    this.sheet.geometry.dispose();
  }

  private run(material: THREE.ShaderMaterial, to: THREE.WebGLRenderTarget | null) {
    this.sheet.material = material;
    this.renderer.setRenderTarget(to);
    this.renderer.render(this.scene, this.eye);
  }
}

const LAY = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uWorld;
uniform sampler2D uCloud;
uniform vec2 uPixel;
void main() {
  // The clouds are drawn with few and scattered steps. Every nine neighbours have all the steps between them
  vec4 c = vec4(0.0);
  for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) c += texture2D(uCloud, vUv + uPixel * vec2(x, y));
  c /= 9.0;
  gl_FragColor = vec4(min(texture2D(uWorld, vUv).rgb, vec3(60.0)) * c.a + c.rgb, 1.0);
}`;

const DOWN = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform vec2 uPixel;
uniform float uFirst;
vec3 take(vec2 off) {
  vec3 c = min(texture2D(uFrom, vUv + off * uPixel).rgb, vec3(16.0));
  if (uFirst > 0.5) c *= smoothstep(0.95, 2.6, max(c.r, max(c.g, c.b)));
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
  gl_FragColor = vec4(c * 0.85, 1.0);
}`;

const LAST = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform sampler2D uGlow;
uniform float uFast;
uniform float uTime;
uniform float uRain;
uniform float uTilt;
uniform float uAspect;
uniform float uNight;
float noise(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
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
  float blur = uFast * smoothstep(0.28, 0.75, edge);
  if (blur > 0.01) {
    float start = noise(gl_FragCoord.xy);
    for (int i = 1; i < 7; i++) c += texture2D(uFrom, vUv - out_ * (float(i) - start) * 0.012 * blur).rgb;
    c /= 7.0;
  }
  c += texture2D(uGlow, vUv).rgb * 0.1;
  if (uRain > 0.01) {
    vec2 p = out_ * vec2(uAspect, 1.0);
    p = mat2(cos(uTilt), -sin(uTilt), sin(uTilt), cos(uTilt)) * p;
    float drops = 0.0;
    for (int i = 0; i < 3; i++) {
      float size = 60.0 + float(i) * 45.0;
      vec2 q = vec2(p.x * size + float(i) * 13.0, p.y * size * 0.055 + uTime * (3.4 + float(i)));
      float chance = noise(floor(q));
      drops += step(0.9, chance) * smoothstep(0.5, 0.35, abs(fract(q.x) - 0.5) * 3.2) * smoothstep(0.0, 0.5, fract(q.y)) * smoothstep(1.0, 0.6, fract(q.y));
    }
    c += c * drops * 0.35 * uRain;
  }
  c = film(c * (1.12 + 0.5 * uNight));
  float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
  c = mix(vec3(grey), c, 1.14);
  c *= 1.0 - 0.2 * smoothstep(0.45, 1.0, edge);
  c = mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
  c += (noise(gl_FragCoord.xy + fract(uTime) * 61.0) - 0.5) / 200.0;
  gl_FragColor = vec4(c, 1.0);
}`;
