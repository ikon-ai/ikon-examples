import * as THREE from 'three';

const POINTS = 4200;
const EVERY = 0.4;
const MOST = 14;

/** The groove one board leaves. A long ribbon seen from above. */
export class Track {
  readonly mesh: THREE.Mesh;
  private readonly place = new Float32Array(POINTS * 2 * 3);
  private readonly press = new Float32Array(POINTS * 2 * 2);
  private count = 0;
  private lastX = NaN;
  private lastZ = NaN;
  private wasUp = true;

  constructor(material: THREE.Material) {
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(this.place, 3).setUsage(THREE.DynamicDrawUsage));
    geometry.setAttribute('press', new THREE.BufferAttribute(this.press, 2).setUsage(THREE.DynamicDrawUsage));
    const index = new Uint32Array((POINTS - 1) * 6);
    for (let i = 0; i < POINTS - 1; i++) index.set([i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 2, i * 2 + 1, i * 2 + 3], i * 6);
    geometry.setIndex(new THREE.BufferAttribute(index, 1));
    geometry.setDrawRange(0, 0);
    this.mesh = new THREE.Mesh(geometry, material);
    this.mesh.frustumCulled = false;
  }

  /** edge: how hard the board is on its edge, -1 to 1. isUp: the board is in the air and leaves nothing. */
  add(x: number, z: number, edge: number, isUp: boolean) {
    const dx = x - this.lastX;
    const dz = z - this.lastZ;
    const far = Math.hypot(dx, dz);
    if (far < EVERY || this.count >= POINTS) return;
    const isJump = Number.isNaN(far) || far > 14;
    this.lastX = x;
    this.lastZ = z;
    if (isJump) {
      this.wasUp = true;
      return;
    }
    // A board on its edge cuts narrow and deep
    const half = 0.62 - Math.abs(edge) * 0.2;
    const nx = (-dz / far) * half;
    const nz = (dx / far) * half;
    const deep = isUp || this.wasUp ? 0 : 0.6 + Math.abs(edge) * 0.4;
    this.wasUp = isUp;
    const i = this.count++;
    this.place.set([x + nx, 0, z + nz, x - nx, 0, z - nz], i * 6);
    this.press.set([-1, deep, 1, deep], i * 4);
    const { geometry } = this.mesh;
    for (const [name, wide] of [['position', 6], ['press', 4]] as const) {
      const attribute = geometry.getAttribute(name) as THREE.BufferAttribute;
      attribute.addUpdateRange(i * wide, wide);
      attribute.needsUpdate = true;
    }
    geometry.setDrawRange(0, Math.max(0, (this.count - 1) * 6));
  }
}

/** All the grooves near the camera, drawn from above into a picture that the snow reads. */
export class Tracks {
  readonly picture: THREE.WebGLRenderTarget;
  /** Middle of the picture (x, z) and the metres it covers. */
  readonly area = { value: new THREE.Vector3(0, 0, 1) };
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 10);
  private readonly tracks: Track[] = [];
  private readonly material = new THREE.ShaderMaterial({
    side: THREE.DoubleSide,
    depthTest: false,
    depthWrite: false,
    transparent: true,
    vertexShader: /* glsl */ `
      attribute vec2 press;
      varying vec2 vPress;
      void main() { vPress = press; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`,
    // Red is the slope of the groove across, blue how deep it is, green the bank beside it
    fragmentShader: /* glsl */ `
      varying vec2 vPress;
      void main() {
        float u = vPress.x;
        float a = abs(u);
        float groove = smoothstep(0.72, 0.5, a);
        float bank = smoothstep(1.0, 0.82, a) * smoothstep(0.55, 0.78, a);
        float slope = sign(u) * (smoothstep(0.3, 0.6, a) * smoothstep(0.78, 0.6, a) - 0.8 * smoothstep(0.76, 0.88, a) * smoothstep(1.0, 0.88, a));
        gl_FragColor = vec4(slope * 0.5 + 0.5, bank, groove, vPress.y * smoothstep(1.0, 0.94, a));
      }`,
  });

  constructor(size: number, private readonly metres: number) {
    this.picture = new THREE.WebGLRenderTarget(size, size, { depthBuffer: false, generateMipmaps: true, minFilter: THREE.LinearMipmapLinearFilter });
    this.picture.texture.anisotropy = 8;
    this.camera.position.set(0, 5, 0);
    this.camera.up.set(0, 0, -1);
    this.camera.lookAt(0, 0, 0);
    this.scene.background = null;
  }

  start(): Track {
    if (this.tracks.length >= MOST) this.drop(this.tracks.shift()!);
    const track = new Track(this.material);
    this.tracks.push(track);
    this.scene.add(track.mesh);
    return track;
  }

  clear() {
    this.tracks.splice(0).forEach((t) => this.drop(t));
  }

  draw(renderer: THREE.WebGLRenderer, x: number, z: number) {
    // Moves by whole pixels, or the grooves would shimmer
    const pixel = this.metres / this.picture.width;
    const cx = Math.round(x / pixel) * pixel;
    const cz = Math.round(z / pixel) * pixel;
    this.area.value.set(cx, cz, this.metres);
    const half = this.metres / 2;
    Object.assign(this.camera, { left: -half, right: half, top: half, bottom: -half });
    this.camera.position.set(cx, 5, cz);
    this.camera.updateProjectionMatrix();
    renderer.setRenderTarget(this.picture);
    renderer.setClearColor(0x800000, 0);
    renderer.clear();
    renderer.render(this.scene, this.camera);
    renderer.setRenderTarget(null);
  }

  close() {
    this.clear();
    this.material.dispose();
    this.picture.dispose();
  }

  private drop(track: Track) {
    this.scene.remove(track.mesh);
    track.mesh.geometry.dispose();
  }
}
