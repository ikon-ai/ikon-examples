import * as THREE from 'three';
import { colorOf, FLIGHT } from '../look';
import type { Pose } from '../link';
import type { Light } from './light';
import { GLOSS, Kit, LAMP, OWN, paintMaterial } from './paint';

const CREAM = '#F6EFDF';
const DARK = '#23283C';

/** A small rounded aeroplane that nobody ever built. The nose points to -z, and the wheels stand at y = 0. */
function shapeOf() {
  const kit = new Kit();
  const y = FLIGHT.legs;
  const line = [[0, -3.0], [0.36, -2.95], [0.6, -2.6], [0.7, -1.9], [0.72, -1.0], [0.7, 0], [0.58, 1.1], [0.38, 2.3], [0.2, 3.3], [0, 3.6]].map(([r, z]) => new THREE.Vector2(r, z));
  const body = new THREE.LatheGeometry(line, 28).rotateX(Math.PI / 2);
  kit.add(body, '#ffffff', { y, sx: 0.92, sy: 1.08 }, OWN);
  // The nose ring and the band behind the cabin
  kit.add(new THREE.TorusGeometry(0.5, 0.13, 10, 28), CREAM, { y, z: -2.82 }, GLOSS);
  kit.add(new THREE.CylinderGeometry(0.545, 0.51, 0.34, 28).rotateX(Math.PI / 2), CREAM, { y, z: 1.5, sx: 0.94, sy: 1.1 }, GLOSS);

  const wing = (span: number, chord: number, thick: number) => {
    const half = new THREE.Shape();
    half.moveTo(-chord * 0.42, 0);
    half.lineTo(-chord * 0.36, span * 0.8);
    half.quadraticCurveTo(-chord * 0.32, span, 0, span);
    half.quadraticCurveTo(chord * 0.42, span, chord * 0.46, span * 0.8);
    half.lineTo(chord * 0.58, 0);
    half.closePath();
    // Lies flat: along x is the span and along z the chord
    return new THREE.ExtrudeGeometry(half, { depth: thick, bevelEnabled: true, bevelThickness: thick * 0.45, bevelSize: thick * 0.7, bevelSegments: 3, curveSegments: 10 }).translate(0, 0, -thick / 2).rotateZ(-Math.PI / 2).rotateX(Math.PI / 2);
  };
  const main = wing(4.7, 1.5, 0.12);
  kit.add(main, CREAM, { y: y - 0.32, z: -0.75, rz: 0.085 }, GLOSS);
  kit.add(main, CREAM, { y: y - 0.32, z: -0.75, sx: -1, rz: -0.085 }, GLOSS);
  // The ends of the wings have the colour of the aeroplane
  const tip = new THREE.SphereGeometry(0.5, 18, 12);
  for (const s of [-1, 1]) kit.add(tip, '#ffffff', { x: s * 4.5, y: y + 0.07, z: -0.72, sx: 0.62, sy: 0.24, sz: 1.32, rz: s * 0.085 }, OWN);
  // Slanted stripes, as on an airmail letter
  for (const s of [-1, 1]) {
    for (let i = 0; i < 3; i++) {
      const x = 3.72 - i * 0.42;
      kit.add(new THREE.BoxGeometry(0.2, 0.24, 1.12), i === 1 ? '#2B3C8C' : '#ffffff', { x: s * x, y: y - 0.315 + x * 0.085, z: -0.69, rz: s * 0.085, ry: s * 0.28 }, i === 1 ? GLOSS : OWN);
    }
    // Struts from the body to the wings, and the pipes of the engine
    kit.add(new THREE.CylinderGeometry(0.035, 0.035, 1.5, 6), DARK, { x: s * 1.35, y: y - 0.62, z: -0.95, rz: -s * 1.2 });
    for (let i = 0; i < 3; i++) kit.add(new THREE.CylinderGeometry(0.055, 0.065, 0.34, 8), '#8C6A4A', { x: s * 0.66, y: y - 0.2, z: -2.3 + i * 0.26, rx: 1.1, rz: s * 0.5 }, GLOSS);
  }
  // The flaps show as a fine line
  for (const s of [-1, 1]) kit.add(new THREE.BoxGeometry(2.5, 0.17, 0.035), '#C9BFA9', { x: s * 2.05, y: y - 0.14, z: -0.18, rz: s * 0.085 });
  const tail = wing(1.75, 0.86, 0.07);
  for (const s of [-1, 1]) kit.add(tail, CREAM, { y: y + 0.12, z: 3.0, sx: s }, GLOSS);
  const fin = new THREE.Shape();
  fin.moveTo(-0.95, 0);
  fin.quadraticCurveTo(-0.2, 0.35, 0.05, 1.25);
  fin.quadraticCurveTo(0.2, 1.55, 0.55, 1.45);
  fin.lineTo(0.62, 0);
  kit.add(new THREE.ExtrudeGeometry(fin, { depth: 0.06, bevelEnabled: true, bevelThickness: 0.04, bevelSize: 0.05, bevelSegments: 2 }).translate(0, 0, -0.03).rotateY(-Math.PI / 2), '#ffffff', { y: y + 0.12, z: 2.95 }, OWN);

  kit.add(new THREE.SphereGeometry(0.62, 24, 14, 0, Math.PI * 2, 0, Math.PI / 2), '#86B6D6', { y: y + 0.42, z: -0.35, sx: 0.82, sy: 1.02, sz: 1.62 }, GLOSS);
  kit.add(new THREE.TorusGeometry(0.52, 0.035, 6, 24, Math.PI), CREAM, { y: y + 0.44, z: -0.62, sy: 1.14 }, GLOSS);
  // The legs and the wheels in their shoes
  for (const s of [-1, 1]) {
    kit.add(new THREE.CylinderGeometry(0.05, 0.07, 0.95, 8), CREAM, { x: s * 0.92, y: 0.72, z: -1.15, rz: s * 0.42 }, GLOSS);
    kit.add(new THREE.SphereGeometry(0.3, 14, 10), '#ffffff', { x: s * 1.1, y: 0.37, z: -1.1, sx: 0.52, sy: 0.72, sz: 1.5 }, OWN);
    kit.add(new THREE.CylinderGeometry(0.25, 0.25, 0.16, 16).rotateZ(Math.PI / 2), DARK, { x: s * 1.1, y: 0.25, z: -1.12 });
  }
  kit.add(new THREE.CylinderGeometry(0.12, 0.12, 0.09, 12).rotateZ(Math.PI / 2), DARK, { y: 0.9, z: 3.2 });
  kit.add(new THREE.SphereGeometry(0.24, 16, 12), CREAM, { y, z: -3.0, sz: 1.5 }, GLOSS);
  // Lights at the ends of the wings and the tail
  kit.add(new THREE.SphereGeometry(0.075, 8, 6), '#FF4A3D', { x: -4.95, y: y + 0.12, z: -0.8 }, LAMP);
  kit.add(new THREE.SphereGeometry(0.075, 8, 6), '#59E08C', { x: 4.95, y: y + 0.12, z: -0.8 }, LAMP);
  return kit.build();
}

interface Plane {
  group: THREE.Group;
  body: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  propeller: THREE.Object3D;
  shadow: THREE.Mesh;
  color: number;
}

/** All aeroplanes. */
export class Planes {
  readonly group = new THREE.Group();
  private readonly shape = shapeOf();
  private readonly blades = new Kit().add(new THREE.BoxGeometry(0.16, 2.1, 0.05), DARK, {}, GLOSS).build();
  private readonly disc = new THREE.CircleGeometry(1.06, 32);
  private readonly blur = new THREE.MeshBasicMaterial({ color: '#59607A', transparent: true, opacity: 0.16, depthWrite: false, side: THREE.DoubleSide });
  private readonly dark = new THREE.MeshBasicMaterial({ color: '#10162C', transparent: true, opacity: 0.34, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -4, polygonOffsetUnits: -8, map: blob() });
  private readonly spot = new THREE.PlaneGeometry(1, 1).rotateX(-Math.PI / 2);
  private readonly planes = new Map<number, Plane>();

  constructor(private readonly light: Light, private readonly ground: (x: number, z: number) => number) {}

  show(id: number, pose: Pose, color: number, now: number, dt: number) {
    let plane = this.planes.get(id);
    if (plane && plane.color !== color) {
      this.remove(id);
      plane = undefined;
    }
    if (!plane) {
      const body = new THREE.Mesh(this.shape, paintMaterial(this.light, colorOf(color)));
      const propeller = new THREE.Group();
      propeller.add(new THREE.Mesh(this.blades, body.material), new THREE.Mesh(this.disc, this.blur));
      propeller.position.set(0, FLIGHT.legs, -3.12);
      const group = new THREE.Group();
      group.add(body, propeller);
      const shadow = new THREE.Mesh(this.spot, this.dark);
      plane = { group, body, propeller, shadow, color };
      this.planes.set(id, plane);
      this.group.add(group, shadow);
    }
    const { group, propeller, shadow } = plane;
    group.position.set(pose.x, pose.y, pose.z);
    group.quaternion.copy(pose.turned);
    if (pose.flags & 4) group.rotateZ(Math.sin(now * 7) * 0.6);
    propeller.rotation.z -= dt * (4 + 34 * pose.throttle);

    // The shadow tells how high one is, so near the ground it is always there
    const sun = this.light.uniforms.uSun.value;
    const floor = this.ground(pose.x, pose.z);
    const up = pose.y - floor;
    const reach = Math.min(up / Math.max(sun.y, 0.35), 160);
    shadow.visible = up < 170;
    if (!shadow.visible) return;
    const [x, z] = [pose.x - sun.x * reach, pose.z - sun.z * reach];
    const grown = 1 + up / 60;
    shadow.position.set(x, this.ground(x, z) + 0.12, z);
    shadow.rotation.y = new THREE.Euler().setFromQuaternion(pose.turned, 'YXZ').y;
    shadow.scale.set(11 * grown, 1, 8 * grown);
  }

  keep(isHere: (id: number) => boolean) {
    for (const id of [...this.planes.keys()]) if (!isHere(id)) this.remove(id);
  }

  close() {
    this.keep(() => false);
    [this.shape, this.blades, this.disc, this.spot, this.blur, this.dark].forEach((t) => t.dispose());
    this.dark.map?.dispose();
  }

  private remove(id: number) {
    const plane = this.planes.get(id);
    if (!plane) return;
    this.group.remove(plane.group, plane.shadow);
    plane.body.material.dispose();
    this.planes.delete(id);
  }
}

/** A soft cross: wings and body. */
function blob() {
  const size = 64;
  const data = new Uint8Array(size * size * 4).fill(255);
  for (let j = 0; j < size; j++) {
    for (let i = 0; i < size; i++) {
      const x = (i / (size - 1)) * 2 - 1;
      const y = (j / (size - 1)) * 2 - 1;
      const wings = Math.exp(-(((y - 0.12) / 0.17) ** 4) - (x / 0.86) ** 8);
      const body = Math.exp(-((x / 0.1) ** 4) - (y / 0.84) ** 8);
      const tail = Math.exp(-(((y + 0.74) / 0.09) ** 4) - (x / 0.34) ** 8);
      data[(j * size + i) * 4 + 3] = 255 * Math.min(1, Math.max(wings, body, tail));
    }
  }
  const t = new THREE.DataTexture(data, size, size);
  t.magFilter = t.minFilter = THREE.LinearFilter;
  t.needsUpdate = true;
  return t;
}
