import * as THREE from 'three';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { MachineModel, type MachineState, type PartName } from './model';

/** The table, the light and the camera around the machine. */
export class Scene {
  readonly machine = new MachineModel();
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(24, 1, 0.1, 80);
  private readonly watch: ResizeObserver;
  private readonly ray = new THREE.Raycaster();
  private readonly point = new THREE.Vector3();
  private turn = -0.34;
  private goal = -0.34;
  private size = { w: 1, h: 1 };

  constructor(private readonly host: HTMLElement) {
    this.renderer = new THREE.WebGLRenderer({ antialias: true });
    this.renderer.setPixelRatio(Math.min(2, window.devicePixelRatio));
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.toneMapping = THREE.NeutralToneMapping;
    host.prepend(this.renderer.domElement);
    this.scene.background = new THREE.Color('#f0c9b0');

    const maker = new THREE.PMREMGenerator(this.renderer);
    this.scene.environment = maker.fromScene(new RoomEnvironment(), 0.04).texture;
    this.scene.environmentIntensity = 0.55;
    maker.dispose();
    const sun = new THREE.DirectionalLight('#fff0dd', 2.6);
    sun.position.set(3, 7.5, 5);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -4, right: 4, top: 4.5, bottom: -2, near: 1, far: 18 });
    sun.shadow.radius = 6;
    sun.shadow.normalBias = 0.02;
    this.scene.add(sun, new THREE.HemisphereLight('#fff6ec', '#c98f70', 0.9));

    const table = new THREE.Mesh(new THREE.PlaneGeometry(60, 60), new THREE.ShadowMaterial({ opacity: 0.2, color: '#5a2a14' }));
    table.rotation.x = -Math.PI / 2;
    table.position.y = -0.09;
    table.receiveShadow = true;
    this.scene.add(table, this.machine.root);
    this.watch = new ResizeObserver(() => this.resize());
    this.watch.observe(host);
    this.resize();
  }

  close() {
    this.watch.disconnect();
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  spin(by: number) {
    this.goal = Math.max(-1, Math.min(0.75, this.goal + by));
  }

  /** The part under a point of the page. */
  at(x: number, y: number): PartName | '' {
    const box = this.host.getBoundingClientRect();
    this.ray.setFromCamera(new THREE.Vector2(((x - box.left) / box.width) * 2 - 1, 1 - ((y - box.top) / box.height) * 2), this.camera);
    for (const hit of this.ray.intersectObject(this.machine.root, true)) {
      // Steam and the ring around a part can't be pressed
      if (hit.object instanceof THREE.Mesh && hit.object.material instanceof THREE.MeshBasicMaterial && !hit.object.material.map) continue;
      for (let o: THREE.Object3D | null = hit.object; o; o = o.parent) if (o.userData.part) return o.visible ? (o.userData.part as PartName) : '';
      // The stone lies behind the glass of the beans
      if (hit.object instanceof THREE.Mesh && (hit.object.material as THREE.Material).transparent) continue;
      return '';
    }
    return '';
  }

  /** Where a part is on the page. */
  whereIs(part: PartName): { x: number; y: number } {
    this.machine.anchor(part, this.point).project(this.camera);
    return { x: ((this.point.x + 1) / 2) * this.size.w, y: ((1 - this.point.y) / 2) * this.size.h };
  }

  draw(now: number, dt: number, state: MachineState, marked: PartName | '', hovered: PartName | '') {
    this.turn += (this.goal - this.turn) * Math.min(1, dt * 7);
    this.machine.root.rotation.y = this.turn;
    this.machine.step(now, dt, state, marked, hovered, this.camera);

    // The whole machine, with the lid open and the tank lifted, fits under the title
    const { w, h } = this.size;
    const above = h < 420 ? 30 : 70;
    const free = Math.max(80, h - above - 16) / h;
    const span = Math.max(4.25 / free, (4.1 * h) / w);
    const far = span / (2 * Math.tan((this.camera.fov * Math.PI) / 360));
    const middle = 1.66 + (span * (above - 16)) / (2 * h);
    this.camera.position.set(0.2, middle + far * 0.2, far);
    this.camera.lookAt(0.2, middle, 0);
    this.camera.updateMatrixWorld();
    this.renderer.render(this.scene, this.camera);
  }

  private resize() {
    const w = Math.max(1, this.host.clientWidth);
    const h = Math.max(1, this.host.clientHeight);
    this.size = { w, h };
    this.renderer.setSize(w, h);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
  }
}
