import * as THREE from 'three';

const MANY = 320;

/** Small square bits that fly: paper when a place is found, dust under a skid, sparks of a clean jump. */
export class Bits {
  readonly mesh = new THREE.InstancedMesh(new THREE.PlaneGeometry(1, 1), new THREE.MeshBasicMaterial({ side: THREE.DoubleSide, transparent: true, opacity: 0.95 }), MANY);
  private readonly bits = Array.from({ length: MANY }, () => ({ at: new THREE.Vector3(), go: new THREE.Vector3(), left: 0, size: 0, falls: 0, spin: 0 }));
  private readonly o = new THREE.Object3D();
  private next = 0;

  constructor() {
    this.mesh.frustumCulled = false;
    this.o.scale.setScalar(0);
    this.o.updateMatrix();
    for (let i = 0; i < MANY; i++) {
      this.mesh.setMatrixAt(i, this.o.matrix);
      this.mesh.setColorAt(i, new THREE.Color('#fff'));
    }
  }

  private throw(x: number, y: number, z: number, go: [number, number, number], left: number, size: number, falls: number, color: string) {
    const i = this.next++ % MANY;
    const b = this.bits[i];
    b.at.set(x, y, z);
    b.go.set(...go);
    Object.assign(b, { left, size, falls, spin: Math.random() * 9 });
    this.mesh.setColorAt(i, new THREE.Color(color));
    this.mesh.instanceColor!.needsUpdate = true;
  }

  paper(x: number, y: number, z: number, colors: string[]) {
    for (let i = 0; i < 200; i++) {
      const a = Math.random() * 6.28;
      const out = 1.5 + Math.random() * 6;
      this.throw(x, y + 1.5, z, [Math.cos(a) * out, 5 + Math.random() * 8, Math.sin(a) * out], 2 + Math.random() * 2.4, 0.13 + Math.random() * 0.14, 7, colors[i % colors.length]);
    }
  }

  dust(x: number, y: number, z: number, n: number, color: string) {
    for (let i = 0; i < n; i++) this.throw(x + Math.random() * 0.3 - 0.15, y + 0.05, z + Math.random() * 0.3 - 0.15, [Math.random() * 1.6 - 0.8, 0.5 + Math.random() * 1.2, Math.random() * 1.6 - 0.8], 0.35 + Math.random() * 0.4, 0.06 + Math.random() * 0.08, 2.5, color);
  }

  move(dt: number) {
    this.bits.forEach((b, i) => {
      if (b.left <= 0 && b.size === 0) return;
      b.left -= dt;
      if (b.left <= 0) b.size = 0;
      b.go.y = Math.max(b.go.y - b.falls * dt, -2.2);
      b.go.x *= 1 - dt * 0.9;
      b.go.z *= 1 - dt * 0.9;
      b.at.addScaledVector(b.go, dt);
      this.o.position.copy(b.at);
      this.o.rotation.set(b.left * b.spin, b.left * 3 + b.spin, 0);
      this.o.scale.setScalar(b.size * Math.min(1, b.left * 3));
      this.o.updateMatrix();
      this.mesh.setMatrixAt(i, this.o.matrix);
    });
    this.mesh.instanceMatrix.needsUpdate = true;
  }
}

/** A pillar of light over the place, once the guide has pointed at it. */
export class Beam {
  readonly mesh = new THREE.Mesh(
    new THREE.CylinderGeometry(5, 5, 190, 24, 1, true).translate(0, 95, 0),
    new THREE.ShaderMaterial({
      transparent: true,
      depthWrite: false,
      side: THREE.DoubleSide,
      blending: THREE.AdditiveBlending,
      uniforms: { time: { value: 0 } },
      vertexShader: 'varying vec2 at; void main() { at = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
      fragmentShader: 'varying vec2 at; uniform float time; void main() { gl_FragColor = vec4(1.0, 0.72, 0.28, pow(1.0 - at.y, 1.6) * (0.5 + 0.12 * sin(at.y * 40.0 - time * 5.0))); }',
    }),
  );
}
