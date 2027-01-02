import * as THREE from 'three';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { WATER } from './ground';
import { GLOW } from './kit';
import type { Link } from './link';
import { clamp, type Look } from './look';
import { Plate } from './plate';

/** A part of the canvas, in CSS pixels from its top left. */
export interface View {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** What must fit into it: the rim of the stand, a part of its foot, and the roofs. */
const BOUNDS = [[-11.5, -1, 0], [11.5, -1, 0], [-8.2, -1, 8.2], [8.2, -1, 8.2], [0, -1, 11.5], [0, -3.4, 3], [-5, 5.6, -5], [5, 5.6, -5]].map(([x, y, z]) => new THREE.Vector3(x, y, z));

/** The top of the lighthouse, which is higher than any roof. */
const TOWER = new THREE.Vector3(0, 9.4, -3.6);
export class Stage {
  readonly plates: Plate[];
  readonly renderer: THREE.WebGLRenderer;
  /** How much higher or lower each stand is. */
  lifts = [0, 0];
  isStill = false;
  onEvent: (side: number, kind: 'paid' | 'left') => void = () => undefined;
  onMinute: (minute: number) => void = () => undefined;
  private views: View[] = [];
  private sign = 0;
  private frame = 0;
  private last = 0;
  private turn = 0.42;
  private tilt = 0.46;
  private zoom = 1;
  private slow = 0;
  private ratio: number;
  /** Pictures in a second, smoothed. */
  rate = 60;

  constructor(private readonly canvas: HTMLCanvasElement, private readonly link: Link, private look: Look) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true, powerPreference: 'high-performance' });
    const r = this.renderer;
    r.shadowMap.enabled = true;
    r.shadowMap.type = THREE.PCFShadowMap;
    r.toneMapping = THREE.NeutralToneMapping;
    r.toneMappingExposure = 0.98;
    r.setScissorTest(true);
    this.ratio = Math.min(2, window.devicePixelRatio || 1);
    const maker = new THREE.PMREMGenerator(r);
    const environment = maker.fromScene(new RoomEnvironment(), 0.04).texture;
    maker.dispose();
    this.plates = [0, 1].map((side) => {
      const plate = new Plate(side, environment);
      plate.onEvent = (kind) => this.onEvent(side, kind);
      return plate;
    });
    this.show(look);
    link.onDay = (side) => this.plates[side].show(this.look, link.days[side]);
    this.last = performance.now();
    this.frame = requestAnimationFrame(this.draw);
  }

  show(look: Look) {
    this.look = look;
    this.plates.forEach((p, side) => p.show(look, this.link.days[side]));
  }

  /** @param sign How many pixels at the top of each view the money stands in. */
  resize(width: number, height: number, views: View[], sign: number) {
    this.views = views;
    this.sign = sign;
    this.renderer.setPixelRatio(this.ratio);
    this.renderer.setSize(width, height, false);
  }

  /** Walks around the plates. Both turn together, so that they stay easy to compare. */
  orbit(dx: number, dy: number) {
    this.turn = clamp(this.turn - dx * 0.006, -0.75, 1.1);
    this.tilt = clamp(this.tilt + dy * 0.004, 0.3, 1.05);
  }

  closer(by: number) {
    this.zoom = clamp(this.zoom * by, 1, 2.6);
  }

  /** Which plate and where on it a point of the canvas is. */
  under(x: number, y: number) {
    for (let side = 0; side < this.views.length; side++) {
      const v = this.views[side];
      if (x < v.x || y < v.y || x > v.x + v.width || y > v.y + v.height) continue;
      const at = this.plates[side].under(((x - v.x) / v.width) * 2 - 1, 1 - ((y - v.y) / v.height) * 2);
      return at ? { side, ...at } : null;
    }
    return null;
  }

  private aim(camera: THREE.PerspectiveCamera, view: View, now: number) {
    if (view.height < 1) return;
    camera.aspect = view.width / view.height;
    camera.updateProjectionMatrix();
    const sway = this.isStill ? 0 : Math.sin(now * 0.12) * 0.04;
    const way = new THREE.Vector3(Math.sin(this.turn + sway) * Math.cos(this.tilt), Math.sin(this.tilt), Math.cos(this.turn + sway) * Math.cos(this.tilt));
    const right = new THREE.Vector3(way.z, 0, -way.x).normalize();
    const up = new THREE.Vector3().crossVectors(way, right);
    // As near as it goes with all of it in the view, and in the middle of it
    const tan = Math.tan((camera.fov * Math.PI) / 360);
    const across = tan * camera.aspect;
    // The money stands in the strip at the top
    const above = tan * (1 - (2 * Math.min(this.sign, view.height * 0.3)) / view.height);
    let [left, wide, down, high] = [Infinity, Infinity, Infinity, Infinity];
    const seen = (this.look.premises === 'Lighthouse' ? [...BOUNDS, TOWER] : BOUNDS).map((b) => ({ x: b.dot(right), y: b.dot(up), z: b.dot(way) }));
    for (const p of seen) {
      left = Math.min(left, p.x / across - p.z);
      wide = Math.min(wide, -p.x / across - p.z);
      down = Math.min(down, p.y / tan - p.z);
      high = Math.min(high, -p.y / above - p.z);
    }
    const x = ((left - wide) / 2) * across;
    const y = (down - high) / (1 / tan + 1 / above);
    const far = Math.max(-(left + wide) / 2, y / tan - down) * 1.03;
    camera.position.set(0, 0, 0).addScaledVector(right, x).addScaledVector(up, y).addScaledVector(way, far / this.zoom);
    camera.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(right, up, way));
  }

  private readonly draw = (time: number) => {
    this.frame = requestAnimationFrame(this.draw);
    const dt = Math.min(0.1, (time - this.last) / 1000);
    this.last = time;
    if (dt <= 0 || document.hidden) return;
    this.rate += (1 / dt - this.rate) * 0.03;
    this.adapt(dt);
    const now = time / 1000;
    const minute = this.link.minute();
    WATER.value = this.isStill ? 0 : now;
    this.onMinute(minute);
    const height = this.canvas.clientHeight;
    const hands = [...this.link.freshHands().values()];
    this.renderer.setScissor(0, 0, this.canvas.clientWidth, height);
    this.renderer.clear();
    this.views.forEach((view, side) => {
      const day = this.link.days[side];
      const plate = this.plates[side];
      this.aim(plate.camera, view, now);
      const { dark } = plate.draw(day, minute, this.link.pace, now, dt, this.lifts[side], hands.filter((h) => h.side === side), this.isStill);
      GLOW.emissiveIntensity = 0.12 + dark * 2.4;
      const y = height - view.y - view.height;
      this.renderer.setViewport(view.x, y, view.width, view.height);
      this.renderer.setScissor(view.x, y, view.width, view.height);
      this.renderer.render(plate.scene, plate.camera);
    });
  };

  /** Draws fewer pixels on a device that can't keep up. */
  private adapt(dt: number) {
    this.slow = clamp(this.slow + (dt > 1 / 38 ? dt : -dt * 0.5), 0, 3);
    if (this.slow < 2 || this.ratio <= 1) return;
    this.ratio = Math.max(1, this.ratio - 0.35);
    this.slow = 0;
    this.renderer.setPixelRatio(this.ratio);
    this.renderer.setSize(this.canvas.clientWidth, this.canvas.clientHeight, false);
  }

  close() {
    cancelAnimationFrame(this.frame);
    this.link.onDay = () => undefined;
    this.plates.forEach((p) => p.close());
    this.renderer.dispose();
  }
}
