import type { RefObject } from 'react';
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { type HouseData, origin, PieceView, ROOF, ShellView, SLAB, WALL } from './house';

export interface StageEvents {
  /** A piece was let go here, in the room's own centimetres. */
  move: (id: string, x: number, y: number) => void;
  /** A piece or an empty part of a room was pressed. The id is null when it was not a piece. */
  choose: (id: string | null, room: number) => void;
}

interface Settings {
  room: number | null;
  chosen: string | null;
  editable: boolean;
}

interface Drag {
  piece: PieceView;
  pointer: number;
  plane: THREE.Plane;
  offset: THREE.Vector3;
  carried: { view: PieceView; dx: number; dy: number }[];
}

const DAY = { sky: '#f3e7df', sun: '#ffedd6', sunPower: 2.1, fill: 2.6, shade: 0.55, lamps: 0 };
const EVENING = { sky: '#3d3f58', sun: '#8fa0d8', sunPower: 0.5, fill: 0.6, shade: 0.8, lamps: 1 };
const PHOTO = { width: 1248, height: 832 };

/** How much of a wide screen the card on the left takes. */
const cardShare = (width: number) => Math.min(0.42, 390 / width);

/** The shadow the house stands in, dark in the middle and gone at the edges. */
function softShadow(): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 256;
  const c = canvas.getContext('2d')!;
  const fade = c.createRadialGradient(128, 128, 20, 128, 128, 128);
  fade.addColorStop(0, 'rgba(70,40,32,1)');
  fade.addColorStop(0.45, 'rgba(70,40,32,0.62)');
  fade.addColorStop(0.75, 'rgba(70,40,32,0.14)');
  fade.addColorStop(1, 'rgba(70,40,32,0)');
  c.fillStyle = fade;
  c.fillRect(0, 0, 256, 256);
  return new THREE.CanvasTexture(canvas);
}

/** The three.js scene: the house, the pieces in it, the light, the camera and the pointer. */
export class Stage {
  private readonly renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(28, 1, 20, 9000);
  private readonly controls: OrbitControls;
  private readonly sun = new THREE.DirectionalLight();
  private readonly fill = new THREE.HemisphereLight('#ffffff', '#d8bfae');
  private readonly ground = new THREE.Mesh(new THREE.PlaneGeometry(2300, 1300), new THREE.MeshBasicMaterial({ map: softShadow(), transparent: true, depthWrite: false }));
  private readonly lamps: THREE.PointLight[] = [];
  private readonly ring = new THREE.Mesh(new THREE.RingGeometry(0.94, 1, 64), new THREE.MeshBasicMaterial({ color: '#a8483a', transparent: true, opacity: 0.9, depthTest: false }));
  private readonly pieces = new Map<string, PieceView>();
  private readonly resize: ResizeObserver;
  private readonly ray = new THREE.Raycaster();
  private house: ShellView | null = null;
  private data: HouseData | null = null;
  private settings: Settings = { room: null, chosen: null, editable: false };
  private drag: Drag | null = null;
  private press: { x: number; y: number; moved: boolean } | null = null;
  private flight: { eye: THREE.Vector3; target: THREE.Vector3; toEye: THREE.Vector3; toTarget: THREE.Vector3; start: number } | null = null;
  private frame = 0;
  private shadowsStale = true;

  /** Rejects when the browser has no WebGL. */
  static async open(host: HTMLElement, events: RefObject<StageEvents>): Promise<Stage> {
    return new Stage(host, events);
  }

  private constructor(
    private readonly host: HTMLElement,
    private readonly events: RefObject<StageEvents>,
  ) {
    const { renderer, scene, camera, sun, ground } = this;
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.toneMapping = THREE.NeutralToneMapping;
    renderer.toneMappingExposure = 1;
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    renderer.shadowMap.autoUpdate = false;
    renderer.domElement.style.display = 'block';
    host.appendChild(renderer.domElement);

    sun.position.set(-520, 1250, 1500);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -950, right: 950, top: 900, bottom: -900, near: 200, far: 4000 });
    sun.shadow.normalBias = 2.6;
    sun.shadow.bias = -0.0006;
    sun.shadow.radius = 5;
    ground.rotation.x = -Math.PI / 2;
    ground.position.set(60, -SLAB - 1, 0);
    this.ring.rotation.x = -Math.PI / 2;
    this.ring.renderOrder = 5;
    this.ring.visible = false;
    sun.target.position.set(0, 300, 0);
    scene.add(sun, sun.target, this.fill, ground, this.ring);

    this.controls = new OrbitControls(camera, renderer.domElement);
    Object.assign(this.controls, { enableDamping: true, dampingFactor: 0.08, enablePan: false, minPolarAngle: Math.PI * 0.2, maxPolarAngle: Math.PI * 0.52, minAzimuthAngle: -Math.PI * 0.32, maxAzimuthAngle: Math.PI * 0.32 });

    this.resize = new ResizeObserver(() => this.fit());
    this.resize.observe(host);

    // Before the controls see it, so that a press on a piece moves the piece and any other turns the house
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
    this.pieces.forEach((p) => p.dispose());
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  show(data: HouseData) {
    const first = !this.data;
    this.data = data;

    if (!this.house) {
      this.house = new ShellView(data.shell);
      this.scene.add(this.house.group);
      data.rooms.forEach((_, room) => {
        const lamp = new THREE.PointLight('#ffb765', 0, 620, 1.4);
        lamp.position.copy(origin(data.shell, room)).add(new THREE.Vector3(data.shell.width / 2, 200, data.shell.depth / 2));
        lamp.castShadow = true;
        lamp.shadow.mapSize.set(512, 512);
        lamp.shadow.normalBias = 2;
        lamp.shadow.radius = 4;
        this.lamps.push(lamp);
        this.scene.add(lamp);
      });
    }

    this.house.color(data);
    const seen = new Set<string>();
    data.rooms.forEach((room, index) => {
      for (const piece of room.pieces) {
        seen.add(piece.id);
        const known = this.pieces.get(piece.id);
        if (known) {
          known.update(piece, false);
          continue;
        }
        const view = new PieceView(piece, index, origin(data.shell, index), () => {
          view.light(this.data?.evening === true);
          this.shadowsStale = true;
        });
        this.pieces.set(piece.id, view);
        this.scene.add(view.group);
      }
    });
    for (const [id, view] of this.pieces) {
      if (seen.has(id)) continue;
      this.scene.remove(view.group);
      view.dispose();
      this.pieces.delete(id);
    }

    this.lightUp(data);
    this.shadowsStale = true;
    if (first) {
      this.fit();
      this.goHome(true);
    }
  }

  /** Puts every piece that nobody holds where the house says. */
  release() {
    const held = this.drag ? [this.drag.piece, ...this.drag.carried.map((c) => c.view)] : [];
    for (const view of this.pieces.values()) if (!held.includes(view)) view.release();
  }

  set(settings: Settings) {
    const gone = settings.room !== this.settings.room;
    this.settings = settings;
    if (gone) this.goHome(false);
  }

  /** The room as a JPEG in a data: URL, from where the person looks at it, in the shape of a photograph. */
  shoot(): string {
    const { renderer, camera } = this;
    const ratio = renderer.getPixelRatio();
    const size = renderer.getSize(new THREE.Vector2());
    const eye = camera.position.clone();
    const fov = camera.fov;
    const room = this.settings.room;
    this.ring.visible = false;

    if (room !== null && this.data) {
      // From inside the open front, turned the way the person has turned the room, so that only the room is in the picture
      const { width, depth } = this.data.shell;
      const at = origin(this.data.shell, room);
      const turned = THREE.MathUtils.clamp(this.controls.getAzimuthalAngle(), -0.6, 0.6);
      camera.fov = 56;
      camera.position.set(at.x + width / 2 + Math.sin(turned) * 330, at.y + 150, at.z + depth + 45 - Math.abs(turned) * 30);
      camera.position.x = THREE.MathUtils.clamp(camera.position.x, at.x + 25, at.x + width - 25);
      camera.lookAt(at.x + width / 2 - Math.sin(turned) * 60, at.y + 92, at.z + 60);
    }

    camera.clearViewOffset();
    camera.aspect = PHOTO.width / PHOTO.height;
    camera.updateProjectionMatrix();
    renderer.setPixelRatio(1);
    renderer.setSize(PHOTO.width, PHOTO.height, false);
    renderer.render(this.scene, camera);
    const image = renderer.domElement.toDataURL('image/jpeg', 0.88);

    renderer.setPixelRatio(ratio);
    renderer.setSize(size.x, size.y, false);
    camera.fov = fov;
    camera.position.copy(eye);
    this.fit();
    this.controls.update();
    renderer.render(this.scene, camera);
    return image;
  }

  private lightUp(data: HouseData) {
    const look = data.evening ? EVENING : DAY;
    this.scene.background = new THREE.Color(look.sky);
    this.ground.material.opacity = look.shade;
    this.sun.color.set(look.sun);
    this.sun.intensity = look.sunPower;
    this.fill.intensity = look.fill;
    this.pieces.forEach((p) => p.light(data.evening));
    // One light stands for all the lamps of a room, because a light for each would be too slow on a phone
    this.lamps.forEach((lamp, room) => {
      const lit = data.rooms[room].pieces.filter((p) => p.kind.startsWith('lamp') || p.kind === 'ceilingFan');
      lamp.intensity = look.lamps && lit.length > 0 ? 2600 + 700 * Math.min(3, lit.length) : 0;
      if (lit.length === 0) return;
      const at = origin(data.shell, room);
      const mean = (of: (p: (typeof lit)[number]) => number) => lit.reduce((sum, p) => sum + of(p), 0) / lit.length;
      const { width, height, depth } = data.shell;
      lamp.position.set(at.x + THREE.MathUtils.lerp(mean((p) => p.x), width / 2, 0.4), at.y + Math.min(height - 40, 195), at.z + THREE.MathUtils.lerp(mean((p) => p.y), depth / 2, 0.4));
    });
  }

  private fit() {
    const { clientWidth: w, clientHeight: h } = this.host;
    if (w === 0 || h === 0) return;
    const { camera, renderer } = this;
    renderer.setSize(w, h);
    camera.aspect = w / h;
    // The card covers the left on a wide screen and the bottom on a tall one, so the middle of the picture moves clear of it
    if (w > h) camera.setViewOffset(w, h, -(w * cardShare(w)) / 2, 0, w, h);
    else camera.setViewOffset(w, h, 0, h * 0.13, w, h);
    camera.updateProjectionMatrix();
  }

  private goHome(atOnce: boolean) {
    if (!this.data) return;
    const { shell } = this.data;
    const { room } = this.settings;
    const wide = this.host.clientWidth > this.host.clientHeight;
    const tan = Math.tan(THREE.MathUtils.degToRad(this.camera.fov / 2));
    const target = new THREE.Vector3();
    let across: number;
    let up: number;

    if (room === null) {
      across = shell.width * 2 + WALL * 3 + 90;
      up = shell.height * 2 + SLAB * 2 + ROOF + 60;
      target.set(0, shell.height + SLAB + ROOF * 0.36, 0);
    } else {
      across = shell.width + 60;
      up = shell.height + 90;
      target.copy(origin(shell, room)).add(new THREE.Vector3(shell.width / 2, shell.height * 0.42, shell.depth * 0.5));
    }

    const usableWidth = wide ? 0.97 - cardShare(this.host.clientWidth) : 1;
    const usableHeight = wide ? 0.92 : 0.6;
    const far = Math.max(up / (2 * tan * usableHeight), across / (2 * tan * this.camera.aspect * usableWidth)) + shell.depth / 2;
    const eye = target.clone().add(new THREE.Vector3(room === null ? -0.13 : 0, room === null ? 0.12 : 0.3, 1).normalize().multiplyScalar(far));
    this.controls.minDistance = far * 0.45;
    this.controls.maxDistance = far * 1.5;
    if (atOnce) {
      this.camera.position.copy(eye);
      this.controls.target.copy(target);
    } else {
      this.controls.enabled = false;
      this.flight = { eye: this.camera.position.clone(), target: this.controls.target.clone(), toEye: eye, toTarget: target, start: performance.now() };
    }
  }

  private readonly tick = (now: number) => {
    this.frame = requestAnimationFrame(this.tick);
    if (!this.data) return;

    for (const piece of this.pieces.values()) if (piece.tick(now)) this.shadowsStale = true;

    if (this.flight) {
      const t = Math.min(1, (now - this.flight.start) / 900);
      const eased = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
      this.camera.position.lerpVectors(this.flight.eye, this.flight.toEye, eased);
      this.controls.target.lerpVectors(this.flight.target, this.flight.toTarget, eased);
      this.camera.lookAt(this.controls.target);
      if (t === 1) {
        this.flight = null;
        this.controls.enabled = true;
      }
    } else {
      this.controls.update();
    }

    const chosen = this.settings.chosen ? this.pieces.get(this.settings.chosen) : undefined;
    this.ring.visible = chosen !== undefined;
    if (chosen) {
      const [w, , d] = chosen.piece.size;
      this.ring.position.copy(chosen.group.position).add(new THREE.Vector3(0, 2, 0));
      this.ring.scale.setScalar(Math.hypot(w, d) / 2 + 8);
    }

    if (this.shadowsStale) {
      this.renderer.shadowMap.needsUpdate = true;
      this.shadowsStale = false;
    }
    this.renderer.render(this.scene, this.camera);
  };

  private aim(event: PointerEvent) {
    const r = this.renderer.domElement.getBoundingClientRect();
    this.ray.setFromCamera(new THREE.Vector2(((event.clientX - r.left) / r.width) * 2 - 1, 1 - ((event.clientY - r.top) / r.height) * 2), this.camera);
  }

  private pieceUnder(): PieceView | null {
    const groups = [...this.pieces.values()].filter((p) => p.room === this.settings.room).map((p) => p.group);
    for (let o: THREE.Object3D | null = this.ray.intersectObjects(groups, true)[0]?.object ?? null; o; o = o.parent) {
      if (o.userData['piece']) return o.userData['piece'] as PieceView;
    }
    return null;
  }

  private readonly onDown = (event: PointerEvent) => {
    if (!event.isPrimary) return;
    this.press = { x: event.clientX, y: event.clientY, moved: false };
    if (!this.settings.editable || this.flight) return;
    this.aim(event);
    const piece = this.pieceUnder();
    if (!piece) return;

    // A piece on a wall slides on the floor plan like any other, and the server puts it flat on the nearest wall
    const plane = new THREE.Plane(new THREE.Vector3(0, 1, 0), -piece.group.position.y);
    const hit = this.ray.ray.intersectPlane(plane, new THREE.Vector3());
    if (!hit) return;
    event.stopImmediatePropagation();
    this.renderer.domElement.setPointerCapture(event.pointerId);
    const at = piece.held;
    this.drag = {
      piece,
      pointer: event.pointerId,
      plane,
      offset: piece.group.position.clone().sub(hit),
      carried: [...this.pieces.values()].filter((p) => p.piece.on === piece.piece.id).map((view) => ({ view, dx: view.held.x - at.x, dy: view.held.y - at.y })),
    };
  };

  private readonly onMove = (event: PointerEvent) => {
    if (this.press && Math.hypot(event.clientX - this.press.x, event.clientY - this.press.y) > 5) this.press.moved = true;
    const { drag } = this;
    if (!drag || drag.pointer !== event.pointerId || !this.press?.moved || !this.data) return;
    this.aim(event);
    const hit = this.ray.ray.intersectPlane(drag.plane, new THREE.Vector3());
    if (!hit) return;
    const { shell } = this.data;
    const corner = origin(shell, drag.piece.room);
    const x = THREE.MathUtils.clamp(hit.x + drag.offset.x - corner.x, 0, shell.width);
    const y = THREE.MathUtils.clamp(hit.z + drag.offset.z - corner.z, 0, shell.depth);
    drag.piece.hold(x, y);
    for (const { view, dx, dy } of drag.carried) view.hold(x + dx, y + dy);
    this.shadowsStale = true;
  };

  private readonly onUp = (event: PointerEvent) => {
    if (!event.isPrimary) return;
    const { press, drag } = this;
    this.press = null;
    this.drag = null;
    if (!press || event.type === 'pointercancel') return;

    if (drag && press.moved) {
      const { x, y } = drag.piece.held;
      this.events.current?.move(drag.piece.piece.id, x, y);
      return;
    }
    if (press.moved || this.flight) return;

    if (this.settings.room === null) {
      this.aim(event);
      const room = this.roomUnder();
      if (room !== null) this.events.current?.choose(null, room);
    } else if (this.settings.editable) {
      this.events.current?.choose(drag?.piece.piece.id ?? null, this.settings.room);
    }
  };

  private roomUnder(): number | null {
    if (!this.data) return null;
    const { shell } = this.data;
    // The open front is a plane, and each room is a rectangle in it
    const hit = this.ray.ray.intersectPlane(new THREE.Plane(new THREE.Vector3(0, 0, 1), -shell.depth / 2), new THREE.Vector3());
    if (!hit) return null;
    const room = [0, 1, 2, 3].find((r) => {
      const at = origin(shell, r);
      return hit.x > at.x && hit.x < at.x + shell.width && hit.y > at.y && hit.y < at.y + shell.height;
    });
    return room ?? null;
  }
}
