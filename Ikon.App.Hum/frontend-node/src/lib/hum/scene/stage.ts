import * as THREE from 'three';
import { PLAYERS } from '../players';
import { Hall, softDot } from './hall';
import { Puppet, type Mind } from './puppet';

interface PlayerLook {
  sound: string;
  isOut: boolean;
}

/** Where a player is on the page, for the button that lies over it. */
export interface Spot {
  x: number;
  y: number;
  width: number;
  height: number;
}

interface Spark {
  at: THREE.Vector3;
  color: THREE.Color;
  age: number;
  size: number;
}

type Place = [x: number, y: number, z: number];

// Drums, bass, chords, horn, reed: on a wide page side by side, on a tall one in two rows
const WIDE: Place[] = [[0, 0.34, -1.95], [-3.55, 0, -0.75], [3.4, 0, -0.6], [-1.75, 0, 0.35], [1.7, 0, 0.45]];
const TALL: Place[] = [[0, 0.34, -2.1], [-1.42, 0, -0.9], [1.42, 0, -0.8], [-0.72, 0, 1.15], [0.78, 0, 1.25]];
const SPARKS = 80;

/** The band on its stage. It moves to what is heard. */
export class Stage {
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(26, 1, 0.5, 90);
  private readonly puppets: Puppet[];
  private readonly holders: THREE.Group[];
  private readonly lamp: THREE.SpotLight;
  private readonly sparks: Spark[] = [];
  private readonly sparkMesh: THREE.Points;
  private readonly lookAt = new THREE.Vector3(0, 2, 12);
  private hall: Hall;
  private isWide = true;
  private size = { width: 1, height: 1 };
  private scale = 1;
  private time = 0;
  private readonly sparkedAt = PLAYERS.map(() => -1);

  constructor(canvas: HTMLCanvasElement, private readonly isLight: boolean, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    this.renderer.toneMapping = THREE.NeutralToneMapping;
    this.renderer.toneMappingExposure = 1.05;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;

    this.hall = new Hall(true);
    this.puppets = PLAYERS.map((_, i) => new Puppet(i, isLight ? 9 : 16));
    this.holders = this.puppets.map((p) => {
      const holder = new THREE.Group();
      holder.add(p.group);
      this.scene.add(holder);
      return holder;
    });

    const sun = new THREE.DirectionalLight('#FFE2B8', 2.5);
    sun.position.set(-4.5, 8.5, 8);
    sun.castShadow = true;
    sun.shadow.mapSize.setScalar(isLight ? 1024 : 2048);
    Object.assign(sun.shadow.camera, { left: -6, right: 6, top: 6, bottom: -5, near: 1, far: 24 });
    sun.shadow.bias = -0.0008;
    sun.shadow.normalBias = 0.03;
    sun.shadow.radius = 4;
    // The moon behind the band draws a warm edge around everybody
    const edges = [-1, 1].map((side) => {
      const edge = new THREE.DirectionalLight('#FF7A3C', 2.4);
      edge.position.set(side * 5, 3.6, -6);
      return edge;
    });
    this.lamp = new THREE.SpotLight('#FFE9C2', 60, 14, 0.24, 0.7, 1.4);
    this.lamp.position.set(0, 7, 5);
    this.scene.add(this.hall.group, sun, ...edges, new THREE.HemisphereLight('#BFE8E0', '#B9582A', 1.15), this.lamp, this.lamp.target);

    const points = new THREE.BufferGeometry();
    points.setAttribute('position', new THREE.BufferAttribute(new Float32Array(SPARKS * 3).fill(-99), 3));
    points.setAttribute('color', new THREE.BufferAttribute(new Float32Array(SPARKS * 3), 3));
    this.sparkMesh = new THREE.Points(points, new THREE.PointsMaterial({ map: softDot(), size: 0.42, vertexColors: true, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
    this.sparkMesh.frustumCulled = false;
    this.scene.add(this.sparkMesh);
    this.place();
    this.scene.environment = lampsAround(this.renderer);
    this.scene.environmentIntensity = 0.5;
  }

  /** @param top and bottom: pixels of the page that are covered by other things. */
  resize(width: number, height: number, top: number, bottom: number) {
    this.size = { width, height };
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, this.isLight ? 1.5 : 1.75) * this.scale);
    this.renderer.setSize(width, height, false);
    const isWide = width > height * 0.95;
    if (isWide !== this.isWide) {
      this.isWide = isWide;
      this.hall.group.removeFromParent();
      this.hall = new Hall(isWide);
      this.scene.add(this.hall.group);
      this.place();
    }
    // The band fills the free part of the page
    const free = Math.max(120, height - top - bottom);
    const [bandWide, bandHigh] = isWide ? [10.2, 3.5] : [4.75, 4.1];
    const tan = Math.tan(THREE.MathUtils.degToRad(this.camera.fov / 2));
    const perPixel = Math.max(bandWide / width, bandHigh / free);
    const away = (perPixel * height) / 2 / tan;
    this.camera.aspect = width / height;
    this.camera.position.set(0, 1.9 + away * (isWide ? 0.045 : 0.15), away);
    this.camera.lookAt(0, 1.25, 0);
    const shift = Math.round(height / 2 - (top + free / 2));
    this.camera.setViewOffset(width, height, 0, shift, width, height);
    this.camera.updateMatrixWorld();
  }

  /** Draws fewer pixels on a machine that can't keep up. */
  ease(top: number, bottom: number): boolean {
    if (this.scale < 0.62) return false;
    this.scale *= 0.84;
    this.resize(this.size.width, this.size.height, top, bottom);
    return true;
  }

  setPlayers(looks: PlayerLook[]) {
    looks.forEach((look, i) => {
      this.puppets[i].hold(look.sound);
      this.puppets[i].isOut = look.isOut;
    });
  }

  /** Who has the tune now. */
  setLead(player: number) {
    this.puppets.forEach((p, i) => (p.isLead = i === player));
  }

  prepare(player: number, pitch: number) {
    this.puppets[player].prepare(pitch);
  }

  hit(player: number, pitch: number, loud: number, seconds: number, color?: string) {
    const puppet = this.puppets[player];
    puppet.hit(pitch, loud, seconds);
    if (this.isCalm || (player === 0 && loud < 0.5)) return;
    // A chord is one light, not one for each of its notes
    if (this.time - this.sparkedAt[player] < 0.05) return;
    this.sparkedAt[player] = this.time;
    const from = this.holders[player].position;
    const high = player === 0 ? 1.4 : puppet.top - 0.25;
    const at = new THREE.Vector3(from.x + (Math.random() - 0.5) * 0.7, from.y + high, from.z + 0.3);
    this.sparks.push({ at, color: new THREE.Color(color ?? PLAYERS[player].color).lerp(new THREE.Color('#ffffff'), 0.25), age: 0, size: loud });
    if (this.sparks.length > SPARKS) this.sparks.shift();
  }

  /** Everybody jumps: the tune is theirs now. */
  cheer() {
    this.puppets.forEach((p, i) => window.setTimeout(() => p.jump(0.85 + (i % 2) * 0.15), i * 55));
  }

  spots(): Spot[] {
    const { width, height } = this.size;
    return this.puppets.map((puppet, i) => {
      const base = this.holders[i].position;
      const feet = new THREE.Vector3(base.x, base.y, base.z).project(this.camera);
      const head = new THREE.Vector3(base.x, base.y + puppet.top - 0.3, base.z).project(this.camera);
      const [y0, y1] = [((1 - head.y) / 2) * height, ((1 - feet.y) / 2) * height];
      return { x: ((feet.x + 1) / 2) * width, y: y0, width: (y1 - y0) * 0.68, height: y1 - y0 };
    });
  }

  frame(dt: number, mind: Omit<Mind, 'isCalm'>) {
    this.time += dt;
    const all = { ...mind, isCalm: this.isCalm };
    const lead = this.puppets.findIndex((p) => p.isLead && !p.isOut);
    const leadAt = lead < 0 ? null : this.holders[lead].position;
    // Everybody looks at the one with the tune now and then, and at the person who hums
    const want = mind.isListening || !leadAt || Math.sin(this.time * 0.5) > -0.2 ? new THREE.Vector3(0, 2.2, 14) : new THREE.Vector3(leadAt.x, 1.8, leadAt.z + 2.4);
    this.lookAt.lerp(want, 1 - Math.exp(-dt * 5));
    this.puppets.forEach((p) => p.update(dt, all, this.time, this.lookAt));
    this.hall.update(dt, this.time, mind.beat, mind.isPlaying, mind.isListening || !mind.isPlaying ? null : leadAt, this.isCalm);
    if (leadAt) {
      this.lamp.target.position.lerp(new THREE.Vector3(leadAt.x, leadAt.y + 1, leadAt.z), 1 - Math.exp(-dt * 5));
      this.lamp.position.x = this.lamp.target.position.x * 0.6;
    }
    this.moveSparks(dt);
    this.renderer.render(this.scene, this.camera);
  }

  close() {
    this.renderer.dispose();
  }

  private place() {
    (this.isWide ? WIDE : TALL).forEach((p, i) => this.holders[i].position.set(...p));
  }

  private moveSparks(dt: number) {
    const { position, color } = this.sparkMesh.geometry.attributes as Record<string, THREE.BufferAttribute>;
    for (let i = 0; i < SPARKS; i++) {
      const s = this.sparks[i];
      if (!s) {
        position.setXYZ(i, 0, -99, 0);
        continue;
      }
      s.age += dt;
      const light = Math.max(0, 1 - s.age / 1.5) * (0.35 + 0.65 * s.size);
      position.setXYZ(i, s.at.x + Math.sin(s.age * 4 + i) * 0.1, s.at.y + s.age * 0.95, s.at.z);
      color.setXYZ(i, s.color.r * light, s.color.g * light, s.color.b * light);
    }
    while (this.sparks.length && this.sparks[0].age > 1.5) this.sparks.shift();
    position.needsUpdate = true;
    color.needsUpdate = true;
  }
}

/** Something for brass to reflect: a dark room with a few warm lamps. */
function lampsAround(renderer: THREE.WebGLRenderer) {
  const room = new THREE.Scene();
  room.background = new THREE.Color('#123B39');
  const lamp = (color: string, x: number, y: number, z: number, w: number, h: number) => {
    const m = new THREE.Mesh(new THREE.PlaneGeometry(w, h), new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(6), side: THREE.DoubleSide }));
    m.position.set(x, y, z);
    m.lookAt(0, 0, 0);
    room.add(m);
  };
  lamp('#FFE6BE', -5, 5, 5, 4, 3);
  lamp('#FF9A55', 5, 2, -5, 5, 5);
  lamp('#FFF4DC', 4, 6, 4, 2, 2);
  const maker = new THREE.PMREMGenerator(renderer);
  const made = maker.fromScene(room, 0.03).texture;
  maker.dispose();
  return made;
}
