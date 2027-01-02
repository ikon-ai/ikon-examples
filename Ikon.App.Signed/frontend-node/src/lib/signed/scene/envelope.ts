import * as THREE from 'three';
import { PAGE } from '../card';
import { drawEnvelope } from '../paint/page';
import { HIGH } from './leaf';

const WIDE = 1.1;
const TALL = HIGH + 0.1;
const FLAP = 0.62;
const ease = (t: number) => t * t * (3 - 2 * t);
const part = (t: number, from: number, to: number) => ease(Math.min(1, Math.max(0, (t - from) / (to - from))));

/** How long it takes until the card lies on the table. */
export const UNWRAP_SECONDS = 4.6;

/** The envelope with the name on it. It turns over, opens, and the card comes out of it. */
export class Envelope {
  readonly group = new THREE.Group();
  private readonly body = new THREE.Group();
  private readonly flap = new THREE.Group();
  private readonly texture: THREE.CanvasTexture;
  private readonly ctx: CanvasRenderingContext2D;
  /** Seconds since it was opened, or -1. */
  time = -1;

  constructor() {
    const canvas = document.createElement('canvas');
    canvas.width = PAGE.width;
    canvas.height = PAGE.height;
    this.ctx = canvas.getContext('2d')!;
    this.texture = new THREE.CanvasTexture(canvas);
    this.texture.colorSpace = THREE.SRGBColorSpace;
    this.texture.anisotropy = 8;

    const paper = new THREE.MeshStandardMaterial({ color: '#FFF1DC', roughness: 0.9, side: THREE.DoubleSide });
    const lining = new THREE.MeshStandardMaterial({ color: '#E8552D', roughness: 0.85, side: THREE.DoubleSide });
    const add = (to: THREE.Group, shape: THREE.Shape, material: THREE.Material, y: number, isUp: boolean) => {
      const mesh = new THREE.Mesh(new THREE.ShapeGeometry(shape, 10), material);
      mesh.rotation.x = isUp ? -Math.PI / 2 : Math.PI / 2;
      mesh.position.y = y;
      mesh.castShadow = mesh.receiveShadow = true;
      to.add(mesh);
      return mesh;
    };
    const [w, h] = [WIDE / 2, TALL / 2];
    const sheet = new THREE.Shape([new THREE.Vector2(-w, -h), new THREE.Vector2(w, -h), new THREE.Vector2(w, h), new THREE.Vector2(-w, h)]);
    const pocket = new THREE.Shape([new THREE.Vector2(-w, -h), new THREE.Vector2(w, -h), new THREE.Vector2(w, h), new THREE.Vector2(0, h - 0.5), new THREE.Vector2(-w, h)]);

    // The side with the name looks up at first. The other side has the pocket and the flap
    const front = new THREE.Mesh(new THREE.PlaneGeometry(WIDE, TALL), new THREE.MeshStandardMaterial({ map: this.texture, roughness: 0.9 }));
    front.rotation.x = -Math.PI / 2;
    front.position.y = 0.014;
    front.castShadow = front.receiveShadow = true;
    this.body.add(front);
    add(this.body, sheet, lining, 0.012, true);
    const back = new THREE.Group();
    back.rotation.z = Math.PI;
    add(back, pocket, paper, 0.016, true);
    this.body.add(back);

    const tip = new THREE.Shape();
    tip.moveTo(-w, 0);
    tip.lineTo(w, 0);
    tip.quadraticCurveTo(w * 0.5, -FLAP * 0.62, 0.06, -FLAP);
    tip.quadraticCurveTo(0, -FLAP - 0.02, -0.06, -FLAP);
    tip.quadraticCurveTo(-w * 0.5, -FLAP * 0.62, -w, 0);
    add(this.flap, tip, paper, 0.002, true);
    add(this.flap, tip, lining, -0.001, true);
    const seal = new THREE.Mesh(new THREE.CylinderGeometry(0.082, 0.088, 0.016, 40), new THREE.MeshStandardMaterial({ color: '#D9A33A', metalness: 1, roughness: 0.3 }));
    seal.position.set(0, 0.01, FLAP - 0.05);
    seal.castShadow = true;
    this.flap.add(seal);
    this.flap.position.set(0, 0.02, -h);
    back.add(this.flap);
    this.group.add(this.body);
  }

  setName(name: string) {
    drawEnvelope(this.ctx, name);
    this.texture.needsUpdate = true;
  }

  get isOpen() {
    return this.time >= UNWRAP_SECONDS;
  }

  /** @returns Where the card is: how far out of the envelope, how high, and whether it can be seen. */
  update(dt: number) {
    if (this.time >= 0) this.time += dt;
    const t = Math.max(0, this.time);
    const flip = part(t, 0, 0.95);
    this.body.rotation.z = Math.PI * flip;
    this.body.position.y = Math.sin(Math.PI * flip) * 0.62 + 0.008 + flip * 0.03;
    this.flap.rotation.x = part(t, 1, 1.75) * -Math.PI * 0.96;
    const out = part(t, 1.7, 2.9);
    const away = part(t, 2.7, 3.7);
    this.group.position.z = away * 3.4 + out * 0.35;
    this.group.visible = away < 1;
    const land = part(t, 3.3, UNWRAP_SECONDS);
    return { z: -out * 1.25 + land * 1.25, y: 0.012 + part(t, 1.6, 2.4) * 0.05 * (1 - land), isVisible: t > 1.05 };
  }

  dispose() {
    this.texture.dispose();
  }
}
