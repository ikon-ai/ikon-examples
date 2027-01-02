import * as THREE from 'three';
import { FEEL, type RoadShape } from '../rules/drive';
import { CAR_COLORS, randomFrom, type Part, type Track } from '../track';
import type { Land } from './land';
import type { Light } from './light';
import { shapeOf, thingMaterial } from './things';

const LAMPS = 5;
const ROWS = 6;
const ROW = 34;

/** The start: a gate with the lights and the name of the track, and stands full of people. */
export class Start {
  readonly group = new THREE.Group();
  private readonly material = thingMaterial();
  private readonly people: THREE.MeshStandardMaterial;
  private readonly bulbs = Array.from({ length: LAMPS }, () => new THREE.MeshBasicMaterial());
  private readonly sign = new THREE.MeshStandardMaterial({ roughness: 0.6 });
  private readonly cheer = { value: 0 };

  constructor(light: Light) {
    this.people = new THREE.MeshStandardMaterial({ roughness: 0.9 });
    this.people.onBeforeCompile = (shader) => {
      Object.assign(shader.uniforms, { uTime: light.uniforms.uTime, uCheer: this.cheer });
      shader.vertexShader = `uniform float uTime; uniform float uCheer;\n${shader.vertexShader.replace(
        '#include <begin_vertex>',
        `#include <begin_vertex>
        float own = fract(sin(dot(instanceMatrix[3].xz, vec2(12.99, 78.23))) * 43758.5);
        transformed.y += (0.06 + 0.35 * uCheer) * abs(sin(uTime * (3.0 + 5.0 * own + 3.0 * uCheer) + own * 40.0));`,
      )}`;
    };
  }

  build(track: Track, shape: RoadShape, land: Land) {
    this.clear();
    const { walls, road } = track;
    const wide = shape.half[0] + FEEL.shoulder + 0.8;
    const part = (p: Partial<Part>): Part => ({ shape: 'box', x: 0, y: 0, z: 0, w: 1, h: 1, d: 1, tilt: 0, color: walls.color, glow: 0, shine: 0.4, ...p });
    const gate = new THREE.Group();
    gate.position.set(shape.x[0], shape.y[0], shape.z[0]);
    // Seen by the cars that come towards it
    gate.rotation.y = shape.heading[0] + Math.PI;
    const frame = new THREE.Mesh(
      shapeOf([
        part({ x: -wide, w: 0.9, h: 9.4, d: 1.4 }),
        part({ x: wide, w: 0.9, h: 9.4, d: 1.4 }),
        part({ y: 7.6, w: wide * 2 + 1.4, h: 2.3, d: 1.3, color: walls.stripe, glow: walls.glow * 0.3 }),
        part({ y: 9.9, w: wide * 2 + 1.8, h: 0.28, d: 1.7 }),
        part({ y: 6.5, z: 0.5, w: LAMPS * 1.3 + 0.5, h: 1.15, d: 0.5, color: '#1B2428' }),
      ]),
      this.material,
    );
    frame.castShadow = true;
    gate.add(frame);
    this.bulbs.forEach((bulb, i) => {
      const lamp = new THREE.Mesh(new THREE.CircleGeometry(0.42, 24), bulb);
      lamp.position.set((i - (LAMPS - 1) / 2) * 1.3, 7.07, 0.77);
      gate.add(lamp);
    });
    this.sign.map?.dispose();
    this.sign.map = write(track.name, walls.stripe);
    this.sign.emissive.set('#ffffff');
    this.sign.emissiveMap = this.sign.map;
    this.sign.emissiveIntensity = walls.glow * 0.7;
    for (const side of [1, -1]) {
      const board = new THREE.Mesh(new THREE.PlaneGeometry(17, 2.1), this.sign);
      board.position.set(0, 8.75, 0.67 * side);
      if (side < 0) board.rotation.y = Math.PI;
      gate.add(board);
    }
    this.group.add(gate);
    this.stands(track, shape, land, road.kerb2);
  }

  /** lit: how many red lamps are on. go: all green. excited: 0 to 1. */
  show(lit: number, isGo: boolean, excited: number) {
    this.bulbs.forEach((bulb, i) => (isGo ? bulb.color.setRGB(0.2, 3.4, 1) : i < lit ? bulb.color.setRGB(5, 0.35, 0.12) : bulb.color.setRGB(0.05, 0.03, 0.03)));
    this.cheer.value += (excited - this.cheer.value) * 0.05;
  }

  close() {
    this.clear();
    this.sign.map?.dispose();
    [this.material, this.people, this.sign, ...this.bulbs].forEach((m) => m.dispose());
  }

  private stands(track: Track, shape: RoadShape, land: Land, color: string) {
    const random = randomFrom(track.seed + 9);
    const steps: Part[] = [];
    for (let row = 0; row < ROWS; row++) steps.push({ shape: 'box', x: 0, y: 0, z: -row * 1.3, w: ROW, h: 0.9 + row * 0.85, d: 1.3, tilt: 0, color: row % 2 ? color : track.walls.color, glow: 0, shine: 0.1 });
    steps.push({ shape: 'box', x: 0, y: 9.5, z: -3.4, w: ROW + 2, h: 0.35, d: 9.5, tilt: 0, color: track.walls.stripe, glow: 0, shine: 0.3 });
    for (const x of [-ROW / 2, 0, ROW / 2]) steps.push({ shape: 'cylinder', x, y: 0, z: -7.4, w: 0.4, h: 9.6, d: 0.4, tilt: 0, color: track.walls.color, glow: 0, shine: 0.4 });
    const stand = shapeOf(steps);
    const seats: THREE.Matrix4[] = [];
    let isUsed = false;
    for (const [at, side] of [[-20, 1], [-20, -1], [24, 1]]) {
      const i = (Math.round(at / shape.gap) + shape.n) % shape.n;
      const d = side * (shape.half[i] + FEEL.shoulder + 3.4);
      const place = new THREE.Vector3(shape.x[i] - shape.tz[i] * d, 0, shape.z[i] + shape.tx[i] * d);
      const back = side * (shape.half[i] + FEEL.shoulder + 13);
      // No room between two parts of the road
      if (land.distance(shape.x[i] - shape.tz[i] * back, shape.z[i] + shape.tx[i] * back) < shape.half[i] + FEEL.shoulder + 11) continue;
      place.y = shape.y[i] - 0.4;
      const turn = Math.atan2(shape.x[i] - place.x, shape.z[i] - place.z);
      const mesh = new THREE.Mesh(isUsed ? stand.clone() : stand, this.material);
      isUsed = true;
      mesh.position.copy(place);
      mesh.rotation.y = turn;
      mesh.castShadow = mesh.receiveShadow = true;
      this.group.add(mesh);
      mesh.updateMatrix();
      for (let row = 0; row < ROWS; row++) {
        for (let k = 0; k < ROW / 0.8 - 1; k++) {
          if (random() < 0.22) continue;
          const size = 0.85 + random() * 0.3;
          seats.push(mesh.matrix.clone().multiply(new THREE.Matrix4().makeTranslation(-ROW / 2 + 0.8 + k * 0.8 + random() * 0.2, 0.9 + row * 0.85, -row * 1.3)).multiply(new THREE.Matrix4().makeScale(size, size, size)));
        }
      }
    }
    if (!isUsed) stand.dispose();
    if (seats.length === 0) return;
    const body = new THREE.CapsuleGeometry(0.24, 0.55, 3, 8).translate(0, 0.52, 0);
    const head = new THREE.SphereGeometry(0.17, 8, 6).translate(0, 1.2, 0);
    const [bodies, heads] = [body, head].map((shape_) => new THREE.InstancedMesh(shape_, this.people, seats.length));
    const skins = ['#F0C9A4', '#C98F66', '#8D5A3B', '#5B3A29'];
    seats.forEach((m, i) => {
      bodies.setMatrixAt(i, m);
      heads.setMatrixAt(i, m);
      bodies.setColorAt(i, new THREE.Color(CAR_COLORS[Math.floor(random() * CAR_COLORS.length)]).lerp(new THREE.Color('#ffffff'), random() * 0.35));
      heads.setColorAt(i, new THREE.Color(skins[Math.floor(random() * skins.length)]));
    });
    for (const mesh of [bodies, heads]) {
      mesh.frustumCulled = false;
      this.group.add(mesh);
    }
  }

  private clear() {
    this.group.traverse((child) => {
      if (child instanceof THREE.Mesh) (child.geometry as THREE.BufferGeometry).dispose();
      if (child instanceof THREE.InstancedMesh) child.dispose();
    });
    this.group.clear();
  }
}

function write(text: string, color: string): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = 1024;
  canvas.height = 126;
  const c = canvas.getContext('2d')!;
  c.fillStyle = color;
  c.fillRect(0, 0, 1024, 126);
  const { r, g, b } = new THREE.Color(color).convertLinearToSRGB();
  c.fillStyle = r * 0.3 + g * 0.6 + b * 0.1 > 0.62 ? '#12312E' : '#FFFFFF';
  c.font = '800 92px Saira, sans-serif';
  c.textAlign = 'center';
  c.textBaseline = 'middle';
  c.fillText(text, 512, 68, 980);
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  return texture;
}
