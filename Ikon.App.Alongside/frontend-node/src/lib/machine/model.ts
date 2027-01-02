import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';

export type PartName = 'power' | 'lid' | 'stone' | 'tank' | 'handle' | 'steam' | 'brew' | 'cup';

export interface MachineState {
  display: string;
  on: boolean;
  heating: boolean;
  lid: boolean;
  stone: boolean;
  tankOut: boolean;
  tankCrooked: boolean;
  steam: boolean;
  handleOut: boolean;
  cup: boolean;
}

export const NAMES: Record<PartName, string> = {
  power: 'Power',
  lid: 'Bean lid',
  stone: 'Stone',
  tank: 'Water tank',
  handle: 'Coffee handle',
  steam: 'Steam knob',
  brew: 'Coffee',
  cup: 'Cup',
};

const enamel = new THREE.MeshPhysicalMaterial({ color: '#17493c', roughness: 0.28, clearcoat: 0.8, clearcoatRoughness: 0.18 });
const chrome = new THREE.MeshStandardMaterial({ color: '#e9e6e1', roughness: 0.16, metalness: 1 });
const dark = new THREE.MeshStandardMaterial({ color: '#221b18', roughness: 0.5 });
const wood = new THREE.MeshStandardMaterial({ color: '#8a4b2a', roughness: 0.55 });
const cream = new THREE.MeshPhysicalMaterial({ color: '#fff4e4', roughness: 0.3, clearcoat: 0.5 });
const coffee = new THREE.MeshStandardMaterial({ color: '#4a2410', roughness: 0.25 });

const box = (w: number, h: number, d: number, r: number, material: THREE.Material) => new THREE.Mesh(new RoundedBoxGeometry(w, h, d, 5, r), material);
const tube = (top: number, bottom: number, h: number, material: THREE.Material, sides = 48) => new THREE.Mesh(new THREE.CylinderGeometry(top, bottom, h, sides), material);

/** The coffee machine: its parts, and how each of them moves to where the state says it is. */
export class MachineModel {
  readonly root = new THREE.Group();
  readonly parts = {} as Record<PartName, THREE.Group>;
  private readonly glow = {} as Record<PartName, number>;
  private readonly screen: HTMLCanvasElement;
  private readonly screenTexture: THREE.CanvasTexture;
  private readonly lamp: THREE.MeshStandardMaterial;
  private readonly brewLamp: THREE.MeshStandardMaterial;
  private readonly water: THREE.Mesh;
  private readonly fill: THREE.Mesh;
  private readonly streams: THREE.Mesh[] = [];
  private readonly puffs: THREE.Mesh[] = [];
  private readonly halo: THREE.Mesh;
  private shown = '';
  private pressed: Partial<Record<PartName, number>> = {};
  private effect = { name: '', at: -100 };
  private now = 0;

  constructor() {
    const base = box(2.5, 0.26, 2.1, 0.1, enamel);
    base.position.set(0, 0.13, 0.1);
    const grate = box(1.7, 0.05, 1.05, 0.02, chrome);
    grate.position.set(0, 0.275, 0.55);
    for (let i = 0; i < 9; i++) {
      const slot = box(0.05, 0.02, 0.9, 0.008, dark);
      slot.position.set(-0.68 + i * 0.17, 0.3, 0.55);
      this.root.add(slot);
    }
    const back = box(2.5, 2.3, 0.95, 0.16, enamel);
    back.position.set(0, 1.3, -0.45);
    const plate = box(1.9, 1.15, 0.04, 0.02, chrome);
    plate.position.set(0, 0.92, 0.03);
    const head = box(2.5, 0.92, 1.95, 0.2, enamel);
    head.position.set(0, 2.24, 0.05);
    const trim = box(2.52, 0.05, 1.97, 0.02, chrome);
    trim.position.set(0, 1.8, 0.05);
    const group = tube(0.36, 0.32, 0.26, chrome);
    group.position.set(0, 1.66, 0.55);
    const feet = [-1, 1].flatMap((x) => [-0.7, 0.9].map((z) => [x, z]));
    for (const [x, z] of feet) {
      const foot = tube(0.12, 0.1, 0.1, dark, 24);
      foot.position.set(x, -0.04, z);
      this.root.add(foot);
    }
    this.root.add(base, grate, back, plate, head, trim, group);

    // The front: display, buttons and knob
    this.screen = document.createElement('canvas');
    this.screen.width = 512;
    this.screen.height = 224;
    this.screenTexture = new THREE.CanvasTexture(this.screen);
    this.screenTexture.colorSpace = THREE.SRGBColorSpace;
    this.screenTexture.anisotropy = 4;
    const frame = box(0.86, 0.42, 0.06, 0.05, chrome);
    frame.position.set(-0.3, 2.27, 1.03);
    const glass = new THREE.Mesh(new THREE.PlaneGeometry(0.76, 0.33), new THREE.MeshBasicMaterial({ map: this.screenTexture, toneMapped: false }));
    glass.position.set(-0.3, 2.27, 1.064);
    this.root.add(frame, glass);

    this.lamp = new THREE.MeshStandardMaterial({ color: '#5a4a3f', emissive: '#ff6a2b', emissiveIntensity: 0, roughness: 0.4 });
    const power = this.part('power', -0.97, 2.27, 1.02);
    const ring = tube(0.17, 0.17, 0.1, chrome);
    const dot = tube(0.075, 0.075, 0.11, this.lamp);
    ring.rotation.x = dot.rotation.x = Math.PI / 2;
    dot.position.z = 0.012;
    power.add(ring, dot);

    this.brewLamp = new THREE.MeshStandardMaterial({ color: '#c43a20', emissive: '#ff4a20', emissiveIntensity: 0, roughness: 0.35 });
    const brew = this.part('brew', 0.45, 2.27, 1.02);
    const collar = tube(0.24, 0.24, 0.08, chrome);
    const cap = tube(0.185, 0.2, 0.13, this.brewLamp);
    collar.rotation.x = cap.rotation.x = Math.PI / 2;
    cap.position.z = 0.03;
    brew.add(collar, cap);

    const steam = this.part('steam', 0.96, 2.27, 1.02);
    const knob = tube(0.18, 0.2, 0.2, wood, 10);
    knob.rotation.x = Math.PI / 2;
    knob.position.z = 0.09;
    const mark = box(0.035, 0.13, 0.03, 0.01, cream);
    mark.position.set(0, 0.09, 0.19);
    steam.add(knob, mark);
    const wand = tube(0.035, 0.03, 1.05, chrome, 16);
    wand.position.set(0.98, 1.3, 0.92);
    wand.rotation.set(-0.12, 0, 0.1);
    this.root.add(wand);

    // The beans, on the top left
    const glassy = new THREE.MeshPhysicalMaterial({ color: '#f3ede2', roughness: 0.06, transparent: true, opacity: 0.3, side: THREE.DoubleSide, depthWrite: false });
    const hopper = tube(0.55, 0.4, 0.55, glassy);
    hopper.position.set(-0.55, 2.98, -0.1);
    const collar2 = tube(0.44, 0.46, 0.08, chrome);
    collar2.position.set(-0.55, 2.72, -0.1);
    this.root.add(collar2);
    const bean = new THREE.SphereGeometry(0.075, 10, 8);
    bean.scale(1, 0.62, 0.7);
    const beans = new THREE.InstancedMesh(bean, new THREE.MeshStandardMaterial({ color: '#5b2f18', roughness: 0.45 }), 190);
    const place = new THREE.Object3D();
    let seed = 7;
    const chance = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
    for (let i = 0; i < 190; i++) {
      const y = i < 110 ? 0.34 + chance() * 0.05 : chance() * 0.34;
      const r = (0.34 + (y / 0.55) * 0.15) * Math.sqrt(chance());
      const a = chance() * Math.PI * 2;
      place.position.set(-0.55 + Math.cos(a) * r, 2.76 + y, -0.1 + Math.sin(a) * r);
      place.rotation.set(chance() * 6, chance() * 6, chance() * 6);
      place.updateMatrix();
      beans.setMatrixAt(i, place.matrix);
    }
    this.root.add(beans);
    const stone = this.part('stone', -0.42, 3.17, 0.12);
    const pebble = new THREE.Mesh(new THREE.DodecahedronGeometry(0.12, 1), new THREE.MeshStandardMaterial({ color: '#aeb4bd', roughness: 0.75 }));
    pebble.scale.set(1.15, 0.8, 1);
    stone.add(pebble);
    this.root.add(hopper);
    const lid = this.part('lid', -0.55, 3.28, -0.65);
    const cover = tube(0.58, 0.58, 0.09, enamel);
    cover.position.set(0, 0, 0.55);
    const grip = new THREE.Mesh(new THREE.SphereGeometry(0.1, 24, 16), wood);
    grip.position.set(0, 0.11, 0.55);
    lid.add(cover, grip);

    // The water tank, on the right
    const tank = this.part('tank', 1.62, 0.3, -0.35);
    const shell = box(0.62, 2, 0.95, 0.1, new THREE.MeshPhysicalMaterial({ color: '#cfe6ea', roughness: 0.05, transparent: true, opacity: 0.34, depthWrite: false }));
    shell.position.y = 1;
    this.water = box(0.54, 1.45, 0.87, 0.07, new THREE.MeshPhysicalMaterial({ color: '#6fb5c4', roughness: 0.1, transparent: true, opacity: 0.55, depthWrite: false }));
    this.water.position.y = 0.78;
    const top = box(0.66, 0.12, 0.99, 0.05, enamel);
    top.position.y = 2.02;
    const loop = new THREE.Mesh(new THREE.TorusGeometry(0.2, 0.035, 12, 32, Math.PI), chrome);
    loop.position.y = 2.06;
    tank.add(this.water, shell, top, loop);
    const ledge = box(0.7, 0.24, 1.05, 0.08, enamel);
    ledge.position.set(1.58, 0.13, -0.35);
    this.root.add(ledge);

    // The coffee handle and the cup
    const handle = this.part('handle', 0, 1.47, 0.55);
    const basket = tube(0.34, 0.3, 0.17, chrome);
    const spout = tube(0.06, 0.05, 0.16, chrome, 20);
    spout.position.y = -0.15;
    const neck = tube(0.045, 0.05, 0.34, chrome, 20);
    neck.rotation.x = Math.PI / 2;
    neck.position.set(0, 0, 0.46);
    const hold = tube(0.085, 0.105, 0.62, wood, 24);
    hold.rotation.x = Math.PI / 2 + 0.12;
    hold.position.set(0, -0.03, 0.9);
    handle.add(basket, spout, neck, hold);
    const cup = this.part('cup', 0, 0.3, 0.55);
    const side = new THREE.Mesh(
      new THREE.LatheGeometry(
        [[0.001, 0.03], [0.17, 0.03], [0.24, 0.12], [0.29, 0.42], [0.265, 0.42], [0.215, 0.13], [0.15, 0.07], [0.001, 0.07]].map(([x, y]) => new THREE.Vector2(x, y)),
        48,
      ),
      cream,
    );
    const ear = new THREE.Mesh(new THREE.TorusGeometry(0.105, 0.028, 12, 32), cream);
    ear.position.set(0.33, 0.25, 0);
    const saucer = tube(0.42, 0.3, 0.04, cream);
    saucer.position.y = 0.02;
    this.fill = tube(0.255, 0.19, 0.02, coffee);
    cup.add(side, ear, saucer, this.fill);
    for (const x of [0]) {
      const stream = tube(0.018, 0.014, 0.75, coffee, 10);
      stream.position.set(x, 0.9, 0.55);
      this.streams.push(stream);
      this.root.add(stream);
    }
    const cloud = new THREE.SphereGeometry(0.1, 12, 10);
    for (let i = 0; i < 16; i++) {
      const puff = new THREE.Mesh(cloud, new THREE.MeshBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0, depthWrite: false }));
      this.puffs.push(puff);
      this.root.add(puff);
    }

    this.halo = new THREE.Mesh(new THREE.RingGeometry(0.9, 1, 64), new THREE.MeshBasicMaterial({ color: '#ff5a36', transparent: true, opacity: 0, depthTest: false, side: THREE.DoubleSide }));
    this.halo.renderOrder = 10;

    this.root.traverse((o) => {
      if (o instanceof THREE.Mesh && !(o.material as THREE.Material).transparent) o.castShadow = o.receiveShadow = true;
    });
    this.root.add(this.halo);
  }

  /** The middle of a part, where a hand would point. */
  anchor(name: PartName, into: THREE.Vector3): THREE.Vector3 {
    const at: Record<PartName, [number, number, number]> = {
      power: [0, 0, 0.08], lid: [0, 0.12, 0.55], stone: [0, 0, 0.05], tank: [0, 1.5, 0.48], handle: [0, 0, 0.95], steam: [0, 0, 0.2], brew: [0, 0, 0.1], cup: [0.05, 0.3, 0.28],
    };
    return this.parts[name].localToWorld(into.set(...at[name]));
  }

  press(name: PartName) {
    this.pressed[name] = this.now;
  }

  play(effect: string) {
    this.effect = { name: effect, at: this.now };
  }

  step(now: number, dt: number, s: MachineState, marked: PartName | '', hovered: PartName | '', camera: THREE.Camera) {
    this.now = now;
    const go = (from: number, to: number, speed = 9) => from + (to - from) * Math.min(1, dt * speed);
    const since = now - this.effect.at;
    const is = (name: string, seconds: number) => this.effect.name === name && since < seconds;
    const { lid, tank, handle, steam, power, brew, stone } = this.parts;

    lid.rotation.x = go(lid.rotation.x, s.lid ? -1.75 : 0);
    tank.position.y = go(tank.position.y, s.tankOut ? 1.15 : s.tankCrooked ? 0.36 : 0.3);
    tank.rotation.z = go(tank.rotation.z, s.tankOut ? -0.05 : s.tankCrooked ? -0.13 : 0);
    handle.position.z = go(handle.position.z, s.handleOut ? 1.25 : 0.55);
    handle.position.y = go(handle.position.y, s.handleOut ? 0.62 : 1.47);
    handle.rotation.y = go(handle.rotation.y, s.handleOut ? 0.7 : 0);
    steam.rotation.z = go(steam.rotation.z, s.steam ? -2.3 : 0, 6);
    stone.visible = s.stone;
    for (const [name, group] of [['power', power], ['brew', brew]] as const) {
      const ago = now - (this.pressed[name] ?? -9);
      group.position.z = 1.02 - (ago < 0.22 ? 0.05 * Math.sin((ago / 0.22) * Math.PI) : 0);
    }

    // Something is wrong as long as the lamp blinks
    const fault = s.on && !['READY', 'HEAT'].includes(s.display);
    this.lamp.emissiveIntensity = !s.on ? 0 : fault ? (Math.sin(now * 7) > 0 ? 2.4 : 0.2) : s.heating ? 1.1 + Math.sin(now * 3) * 0.7 : 1.7;
    this.brewLamp.emissiveIntensity = s.display === 'READY' ? 0.5 + Math.sin(now * 2.5) * 0.15 : 0;
    this.write(s, fault && Math.sin(now * 7) < -0.4);

    const shake = is('scream', 1.3) ? 0.02 : is('hum', 1.4) || is('brew', 3.4) ? 0.005 : is('locked', 0.25) ? 0.012 : is('cough', 0.6) ? 0.01 : 0;
    this.root.position.x = shake === 0 ? 0 : Math.sin(now * 95) * shake;

    const pours = (is('brew', 3.6) && since > 1.1) || (is('water', 1.6) && since > 0.1) || (is('cough', 0.6) && Math.sin(now * 40) > 0.3);
    for (const stream of this.streams) {
      stream.visible = pours;
      (stream.material as THREE.MeshStandardMaterial) = is('water', 2) ? (this.water.material as THREE.MeshPhysicalMaterial) : coffee;
    }
    const full = s.cup ? (is('brew', 3.6) ? Math.max(0, (since - 1.2) / 2.4) : 1) : 0;
    const level = full === 0 ? 0 : 0.09 + full * 0.27;
    this.fill.visible = level > 0;
    this.fill.position.y = level;
    this.fill.scale.setScalar(0.72 + full * 0.26);

    this.steamAway(now, s.steam && s.on && !s.tankOut && !s.tankCrooked && s.display !== 'E7', s.cup && !is('brew', 3) && s.display !== 'LO');

    for (const name of Object.keys(this.parts) as PartName[]) {
      const wanted = name === marked ? 0.42 + Math.sin(now * 5) * 0.25 : name === hovered ? 0.22 : 0;
      this.glow[name] = go(this.glow[name], wanted);
    }
    const where = marked || hovered;
    const ring = this.halo.material as THREE.MeshBasicMaterial;
    ring.opacity = go(ring.opacity, marked ? 0.95 : 0);
    if (where) {
      const size: Record<PartName, number> = { power: 0.27, lid: 0.45, stone: 0.24, tank: 0.6, handle: 0.42, steam: 0.32, brew: 0.34, cup: 0.5 };
      this.root.worldToLocal(this.anchor(where, this.halo.position));
      this.halo.scale.setScalar(size[where] * (1 + 0.07 * Math.sin(now * 5)));
      this.halo.quaternion.copy(camera.quaternion);
    }
    this.parts.cup.position.y = 0.3 + this.glow.cup * 0.05;
  }

  /** Steam leaves the pipe while its knob is open, and rises from a hot coffee. */
  private steamAway(now: number, fromPipe: boolean, fromCup: boolean) {
    this.puffs.forEach((puff, i) => {
      const material = puff.material as THREE.MeshBasicMaterial;
      const pipe = i < 11;
      const life = (now * (pipe ? 1.1 : 0.4) + i / (pipe ? 11 : 5)) % 1;
      if (pipe ? !fromPipe : !fromCup) {
        material.opacity *= 0.9;
        return;
      }
      const drift = Math.sin(i * 9.1 + now) * 0.1 * life;
      if (pipe) puff.position.set(1.03 + drift + life * 0.12, 0.78 - life * 0.42 + life * life * 0.5, 1 + life * 0.45);
      else puff.position.set(drift, 0.78 + life * 0.6, 0.62);
      puff.scale.setScalar((pipe ? 0.45 : 0.35) + life * (pipe ? 2 : 1));
      material.opacity = Math.sin(life * Math.PI) * (pipe ? 0.34 : 0.14);
    });
  }

  private write(s: MachineState, blank: boolean) {
    const text = blank ? '' : s.display;
    const key = `${s.on}${text}`;
    if (key === this.shown) return;
    this.shown = key;
    const g = this.screen.getContext('2d')!;
    g.fillStyle = s.on ? '#2a1408' : '#17110e';
    g.fillRect(0, 0, 512, 224);
    g.fillStyle = '#ffb25c';
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    g.font = `600 ${text.length > 3 ? 118 : 170}px "Familjen Grotesk", sans-serif`;
    g.fillText(text, 256, 122);
    this.screenTexture.needsUpdate = true;
  }

  private part(name: PartName, x: number, y: number, z: number): THREE.Group {
    const group = new THREE.Group();
    group.position.set(x, y, z);
    group.userData.part = name;
    this.parts[name] = group;
    this.glow[name] = 0;
    this.root.add(group);
    return group;
  }
}
