import * as THREE from 'three';
import { CAR_COLORS } from '../track';
import { outline, type CarLook } from './cars';

/** The best lap on the track, as a car of light. */
export class Ghost {
  readonly mesh = new THREE.Group();
  private readonly material = new THREE.ShaderMaterial({ transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, uniforms: { uColor: { value: new THREE.Color() }, uAlpha: { value: 1 } }, vertexShader: VERTEX, fragmentShader: FRAGMENT });
  private readonly body = new THREE.Mesh(outline(), this.material);

  constructor() {
    this.body.frustumCulled = false;
    this.mesh.add(this.body);
    this.mesh.visible = false;
  }

  paint(color: number) {
    this.material.uniforms.uColor.value.set(CAR_COLORS[color] ?? '#FFFFFF').lerp(new THREE.Color('#ffffff'), 0.4);
  }

  /** Right beside the car it would only be in the way. */
  show(place: { x: number; y: number; z: number; heading: number; steer: number; slide: number } | null, near: CarLook | undefined) {
    this.mesh.visible = place !== null;
    if (!place) return;
    this.mesh.position.set(place.x, place.y, place.z);
    this.mesh.rotation.y = place.heading;
    this.material.uniforms.uAlpha.value = near ? THREE.MathUtils.smoothstep(Math.hypot(near.x - place.x, near.z - place.z), 3, 9) : 1;
  }

  close() {
    this.body.geometry.dispose();
    this.material.dispose();
  }
}

const VERTEX = /* glsl */ `
varying vec3 vOut;
varying vec3 vEye;
void main() {
  vec4 view = modelViewMatrix * vec4(position, 1.0);
  vOut = normalMatrix * normal;
  vEye = -view.xyz;
  gl_Position = projectionMatrix * view;
}`;

const FRAGMENT = /* glsl */ `
varying vec3 vOut;
varying vec3 vEye;
uniform vec3 uColor;
uniform float uAlpha;
void main() {
  float rim = pow(1.0 - abs(dot(normalize(vOut), normalize(vEye))), 1.6);
  gl_FragColor = vec4(uColor * (0.1 + rim * 0.9) * uAlpha, 1.0);
}`;
