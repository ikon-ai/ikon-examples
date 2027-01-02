import * as THREE from 'three';
import { AIR, type Light } from './light';

/** The sea, from the beaches to the horizon. */
export class Sea {
  readonly mesh: THREE.Mesh<THREE.PlaneGeometry, THREE.ShaderMaterial>;

  constructor(light: Light, map: THREE.Texture) {
    const material = new THREE.ShaderMaterial({
      uniforms: { ...light.uniforms, uMap: { value: map } },
      vertexShader: /* glsl */ `varying vec3 vPlace; void main() { vec4 w = modelMatrix * vec4(position, 1.0); vPlace = w.xyz; gl_Position = projectionMatrix * viewMatrix * w; }`,
      fragmentShader: SEA,
    });
    this.mesh = new THREE.Mesh(new THREE.PlaneGeometry(90000, 90000, 8, 8).rotateX(-Math.PI / 2), material);
    this.mesh.frustumCulled = false;
  }

  see(eye: THREE.Vector3) {
    this.mesh.position.set(eye.x, 0, eye.z);
  }

  close() {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}

const SEA = /* glsl */ `
${AIR}
uniform sampler2D uMap;
uniform sampler2D uWaves;
varying vec3 vPlace;
vec2 wave(vec2 p, float size, vec2 way) { return texture2D(uWaves, (p + way * uTime) / size).rg * 2.0 - 1.0; }
void main() {
  vec2 p = vPlace.xz;
  vec3 v = cameraPosition - vPlace;
  float far = length(v);
  vec3 eye = v / far;
  vec2 at = (p / 16.0 + 512.5) / 1025.0;
  bool isMap = all(greaterThan(at, vec2(0.0))) && all(lessThan(at, vec2(1.0)));
  float bed = isMap ? texture2D(uMap, at).b * 34.0 - 30.0 : -30.0;
  float depth = max(0.0, -bed);

  // Large waves are seen from afar, small ones only from close by
  float small = 1.0 - smoothstep(60.0, 700.0, far);
  float middle = 1.0 - smoothstep(600.0, 5200.0, far);
  // Turned and bent against each other, so that no pattern comes back
  vec2 bent = p + (texture2D(uNoise, p / 2900.0).ra - 0.5) * 420.0;
  vec2 turned = mat2(0.79, -0.61, 0.61, 0.79) * bent;
  vec2 across = mat2(0.34, 0.94, -0.94, 0.34) * p;
  vec2 s = wave(p, 43.0, vec2(3.1, 1.2)) * 0.1 * small + wave(across, 117.0, vec2(-3.4, 5.2)) * 0.085 * middle + wave(turned, 389.0, vec2(6.0, -3.0)) * 0.06 * (1.0 - smoothstep(3000.0, 9000.0, far)) + wave(bent, 1570.0, vec2(9.0, 4.0)) * 0.035;
  float calm = texture2D(uNoise, (p + uTime * vec2(2.0, 1.0)) / 4200.0).r;
  s *= 0.55 + calm * 0.9;
  vec3 n = normalize(vec3(-s.x, 1.0, -s.y));

  float open = openAt(vec3(p.x, 1.0, p.y));
  float face = max(dot(n, eye), 0.0);
  // Seen flat, the waves hide each other and the sea never becomes a mirror
  float shine = 0.02 + 0.68 * pow(1.0 - face, 4.2);
  vec3 r = reflect(-eye, n);
  r.y = abs(r.y) + 0.04;
  vec3 sky = skyAt(normalize(r), 0.0);

  vec3 day = uSunLight * (0.1 + 0.5 * max(uSun.y, 0.0)) * open + uShade * 0.55;
  vec3 deep = vec3(0.006, 0.05, 0.095);
  vec3 shallow = vec3(0.07, 0.36, 0.36);
  vec3 floor_ = vec3(0.42, 0.42, 0.28);
  float down = exp(-depth * 0.16);
  vec3 body = mix(deep, mix(shallow, floor_, exp(-depth * 0.75)), down) * day * 1.5;
  vec3 c = mix(body, sky, shine);

  // The path of light towards the sun: broken into sparks nearby, and one band far away
  vec3 hh = normalize(uSun + eye);
  float tight = mix(420.0, 95.0, smoothstep(100.0, 5000.0, far));
  float path = pow(max(dot(n, hh), 0.0), tight);
  float spark = mix(1.0, smoothstep(0.52, 0.86, texture2D(uNoise, p / 34.0 + s * 3.0 + uTime * 0.02).g) * 4.0, middle * 0.75);
  c += uSunLight * path * spark * open * 1.35;

  // Foam along the beaches comes and goes
  float line = depth + (texture2D(uNoise, p / 60.0).g - 0.5) * 2.4;
  float surf = smoothstep(0.55, 0.95, sin(line * 2.3 + uTime * 0.8) * 0.5 + 0.5) * (1.0 - smoothstep(1.2, 4.2, line)) * (isMap ? 1.0 : 0.0);
  float edge = 1.0 - smoothstep(0.1, 0.9, line);
  float foam = clamp(surf * 0.6 + edge * 0.7, 0.0, 1.0) * (0.45 + 0.75 * texture2D(uNoise, p / 13.0 + uTime * 0.01).g);
  // White horses out at sea
  foam += smoothstep(0.83, 0.93, texture2D(uNoise, (p + vec2(uTime * 2.2, uTime)) / 95.0).g * 0.62 + calm * 0.4) * 0.5 * middle * step(3.0, depth);
  c = mix(c, vec3(0.88, 0.92, 0.95) * (uSunLight * max(uSun.y, 0.08) * open + uShade), clamp(foam, 0.0, 1.0));
  gl_FragColor = vec4(throughAir(c, vPlace), 1.0);
}`;
