import * as THREE from 'three';
import { type Moment, STATION_COLORS, STATIONS } from '../state';

/** The colours of branding/brand.md. */
export const PAINT = {
  enamel: 0x1f9d8b,
  cream: 0xfbf3df,
  brass: 0xd9a441,
  red: 0xe2452f,
  ink: 0x12303a,
  wood: 0xb07a3e,
  steel: 0x5c6e78,
  skin: 0xf3c9a5,
  water: 0x2aa9d6,
};

const RADIUS = 1.6;
const HALF = 4;

/** Where a compartment is along the boat: the bow is to the right. */
export const spaceX = (space: number) => 3 - 2 * space;

const enamel = (color: number, shine = 60) => new THREE.MeshPhongMaterial({ color, shininess: shine, specular: 0x555555 });
const brass = () => new THREE.MeshPhongMaterial({ color: PAINT.brass, shininess: 120, specular: 0xfff0b0 });

function at<T extends THREE.Object3D>(thing: T, x: number, y: number, z: number): T {
  thing.position.set(x, y, z);
  return thing;
}

/** A little peg of a sailor in a jumper. */
class Sailor {
  readonly group = new THREE.Group();
  private readonly body: THREE.Mesh;
  private readonly bubble: THREE.Mesh;
  private phase = Math.random() * 6;
  /** Seconds for which the sailor still hops, after something good or a word of their own. */
  hops = 0;

  constructor(color: number, cap: number, size = 1) {
    this.body = at(new THREE.Mesh(new THREE.CapsuleGeometry(0.19, 0.22, 4, 12), enamel(color, 20)), 0, 0.3, 0);
    const head = at(new THREE.Mesh(new THREE.SphereGeometry(0.17, 16, 12), enamel(PAINT.skin, 10)), 0, 0.72, 0);
    const hat = at(new THREE.Mesh(new THREE.CylinderGeometry(0.15, 0.17, 0.09, 16), enamel(cap, 30)), 0, 0.87, 0);
    const eyes = [-0.06, 0.06].map((x) => at(new THREE.Mesh(new THREE.SphereGeometry(0.022, 8, 6), new THREE.MeshBasicMaterial({ color: PAINT.ink })), x, 0.74, 0.155));
    // The bubble that carries the sailor up and out when the hull gives way: nobody on this boat is ever hurt
    this.bubble = at(new THREE.Mesh(new THREE.SphereGeometry(0.62, 18, 14), new THREE.MeshPhongMaterial({ color: 0xdff6fb, transparent: true, opacity: 0.35, shininess: 200, specular: 0xffffff, depthWrite: false })), 0, 0.45, 0);
    this.bubble.visible = false;
    this.group.add(this.body, head, hat, ...eyes, this.bubble);
    this.group.scale.setScalar(size);
  }

  /** Rises in a bubble, for as many seconds as the hull has been gone. */
  escape(seconds: number, order: number) {
    this.bubble.visible = seconds > 0;
    if (seconds <= 0) return;
    const up = Math.max(0, seconds - 0.6 - order * 0.45);
    this.group.position.y = -0.58 + Math.min(3.1 + (order % 2) * 0.7, up * 0.85) + Math.sin(up * 1.3 + order) * 0.12;
    this.group.position.z = Math.min(1.2, up * 0.6) - 0.5;
    this.group.rotation.z = Math.sin(up * 2 + order) * 0.25;
  }

  frame(dt: number, busy: number) {
    this.phase += dt * (3 + busy * 6);
    this.hops = Math.max(0, this.hops - dt);
    const hop = this.hops > 0 ? Math.abs(Math.sin(this.phase * 2.2)) * 0.16 : 0;
    this.group.position.y = -0.58 + hop + Math.sin(this.phase) * 0.012;
    this.group.rotation.z = Math.sin(this.phase * 0.7) * (0.04 + busy * 0.1);
  }
}

function plate(text: string): { sprite: THREE.Sprite; paint: (color: string) => void } {
  const canvas = document.createElement('canvas');
  [canvas.width, canvas.height] = [256, 64];
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: texture, depthTest: false }));
  sprite.scale.set(1.3, 0.325, 1);
  sprite.renderOrder = 5;
  let painted = '';
  const paint = (color: string) => {
    if (color === painted) return;
    painted = color;
    const c = canvas.getContext('2d')!;
    c.clearRect(0, 0, 256, 64);
    c.fillStyle = '#8A5A1B';
    c.beginPath();
    c.roundRect(2, 2, 252, 60, 30);
    c.fill();
    c.fillStyle = color;
    c.beginPath();
    c.roundRect(7, 7, 242, 50, 25);
    c.fill();
    c.fillStyle = '#12303A';
    c.font = '34px Chango, sans-serif';
    c.textAlign = 'center';
    c.textBaseline = 'middle';
    c.fillText(text.toUpperCase(), 128, 35);
    texture.needsUpdate = true;
  };
  paint('#FBF3DF');
  return { sprite, paint };
}

/** The toy submarine, cut open along its length so that everybody can see in. */
export class Boat {
  readonly group = new THREE.Group();
  private readonly shell = new THREE.Group();
  private readonly screw = new THREE.Group();
  private readonly waters: THREE.Mesh[] = [];
  private readonly fires: THREE.Group[] = [];
  private readonly sprays: THREE.Group[] = [];
  private readonly lamps: THREE.MeshBasicMaterial[] = [];
  private readonly sailors: Sailor[] = [];
  private readonly captain = new Sailor(PAINT.cream, PAINT.ink, 1.12);
  private readonly plates: ReturnType<typeof plate>[] = [];
  private readonly glow: THREE.MeshBasicMaterial;
  private readonly rods: THREE.Mesh[] = [];
  private readonly sweep: THREE.Mesh;
  private readonly wheel: THREE.Mesh;
  private readonly beam: THREE.Mesh;
  private readonly planes: THREE.Mesh[] = [];
  private readonly rudder: THREE.Mesh;
  private time = 0;
  private crushed = 0;
  private gone = 0;

  constructor() {
    const { shell } = this;
    this.group.add(shell);

    // The half of the hull behind the cut, seen from the inside
    const points = Array.from({ length: 17 }, (_, i) => new THREE.Vector2(RADIUS - 0.06 * ((i - 8) / 8) ** 2, -HALF + i * 0.5));
    const half = new THREE.LatheGeometry(points, 28, Math.PI / 2, Math.PI).rotateZ(-Math.PI / 2);
    shell.add(new THREE.Mesh(half, new THREE.MeshPhongMaterial({ color: PAINT.cream, side: THREE.BackSide, shininess: 10 })));
    shell.add(new THREE.Mesh(half.clone().scale(1, 1.03, 1.03), enamel(PAINT.enamel)));

    // The cut itself: a thick enamel edge with a brass line
    for (const y of [RADIUS - 0.02, -RADIUS + 0.02]) {
      shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(HALF * 2, 0.16, 0.16), enamel(PAINT.enamel)), 0, y, 0));
      shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(HALF * 2, 0.04, 0.18), brass()), 0, y - Math.sign(y) * 0.09, 0));
    }

    // Nose and tail are whole
    const nose = at(new THREE.Mesh(new THREE.SphereGeometry(RADIUS * 1.02, 28, 20, 0, Math.PI * 2, 0, Math.PI / 2).rotateZ(-Math.PI / 2), enamel(PAINT.enamel)), HALF, 0, 0);
    nose.scale.x = 1.15;
    const tail = at(new THREE.Mesh(new THREE.ConeGeometry(RADIUS * 1.02, 2.6, 28).rotateZ(Math.PI / 2), enamel(PAINT.enamel)), -HALF - 1.3, 0, 0);
    shell.add(nose, tail);

    for (const x of [HALF, -HALF]) {
      shell.add(at(new THREE.Mesh(new THREE.TorusGeometry(RADIUS * 1.03, 0.09, 10, 40).rotateY(Math.PI / 2), brass()), x, 0, 0));
    }

    // A round window in the nose, with a brass rim
    const eye = new THREE.Group();
    eye.add(new THREE.Mesh(new THREE.TorusGeometry(0.42, 0.08, 10, 28), brass()));
    eye.add(at(new THREE.Mesh(new THREE.CircleGeometry(0.4, 24), new THREE.MeshPhongMaterial({ color: 0xbfeaf2, shininess: 200, specular: 0xffffff })), 0, 0, -0.02));
    eye.position.set(HALF + 0.85, 0.25, 1.23);
    eye.rotation.y = 0.62;
    shell.add(eye);

    // Fins, rudder and screw
    this.rudder = at(new THREE.Mesh(new THREE.BoxGeometry(0.8, 1.9, 0.08), enamel(PAINT.red)), -HALF - 1.7, 0, 0);
    shell.add(this.rudder);

    for (const [x, z] of [[-HALF - 1.6, 0.9], [-HALF - 1.6, -0.9], [HALF - 0.6, -1.9]]) {
      const fin = at(new THREE.Mesh(new THREE.BoxGeometry(0.75, 0.07, 1.1), enamel(PAINT.red)), x, 0, z);
      this.planes.push(fin);
      shell.add(fin);
    }

    this.screw.add(new THREE.Mesh(new THREE.SphereGeometry(0.2, 12, 10), brass()));

    for (let i = 0; i < 3; i++) {
      const blade = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.95, 0.3), brass());
      blade.geometry.translate(0, 0.5, 0);
      blade.rotation.x = (i * Math.PI * 2) / 3;
      blade.rotation.y = 0.5;
      this.screw.add(blade);
    }

    this.screw.position.set(-HALF - 2.7, 0, 0);
    shell.add(this.screw);

    // The tower, with the periscope
    const tower = at(new THREE.Mesh(new THREE.CapsuleGeometry(0.5, 1.1, 6, 16).rotateZ(Math.PI / 2), enamel(PAINT.enamel)), 1, RADIUS + 0.35, -0.55);
    tower.scale.set(1, 1.5, 1);
    shell.add(tower);
    shell.add(at(new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, 1.3, 10), brass()), 1.2, RADIUS + 1.5, -0.55));
    shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.12, 0.12), brass()), 1.3, RADIUS + 2.1, -0.55));
    shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(1.5, 0.12, 1.02), enamel(PAINT.cream)), 1, RADIUS + 0.55, -0.55));

    // Deck, and the walls between the compartments, each with a round door
    shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(HALF * 2, 0.08, 1.5), enamel(PAINT.wood, 15)), 0, -0.62, -0.75));

    for (const x of [-2, 0, 2]) {
      shell.add(at(new THREE.Mesh(new THREE.CircleGeometry(RADIUS - 0.03, 28, Math.PI / 2, Math.PI).rotateY(-Math.PI / 2), new THREE.MeshPhongMaterial({ color: 0xe9d9b0, side: THREE.DoubleSide })), x, 0, 0));
      shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(0.12, RADIUS * 2 - 0.1, 0.12), enamel(PAINT.enamel)), x, 0, 0));
      shell.add(at(new THREE.Mesh(new THREE.TorusGeometry(0.36, 0.05, 8, 24).rotateY(Math.PI / 2), brass()), x, -0.1, -0.75));
    }

    // Lamps, portholes in the back wall, and a name plate for each station
    for (let space = 0; space < 4; space++) {
      const x = spaceX(space);
      const lamp = new THREE.MeshBasicMaterial({ color: 0xfff2b8 });
      this.lamps.push(lamp);
      shell.add(at(new THREE.Mesh(new THREE.SphereGeometry(0.11, 12, 10), lamp), x, 1.32, -0.6));
      shell.add(at(new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.2, 6), brass()), x, 1.46, -0.6));
      shell.add(at(new THREE.Mesh(new THREE.TorusGeometry(0.2, 0.045, 8, 22), brass()), x + 0.55, 0.7, -1.36));
      shell.add(at(new THREE.Mesh(new THREE.CircleGeometry(0.19, 20), new THREE.MeshBasicMaterial({ color: 0x5fd0e6 })), x + 0.55, 0.7, -1.37));
    }

    // Bow: the sonar desk with its round green screen
    shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(0.7, 0.62, 0.5), enamel(PAINT.cream)), 3.35, -0.27, -1));
    shell.add(at(new THREE.Mesh(new THREE.CircleGeometry(0.2, 24), new THREE.MeshBasicMaterial({ color: 0x0c3b2c })), 3.35, -0.2, -0.74));
    this.sweep = at(new THREE.Mesh(new THREE.PlaneGeometry(0.03, 0.19).translate(0, 0.095, 0), new THREE.MeshBasicMaterial({ color: 0x7dffb0 })), 3.35, -0.2, -0.73);
    shell.add(this.sweep, at(new THREE.Mesh(new THREE.TorusGeometry(0.21, 0.03, 8, 24), brass()), 3.35, -0.2, -0.74));

    // Control room: the wheel on its post, and the periscope coming down
    shell.add(at(new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.07, 0.6, 10), brass()), 1.55, -0.3, -0.8));
    this.wheel = at(new THREE.Mesh(new THREE.TorusGeometry(0.27, 0.04, 8, 24), brass()), 1.55, 0.08, -0.74);
    shell.add(this.wheel, at(new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.06, 2.1, 10), brass()), 1.2, 0.5, -1.05));

    // Reactor: a kettle of a thing with a glowing belt, and three rods on top
    this.glow = new THREE.MeshBasicMaterial({ color: 0x35d6c0 });
    shell.add(at(new THREE.Mesh(new THREE.CylinderGeometry(0.5, 0.56, 1.25, 24), enamel(PAINT.steel, 90)), -0.9, 0.03, -0.85));
    shell.add(at(new THREE.Mesh(new THREE.CylinderGeometry(0.53, 0.56, 0.26, 24), this.glow), -0.9, -0.05, -0.85));
    shell.add(at(new THREE.Mesh(new THREE.SphereGeometry(0.5, 20, 10, 0, Math.PI * 2, 0, Math.PI / 2), enamel(PAINT.steel, 90)), -0.9, 0.65, -0.85));

    for (let i = 0; i < 3; i++) {
      const rod = at(new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.035, 0.6, 8), enamel(PAINT.red)), -1.1 + i * 0.2, 1.2, -0.85);
      this.rods.push(rod);
      shell.add(rod);
    }

    // Stern: the motor, and the pump with its rocking beam
    shell.add(at(new THREE.Mesh(new THREE.CylinderGeometry(0.36, 0.36, 0.85, 20).rotateZ(Math.PI / 2), new THREE.MeshPhongMaterial({ color: 0xc8703a, shininess: 100 })), -3.45, -0.2, -1));
    shell.add(at(new THREE.Mesh(new THREE.BoxGeometry(0.34, 0.5, 0.34), enamel(PAINT.enamel)), -2.55, -0.33, -1));
    this.beam = at(new THREE.Mesh(new THREE.BoxGeometry(0.62, 0.06, 0.08), brass()), -2.55, 0, -1);
    shell.add(this.beam);

    // Water, fire and spray for each compartment
    for (let space = 0; space < 4; space++) {
      const x = spaceX(space);
      const water = new THREE.Mesh(new THREE.BoxGeometry(1.88, 3.1, 1.52).translate(0, 1.55, 0), new THREE.MeshPhongMaterial({ color: PAINT.water, transparent: true, opacity: 0.6, shininess: 120, depthWrite: false }));
      water.position.set(x, -1.56, -0.74);
      water.renderOrder = 3;
      this.waters.push(water);
      shell.add(water);

      const fire = new THREE.Group();

      for (let i = 0; i < 4; i++) {
        const flame = new THREE.Mesh(new THREE.ConeGeometry(0.16, 0.55, 8).translate(0, 0.27, 0), new THREE.MeshBasicMaterial({ color: i % 2 ? 0xffc93a : 0xff6a1f }));
        flame.position.set(-0.45 + i * 0.3, 0, (i % 2) * 0.18);
        fire.add(flame);
      }

      fire.position.set(x, -0.58, -0.55);
      this.fires.push(fire);
      shell.add(fire);

      const spray = new THREE.Group();

      for (let i = 0; i < 7; i++) {
        spray.add(new THREE.Mesh(new THREE.SphereGeometry(0.05, 6, 5), new THREE.MeshBasicMaterial({ color: 0xdff6fb })));
      }

      spray.position.set(x - 0.6, 1.05, -1.2);
      this.sprays.push(spray);
      shell.add(spray);
      const sign = plate(STATIONS[[2, 0, 1, 3][space]]);
      sign.sprite.position.set(x, -2.05, 0);
      this.plates[[2, 0, 1, 3][space]] = sign;
      shell.add(sign.sprite);
    }

    // The crew: sonar in the bow, the helm at the wheel, the engine hand by the reactor, and repairs wherever they are needed
    const posts: [number, number][] = [[1.15, -0.55], [-1.7, -0.45], [2.75, -0.6], [-3, -0.3]];
    posts.forEach(([x, z], station) => {
      const sailor = new Sailor(new THREE.Color(STATION_COLORS[station]).getHex(), PAINT.ink);
      sailor.group.position.set(x, -0.58, z);
      this.sailors.push(sailor);
      this.group.add(sailor.group);
    });
    this.captain.group.position.set(0.5, -0.58, -0.95);
    this.group.add(this.captain.group);
  }

  /** A good moment for a station: its sailor hops. Station 4 is the captain, who hops when he begins to speak. */
  hop(station: number, seconds: number) {
    const sailor = station === 4 ? this.captain : this.sailors[station];
    if (sailor) sailor.hops = seconds;
  }

  setHolders(holders: number[]) {
    holders.forEach((holder, station) => this.plates[station]?.paint(holder > 0 ? STATION_COLORS[station] : '#FBF3DF'));
  }

  frame(dt: number, m: Moment) {
    this.time += dt;
    const t = this.time;
    const isOver = m.ending === 'crushed';
    this.crushed = Math.min(1, this.crushed + (isOver ? dt * 0.9 : -this.crushed));
    this.gone = isOver ? this.gone + dt : 0;
    this.group.rotation.z = (m.pitch * Math.PI) / 180;
    this.group.rotation.x = (m.roll * Math.PI) / 180 + Math.sin(t * 0.8) * 0.012;

    // A hull that gives way folds in on itself
    const squeeze = 1 - this.crushed * 0.45;
    this.shell.scale.set(1 - this.crushed * 0.12, squeeze, squeeze);
    this.shell.rotation.x = this.crushed * Math.sin(t * 30) * 0.03;

    this.screw.rotation.x -= dt * (1.5 + m.speed * 2.2);
    this.rudder.rotation.y = -m.levers.rudder * 0.5;
    this.planes.forEach((fin) => (fin.rotation.z = m.levers.planes * 0.4));
    this.wheel.rotation.z = -m.levers.rudder * 2.2;
    this.sweep.rotation.z = (-m.levers.bearing * Math.PI) / 180;
    this.beam.rotation.z = m.pumpPower > 0.5 ? Math.sin(t * 9) * 0.35 : 0;
    const isDark = m.scramLeft > 0 || isOver;
    const hot = Math.min(1, Math.max(0, (m.heat - 40) / 60));
    this.glow.color.setRGB(isDark ? 0.15 : 0.2 + hot * 0.8, isDark ? 0.2 : 0.84 - hot * 0.6, isDark ? 0.25 : 0.75 - hot * 0.65);
    this.rods.forEach((rod, i) => (rod.position.y = 1.2 + (m.scramLeft > 0 ? 0 : m.levers.rods) * 0.35 + Math.sin(t * 2 + i) * 0.01));

    m.spaces.forEach((space, i) => {
      const water = this.waters[i];
      water.visible = space.water > 0.004;
      water.scale.y = Math.max(0.004, space.water) * (1 + Math.sin(t * 2.3 + i) * 0.015);
      const fire = this.fires[i];
      fire.visible = space.fire > 0;
      fire.children.forEach((flame, n) => flame.scale.set(1, (0.5 + space.fire * 1.5) * (0.75 + 0.35 * Math.sin(t * 17 + n * 2.1)), 1));
      const spray = this.sprays[i];
      spray.visible = space.leak > 0 && !isOver;
      spray.children.forEach((drop, n) => {
        const age = (t * 1.6 + n / 7) % 1;
        drop.position.set(age * (0.5 + space.leak * 0.8), -age * age * 1.5, age * 0.4);
      });
      const flicker = space.fire > 0 ? 0.6 + 0.4 * Math.sin(t * 23 + i) : 1;
      this.lamps[i].color.setRGB(isDark ? 0.9 : flicker, isDark ? 0.15 : 0.95 * flicker, isDark ? 0.1 : 0.72 * flicker);
    });

    const repairs = this.sailors[3];
    repairs.group.position.x = 3 - 2 * m.repairsAt - 0.35;
    const busy = [Math.abs(m.levers.rudder) + Math.abs(m.levers.planes) > 0.2 ? 0.5 : 0, m.heat > 80 ? 1 : 0.1, m.listened >= 0 ? 0.6 : 0.1, m.levers.patch + m.levers.douse > 0 && m.repairsThere > 0 ? 1 : 0.1];
    this.sailors.forEach((sailor, i) => sailor.frame(dt, m.ending === 'surfaced' ? 1 : busy[i]));
    this.captain.frame(dt, 0);

    if (m.ending === 'surfaced') {
      this.sailors.forEach((sailor) => (sailor.hops = 1));
      this.captain.hops = 1;
    }

    [...this.sailors, this.captain].forEach((sailor, order) => sailor.escape(this.gone, order));

    if (!isOver) {
      this.sailors.forEach((sailor, i) => (sailor.group.position.z = [-0.55, -0.45, -0.6, -0.3][i]));
      this.captain.group.position.z = -0.95;
    }
  }
}
