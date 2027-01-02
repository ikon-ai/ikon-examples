import * as THREE from 'three';

/** A soft puff, or a streak that is drawn out along the way it flies. */
export interface Bit {
  x: number;
  y: number;
  z: number;
  vx: number;
  vy: number;
  vz: number;
  /** Seconds it lives. */
  life: number;
  size: number;
  /** How much it has grown at the end. */
  grow: number;
  /** Seconds of its way that a streak is long, or 0 for a puff. */
  streak: number;
  color: THREE.Color;
  alpha: number;
  fall: number;
  drag: number;
}

/** Smoke, sparks, spray and wind: everything small that flies around the cars. */
export class Dust {
  readonly mesh: THREE.Mesh<THREE.InstancedBufferGeometry, THREE.ShaderMaterial>;
  private readonly bits: (Bit & { age: number })[] = [];
  private readonly place: THREE.InstancedBufferAttribute;
  private readonly way: THREE.InstancedBufferAttribute;
  private readonly look: THREE.InstancedBufferAttribute;

  constructor(private readonly most: number) {
    const shape = new THREE.InstancedBufferGeometry();
    shape.setAttribute('position', new THREE.Float32BufferAttribute([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0], 3));
    shape.setIndex([0, 1, 2, 0, 2, 3]);
    this.place = new THREE.InstancedBufferAttribute(new Float32Array(most * 4), 4);
    this.way = new THREE.InstancedBufferAttribute(new Float32Array(most * 4), 4);
    this.look = new THREE.InstancedBufferAttribute(new Float32Array(most * 4), 4);
    for (const [name, attribute] of [['aPlace', this.place], ['aWay', this.way], ['aLook', this.look]] as const) shape.setAttribute(name, attribute.setUsage(THREE.DynamicDrawUsage));
    this.mesh = new THREE.Mesh(shape, new THREE.ShaderMaterial({ transparent: true, depthWrite: false, blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor, vertexShader: VERTEX, fragmentShader: FRAGMENT }));
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 5;
  }

  add(bit: Bit) {
    if (this.bits.length >= this.most) this.bits.shift();
    this.bits.push({ ...bit, age: 0 });
  }

  move(dt: number) {
    let kept = 0;
    for (const bit of this.bits) {
      bit.age += dt;
      if (bit.age >= bit.life) continue;
      const slow = Math.exp(-bit.drag * dt);
      bit.vx *= slow;
      bit.vz *= slow;
      bit.vy = bit.vy * slow - bit.fall * dt;
      bit.x += bit.vx * dt;
      bit.y += bit.vy * dt;
      bit.z += bit.vz * dt;
      const old = bit.age / bit.life;
      this.place.setXYZW(kept, bit.x, bit.y, bit.z, bit.size * (1 + (bit.grow - 1) * Math.sqrt(old)));
      this.way.setXYZW(kept, bit.vx * bit.streak, bit.vy * bit.streak, bit.vz * bit.streak, bit.streak > 0 ? 1 : 0);
      this.look.setXYZW(kept, bit.color.r, bit.color.g, bit.color.b, bit.alpha * Math.min(1, bit.age * 14) * (1 - old));
      this.bits[kept++] = bit;
    }
    this.bits.length = kept;
    this.mesh.geometry.instanceCount = kept;
    for (const attribute of [this.place, this.way, this.look]) {
      attribute.clearUpdateRanges();
      attribute.addUpdateRange(0, kept * 4);
      attribute.needsUpdate = true;
    }
  }

  clear() {
    this.bits.length = 0;
  }

  close() {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}

const VERTEX = /* glsl */ `
attribute vec4 aPlace;
attribute vec4 aWay;
attribute vec4 aLook;
varying vec2 vAt;
varying vec4 vLook;
varying float vStreak;
void main() {
  vAt = position.xy;
  vLook = aLook;
  vStreak = aWay.w;
  vec4 view = viewMatrix * vec4(aPlace.xyz, 1.0);
  if (aWay.w > 0.5) {
    vec3 way = (viewMatrix * vec4(aWay.xyz, 0.0)).xyz;
    vec2 flat_ = length(way.xy) > 0.0001 ? normalize(way.xy) : vec2(1.0, 0.0);
    view.xyz += way * position.x * 0.5;
    view.xy += vec2(-flat_.y, flat_.x) * position.y * aPlace.w;
  } else {
    view.xy += position.xy * aPlace.w;
  }
  gl_Position = projectionMatrix * view;
}`;

const FRAGMENT = /* glsl */ `
varying vec2 vAt;
varying vec4 vLook;
varying float vStreak;
void main() {
  float r = vStreak > 0.5 ? max(abs(vAt.y), vAt.x * vAt.x) : length(vAt);
  float a = pow(max(0.0, 1.0 - r), vStreak > 0.5 ? 1.0 : 1.6) * min(vLook.a, 1.0);
  // Brighter than white burns like a spark and hides nothing behind it
  float burns = smoothstep(1.2, 2.0, max(vLook.r, max(vLook.g, vLook.b)));
  gl_FragColor = vec4(vLook.rgb * a, a * (1.0 - burns));
}`;
