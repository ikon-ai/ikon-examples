import * as THREE from 'three';
import { type Glow } from './light';
import { EXIT, SIGHT, TORCH } from './look';

/** Dust that shows only where there is light, fireflies in the garden, sparks for a cheer, and rings of sound. */
export class Air {
  readonly group = new THREE.Group();
  private readonly dust: THREE.Points<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly flies: THREE.Points<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly sparks: THREE.Points<THREE.BufferGeometry, THREE.PointsMaterial>;
  private readonly speeds: THREE.Vector3[] = [];
  private sparkle = 0;
  private readonly rings: { mesh: THREE.Mesh<THREE.BufferGeometry, THREE.MeshBasicMaterial>; age: number; to: number; long: number }[] = [];

  constructor(width: number, depth: number, glow: Glow) {
    const at = new Float32Array(700 * 3);
    for (let i = 0; i < 700; i++) at.set([Math.random() * width, 0.2 + Math.random() * 1.9, Math.random() * depth], i * 3);
    this.dust = points(at, { uField: glow.uField, uSize: glow.uSize, uFloor: glow.uFloor, uTime: glow.uTime }, `
      uniform sampler2D uField; uniform vec2 uSize; uniform float uFloor; uniform float uTime; varying float vOn; varying vec3 vPaint;
      void main() {
        vec3 p = position + vec3(sin(uTime * 0.3 + position.z * 3.0), sin(uTime * 0.23 + position.x * 5.0) * 0.5, cos(uTime * 0.27 + position.x * 2.0)) * 0.35;
        vPaint = texture2D(uField, p.xz / uSize).rgb;
        vOn = smoothstep(0.12, 0.9, dot(vPaint, vec3(0.333)));
        p.y += uFloor;
        vec4 seen = modelViewMatrix * vec4(p, 1.0);
        gl_Position = projectionMatrix * seen;
        gl_PointSize = 34.0 / -seen.z;
      }`, 'gl_FragColor = vec4(vPaint * 1.2, vOn * soft * 0.55);', 'varying vec3 vPaint;');
    const some = new Float32Array(46 * 3);
    for (let i = 0; i < 46; i++) {
      const isAlong = Math.random() < 0.5;
      const edge = Math.random() < 0.5 ? Math.random() * 4.5 : 1;
      some.set([isAlong ? Math.random() * width : edge === 1 ? width - Math.random() * 4.5 : edge, 0.3 + Math.random() * 1.3, isAlong ? depth - Math.random() * 4.5 : Math.random() * depth], i * 3);
    }
    this.flies = points(some, { uTime: glow.uTime }, `
      uniform float uTime; varying float vOn;
      void main() {
        vec3 p = position + vec3(sin(uTime * 0.7 + position.z * 9.0), sin(uTime * 1.1 + position.x * 7.0) * 0.5, cos(uTime * 0.6 + position.x * 4.0)) * 0.6;
        vOn = smoothstep(0.2, 1.0, sin(uTime * 1.3 + position.x * 31.0));
        vec4 seen = modelViewMatrix * vec4(p, 1.0);
        gl_Position = projectionMatrix * seen;
        gl_PointSize = 95.0 / -seen.z;
      }`, 'gl_FragColor = vec4(vec3(1.6, 2.1, 0.7), vOn * soft);');
    const sparkAt = new Float32Array(90 * 3);
    const paint = new Float32Array(90 * 3);
    for (let i = 0; i < 90; i++) {
      new THREE.Color([EXIT, '#ffd27a', '#fff1de', '#ff9a7a'][i % 4]).multiplyScalar(1.6).toArray(paint, i * 3);
      this.speeds.push(new THREE.Vector3());
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(sparkAt, 3));
    g.setAttribute('color', new THREE.BufferAttribute(paint, 3));
    this.sparks = new THREE.Points(g, new THREE.PointsMaterial({ size: 0.1, vertexColors: true, transparent: true, depthWrite: false }));
    this.sparks.frustumCulled = false;
    this.sparks.visible = false;
    this.group.add(this.dust, this.flies, this.sparks);
    for (let i = 0; i < 8; i++) {
      const mesh = new THREE.Mesh(new THREE.RingGeometry(0.9, 1, 56).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
      mesh.visible = false;
      this.group.add(mesh);
      this.rings.push({ mesh, age: 9, to: 1, long: 1 });
    }
  }

  ring(x: number, y: number, z: number, to: number, color: string, long = 0.8) {
    const ring = this.rings.reduce((a, b) => (b.age / b.long > a.age / a.long ? b : a));
    Object.assign(ring, { age: 0, to, long });
    ring.mesh.position.set(x, y + 0.05, z);
    ring.mesh.material.color.set(color);
  }

  cheer(x: number, y: number, z: number) {
    const at = this.sparks.geometry.getAttribute('position');
    this.speeds.forEach((s, i) => {
      at.setXYZ(i, x, y, z);
      const a = Math.random() * Math.PI * 2;
      const out = 0.6 + Math.random() * 2;
      s.set(Math.cos(a) * out, 2.4 + Math.random() * 3, Math.sin(a) * out);
    });
    this.sparkle = 1.8;
  }

  update(dt: number, floor: number) {
    this.flies.visible = floor === 0;
    for (const r of this.rings) {
      r.age += dt;
      const t = r.age / r.long;
      r.mesh.visible = t < 1;
      if (t < 1) {
        r.mesh.scale.setScalar(Math.max(0.01, r.to * (1 - (1 - t) ** 3)));
        r.mesh.material.opacity = (1 - t) * 0.3;
      }
    }
    this.sparkle -= dt;
    this.sparks.visible = this.sparkle > 0;
    if (this.sparkle <= 0) return;
    const at = this.sparks.geometry.getAttribute('position');
    this.speeds.forEach((s, i) => {
      s.y -= dt * 6;
      s.multiplyScalar(1 - dt * 1.2);
      at.setXYZ(i, at.getX(i) + s.x * dt, at.getY(i) + s.y * dt, at.getZ(i) + s.z * dt);
    });
    at.needsUpdate = true;
    this.sparks.material.opacity = Math.min(1, this.sparkle);
  }
}

function points(at: Float32Array, uniforms: Record<string, THREE.IUniform>, vertexShader: string, finish: string, more = '') {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.BufferAttribute(at, 3));
  const p = new THREE.Points(g, new THREE.ShaderMaterial({
    uniforms,
    vertexShader,
    fragmentShader: `varying float vOn; ${more} void main() { float soft = smoothstep(0.5, 0.0, length(gl_PointCoord - 0.5)); ${finish} }`,
    transparent: true,
    depthWrite: false,
    blending: THREE.AdditiveBlending,
  }));
  p.frustumCulled = false;
  return p;
}

/** The beam of a torch in the air. Its light on the floor is drawn by LightField. */
export function beam() {
  const long = SIGHT.light * 0.62;
  const g = new THREE.ConeGeometry(Math.tan(SIGHT.half * 0.55) * long, long, 28, 1, true).translate(0, -long / 2, 0).rotateX(-Math.PI / 2);
  const material = new THREE.ShaderMaterial({
    uniforms: { uColor: { value: new THREE.Color(TORCH.color) }, uStrength: { value: 0 }, uReach: { value: long } },
    vertexShader: 'varying float vFar; varying vec3 vN; varying vec3 vE; void main() { vFar = position.z; vec4 p = modelViewMatrix * vec4(position, 1.0); vN = normalize(normalMatrix * normal); vE = normalize(-p.xyz); gl_Position = projectionMatrix * p; }',
    fragmentShader: `varying float vFar; varying vec3 vN; varying vec3 vE; uniform vec3 uColor; uniform float uStrength; uniform float uReach;
      void main() {
        float far = vFar / ${long.toFixed(2)};
        float side = pow(abs(dot(normalize(vN), normalize(vE))), 1.6);
        gl_FragColor = vec4(uColor, pow(clamp(1.0 - far, 0.0, 1.0), 1.7) * side * 0.26 * uStrength * step(vFar, uReach));
      }`,
    transparent: true,
    depthWrite: false,
    side: THREE.DoubleSide,
    blending: THREE.AdditiveBlending,
  });
  const mesh = new THREE.Mesh(g, material);
  mesh.position.set(0, 0.62, 0);
  mesh.rotation.order = 'YXZ';
  return mesh;
}
