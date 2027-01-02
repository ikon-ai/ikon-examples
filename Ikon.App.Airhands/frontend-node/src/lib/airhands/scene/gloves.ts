import * as THREE from 'three';
import { paint } from './glass';

// Which points of a hand are joined, from the wrist to each fingertip and across the knuckles
const BONES = [
  [0, 1], [1, 2], [2, 3], [3, 4],
  [0, 5], [5, 6], [6, 7], [7, 8],
  [0, 9], [9, 10], [10, 11], [11, 12],
  [0, 13], [13, 14], [14, 15], [15, 16],
  [0, 17], [17, 18], [18, 19], [19, 20],
  [5, 9], [9, 13], [13, 17],
];
const PALM = [0, 5, 9, 13, 17];

const VERTEX = /* glsl */ `
  varying vec3 vNormal;
  varying vec3 vView;
  void main() {
    vec4 seen = modelViewMatrix * instanceMatrix * vec4(position, 1.0);
    vNormal = normalize(normalMatrix * mat3(instanceMatrix) * normal);
    vView = -seen.xyz;
    gl_Position = projectionMatrix * seen;
  }
`;

const FRAGMENT = /* glsl */ `
  uniform vec3 uColor;
  uniform float uHold;
  varying vec3 vNormal;
  varying vec3 vView;
  void main() {
    vec3 n = normalize(vNormal);
    float lit = dot(n, normalize(vec3(-0.4, 0.8, 0.5))) * 0.5 + 0.5;
    float edge = pow(1.0 - max(dot(n, normalize(vView)), 0.0), 2.5);
    vec3 col = uColor * (0.5 + 0.55 * lit) + vec3(1.0) * edge * 0.18 + uColor * uHold * 0.1;
    // The furnace lights a glove from below, as it lights the glass
    col += vec3(1.0, 0.45, 0.12) * smoothstep(0.2, -0.9, n.y) * 0.25;
    gl_FragColor = vec4(col, 1.0);
  }
`;

const BALL = new THREE.SphereGeometry(1, 14, 10);
const TUBE = new THREE.CylinderGeometry(1, 1, 1, 10, 1, true);
const UP = new THREE.Vector3(0, 1, 0);

/** A hand as the app draws it: a soft glove in the person's colour, with a pale cuff. Never the camera's picture. */
export class Glove {
  readonly group = new THREE.Group();
  private readonly material = new THREE.ShaderMaterial({ vertexShader: VERTEX, fragmentShader: FRAGMENT, uniforms: { uColor: { value: new THREE.Color() }, uHold: { value: 0 } } });
  private readonly cuffMaterial = new THREE.ShaderMaterial({ vertexShader: VERTEX, fragmentShader: FRAGMENT, uniforms: { uColor: { value: paint(new THREE.Color(), '#FFF4E0') }, uHold: { value: 0 } } });
  private readonly balls = new THREE.InstancedMesh(BALL, this.material, 22);
  private readonly tubes = new THREE.InstancedMesh(TUBE, this.material, BONES.length);
  private readonly cuff = new THREE.InstancedMesh(BALL, this.cuffMaterial, 1);
  private readonly shown: number[][] = [];
  private seenAt = -9;

  constructor() {
    for (const mesh of [this.balls, this.tubes, this.cuff]) {
      mesh.frustumCulled = false;
      this.group.add(mesh);
    }
    this.group.visible = false;
  }

  /** @param points 21 points in the room, or null when the hand is gone. */
  set(points: number[][] | null, color: string, isHolding: boolean, time: number) {
    if (!points) {
      // A hand that is lost for a moment does not flicker
      if (time - this.seenAt > 0.3) {
        this.group.visible = false;
        this.shown.length = 0;
      }
      return;
    }
    this.seenAt = time;
    this.group.visible = true;
    paint(this.material.uniforms.uColor.value as THREE.Color, color);
    this.material.uniforms.uHold.value = isHolding ? 1 : 0;
    if (this.shown.length !== 21) points.forEach((p, i) => (this.shown[i] = [p[0], p[1], p[2]]));
    // Others' hands come fifteen times a second, and are drawn gliding
    else points.forEach((p, i) => p.forEach((v, a) => (this.shown[i][a] += (v - this.shown[i][a]) * 0.6)));
    const p = this.shown.map((q) => new THREE.Vector3(q[0], q[1], q[2]));
    const size = (p[0].distanceTo(p[5]) + p[0].distanceTo(p[17])) / 2;
    const thick = size * 0.2;
    const m = new THREE.Matrix4();
    const turn = new THREE.Quaternion();
    const scale = new THREE.Vector3();
    p.forEach((at, i) => {
      const r = i === 0 ? thick * 1.3 : thick;
      this.balls.setMatrixAt(i, m.compose(at, turn.identity(), scale.setScalar(r)));
    });
    const palm = PALM.reduce((sum, k) => sum.addScaledVector(p[k], 1 / PALM.length), new THREE.Vector3());
    const across = p[5].clone().sub(p[17]).normalize();
    const along = p[9].clone().sub(p[0]).normalize();
    const flat = new THREE.Matrix4().makeBasis(across, along, across.clone().cross(along).normalize());
    this.balls.setMatrixAt(21, m.compose(palm, turn.setFromRotationMatrix(flat), scale.set(size * 0.52, size * 0.58, thick * 1.25)));
    BONES.forEach(([a, b], k) => {
      const way = p[b].clone().sub(p[a]);
      const long = way.length() || 1e-4;
      turn.setFromUnitVectors(UP, way.divideScalar(long));
      this.tubes.setMatrixAt(k, m.compose(p[a].clone().add(p[b]).multiplyScalar(0.5), turn, scale.set(thick, long, thick)));
    });
    turn.setFromUnitVectors(UP, along);
    this.cuff.setMatrixAt(0, m.compose(p[0].clone().addScaledVector(along, -thick * 1.6), turn, scale.set(thick * 2.3, thick * 1.2, thick * 2.0)));
    this.balls.instanceMatrix.needsUpdate = this.tubes.instanceMatrix.needsUpdate = this.cuff.instanceMatrix.needsUpdate = true;
  }

  dispose() {
    this.material.dispose();
    this.cuffMaterial.dispose();
  }
}
