import * as THREE from 'three';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { type Ink } from './ink';

export type PoseName = 'Idle' | 'Peek' | 'Face' | 'Hush' | 'Proud' | 'Sorry';

const DARK = 0x1d0f0a;

/** The outline of the body from the floor to the top, as radius and height. The body is 2 high, and the last point, past the middle, keeps the top round. */
const OUTLINE: [number, number][] = [[0, 0], [0.62, 0], [0.79, 0.05], [0.86, 0.18], [0.84, 0.45], [0.76, 0.85], [0.68, 1.2], [0.6, 1.5], [0.45, 1.77], [0.24, 1.94], [0, 2], [-0.24, 1.94]];

const FACE = 512;

/** Something that swings to where it should be and a little past it. */
class Spring {
  value: number;
  target: number;
  speed = 0;
  constructor(value: number, private readonly stiff = 120, private readonly soft = 13) {
    this.value = this.target = value;
  }
  step(dt: number, isCalm: boolean): number {
    if (isCalm) {
      this.value += (this.target - this.value) * Math.min(1, dt * 14);
      return this.value;
    }
    // Small steps keep a stiff spring steady on a slow page
    for (let left = dt; left > 0; left -= 0.008) {
      const step = Math.min(left, 0.008);
      this.speed += ((this.target - this.value) * this.stiff - this.speed * this.soft) * step;
      this.value += this.speed * step;
    }
    return this.value;
  }
}

interface Scrap {
  mesh: THREE.Mesh;
  speed: THREE.Vector3;
  spin: THREE.Vector3;
  left: number;
}

/** The Ringer: a rubber figure that takes a person's colour and wears the face they drew. */
export class Actor {
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.OrthographicCamera(0, 1, 1, 0, -2000, 2000);
  private readonly root = new THREE.Group();
  private readonly body = new THREE.Group();
  private readonly own = new THREE.Group();
  private readonly eyes: { ball: THREE.Group; pupil: THREE.Mesh; lid: THREE.Mesh }[] = [];
  private readonly moustache = new THREE.Group();
  private readonly mouth: THREE.Mesh;
  private readonly arms: THREE.Group[] = [];
  private readonly skin: THREE.MeshPhysicalMaterial;
  private readonly mask: THREE.Mesh;
  private readonly maskCanvas = document.createElement('canvas');
  private readonly maskTexture: THREE.CanvasTexture;
  private readonly shadow: THREE.Mesh;
  private readonly bend = { value: 0 };
  private readonly color = new THREE.Color('#FF4B1F');
  private readonly scraps: Scrap[] = [];
  private readonly x = new Spring(0, 70, 14);
  private readonly y = new Spring(0, 70, 14);
  private readonly size = new Spring(1, 90, 13);
  private readonly squash = new Spring(1, 210, 11);
  private readonly mine = new Spring(1, 190, 15);
  private readonly lean = new Spring(0, 60, 7);
  private readonly droop = new Spring(0, 90, 10);
  private readonly laugh = new Spring(0.2, 160, 13);
  private readonly look = { x: 0, y: 0 };
  private readonly pointer = { x: 0, y: 0 };
  private pose: PoseName = 'Idle';
  private time = Math.random() * 10;
  private width = 1;
  private height = 1;
  private isPlaced = false;

  constructor(canvas: HTMLCanvasElement, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, alpha: true, antialias: true });
    this.renderer.toneMapping = THREE.NeutralToneMapping;
    this.renderer.toneMappingExposure = 1;
    const makeLight = new THREE.PMREMGenerator(this.renderer);
    this.scene.environment = makeLight.fromScene(new RoomEnvironment(), 0.03).texture;
    this.scene.environmentIntensity = 0.42;
    makeLight.dispose();
    const key = new THREE.DirectionalLight(0xfff4e0, 1.7);
    key.position.set(-0.6, 1.4, 1.2);
    const rim = new THREE.DirectionalLight(0xd4f25a, 1.1);
    rim.position.set(1.4, 0.5, -0.4);
    this.scene.add(key, rim, new THREE.HemisphereLight(0xffffff, 0xd4f25a, 0.55));

    this.skin = this.bending(new THREE.MeshPhysicalMaterial({ color: this.color, roughness: 0.42, clearcoat: 0.8, clearcoatRoughness: 0.16 }));
    const points = new THREE.SplineCurve(OUTLINE.map(([r, h]) => new THREE.Vector2(r, h))).getPoints(120).filter((p) => p.x >= 0);
    points.push(new THREE.Vector2(0, 2));
    const shape = new THREE.LatheGeometry(points, 72);
    this.body.add(new THREE.Mesh(shape, this.skin));

    this.maskCanvas.width = this.maskCanvas.height = FACE;
    this.maskTexture = new THREE.CanvasTexture(this.maskCanvas);
    this.maskTexture.colorSpace = THREE.SRGBColorSpace;
    this.maskTexture.anisotropy = 8;
    this.mask = new THREE.Mesh(this.front(shape), this.bending(new THREE.MeshBasicMaterial({ map: this.maskTexture, transparent: true, toneMapped: false, polygonOffset: true, polygonOffsetFactor: -2 })));
    this.mask.scale.set(1.006, 1, 1.006);
    this.body.add(this.mask);

    this.mouth = this.makeFace();
    this.body.add(this.own);
    for (const side of [-1, 1]) {
      const arm = new THREE.Group();
      const limb = new THREE.Mesh(new THREE.CapsuleGeometry(0.13, 0.46, 8, 24), this.skin);
      limb.position.y = -0.26;
      const hand = new THREE.Mesh(new THREE.SphereGeometry(0.19, 28, 20), this.skin);
      hand.position.y = -0.56;
      arm.add(limb, hand);
      arm.position.set(side * 0.72, 1.0, 0.16);
      this.arms.push(arm);
      this.body.add(arm);
    }

    this.shadow = new THREE.Mesh(new THREE.CircleGeometry(1, 40), new THREE.MeshBasicMaterial({ map: softRound(), transparent: true, depthWrite: false, toneMapped: false }));
    this.shadow.scale.set(1.15, 0.2, 1);
    this.shadow.position.set(0, 0.02, -2);
    this.root.add(this.shadow, this.body);
    this.scene.add(this.root);
  }

  /** Bends the figure sideways, more the higher up, so that it moves like rubber. */
  private bending<T extends THREE.Material>(material: T): T {
    material.onBeforeCompile = (shader) => {
      shader.uniforms.uBend = this.bend;
      shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nuniform float uBend;').replace('#include <begin_vertex>', '#include <begin_vertex>\ntransformed.x += uBend * transformed.y * transformed.y * 0.25;');
    };
    return material;
  }

  /** The front of the body, with the face laid on it as from a projector. */
  private front(shape: THREE.BufferGeometry): THREE.BufferGeometry {
    const front = shape.clone();
    const [place, normal] = [front.getAttribute('position'), front.getAttribute('normal')];
    const uv = new Float32Array(place.count * 2);
    for (let i = 0; i < place.count; i++) {
      uv[i * 2] = place.getX(i) / 1.5 + 0.5;
      uv[i * 2 + 1] = (place.getY(i) - 0.42) / 1.5;
    }
    front.setAttribute('uv', new THREE.BufferAttribute(uv, 2));
    const all = Array.from(shape.getIndex()!.array);
    const kept: number[] = [];
    for (let i = 0; i < all.length; i += 3) if (all.slice(i, i + 3).every((v) => normal.getZ(v) > 0.12)) kept.push(...all.slice(i, i + 3));
    front.setIndex(kept);
    return front;
  }

  private makeFace(): THREE.Mesh {
    const white = new THREE.MeshPhysicalMaterial({ color: 0xffffff, roughness: 0.15, clearcoat: 1 });
    const black = new THREE.MeshPhysicalMaterial({ color: DARK, roughness: 0.18, clearcoat: 1 });
    for (const side of [-1, 1]) {
      const ball = new THREE.Group();
      ball.add(new THREE.Mesh(new THREE.SphereGeometry(0.26, 48, 32), white));
      const pupil = new THREE.Mesh(new THREE.SphereGeometry(0.13, 40, 28), black);
      pupil.position.z = 0.17;
      ball.add(pupil);
      const lid = new THREE.Mesh(new THREE.SphereGeometry(0.272, 32, 16, 0, Math.PI * 2, 0, Math.PI / 2), this.skin);
      ball.add(lid);
      ball.position.set(side * 0.262, 1.44, 0.46);
      this.own.add(ball);
      this.eyes.push({ ball, pupil, lid });

      // Half a moustache, thick in the middle and curled at the end
      const curl = new THREE.CatmullRomCurve3([[0, 0, 0.02], [0.2, 0.05, 0.03], [0.42, -0.05, -0.05], [0.6, -0.02, -0.17], [0.66, 0.13, -0.24], [0.55, 0.19, -0.2]].map(([x, y, z]) => new THREE.Vector3(x * side, y, z)));
      const hair = new THREE.TubeGeometry(curl, 60, 0.1, 16);
      thin(hair, 60, 16, curl);
      const tip = new THREE.Mesh(new THREE.SphereGeometry(0.034, 16, 12), black);
      tip.position.copy(curl.getPointAt(1));
      const half = new THREE.Group();
      half.add(new THREE.Mesh(hair, black), tip);
      this.moustache.add(half);
    }
    const middle = new THREE.Mesh(new THREE.SphereGeometry(0.1, 20, 16), black);
    middle.scale.set(1, 0.85, 0.8);
    middle.position.z = 0.02;
    this.moustache.add(middle);
    this.moustache.position.set(0, 1.12, 0.72);
    this.own.add(this.moustache);
    const mouth = new THREE.Mesh(new THREE.SphereGeometry(0.2, 32, 24, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2), new THREE.MeshPhysicalMaterial({ color: 0x5a0f12, roughness: 0.3 }));
    mouth.position.set(0, 1.0, 0.68);
    this.own.add(mouth);
    return mouth;
  }

  wear(face: Ink | null, color: string): void {
    this.color.set(color);
    const isOwn = face === null;
    if (isOwn !== (this.mine.target === 1)) {
      this.mine.target = isOwn ? 1 : 0;
      this.squash.speed -= 5;
    }
    if (!face) return;
    const c = this.maskCanvas.getContext('2d')!;
    c.clearRect(0, 0, FACE, FACE);
    c.lineWidth = FACE * 0.045;
    c.lineCap = c.lineJoin = 'round';
    c.strokeStyle = '#14160c';
    for (const stroke of face) {
      c.beginPath();
      c.moveTo((stroke[0] / 1000) * FACE, (stroke[1] / 1000) * FACE);
      for (let i = 2; i < stroke.length; i += 2) c.lineTo((stroke[i] / 1000) * FACE, (stroke[i + 1] / 1000) * FACE);
      c.lineTo((stroke[stroke.length - 2] / 1000) * FACE + 0.1, (stroke[stroke.length - 1] / 1000) * FACE);
      c.stroke();
    }
    this.maskTexture.needsUpdate = true;
  }

  act(pose: PoseName): void {
    if (pose === this.pose) return;
    this.pose = pose;
    this.droop.target = pose === 'Sorry' ? 1 : pose === 'Proud' ? -0.7 : 0;
    this.laugh.target = pose === 'Proud' ? 1 : pose === 'Sorry' ? 0.05 : 0.25;
    if (pose === 'Proud') {
      this.squash.speed += 7;
      this.throwScraps();
    }
    if (pose === 'Sorry') this.squash.speed -= 6;
  }

  /** Something happened on the page, and the Ringer jumps a little. */
  nudge(): void {
    this.squash.speed += 2.4;
  }

  point(x: number, y: number): void {
    this.pointer.x = x;
    this.pointer.y = y;
  }

  resize(width: number, height: number): void {
    if (width === 0 || height === 0) return;
    this.width = width;
    this.height = height;
    this.renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
    this.renderer.setSize(width, height, false);
    this.camera.right = width;
    this.camera.top = height;
    this.camera.updateProjectionMatrix();
  }

  /** Where the Ringer stands: the middle of its feet and its height, in pixels from the top left. */
  stand(x: number, floor: number, tall: number): void {
    if (this.isPlaced && Math.abs(this.x.target - x) > 30) this.lean.speed -= Math.sign(x - this.x.target) * 3;
    this.x.target = x;
    this.y.target = this.height - floor;
    this.size.target = tall / 2.08;
    if (this.isPlaced) return;
    this.isPlaced = true;
    this.x.value = x;
    this.y.value = this.y.target;
    this.size.value = this.size.target * (this.isCalm ? 1 : 0.2);
  }

  /** Where the words go: beside the head, in pixels from the top left, and no lower than the feet. */
  head(): { x: number; y: number; reach: number; floor: number } {
    const floor = this.height - this.y.value;
    return { x: this.x.value, y: floor - this.size.value * 1.5, reach: this.size.value * 1.02, floor };
  }

  frame(dt: number): void {
    this.time += dt;
    const t = this.isCalm ? 0 : this.time;
    const s = this.size.step(dt, this.isCalm);
    const squash = this.squash.step(dt, this.isCalm);
    const breath = Math.sin(t * 2.1) * 0.012;
    const tremble = this.pose === 'Hush' && !this.isCalm ? Math.sin(this.time * 46) * 0.018 : 0;
    const bounce = this.pose === 'Proud' && !this.isCalm ? Math.abs(Math.sin(this.time * 6.2)) * 0.13 : 0;
    this.root.position.set(this.x.step(dt, this.isCalm) + tremble * s, this.y.step(dt, this.isCalm), 0);
    this.root.scale.setScalar(Math.max(0.001, s));
    const tall = Math.max(0.4, squash + breath);
    this.body.scale.set(1 / Math.sqrt(tall), tall, 1 / Math.sqrt(tall));
    this.body.position.y = bounce;
    this.shadow.scale.x = 1.15 - bounce;
    this.bend.value = this.lean.step(dt, this.isCalm) * 0.5 + Math.sin(t * 1.3) * 0.07 + tremble * 2;
    this.body.rotation.y = Math.sin(t * 0.8) * 0.16 + this.look.x * 0.22;
    this.skin.color.lerp(this.color, Math.min(1, dt * 9));

    const mine = Math.max(0, this.mine.step(dt, this.isCalm));
    this.own.visible = mine > 0.02;
    const own = this.own.position;
    this.own.scale.setScalar(Math.max(0.01, mine));
    own.set(this.bend.value * 0.45, 1.25 * (1 - mine), 0.6 * (1 - mine));
    (this.mask.material as THREE.MeshBasicMaterial).opacity = Math.min(1, Math.max(0, 1 - mine * 1.6));
    this.mask.visible = mine < 0.6;
    this.gaze(dt, t);
    this.gesture(t);
    this.fall(dt);
    this.renderer.render(this.scene, this.camera);
  }

  private gaze(dt: number, t: number): void {
    const isReading = this.pose === 'Peek';
    const x = isReading ? Math.sin(t * 1.7) * 0.9 : (this.pointer.x - this.root.position.x) / this.width;
    const y = isReading ? -0.8 : (this.root.position.y + this.size.value - (this.height - this.pointer.y)) / -this.height;
    this.look.x += (Math.max(-1, Math.min(1, x * 1.6)) - this.look.x) * Math.min(1, dt * 7);
    this.look.y += (Math.max(-1, Math.min(1, y * 1.6)) - this.look.y) * Math.min(1, dt * 7);
    const isBlink = t % 3.7 < 0.13 && !this.isCalm;
    const droop = this.droop.step(dt, this.isCalm);
    const closed = isBlink ? 1.6 : 0.16 + droop * 0.34 + (isReading ? 0.3 : 0);
    for (const { pupil, lid } of this.eyes) {
      pupil.position.set(this.look.x * 0.085, this.look.y * 0.085, 0.165);
      lid.rotation.x = closed - 0.35;
    }
    const laugh = this.laugh.step(dt, this.isCalm);
    this.moustache.rotation.z = Math.sin(t * (this.pose === 'Proud' ? 13 : 2.4)) * 0.05;
    this.moustache.scale.set(1, 1 - droop * 0.5, 1);
    this.moustache.children.slice(0, 2).forEach((half, i) => (half.rotation.z = (i === 0 ? 1 : -1) * droop * 0.42));
    this.mouth.scale.set(0.8 + laugh * 0.5, Math.max(0.05, laugh * 1.5), 0.6);
  }

  private gesture(t: number): void {
    const [left, right] = this.arms;
    const up = this.pose === 'Proud' ? 2.5 : this.pose === 'Sorry' ? 0.12 : this.pose === 'Hush' ? 1.1 : 0.62;
    for (const [arm, side] of [[left, -1], [right, 1]] as const) {
      const wave = Math.sin(t * (this.pose === 'Proud' ? 12 : 2) + side) * (this.pose === 'Proud' ? 0.25 : 0.06);
      arm.rotation.z += (side * (up + wave) - arm.rotation.z) * 0.14;
      arm.position.x = side * 0.72 + this.bend.value * 0.2;
    }
    if (this.pose === 'Peek') left.rotation.z += (-2.35 - left.rotation.z) * 0.1;
  }

  private throwScraps(): void {
    if (this.isCalm) return;
    const colors = ['#FF9EC4', '#8FB8FF', '#FFC21A', '#59D6C0', '#C3A5FF', '#14160C', '#FFFFFF'];
    for (let i = 0; i < 90; i++) {
      const mesh = new THREE.Mesh(SCRAP, new THREE.MeshBasicMaterial({ color: colors[i % colors.length], side: THREE.DoubleSide, toneMapped: false }));
      const size = 5 + Math.random() * 9;
      mesh.scale.set(size, size * (0.5 + Math.random()), 1);
      mesh.position.set(this.x.target, this.y.target + this.size.target, 300);
      this.scene.add(mesh);
      const way = Math.random() * Math.PI * 2;
      const fast = Math.max(this.width, this.height) * (0.25 + Math.random() * 0.55);
      this.scraps.push({ mesh, speed: new THREE.Vector3(Math.cos(way) * fast, Math.abs(Math.sin(way)) * fast * 1.1 + 200, 0), spin: new THREE.Vector3(Math.random() * 9, Math.random() * 9, Math.random() * 5), left: 2.6 + Math.random() });
    }
  }

  private fall(dt: number): void {
    for (let i = this.scraps.length - 1; i >= 0; i--) {
      const { mesh, speed, spin } = this.scraps[i];
      speed.y -= 900 * dt;
      speed.multiplyScalar(1 - 1.1 * dt);
      mesh.position.addScaledVector(speed, dt);
      mesh.rotation.x += spin.x * dt;
      mesh.rotation.y += spin.y * dt;
      mesh.rotation.z += spin.z * dt;
      if ((this.scraps[i].left -= dt) > 0) continue;
      this.scene.remove(mesh);
      (mesh.material as THREE.Material).dispose();
      this.scraps.splice(i, 1);
    }
  }

  close(): void {
    this.scene.traverse((thing) => {
      if (!(thing instanceof THREE.Mesh)) return;
      if (thing.geometry !== SCRAP) thing.geometry.dispose();
      (thing.material as THREE.Material).dispose();
    });
    this.maskTexture.dispose();
    this.scene.environment?.dispose();
    this.renderer.dispose();
  }
}

const SCRAP = new THREE.PlaneGeometry(1, 1);

/** Makes a tube thinner towards its end. */
function thin(tube: THREE.TubeGeometry, along: number, around: number, curve: THREE.Curve<THREE.Vector3>): void {
  const place = tube.getAttribute('position');
  const middle = new THREE.Vector3();
  for (let i = 0; i <= along; i++) {
    const part = i / along;
    const thick = 1.05 * (1 - part * 0.86) * (part < 0.08 ? 0.75 + part * 3 : 1);
    curve.getPointAt(part, middle);
    for (let j = 0; j <= around; j++) {
      const at = i * (around + 1) + j;
      place.setXYZ(at, middle.x + (place.getX(at) - middle.x) * thick, middle.y + (place.getY(at) - middle.y) * thick, middle.z + (place.getZ(at) - middle.z) * thick);
    }
  }
  tube.computeVertexNormals();
}

function softRound(): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 128;
  const c = canvas.getContext('2d')!;
  const fade = c.createRadialGradient(64, 64, 0, 64, 64, 64);
  fade.addColorStop(0, 'rgba(40,50,5,0.5)');
  fade.addColorStop(0.55, 'rgba(40,50,5,0.28)');
  fade.addColorStop(1, 'rgba(40,50,5,0)');
  c.fillStyle = fade;
  c.fillRect(0, 0, 128, 128);
  return new THREE.CanvasTexture(canvas);
}
