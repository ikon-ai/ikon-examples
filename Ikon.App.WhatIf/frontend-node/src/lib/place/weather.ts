import * as THREE from 'three';
import { Kit } from './kit';
import { PLATE, randomFrom, TAU } from './look';

const DROPS = 520;
const HIGH = 5.7;

/** A small cloud over the plate, and its rain or snow. */
export class Weather {
  readonly group = new THREE.Group();
  private readonly clouds: THREE.Mesh[] = [];
  private readonly rain: THREE.InstancedMesh;
  private readonly rings: THREE.InstancedMesh;
  private readonly drops: { x: number; z: number; at: number; speed: number }[];
  private readonly spot = new THREE.Object3D();
  private wet = 0;
  private readonly flakes: THREE.InstancedMesh;
  private readonly cover: THREE.Mesh;
  private white = 0;

  constructor() {
    const random = randomFrom(99);
    for (const [x, z, size] of [[-6, -4, 1.15], [0.6, -5.5, 1.4], [6.2, -3, 1]] as const) {
      const kit = new Kit();
      for (let i = 0; i < 8; i++) kit.ball(0.7 + random() * 0.65, '#ffffff', (random() - 0.5) * 3.2, random() * 0.6, (random() - 0.5) * 1.4, [1, 0.78, 1], 16);
      const cloud = kit.mesh(new THREE.MeshStandardMaterial({ color: '#FFFFFF', roughness: 1, transparent: true }));
      cloud.receiveShadow = false;
      cloud.position.set(x, HIGH, z);
      cloud.scale.setScalar(size);
      this.clouds.push(cloud);
      this.group.add(cloud);
    }
    this.rain = new THREE.InstancedMesh(new THREE.CylinderGeometry(0.012, 0.012, 0.75, 4), new THREE.MeshBasicMaterial({ color: '#EAF6FF', transparent: true, opacity: 0.55 }), DROPS);
    this.rings = new THREE.InstancedMesh(new THREE.RingGeometry(0.75, 1, 14).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: '#F4FBFF', transparent: true, opacity: 0.4 }), DROPS);
    this.rain.frustumCulled = this.rings.frustumCulled = false;
    this.flakes = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(0.06, 0), new THREE.MeshBasicMaterial({ color: '#FFFFFF' }), DROPS);
    this.flakes.frustumCulled = false;
    // Lies on the land, and under everything that stands on it
    this.cover = new THREE.Mesh(new THREE.CircleGeometry(PLATE.radius - 0.4, 96).rotateX(-Math.PI / 2), new THREE.MeshStandardMaterial({ color: '#FBFDFF', roughness: 0.95, transparent: true, depthWrite: false }));
    this.cover.position.y = 0.012;
    this.cover.receiveShadow = true;
    this.group.add(this.rain, this.rings, this.flakes, this.cover);
    this.drops = Array.from({ length: DROPS }, () => {
      const far = Math.sqrt(random()) * 9.3;
      const turn = random() * TAU;
      return { x: Math.cos(turn) * far, z: Math.sin(turn) * far, at: random(), speed: 1.3 + random() * 0.5 };
    });
  }

  /** @returns How wet it is, 0 to 1. It takes a moment to change. */
  draw(isRainy: boolean, isFreezing: boolean, now: number, dt: number, isStill: boolean): number {
    this.wet += ((isRainy ? 1 : 0) - this.wet) * (1 - Math.exp(-dt * 2.4));
    this.white += ((isFreezing ? 1 : 0) - this.white) * (1 - Math.exp(-dt * 2.4));
    (this.cover.material as THREE.MeshStandardMaterial).opacity = this.white * 0.9;
    this.cover.visible = this.white > 0.02;
    const { wet } = this;
    this.clouds.forEach((cloud, i) => {
      const m = cloud.material as THREE.MeshStandardMaterial;
      m.color.set('#FFFFFF').lerp(new THREE.Color('#8E9AA6'), wet);
      // On a dry day there is one small and bright cloud
      const size = [1.15, 1.4, 1][i] * (i === 0 ? 0.62 + wet * 0.5 : wet);
      cloud.visible = size > 0.03;
      cloud.scale.setScalar(size);
      cloud.position.x = [-7.6, -1.5, 6.4][i] + (isStill ? 0 : Math.sin(now * 0.09 + i * 2) * 0.9);
    });
    this.flakes.visible = isFreezing && wet > 0.05 && !isStill;
    if (this.flakes.visible) {
      const count = Math.round(DROPS * wet);
      this.drops.slice(0, count).forEach((d, i) => {
        const t = (d.at + now * d.speed * 0.13) % 1;
        this.spot.position.set(d.x + Math.sin(now * 0.8 + i) * 0.25, (1 - t) * (HIGH - 0.4), d.z);
        this.spot.scale.setScalar(1);
        this.spot.updateMatrix();
        this.flakes.setMatrixAt(i, this.spot.matrix);
      });
      this.flakes.count = count;
      this.flakes.instanceMatrix.needsUpdate = true;
    }
    this.rain.visible = this.rings.visible = !isFreezing && wet > 0.05 && !isStill;
    if (this.rain.visible) {
      const count = Math.round(DROPS * wet);
      this.drops.slice(0, count).forEach((d, i) => {
        const t = (d.at + now * d.speed) % 1;
        this.spot.position.set(d.x, (1 - t) * (HIGH - 0.5), d.z);
        this.spot.scale.setScalar(1);
        this.spot.updateMatrix();
        this.rain.setMatrixAt(i, this.spot.matrix);
        this.spot.position.y = 0.05;
        this.spot.scale.setScalar(Math.max(0.001, t < 0.3 ? 0.02 + t * 0.55 : 0.001));
        this.spot.updateMatrix();
        this.rings.setMatrixAt(i, this.spot.matrix);
      });
      this.rain.count = this.rings.count = count;
      this.rain.instanceMatrix.needsUpdate = this.rings.instanceMatrix.needsUpdate = true;
    }
    return wet;
  }
}

