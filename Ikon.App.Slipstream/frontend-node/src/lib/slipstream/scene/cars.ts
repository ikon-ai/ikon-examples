import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';
import { CAR_COLORS, isLight, type SeatInfo } from '../track';

/** What the picture needs to know of a car. */
export interface CarLook {
  x: number;
  y: number;
  z: number;
  /** The way the nose points, and the lean of the road under it. */
  heading: number;
  nose: number;
  bank: number;
  steer: number;
  speed: number;
  slide: number;
  draft: number;
  hurt: number;
  spin: number;
  boost: number;
  isBoosting: boolean;
  isBraking: boolean;
  isAir: boolean;
}

const NOTHING = new THREE.Matrix4().makeScale(0, 0, 0);
const WHEEL = 0.36;
const WHEELS = [
  [-0.84, 1.36],
  [0.84, 1.36],
  [-0.86, -1.28],
  [0.86, -1.28],
];

/** The eight cars. Every part of them is drawn for all cars at once. */
export class Cars {
  readonly group = new THREE.Group();
  /** The names above the cars, by seat. */
  readonly names: THREE.Sprite[];
  private readonly body: THREE.InstancedMesh;
  private readonly trim: THREE.InstancedMesh;
  private readonly glass: THREE.InstancedMesh;
  private readonly wheels: THREE.InstancedMesh;
  private readonly lamps: THREE.InstancedMesh;
  private readonly rear: THREE.InstancedMesh;
  private readonly flames: THREE.InstancedMesh;
  private readonly shade: THREE.InstancedMesh;
  private readonly plates: THREE.Mesh[];
  private readonly rolled = new Float32Array(8);
  private readonly lean = Array.from({ length: 8 }, () => ({ roll: 0, pitch: 0, speed: 0 }));
  private readonly parts: THREE.Mesh[];
  /** Where the bodies, their shade and the wheels are in this frame, and the cars that this view leaves out. */
  private readonly places = Array.from({ length: 8 }, () => new THREE.Matrix4());
  private readonly grounds = Array.from({ length: 8 }, () => new THREE.Matrix4());
  private readonly turned = Array.from({ length: 32 }, () => new THREE.Matrix4());
  private readonly left = new Set<number>();

  constructor(count: number) {
    const paint = new THREE.MeshPhysicalMaterial({ roughness: 0.32, metalness: 0.12, clearcoat: 1, clearcoatRoughness: 0.06, envMapIntensity: 1.15 });
    const dark = new THREE.MeshStandardMaterial({ color: '#15181C', roughness: 0.55, metalness: 0.3 });
    const glass = new THREE.MeshPhysicalMaterial({ color: '#0C1418', roughness: 0.06, metalness: 0.2, clearcoat: 1, envMapIntensity: 1.4 });
    const wheel = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.5, metalness: 0.35 });
    const make = (shape: THREE.BufferGeometry, material: THREE.Material, many = count) => {
      const mesh = new THREE.InstancedMesh(shape, material, many);
      mesh.frustumCulled = false;
      this.group.add(mesh);
      return mesh;
    };
    this.body = make(bodyShape(), paint);
    this.trim = make(trimShape(), dark);
    this.glass = make(cabinShape(), glass);
    this.wheels = make(wheelShape(), wheel, count * 4);
    this.lamps = make(lampShape(2.02, 0.5, 0.36, 0.1), new THREE.MeshBasicMaterial({ color: new THREE.Color(3.2, 3, 2.5) }));
    this.rear = make(lampShape(-2.21, 0.6, 0.34, 0.055), new THREE.MeshBasicMaterial());
    this.flames = make(flameShape(), new THREE.MeshBasicMaterial({ transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, vertexColors: true }));
    this.shade = make(new THREE.PlaneGeometry(2.7, 5).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ map: shadeTexture(), transparent: true, depthWrite: false, color: '#000000', polygonOffset: true, polygonOffsetFactor: -2 }));
    this.shade.renderOrder = 1;
    for (const mesh of [this.body, this.trim, this.glass, this.wheels]) mesh.castShadow = true;
    this.parts = [this.body, this.trim, this.glass, this.wheels, this.lamps, this.rear, this.flames, this.shade];

    const plate = plateShape();
    this.plates = Array.from({ length: count }, (_, seat) => {
      this.body.setColorAt(seat, new THREE.Color(CAR_COLORS[seat]));
      const mesh = new THREE.Mesh(plate, new THREE.MeshStandardMaterial({ map: numberTexture(seat), transparent: true, roughness: 0.45, polygonOffset: true, polygonOffsetFactor: -1 }));
      mesh.matrixAutoUpdate = false;
      mesh.frustumCulled = false;
      this.group.add(mesh);
      return mesh;
    });
    this.names = Array.from({ length: count }, () => {
      const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ transparent: true, depthWrite: false, sizeAttenuation: false, toneMapped: false }));
      sprite.center.set(0.5, 0);
      this.group.add(sprite);
      return sprite;
    });
  }

  call(seats: SeatInfo[]) {
    this.names.forEach((sprite, i) => {
      const seat = seats[i];
      if (!seat || sprite.userData.name === seat.name) return;
      sprite.userData.name = seat.name;
      sprite.material.map?.dispose();
      const { texture, wide } = nameTexture(seat.name, i, seat.driver !== 'computer');
      sprite.material.map = texture;
      sprite.material.needsUpdate = true;
      sprite.userData.wide = wide;
    });
  }

  show(cars: CarLook[], dt: number, isNight: boolean) {
    const at = new THREE.Matrix4();
    const own = new THREE.Matrix4();
    const turn = new THREE.Quaternion();
    const euler = new THREE.Euler(0, 0, 0, 'YXZ');
    const one = new THREE.Vector3(1, 1, 1);
    this.left.clear();
    cars.forEach((car, seat) => {
      // The body leans out of a turn, dives when braking and squats when boosting
      const lean = this.lean[seat];
      const push = dt > 0 ? THREE.MathUtils.clamp((car.speed - lean.speed) / Math.max(dt, 0.008), -40, 30) : 0;
      lean.speed = car.speed;
      lean.roll += (THREE.MathUtils.clamp(car.steer * car.speed * 0.0016, -0.09, 0.09) - lean.roll) * Math.min(1, dt * 7);
      lean.pitch += (THREE.MathUtils.clamp(-push * 0.0014, -0.035, 0.05) - lean.pitch) * Math.min(1, dt * 6);
      const shake = car.isAir ? 0 : Math.sin(performance.now() * 0.06 + seat) * 0.004 * Math.min(1, car.speed / 40);
      turn.setFromEuler(euler.set(-car.nose, car.heading, car.bank));
      at.compose(new THREE.Vector3(car.x, car.y, car.z), turn, one);
      own.copy(at).multiply(new THREE.Matrix4().compose(new THREE.Vector3(0, shake, 0), new THREE.Quaternion().setFromEuler(new THREE.Euler(lean.pitch, 0, lean.roll)), one));
      for (const mesh of [this.body, this.trim, this.glass, this.lamps, this.rear]) mesh.setMatrixAt(seat, own);
      this.places[seat].copy(own);
      this.plates[seat].matrix.copy(own);
      this.plates[seat].visible = true;
      this.shade.setMatrixAt(seat, this.grounds[seat].copy(at).multiply(new THREE.Matrix4().makeTranslation(0, 0.03, 0)));

      this.rolled[seat] = (this.rolled[seat] + (car.speed / WHEEL) * dt) % (Math.PI * 2);
      WHEELS.forEach(([x, z], k) => {
        const wheel = new THREE.Matrix4().makeTranslation(x, WHEEL, z);
        if (z > 0) wheel.multiply(new THREE.Matrix4().makeRotationY(-car.steer * 0.42 + car.slide * car.steer * 0.7));
        this.wheels.setMatrixAt(seat * 4 + k, this.turned[seat * 4 + k].copy(at).multiply(wheel).multiply(new THREE.Matrix4().makeRotationX(this.rolled[seat])).multiply(new THREE.Matrix4().makeScale(x < 0 ? 1 : -1, 1, x < 0 ? 1 : -1)));
      });

      const loud = car.isBraking ? 5 : isNight ? 1.3 : 0.55;
      this.rear.setColorAt(seat, new THREE.Color(loud, loud * 0.06, loud * 0.04));
      const flame = car.isBoosting ? 0.85 + 0.35 * Math.random() : 0;
      this.flames.setMatrixAt(seat, own.clone().multiply(new THREE.Matrix4().makeTranslation(0, 0.4, -2.2)).multiply(new THREE.Matrix4().makeScale(flame, flame, flame * 1.2)));

      const name = this.names[seat];
      name.position.set(car.x, car.y + 1.7, car.z);
    });
    for (const mesh of this.parts as THREE.InstancedMesh[]) {
      mesh.instanceMatrix.needsUpdate = true;
      if (mesh.instanceColor) mesh.instanceColor.needsUpdate = true;
    }
  }

  /** Names of cars nearby help, and names of far ones are clutter. mine: the car this view follows. */
  label(camera: THREE.PerspectiveCamera, mine: number, size: number) {
    const eye = camera.position;
    // A lens from far away must not make the names bigger
    const zoom = Math.min(1, Math.tan(THREE.MathUtils.degToRad(camera.fov / 2)) / Math.tan(THREE.MathUtils.degToRad(32))) ** 0.45;
    this.names.forEach((sprite, seat) => {
      const far = sprite.position.distanceTo(eye);
      sprite.visible = seat !== mine && far < 60 && far > 5;
      const tall = size * zoom * THREE.MathUtils.clamp(1.25 - far / 130, 0.6, 1);
      sprite.scale.set(tall * ((sprite.userData.wide as number) ?? 3), tall, 1);
      sprite.material.opacity = THREE.MathUtils.smoothstep(60 - far, 0, 20);
    });
  }

  /** Leaves out a car that is so close that it would fill the picture. */
  clear(eye: THREE.Vector3, mine: number) {
    const place = new THREE.Vector3();
    this.places.forEach((matrix, seat) => {
      const isIn = seat !== mine && place.setFromMatrixPosition(matrix).distanceTo(eye) < 4.4;
      if (isIn === this.left.has(seat)) return;
      if (isIn) this.left.add(seat);
      else this.left.delete(seat);
      for (const mesh of [this.body, this.trim, this.glass, this.lamps, this.rear]) {
        mesh.setMatrixAt(seat, isIn ? NOTHING : matrix);
        mesh.instanceMatrix.needsUpdate = true;
      }
      this.shade.setMatrixAt(seat, isIn ? NOTHING : this.grounds[seat]);
      this.shade.instanceMatrix.needsUpdate = true;
      for (let k = seat * 4; k < seat * 4 + 4; k++) {
        this.wheels.setMatrixAt(k, isIn ? NOTHING : this.turned[k]);
        this.wheels.instanceMatrix.needsUpdate = true;
      }
      this.plates[seat].visible = !isIn;
    });
  }

  close() {
    for (const mesh of [...this.parts, ...this.plates]) {
      mesh.geometry.dispose();
      const material = mesh.material as THREE.MeshStandardMaterial;
      material.map?.dispose();
      material.dispose();
    }
    this.names.forEach((s) => {
      s.material.map?.dispose();
      s.material.dispose();
    });
  }
}

// ---- The shape of the car, a design of its own ----

/** A skin over ribs. A rib is [z, half the width, bottom, middle, top, how much narrower the top is]. */
function skin(ribs: number[][], round: number): THREE.BufferGeometry {
  const spokes = 28;
  const place: number[] = [];
  const index: number[] = [];
  ribs.forEach(([z, wide, bottom, middle, top, tuck]) => {
    for (let k = 0; k <= spokes; k++) {
      const a = (k / spokes) * Math.PI * 2;
      const c = Math.cos(a);
      const s = Math.sin(a);
      // A box with round corners
      const x = Math.sign(c) * Math.abs(c) ** round;
      const y = Math.sign(s) * Math.abs(s) ** round;
      const up = y > 0 ? middle + (top - middle) * y : middle + (middle - bottom) * y;
      place.push(x * wide * (1 - tuck * Math.max(0, y)), up, z);
    }
  });
  for (let r = 0; r < ribs.length - 1; r++) {
    for (let k = 0; k < spokes; k++) {
      const i = r * (spokes + 1) + k;
      index.push(i, i + 1, i + spokes + 1, i + 1, i + spokes + 2, i + spokes + 1);
    }
  }
  // Closed at the nose and the tail
  for (const [r, isEnd] of [[0, false], [ribs.length - 1, true]] as const) {
    const middle = place.length / 3;
    place.push(0, ribs[r][3], ribs[r][0]);
    for (let k = 0; k < spokes; k++) {
      const i = r * (spokes + 1) + k;
      index.push(...(isEnd ? [middle, i, i + 1] : [middle, i + 1, i]));
    }
  }
  const shape = new THREE.BufferGeometry();
  shape.setAttribute('position', new THREE.Float32BufferAttribute(place, 3));
  shape.setIndex(index);
  shape.computeVertexNormals();
  return shape;
}

const bare = (shape: THREE.BufferGeometry) => {
  const plain = shape.index ? shape.toNonIndexed() : shape;
  plain.deleteAttribute('uv');
  return plain;
};

function bodyShape(): THREE.BufferGeometry {
  const hull = skin(
    [
      [-2.2, 0.72, 0.42, 0.62, 0.78, 0.1],
      [-2.12, 0.86, 0.32, 0.62, 0.9, 0.1],
      [-1.75, 0.95, 0.24, 0.58, 0.96, 0.16],
      [-1.28, 0.99, 0.2, 0.56, 0.95, 0.2],
      [-0.7, 0.9, 0.18, 0.52, 0.86, 0.14],
      [0, 0.86, 0.17, 0.5, 0.8, 0.1],
      [0.7, 0.89, 0.17, 0.48, 0.76, 0.14],
      [1.3, 0.96, 0.18, 0.46, 0.76, 0.24],
      [1.72, 0.92, 0.2, 0.42, 0.64, 0.3],
      [2.05, 0.8, 0.22, 0.38, 0.5, 0.3],
      [2.2, 0.62, 0.26, 0.36, 0.43, 0.2],
    ],
    0.52,
  );
  // Fins from the roof to the tail, the mark of this car
  const fins = [-1, 1].map((side) => skin([[-2.18, 0.045, 0.7, 0.95, 1.2, 0], [-1.7, 0.06, 0.7, 0.98, 1.24, 0], [-0.95, 0.05, 0.7, 0.95, 1.14, 0]], 0.6).translate(side * 0.66, 0, 0));
  const roof = skin([[-1.0, 0.44, 1.1, 1.13, 1.16, 0.1], [-0.5, 0.54, 1.18, 1.22, 1.27, 0.1], [0.1, 0.5, 1.17, 1.2, 1.24, 0.1]], 0.6);
  const deck = skin([[-2.0, 0.5, 0.75, 0.88, 0.97, 0.1], [-1.5, 0.52, 0.75, 0.92, 1.07, 0.15], [-0.95, 0.54, 0.75, 0.95, 1.17, 0.2]], 0.7);
  return mergeGeometries([hull, ...fins, roof, deck].map(bare));
}

function cabinShape(): THREE.BufferGeometry {
  return skin(
    [
      [-1.15, 0.3, 0.8, 0.88, 0.98, 0.1],
      [-0.85, 0.6, 0.7, 0.86, 1.13, 0.22],
      [-0.4, 0.7, 0.7, 0.84, 1.23, 0.26],
      [0.2, 0.7, 0.66, 0.8, 1.19, 0.28],
      [0.72, 0.64, 0.62, 0.74, 0.98, 0.26],
      [1.12, 0.5, 0.6, 0.68, 0.76, 0.1],
    ],
    0.62,
  );
}

function trimShape(): THREE.BufferGeometry {
  const box = (w: number, h: number, d: number, x: number, y: number, z: number) => new THREE.BoxGeometry(w, h, d).translate(x, y, z);
  const pieces: THREE.BufferGeometry[] = [
    // Splitter, sills and diffuser
    box(1.72, 0.05, 0.5, 0, 0.17, 2.02),
    box(0.1, 0.12, 2.1, -0.9, 0.22, 0.02),
    box(0.1, 0.12, 2.1, 0.9, 0.22, 0.02),
    box(1.3, 0.16, 0.3, 0, 0.27, -2.1),
    ...[-0.4, -0.13, 0.13, 0.4].map((x) => box(0.025, 0.13, 0.3, x, 0.24, -2.16)),
    // Wing
    box(1.72, 0.045, 0.34, 0, 1.27, -2.08),
    box(1.42, 0.13, 0.05, 0, 0.72, -2.2),
    // Vents on the nose
    box(0.34, 0.03, 0.34, -0.36, 0.705, 1.46),
    box(0.34, 0.03, 0.34, 0.36, 0.705, 1.46),
  ];
  for (const x of [-0.22, 0.22]) pieces.push(new THREE.CylinderGeometry(0.075, 0.085, 0.2, 14).rotateX(Math.PI / 2).translate(x, 0.47, -2.2));
  // Dark arches around the wheels
  for (const [x, z] of WHEELS) pieces.push(new THREE.CylinderGeometry(WHEEL + 0.075, WHEEL + 0.075, 0.34, 24).rotateZ(Math.PI / 2).translate(x * 0.99, WHEEL + 0.02, z));
  return mergeGeometries(pieces.map(bare));
}

function wheelShape(): THREE.BufferGeometry {
  const paint = (shape: THREE.BufferGeometry, color: string) => {
    const plain = bare(shape);
    const c = new THREE.Color(color).toArray();
    plain.setAttribute('color', new THREE.Float32BufferAttribute(Float32Array.from({ length: plain.attributes.position.count * 3 }, (_, i) => c[i % 3]), 3));
    return plain;
  };
  const pieces = [paint(new THREE.CylinderGeometry(WHEEL, WHEEL, 0.29, 26).rotateZ(Math.PI / 2), '#16181A'), paint(new THREE.CylinderGeometry(WHEEL * 0.72, WHEEL * 0.72, 0.31, 24).rotateZ(Math.PI / 2), '#2B3035')];
  for (let k = 0; k < 5; k++) pieces.push(paint(new THREE.BoxGeometry(0.33, WHEEL * 0.7, 0.075).translate(0, WHEEL * 0.35, 0).rotateX((k / 5) * Math.PI * 2), '#E9E4DA'));
  pieces.push(paint(new THREE.CylinderGeometry(0.06, 0.06, 0.35, 10).rotateZ(Math.PI / 2), '#FF4B1F'));
  return mergeGeometries(pieces);
}

const lampShape = (z: number, x: number, wide: number, high: number) => mergeGeometries([-1, 1].map((side) => bare(new THREE.BoxGeometry(wide, high, 0.08).translate(side * x, z > 0 ? 0.5 : 0.72, z))));

/** Two cones that fade out, bright inside. */
function flameShape(): THREE.BufferGeometry {
  const pieces = [-0.22, 0.22].flatMap((x) =>
    [[0.13, 1.7, 0.9, 0.32, 0.08], [0.07, 1.0, 2.2, 1.6, 1.1]].map(([wide, long, r, g, b]) => {
      const cone = bare(new THREE.ConeGeometry(wide, long, 12, 4, true).rotateX(-Math.PI / 2).translate(x, 0.07, -long / 2));
      const place = cone.attributes.position;
      const color = new Float32Array(place.count * 3);
      for (let i = 0; i < place.count; i++) color.set([r, g, b].map((c) => c * Math.max(0, 1 + place.getZ(i) / long) ** 1.4 * 2), i * 3);
      cone.setAttribute('color', new THREE.BufferAttribute(color, 3));
      return cone;
    }),
  );
  return mergeGeometries(pieces);
}

/** Where the numbers are: on the nose and on both doors. */
function plateShape(): THREE.BufferGeometry {
  const nose = new THREE.PlaneGeometry(0.62, 0.62).rotateX(-Math.PI / 2 + 0.1).rotateY(Math.PI).translate(0, 0.79, 1.02);
  const doors = [-1, 1].map((side) => new THREE.PlaneGeometry(0.62, 0.5).rotateY((side * Math.PI) / 2).translate(side * 0.885, 0.55, -0.12));
  return mergeGeometries([nose, ...doors]);
}

function draw(wide: number, high: number, paint: (c: CanvasRenderingContext2D) => void): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = wide;
  canvas.height = high;
  paint(canvas.getContext('2d')!);
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  return texture;
}

const numberTexture = (seat: number) =>
  draw(128, 128, (c) => {
    c.fillStyle = seat === 1 ? '#12312E' : '#FFF6EA';
    c.beginPath();
    c.arc(64, 64, 60, 0, Math.PI * 2);
    c.fill();
    c.fillStyle = seat === 1 ? '#FFF6EA' : '#12312E';
    c.font = '900 92px Saira, sans-serif';
    c.textAlign = 'center';
    c.textBaseline = 'middle';
    c.fillText(String(seat + 1), 64, 70);
  });

const shadeTexture = () =>
  draw(64, 128, (c) => {
    const image = c.createImageData(64, 128);
    for (let y = 0; y < 128; y++) {
      for (let x = 0; x < 64; x++) {
        const dx = Math.max(0, Math.abs(x - 31.5) / 32 - 0.45) / 0.55;
        const dy = Math.max(0, Math.abs(y - 63.5) / 64 - 0.62) / 0.38;
        image.data[(y * 64 + x) * 4 + 3] = 205 * Math.max(0, 1 - Math.hypot(dx, dy)) ** 1.5;
      }
    }
    c.putImageData(image, 0, 0);
  });

function nameTexture(name: string, seat: number, isPerson: boolean) {
  const measure = document.createElement('canvas').getContext('2d')!;
  measure.font = '800 44px Saira, sans-serif';
  const wide = Math.ceil(measure.measureText(name).width) + 40;
  const texture = draw(wide, 74, (c) => {
    c.fillStyle = isPerson ? CAR_COLORS[seat] : 'rgba(18,49,46,0.62)';
    c.beginPath();
    c.roundRect(0, 0, wide, 60, 8);
    c.fill();
    if (isPerson) {
      c.beginPath();
      c.moveTo(wide / 2 - 11, 59);
      c.lineTo(wide / 2 + 11, 59);
      c.lineTo(wide / 2, 73);
      c.fill();
    }
    c.fillStyle = isPerson && isLight(seat) ? '#0B2523' : '#FFFFFF';
    c.font = '800 44px Saira, sans-serif';
    c.textAlign = 'center';
    c.textBaseline = 'middle';
    c.fillText(name, wide / 2, 33);
  });
  return { texture, wide: wide / 74 };
}

/** Body and cabin in one, for the ghost. */
export const outline = () => mergeGeometries([bodyShape(), cabinShape()].map(bare));
