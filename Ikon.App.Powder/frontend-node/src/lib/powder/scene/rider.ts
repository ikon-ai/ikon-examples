import * as THREE from 'three';
import { riderColor, type Air } from '../colors';
import type { Slope } from '../rules/slope';

/** How a rider looks at one moment. */
export interface Moment {
  x: number;
  y: number;
  s: number;
  heading: number;
  edge: number;
  crouch: number;
  spun: number;
  v: number;
  /** 0 hanging, 0.5 straight out, 1 straight up. */
  armLeft: number;
  armRight: number;
  air: boolean;
  /** In a jump long enough to be seen from the side. */
  isBig: boolean;
  fallen: boolean;
}

const V = THREE.Vector3;
const UP = new V(0, 1, 0);
const SCARF = 9;
const LINK = 0.15;
const GHOST = 0.34;

/** A round, slightly tapered shape from 0 to 1 along y. folds: how many soft rings, as in a padded jacket. */
function limb(from: number, to: number, folds = 0): THREE.BufferGeometry {
  const points: THREE.Vector2[] = [];
  for (let i = 0; i <= 5; i++) points.push(new THREE.Vector2(Math.sin((i / 5) * 1.57) * from, -Math.cos((i / 5) * 1.57) * from));
  const steps = Math.max(3, folds * 6);
  for (let i = 1; i < steps; i++) {
    const t = i / steps;
    points.push(new THREE.Vector2(THREE.MathUtils.lerp(from, to, t) * (1 + (folds ? 0.055 * Math.cos(t * folds * 6.28) : 0)), t));
  }
  for (let i = 5; i >= 0; i--) points.push(new THREE.Vector2(Math.sin((i / 5) * 1.57) * to, 1 + Math.cos((i / 5) * 1.57) * to));
  return new THREE.LatheGeometry(points, 14);
}

function boardShape(): THREE.BufferGeometry {
  const shape = new THREE.BoxGeometry(0.29, 0.028, 1.62, 6, 1, 30);
  const place = shape.getAttribute('position');
  for (let i = 0; i < place.count; i++) {
    const t = Math.abs(place.getZ(i)) / 0.81;
    const tip = Math.max(0, (t - 0.72) / 0.28);
    place.setX(i, place.getX(i) * (0.9 + 0.1 * t * t) * Math.sqrt(Math.max(0.02, 1 - tip ** 2.6)));
    place.setY(i, place.getY(i) + tip * tip * 0.13 + 0.02);
  }
  shape.computeVertexNormals();
  return shape;
}

const SHAPES = {
  upperArm: limb(0.088, 0.075, 3),
  forearm: limb(0.074, 0.062, 2),
  glove: new THREE.SphereGeometry(0.078, 10, 8),
  thigh: limb(0.115, 0.09, 1),
  shin: limb(0.092, 0.098),
  boot: new THREE.CapsuleGeometry(0.078, 0.15, 4, 10).rotateX(Math.PI / 2).rotateY(Math.PI / 2),
  torso: limb(0.19, 0.2, 4),
  neck: limb(0.13, 0.1),
  hips: new THREE.SphereGeometry(0.185, 14, 10).scale(1, 0.8, 1),
  collar: new THREE.TorusGeometry(0.1, 0.05, 8, 16).rotateX(Math.PI / 2),
  helmet: new THREE.SphereGeometry(0.158, 20, 14).scale(1, 1, 1.12),
  face: new THREE.SphereGeometry(0.122, 14, 10),
  goggles: new THREE.SphereGeometry(0.163, 20, 10, Math.PI * 1.13, Math.PI * 0.74, Math.PI * 0.4, Math.PI * 0.2).scale(1, 1, 1.12),
  strap: new THREE.TorusGeometry(0.163, 0.014, 6, 24).rotateX(Math.PI / 2).scale(1, 1.6, 1.12),
  board: boardShape(),
};

type Joint = [from: THREE.Vector3, to: THREE.Vector3];

/** Finds the knee or the elbow between two points. */
function bend(from: THREE.Vector3, to: THREE.Vector3, long: number, towards: THREE.Vector3): THREE.Vector3 {
  const way = to.clone().sub(from);
  const far = Math.min(way.length(), long * 1.99);
  const out = Math.sqrt(Math.max(0, long * long - (far * far) / 4));
  const side = towards.clone().addScaledVector(way, -towards.dot(way) / Math.max(1e-6, way.lengthSq())).normalize();
  return from.clone().lerp(to, 0.5).addScaledVector(side, out);
}

/** A snowboarder: board, body and scarf, moved by a ride or by a person's own body. */
export class RiderFigure {
  readonly group = new THREE.Group();
  readonly scarf: THREE.Mesh;
  private readonly tilt = new THREE.Group();
  private readonly body = new THREE.Group();
  private readonly parts: Record<string, THREE.Mesh> = {};
  private readonly materials: THREE.Material[] = [];
  private readonly links = Array.from({ length: SCARF }, () => ({ at: new V(), before: new V() }));
  private readonly up = new V(0, 1, 0);
  private fell = 0;
  private hasScarf = false;
  private label: THREE.Sprite | null = null;

  constructor(private readonly air: Air, color: number, readonly isGhost: boolean, name = '') {
    const main = new THREE.Color(riderColor(color));
    const cloth = (c: THREE.ColorRepresentation, roughness = 0.8, metalness = 0) => {
      const m = air.into(new THREE.MeshStandardMaterial({ color: c, roughness, metalness, transparent: isGhost, opacity: isGhost ? GHOST : 1, side: THREE.DoubleSide }), (shader) => {
        // The low sun draws a bright line around the rider
        shader.fragmentShader = shader.fragmentShader.replace('#include <opaque_fragment>', `
          float rim = pow(1.0 - abs(dot(normal, normalize(-vAir))), 3.0);
          outgoingLight += (uSunColor * 0.75 + uShade * 0.2) * rim;
          #include <opaque_fragment>`);
      });
      this.materials.push(m);
      return m;
    };
    const jacket = cloth(main);
    const pants = cloth('#2a3052');
    const dark = cloth('#1c2038', 0.6);
    const white = cloth('#f7f4f2', 0.45);
    const visor = cloth('#ff9d5c', 0.12, 0.75);
    const skin = cloth('#c98d6b');
    const deck = cloth(main.clone().offsetHSL(0.52, 0, 0.08), 0.35);
    const add = (name: keyof typeof SHAPES | string, shape: THREE.BufferGeometry, material: THREE.Material, parent: THREE.Object3D = this.body) => {
      const mesh = new THREE.Mesh(shape, material);
      mesh.castShadow = !isGhost;
      mesh.receiveShadow = !isGhost;
      this.parts[name] = mesh;
      parent.add(mesh);
      return mesh;
    };
    add('board', SHAPES.board, deck, this.tilt);
    const stripe = add('stripe', new THREE.BoxGeometry(0.05, 0.004, 0.94), white, this.tilt);
    stripe.position.y = 0.038;
    for (const side of ['Left', 'Right']) {
      add(`upperArm${side}`, SHAPES.upperArm, jacket);
      add(`forearm${side}`, SHAPES.forearm, jacket);
      add(`glove${side}`, SHAPES.glove, dark);
      add(`thigh${side}`, SHAPES.thigh, pants);
      add(`shin${side}`, SHAPES.shin, pants);
      add(`boot${side}`, SHAPES.boot, dark, this.tilt);
    }
    add('torso', SHAPES.torso, jacket);
    add('neck', SHAPES.neck, jacket);
    add('hips', SHAPES.hips, pants);
    const head = new THREE.Group();
    head.name = 'head';
    this.body.add(head);
    add('collar', SHAPES.collar, jacket, head).position.y = -0.15;
    add('face', SHAPES.face, skin, head).position.set(0, -0.035, -0.045);
    add('helmet', SHAPES.helmet, white, head).position.y = 0.03;
    add('goggles', SHAPES.goggles, visor, head).position.y = 0.012;
    add('strap', SHAPES.strap, dark, head).position.y = 0.02;
    this.tilt.add(this.body);
    this.group.add(this.tilt);
    this.group.scale.setScalar(1.12);

    const scarf = new THREE.BufferGeometry();
    scarf.setAttribute('position', new THREE.BufferAttribute(new Float32Array(SCARF * 2 * 3), 3).setUsage(THREE.DynamicDrawUsage));
    scarf.setAttribute('normal', new THREE.BufferAttribute(new Float32Array(SCARF * 2 * 3).fill(0.577), 3));
    scarf.setIndex(Array.from({ length: SCARF - 1 }, (_, i) => [i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 2, i * 2 + 1, i * 2 + 3]).flat());
    this.scarf = new THREE.Mesh(scarf, cloth(main.clone().lerp(new THREE.Color('#ffffff'), 0.35)));
    this.scarf.frustumCulled = false;
    this.scarf.castShadow = !isGhost;
    if (name) this.label = this.sign(name, riderColor(color));
  }

  show(m: Moment, slope: Slope, dt: number) {
    const e = 0.8;
    const ahead = new V(Math.sin(m.heading), 0, -Math.cos(m.heading));
    const normal = new V(slope.ground(m.x - e, m.s) - slope.ground(m.x + e, m.s), 2 * e, slope.ground(m.x, m.s + e) - slope.ground(m.x, m.s - e)).normalize();
    if (m.air) normal.lerp(UP, 0.45).normalize();
    this.up.lerp(normal, 1 - Math.exp(-dt * (m.air ? 4 : 16))).normalize();
    const right = ahead.clone().cross(this.up).normalize();
    const forward = this.up.clone().cross(right).normalize();
    this.group.matrix.makeBasis(right, this.up, forward.clone().negate());
    this.group.quaternion.setFromRotationMatrix(this.group.matrix);
    this.group.rotateY(-m.spun);
    this.group.position.set(m.x, m.y, -m.s);

    this.fell = THREE.MathUtils.clamp(this.fell + (m.fallen ? dt * 5 : -dt * 3), 0, 1);
    const fast = THREE.MathUtils.clamp(m.v / 18, 0.35, 1);
    const roll = m.air ? m.edge * 0.25 : m.edge * 0.82 * fast;
    this.tilt.rotation.set(this.fell * 0.25, 0, -roll - this.fell * 1.25);
    this.tilt.position.y = this.fell * 0.16;
    this.bodyFor(m, roll);
    this.waveScarf(m, dt);
    this.label?.position.set(m.x, m.y + 2.7, -m.s);
  }

  /** Only for ghosts: 0 is not seen, 1 is as clear as a ghost gets. */
  fade(seen: number) {
    this.materials.forEach((m) => (m.opacity = GHOST * seen));
    this.group.visible = this.scarf.visible = seen > 0.02;
    if (this.label) this.label.material.opacity = 0.7 * seen;
  }

  close() {
    this.materials.forEach((m) => m.dispose());
    this.scarf.geometry.dispose();
    this.parts.stripe.geometry.dispose();
    this.label?.material.map?.dispose();
    this.label?.material.dispose();
  }

  addTo(scene: THREE.Scene) {
    scene.add(this.group, this.scarf);
    if (this.label) scene.add(this.label);
  }

  removeFrom(scene: THREE.Scene) {
    scene.remove(this.group, this.scarf);
    if (this.label) scene.remove(this.label);
  }

  // Forward is -z and the rider stands sideways, facing +x with the left foot in front
  private bodyFor(m: Moment, roll: number) {
    const crouch = m.air ? Math.max(m.crouch, 0.55) : m.crouch;
    const hipHeight = 0.9 - crouch * 0.4;
    // Hips go to the inside of the turn and the chest stays above the board
    const hips = new V(-0.05 - crouch * 0.1 + (roll > 0 ? 0.1 : -0.04) * Math.abs(roll), hipHeight, 0.02);
    const chestTilt = 0.18 + crouch * 0.5;
    const spine = new V(Math.sin(chestTilt) + roll * -0.32, Math.cos(chestTilt), -0.14).normalize();
    const chest = hips.clone().addScaledVector(spine, 0.42);
    const open = 0.55;
    const shoulderLine = new V(-Math.sin(open), 0, -Math.cos(open)).addScaledVector(spine, -0.05).normalize();
    this.stretch('torso', [hips.clone().addScaledVector(spine, 0.06), chest]);
    this.parts.hips.position.copy(hips);

    for (const [side, sign, raise] of [['Left', 1, m.armLeft], ['Right', -1, m.armRight]] as const) {
      const shoulder = chest.clone().addScaledVector(shoulderLine, sign * 0.19).addScaledVector(spine, 0.05);
      const angle = raise * Math.PI;
      const reach = shoulderLine.clone().multiplyScalar(sign * Math.sin(angle)).addScaledVector(UP, -Math.cos(angle)).add(new V(0.22 * (1 - Math.abs(Math.cos(angle)) * 0.4), 0, 0)).normalize();
      const hand = shoulder.clone().addScaledVector(reach, 0.53 - 0.06 * Math.abs(Math.cos(angle)));
      const elbow = bend(shoulder, hand, 0.285, new V(-0.35, -0.7, 0.1 * sign));
      this.stretch(`upperArm${side}`, [shoulder, elbow]);
      this.stretch(`forearm${side}`, [elbow, hand]);
      this.parts[`glove${side}`].position.copy(hand).addScaledVector(reach, 0.05);

      const foot = new V(0, 0.2, -sign * 0.27);
      const hip = hips.clone().add(new V(0, -0.04, -sign * 0.1));
      const knee = bend(hip, foot, 0.41, new V(1, 0.1, -sign * 0.55));
      this.stretch(`thigh${side}`, [hip, knee]);
      this.stretch(`shin${side}`, [knee, foot]);
      const boot = this.parts[`boot${side}`];
      boot.position.set(0.02, 0.11, -sign * 0.27);
      boot.rotation.y = sign * 0.22;
    }

    const head = this.body.getObjectByName('head')!;
    head.position.copy(chest).addScaledVector(spine, 0.29).add(new V(0.01, 0.02, -0.02));
    this.stretch('neck', [chest, chest.clone().lerp(head.position, 0.5)]);
    head.rotation.set(-0.1, -0.12 - roll * 0.3, roll * 0.55);
  }

  private stretch(name: string, [from, to]: Joint) {
    const mesh = this.parts[name];
    const way = to.clone().sub(from);
    const long = way.length();
    mesh.position.copy(from);
    mesh.scale.set(1, long, 1);
    mesh.quaternion.setFromUnitVectors(UP, way.divideScalar(long));
  }

  private waveScarf(m: Moment, dt: number) {
    this.group.updateMatrixWorld(true);
    const neck = this.body.getObjectByName('head')!.localToWorld(new V(0, -0.15, 0.1));
    if (!this.hasScarf || this.links[0].at.distanceTo(neck) > 6) {
      this.links.forEach((l, i) => {
        l.at.copy(neck).add(new V(0, 0, i * LINK));
        l.before.copy(l.at);
      });
      this.hasScarf = true;
    }
    const step = Math.min(dt, 1 / 30);
    const time = this.air.uniforms.uTime.value;
    for (let i = 1; i < SCARF; i++) {
      const l = this.links[i];
      const now = l.at.clone();
      const flutter = Math.sin(time * 21 - i * 1.1) * 0.0011 * m.v;
      l.at.add(l.at.clone().sub(l.before).multiplyScalar(0.86)).add(new V(flutter * Math.cos(m.heading), -5 * step * step + flutter * 0.5, flutter * Math.sin(m.heading)));
      l.before.copy(now);
    }
    this.links[0].at.copy(neck);
    for (let round = 0; round < 3; round++) {
      for (let i = 1; i < SCARF; i++) {
        const way = this.links[i].at.clone().sub(this.links[i - 1].at);
        this.links[i].at.copy(this.links[i - 1].at).addScaledVector(way, LINK / Math.max(0.001, way.length()));
      }
    }
    const place = this.scarf.geometry.getAttribute('position') as THREE.BufferAttribute;
    for (let i = 0; i < SCARF; i++) {
      const next = this.links[Math.min(SCARF - 1, i + 1)].at.clone().sub(this.links[Math.max(0, i - 1)].at);
      const wide = next.cross(UP).normalize().multiplyScalar(0.07).add(new V(0, 0.05, 0));
      place.setXYZ(i * 2, this.links[i].at.x + wide.x, this.links[i].at.y + wide.y, this.links[i].at.z + wide.z);
      place.setXYZ(i * 2 + 1, this.links[i].at.x - wide.x, this.links[i].at.y - wide.y, this.links[i].at.z - wide.z);
    }
    place.needsUpdate = true;
    this.scarf.geometry.computeVertexNormals();
  }

  private sign(name: string, color: string): THREE.Sprite {
    const canvas = document.createElement('canvas');
    canvas.width = 512;
    canvas.height = 96;
    const pen = canvas.getContext('2d')!;
    pen.font = '600 52px Kanit, sans-serif';
    const wide = Math.min(490, pen.measureText(name).width + 56);
    pen.fillStyle = color;
    pen.beginPath();
    pen.roundRect((512 - wide) / 2, 8, wide, 78, 39);
    pen.fill();
    pen.fillStyle = '#ffffff';
    pen.textAlign = 'center';
    pen.textBaseline = 'middle';
    pen.fillText(name, 256, 50, 440);
    const map = new THREE.CanvasTexture(canvas);
    map.colorSpace = THREE.SRGBColorSpace;
    const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map, transparent: true, opacity: this.isGhost ? 0.6 : 0.95, depthWrite: false, sizeAttenuation: false }));
    sprite.scale.set(0.24, 0.045, 1);
    sprite.renderOrder = 8;
    return sprite;
  }
}
