import * as THREE from 'three';
import { makeHouse } from './houses';
import { SCARVES } from './look';
import { doorOf, groundAt, middleOf, type Place, PLOTS } from './plan';

export type HouseState = 'printed' | 'up' | 'good' | 'thrown' | 'closed';

const PALE = 'float ink = dot(diffuseColor.rgb, vec3(0.3, 0.6, 0.1)); diffuseColor.rgb = mix(diffuseColor.rgb, vec3(0.9, 0.86, 0.74) * (0.62 + ink * 0.55), pale);';

/** A page of the web, standing on the map. It is only an outline until a runner gets there. */
export class House {
  readonly group = new THREE.Group();
  readonly door: Place;
  readonly tall: number;
  state: HouseState = 'printed';
  private readonly mesh: THREE.Mesh<THREE.BufferGeometry, THREE.MeshStandardMaterial>;
  private readonly flag: THREE.Mesh;
  private readonly pale = { value: 0 };
  private grown = 0;
  private speed = 0;
  private flagUp = 0;
  private nudge = 0;

  constructor(readonly page: number, shape: string, order: number, runner: number) {
    const { column, row } = PLOTS[order % PLOTS.length];
    const middle = middleOf(column, row);
    this.door = doorOf(column, row);
    const material = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.8 });
    material.onBeforeCompile = (shader) => {
      shader.uniforms.pale = this.pale;
      shader.fragmentShader = shader.fragmentShader.replace('#include <common>', '#include <common>\nuniform float pale;').replace('#include <color_fragment>', `#include <color_fragment>\n${PALE}`);
    };
    material.customProgramCacheKey = () => 'house';
    this.mesh = new THREE.Mesh(makeHouse(shape), material);
    this.mesh.castShadow = this.mesh.receiveShadow = true;
    this.mesh.geometry.computeBoundingBox();
    this.tall = this.mesh.geometry.boundingBox!.max.y;

    const cloth = new THREE.BoxGeometry(0.85, 0.5, 0.04).translate(0.46, 1.05, 0);
    this.flag = new THREE.Mesh(cloth, new THREE.MeshStandardMaterial({ color: SCARVES[runner % SCARVES.length], roughness: 0.7 }));
    const pole = new THREE.Mesh(new THREE.CylinderGeometry(0.04, 0.04, 1.5, 8).translate(0, 0.62, 0), new THREE.MeshStandardMaterial({ color: '#fffdf6' }));
    this.flag.add(pole);
    this.flag.castShadow = true;
    this.flag.visible = false;

    this.group.add(this.mesh, this.flag);
    this.group.position.set(middle.x, groundAt(middle.x), middle.z - 0.15);
    this.mesh.visible = false;
  }

  /** Stands up at once, or grows when somebody arrives. */
  show(state: HouseState, isInstant: boolean) {
    if (this.state === 'printed' && state !== 'printed') this.mesh.visible = true;
    // A page that gave something stays good, whatever else is thrown away there
    if (!(this.state === 'good' && state === 'thrown')) this.state = state;
    if (!isInstant) return;
    this.grown = 1;
    this.speed = 0;
    this.pale.value = this.isPale ? 1 : 0;
    this.flagUp = this.state === 'good' ? 1 : 0;
  }

  bounce() {
    this.nudge = 1;
  }

  get isStanding() {
    return this.state !== 'printed';
  }

  private get isPale() {
    return this.state === 'thrown' || this.state === 'closed';
  }

  move(dt: number, time: number) {
    if (!this.isStanding) return;
    this.speed += ((1 - this.grown) * 170 - this.speed * 13) * Math.min(dt, 0.03);
    this.grown += this.speed * Math.min(dt, 0.03);
    this.nudge *= Math.exp(-dt * 5);
    const y = Math.max(0.02, this.grown + Math.sin(this.nudge * 14) * this.nudge * 0.08);
    this.mesh.scale.set(0.7 + 0.3 * Math.min(1.1, this.grown), y, 0.7 + 0.3 * Math.min(1.1, this.grown));
    this.mesh.rotation.x = -(1 - Math.min(1, this.grown)) * 0.9;
    this.pale.value += ((this.isPale ? 1 : 0) - this.pale.value) * Math.min(1, dt * 5);
    this.flagUp += ((this.state === 'good' ? 1 : 0) - this.flagUp) * Math.min(1, dt * 7);
    this.flag.visible = this.flagUp > 0.02;
    this.flag.scale.setScalar(this.flagUp);
    this.flag.position.set(0.2, this.tall * y - 0.35, -0.1);
    this.flag.rotation.y = -0.35 + Math.sin(time * 2.2 + this.page) * 0.22;
  }
}
