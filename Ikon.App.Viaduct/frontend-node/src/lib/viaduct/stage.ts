import type { RefObject } from 'react';
import * as THREE from 'three';
import { MapControls } from 'three/examples/jsm/controls/MapControls.js';
import { Line, type LineData, Train } from './line';
import { type Buildings, type Pt, Site } from './site';

export interface StageEvents {
  /** The bends as they are now; done when the finger is lifted. */
  bend: (bends: Pt[], done: boolean) => void;
  choose: (index: number) => void;
}

interface Settings {
  editable: boolean;
  riding: boolean;
  chosen: number;
}

interface Handle {
  sprite: THREE.Sprite;
  index: number;
  isNew: boolean;
}

interface Drag {
  handle: Handle;
  pointer: number;
  bends: Pt[];
  // From where the line is held to the bend itself, which lies outside the curve
  offset: Pt;
  height: number;
  moved: boolean;
  start: { x: number; y: number };
}

const SEND_EVERY_MS = 110;
const TRAIN_SPEED = 45;
const SKY = '#efe9df';

/** The three.js scene: camera, light, the site, the line and the handles on it. */
export class Stage {
  private readonly renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(36, 1, 4, 30000);
  private readonly controls: MapControls;
  private readonly sun = new THREE.DirectionalLight('#fff1dc', 2.3);
  private readonly sea: THREE.Mesh;
  private readonly train: Train;
  private readonly buildings: Buildings;
  private readonly resize: ResizeObserver;
  private readonly handles: Handle[] = [];
  private readonly pins: THREE.Sprite[] = [];
  private readonly textures = { bend: disc('#fffaf2', '#33302c', 0.3), chosen: disc('#ee7b3c', '#fffaf2', 0.3), add: disc('#33302c', '#fffaf2', 0.17), problem: disc('#e0604a', '#fffaf2', 0.12) };
  private line: Line | null = null;
  private waiting: LineData | null = null;
  private settings: Settings = { editable: false, riding: false, chosen: -1 };
  private drag: Drag | null = null;
  private lastSent = 0;
  private hadDrag = false;
  private flight: { from: THREE.Vector3; to: THREE.Vector3; eyeFrom: THREE.Vector3; eyeTo: THREE.Vector3; start: number } | null = null;
  private home: { target: THREE.Vector3; eye: THREE.Vector3 } | null = null;
  private frame = 0;
  private lastFrame = performance.now();

  static async open(host: HTMLElement, events: RefObject<StageEvents>): Promise<Stage> {
    return new Stage(host, events, await Site.load());
  }

  private constructor(
    private readonly host: HTMLElement,
    private readonly events: RefObject<StageEvents>,
    private readonly site: Site,
  ) {
    const { renderer, scene, camera, sun } = this;
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFShadowMap;
    renderer.shadowMap.autoUpdate = false;
    renderer.domElement.style.display = 'block';
    host.appendChild(renderer.domElement);

    scene.background = new THREE.Color(SKY);
    scene.fog = new THREE.Fog(SKY, 9000, 19000);
    scene.add(new THREE.HemisphereLight('#ffffff', '#cdbba4', 1.45));
    sun.position.set(-3200, 3600, 1500);
    sun.castShadow = true;
    const map = host.clientWidth < 700 ? 2048 : 4096;
    sun.shadow.mapSize.set(map, map);
    Object.assign(sun.shadow.camera, { left: -3900, right: 3900, top: 3900, bottom: -3900, near: 100, far: 10000 });
    sun.shadow.normalBias = 2.5;
    scene.add(sun);

    this.buildings = site.buildBuildings();
    this.train = new Train(site);
    this.sea = new THREE.Mesh(new THREE.PlaneGeometry(site.data.size.w, site.data.size.h), new THREE.MeshStandardMaterial({ color: '#9dbccb', roughness: 0.4, transparent: true, opacity: 0.8 }));
    this.sea.rotation.x = -Math.PI / 2;
    this.sea.position.y = -5;
    this.sea.visible = false;
    scene.add(site.buildGround(), this.buildings.mesh, this.sea, this.train.group);

    this.controls = new MapControls(camera, renderer.domElement);
    Object.assign(this.controls, { enableDamping: true, dampingFactor: 0.09, maxPolarAngle: Math.PI * 0.46, minDistance: 120, maxDistance: 11000 });
    this.resize = new ResizeObserver(() => this.fit());
    this.resize.observe(host);
    this.fit();
    this.overview();

    // Before the controls see it, so that a press on a handle bends the line and any other moves the camera
    renderer.domElement.addEventListener('pointerdown', this.onDown, { capture: true });
    renderer.domElement.addEventListener('pointermove', this.onMove);
    renderer.domElement.addEventListener('pointerup', this.onUp);
    renderer.domElement.addEventListener('pointercancel', this.onUp);
    this.frame = requestAnimationFrame(this.tick);
  }

  close() {
    cancelAnimationFrame(this.frame);
    this.resize.disconnect();
    this.controls.dispose();
    this.line?.dispose();
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  show(data: LineData) {
    const byHand = this.drag !== null || this.hadDrag;
    this.hadDrag = false;
    const before = this.line && !byHand ? this.line.keys : null;

    if (this.line) {
      this.scene.remove(this.line.group);
      this.line.dispose();
    }

    this.line = new Line(this.site, data, before);
    this.scene.add(this.line.group);
    this.buildings.mark(data.inTheWay);
    this.sea.visible = data.flood;
    if (!data.flood) this.sea.position.y = -5;
    this.renderer.shadowMap.needsUpdate = true;
    this.waiting = data;
    if (!this.drag) this.placeHandles();
  }

  set(settings: Settings) {
    if (settings.riding && !this.settings.riding) this.home = { target: this.controls.target.clone(), eye: this.camera.position.clone() };
    if (!settings.riding && this.settings.riding && this.home) {
      this.controls.target.copy(this.home.target);
      this.camera.position.copy(this.home.eye);
    }
    if (settings.riding && !this.settings.riding) this.train.along = 160;
    if (settings.riding !== this.settings.riding) {
      this.buildings.flatten(settings.riding);
      this.renderer.shadowMap.needsUpdate = true;
    }
    this.settings = settings;
    this.fit();
    this.controls.enabled = !settings.riding;
    this.placeHandles();
  }

  lookAt(x: number, y: number) {
    const to = this.site.toScene(x, y, Math.max(this.site.ground(x, y), 0));
    const eye = this.camera.position.clone().sub(this.controls.target).setLength(1300);
    this.flight = { from: this.controls.target.clone(), to, eyeFrom: this.camera.position.clone(), eyeTo: to.clone().add(eye), start: performance.now() };
  }

  private overview() {
    const upright = this.host.clientHeight > this.host.clientWidth;
    this.controls.target.copy(this.site.toScene(upright ? 2400 : 2350, upright ? 2950 : 2900, 0));
    this.camera.position.copy(this.controls.target).add(upright ? new THREE.Vector3(-2600, 9400, 8700) : new THREE.Vector3(-3500, 4000, 3900));
    this.controls.update();
  }

  private fit() {
    const { clientWidth, clientHeight } = this.host;
    this.renderer.setSize(clientWidth, clientHeight);
    this.camera.aspect = clientWidth / Math.max(clientHeight, 1);
    // The card covers the left side, or the bottom of a phone held upright, so the view is centred on the part that the card leaves free
    const upright = clientWidth < 768 && clientHeight > clientWidth;
    const [aside, up] = this.settings.riding ? [0, 0] : upright ? [0, clientHeight * 0.23] : [Math.min(200, clientWidth * 0.2), 0];
    this.camera.setViewOffset(clientWidth, clientHeight, -aside, up, clientWidth, clientHeight);
  }

  private placeHandles() {
    for (const sprite of [...this.handles.map((h) => h.sprite), ...this.pins]) {
      this.scene.remove(sprite);
      sprite.material.dispose();
    }
    this.handles.length = 0;
    this.pins.length = 0;
    const data = this.waiting;
    if (!data || this.settings.riding) return;

    for (const p of data.problems) {
      const pin = this.sprite(this.textures.problem, 0.02, this.site.toScene(p.x, p.y, Math.max(this.site.ground(p.x, p.y), 0) + 60));
      this.pins.push(pin);
    }

    if (!this.settings.editable) return;
    data.adds.forEach((a) => this.handles.push({ sprite: this.sprite(this.textures.add, 0.017, this.site.toScene(a.x, a.y, a.z + 1)), index: a.index, isNew: true }));
    data.bends.forEach((b, index) => {
      const chosen = index === this.settings.chosen;
      this.handles.push({ sprite: this.sprite(chosen ? this.textures.chosen : this.textures.bend, 0.025, this.site.toScene(b.x, b.y, b.z + 1)), index, isNew: false });
    });
  }

  private sprite(map: THREE.Texture, size: number, position: THREE.Vector3): THREE.Sprite {
    const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map, depthTest: false, sizeAttenuation: false, toneMapped: false }));
    sprite.scale.set(size, size, 1);
    sprite.position.copy(position);
    sprite.renderOrder = 12;
    this.scene.add(sprite);
    return sprite;
  }

  private handleAt(event: PointerEvent): Handle | null {
    const rect = this.renderer.domElement.getBoundingClientRect();
    const reach = event.pointerType === 'touch' ? 30 : 18;
    let best: Handle | null = null;
    let bestDistance = reach;
    for (const handle of this.handles) {
      const p = handle.sprite.position.clone().project(this.camera);
      if (p.z > 1) continue;
      const distance = Math.hypot(rect.left + ((p.x + 1) / 2) * rect.width - event.clientX, rect.top + ((1 - p.y) / 2) * rect.height - event.clientY);
      // A bend wins over the smaller handle beside it
      const weighed = handle.isNew ? distance * 1.3 : distance;
      if (weighed < bestDistance) [best, bestDistance] = [handle, weighed];
    }
    return best;
  }

  private pointAt(event: PointerEvent, height: number): Pt | null {
    const rect = this.renderer.domElement.getBoundingClientRect();
    const ray = new THREE.Raycaster();
    ray.setFromCamera(new THREE.Vector2(((event.clientX - rect.left) / rect.width) * 2 - 1, 1 - ((event.clientY - rect.top) / rect.height) * 2), this.camera);
    const hit = ray.ray.intersectPlane(new THREE.Plane(new THREE.Vector3(0, 1, 0), -height), new THREE.Vector3());
    return hit ? this.site.fromScene(hit) : null;
  }

  private onDown = (event: PointerEvent) => {
    if (this.settings.riding || this.drag || !this.waiting) return;
    this.flight = null;
    const handle = this.handleAt(event);
    if (!handle) return;
    event.stopImmediatePropagation();
    this.renderer.domElement.setPointerCapture(event.pointerId);
    this.controls.enabled = false;
    const height = handle.sprite.position.y;
    const held = this.site.fromScene(handle.sprite.position);
    const bends = this.waiting.bends.map((b): Pt => [...b.at]);
    if (handle.isNew) bends.splice(handle.index, 0, [...held]);
    const at = bends[handle.index];
    this.drag = { handle, pointer: event.pointerId, bends, offset: [at[0] - held[0], at[1] - held[1]], height, moved: false, start: { x: event.clientX, y: event.clientY } };
  };

  private onMove = (event: PointerEvent) => {
    const { drag } = this;
    if (!drag) {
      this.renderer.domElement.style.cursor = event.pointerType === 'mouse' && !this.settings.riding && this.handleAt(event) ? 'grab' : '';
      return;
    }
    if (event.pointerId !== drag.pointer) return;
    if (!drag.moved && Math.hypot(event.clientX - drag.start.x, event.clientY - drag.start.y) < 5) return;
    const point = this.pointAt(event, drag.height);
    if (!point) return;
    this.renderer.domElement.style.cursor = 'grabbing';
    drag.moved = true;
    // The dots between bends would stay where the line was
    this.handles.forEach((h) => (h.sprite.visible = !h.isNew || h === drag.handle));
    const { w, h } = this.site.data.size;
    const kept: Pt = [Math.min(Math.max(point[0] + drag.offset[0], 0), w), Math.min(Math.max(point[1] + drag.offset[1], 0), h)];
    drag.bends[drag.handle.index] = [Math.round(kept[0]), Math.round(kept[1])];
    drag.handle.sprite.position.copy(this.site.toScene(point[0], point[1], drag.height));
    const now = performance.now();
    if (now - this.lastSent > SEND_EVERY_MS) {
      this.lastSent = now;
      this.events.current?.bend(drag.bends, false);
    }
  };

  private onUp = (event: PointerEvent) => {
    const { drag } = this;
    if (!drag || event.pointerId !== drag.pointer) return;
    this.drag = null;
    this.controls.enabled = !this.settings.riding;
    if (drag.moved) {
      this.hadDrag = true;
      this.events.current?.bend(drag.bends, true);
      // The server may have worked out this line already during the drag, and then no new one comes
      this.placeHandles();
    } else if (!drag.handle.isNew) {
      this.events.current?.choose(drag.handle.index);
    }
  };

  private tick = (now: number) => {
    this.frame = requestAnimationFrame(this.tick);
    const seconds = Math.min((now - this.lastFrame) / 1000, 0.1);
    this.lastFrame = now;

    if (this.flight) {
      const t = Math.min((now - this.flight.start) / 1100, 1);
      const ease = 1 - Math.pow(1 - t, 3);
      this.controls.target.lerpVectors(this.flight.from, this.flight.to, ease);
      this.camera.position.lerpVectors(this.flight.eyeFrom, this.flight.eyeTo, ease);
      if (t >= 1) this.flight = null;
    }

    if (this.sea.visible) this.sea.position.y += (3 - this.sea.position.y) * Math.min(seconds * 2, 1);

    if (this.line) {
      this.train.run(this.line, seconds * TRAIN_SPEED);
      if (this.line.grow(now)) this.renderer.shadowMap.needsUpdate = true;
    }

    if (this.settings.riding && this.line) {
      const eye = this.line.at(this.train.along - 52);
      const ahead = this.line.at(this.train.along + 90);
      const wanted = this.site.toScene(eye.x, eye.y, eye.z + 13);
      this.camera.position.lerp(wanted, this.camera.position.distanceTo(wanted) > 300 ? 1 : Math.min(seconds * 6, 1));
      this.camera.lookAt(this.site.toScene(ahead.x, ahead.y, ahead.z + 3));
    } else {
      this.controls.update();
    }

    this.line?.showFrom(this.settings.riding ? 0 : this.camera.position.distanceTo(this.controls.target));
    this.renderer.render(this.scene, this.camera);
  };
}

function disc(fill: string, edge: string, width: number): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 96;
  const g = canvas.getContext('2d')!;
  g.beginPath();
  g.arc(48, 48, 44, 0, Math.PI * 2);
  g.fillStyle = edge;
  g.fill();
  g.beginPath();
  g.arc(48, 48, 44 * (1 - width), 0, Math.PI * 2);
  g.fillStyle = fill;
  g.fill();
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}
