import * as THREE from 'three';

/** The black marks that tyres leave on the road. New ones take the place of the oldest. */
export class SkidMarks {
  readonly mesh: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly place: THREE.BufferAttribute;
  private readonly dark: THREE.BufferAttribute;
  private readonly last = new Map<number, number[]>();
  private next = 0;

  constructor(private readonly most: number) {
    const shape = new THREE.BufferGeometry();
    this.place = new THREE.BufferAttribute(new Float32Array(most * 12), 3).setUsage(THREE.DynamicDrawUsage);
    this.dark = new THREE.BufferAttribute(new Float32Array(most * 4), 1).setUsage(THREE.DynamicDrawUsage);
    shape.setAttribute('position', this.place);
    shape.setAttribute('aDark', this.dark);
    shape.setIndex(Array.from({ length: most }, (_, i) => [0, 2, 1, 1, 2, 3].map((k) => i * 4 + k)).flat());
    this.mesh = new THREE.Mesh(shape, new THREE.ShaderMaterial({ transparent: true, depthWrite: false, side: THREE.DoubleSide, polygonOffset: true, polygonOffsetFactor: -2, vertexShader: VERTEX, fragmentShader: FRAGMENT }));
    this.mesh.frustumCulled = false;
  }

  /** key: the tyre. dark: 0 when it leaves nothing. */
  roll(key: number, x: number, y: number, z: number, heading: number, dark: number) {
    if (dark < 0.05) {
      this.last.delete(key);
      return;
    }
    const wide = 0.13;
    const [rx, rz] = [-Math.cos(heading) * wide, Math.sin(heading) * wide];
    const now = [x - rx, y, z - rz, x + rx, y, z + rz, dark, x, z];
    const before = this.last.get(key);
    if (before && Math.hypot(before[7] - x, before[8] - z) < 0.45) return;
    this.last.set(key, now);
    if (!before || Math.hypot(before[7] - x, before[8] - z) > 6) return;
    const i = this.next;
    this.next = (i + 1) % this.most;
    this.place.set([...before.slice(0, 6), ...now.slice(0, 6)], i * 12);
    this.dark.set([before[6], before[6], dark, dark], i * 4);
    this.place.addUpdateRange(i * 12, 12);
    this.dark.addUpdateRange(i * 4, 4);
    this.place.needsUpdate = this.dark.needsUpdate = true;
  }

  /** After a frame has been drawn, what has been sent needs no sending again. */
  sent() {
    this.place.clearUpdateRanges();
    this.dark.clearUpdateRanges();
  }

  clear() {
    this.last.clear();
    this.next = 0;
    (this.dark.array as Float32Array).fill(0);
    this.sent();
    this.dark.needsUpdate = true;
  }

  close() {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}

const VERTEX = /* glsl */ `
attribute float aDark;
varying float vDark;
void main() { vDark = aDark; gl_Position = projectionMatrix * viewMatrix * vec4(position, 1.0); }`;

const FRAGMENT = /* glsl */ `
varying float vDark;
void main() { gl_FragColor = vec4(0.012, 0.011, 0.012, vDark * 0.62); }`;
