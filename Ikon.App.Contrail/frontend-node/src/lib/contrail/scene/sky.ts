import * as THREE from 'three';
import { AIR, type Light } from './light';

/** The sky behind everything: the sun, thin high clouds, and stars by night. */
export class Sky {
  readonly dome: THREE.Mesh<THREE.SphereGeometry, THREE.ShaderMaterial>;

  constructor(light: Light) {
    const material = new THREE.ShaderMaterial({
      uniforms: light.uniforms,
      vertexShader: /* glsl */ `varying vec3 vWay; void main() { vWay = position; vec4 p = projectionMatrix * mat4(mat3(viewMatrix)) * vec4(position, 1.0); gl_Position = p.xyww; }`,
      fragmentShader: SKY,
      side: THREE.BackSide,
      depthWrite: false,
    });
    this.dome = new THREE.Mesh(new THREE.SphereGeometry(10, 32, 24), material);
    this.dome.frustumCulled = false;
    this.dome.renderOrder = 10;
  }

  close() {
    this.dome.geometry.dispose();
    this.dome.material.dispose();
  }
}

const SKY = /* glsl */ `
${AIR}
varying vec3 vWay;
void main() {
  vec3 d = normalize(vWay);
  vec3 c = skyAt(d, 1.0);
  float s = max(dot(d, uSun), 0.0);

  if (d.y > 0.0) {
    // Ice clouds, far above where anybody flies
    vec2 p = d.xz / (d.y + 0.12) * 0.5 + uDrift / 90000.0;
    float streak = texture2D(uNoise, vec2(p.x * 0.35 + p.y * 0.2, p.y * 1.5 - p.x * 0.3)).r;
    float veil = smoothstep(0.5, 0.85, streak * 0.8 + texture2D(uNoise, p * 0.21).a * 0.45) * smoothstep(0.02, 0.2, d.y);
    c = mix(c, uShade * 0.75 + uSunLight * (0.13 + 0.3 * pow(s, 6.0)), veil * 0.42);
  }
  // The sun by day, the moon by night
  float disc = smoothstep(0.99986, 0.99993, s);
  c += uSunLight * disc * mix(26.0, 4.0, uNight);

  if (uNight > 0.0 && d.y > 0.0) {
    vec3 q = d * 210.0;
    vec3 cell = floor(q);
    float chance = fract(sin(dot(cell, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
    float star = step(0.988, chance) * smoothstep(0.42, 0.05, length(fract(q) - 0.5));
    c += vec3(0.85, 0.92, 1.0) * star * uNight * smoothstep(0.02, 0.25, d.y) * (0.6 + 0.4 * sin(uTime * 2.0 + chance * 900.0));
  }
  gl_FragColor = vec4(c, 1.0);
}`;
