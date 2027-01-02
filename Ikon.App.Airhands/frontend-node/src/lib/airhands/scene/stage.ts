import * as THREE from 'three';
import { readGrains, type Finish } from '../finish';
import { GlassPiece, ROOM_GLSL, type GlassTime } from './glass';
import { Glove } from './gloves';

/** A finished piece to show: on the shelf, alone on its turntable, or in the row after a challenge. */
export interface Exhibit {
  key: string;
  grains: Uint8Array;
  finish: Finish;
}

export type Layout = 'shelf' | 'row' | 'one';

interface Shown {
  key: string;
  piece: GlassPiece;
  at: THREE.Vector3;
  scale: number;
  /** How far its lowest glass is below its middle. */
  low: number;
}

const FOV = 38;

/** Draws the workshop: the room, the lump on the bench, everybody's gloves, and pieces that are shown. */
export class Stage {
  /** How much of the room is seen at the depth of the lump, and how far its middle is above the middle of the picture. */
  readonly view = { w: 4, h: 2.5, cy: 0 };
  readonly bench: GlassPiece;
  /** Milliseconds the last picture took to draw, the skin included. */
  drawMs = 0;

  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(FOV, 1, 0.1, 60);
  private readonly room: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly glow: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly sparks: THREE.Points<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly gloves = new Map<string, Glove>();
  private readonly glovesUsed = new Set<string>();
  private readonly planks = new THREE.Group();
  private shown: Shown[] = [];
  private layout: Layout = 'one';
  private width = 1;
  private height = 1;
  private time = 0;

  constructor(private readonly canvas: HTMLCanvasElement, private readonly isLight: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: !isLight, powerPreference: 'high-performance', preserveDrawingBuffer: false });
    this.renderer.setClearColor('#15132E');
    this.bench = new GlassPiece(isLight ? 60_000 : 130_000, 1);
    this.scene.add(this.bench.group);

    const full = new THREE.BufferGeometry();
    full.setAttribute('position', new THREE.BufferAttribute(new Float32Array([-1, -1, 0, 3, -1, 0, -1, 3, 0]), 3));
    this.room = new THREE.Mesh(
      full,
      new THREE.ShaderMaterial({
        depthTest: false,
        depthWrite: false,
        uniforms: { uTime: { value: 0 }, uAspect: { value: 1 } },
        vertexShader: 'varying vec2 vUv; void main() { vUv = position.xy * 0.5 + 0.5; gl_Position = vec4(position.xy, 0.0, 1.0); }',
        fragmentShader: `precision highp float; ${ROOM_GLSL} varying vec2 vUv; void main() { gl_FragColor = vec4(room(vUv), 1.0); }`,
      }),
    );
    this.room.frustumCulled = false;
    this.room.renderOrder = -10;
    this.scene.add(this.room);

    // The light that soft glass throws around itself
    this.glow = new THREE.Mesh(
      new THREE.PlaneGeometry(1, 1),
      new THREE.ShaderMaterial({
        transparent: true,
        depthWrite: false,
        depthTest: false,
        blending: THREE.AdditiveBlending,
        uniforms: { uStrength: { value: 0.5 } },
        vertexShader: 'varying vec2 vUv; void main() { vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
        fragmentShader: 'uniform float uStrength; varying vec2 vUv; void main() { float d = length(vUv - 0.5) * 2.0; float a = pow(max(0.0, 1.0 - d), 2.2); gl_FragColor = vec4(vec3(1.0, 0.5, 0.16) * a * uStrength, 1.0); }',
      }),
    );
    this.glow.renderOrder = -5;
    this.scene.add(this.glow);

    const count = isLight ? 26 : 48;
    const seeds = new Float32Array(count * 3);
    for (let i = 0; i < count * 3; i++) seeds[i] = (Math.sin(i * 91.7) * 43758.5453) % 1;
    const dust = new THREE.BufferGeometry();
    dust.setAttribute('position', new THREE.BufferAttribute(seeds, 3));
    this.sparks = new THREE.Points(
      dust,
      new THREE.ShaderMaterial({
        transparent: true,
        depthWrite: false,
        blending: THREE.AdditiveBlending,
        uniforms: { uTime: { value: 0 }, uWide: { value: 4 }, uHigh: { value: 2.5 }, uPixels: { value: 1 } },
        vertexShader: /* glsl */ `
          uniform float uTime; uniform float uWide; uniform float uHigh; uniform float uPixels;
          varying float vFade;
          void main() {
            vec3 s = abs(position);
            float rise = fract(s.y + uTime * (0.025 + 0.04 * s.z));
            vec3 at = vec3((s.x - 0.5) * uWide * 1.1 + 0.08 * sin(uTime * 0.7 + s.z * 40.0), (rise - 0.5) * uHigh * 1.2, -0.8 + s.z * 1.4);
            vFade = sin(rise * 3.1416) * (0.35 + 0.65 * s.z);
            vec4 seen = modelViewMatrix * vec4(at, 1.0);
            gl_Position = projectionMatrix * seen;
            gl_PointSize = uPixels * (5.0 + 9.0 * s.x) / -seen.z;
          }`,
        fragmentShader: 'varying float vFade; void main() { float d = length(gl_PointCoord - 0.5) * 2.0; gl_FragColor = vec4(vec3(1.0, 0.62, 0.25) * pow(max(0.0, 1.0 - d), 2.0) * vFade, 1.0); }',
      }),
    );
    this.sparks.frustumCulled = false;
    this.scene.add(this.sparks, this.planks);
  }

  resize(width: number, height: number) {
    if (width < 2 || height < 2) return;
    this.width = width;
    this.height = height;
    const ratio = Math.min(window.devicePixelRatio || 1, this.isLight ? 1.5 : 2);
    this.renderer.setPixelRatio(ratio);
    this.renderer.setSize(width, height, false);
    const aspect = width / height;
    const perUnit = 2 * Math.tan((FOV * Math.PI) / 360);
    // The whole height of the room on a wide screen, and enough width for two hands beside the lump on a narrow one
    const far = Math.max(2.5 / perUnit, 2.5 / (perUnit * aspect));
    this.view.h = far * perUnit;
    this.view.w = this.view.h * aspect;
    this.view.cy = -0.07 * this.view.h;
    this.camera.aspect = aspect;
    this.camera.position.set(0, this.view.cy, far);
    this.camera.lookAt(0, this.view.cy, 0);
    this.camera.updateProjectionMatrix();
    this.arrange();
  }

  /** Where a place on the page is in the room, at the depth of the lump. */
  toRoom(px: number, py: number): [number, number] {
    return [(px / this.width - 0.5) * this.view.w, (0.5 - py / this.height) * this.view.h + this.view.cy];
  }

  /** Where a place in the room is on the page. */
  toPage(at: THREE.Vector3): [number, number] {
    const p = at.clone().project(this.camera);
    return [(p.x * 0.5 + 0.5) * this.width, (0.5 - p.y * 0.5) * this.height];
  }

  setBenchVisible(isVisible: boolean) {
    this.bench.group.visible = isVisible;
  }

  /** Shows finished pieces instead of the bench, or none. */
  show(exhibits: Exhibit[], layout: Layout) {
    const kept = new Map(this.shown.map((s) => [s.key, s]));
    const next: Shown[] = [];
    for (const exhibit of exhibits) {
      let shown = kept.get(exhibit.key);
      if (shown) kept.delete(exhibit.key);
      else {
        const piece = new GlassPiece(40_000, 0);
        const grains = { x: [] as number[], y: [] as number[], z: [] as number[], heat: [] as number[] };
        const n = readGrains(exhibit.grains, grains);
        // Each piece turns about its own middle
        const middle = [0, 1, 2].map((a) => [grains.x, grains.y, grains.z][a].reduce((sum, v) => sum + v, 0) / Math.max(1, n));
        for (let i = 0; i < n; i++) {
          grains.x[i] -= middle[0];
          grains.y[i] -= middle[1];
          grains.z[i] -= middle[2];
          grains.heat[i] = 0;
        }
        const low = Math.min(...grains.y.slice(0, n)) - 0.16;
        piece.setFinish(exhibit.finish, false);
        piece.shape(grains.x, grains.y, grains.z, grains.heat, n);
        this.scene.add(piece.group);
        shown = { key: exhibit.key, piece, at: new THREE.Vector3(), scale: 1, low };
      }
      next.push(shown);
    }
    for (const gone of kept.values()) {
      this.scene.remove(gone.piece.group);
      gone.piece.dispose();
    }
    this.shown = next;
    this.layout = layout;
    this.arrange();
  }

  private arrange() {
    const { w, h, cy } = this.view;
    const n = this.shown.length;
    this.planks.clear();
    if (n === 0) return;
    const columns = this.layout === 'one' ? 1 : this.layout === 'row' ? (w > h ? n : Math.min(n, 2)) : w > h ? 4 : 2;
    const rows = Math.ceil(n / columns);
    const top = this.layout === 'one' ? 0.42 * h : 0.33 * h;
    const bottom = this.layout === 'one' ? -0.36 * h : this.layout === 'shelf' ? -0.34 * h : -0.2 * h;
    const cellW = (w * 0.9) / columns;
    const cellH = (top - bottom) / rows;
    const scale = this.layout === 'one' ? Math.min(1.25, (w * 0.8) / 1.3) : Math.min(0.9, Math.min(cellW, cellH * 0.86) / 1.45);
    this.shown.forEach((shown, k) => {
      const column = k % columns;
      const row = Math.floor(k / columns);
      const inRow = Math.min(columns, n - row * columns);
      shown.at.set((column - (inRow - 1) / 2) * cellW, cy + top - (row + 0.5) * cellH, 0);
      // On a shelf every piece stands on the pane, whatever its form
      if (this.layout === 'shelf') shown.at.y += (-0.58 - shown.low) * scale;
      shown.scale = scale;
      shown.piece.group.position.copy(shown.at);
      shown.piece.group.scale.setScalar(scale);
    });
    if (this.layout === 'shelf') {
      // A shelf is a pane of glass seen from its edge
      for (let row = 0; row < rows; row++) {
        const plank = new THREE.Mesh(new THREE.BoxGeometry(w * 0.86, 0.02, 0.04), new THREE.MeshBasicMaterial({ color: '#8FE9DD', transparent: true, opacity: 0.7 }));
        plank.position.set(0, cy + top - (row + 0.5) * cellH - 0.58 * scale, 0);
        this.planks.add(plank);
      }
    }
  }

  /** Where on the page each shown piece stands, for the words under it. */
  places(): { key: string; x: number; y: number }[] {
    return this.shown.map((s) => {
      const [x, y] = this.toPage(new THREE.Vector3(s.at.x, s.at.y + (this.layout === 'shelf' ? s.low - 0.1 : -0.78) * s.scale, 0));
      return { key: s.key, x, y };
    });
  }

  /** The shown piece at a place on the page, or null. */
  pick(px: number, py: number): string | null {
    for (const s of this.shown) {
      const [x, y] = this.toPage(s.at);
      const [edge] = this.toPage(new THREE.Vector3(s.at.x + 0.75 * s.scale, s.at.y, 0));
      if (Math.hypot(px - x, py - y) < edge - x) return s.key;
    }
    return null;
  }

  /** Draws a hand this frame. Hands that are not set in a frame are put away. */
  hand(key: string, points: number[][] | null, color: string, isHolding: boolean) {
    let glove = this.gloves.get(key);
    if (!glove) {
      if (!points) return;
      glove = new Glove();
      this.gloves.set(key, glove);
      this.scene.add(glove.group);
    }
    this.glovesUsed.add(key);
    glove.set(points, color, isHolding, this.time);
  }

  /** @param warmth How much the bench glows: its mean heat. */
  render(dt: number, warmth: number, middle: [number, number, number]) {
    const began = performance.now();
    this.time += dt;
    for (const [key, glove] of this.gloves) if (!this.glovesUsed.has(key)) glove.set(null, '#fff', false, this.time);
    this.glovesUsed.clear();
    const pixels = this.renderer.getDrawingBufferSize(new THREE.Vector2());
    const now: GlassTime = { time: this.time, aspect: this.width / this.height, width: pixels.x, height: pixels.y };
    this.room.material.uniforms.uTime.value = this.time;
    this.room.material.uniforms.uAspect.value = now.aspect;
    this.bench.frame(now, dt);
    for (const s of this.shown) {
      s.piece.frame(now, dt);
      s.piece.group.rotation.y += dt * 0.45;
    }
    this.glow.visible = this.bench.group.visible;
    this.glow.position.set(middle[0], middle[1], middle[2] - 0.2);
    this.glow.scale.setScalar(3.1);
    this.glow.material.uniforms.uStrength.value = 0.3 + 0.35 * warmth + 0.02 * Math.sin(this.time * 2.3);
    const u = this.sparks.material.uniforms;
    u.uTime.value = this.time;
    u.uWide.value = this.view.w;
    u.uHigh.value = this.view.h;
    u.uPixels.value = pixels.y / 100;
    this.renderer.render(this.scene, this.camera);
    this.drawMs = performance.now() - began;
  }

  dispose() {
    this.bench.dispose();
    for (const s of this.shown) s.piece.dispose();
    for (const glove of this.gloves.values()) glove.dispose();
    this.renderer.dispose();
    void this.canvas;
  }
}
