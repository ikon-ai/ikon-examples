import * as THREE from 'three';

const SCREEN = /* glsl */ `varying vec2 vUv; void main() { vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }`;

/** Makes the finished picture: a glow, the shallow focus of a photograph of something very small, and soft film colours. */
export class Picture {
  private readonly scene = new THREE.Scene();
  private readonly eye = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  private readonly sheet = new THREE.Mesh(new THREE.PlaneGeometry(2, 2));
  private readonly full: THREE.WebGLRenderTarget;
  /** Half size twice for the focus, a quarter three times and an eighth twice for the glow. */
  private readonly half: THREE.WebGLRenderTarget[];
  private readonly small: THREE.WebGLRenderTarget[];
  private readonly wide: THREE.WebGLRenderTarget[];
  private readonly copy = pass(COPY, { uFrom: { value: null } });
  private readonly bright = pass(BRIGHT, { uFrom: { value: null } });
  private readonly blur = pass(BLUR, { uFrom: { value: null }, uStep: { value: new THREE.Vector2() } });
  private readonly last = pass(LAST, { uFrom: { value: null }, uSoft: { value: null }, uGlow: { value: null }, uWide: { value: null }, uFocus: { value: new THREE.Vector2(0.5, 0.2) }, uTime: { value: 0 }, uAspect: { value: 1 } });

  constructor(private readonly renderer: THREE.WebGLRenderer, samples: number) {
    const kind = { type: THREE.HalfFloatType, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter };
    const make = (count: number) => Array.from({ length: count }, () => new THREE.WebGLRenderTarget(4, 4, { ...kind, depthBuffer: false }));
    this.full = new THREE.WebGLRenderTarget(4, 4, { ...kind, samples });
    [this.half, this.small, this.wide] = [make(2), make(3), make(2)];
    this.sheet.frustumCulled = false;
    this.scene.add(this.sheet);
  }

  resize(width: number, height: number) {
    this.full.setSize(width, height);
    const fit = (all: THREE.WebGLRenderTarget[], by: number) => all.forEach((t) => t.setSize(Math.max(2, Math.round(width / by)), Math.max(2, Math.round(height / by))));
    fit(this.half, 2);
    fit(this.small, 4);
    fit(this.wide, 12);
  }

  /** focus: the height in the picture that is sharp, and how much around it, both 0 to 1. */
  draw(scene: THREE.Scene, camera: THREE.Camera, focus: number, sharp: number, time: number) {
    const { renderer, half, small, wide } = this;
    renderer.setRenderTarget(this.full);
    renderer.clear();
    renderer.render(scene, camera);
    this.from(this.copy, this.full, half[0]);
    this.soften(half[0], half[1], half[0], 1.5);
    this.soften(half[0], half[1], half[0], 2.4);
    this.from(this.bright, this.full, small[0]);
    this.soften(small[0], small[1], small[2], 1);
    this.soften(small[2], wide[0], wide[1], 1);
    const u = this.last.uniforms;
    u.uFrom.value = this.full.texture;
    u.uSoft.value = half[0].texture;
    u.uGlow.value = small[2].texture;
    u.uWide.value = wide[1].texture;
    (u.uFocus.value as THREE.Vector2).set(focus, sharp);
    u.uTime.value = time;
    u.uAspect.value = this.full.width / this.full.height;
    this.run(this.last, null);
  }

  close() {
    [this.full, ...this.half, ...this.small, ...this.wide].forEach((t) => t.dispose());
    [this.copy, this.bright, this.blur, this.last].forEach((m) => m.dispose());
    this.sheet.geometry.dispose();
  }

  private from(material: THREE.ShaderMaterial, from: THREE.WebGLRenderTarget, to: THREE.WebGLRenderTarget) {
    material.uniforms.uFrom.value = from.texture;
    this.run(material, to);
  }

  private soften(from: THREE.WebGLRenderTarget, between: THREE.WebGLRenderTarget, to: THREE.WebGLRenderTarget, wide: number) {
    this.blur.uniforms.uStep.value.set(wide / between.width, 0);
    this.from(this.blur, from, between);
    this.blur.uniforms.uStep.value.set(0, wide / to.height);
    this.from(this.blur, between, to);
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

const COPY = /* glsl */ `
varying vec2 vUv; uniform sampler2D uFrom;
void main() { gl_FragColor = vec4(min(texture2D(uFrom, vUv).rgb, vec3(12.0)), 1.0); }`;

const BRIGHT = /* glsl */ `
varying vec2 vUv; uniform sampler2D uFrom;
void main() {
  vec3 c = min(texture2D(uFrom, vUv).rgb, vec3(12.0));
  gl_FragColor = vec4(c * smoothstep(0.85, 1.7, max(c.r, max(c.g, c.b))), 1.0);
}`;

const BLUR = /* glsl */ `
varying vec2 vUv; uniform sampler2D uFrom; uniform vec2 uStep;
void main() {
  vec3 c = texture2D(uFrom, vUv).rgb * 0.227;
  c += (texture2D(uFrom, vUv + uStep * 1.385).rgb + texture2D(uFrom, vUv - uStep * 1.385).rgb) * 0.316;
  c += (texture2D(uFrom, vUv + uStep * 3.231).rgb + texture2D(uFrom, vUv - uStep * 3.231).rgb) * 0.0703;
  gl_FragColor = vec4(c, 1.0);
}`;

const LAST = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom; uniform sampler2D uSoft; uniform sampler2D uGlow; uniform sampler2D uWide;
uniform vec2 uFocus; uniform float uTime; uniform float uAspect;
void main() {
  vec3 sharp = texture2D(uFrom, vUv).rgb;
  float off = smoothstep(uFocus.y, uFocus.y + 0.34, abs(vUv.y - uFocus.x));
  vec3 c = mix(sharp, texture2D(uSoft, vUv).rgb, off * 0.92);
  c += texture2D(uGlow, vUv).rgb * 0.34 + texture2D(uWide, vUv).rgb * 0.26;
  // Bright parts bend over softly and keep their colour
  float top = max(c.r, max(c.g, c.b));
  float bent = top < 0.62 ? top : 0.62 + 0.38 * (1.0 - exp(-(top - 0.62) / 0.38 * 0.72));
  c *= bent / max(top, 0.0001);
  c = mix(c, vec3(bent), smoothstep(1.0, 4.0, top) * 0.7);
  float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
  c = mix(vec3(grey), c, 1.05);
  float edge = length((vUv - 0.5) * vec2(min(uAspect, 1.3), 1.0));
  c *= 1.0 - 0.16 * smoothstep(0.45, 0.95, edge);
  c = mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
  c += (fract(sin(dot(vUv + fract(uTime), vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 180.0;
  gl_FragColor = vec4(c, 1.0);
}`;
