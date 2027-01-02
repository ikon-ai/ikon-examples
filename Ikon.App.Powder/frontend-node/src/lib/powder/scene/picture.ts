import * as THREE from 'three';

const SCREEN = /* glsl */ `varying vec2 vUv; void main() { vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }`;

/** Makes the finished picture: rays of the sun between the trees, a soft glow and the colours of film. */
export class Picture {
  private readonly scene = new THREE.Scene();
  private readonly eye = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  private readonly sheet = new THREE.Mesh(new THREE.PlaneGeometry(2, 2));
  private readonly full: THREE.WebGLRenderTarget;
  private readonly small: THREE.WebGLRenderTarget[];
  private readonly bright = pass(BRIGHT, { uFrom: { value: null } });
  private readonly blur = pass(BLUR, { uFrom: { value: null }, uStep: { value: new THREE.Vector2() } });
  private readonly rays = pass(RAYS, { uFrom: { value: null }, uSun: { value: new THREE.Vector2() }, uPower: { value: 0 } });
  private readonly last = pass(LAST, { uFrom: { value: null }, uGlow: { value: null }, uWide: { value: null }, uRays: { value: null }, uFast: { value: 0 }, uTime: { value: 0 }, uAspect: { value: 1 } });

  constructor(private readonly renderer: THREE.WebGLRenderer, samples: number) {
    const half = { type: THREE.HalfFloatType, minFilter: THREE.LinearFilter, magFilter: THREE.LinearFilter };
    this.full = new THREE.WebGLRenderTarget(4, 4, { ...half, samples });
    // Bright parts, glow twice, wide glow twice, rays twice
    this.small = Array.from({ length: 7 }, () => new THREE.WebGLRenderTarget(4, 4, { ...half, depthBuffer: false }));
    this.sheet.frustumCulled = false;
    this.scene.add(this.sheet);
  }

  resize(width: number, height: number) {
    this.full.setSize(width, height);
    const w = Math.max(2, width >> 2);
    const h = Math.max(2, height >> 2);
    this.small.forEach((t, i) => (i === 3 || i === 4 ? t.setSize(Math.max(2, w >> 2), Math.max(2, h >> 2)) : t.setSize(w, h)));
  }

  /** fast: 0 to 1, how much the edges of the picture blur away. to: null for the screen. */
  draw(scene: THREE.Scene, camera: THREE.PerspectiveCamera, sunDir: THREE.Vector3, fast: number, time: number, to: THREE.WebGLRenderTarget | null) {
    const { renderer, small } = this;
    renderer.setRenderTarget(this.full);
    renderer.clear();
    renderer.render(scene, camera);

    this.bright.uniforms.uFrom.value = this.full.texture;
    this.run(this.bright, small[0]);
    this.soften(small[0], small[1], small[2], 1);
    this.soften(small[2], small[3], small[4], 1);

    const sun = camera.position.clone().addScaledVector(sunDir, 1000).project(camera);
    const looksAt = camera.getWorldDirection(new THREE.Vector3()).dot(sunDir);
    this.rays.uniforms.uSun.value.set(sun.x * 0.5 + 0.5, sun.y * 0.5 + 0.5);
    this.rays.uniforms.uPower.value = THREE.MathUtils.smoothstep(looksAt, 0.25, 0.75);
    this.rays.uniforms.uFrom.value = small[0].texture;
    this.run(this.rays, small[5]);
    this.rays.uniforms.uFrom.value = small[5].texture;
    this.run(this.rays, small[6]);

    const u = this.last.uniforms;
    u.uFrom.value = this.full.texture;
    u.uGlow.value = small[2].texture;
    u.uWide.value = small[4].texture;
    u.uRays.value = small[6].texture;
    u.uFast.value = fast;
    u.uTime.value = time;
    u.uAspect.value = this.full.width / this.full.height;
    this.run(this.last, to);
  }

  close() {
    [this.full, ...this.small].forEach((t) => t.dispose());
    [this.bright, this.blur, this.rays, this.last].forEach((m) => m.dispose());
    this.sheet.geometry.dispose();
  }

  private soften(from: THREE.WebGLRenderTarget, between: THREE.WebGLRenderTarget, to: THREE.WebGLRenderTarget, wide: number) {
    this.blur.uniforms.uFrom.value = from.texture;
    this.blur.uniforms.uStep.value.set(wide / between.width, 0);
    this.run(this.blur, between);
    this.blur.uniforms.uFrom.value = between.texture;
    this.blur.uniforms.uStep.value.set(0, wide / to.height);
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

const BRIGHT = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
void main() {
  vec3 c = min(texture2D(uFrom, vUv).rgb, vec3(24.0));
  float l = max(c.r, max(c.g, c.b));
  gl_FragColor = vec4(c * smoothstep(0.95, 1.9, l), 1.0);
}`;

const BLUR = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform vec2 uStep;
void main() {
  vec3 c = texture2D(uFrom, vUv).rgb * 0.227;
  c += (texture2D(uFrom, vUv + uStep * 1.385).rgb + texture2D(uFrom, vUv - uStep * 1.385).rgb) * 0.316;
  c += (texture2D(uFrom, vUv + uStep * 3.231).rgb + texture2D(uFrom, vUv - uStep * 3.231).rgb) * 0.0703;
  gl_FragColor = vec4(c, 1.0);
}`;

const RAYS = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform vec2 uSun;
uniform float uPower;
void main() {
  vec3 c = vec3(0.0);
  if (uPower > 0.001) {
    vec2 way = (uSun - vUv) * 0.055;
    vec2 at = vUv;
    float loud = 1.0;
    for (int i = 0; i < 14; i++) {
      c += texture2D(uFrom, at).rgb * loud;
      at += way;
      loud *= 0.93;
    }
    c *= uPower / 9.5;
  }
  gl_FragColor = vec4(min(c, vec3(8.0)), 1.0);
}`;

const LAST = /* glsl */ `
varying vec2 vUv;
uniform sampler2D uFrom;
uniform sampler2D uGlow;
uniform sampler2D uWide;
uniform sampler2D uRays;
uniform float uFast;
uniform float uTime;
uniform float uAspect;
vec3 film(vec3 x) {
  // Narkowicz's fit of the ACES curve
  return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
}
void main() {
  vec2 out2 = vUv - 0.5;
  float edge = length(out2 * vec2(min(uAspect, 1.4), 1.0));
  vec3 c = texture2D(uFrom, vUv).rgb;
  float blur = uFast * smoothstep(0.32, 0.85, edge);
  if (blur > 0.01) {
    for (int i = 1; i < 6; i++) c += texture2D(uFrom, vUv - out2 * float(i) * 0.016 * blur).rgb;
    c /= 6.0;
  }
  c += texture2D(uGlow, vUv).rgb * 0.2 + texture2D(uWide, vUv).rgb * 0.24 + texture2D(uRays, vUv).rgb * 0.34;
  c = film(c * 0.83);
  float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
  c = mix(vec3(grey), c, 1.14);
  c *= 1.0 - 0.3 * smoothstep(0.45, 1.05, edge);
  c = mix(c * 12.92, 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
  c += (fract(sin(dot(vUv + fract(uTime), vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 160.0;
  gl_FragColor = vec4(c, 1.0);
}`;
