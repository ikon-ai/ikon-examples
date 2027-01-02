import * as THREE from 'three';
import type { Cue } from './acting';
import type { Face, Part } from './clay';
import type { Moulded, Order } from './clay-worker';
import { Puppet } from './puppet';

/** The table, the lamp and the camera around one clay figure. */
export class Studio {
  readonly puppet = new Puppet();
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(26, 1, 0.1, 60);
  private readonly stand: THREE.Mesh;
  private readonly key = new THREE.DirectionalLight('#fff1dc', 3.1);
  private readonly backdrop = new THREE.Color('#d8c3a5');
  private readonly worker = new Worker(new URL('./clay-worker.ts', import.meta.url), { type: 'module' });
  private readonly watch: ResizeObserver;
  private order = 0;
  private busy = false;
  private next: Order | null = null;
  private faces = new Map<number, { face: Face | null; fresh: boolean }>();
  private turn = -0.25;
  private goal = -0.25;
  private view = { top: 1.2, width: 1.4 };
  private size = { w: 1, h: 1 };
  private seen = '';
  private margin = { above: 72, below: 178 };
  /** There is a speech bubble under the figure. */
  speaking = false;

  constructor(private readonly host: HTMLElement) {
    this.renderer = new THREE.WebGLRenderer({ antialias: true });
    this.renderer.setPixelRatio(Math.min(2, window.devicePixelRatio));
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.toneMapping = THREE.NeutralToneMapping;
    this.renderer.toneMappingExposure = 1.12;
    host.appendChild(this.renderer.domElement);

    this.scene.background = this.backdrop.clone();
    this.key.position.set(-2.6, 4.4, 3.6);
    this.key.castShadow = true;
    this.key.shadow.mapSize.set(2048, 2048);
    Object.assign(this.key.shadow.camera, { left: -2, right: 2, top: 2.6, bottom: -1, near: 1, far: 12 });
    this.key.shadow.radius = 5;
    this.key.shadow.bias = -0.0006;
    this.key.shadow.normalBias = 0.012;
    const rim = new THREE.DirectionalLight('#cfe2ff', 1.5);
    rim.position.set(3, 2.6, -3);
    this.scene.add(new THREE.HemisphereLight('#ffffff', '#a08a78', 1.6), this.key, this.key.target, rim);

    const floor = new THREE.Mesh(new THREE.PlaneGeometry(40, 40), new THREE.ShadowMaterial({ opacity: 0.24 }));
    floor.rotation.x = -Math.PI / 2;
    floor.position.y = -0.07;
    floor.receiveShadow = true;
    this.stand = new THREE.Mesh(new THREE.CylinderGeometry(0.98, 1, 0.07, 72), new THREE.MeshStandardMaterial({ color: '#efe6d6', roughness: 0.7 }));
    this.stand.position.y = -0.035;
    this.stand.receiveShadow = this.stand.castShadow = true;
    this.scene.add(floor, this.stand, this.puppet.root);

    this.worker.onmessage = (e: MessageEvent<Moulded>) => this.moulded(e.data);
    this.watch = new ResizeObserver(() => this.resize());
    this.watch.observe(host);
    this.resize();
  }

  close() {
    this.watch.disconnect();
    this.worker.terminate();
    this.puppet.close();
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  mould(parts: Part[], face: Face | null, fresh: boolean) {
    const order: Order = { id: ++this.order, parts, face };
    this.faces.set(order.id, { face, fresh });
    if (this.busy) this.next = order;
    else this.send(order);
  }

  paper(color: string) {
    this.backdrop.set(color);
  }

  spin(by: number) {
    this.goal += by;
  }

  /** Turns back to face the person. */
  face() {
    this.goal = Math.round(this.goal / (Math.PI * 2)) * Math.PI * 2 - 0.12;
  }

  draw(t: number, dt: number, cue: Cue) {
    const { w, h } = this.size;
    const pull = Math.min(1, dt * 5);
    this.turn += (this.goal - this.turn) * Math.min(1, dt * 9);
    this.view.top += (Math.max(0.9, this.puppet.top) - this.view.top) * pull;
    const below = h < 480 ? 84 : this.speaking ? 262 : 178;
    this.margin = { above: h < 480 ? 14 : 72, below: this.margin.below + (below - this.margin.below) * pull };
    this.view.width += (Math.max(1, this.puppet.width) - this.view.width) * pull;
    (this.scene.background as THREE.Color).lerp(this.backdrop, pull);
    this.puppet.step(t, cue);
    this.puppet.root.rotation.y = this.stand.rotation.y = this.turn;
    const wide = Math.min(1.5, Math.max(0.72, this.view.width * 0.62));
    this.stand.scale.set(wide, 1, wide);

    // The figure stands in what the title and the panel leave free
    const { above, below: under } = this.margin;
    const free = Math.max(80, h - above - under) / h;
    const tall = (this.view.top * 1.1 + 0.1) / free;
    const across = (Math.max(this.view.width * 1.04, wide * 1.9) * h) / w;
    const span = Math.max(tall, across);
    const far = span / (2 * Math.tan((this.camera.fov * Math.PI) / 360));
    const middle = this.view.top / 2 - 0.03 - (span * (under - above)) / (2 * h);
    this.camera.position.set(0, middle + far * 0.12, far);
    this.camera.lookAt(0, middle, 0);
    this.renderer.render(this.scene, this.camera);
  }

  /** A small picture for the shelf. Called right after draw, while the drawing is still there. */
  picture(): string {
    const { w, h } = this.size;
    const small = document.createElement('canvas');
    small.width = small.height = 176;
    const { above, below } = this.margin;
    const side = Math.min(w, h - above - below + 24);
    const k = this.renderer.domElement.width / w;
    small.getContext('2d')!.drawImage(this.renderer.domElement, ((w - side) / 2) * k, (above - 12) * k, side * k, side * k, 0, 0, 176, 176);
    return small.toDataURL('image/webp', 0.82);
  }

  private send(order: Order) {
    this.busy = true;
    this.worker.postMessage(order);
  }

  private moulded(made: Moulded) {
    this.busy = false;
    const about = this.faces.get(made.id);
    for (const id of [...this.faces.keys()]) if (id <= made.id) this.faces.delete(id);
    this.puppet.take(made, about?.face ?? null, performance.now() / 1000, about?.fresh ?? false);
    this.seen = made.keys.join();
    if (this.next) {
      const next = this.next;
      this.next = null;
      this.send(next);
    }
  }

  get isStill() {
    return !this.busy && this.seen !== '' && performance.now() / 1000 - this.puppet.changed > 1.3;
  }

  private resize() {
    const w = Math.max(1, this.host.clientWidth);
    const h = Math.max(1, this.host.clientHeight);
    this.size = { w, h };
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(w, h);
  }
}
