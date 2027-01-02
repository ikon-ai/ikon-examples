import * as THREE from 'three';
import type { Track } from '../track';
import type { Light } from './light';

/** The sky. It is also what the cars and the wet road reflect. */
export class Sky {
  readonly dome: THREE.Mesh<THREE.SphereGeometry, THREE.ShaderMaterial>;
  private readonly own = {
    uTop: { value: new THREE.Color() },
    uHorizon: { value: new THREE.Color() },
    uSun: { value: new THREE.Color() },
    uShade: { value: new THREE.Color() },
    uLight: { value: 1 },
    uClouds: { value: 0 },
    uStars: { value: 0 },
    /** The disc of the sun would make sparkles in a blurred reflection. */
    uDisc: { value: 1 },
  };
  private readonly maker: THREE.PMREMGenerator;
  private reflected: THREE.WebGLRenderTarget | null = null;

  constructor(light: Light, renderer: THREE.WebGLRenderer) {
    this.dome = new THREE.Mesh(
      new THREE.SphereGeometry(4000, 40, 24),
      new THREE.ShaderMaterial({ side: THREE.BackSide, depthWrite: false, depthTest: false, uniforms: { ...light.uniforms, ...this.own }, vertexShader: VERTEX, fragmentShader: FRAGMENT }),
    );
    this.dome.renderOrder = -10;
    this.dome.frustumCulled = false;
    this.maker = new THREE.PMREMGenerator(renderer);
  }

  /** Returns the light that comes from the whole sky. */
  build({ sky, ground }: Track): THREE.Texture {
    const u = this.own;
    u.uTop.value.set(sky.top);
    u.uHorizon.value.set(sky.horizon);
    u.uSun.value.set(sky.sun);
    u.uShade.value.set(sky.shade);
    u.uLight.value = sky.light;
    u.uClouds.value = sky.clouds;
    u.uStars.value = sky.stars;

    const around = new THREE.Scene();
    const floor = new THREE.Mesh(new THREE.CircleGeometry(900, 24).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: new THREE.Color(ground.color).multiplyScalar(0.25 + 0.3 * sky.light) }));
    floor.position.y = -40;
    const dome = new THREE.Mesh(this.dome.geometry, this.dome.material);
    u.uDisc.value = 0;
    around.add(dome, floor);
    this.reflected?.dispose();
    this.reflected = this.maker.fromScene(around, 0.02, 1, 5000);
    u.uDisc.value = 1;
    floor.geometry.dispose();
    floor.material.dispose();
    return this.reflected.texture;
  }

  close() {
    this.dome.geometry.dispose();
    this.dome.material.dispose();
    this.reflected?.dispose();
    this.maker.dispose();
  }
}

const VERTEX = /* glsl */ `
varying vec3 vDir;
void main() { vDir = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`;

const FRAGMENT = /* glsl */ `
varying vec3 vDir;
uniform float uTime;
uniform sampler2D uNoise;
uniform vec3 uSunDir;
uniform vec3 uTop;
uniform vec3 uHorizon;
uniform vec3 uSun;
uniform vec3 uShade;
uniform float uLight;
uniform float uClouds;
uniform float uStars;
uniform float uDisc;
float hash(vec3 p) { p = fract(p * vec3(443.897, 441.423, 437.195)); p += dot(p, p.yzx + 19.19); return fract((p.x + p.y) * p.z); }
float cloud(vec2 at) {
  float broad = texture2D(uNoise, at * 0.055 + uTime * 0.0004).r;
  float fine = texture2D(uNoise, at * 0.21 - uTime * 0.0007).r;
  return broad * 0.72 + fine * 0.28;
}
void main() {
  vec3 dir = normalize(vDir);
  float up = max(dir.y, 0.0);
  float toSun = max(dot(dir, uSunDir), 0.0);
  vec3 color = mix(uHorizon, uTop, pow(smoothstep(0.0, 0.7, dir.y), 0.55));
  color += uSun * (pow(toSun, 5.0) * 0.16 + pow(toSun, 48.0) * 0.4) * uLight * (1.0 - up * 0.5);

  if (uStars > 0.01 && dir.y > 0.02) {
    vec3 cell = dir * 170.0;
    float h = hash(floor(cell));
    color += vec3(0.85, 0.9, 1.0) * smoothstep(0.985, 1.0, h) * smoothstep(0.45, 0.0, length(fract(cell) - 0.5)) * uStars * 3.0 * smoothstep(0.02, 0.3, dir.y);
  }

  if (uClouds > 0.01 && dir.y > 0.012) {
    vec2 at = dir.xz / (dir.y + 0.13);
    float n = cloud(at);
    float toward = cloud(at + uSunDir.xz * 0.45);
    float thick = smoothstep(0.66 - uClouds * 0.26, 0.74, n);
    // Bright where the cloud gets thinner towards the sun, and with a lit rim beside it
    float lit = clamp(0.5 + (n - toward) * 5.0, 0.0, 1.0);
    vec3 shade = mix(uShade, uHorizon, 0.45) * (0.35 + 0.55 * uLight);
    vec3 bright = mix(uSun, vec3(1.0), 0.45) * (0.4 + 0.85 * uLight);
    vec3 puff = mix(shade, bright, lit) + uSun * pow(toSun, 9.0) * 0.8 * uLight * (1.0 - thick * 0.6);
    color = mix(color, puff, thick * smoothstep(0.012, 0.16, dir.y) * min(1.0, 0.45 + uClouds));
  }

  color += uDisc * uSun * uLight * (smoothstep(0.9993, 0.9997, dot(dir, uSunDir)) * 20.0 + pow(toSun, 900.0) * 2.0);
  gl_FragColor = vec4(color, 1.0);
}`;
