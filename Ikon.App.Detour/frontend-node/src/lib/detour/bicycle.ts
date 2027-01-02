import * as THREE from 'three';
import { Kit } from './kit';
import { WHEEL } from './look';

const TIRE = '#2a2730';
const METAL = '#d9dde2';
const SKIN = '#e0a883';
const TROUSERS = '#33456b';
const SHOE = '#f4efe6';
const GOLDEN = '#e5b13a';
const SCARF = '#fff0c9';

// The bicycle rolls towards -z, so that a heading of 0 looks north
const REAR: [number, number] = [0.52, WHEEL];
const FRONT: [number, number] = [-0.56, WHEEL];
const PEDALS: [number, number] = [0.06, 0.3];
const SADDLE: [number, number] = [0.27, 0.94];
const HIP: [number, number] = [0.25, 1.02];
const THIGH = 0.45;
const SHIN = 0.47;
const CRANK = 0.17;

let wheelShape: THREE.BufferGeometry | null = null;
let legShapes: THREE.BufferGeometry[] | null = null;

function wheel() {
  if (wheelShape) return wheelShape;
  const k = new Kit();
  k.add(new THREE.TorusGeometry(WHEEL - 0.03, 0.03, 8, 30), TIRE, 0, 0, 0, [0, Math.PI / 2, 0]);
  k.add(new THREE.TorusGeometry(WHEEL - 0.065, 0.014, 6, 30), METAL, 0, 0, 0, [0, Math.PI / 2, 0]);
  k.add(new THREE.CylinderGeometry(0.03, 0.03, 0.11, 8), METAL, 0, 0, 0, [0, 0, Math.PI / 2]);
  for (let i = 0; i < 12; i++) {
    const a = (i / 12) * Math.PI * 2;
    k.bar(METAL, [i % 2 ? 0.03 : -0.03, 0, 0], [0, Math.cos(a) * (WHEEL - 0.06), Math.sin(a) * (WHEEL - 0.06)], 0.004, 3);
  }
  wheelShape = k.build();
  return wheelShape;
}

/** Each part hangs down from its joint, so that it can be turned to reach the next one. */
function leg() {
  legShapes ??= [
    new Kit().add(new THREE.CapsuleGeometry(0.074, THIGH - 0.06, 4, 8), TROUSERS, 0, -THIGH / 2, 0).build(),
    new Kit().add(new THREE.CapsuleGeometry(0.052, SHIN - 0.14, 4, 8), TROUSERS, 0, -SHIN / 2 + 0.03, 0).box(SHOE, 0.09, 0.075, 0.25, 0, -SHIN - 0.01, -0.05).build(),
  ];
  return legShapes;
}

/** A bicycle and its rider, whose legs follow the pedals. */
export class Cyclist {
  readonly group = new THREE.Group();
  private readonly tilt = new THREE.Group();
  private readonly body = new THREE.Group();
  private readonly wheels: THREE.Mesh[] = [];
  private readonly steering = new THREE.Group();
  private readonly crank = new THREE.Group();
  private readonly legs: { upper: THREE.Mesh; lower: THREE.Mesh; side: number }[] = [];
  private readonly scarf: THREE.Mesh;
  private readonly name: THREE.Sprite | null;
  private turned = 0;
  private rolled = 0;
  private squash = 0;

  constructor(private readonly material: THREE.Material, color: string, name: string | null) {
    const { tilt, body, steering, crank } = this;
    const dark = `#${new THREE.Color(color).multiplyScalar(0.55).getHexString()}`;
    const mesh = (g: THREE.BufferGeometry) => {
      const m = new THREE.Mesh(g, material);
      m.castShadow = true;
      return m;
    };

    const frame = new Kit();
    const tube = (a: [number, number], b: [number, number], thick = 0.021, x = 0) => frame.bar(color, [x, a[1], a[0]], [x, b[1], b[0]], thick, 7);
    const head: [number, number] = [-0.4, 0.86];
    tube(PEDALS, SADDLE, 0.022);
    tube(PEDALS, [-0.43, 0.7], 0.026);
    tube([0.2, 0.74], head, 0.022);
    for (const x of [-0.055, 0.055]) {
      tube(PEDALS, REAR, 0.012, x);
      tube([0.2, 0.76], REAR, 0.011, x);
    }
    frame.box(TIRE, 0.15, 0.06, 0.27, 0, SADDLE[1], SADDLE[0]).add(new THREE.CylinderGeometry(0.095, 0.095, 0.012, 16), METAL, 0.07, PEDALS[1], PEDALS[0], [0, 0, Math.PI / 2]);
    frame.add(new THREE.TorusGeometry(WHEEL + 0.03, 0.014, 5, 14, Math.PI * 0.85), METAL, 0, WHEEL, REAR[0], [0, Math.PI / 2, 0]).box('#ff5340', 0.05, 0.05, 0.03, 0, 0.62, 0.74);
    frame.box('#8d6a4a', 0.2, 0.02, 0.34, 0, 0.74, 0.56);
    tilt.add(mesh(frame.build()));

    steering.position.set(0, 0.86, -0.4);
    const fork = new Kit();
    for (const x of [-0.05, 0.05]) fork.bar(color, [x, 0, 0], [x, FRONT[1] - 0.86, FRONT[0] + 0.4], 0.014);
    fork.bar(color, [0, -0.1, 0], [0, 0.18, 0.05], 0.018).bar(METAL, [-0.27, 0.2, 0.12], [0.27, 0.2, 0.12], 0.013).bar(METAL, [0, 0.18, 0.05], [0, 0.2, 0.12], 0.014);
    for (const x of [-0.27, 0.27]) fork.bar(TIRE, [x, 0.2, 0.12], [x * 0.96, 0.19, 0.24], 0.018);
    fork.add(new THREE.SphereGeometry(0.035, 8, 6), GOLDEN, 0.13, 0.24, 0.1).add(new THREE.SphereGeometry(0.05, 10, 8), '#fff6d8', 0, 0.02, -0.09);
    // A basket with something from the market in it
    fork.box('#b98a55', 0.34, 0.2, 0.24, 0, 0.02, -0.25).box('#7a9b48', 0.24, 0.1, 0.13, 0, 0.18, -0.25).add(new THREE.SphereGeometry(0.06, 8, 6), '#f08a3c', -0.08, 0.25, -0.24).add(new THREE.SphereGeometry(0.06, 8, 6), '#f08a3c', 0.05, 0.26, -0.27);
    steering.add(mesh(fork.build()));

    for (const [z, y] of [REAR, FRONT]) {
      const w = mesh(wheel());
      if (z === FRONT[0]) {
        w.position.set(0, y - 0.86, z + 0.4);
        steering.add(w);
      } else {
        w.position.set(0, y, z);
        tilt.add(w);
      }
      this.wheels.push(w);
    }

    crank.position.set(0, PEDALS[1], PEDALS[0]);
    const arms = new Kit();
    for (const s of [-1, 1]) arms.bar(METAL, [s * 0.08, 0, 0], [s * 0.09, s * CRANK, 0], 0.012).box(TIRE, 0.09, 0.025, 0.09, s * 0.13, s * CRANK - 0.012, 0);
    crank.add(mesh(arms.build()));

    const torso = new Kit();
    torso.add(new THREE.CapsuleGeometry(0.155, 0.34, 6, 12), color, 0, 1.27, 0.07, [-0.42, 0, 0]).add(new THREE.SphereGeometry(0.16, 12, 8), TROUSERS, 0, 1.03, 0.22);
    torso.add(new THREE.SphereGeometry(0.115, 14, 12), SKIN, 0, 1.68, -0.1).add(new THREE.SphereGeometry(0.137, 16, 8, 0, Math.PI * 2, 0, Math.PI * 0.52), '#fbf6ec', 0, 1.7, -0.09, [-0.12, 0, 0]);
    torso.add(new THREE.TorusGeometry(0.128, 0.02, 6, 18), dark, 0, 1.695, -0.09, [Math.PI / 2 - 0.12, 0, 0]).add(new THREE.TorusGeometry(0.095, 0.045, 7, 14), dark, 0, 1.54, -0.05, [Math.PI / 2 - 0.3, 0, 0]);
    for (const s of [-1, 1]) {
      torso.bar(color, [s * 0.17, 1.45, -0.02], [s * 0.27, 1.22, -0.12], 0.052, 8).bar(color, [s * 0.27, 1.22, -0.12], [s * 0.26, 1.08, -0.22], 0.042, 8);
      torso.add(new THREE.SphereGeometry(0.05, 8, 6), SKIN, s * 0.26, 1.07, -0.24);
    }
    body.add(mesh(torso.build()));
    const cloth = new THREE.PlaneGeometry(0.13, 0.85, 2, 8).rotateX(Math.PI / 2).translate(0, 0, 0.42);
    this.scarf = new THREE.Mesh(cloth, new THREE.MeshStandardMaterial({ color: SCARF, side: THREE.DoubleSide, roughness: 0.9 }));
    this.scarf.position.set(0.05, 1.6, 0.07);
    body.add(this.scarf);

    for (const side of [-1, 1]) {
      const [upper, lower] = leg().map((g) => mesh(g));
      tilt.add(upper, lower);
      this.legs.push({ upper, lower, side });
    }

    tilt.add(steering, crank, body);
    this.group.add(tilt);
    this.name = name === null ? null : label(name, color);
    if (this.name) {
      this.name.position.y = 2.35;
      this.group.add(this.name);
    }
  }

  land(hard: number) {
    this.squash = Math.max(this.squash, hard * 0.16);
  }

  /** Shows the bicycle as it is now. Angles are radians, and alt is metres over the sea. */
  show(x: number, y: number, alt: number, p: { heading: number; steer: number; lean: number; pitch: number; speed: number; pedalling: boolean }, time: number, dt: number) {
    this.group.position.set(x, alt, -y);
    this.group.rotation.y = -p.heading;
    this.tilt.rotation.set(p.pitch, 0, -p.lean);
    this.rolled -= (p.speed * dt) / WHEEL;
    this.wheels.forEach((w) => (w.rotation.x = this.rolled));
    this.steering.rotation.y = -p.steer * 0.5 * Math.max(0.15, 1 - Math.abs(p.speed) / 14);
    if (p.pedalling) this.turned += (3.2 + p.speed * 0.5) * dt;
    this.crank.rotation.x = -this.turned;

    this.squash *= Math.exp(-dt * 7);
    const bob = (p.pedalling ? Math.sin(this.turned * 2) * 0.008 : 0) - this.squash;
    this.body.position.y = bob;
    this.body.rotation.z = p.pedalling ? Math.sin(this.turned) * 0.03 : 0;

    for (const { upper, lower, side } of this.legs) {
      const footY = PEDALS[1] + Math.cos(this.turned) * CRANK * side + 0.09;
      const footZ = PEDALS[0] - Math.sin(this.turned) * CRANK * side + 0.02;
      const hipY = HIP[1] + bob;
      const dy = footY - hipY;
      const dz = footZ - HIP[0];
      const far = Math.min(THIGH + SHIN - 0.002, Math.hypot(dy, dz));
      const down = Math.atan2(-dz, -dy);
      const bend = Math.acos((THIGH * THIGH + far * far - SHIN * SHIN) / (2 * THIGH * far));
      const thigh = down + bend;
      upper.position.set(side * 0.09, hipY, HIP[0]);
      upper.rotation.x = thigh;
      const kneeY = hipY - Math.cos(thigh) * THIGH;
      const kneeZ = HIP[0] - Math.sin(thigh) * THIGH;
      lower.position.set(side * 0.1, kneeY, kneeZ);
      lower.rotation.x = Math.atan2(-(footZ - kneeZ), -(footY - kneeY));
    }

    const cloth = this.scarf.geometry.getAttribute('position');
    const fast = Math.min(1, 0.45 + Math.abs(p.speed) / 14);
    for (let i = 0; i < cloth.count; i++) {
      const along = Math.floor(i / 3) / 8;
      const across = ((i % 3) - 1) * 0.065;
      const flutter = along * (0.35 + fast);
      // Turned a little on its side, so that it is seen from behind too
      cloth.setX(i, across * 0.75 + along * 0.1 + Math.sin(time * (5 + fast * 6) - along * 4) * 0.06 * flutter);
      cloth.setY(i, across * 0.65 - (1 - fast) * along * 0.42 + Math.sin(time * (7 + fast * 9) - along * 5) * 0.075 * flutter);
    }
    cloth.needsUpdate = true;
    this.scarf.geometry.computeVertexNormals();
  }

  drop() {
    this.group.traverse((o) => {
      if (o instanceof THREE.Mesh && o.geometry !== wheelShape && !legShapes?.includes(o.geometry as THREE.BufferGeometry)) (o.geometry as THREE.BufferGeometry).dispose();
      if (o instanceof THREE.Mesh && o.material !== this.material) (o.material as THREE.Material).dispose();
    });
    if (this.name) {
      this.name.material.map?.dispose();
      this.name.material.dispose();
    }
  }
}

/** A name on a round plate, which faces the camera. */
function label(text: string, color: string) {
  const canvas = document.createElement('canvas');
  const g = canvas.getContext('2d')!;
  const font = '600 44px Gabarito, sans-serif';
  g.font = font;
  canvas.width = Math.ceil(g.measureText(text).width) + 48;
  canvas.height = 68;
  g.font = font;
  g.fillStyle = color;
  g.beginPath();
  g.roundRect(0, 0, canvas.width, canvas.height, 34);
  g.fill();
  g.fillStyle = '#14304a';
  g.textAlign = 'center';
  g.textBaseline = 'middle';
  g.fillText(text, canvas.width / 2, 36);
  const map = new THREE.CanvasTexture(canvas);
  map.colorSpace = THREE.SRGBColorSpace;
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map, depthTest: false, fog: false, toneMapped: false, transparent: true }));
  sprite.scale.set((canvas.width / canvas.height) * 0.42, 0.42, 1);
  sprite.renderOrder = 5;
  return sprite;
}
