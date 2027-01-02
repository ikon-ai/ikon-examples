import * as THREE from 'three';
import { AIR, CLOUDS, type Light } from './light';

const SCREEN = /* glsl */ `out vec2 vUv; void main() { vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }`;

/** Clouds with a body, that one can fly through. They are drawn small, after the world, and laid over it. */
export class Clouds {
  /** Their light and how much of the world they let through, and in the second picture how far away they are. */
  readonly target: THREE.WebGLRenderTarget;
  private readonly material: THREE.ShaderMaterial;
  private readonly scene = new THREE.Scene();
  private readonly flat = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);

  constructor(light: Light, private readonly part: number, steps: number) {
    this.target = new THREE.WebGLRenderTarget(4, 4, { count: 2, type: THREE.HalfFloatType, depthBuffer: false });
    this.material = new THREE.ShaderMaterial({
      glslVersion: THREE.GLSL3,
      defines: { STEPS: steps },
      uniforms: { ...light.uniforms, uDepth: { value: null }, uBack: { value: new THREE.Matrix4() }, uEye: { value: new THREE.Vector3() }, uReach: { value: new THREE.Vector2() } },
      vertexShader: SCREEN,
      // three.js declares cameraPosition for the flat camera, so the real eye has its own name
      fragmentShader: CLOUD.replace('__AIR__', AIR.replaceAll('cameraPosition', 'uEye')),
      depthTest: false,
      depthWrite: false,
    });
    const sheet = new THREE.Mesh(new THREE.PlaneGeometry(2, 2), this.material);
    sheet.frustumCulled = false;
    this.scene.add(sheet);
  }

  resize(width: number, height: number) {
    this.target.setSize(Math.max(2, Math.round(width * this.part)), Math.max(2, Math.round(height * this.part)));
  }

  draw(renderer: THREE.WebGLRenderer, camera: THREE.PerspectiveCamera, depth: THREE.Texture) {
    const u = this.material.uniforms;
    u.uDepth.value = depth;
    u.uBack.value.copy(camera.matrixWorld).multiply(camera.projectionMatrixInverse);
    u.uEye.value.copy(camera.position);
    u.uReach.value.set(camera.near, camera.far);
    renderer.setRenderTarget(this.target);
    renderer.render(this.scene, this.flat);
  }

  close() {
    this.target.dispose();
    this.material.dispose();
  }
}

const CLOUD = /* glsl */ `
precision highp sampler3D;
layout(location = 0) out vec4 oLight;
layout(location = 1) out vec4 oFar;
in vec2 vUv;
uniform vec3 uEye;
__AIR__
uniform sampler2D uDepth;
uniform sampler3D uBillows;
uniform mat4 uBack;
uniform vec2 uReach;
const float LOW = ${CLOUDS.low.toFixed(1)};
const float HIGH = ${CLOUDS.high.toFixed(1)};

float thickAt(vec3 p, float detail) {
  float h = (p.y - LOW) / (HIGH - LOW);
  if (h < 0.0 || h > 1.0) return 0.0;
  float cover = coverAt(p.xz);
  if (cover < 0.01) return 0.0;
  vec3 q = vec3(p.x + uDrift.x, p.y * 1.25, p.z + uDrift.y);
  // Flat below, and higher where the cloud is thicker
  float body = cover * smoothstep(0.0, 0.1, h) - h * 0.72;
  float lumps = textureLod(uBillows, q / 1250.0, 0.0).r;
  body += (lumps - 0.52) * 0.95;
  if (body < 0.0) return 0.0;
  if (detail > 0.0) body -= (1.0 - textureLod(uBillows, q / 330.0, 0.0).g) * 0.34 * detail;
  return clamp(body * 2.6, 0.0, 1.0);
}

void main() {
  vec4 world = uBack * vec4(vUv * 2.0 - 1.0, 1.0, 1.0);
  vec3 way = world.xyz / world.w - uEye;
  vec3 d = normalize(way);
  // The world ends the ray
  float z = texture(uDepth, vUv).r;
  float ahead = uReach.x * uReach.y / (uReach.y - z * (uReach.y - uReach.x));
  vec3 middle = normalize((uBack * vec4(0.0, 0.0, 1.0, 1.0)).xyz / (uBack * vec4(0.0, 0.0, 1.0, 1.0)).w - uEye);
  float stop = z >= 1.0 ? 26000.0 : ahead / max(dot(d, middle), 0.01);

  float up = abs(d.y) < 0.0001 ? 0.0001 : d.y;
  float t0 = (LOW - uEye.y) / up;
  float t1 = (HIGH - uEye.y) / up;
  float from = max(min(t0, t1), 0.0);
  float to = min(max(t0, t1), min(stop, 26000.0));

  vec3 light = vec3(0.0);
  float left = 1.0;
  float sum = 0.0;
  float weight = 0.0;
  if (to > from) {
    float start = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    float toSun = dot(d, uSun);
    float forward = 0.24 + 0.7 * pow(max(toSun, 0.0), 6.0) + 0.9 * pow(max(toSun, 0.0), 40.0);
    float t = from;
    float stride = 22.0 + t * 0.03;
    t += stride * start;
    for (int i = 0; i < STEPS; i++) {
      if (t > to || left < 0.02) break;
      vec3 p = uEye + d * t;
      stride = 22.0 + t * 0.03;
      float thick = thickAt(p, 1.0 - smoothstep(3500.0, 9000.0, t));
      if (thick > 0.0) {
        float through = thickAt(p + uSun * 55.0, 0.5) * 55.0 + thickAt(p + uSun * 160.0, 0.0) * 130.0;
        float h = (p.y - LOW) / (HIGH - LOW);
        float dark = 1.0 - 0.5 * rainAt(p.xz);
        float sun = exp(-through * 0.013) * 0.82 + exp(-through * 0.003) * 0.18;
        vec3 c = uSunLight * sun * (forward + 0.36) * (1.0 - 0.45 * exp(-thick * 6.0)) + (uShade * (0.5 + 0.62 * h) + uHorizon * 0.12) * dark;
        float take = exp(-thick * stride * 0.021);
        c = throughAir(c, p);
        light += c * (1.0 - take) * left;
        sum += t * (1.0 - take) * left;
        weight += (1.0 - take) * left;
        left *= take;
      } else stride *= 1.1;
      t += stride;
    }
    // Far clouds sink into the air before the ray ends
    float fade = smoothstep(26000.0, 15000.0, weight > 0.0 ? sum / weight : 0.0);
    light *= fade;
    left = mix(1.0, left, fade);
  }
  oLight = vec4(light, left);
  oFar = vec4(weight > 0.001 ? sum / weight : 60000.0, 0.0, 0.0, 1.0);
}`;
