import * as THREE from 'three';
import { RAD, randomFrom } from '../look';
import type { Airfield, Place, World } from '../world';
import type { Light } from './light';
import { GLOSS, Kit, LAMP, MATTE, paintMaterial } from './paint';

const WALLS = ['#F1E6D2', '#E9C9A6', '#D98E6B', '#F3D98F', '#B9CBD6', '#E4B5AC', '#FFFFFF', '#A84B3C'];
const ROOFS = ['#A8482F', '#8E3B2B', '#C0653D', '#55413B', '#6A7480'];

/** Towns, airfields, the lighthouse, the castle and the windmills. */
export class Places {
  readonly group = new THREE.Group();
  /** Beams and lamps, which are drawn after the world. */
  readonly beam: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly material: THREE.ShaderMaterial;
  private readonly wheels: THREE.Object3D[] = [];
  private readonly socks: THREE.Object3D[] = [];
  private readonly shapes: THREE.BufferGeometry[] = [];

  constructor(private readonly world: World, private readonly light: Light) {
    this.material = paintMaterial(light);
    world.places.forEach((p) => {
      if (p.kind === 'town') this.town(p);
      if (p.kind === 'castle') this.castle(p);
      if (p.kind === 'windmills') this.windmills(p);
    });
    world.airfields.forEach((a) => this.airfield(a));
    const house = world.places.find((p) => p.kind === 'lighthouse')!;
    this.beam = this.lighthouse(house);
  }

  move(now: number, windFrom: number, windSpeed: number) {
    this.wheels.forEach((w, i) => (w.rotation.z = now * (0.5 + windSpeed * 0.09) + i));
    this.socks.forEach((s) => {
      s.rotation.y = (180 - windFrom) * RAD;
      s.rotation.x = -(1 - Math.min(1, windSpeed / 8)) * 0.9 + Math.sin(now * 5) * 0.05;
    });
    this.beam.rotation.y = now * 0.7;
    this.beam.visible = this.light.uniforms.uNight.value > 0.02;
  }

  close() {
    this.shapes.forEach((s) => s.dispose());
    this.material.dispose();
    this.beam.geometry.dispose();
    this.beam.material.dispose();
  }

  private stand(kit: Kit, x: number, y: number, z: number, turn = 0) {
    const shape = kit.build();
    this.shapes.push(shape);
    const mesh = new THREE.Mesh(shape, this.material);
    mesh.position.set(x, y, z);
    mesh.rotation.y = turn;
    this.group.add(mesh);
    return mesh;
  }

  /** A house with a gable roof and lit windows, one unit wide, so that each can have its own size. */
  private house(wall: string, roof: string) {
    const gable = new THREE.Shape([new THREE.Vector2(-0.56, 0), new THREE.Vector2(0.56, 0), new THREE.Vector2(0, 0.52)]);
    const kit = new Kit()
      .add(new THREE.BoxGeometry(1, 1.4, 1), wall, { y: 0.35 })
      .add(new THREE.ExtrudeGeometry(gable, { depth: 1.1, bevelEnabled: false }), roof, { y: 1.02, z: -0.55 })
      .add(new THREE.BoxGeometry(0.12, 0.4, 0.12), '#8A5A48', { x: 0.24, y: 1.5, z: 0.2 });
    for (const s of [-1, 1]) {
      for (const x of [-0.27, 0.27]) kit.add(new THREE.PlaneGeometry(0.17, 0.24), '#3C4660', { x, y: 0.62, z: s * 0.506, ry: s < 0 ? Math.PI : 0 }, LAMP);
      for (const z of [-0.27, 0.27]) kit.add(new THREE.PlaneGeometry(0.17, 0.24), '#3C4660', { x: s * 0.506, y: 0.62, z, ry: (s * Math.PI) / 2 }, LAMP);
    }
    const shape = kit.build();
    this.shapes.push(shape);
    return shape;
  }

  private town(t: Place) {
    const random = randomFrom(Math.round(t.x * 7 + t.z));
    const stands: { x: number; z: number; wide: number }[] = [];
    const kinds = Array.from({ length: 8 }, (_, i) => ({ shape: this.house(WALLS[i], ROOFS[Math.floor(random() * ROOFS.length)]), list: [] as THREE.Matrix4[] }));
    const church = { x: t.x, z: t.z };
    // The church stands at the highest corner of the middle
    for (let i = 0; i < 30; i++) {
      const [x, z] = [t.x + (random() - 0.5) * t.size * 0.6, t.z + (random() - 0.5) * t.size * 0.6];
      if (this.world.ground(x, z) > this.world.ground(church.x, church.z) && this.world.slope(x, z) < 0.2) Object.assign(church, { x, z });
    }
    stands.push({ ...church, wide: 24 });
    const wanted = Math.round(t.size * 0.72);
    for (let i = 0; i < wanted * 14 && stands.length < wanted; i++) {
      const a = random() * 6.283;
      const far = Math.sqrt(random()) * t.size * 0.98;
      const [x, z] = [t.x + Math.cos(a) * far, t.z + Math.sin(a) * far];
      const wide = 8 + random() * 6;
      const h = this.world.bed(x, z);
      if (h < 2.2 || this.world.slope(x, z) > 0.42 || stands.some((s) => Math.hypot(s.x - x, s.z - z) < (s.wide + wide) * 0.72)) continue;
      stands.push({ x, z, wide });
      // Houses stand in rows around the middle
      const turn = Math.round((Math.atan2(x - t.x, z - t.z) + random() * 0.5) / 0.4) * 0.4 + (random() < 0.4 ? Math.PI / 2 : 0);
      const tall = wide * (0.62 + random() * 0.3) * (far < t.size * 0.35 ? 1.35 : 1);
      kinds[Math.floor(random() * kinds.length)].list.push(new THREE.Matrix4().compose(new THREE.Vector3(x, h, z), new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), turn), new THREE.Vector3(wide, tall, wide * (0.9 + random() * 0.6))));
    }
    kinds.forEach(({ shape, list }) => {
      if (list.length === 0) return;
      const mesh = new THREE.InstancedMesh(shape, this.material, list.length);
      list.forEach((m, i) => mesh.setMatrixAt(i, m));
      this.group.add(mesh);
    });
    this.stand(
      new Kit()
        .add(new THREE.BoxGeometry(11, 12, 22), '#F6F0E2', { y: 4, z: 9 })
        .add(new THREE.CylinderGeometry(0.1, 8.6, 7, 4).rotateY(Math.PI / 4), '#6A4037', { y: 13.4, z: 9, sz: 1.9, sx: 0.95 })
        .add(new THREE.BoxGeometry(7.5, 26, 7.5), '#F6F0E2', { y: 10, z: -4 })
        .add(new THREE.ConeGeometry(5.6, 17, 4).rotateY(Math.PI / 4), '#4E7F73', { y: 31, z: -4 }, GLOSS)
        .add(new THREE.CircleGeometry(1.5, 20), '#33405F', { y: 18, z: -7.8, ry: Math.PI }, LAMP),
      church.x,
      this.world.ground(church.x, church.z),
      church.z,
      0.4,
    );
    this.jetty(t);
  }

  /** A jetty with boats, where the town meets the sea. */
  private jetty(t: Place) {
    let best = { far: Infinity, x: 0, z: 0, a: 0 };
    for (let a = 0; a < 6.283; a += 0.12) {
      for (let far = 40; far < t.size * 2.4; far += 12) {
        const [x, z] = [t.x + Math.sin(a) * far, t.z + Math.cos(a) * far];
        if (this.world.bed(x, z) < -1) {
          if (far < best.far) best = { far, x, z, a };
          break;
        }
      }
    }
    if (best.far === Infinity) return;
    const kit = new Kit().add(new THREE.BoxGeometry(4, 0.7, 80), '#A98B66', { y: 1.4, z: 22 });
    const random = randomFrom(Math.round(t.x));
    for (let i = 0; i < 9; i++) {
      const side = i % 2 ? 1 : -1;
      const at = { x: side * (6 + random() * 3), z: 4 + i * 6.5 };
      kit.add(new THREE.SphereGeometry(1.5, 12, 8), ['#F4EFE4', '#C6473B', '#2F5F9E', '#E8B63C'][i % 4], { ...at, y: 0.3, sx: 0.85, sy: 0.7, sz: 2.4 }, GLOSS);
      if (i % 3 === 0) kit.add(new THREE.ConeGeometry(2.1, 9, 3), '#FBF7EC', { ...at, y: 6, sx: 0.08 });
      else kit.add(new THREE.BoxGeometry(1.3, 1.1, 1.6), '#FBF7EC', { ...at, y: 1.6 });
    }
    this.stand(kit, best.x, 0, best.z, best.a);
  }

  private castle(p: Place) {
    const kit = new Kit();
    const stone = '#CDBB9C';
    const walls = 30;
    for (let i = 0; i < 5; i++) {
      const a = (i / 5) * 6.283;
      const b = ((i + 1) / 5) * 6.283;
      const [ax, az, bx, bz] = [Math.sin(a) * walls, Math.cos(a) * walls, Math.sin(b) * walls, Math.cos(b) * walls];
      const tall = i === 0 ? 30 : 20;
      kit.add(new THREE.CylinderGeometry(5, 5.8, tall, 14), stone, { x: ax, y: tall / 2 - 3, z: az });
      kit.add(new THREE.ConeGeometry(6.4, 11, 14), '#3F6B86', { x: ax, y: tall + 2.5, z: az }, GLOSS);
      kit.add(new THREE.BoxGeometry(2.6, 14, Math.hypot(ax - bx, az - bz)), stone, { x: (ax + bx) / 2, y: 4, z: (az + bz) / 2, ry: Math.atan2(bx - ax, bz - az) });
    }
    kit.add(new THREE.BoxGeometry(20, 26, 15), '#DCCBAA', { y: 10 });
    kit.add(new THREE.CylinderGeometry(0.1, 13, 12, 4).rotateY(Math.PI / 4), '#3F6B86', { y: 29, sz: 0.8 }, GLOSS);
    kit.add(new THREE.CylinderGeometry(4.4, 4.8, 46, 14), '#DCCBAA', { x: 9, y: 20, z: 5 });
    kit.add(new THREE.ConeGeometry(6, 15, 14), '#3F6B86', { x: 9, y: 50, z: 5 }, GLOSS);
    for (let i = 0; i < 9; i++) kit.add(new THREE.PlaneGeometry(1.5, 2.8), '#46413C', { x: -7 + (i % 5) * 3.5, y: 9 + Math.floor(i / 5) * 7, z: 7.6 }, LAMP);
    this.stand(kit, p.x, this.world.ground(p.x, p.z), p.z);
  }

  private windmills(p: Place) {
    for (let i = 0; i < 5; i++) {
      const [x, z] = [p.x + Math.cos(i * 1.9) * p.size * (0.25 + i * 0.19), p.z + Math.sin(i * 1.9) * p.size * (0.25 + i * 0.19)];
      const h = this.world.ground(x, z);
      if (h < 3) continue;
      const mill = this.stand(new Kit().add(new THREE.CylinderGeometry(1.1, 2.2, 62, 12), '#F4F4F0', { y: 30 }, GLOSS).add(new THREE.BoxGeometry(2.6, 2.8, 7), '#F4F4F0', { y: 61, z: 0 }, GLOSS), x, h, z, -0.9);
      const blade = new THREE.Shape([new THREE.Vector2(-0.5, 0), new THREE.Vector2(1.3, 3), new THREE.Vector2(0.25, 27), new THREE.Vector2(-0.25, 27)]);
      const kit = new Kit().add(new THREE.SphereGeometry(1.6, 12, 8), '#F4F4F0', {}, GLOSS);
      for (let b = 0; b < 3; b++) kit.add(new THREE.ExtrudeGeometry(blade, { depth: 0.3, bevelEnabled: false }), '#F4F4F0', { rz: (b / 3) * 6.283 }, GLOSS);
      const shape = kit.build();
      this.shapes.push(shape);
      const wheel = new THREE.Mesh(shape, this.material);
      wheel.position.set(0, 61, 4.2);
      mill.add(wheel);
      this.wheels.push(wheel);
    }
  }

  private airfield(a: Airfield) {
    const kit = new Kit();
    const flat = (w: number, l: number) => new THREE.PlaneGeometry(w, l).rotateX(-Math.PI / 2);
    // Along -z is the heading of the runway, and its paint lies a little above it
    // A grass runway is only mown, and the land shows that itself
    const ground = { asphalt: '#4A4E59', grass: null, gravel: '#B7A07C' }[a.surface];
    if (ground) kit.add(flat(a.width, a.length), ground, { y: 0.16 });
    const paint = '#F7F3E8';
    if (a.surface === 'asphalt') {
      for (let z = -a.length / 2 + 95; z < a.length / 2 - 95; z += 42) kit.add(flat(0.9, 24), paint, { y: 0.3, z });
      for (const end of [-1, 1]) {
        for (let i = -3; i <= 3; i++) if (i) kit.add(flat(2.1, 26), paint, { x: i * 3.9, y: 0.3, z: end * (a.length / 2 - 22) });
        for (const s of [-1, 1]) kit.add(flat(3.6, 34), paint, { x: s * 8, y: 0.3, z: end * (a.length / 2 - 175) });
      }
      for (const s of [-1, 1]) kit.add(flat(0.7, a.length), paint, { x: s * (a.width / 2 - 1), y: 0.3 });
      kit.add(flat(64, 70), '#5B5F69', { x: 66, y: 0.14, z: 60 });
      kit.add(flat(30, 14), '#5B5F69', { x: 28, y: 0.14, z: 60 });
    } else {
      for (let z = -a.length / 2; z <= a.length / 2; z += a.length / 14) for (const s of [-1, 1]) kit.add(new THREE.BoxGeometry(1.1, 0.5, 4), paint, { x: s * (a.width / 2 + 1.5), y: 0.4, z });
    }
    // Lamps along the edges, green where one lands and red at the end
    for (let z = -a.length / 2; z <= a.length / 2 + 1; z += a.length / 18) for (const s of [-1, 1]) kit.add(new THREE.SphereGeometry(0.34, 6, 5), '#FFF1C4', { x: s * (a.width / 2 + 3.2), y: 0.6, z }, LAMP);
    for (const end of [-1, 1]) for (let i = 0; i < 5; i++) kit.add(new THREE.BoxGeometry(0.6, 1, 0.6), '#FFB26B', { y: 1, z: end * (a.length / 2 + 40 + i * 32) }, LAMP);

    const isMain = a.surface === 'asphalt';
    const x = isMain ? 96 : a.width / 2 + 34;
    const arc = new THREE.CylinderGeometry(9, 9, 20, 18, 1, false, -Math.PI / 2, Math.PI).rotateX(Math.PI / 2);
    for (let i = 0; i < (isMain ? 3 : 1); i++) kit.add(arc, ['#C9503F', '#E9E2D2', '#4A7FA8'][i], { x, y: 0, z: 30 + i * 24, ry: Math.PI / 2, sy: 0.86 }, GLOSS);
    // The tower: she sits up there
    const tall = isMain ? 19 : 9;
    kit.add(new THREE.CylinderGeometry(2.6, 3.1, tall, 12), '#F6F0E2', { x, y: tall / 2, z: -6 });
    kit.add(new THREE.CylinderGeometry(4.6, 3.8, 3.4, 12), '#7FA6BC', { x, y: tall + 1.7, z: -6 }, GLOSS);
    kit.add(new THREE.CylinderGeometry(5.2, 5, 0.8, 12), '#C9503F', { x, y: tall + 3.8, z: -6 });
    kit.add(new THREE.CylinderGeometry(0.12, 0.12, 6, 5), '#F6F0E2', { x, y: tall + 7, z: -6 });
    kit.add(new THREE.CylinderGeometry(4.65, 4.5, 0.6, 12), '#FFE6A8', { x, y: tall + 1.2, z: -6 }, LAMP);
    const mesh = this.stand(kit, a.x, a.height, a.z, -a.heading * RAD);

    const sock = new Kit();
    for (let i = 0; i < 5; i++) sock.add(new THREE.CylinderGeometry(0.75 - i * 0.09, 0.84 - i * 0.09, 1.3, 10, 1, true).rotateX(Math.PI / 2), i % 2 ? '#FFFFFF' : '#E2543F', { z: 0.7 + i * 1.3 });
    const shape = sock.build();
    this.shapes.push(shape);
    const pole = new THREE.Group();
    const bag = new THREE.Mesh(shape, this.material);
    bag.rotation.order = 'YXZ';
    pole.add(bag);
    const beside = new THREE.Vector3(-a.width / 2 - 20, 8, 40).applyQuaternion(mesh.quaternion);
    pole.position.set(a.x + beside.x, a.height + 8, a.z + beside.z);
    this.stand(new Kit().add(new THREE.CylinderGeometry(0.12, 0.16, 8.6, 6), '#F4F1EA', { y: 4 }, MATTE), a.x + beside.x, a.height, a.z + beside.z);
    this.group.add(pole);
    this.socks.push(bag);
  }

  private lighthouse(p: Place) {
    const y = this.world.ground(p.x, p.z);
    const kit = new Kit();
    for (let i = 0; i < 5; i++) kit.add(new THREE.CylinderGeometry(4.2 - i * 0.42, 4.6 - i * 0.42, 7.4, 20), i % 2 ? '#D2453B' : '#FAF6EA', { y: 3.6 + i * 7.4 }, GLOSS);
    kit.add(new THREE.CylinderGeometry(3.7, 3.7, 0.6, 20), DARK, { y: 37.4 });
    kit.add(new THREE.CylinderGeometry(1.9, 1.9, 3.6, 14), '#FFE9B0', { y: 39.5 }, LAMP);
    kit.add(new THREE.SphereGeometry(2.5, 16, 8, 0, 6.283, 0, 1.571), '#D2453B', { y: 41.2 }, GLOSS);
    kit.add(new THREE.BoxGeometry(9, 5, 7), '#FAF6EA', { x: 13, y: 2 });
    kit.add(new THREE.CylinderGeometry(0.1, 6.4, 4, 4).rotateY(Math.PI / 4), '#A8482F', { x: 13, y: 6.4, sz: 0.8 });
    this.stand(kit, p.x, y, p.z);

    const cone = new THREE.CylinderGeometry(1.4, 46, 900, 20, 1, true).translate(0, -450, 0).rotateX(Math.PI / 2 + Math.PI);
    const both = cone.clone().rotateY(Math.PI);
    const kit2 = new Kit().add(cone, '#FFE9B0').add(both, '#FFE9B0');
    const beam = new THREE.Mesh(
      kit2.build(),
      new THREE.ShaderMaterial({
        uniforms: { uNight: this.light.uniforms.uNight },
        vertexShader: /* glsl */ `varying float vFar; varying float vFace; void main() { vFar = length(position.xz) / 900.0; vec4 w = modelMatrix * vec4(position, 1.0); vFace = abs(dot(normalize(mat3(modelMatrix) * normal), normalize(cameraPosition - w.xyz))); gl_Position = projectionMatrix * viewMatrix * w; }`,
        fragmentShader: /* glsl */ `varying float vFar; varying float vFace; uniform float uNight; void main() { gl_FragColor = vec4(vec3(1.0, 0.86, 0.6) * uNight * 0.42 * vFace * vFace * pow(1.0 - vFar, 1.8), 1.0); }`,
        transparent: true,
        blending: THREE.AdditiveBlending,
        depthWrite: false,
        side: THREE.DoubleSide,
      }),
    );
    beam.position.set(p.x, y + 39.5, p.z);
    this.group.add(beam);
    return beam;
  }
}

const DARK = '#2A3044';
