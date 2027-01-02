import * as THREE from 'three';

const COUNT = 420;

/** Paper confetti that is thrown up over the card and falls on the table. */
export class Confetti {
  readonly mesh: THREE.InstancedMesh;
  private readonly at = Array.from({ length: COUNT }, () => new THREE.Vector3(0, -9, 0));
  private readonly speed = Array.from({ length: COUNT }, () => new THREE.Vector3());
  private readonly spin = Array.from({ length: COUNT }, () => new THREE.Vector3());
  private readonly turn = Array.from({ length: COUNT }, () => new THREE.Euler());
  private readonly dummy = new THREE.Object3D();
  private next = 0;
  private isMoving = false;

  constructor() {
    const material = new THREE.MeshStandardMaterial({ side: THREE.DoubleSide, roughness: 0.6 });
    this.mesh = new THREE.InstancedMesh(new THREE.PlaneGeometry(0.034, 0.05), material, COUNT);
    this.mesh.castShadow = true;
    this.mesh.frustumCulled = false;
    const colors = ['#F2B632', '#E8552D', '#FF8FB8', '#2FA36B', '#2F7FC2', '#FFF6E6', '#7B4FD0'].map((c) => new THREE.Color(c));
    for (let i = 0; i < COUNT; i++) this.mesh.setColorAt(i, colors[i % colors.length]);
    this.write();
  }

  throwUp(count = 200) {
    for (let n = 0; n < count; n++) {
      const i = this.next++ % COUNT;
      const side = n % 2 ? 1 : -1;
      this.at[i].set(side * (0.9 + Math.random() * 0.3), 0.1, 0.75 + Math.random() * 0.2);
      this.speed[i].set(-side * (0.2 + Math.random() * 1.9), 2.5 + Math.random() * 2.6, -0.5 - Math.random() * 1.7);
      this.spin[i].set(Math.random() * 14 - 7, Math.random() * 14 - 7, Math.random() * 9 - 4.5);
    }
    this.isMoving = true;
  }

  update(dt: number, time: number) {
    if (!this.isMoving) return;
    this.isMoving = false;
    for (let i = 0; i < COUNT; i++) {
      const [p, v] = [this.at[i], this.speed[i]];
      if (p.y < 0.02) continue;
      this.isMoving = true;
      v.y -= 5.2 * dt;
      // Flat paper falls slowly and swings
      const drag = Math.exp(-dt * (v.y < 0 ? 3.4 : 1.1));
      v.multiplyScalar(drag);
      p.addScaledVector(v, dt);
      p.x += Math.sin(time * 3 + i) * 0.12 * dt;
      const e = this.turn[i];
      e.set(e.x + this.spin[i].x * dt, e.y + this.spin[i].y * dt, e.z + this.spin[i].z * dt);
      if (p.y < 0.02) {
        p.y = 0.004 + (i % 7) * 0.0006;
        e.set(-Math.PI / 2, 0, e.z);
        // Nothing stays on the words
        if (Math.abs(p.x) < 1.05 && Math.abs(p.z) < 0.76) p.y = -9;
      }
    }
    this.write();
  }

  private write() {
    for (let i = 0; i < COUNT; i++) {
      this.dummy.position.copy(this.at[i]);
      this.dummy.rotation.copy(this.turn[i]);
      this.dummy.updateMatrix();
      this.mesh.setMatrixAt(i, this.dummy.matrix);
    }
    this.mesh.instanceMatrix.needsUpdate = true;
  }
}
