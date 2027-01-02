import * as THREE from 'three';

const SCREEN = 'varying vec2 vUv; void main() { vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }';

/** Finishes the picture: lamps glow, the night turns blue, and the edges go dark, more so while somebody is being questioned. */
export class Picture {
  private readonly scene = new THREE.Scene();
  private readonly eye = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  private readonly sheet = new THREE.Mesh(new THREE.PlaneGeometry(2, 2));
  private readonly full: THREE.WebGLRenderTarget;
  private readonly small: THREE.WebGLRenderTarget[];
  private readonly bright = pass(BRIGHT, { uFrom: { value: null } });
  private readonly blur = pass(BLUR, { uFrom: { value: null }, uStep: { value: new THREE.Vector2() } });
  private readonly last = pass(LAST, { uFrom: { value: null }, uGlow: { value: null }, uWide: { value: null }, uHush: { value: 0 }, uMiddle: { value: new THREE.Vector2(0.5, 0.5) }, uTime: { value: 0 }, uAspect: { value: 1 }, uDark: { value: 0 } });

  constructor(private readonly renderer: THREE.WebGLRenderer, samples: number) {
    const half = { type: THREE.HalfFloatType, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter } as const;
    this.full = new THREE.WebGLRenderTarget(4, 4, { ...half, samples });
    this.small = Array.from({ length: 5 }, () => new THREE.WebGLRenderTarget(4, 4, { ...half, depthBuffer: false }));
    this.sheet.frustumCulled = false;
    this.scene.add(this.sheet);
  }

  resize(width: number, height: number) {
    this.full.setSize(width, height);
    this.small.forEach((t, i) => t.setSize(Math.max(2, width >> (i < 3 ? 2 : 4)), Math.max(2, height >> (i < 3 ? 2 : 4))));
  }

  /** hush: 0 to 1, how much of the world steps back for a talk. dark: 0 to 1, the curtain. */
  draw(scene: THREE.Scene, camera: THREE.Camera, hush: number, middle: THREE.Vector2, dark: number, time: number) {
    const { renderer, small } = this;
    renderer.setRenderTarget(this.full);
    renderer.clear();
    renderer.render(scene, camera);
    this.bright.uniforms.uFrom.value = this.full.texture;
    this.run(this.bright, small[0]);
    this.soften(small[0], small[1], small[2]);
    this.soften(small[2], small[3], small[4]);
    const u = this.last.uniforms;
    u.uFrom.value = this.full.texture;
    u.uGlow.value = small[2].texture;
    u.uWide.value = small[4].texture;
    u.uHush.value = hush;
    u.uMiddle.value.copy(middle);
    u.uTime.value = time % 100;
    u.uAspect.value = this.full.width / this.full.height;
    u.uDark.value = dark;
    this.run(this.last, null);
  }

  close() {
    [this.full, ...this.small].forEach((t) => t.dispose());
    [this.bright, this.blur, this.last].forEach((m) => m.dispose());
    this.sheet.geometry.dispose();
  }

  private soften(from: THREE.WebGLRenderTarget, between: THREE.WebGLRenderTarget, to: THREE.WebGLRenderTarget) {
    this.blur.uniforms.uFrom.value = from.texture;
    this.blur.uniforms.uStep.value.set(1 / between.width, 0);
    this.run(this.blur, between);
    this.blur.uniforms.uFrom.value = between.texture;
    this.blur.uniforms.uStep.value.set(0, 1 / to.height);
    this.run(this.blur, to);
  }

  private run(material: THREE.ShaderMaterial, to: THREE.WebGLRenderTarget | null) {
    this.sheet.material = material;
    this.renderer.setRenderTarget(to);
    this.renderer.render(this.scene, this.eye);
  }
}

function pass(fragmentShader: string, uniforms: Record<string, THREE.IUniform>) {
  return new THREE.ShaderMaterial({ uniforms, vertexShader: SCREEN, fragmentShader, depthTest: false, depthWrite: false });
}

const BRIGHT = `
varying vec2 vUv;
uniform sampler2D uFrom;
void main() {
  vec3 c = min(texture2D(uFrom, vUv).rgb, vec3(12.0));
  float l = max(c.r, max(c.g, c.b));
  gl_FragColor = vec4(c * smoothstep(0.75, 1.7, l), 1.0);
}`;

const BLUR = `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform vec2 uStep;
void main() {
  vec3 c = texture2D(uFrom, vUv).rgb * 0.227;
  c += (texture2D(uFrom, vUv + uStep * 1.385).rgb + texture2D(uFrom, vUv - uStep * 1.385).rgb) * 0.316;
  c += (texture2D(uFrom, vUv + uStep * 3.231).rgb + texture2D(uFrom, vUv - uStep * 3.231).rgb) * 0.0703;
  gl_FragColor = vec4(c, 1.0);
}`;

const LAST = `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform sampler2D uGlow;
uniform sampler2D uWide;
uniform float uHush;
uniform vec2 uMiddle;
uniform float uTime;
uniform float uAspect;
uniform float uDark;
vec3 film(vec3 x) {
  // Narkowicz's fit of the ACES curve
  return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
}
void main() {
  vec3 c = texture2D(uFrom, vUv).rgb;
  c += texture2D(uGlow, vUv).rgb * 0.34 + texture2D(uWide, vUv).rgb * 0.42;
  c = film(c * 1.02);
  float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
  // Shadows lean to blue and lights to apricot
  c = mix(c * vec3(0.97, 0.96, 1.1), c * vec3(1.06, 1.0, 0.93), smoothstep(0.02, 0.4, grey));
  c = mix(vec3(grey), c, 1.04);
  float edge = length((vUv - 0.5) * vec2(min(uAspect, 1.3), 1.0));
  c *= 1.0 - 0.42 * smoothstep(0.42, 0.95, edge);
  float away = length((vUv - uMiddle) * vec2(uAspect, 1.0));
  c = mix(c, mix(vec3(dot(c, vec3(0.333))) * vec3(0.5, 0.58, 0.85), c, 0.35) * 0.4, uHush * smoothstep(0.2, 0.5, away));
  c *= 1.0 - uDark;
  c = mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
  c += (fract(sin(dot(vUv + fract(uTime), vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 150.0;
  gl_FragColor = vec4(c, 1.0);
}`;
