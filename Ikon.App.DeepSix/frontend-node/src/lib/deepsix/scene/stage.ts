import * as THREE from 'three';
import { bearingTo, type CueName, type Moment, turn } from '../state';
import { Boat, PAINT, spaceX } from './boat';

export const QUALITY = { full: { pixels: 2, snow: 260, bubbles: 70, isSmooth: true }, light: { pixels: 1.5, snow: 120, bubbles: 40, isSmooth: false } };
export type Quality = (typeof QUALITY)[keyof typeof QUALITY];

/** Metres of sea for each unit of the picture. The boat is drawn far bigger than that, as a toy is. */
const METRES = 4;

/** Metres along the chart for each unit of the picture, for the things out in the sea. */
const FAR = 22;

const SHALLOW = new THREE.Color(0x3cc6de);
const DEEP = new THREE.Color(0x06283a);

function vertical(top: number, bottom: number, stops: [number, number][]): THREE.Mesh {
  const geometry = new THREE.PlaneGeometry(900, top - bottom, 1, stops.length - 1);
  const colors: number[] = [];
  const position = geometry.attributes.position;

  for (let i = 0; i < position.count; i++) {
    const share = 1 - (position.getY(i) + (top - bottom) / 2) / (top - bottom);
    const [, hex] = stops.reduce((best, stop) => (Math.abs(stop[0] - share) < Math.abs(best[0] - share) ? stop : best));
    const color = new THREE.Color(hex);
    colors.push(color.r, color.g, color.b);
  }

  geometry.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
  geometry.translate(0, (top + bottom) / 2, 0);
  return new THREE.Mesh(geometry, new THREE.MeshBasicMaterial({ vertexColors: true, fog: false, depthWrite: false }));
}

/** Draws the boat in its sea. It decides nothing: every number comes from the server. */
export class Stage {
  /** Frames a second, smoothed, for whoever measures. */
  rate = 60;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(30, 1, 0.1, 400);
  private readonly boat = new Boat();
  private readonly world = new THREE.Group();
  private readonly surface: THREE.Mesh;
  private readonly sky: THREE.Mesh;
  private readonly storm: THREE.Mesh;
  private readonly sun: THREE.Mesh;
  private readonly glare: THREE.Mesh;
  private readonly clouds = new THREE.Group();
  private readonly duck = new THREE.Group();
  private readonly bed: THREE.Mesh;
  private readonly snow: THREE.Points;
  private readonly bubbles: THREE.InstancedMesh;
  private readonly bubbleAt: { x: number; y: number; z: number; speed: number; size: number }[] = [];
  private readonly shafts: THREE.Mesh[] = [];
  private readonly things: THREE.Group[] = [];
  private readonly flash: THREE.Mesh;
  private readonly sunlight: THREE.DirectionalLight;
  private readonly fill: THREE.HemisphereLight;
  private pixels: number;
  private slow = 0;
  private time = 0;
  private shake = 0;
  private burst = 0;
  private over = 0;
  private wreckDeep = 150;
  private size = { w: 1, h: 1, left: 0, right: 0, top: 0, bottom: 0 };
  private readonly matrix = new THREE.Matrix4();

  constructor(canvas: HTMLCanvasElement, quality: Quality, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: quality.isSmooth, powerPreference: 'high-performance' });
    this.pixels = Math.min(window.devicePixelRatio || 1, quality.pixels);
    this.renderer.setPixelRatio(this.pixels);
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    const { scene, world } = this;
    scene.fog = new THREE.Fog(SHALLOW.getHex(), 26, 120);
    this.fill = new THREE.HemisphereLight(0xdff6ff, 0x1c5a6a, 1.5);
    this.sunlight = new THREE.DirectionalLight(0xfff4d6, 1.6);
    this.sunlight.position.set(3, 9, 8);
    scene.add(this.fill, this.sunlight, this.boat.group, world);

    // Everything in "world" hangs from the surface, which is at height 0 there
    world.add(vertical(0, -100, [[0, 0x3cc6de], [0.12, 0x1aa7c4], [0.4, 0x0f6f8f], [0.7, 0x0a4660], [1, 0x06283a]]).translateZ(-70));
    this.sky = vertical(70, 0, [[0, 0x8fd6ef], [0.6, 0xcdeef3], [1, 0xfff1c9]]).translateZ(-71);
    this.storm = vertical(70, 0, [[0, 0x39424c], [0.7, 0x6c7780], [1, 0x8d969b]]).translateZ(-70.5);
    (this.storm.material as THREE.MeshBasicMaterial).transparent = true;
    this.sun = new THREE.Mesh(new THREE.CircleGeometry(5, 40), new THREE.MeshBasicMaterial({ color: 0xffd84a, fog: false }));
    this.sun.position.set(14, 15, -69);
    this.glare = vertical(70, 0, [[0, 0x7fe3f2], [0.7, 0x5fd6ea], [1, 0x3cc6de]]).translateZ(-69.5);
    world.add(this.sky, this.sun, this.storm, this.glare, this.clouds);

    const white = new THREE.MeshBasicMaterial({ color: 0xffffff, fog: false });

    for (let i = 0; i < 5; i++) {
      for (let puff = 0; puff < 4; puff++) {
        const cloud = new THREE.Mesh(new THREE.SphereGeometry(1.5 + ((i + puff) % 3) * 0.6, 14, 10), white);
        cloud.scale.set(1.5, 0.8, 1);
        cloud.position.set(-36 + i * 18 + puff * 2.1, 9 + (i % 2) * 4.5 + (puff % 2) * 0.7, -68);
        this.clouds.add(cloud);
      }
    }

    const halo = new THREE.Mesh(new THREE.CircleGeometry(8.5, 40), new THREE.MeshBasicMaterial({ color: 0xfff3b0, transparent: true, opacity: 0.45, fog: false, depthWrite: false }));
    halo.position.set(14, 15, -69.2);
    this.clouds.add(halo);

    // The sea is cut open along the same line as the boat: the water is behind the cut, and nothing is in front of it
    this.surface = new THREE.Mesh(new THREE.PlaneGeometry(300, 80, 60, 16).rotateX(-Math.PI / 2), new THREE.MeshPhongMaterial({ color: 0x7fe0f0, transparent: true, opacity: 0.72, side: THREE.DoubleSide, shininess: 140, specular: 0xffffff, flatShading: true }));
    this.surface.position.z = -40;
    world.add(this.surface);

    // The bathtub's own duck rides the waves where the boat comes up
    const yellow = new THREE.MeshPhongMaterial({ color: 0xffd23a, shininess: 80 });
    const body = new THREE.Mesh(new THREE.SphereGeometry(0.9, 18, 14), yellow);
    body.scale.set(1.25, 0.85, 1);
    const head = new THREE.Mesh(new THREE.SphereGeometry(0.55, 16, 12), yellow);
    head.position.set(0.75, 0.85, 0);
    const beak = new THREE.Mesh(new THREE.ConeGeometry(0.2, 0.45, 10).rotateZ(-Math.PI / 2), new THREE.MeshPhongMaterial({ color: PAINT.red }));
    beak.position.set(1.4, 0.8, 0);
    const eye = new THREE.Mesh(new THREE.SphereGeometry(0.08, 8, 6), new THREE.MeshBasicMaterial({ color: PAINT.ink }));
    eye.position.set(0.95, 1, 0.42);
    this.duck.add(body, head, beak, eye);
    this.duck.position.set(-9.5, 0.35, -4);
    world.add(this.duck);

    this.bed = new THREE.Mesh(new THREE.PlaneGeometry(300, 120, 40, 12).rotateX(-Math.PI / 2), new THREE.MeshPhongMaterial({ color: 0xcdb27a, flatShading: true, shininess: 5 }));
    const sand = this.bed.geometry.attributes.position;

    for (let i = 0; i < sand.count; i++) {
      sand.setY(i, Math.sin(sand.getX(i) * 0.3) * 0.5 + Math.cos(sand.getZ(i) * 0.4 + sand.getX(i) * 0.1) * 0.6);
    }

    this.bed.geometry.computeVertexNormals();
    this.bed.position.z = -30;
    world.add(this.bed);

    for (let i = 0; i < 4; i++) {
      const shaft = new THREE.Mesh(new THREE.PlaneGeometry(1.2 + i * 0.5, 60), new THREE.MeshBasicMaterial({ color: 0xfff7cf, transparent: true, opacity: 0.05, blending: THREE.AdditiveBlending, depthWrite: false, fog: false }));
      shaft.position.set(-14 + i * 9, -28, -12 - i * 3);
      shaft.rotation.z = 0.28;
      this.shafts.push(shaft);
      world.add(shaft);
    }

    const flakes = new Float32Array(quality.snow * 3);

    for (let i = 0; i < quality.snow; i++) {
      flakes.set([(Math.random() - 0.5) * 60, (Math.random() - 0.5) * 30, -18 + Math.random() * 22], i * 3);
    }

    const flake = new THREE.BufferGeometry();
    flake.setAttribute('position', new THREE.BufferAttribute(flakes, 3));
    this.snow = new THREE.Points(flake, new THREE.PointsMaterial({ color: 0xdff6fb, size: 0.09, transparent: true, opacity: 0.7, depthWrite: false }));
    scene.add(this.snow);

    this.bubbles = new THREE.InstancedMesh(new THREE.SphereGeometry(1, 8, 6), new THREE.MeshPhongMaterial({ color: 0xe9fbff, transparent: true, opacity: 0.75, shininess: 200 }), quality.bubbles);
    this.bubbles.frustumCulled = false;

    for (let i = 0; i < quality.bubbles; i++) {
      this.bubbleAt.push({ x: -7, y: -50, z: 0, speed: 1, size: 0 });
    }

    scene.add(this.bubbles);
    this.flash = new THREE.Mesh(new THREE.SphereGeometry(1, 20, 14), new THREE.MeshBasicMaterial({ color: 0xffffff, transparent: true, opacity: 0, depthWrite: false, fog: false }));
    scene.add(this.flash);
    this.things = [this.patrol(), this.whale(), this.wreck(), this.rocks()];
    this.things.forEach((thing) => world.add(thing));
  }

  /** A new dive begins. */
  begin() {
    this.shake = 0;
    this.burst = 0;
    this.over = 0;
  }

  setHolders(holders: number[]) {
    this.boat.setHolders(holders);
  }

  /** How much of the canvas the panels cover, as shares of its width and height: the boat is put in the middle of what is left. */
  resize(w: number, h: number, inset: { left?: number; right?: number; top?: number; bottom?: number } = {}) {
    this.size = { w, h, left: inset.left ?? 0, right: inset.right ?? 0, top: inset.top ?? 0, bottom: inset.bottom ?? 0 };
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / Math.max(1, h);
    this.camera.updateProjectionMatrix();
  }

  cue(name: CueName, where: number, value: number) {
    switch (name) {
      case 'charge':
      case 'rockHit':
      case 'bottomHit':
        this.shake = 0.7 + value * 0.5;
        this.burst = 1;
        this.flash.position.set(-3 + Math.random() * 6, 5 + Math.random() * 2, -2);
        break;
      case 'hullGroan':
        this.shake = Math.max(this.shake, 0.15 + value * 0.3);
        break;
      case 'leakPatched':
      case 'fireOut':
        this.boat.hop(3, 1.6);
        break;
      case 'namedRight':
        this.boat.hop(2, 1.6);
        break;
      case 'captain':
        this.boat.hop(4, 1.2);
        break;
      case 'leakSprung':
        this.shake = Math.max(this.shake, 0.2);
        this.emit(spaceX(where), 0.5, 6);
        break;
    }
  }

  frame(dt: number, m: Moment) {
    this.time += dt;
    const t = this.time;
    this.rate += (1 / Math.max(dt, 0.001) - this.rate) * 0.05;
    this.tune(dt);
    const { world, boat } = this;
    const isOver = m.ending !== 'none';
    this.over = isOver ? this.over + dt : 0;
    boat.frame(dt, m);

    // A hull that has given way sinks out of the light. One that is up rides a little higher than the water
    const lift = m.ending === 'surfaced' ? Math.min(1, this.over * 0.6) * 1.5 : 0;
    boat.group.position.y = lift + (m.ending === 'crushed' ? -Math.min(1.2, this.over * 0.5) : 0) + (m.depth < 3 ? Math.sin(t * 1.3) * 0.12 * (1 + m.storm * 3) : 0);
    const top = m.depth / METRES + 1.75;
    world.position.y = top;

    const deep = Math.min(1, m.depth / 240);
    const color = SHALLOW.clone().lerp(DEEP, Math.pow(deep, 0.7));
    (this.scene.fog as THREE.Fog).color.copy(color);
    this.renderer.setClearColor(color);
    this.fill.intensity = 1.5 - deep * 0.7;
    this.sunlight.intensity = 1.6 - deep * 1.1;
    (this.storm.material as THREE.MeshBasicMaterial).opacity = Math.min(1, m.storm * 1.6);
    // From below, the surface is a bright ceiling. The sky is only there for a boat that is up
    const isUp = m.depth < 2.5;
    this.glare.visible = !isUp;
    this.clouds.visible = isUp && m.storm < 0.1;
    this.sun.visible = isUp && m.storm < 0.1;

    // Waves: a ripple on a calm day, and hills in a storm
    const height = 0.12 + m.storm * 1.1;
    const waves = this.surface.geometry.attributes.position;

    for (let i = 0; i < waves.count; i++) {
      waves.setY(i, Math.sin(waves.getX(i) * 0.35 + t * 1.4) * height + Math.cos(waves.getZ(i) * 0.5 + t * 1.1) * height * 0.6);
    }

    waves.needsUpdate = true;
    this.duck.position.y = 0.35 + Math.sin(this.duck.position.x * 0.35 + t * 1.4) * height;
    this.duck.rotation.z = Math.cos(t * 1.4) * (0.08 + m.storm * 0.3);
    // A hull that has given way comes to rest, so the sea bed rises to meet it
    const settled = m.ending === 'crushed' ? Math.min(1, this.over / 2.5) : 0;
    this.bed.position.y = (-m.seabed / METRES - 1.7) * (1 - settled) + (-3.1 - top) * settled;
    this.shafts.forEach((shaft, i) => ((shaft.material as THREE.MeshBasicMaterial).opacity = Math.max(0, 0.07 - deep * 0.3) * (0.7 + 0.3 * Math.sin(t * 0.5 + i))));
    this.drift(dt, m);
    this.place(m, t);

    this.burst = Math.max(0, this.burst - dt * 1.6);
    this.flash.scale.setScalar(1 + (1 - this.burst) * 9);
    (this.flash.material as THREE.MeshBasicMaterial).opacity = this.burst * 0.8;
    this.shake = Math.max(0, this.shake - dt * 1.4);

    // The camera looks at the middle of the part of the canvas that no panel covers
    // When the dive is over the panels are gone, and the result lies along the bottom
    const ended = Math.min(1, this.over * 0.7);
    const left = this.size.left * (1 - ended);
    const right = this.size.right * (1 - ended);
    const above = this.size.top * (1 - ended);
    const bottom = this.size.bottom + (0.3 - this.size.bottom) * ended;
    const free = Math.max(0.2, 1 - left - right);
    const fits = 15.5 / (2 * Math.tan((this.camera.fov * Math.PI) / 360) * this.camera.aspect * free);
    const distance = Math.max(19, fits) + (m.ending === 'surfaced' ? Math.min(6, this.over * 2) : 0);
    const wide = 2 * Math.tan((this.camera.fov * Math.PI) / 360) * distance;
    const aside = ((right - left) / 2) * wide * this.camera.aspect;
    const up = ((above - bottom) / 2) * wide;
    const jolt = this.isCalm ? 0 : this.shake;
    this.camera.position.set(aside - 0.6 + (Math.random() - 0.5) * jolt, up + 0.9 + (Math.random() - 0.5) * jolt + (m.ending === 'surfaced' ? Math.min(1.6, this.over) : 0), distance);
    this.camera.lookAt(aside - 0.6, up + (m.ending === 'surfaced' ? Math.min(2, this.over * 0.8) : 0), 0);
    this.renderer.render(this.scene, this.camera);
  }

  close() {
    this.renderer.dispose();
  }

  /** A machine that cannot keep up gets fewer pixels. */
  private tune(dt: number) {
    this.slow = this.rate < 48 ? this.slow + dt : 0;

    if (this.slow > 2.5 && this.pixels > 0.75) {
      this.pixels = Math.max(0.75, this.pixels * 0.8);
      this.renderer.setPixelRatio(this.pixels);
      this.slow = 0;
    }
  }

  private emit(x: number, y: number, count: number) {
    let made = 0;

    for (const bubble of this.bubbleAt) {
      if (made >= count) break;
      if (bubble.size > 0) continue;
      Object.assign(bubble, { x: x + (Math.random() - 0.5) * 0.8, y: y + Math.random() * 0.5, z: 0.4 + Math.random() * 1.2, speed: 1.4 + Math.random() * 1.6, size: 0.05 + Math.random() * 0.1 });
      made++;
    }
  }

  /** Flakes drift past and bubbles rise, faster the faster the boat goes. */
  private drift(dt: number, m: Moment) {
    const flakes = this.snow.geometry.attributes.position;
    const back = (0.4 + m.speed * 0.5144 * 1.2) * dt;

    for (let i = 0; i < flakes.count; i++) {
      let x = flakes.getX(i) - back;
      let y = flakes.getY(i) + (m.sink / METRES) * 3 * dt - 0.05 * dt;
      if (x < -30) x += 60;
      if (y > 15) y -= 30;
      if (y < -15) y += 30;
      flakes.setXYZ(i, x, y, flakes.getZ(i));
    }

    flakes.needsUpdate = true;
    this.snow.visible = m.depth > 4;
    if (m.ending === 'none' && Math.random() < dt * (2 + m.speed * 1.5)) this.emit(-7, 0, 1);
    if (m.ending === 'crushed' && this.over < 3) this.emit((Math.random() - 0.5) * 8, 0, 4);
    if (m.levers.ballast < -0.3 && Math.random() < dt * 14) this.emit((Math.random() - 0.5) * 7, -1.6, 1);
    const surface = m.depth / METRES + 1.75;

    this.bubbleAt.forEach((bubble, i) => {
      if (bubble.size > 0) {
        bubble.y += bubble.speed * dt;
        bubble.x -= back * 0.6;
        if (bubble.y > surface || bubble.y > 16) bubble.size = 0;
      }

      this.matrix.makeScale(bubble.size, bubble.size, bubble.size).setPosition(bubble.x + Math.sin(this.time * 3 + i) * 0.05, bubble.y, bubble.z);
      this.bubbles.setMatrixAt(i, this.matrix);
    });
    this.bubbles.instanceMatrix.needsUpdate = true;
  }

  /** Puts what sonar has named where it is: ahead is to the right. What is heard and not named is not drawn. */
  private place(m: Moment, t: number) {
    const used = new Set<THREE.Group>();
    // The wreck lies a little below the depth that the boat is to hover at
    if (m.legKind === 1) this.wreckDeep = m.depthMax + 14;

    for (const contact of m.contacts) {
      const thing = this.things[contact.kind];
      const far = Math.hypot(contact.x - m.x, contact.y - m.y);
      if (!thing || used.has(thing) || !contact.named || far > 700) continue;
      used.add(thing);
      const off = (turn(m.heading, bearingTo(m.x, m.y, contact.x, contact.y)) * Math.PI) / 180;
      const ahead = (Math.cos(off) * far) / FAR;
      const side = Math.abs(Math.sin(off) * far) / FAR;
      const deep = contact.kind === 0 ? 0 : contact.kind === 1 ? 45 : contact.kind === 2 ? this.wreckDeep : m.seabed;
      thing.position.set(ahead, -deep / METRES + (contact.kind === 1 ? Math.sin(t * 0.6) * 0.6 : 0), -13 - side);
      thing.rotation.y = contact.kind === 1 ? Math.sin(t * 0.3) * 0.2 : 0;
    }

    this.things.forEach((thing) => (thing.visible = used.has(thing)));
  }

  private patrol(): THREE.Group {
    const group = new THREE.Group();
    const grey = new THREE.MeshPhongMaterial({ color: 0x6f7c86, shininess: 40 });
    const hull = new THREE.Mesh(new THREE.BoxGeometry(11, 1.6, 2.6), grey);
    hull.position.y = 0.1;
    const bow = new THREE.Mesh(new THREE.ConeGeometry(1.3, 3, 4).rotateZ(-Math.PI / 2), grey);
    bow.position.set(7, 0.1, 0);
    bow.scale.z = 1.4;
    const house = new THREE.Mesh(new THREE.BoxGeometry(3, 1.6, 1.8), new THREE.MeshPhongMaterial({ color: 0xdfe5e8 }));
    house.position.set(-0.5, 1.7, 0);
    const funnel = new THREE.Mesh(new THREE.CylinderGeometry(0.45, 0.55, 1.5, 12), new THREE.MeshPhongMaterial({ color: PAINT.red }));
    funnel.position.set(-2.6, 1.9, 0);
    const lamp = new THREE.Mesh(new THREE.SphereGeometry(0.3, 10, 8), new THREE.MeshBasicMaterial({ color: 0xfff2a0, fog: false }));
    lamp.position.set(0.5, 2.8, 0);
    group.add(hull, bow, house, funnel, lamp);
    return group;
  }

  private whale(): THREE.Group {
    const group = new THREE.Group();
    const blue = new THREE.MeshPhongMaterial({ color: 0x4d7fb0, shininess: 30 });
    const body = new THREE.Mesh(new THREE.SphereGeometry(2, 20, 14), blue);
    body.scale.set(2.4, 1, 1);
    const tail = new THREE.Mesh(new THREE.ConeGeometry(1.1, 3, 12).rotateZ(Math.PI / 2), blue);
    tail.position.x = -5.4;
    const fluke = new THREE.Mesh(new THREE.BoxGeometry(0.8, 0.2, 3.2), blue);
    fluke.position.x = -7;
    const belly = new THREE.Mesh(new THREE.SphereGeometry(1.9, 20, 10, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2), new THREE.MeshPhongMaterial({ color: 0xe6eef2 }));
    belly.scale.set(2.3, 0.9, 0.95);
    const eye = new THREE.Mesh(new THREE.SphereGeometry(0.16, 8, 6), new THREE.MeshBasicMaterial({ color: PAINT.ink }));
    eye.position.set(3.4, 0.3, 1.5);
    group.add(body, tail, fluke, belly, eye);
    return group;
  }

  private wreck(): THREE.Group {
    const group = new THREE.Group();
    const rust = new THREE.MeshPhongMaterial({ color: 0x8a5a3a, shininess: 5, flatShading: true });
    const hull = new THREE.Mesh(new THREE.BoxGeometry(12, 2.4, 3), rust);
    hull.rotation.z = 0.14;
    const bow = new THREE.Mesh(new THREE.ConeGeometry(1.7, 4, 4).rotateZ(-Math.PI / 2), rust);
    bow.position.set(7.6, 1.1, 0);
    bow.rotation.z = 0.14;
    const mast = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.12, 5, 6), rust);
    mast.position.set(-1, 3, 0);
    mast.rotation.z = -0.4;
    const mound = new THREE.Mesh(new THREE.SphereGeometry(9, 16, 8, 0, Math.PI * 2, 0, Math.PI / 2), new THREE.MeshPhongMaterial({ color: 0xb89a63, flatShading: true }));
    mound.scale.y = 0.25;
    mound.position.y = -1.6;
    const flower = new THREE.Mesh(new THREE.CircleGeometry(0.7, 12), new THREE.MeshBasicMaterial({ color: 0xf2b63d }));
    flower.position.set(3, 0.4, 1.52);
    group.add(mound, hull, bow, mast, flower);
    return group;
  }

  private rocks(): THREE.Group {
    const group = new THREE.Group();
    const stone = new THREE.MeshPhongMaterial({ color: 0x51606b, flatShading: true, shininess: 5 });

    for (let i = 0; i < 6; i++) {
      const high = 40 + (i % 3) * 16;
      const rock = new THREE.Mesh(new THREE.ConeGeometry(4 + (i % 2) * 2, high, 6), stone);
      rock.position.set((i - 2.5) * 3.4, high / 2, (i % 2) * -2.5);
      group.add(rock);
    }

    return group;
  }
}
