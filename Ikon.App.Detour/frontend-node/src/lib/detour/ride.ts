import * as THREE from 'three';
import { Cyclist } from './bicycle';
import { City, type PlaceSign, Under } from './city';
import { Beam, Bits } from './effects';
import { CAMERA, LIGHT, RIDE } from './look';
import { Bike, type Bump, type Controls, type Near } from './physics';
import { RideLink } from './ride-link';
import { type Area, SmallMap } from './small-map';
import { Sounds } from './sounds';
import { Town } from './town';

export interface Rider {
  id: number;
  color: number;
  name: string;
  hex: string;
}

export interface Placement {
  number: number;
  x: number;
  y: number;
  heading: number;
}

export interface Found {
  rider: number;
  name: string;
  x: number;
  y: number;
}

export interface World {
  me: number;
  placement: Placement;
  riders: Rider[];
  area: Area | null;
  found: Found[];
  quiet: boolean;
}

const STEP = 1 / 120;
const SEND_EVERY = 0.066;
const PAPER = ['#ffc24b', '#f0672e', '#ffffff', '#57b3c9', '#8bbf5a'];

const ease = (rate: number, dt: number) => 1 - Math.exp(-rate * dt);

/** One page's ride: moves its bicycle, draws the city around it, and shows the friends. */
export class Ride {
  readonly controls: Controls = { steer: 0, pedal: false, brake: false, hop: false };
  readonly sounds = new Sounds();
  hasStarted = false;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly camera = new THREE.PerspectiveCamera(CAMERA.angle, 1, 0.2, 6000);
  private readonly link: RideLink;
  private readonly town: Town;
  private readonly map: SmallMap;
  private readonly bike: Bike;
  private readonly others = new Map<number, { cyclist: Cyclist; rider: Rider }>();
  private readonly bits = new Bits();
  private readonly beam = new Beam();
  private readonly signs: { sign: PlaceSign; mesh: THREE.Group | null }[];
  private readonly sizes: ResizeObserver;
  private readonly calm = matchMedia('(prefers-reduced-motion: reduce)');
  private readonly eye = new THREE.Vector3();
  private readonly look = new THREE.Vector3();
  private mine: Cyclist | null = null;
  private world: World;
  private frame = 0;
  private last = performance.now();
  private started = 0;
  private spare = 0;
  private sinceSend = 0;
  private sinceStreet = 0;
  private street = '';
  private shake = 0;
  private turned = 0;
  private back = 0;
  private slow = 0;
  private quality: number;

  static async open(host: HTMLElement, map: HTMLCanvasElement, client: ConstructorParameters<typeof RideLink>[0], world: World, onStreet: (name: string) => void): Promise<Ride> {
    const isSmall = matchMedia('(pointer: coarse)').matches;
    const city = await City.load(isSmall ? 0.75 : 1);
    const ride = new Ride(host, map, client, world, onStreet, city, isSmall);
    await ride.renderer.compileAsync(ride.town.scene, ride.camera);
    ride.last = performance.now();
    ride.tick(ride.last);
    return ride;
  }

  private constructor(private readonly host: HTMLElement, map: HTMLCanvasElement, client: ConstructorParameters<typeof RideLink>[0], world: World, private readonly onStreet: (name: string) => void, private readonly city: City, isSmall: boolean) {
    this.renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
    this.quality = Math.min(devicePixelRatio, isSmall ? 1.75 : 2);
    this.renderer.setPixelRatio(this.quality);
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = LIGHT.exposure;
    this.renderer.shadowMap.enabled = true;
    this.renderer.domElement.setAttribute('aria-hidden', 'true');
    host.prepend(this.renderer.domElement);
    this.town = new Town(city, isSmall ? 1536 : 3072);
    this.town.scene.add(this.bits.mesh, this.beam.mesh);
    this.beam.mesh.visible = false;
    this.map = new SmallMap(city, map);
    this.bike = new Bike(city);
    this.signs = city.file.signs.map((sign) => ({ sign, mesh: null }));
    this.world = world;
    this.place(world.placement);
    this.set(world);
    this.link = new RideLink(client, (rider) => this.hear(rider));
    this.sizes = new ResizeObserver(() => this.resize());
    this.sizes.observe(host);
    this.resize();
  }

  close() {
    cancelAnimationFrame(this.frame);
    this.sizes.disconnect();
    this.link.close();
    this.sounds.close();
    this.town.scene.traverse((o) => o instanceof THREE.Mesh && (o.geometry as THREE.BufferGeometry).dispose());
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  set(world: World) {
    const before = this.world;
    this.world = world;
    if (before.placement.number !== world.placement.number) this.place(world.placement);
    this.sounds.quiet(world.quiet);

    const me = world.riders.find((r) => r.id === world.me);
    const was = before.riders.find((r) => r.id === before.me);
    if (!this.mine || me?.hex !== was?.hex) {
      if (this.mine) this.remove(this.mine);
      this.mine = new Cyclist(this.town.material, me?.hex ?? '#ffc24b', null);
      this.town.scene.add(this.mine.group);
    }
    for (const [id, { cyclist, rider }] of this.others) {
      const now = world.riders.find((r) => r.id === id);
      if (now && now.name === rider.name && now.hex === rider.hex) continue;
      this.remove(cyclist);
      this.others.delete(id);
    }
    for (const rider of world.riders) {
      if (rider.id === world.me || this.others.has(rider.id)) continue;
      const cyclist = new Cyclist(this.town.material, rider.hex, rider.name);
      this.others.set(rider.id, { cyclist, rider });
      this.town.scene.add(cyclist.group);
    }
    this.beam.mesh.visible = world.area?.isExact === true;
    if (world.area) this.beam.mesh.position.set(world.area.x, this.city.ground(world.area.x, world.area.y), -world.area.y);
  }

  /** A place was found: paper flies where the finder is. */
  cheer(found: Found, isLast: boolean) {
    const pose = found.rider === this.world.me ? this.bike : this.link.poseOf(found.rider);
    const at = pose ?? found;
    if (!this.calm.matches) this.bits.paper(at.x + Math.sin(this.bike.heading) * 3, this.city.ground(at.x, at.y), -at.y - Math.cos(this.bike.heading) * 3, PAPER);
    if (isLast) this.sounds.done();
    else this.sounds.found();
  }

  ring() {
    this.sounds.wake();
    const color = this.world.riders.find((r) => r.id === this.world.me)?.color ?? 0;
    this.sounds.bell(color, 1);
    this.link.ring();
  }

  private hear(rider: number) {
    const pose = this.link.poseOf(rider);
    const color = this.world.riders.find((r) => r.id === rider)?.color ?? 0;
    const far = pose ? Math.hypot(pose.x - this.bike.x, pose.y - this.bike.y) : 200;
    this.sounds.bell(color, Math.max(0.08, 1 / (1 + far / 18)));
  }

  private remove(cyclist: Cyclist) {
    this.town.scene.remove(cyclist.group);
    cyclist.drop();
  }

  private place(p: Placement) {
    this.bike.put(p.x, p.y, p.heading);
    this.turned = p.heading;
    this.aim(0, true);
  }

  private resize() {
    const { clientWidth: w, clientHeight: h } = this.host;
    if (!w || !h) return;
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    this.renderer.setSize(w, h);
  }

  private readonly tick = (now: number) => {
    this.frame = requestAnimationFrame(this.tick);
    const took = (now - this.last) / 1000;
    this.last = now;
    const dt = Math.min(0.1, Math.max(0.001, took));
    this.started += dt;
    this.keepPace(took);

    const others = [...this.others.keys()].map((id) => this.link.poseOf(id));
    const near = others.filter((p): p is NonNullable<typeof p> & Near => p !== null);
    const { bike, controls } = this;
    if (!this.hasStarted) controls.steer = this.wander();
    this.spare += dt;
    while (this.spare >= STEP) {
      this.spare -= STEP;
      bike.step(STEP, controls, near, this.town.life.trams).forEach((b) => this.feel(b));
      controls.hop = false;
    }

    const isPedalling = controls.pedal && !controls.brake;
    const { heading, steer, lean, pitch, speed } = bike;
    this.mine?.show(bike.x, bike.y, bike.alt, { heading, steer, lean, pitch, speed, pedalling: isPedalling }, this.started, dt);
    [...this.others.values()].forEach(({ cyclist }, i) => {
      const p = others[i];
      cyclist.group.visible = p !== null;
      if (p) cyclist.show(p.x, p.y, this.city.ground(p.x, p.y) + p.hop, { ...p, steer: p.lean * 1.5, pitch: 0 }, this.started, dt);
    });

    this.aim(dt, false);
    this.town.move(this.started, dt, bike, this.camera);
    this.bits.move(dt);
    this.beam.mesh.material.uniforms.time.value = this.started;
    this.showSigns();
    if (bike.isSkidding || (bike.under === Under.Grass && bike.hop === 0 && speed > 6 && Math.random() < 0.3)) this.bits.dust(bike.x - Math.sin(heading) * 0.5, bike.alt, -bike.y + Math.cos(heading) * 0.5, 1, bike.under === Under.Grass ? '#8a9a55' : '#d8c4a6');
    this.sounds.ride(dt, { speed, under: bike.under, inAir: bike.hop > 0.06, pedalling: isPedalling, skidding: bike.isSkidding, drafting: bike.isDrafting, sea: this.nearSea(), tram: this.nearTram() });
    this.renderer.render(this.town.scene, this.camera);
    this.tell(dt, isPedalling);

    const seen = [...this.others.values()].flatMap(({ rider }, i) => (others[i] ? [{ x: others[i].x, y: others[i].y, hex: rider.hex }] : []));
    this.map.draw(bike, this.world.area, seen, this.world.found, this.world.riders.find((r) => r.id === this.world.me)?.hex ?? '#ffc24b', this.started);
  };

  /** Until somebody steers, the bicycle keeps to where there is room. */
  private wander() {
    const { bike, city } = this;
    const room = (turn: number) => {
      for (let d = 2; d < 26; d += 2) if (city.taken(bike.x + Math.sin(bike.heading + turn) * d, bike.y + Math.cos(bike.heading + turn) * d) > 0.3) return d;
      return 26;
    };
    return Math.max(-0.7, Math.min(0.7, (room(0.35) - room(-0.35)) / 14 + (room(0) < 12 ? (room(1.1) > room(-1.1) ? 0.6 : -0.6) : 0)));
  }

  /** On a device that cannot keep up, fewer dots are drawn rather than fewer pictures. */
  private keepPace(took: number) {
    if (took > 0.25) return;
    this.slow += (took - this.slow) * 0.03;
    if (this.started > 3 && this.slow > 0.021 && this.quality > 0.8) {
      this.quality *= 0.82;
      this.renderer.setPixelRatio(this.quality);
      this.slow = 0.014;
      this.resize();
    }
  }

  private feel(b: Bump) {
    const { sounds, bike, mine } = this;
    if (b.type === 'kerb') {
      sounds.kerb(b.hard);
      mine?.land(b.hard * 0.4);
      this.shake = Math.max(this.shake, b.hard * 0.35);
    } else if (b.type === 'hop') sounds.hop();
    else if (b.type === 'clean') {
      sounds.clean();
      this.bits.dust(bike.x, bike.alt, -bike.y, 8, '#ffd98a');
    } else if (b.type === 'land') {
      sounds.land(b.hard);
      mine?.land(b.hard);
      this.shake = Math.max(this.shake, b.hard * 0.4);
      this.bits.dust(bike.x, bike.alt, -bike.y, 5, '#d8c4a6');
    } else {
      sounds.wall(b.hard);
      this.shake = Math.max(this.shake, b.hard * 0.7);
    }
  }

  /** The camera hangs behind on a soft spring, looks into the turn, and drops back at speed. */
  private aim(dt: number, isNow: boolean) {
    const { bike, camera, city } = this;
    const isCalm = this.calm.matches;
    const fast = Math.min(1.25, Math.max(0, bike.speed) / RIDE.top);
    const turn = Math.atan2(Math.sin(bike.heading - this.turned), Math.cos(bike.heading - this.turned));
    this.turned += turn * (isNow ? 1 : ease(5.2, dt));
    const isTall = camera.aspect < 0.8;
    const behind = CAMERA.behind + fast * 0.5 + (isTall ? 1.5 : 0);
    const sin = Math.sin(this.turned);
    const cos = Math.cos(this.turned);
    // A wall behind the rider pushes the camera closer. Nearer than this it stands inside the house, whose walls are drawn from outside only
    let free = behind;
    for (let d = 1; d <= behind; d += 0.4) {
      if (city.taken(bike.x - sin * d, bike.y - cos * d) > 0.4 && !city.isWater(bike.x - sin * d, bike.y - cos * d)) {
        free = Math.max(2.7, d - 0.4);
        break;
      }
    }
    this.back += (free - this.back) * (isNow ? 1 : ease(free < this.back ? 12 : 2.5, dt));
    const x = bike.x - sin * this.back;
    const y = bike.y - cos * this.back;
    const alt = Math.max(bike.alt - bike.hop * 0.6, city.ground(x, y) - 0.4) + CAMERA.above + (isTall ? 0.5 : 0);
    const goal = goalEye.set(x, alt, -y);
    const ahead = goalLook.set(bike.x + Math.sin(bike.heading) * CAMERA.ahead, bike.alt - bike.hop * 0.5 + 1.25, -bike.y - Math.cos(bike.heading) * CAMERA.ahead);
    this.eye.x = goal.x;
    this.eye.z = goal.z;
    this.eye.y += (goal.y - this.eye.y) * (isNow ? 1 : ease(8, dt));
    this.look.x = ahead.x;
    this.look.z = ahead.z;
    this.look.y += (ahead.y - this.look.y) * (isNow ? 1 : ease(8, dt));
    camera.position.copy(this.eye);
    this.shake *= Math.exp(-dt * 9);
    if (!isCalm) camera.position.y += Math.sin(this.started * 70) * this.shake * 0.12;
    camera.lookAt(this.look);
    if (!isCalm) camera.rotateZ(-bike.lean * 0.16);
    const angle = CAMERA.angle + (isTall ? 6 : 0) + (isCalm ? 0 : fast * fast * CAMERA.rush);
    camera.fov += (angle - camera.fov) * (isNow ? 1 : ease(3, dt));
    camera.updateProjectionMatrix();
  }

  private tell(dt: number, pedalling: boolean) {
    const { bike } = this;
    this.sinceSend += dt;
    if (this.sinceSend >= SEND_EVERY) {
      this.sinceSend %= SEND_EVERY;
      this.link.send({ Placing: this.world.placement.number, X: bike.x, Y: bike.y, Hop: bike.hop, Heading: bike.heading, Lean: bike.lean, Speed: bike.speed, Pedalling: pedalling, Started: this.hasStarted });
    }
    this.sinceStreet += dt;
    if (this.sinceStreet > 0.4) {
      this.sinceStreet = 0;
      const street = this.city.streetAt(bike.x, bike.y);
      if (street !== this.street) this.onStreet((this.street = street));
    }
  }

  private nearSea() {
    let wet = 0;
    for (let i = 0; i < 8; i++) if (this.city.isWater(this.bike.x + Math.cos(i * 0.785) * 28, this.bike.y + Math.sin(i * 0.785) * 28)) wet++;
    return wet / 8;
  }

  private nearTram() {
    let far = 999;
    for (const t of this.town.life.trams) far = Math.min(far, Math.hypot(t.x - this.bike.x, t.y - this.bike.y));
    return Math.max(0, 1 - far / 38) ** 2;
  }

  /** The names of places stand on plates, which rise as somebody comes near. */
  private showSigns() {
    for (const s of this.signs) {
      const far = Math.hypot(s.sign.x - this.bike.x, s.sign.y - this.bike.y);
      if (far > 75) {
        if (s.mesh) s.mesh.visible = false;
        continue;
      }
      s.mesh ??= this.plate(s.sign);
      s.mesh.visible = true;
      // Up close a plate shrinks, so that it never covers the view
      s.mesh.scale.setScalar(Math.min(1, (75 - far) / 14, 0.35 + far / 28));
      s.mesh.rotation.y = Math.atan2(this.camera.position.x - s.mesh.position.x, this.camera.position.z - s.mesh.position.z);
    }
  }

  private plate(sign: PlaceSign) {
    const canvas = document.createElement('canvas');
    const g = canvas.getContext('2d')!;
    const font = '600 60px Gabarito, sans-serif';
    g.font = font;
    canvas.width = Math.ceil(g.measureText(sign.name).width) + 84;
    canvas.height = 112;
    g.font = font;
    g.fillStyle = '#1b4468';
    g.beginPath();
    g.roundRect(0, 0, canvas.width, 112, 18);
    g.fill();
    g.strokeStyle = '#ffffff';
    g.lineWidth = 5;
    g.beginPath();
    g.roundRect(9, 9, canvas.width - 18, 94, 12);
    g.stroke();
    g.fillStyle = '#ffffff';
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    g.fillText(sign.name, canvas.width / 2, 60);
    const map = new THREE.CanvasTexture(canvas);
    map.colorSpace = THREE.SRGBColorSpace;
    map.anisotropy = 4;
    const high = 0.95;
    const wide = (high * canvas.width) / canvas.height;
    const group = new THREE.Group();
    const face = new THREE.Mesh(new THREE.PlaneGeometry(wide, high), new THREE.MeshBasicMaterial({ map, transparent: true, toneMapped: false }));
    face.position.y = 3.5;
    const post = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, 3.2, 8).translate(0, 1.6, -0.04), new THREE.MeshStandardMaterial({ color: '#4d5a60', roughness: 0.5 }));
    post.castShadow = true;
    group.add(face, post);
    // The middle of a place is often a wall, so its plate stands on the nearest free ground
    const [x, y] = this.city.free(sign.x, sign.y);
    group.position.set(x, this.city.ground(x, y), -y);
    this.town.scene.add(group);
    return group;
  }
}

const goalEye = new THREE.Vector3();
const goalLook = new THREE.Vector3();
