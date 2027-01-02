import * as THREE from 'three';
import type { JobNews } from '../../generated/protocol/job-news';
import { Air, beam } from './air';
import { Floor, neighbours } from './house';
import { type Glow, LightField, newGlow, type Torch } from './light';
import { type Body, type Client, Doing, JobLink, News, Phase, Press, turned } from './link';
import { CAMERA, EXIT, NIGHT, SIGHT, WALK, WALL } from './look';
import { Figure } from './people';
import { Picture } from './picture';
import { type Building, OUTSIDE, Plan, type Spot, type Use } from './plan';
import { itemModel, smallModel } from './props';
import { Reel, type ReplayData } from './replay';
import { Sounds } from './sounds';

/** What JobNodes.JobScene passes on, apart from the building. */
export interface Told {
  isPaused: boolean;
  isTalking: boolean;
  hasThing: boolean;
  isGoalMet: boolean;
  holding: string;
  quiet: boolean;
}

/** What the buttons over the picture show. */
export interface Hud {
  use: Use | null;
  isHidden: boolean;
  work: number;
  light: number;
  isFree: boolean;
}

interface Person {
  figure: Figure;
  beam: ReturnType<typeof beam>;
  mark: HTMLElement;
  bubble: HTMLElement;
  seen: number;
  yawn: number;
  until: number;
}

const SEND_EVERY = 0.05;
const ease = (from: number, to: number, dt: number, quick: number) => from + (to - from) * (1 - Math.exp(-dt * quick));

/** One night in 3D: draws the building, moves the sneaker, and shows what the server tells. With a replay it only looks on. */
export class Night {
  readonly sounds = new Sounds();
  /** Where the hands push: x to the right, z towards the eye. */
  readonly controls = { x: 0, z: 0, run: false };
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly fog = new THREE.Fog(NIGHT.above);
  private readonly camera = new THREE.PerspectiveCamera(CAMERA.angle, 1, 0.5, 260);
  private readonly glow: Glow = newGlow();
  private readonly plan: Plan;
  private readonly floors: Floor[];
  private readonly fields: LightField[];
  private readonly picture: Picture;
  private readonly air: Air;
  private readonly moon = new THREE.DirectionalLight(NIGHT.moon, NIGHT.moonStrength * 2.2);
  private readonly you: Figure;
  private readonly people: Person[];
  private readonly link: JobLink | null;
  private readonly reel: Reel | null;
  private readonly way: THREE.Mesh<THREE.BufferGeometry, THREE.MeshBasicMaterial>[] = [];
  private readonly beacons: { mesh: THREE.Mesh; use: Use; extra?: THREE.Object3D }[] = [];
  private readonly eyes: THREE.Group;
  private readonly yours: HTMLElement;
  private readonly trail: THREE.Line<THREE.BufferGeometry, THREE.LineBasicMaterial> | null = null;
  private readonly watcher: ResizeObserver;
  private readonly wasOpen: boolean[];
  private at: Spot;
  private heading = Math.PI;
  private speed = 0;
  private placing = -1;
  private sent = 0;
  private look = new THREE.Vector3();
  private far: number = CAMERA.far;
  private hush = 0;
  private dark = 1;
  private cheer = 0;
  /** Counts down while the picture comes in over the whole house. */
  private opening = matchMedia('(prefers-reduced-motion: reduce)').matches ? 0 : 3.4;
  private escorted = 0;
  private time = 0;
  private last = performance.now();
  private ratio: number;
  private slow = 0;
  private quick = 0;
  private hudKey = '';
  private readonly size = new THREE.Vector2(1, 1);

  constructor(private readonly host: HTMLElement, private readonly labels: HTMLElement, client: Client, job: number, building: Building, private told: Told, replay: ReplayData | null, private readonly onHud: (hud: Hud) => void, private readonly onEnd: () => void) {
    this.plan = new Plan(building);
    this.at = building.start;
    this.wasOpen = building.doors.map(() => false);
    this.reel = replay && new Reel(replay);
    const isPhone = matchMedia('(pointer: coarse)').matches;
    this.renderer = new THREE.WebGLRenderer({ antialias: false, powerPreference: 'high-performance' });
    this.renderer.autoClear = false;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.ratio = Math.min(devicePixelRatio, isPhone ? 1.75 : 2);
    host.appendChild(this.renderer.domElement);
    this.picture = new Picture(this.renderer, isPhone ? 2 : 4);

    this.scene.background = new THREE.Color(NIGHT.above).multiplyScalar(0.8);
    this.scene.fog = this.fog;
    this.glow.uSize.value.set(building.width, building.depth);
    this.floors = building.floors.map((_, i) => new Floor(this.plan, i, this.glow));
    this.fields = building.floors.map((_, i) => new LightField(this.plan, i, building.guards.length));
    this.scene.add(...this.floors.map((f) => f.group), ...neighbours(building.width, building.depth, this.glow), new THREE.HemisphereLight(NIGHT.sky, NIGHT.ground, NIGHT.fill * 2));

    const shadow = this.moon.shadow;
    shadow.mapSize.setScalar(isPhone ? 1024 : 2048);
    shadow.camera.left = shadow.camera.bottom = -17;
    shadow.camera.right = shadow.camera.top = 17;
    shadow.camera.far = 60;
    shadow.bias = -0.0006;
    shadow.normalBias = 0.03;
    shadow.radius = 3;
    this.moon.castShadow = true;
    this.scene.add(this.moon, this.moon.target);

    this.air = new Air(building.width, building.depth, this.glow);
    this.scene.add(this.air.group);
    this.you = new Figure({ coat: '#2d6f86', shape: 'small', isGuard: false, number: 1 }, this.glow, () => this.sounds.step(this.groundAt(this.at), this.isRunning ? 0.75 : 0.09));
    this.scene.add(this.you.group);
    this.people = building.guards.map((g, i) => this.addGuard(g.coat, g.shape, i));
    this.yours = this.label('job-bubble');
    this.eyes = this.addEyes();
    this.addWay();
    if (this.reel) {
      this.trail = new THREE.Line(new THREE.BufferGeometry(), new THREE.LineBasicMaterial({ color: new THREE.Color(EXIT).multiplyScalar(1.4), transparent: true, opacity: 0.85 }));
      this.trail.frustumCulled = false;
      this.scene.add(this.trail);
      this.link = null;
    } else {
      this.addBeacons();
      this.link = new JobLink(client, job, (news) => this.hear(news));
    }
    this.look.set(this.at.x, 0, this.at.z);
    this.watcher = new ResizeObserver(() => this.resize());
    this.watcher.observe(host);
    this.resize();
    this.set(told);
    this.renderer.setAnimationLoop(() => this.draw());
  }

  set(told: Told) {
    this.told = told;
    this.sounds.quiet(told.quiet);
    this.you.hold(told.holding);
    this.you.carry(told.hasThing ? this.plan.building.thing : '');
  }

  use() {
    this.sounds.wake();
    this.link?.press(Press.Use);
  }

  whistle() {
    this.sounds.wake();
    this.link?.press(Press.Whistle);
  }

  close() {
    this.renderer.setAnimationLoop(null);
    this.watcher.disconnect();
    this.link?.close();
    this.sounds.close();
    this.fields.forEach((f) => f.close());
    this.picture.close();
    this.scene.traverse((o) => {
      if (!(o instanceof THREE.Mesh || o instanceof THREE.Points || o instanceof THREE.Line)) return;
      o.geometry.dispose();
      for (const m of [o.material].flat()) {
        m.map?.dispose();
        m.dispose();
      }
    });
    this.renderer.dispose();
    this.renderer.domElement.remove();
    this.labels.replaceChildren();
  }

  // ---------- setting up ----------

  private addGuard(coat: string, shape: string, i: number): Person {
    const person = {} as Person;
    person.figure = new Figure({ coat, shape, isGuard: true, number: i }, this.glow, () => {
      const body = this.bodyOf(i + 1);
      if (!body || body.floor !== this.at.floor || this.reel) return;
      const far = Math.hypot(body.x - this.at.x, body.z - this.at.z);
      if (far > 11) return;
      this.sounds.step(this.groundAt(body), 0.6 * (1 - far / 11) ** 1.4, (body.x - this.at.x) / 9);
      // Somebody whom one only hears shows as rings on the floor
      if (person.seen < 0.5) this.air.ring(body.x, body.floor * WALL.storey, body.z, 0.75, '#8fb0ff', 0.6);
    });
    person.beam = beam();
    person.figure.group.add(person.beam);
    person.mark = this.label('job-mark');
    person.bubble = this.label('job-bubble');
    Object.assign(person, { seen: 0, yawn: 0, until: 0 });
    this.scene.add(person.figure.group);
    return person;
  }

  private label(className: string) {
    const element = document.createElement('div');
    element.className = className;
    element.hidden = true;
    this.labels.appendChild(element);
    return element;
  }

  private addEyes() {
    const eyes = new THREE.Group();
    for (const x of [-0.08, 0.08]) {
      const eye = new THREE.Mesh(new THREE.SphereGeometry(0.05, 10, 8).scale(1, 1.25, 0.5).translate(x, 0, 0), new THREE.MeshBasicMaterial({ color: '#fff8ec' }));
      const pupil = new THREE.Mesh(new THREE.SphereGeometry(0.025, 8, 6).translate(x, -0.01, 0.025), new THREE.MeshBasicMaterial({ color: '#1c1626' }));
      eyes.add(eye, pupil);
    }
    eyes.visible = false;
    this.scene.add(eyes);
    return eyes;
  }

  /** Three arrows on the floor before the sneaker's feet, as over an exit. */
  private addWay() {
    const s = new THREE.Shape([new THREE.Vector2(0, 0.13), new THREE.Vector2(0.17, -0.06), new THREE.Vector2(0.17, -0.15), new THREE.Vector2(0, 0.03), new THREE.Vector2(-0.17, -0.15), new THREE.Vector2(-0.17, -0.06)]);
    const g = new THREE.ShapeGeometry(s).rotateX(-Math.PI / 2).rotateY(Math.PI);
    for (let i = 0; i < 3; i++) {
      const mesh = new THREE.Mesh(g, new THREE.MeshBasicMaterial({ color: new THREE.Color(EXIT).multiplyScalar(1.2), transparent: true, depthWrite: false, side: THREE.DoubleSide }));
      this.scene.add(mesh);
      this.way.push(mesh);
    }
  }

  private addBeacons() {
    const ring = new THREE.RingGeometry(0.34, 0.4, 36).rotateX(-Math.PI / 2);
    const { building } = this.plan;
    for (const use of building.uses) {
      if (use.kind === 'lock') continue;
      const isSmall = use.kind === 'switch' || use.kind === 'hide';
      const mesh = new THREE.Mesh(isSmall ? new THREE.SphereGeometry(0.045, 10, 8) : ring, new THREE.MeshBasicMaterial({ color: new THREE.Color(isSmall ? '#ffd27a' : EXIT).multiplyScalar(1.3), transparent: true, depthWrite: false }));
      mesh.position.set(use.spot.x, use.spot.floor * WALL.storey + (isSmall ? 1.12 : 0.045), use.spot.z);
      let extra: THREE.Object3D | undefined;
      if (use.kind === 'item' || use.kind === 'goal') {
        const g = use.kind === 'item' ? itemModel(use.name) : smallModel(building.thing);
extra = new THREE.Mesh(g, this.you.material);
        extra.castShadow = true;
        extra.position.set(use.spot.x, use.spot.floor * WALL.storey, use.spot.z);
        this.scene.add(extra);
      }
      this.scene.add(mesh);
      this.beacons.push({ mesh, use, extra });
    }
  }

  private resize() {
    const { clientWidth: w, clientHeight: h } = this.host;
    if (!w || !h) return;
    this.renderer.setPixelRatio(this.ratio);
    this.renderer.setSize(w, h);
    this.picture.resize(Math.round(w * this.ratio), Math.round(h * this.ratio));
    this.size.set(w, h);
    this.camera.aspect = w / h;
  }

  // ---------- each picture ----------

  private get isRunning() {
    return this.controls.run && this.speed > WALK.tiptoe * 1.1;
  }

  private groundAt(spot: Spot) {
    const room = this.plan.roomAt(spot.floor, spot.x, spot.z);
    return room === OUTSIDE ? 'grass' : this.plan.building.rooms[room].ground;
  }

  private bodyOf(who: number): Body | null {
    return this.reel ? this.reel.body(who) : (this.link?.bodyAt(who) ?? null);
  }

  private readonly isOpen = (door: number): boolean => {
    const { doors } = this.plan.building;
    if (doors[door].kind === 'arch') return true;
    if (this.link) return !!((this.link.last?.doors[door] ?? 0) & 1);
    return [...Array(this.people.length + 1).keys()].some((i) => {
      const b = this.bodyOf(i);
      return !!b && b.floor === doors[door].floor && Math.hypot(b.x - doors[door].x, b.z - doors[door].z) < 1.1;
    });
  };
  private readonly isUnlocked = (door: number) => this.plan.building.doors[door].kind !== 'locked' || !!((this.link?.last?.doors[door] ?? 2) & 2);
  private readonly isLit = (room: number) => room === OUTSIDE || (this.link?.last ? this.link.last.lamps[room] === 1 : this.plan.building.rooms[room].isLit);

  private draw() {
    const now = performance.now();
    const real = (now - this.last) / 1000;
    const dt = Math.min(0.1, real);
    this.last = now;
    this.time += dt;
    this.pace(real);
    this.glow.uTime.value = this.time;
    const before = this.at.floor;
    if (this.reel) this.watch(dt);
    else this.play(dt);
    if (this.at.floor !== before) this.dark = 1;

    const { at } = this;
    const y = at.floor * WALL.storey;
    this.floors.forEach((f, i) => (f.group.visible = i <= at.floor));
    this.glow.uFloor.value = y;
    this.glow.uYou.value.set(at.x, y, at.z);
    this.glow.uBack.value.set(this.camera.position.x - this.look.x, this.camera.position.z - this.look.z).normalize();
    this.moveGuards(dt);
    const field = this.fields[at.floor];
    field.draw(this.renderer, dt, this.isLit, this.torches(), this.isOpen);
    this.glow.uField.value = field.target.texture;
    this.floors.forEach((f, i) => f.update(dt, this.isOpen, this.isUnlocked, (lamp) => (i === at.floor ? field.isOn(lamp) : 0.12), 1 + Math.sin(this.time * 9) * 0.006));
    this.creak();
    this.air.update(dt, at.floor);
    this.aim(dt, y);
    this.cheer = Math.max(0, this.cheer - dt * 0.5);

    const middle = new THREE.Vector3(at.x, y + 0.7, at.z).project(this.camera);
    this.dark = ease(this.dark, this.escorted > 1.1 ? 1 : 0, dt, this.escorted > 1.1 ? 5 : 3.2);
    this.renderer.setClearColor(0x000000, 1);
    this.picture.draw(this.scene, this.camera, this.hush, new THREE.Vector2(middle.x / 2 + 0.5, middle.y / 2 + 0.5), this.dark, this.time);
  }

  /** Draws fewer pixels on a computer that can't keep up, and more again when it can. */
  private pace(real: number) {
    if (document.hidden || real > 0.5) return;
    this.slow = real > 1 / 48 ? this.slow + real : Math.max(0, this.slow - real * 2);
    this.quick = real < 1 / 57 ? this.quick + real : 0;
    if (this.slow > 1.4 && this.ratio > 0.8) {
      this.ratio = Math.max(0.8, this.ratio * 0.82);
      this.slow = 0;
      this.resize();
    } else if (this.quick > 14 && this.ratio < Math.min(devicePixelRatio, 1.75)) {
      this.ratio = Math.min(devicePixelRatio, 1.75, this.ratio * 1.15);
      this.quick = 0;
      this.resize();
    }
  }

  private play(dt: number) {
    const tick = this.link!.last;
    const { at, controls } = this;
    if (tick && tick.placing !== this.placing) {
      this.placing = tick.placing;
      const body = tick.bodies[0];
      if (body) this.at = { floor: body.floor, x: body.x, z: body.z };
    }
    const isFree = !tick || (tick.phase === Phase.Sneaking && !this.told.isPaused);
    const isHidden = !!((tick?.bodies[0]?.flags ?? 0) & 1);
    this.escorted = tick?.phase === Phase.Escorted ? this.escorted + dt : 0;

    const push = Math.min(1, Math.hypot(controls.x, controls.z));
    const to = isFree && tick && push > 0.12 ? push * (controls.run ? WALK.run : WALK.tiptoe) : 0;
    this.speed = ease(this.speed, to, dt, to > this.speed ? 13 : 18);
    if (to > 0) {
      const a = Math.atan2(controls.x, controls.z) + CAMERA.turn;
      this.heading += turned(this.heading, a) * Math.min(1, dt * 13);
      const step = this.speed * dt;
      this.at = this.plan.walk(at, Math.sin(a) * step, Math.cos(a) * step, this.isUnlocked);
    } else if (!isFree) {
      this.speed = 0;
      const body = this.link!.bodyAt(0);
      if (body && tick?.phase !== Phase.Sneaking) {
        this.at = { floor: body.floor, x: ease(this.at.x, body.x, dt, 9), z: ease(this.at.z, body.z, dt, 9) };
        const talker = this.talker();
        if (talker) this.heading += turned(this.heading, Math.atan2(talker.x - this.at.x, talker.z - this.at.z)) * Math.min(1, dt * 9);
        if (tick?.phase === Phase.Escorted) this.speed = body.speed;
      }
    }

    this.sent += dt;
    if (tick && isFree && this.sent > SEND_EVERY && !(isHidden && to === 0)) {
      this.sent = 0;
      this.link!.move({ Placing: this.placing, Floor: this.at.floor, X: this.at.x, Z: this.at.z, Heading: this.heading, Running: controls.run && to > 0 });
    }

    const y = this.at.floor * WALL.storey;
    this.you.group.visible = !isHidden;
    this.you.move(this.at.x, y, this.at.z, this.heading, dt, this.time, { speed: this.speed, isRunning: this.isRunning, cheer: Math.min(1, this.cheer * 2), talk: tick?.phase === Phase.Talking && this.told.isTalking ? 0.7 : 0 });
    this.eyes.visible = isHidden && Math.sin(this.time * 1.7) > -0.93;
    this.eyes.position.set(this.at.x, y + 1.02 + Math.sin(this.time * 1.1) * 0.03, this.at.z + 0.42);

    const guards = tick?.bodies.slice(1).filter((b) => b.floor === this.at.floor) ?? [];
    const tension = Math.max(0, ...guards.map((g) => g.notice));
    this.sounds.update(dt, tension, this.plan.roomAt(this.at.floor, this.at.x, this.at.z) === OUTSIDE, this.told.isTalking);
    this.hush = ease(this.hush, this.told.isTalking ? 1 : 0, dt, 4);
    this.guide(isFree);
    this.show(isFree, isHidden);
  }

  /** The guard who talks with the sneaker. */
  private talker(): Body | undefined {
    return this.link?.last?.bodies.slice(1).find((b) => b.doing === Doing.Talk || b.doing === Doing.Escort);
  }

  private watch(dt: number) {
    const reel = this.reel!;
    reel.step(dt);
    const body = reel.body(0);
    if (body) {
      this.at = body;
      this.you.move(body.x, body.floor * WALL.storey, body.z, body.heading, dt, this.time, { speed: body.speed, isRunning: body.speed > 3, cheer: reel.data.isDone && reel.progress >= 1 ? 0.8 : 0, talk: reel.line ? 0.6 : 0 });
    }
    const spots = reel.trail().filter((s) => s.floor === this.at.floor);
    this.trail!.geometry.dispose();
    this.trail!.geometry = new THREE.BufferGeometry().setFromPoints(spots.map((s) => new THREE.Vector3(s.x, s.floor * WALL.storey + 0.07, s.z)));
    const who = reel.line && this.plan.building.guards.findIndex((g) => g.name === reel.line!.who);
    this.people.forEach((p, i) => {
      p.bubble.hidden = who !== i;
      if (who === i) p.bubble.textContent = reel.line!.words;
    });
    this.yours.hidden = who !== -1;
    if (who === -1) this.yours.textContent = reel.line!.words;
    this.sounds.update(dt, 0.25, false, !!reel.line);
  }

  private moveGuards(dt: number) {
    this.people.forEach((p, i) => {
      const b = this.bodyOf(i + 1);
      const isHere = !!b && b.floor === this.at.floor;
      p.seen = isHere && !(b!.flags & 1) ? Math.min(1, p.seen + dt * 5) : Math.max(0, p.seen - dt * 3);
      p.figure.group.visible = isHere && p.seen > 0.05;
      if (!b || !isHere) {
        p.mark.hidden = true;
        if (!this.reel) p.bubble.hidden = true;
        return;
      }
      p.yawn = Math.max(0, p.yawn - dt);
      const y = b.floor * WALL.storey;
      const isTalking = b.doing === Doing.Talk || b.doing === Doing.Chat;
      p.figure.move(b.x, y, b.z, b.heading, dt, this.time, { speed: b.speed, isRunning: b.doing === Doing.Chase, talk: isTalking ? 1 : 0, yawn: Math.sin(Math.min(1, p.yawn / 1.6) * Math.PI) });
      const reach = this.plan.reach(b.floor, b.x, b.z, Math.sin(b.heading), Math.cos(b.heading), SIGHT.light, this.isOpen);
      const u = p.beam.material.uniforms;
      p.beam.rotation.y = b.heading;
      u.uStrength.value = p.seen;
      u.uReach.value = Math.max(0.5, reach);
      this.markGuard(p, b, y);
    });
    this.place(this.yours, this.at.x, this.at.floor * WALL.storey + 1.62, this.at.z);
  }

  private markGuard(p: Person, b: Body, y: number) {
    const isAlert = b.doing === Doing.Chase;
    const isWondering = b.notice > 0.05 || b.doing === Doing.Wonder || b.doing === Doing.Check || b.doing === Doing.LookRound;
    p.mark.hidden = p.seen < 0.3 || this.told.isTalking || !!this.reel || (!isAlert && !isWondering);
    if (!p.mark.hidden) {
      const glyph = isAlert || b.notice > 0.85 ? '!' : '?';
      if (p.mark.textContent !== glyph) {
        p.mark.textContent = glyph;
        if (glyph === '?') this.sounds.hm();
      }
      p.mark.style.setProperty('--full', `${Math.round((isAlert ? 1 : b.notice) * 100)}%`);
      p.mark.dataset.alert = String(isAlert || b.notice > 0.6);
      this.place(p.mark, b.x, y + 1.72, b.z);
    }
    if (!this.reel && p.until < this.time) p.bubble.hidden = true;
    if (!p.bubble.hidden) this.place(p.bubble, b.x, y + (p.mark.hidden ? 1.62 : 2.1), b.z);
  }

  private torches(): Torch[] {
    return this.people.map((p, i) => {
      const b = this.bodyOf(i + 1);
      return b && b.floor === this.at.floor ? { x: b.x, z: b.z, heading: b.heading, notice: b.notice, strength: p.seen } : { x: 0, z: 0, heading: 0, notice: 0, strength: 0 };
    });
  }

  private creak() {
    this.wasOpen.forEach((was, i) => {
      const is = this.isOpen(i);
      const d = this.plan.building.doors[i];
      if (is !== was && !this.reel && d.kind !== 'arch' && d.floor === this.at.floor && Math.hypot(d.x - this.at.x, d.z - this.at.z) < 7) this.sounds.door();
      this.wasOpen[i] = is;
    });
  }

  private aim(dt: number, y: number) {
    const { camera, reel, size } = this;
    const { width, depth } = this.plan.building;
    const isTall = size.y > size.x;
    const talker = this.told.isTalking ? this.talker() : undefined;
    let to = new THREE.Vector3(this.at.x, y + 0.4, this.at.z);
    let far = isTall ? CAMERA.farPhone : CAMERA.far;
    let tilt: number = CAMERA.tilt;
    let turn: number = CAMERA.turn;
    if (reel) {
      far = (Math.max(width / Math.max(0.62, camera.aspect * 0.72), depth) * 0.62) / Math.tan((CAMERA.angle * Math.PI) / 360);
      to = new THREE.Vector3(width / 2, y, depth / 2);
      tilt = 1.12;
      turn = 0.16 + Math.sin(this.time * 0.11) * 0.22;
    } else if (talker) {
      to = new THREE.Vector3((this.at.x + talker.x) / 2, y + 0.75, (this.at.z + talker.z) / 2);
      far = Math.max(isTall ? CAMERA.talk * 1.25 : CAMERA.talk, 5 + Math.hypot(this.at.x - talker.x, this.at.z - talker.z) * 2.6);
      tilt = 0.66;
    } else {
      // One sees a little more of where one is going
      to.x += Math.sin(this.heading) * Math.min(1, this.speed / 2) * 0.9;
      to.z += Math.cos(this.heading) * Math.min(1, this.speed / 2) * 0.9;
    }
    let quick = this.dark > 0.9 ? 60 : reel ? 2.2 : 4.5;
    if (!reel && this.opening > 0) {
      const isFirst = this.opening > 3.3;
      this.opening = this.speed > 0.5 ? 0 : this.opening - dt;
      if (this.opening > 1.9) {
        to = new THREE.Vector3(width / 2, y, depth / 2);
        far = (Math.max(width / camera.aspect, depth) * 0.6) / Math.tan((CAMERA.angle * Math.PI) / 360);
        turn = -0.12;
      }
      quick = isFirst ? 60 : 2;
    }
    this.look.set(ease(this.look.x, to.x, dt, quick), ease(this.look.y, to.y, dt, quick), ease(this.look.z, to.z, dt, quick));
    this.far = ease(this.far, far, dt, quick * 0.8);
    this.camera.userData.tilt = ease(this.camera.userData.tilt ?? tilt, tilt, dt, quick * 0.8);
    this.camera.userData.turn = ease(this.camera.userData.turn ?? turn, turn, dt, quick);
    const { tilt: up, turn: round } = this.camera.userData as { tilt: number; turn: number };
    camera.position.set(this.look.x + Math.sin(round) * Math.cos(up) * this.far, this.look.y + Math.sin(up) * this.far, this.look.z + Math.cos(round) * Math.cos(up) * this.far);
    camera.lookAt(this.look);
    this.fog.near = this.far + 12;
    this.fog.far = this.far + 60;
    // A card covers a part of the picture, so the middle moves to what is free
    const isCovered = this.told.isTalking || !!reel;
    const shift = (this.camera.userData.shift = ease(this.camera.userData.shift ?? 0, isCovered ? 1 : 0, dt, quick));
    const [ox, oy] = reel && !isTall ? [-0.13, 0.02] : [0, isTall ? 0.2 : 0.19];
    camera.setViewOffset(size.x, size.y, ox * size.x * shift, oy * size.y * shift, size.x, size.y);
    camera.updateProjectionMatrix();
    camera.updateMatrixWorld();
    const wide = reel || this.opening > 0 ? Math.max(17, Math.max(width, depth) * 0.72) : 17;
    const shadow = this.moon.shadow.camera;
    if (shadow.right !== wide) {
      shadow.left = shadow.bottom = -wide;
      shadow.right = shadow.top = wide;
      shadow.updateProjectionMatrix();
    }
    // In whole steps, or the edges of all shadows would crawl
    const [mx, mz] = [Math.round(this.look.x), Math.round(this.look.z)];
    this.moon.target.position.set(mx, y, mz);
    this.moon.position.set(mx - 12, y + 22, mz + 9);
  }

  /** Arrows before the feet show the way to what is next. */
  private guide(isFree: boolean) {
    const { at } = this;
    const { uses } = this.plan.building;
    const goal = uses.find((u) => u.kind === (this.told.isGoalMet ? 'leave' : 'goal'))!;
    const stairs = uses.find((u) => u.kind === 'stairs' && u.spot.floor === at.floor);
    const to = goal.spot.floor === at.floor ? goal.spot : (stairs?.spot ?? goal.spot);
    const far = Math.hypot(to.x - at.x, to.z - at.z);
    const heading = Math.atan2(to.x - at.x, to.z - at.z);
    this.way.forEach((mesh, i) => {
      const t = (this.time * 0.7 + i / 3) % 1;
      const out = 0.75 + t * 0.75;
      mesh.visible = isFree && far > 2.2 && !this.told.isTalking;
      mesh.position.set(at.x + Math.sin(heading) * out, at.floor * WALL.storey + 0.05, at.z + Math.cos(heading) * out);
      mesh.rotation.y = heading;
      mesh.material.opacity = Math.sin(t * Math.PI) * 0.75;
    });
    for (const { mesh, use, extra } of this.beacons) {
      const isHere = use.spot.floor === at.floor;
      const near = Math.hypot(use.spot.x - at.x, use.spot.z - at.z);
      const isNext = use === goal;
      const isGone = use.kind === 'item' ? this.told.holding === use.name : use.kind === 'goal' || use.kind === 'leave' ? !isNext : false;
      const isSmall = use.kind === 'switch' || use.kind === 'hide';
      mesh.visible = isHere && !isGone && (isNext || near < (isSmall ? 2.6 : 9));
      const beat = 1 + Math.sin(this.time * 3) * 0.08;
      mesh.scale.setScalar(isNext ? beat * 1.7 : beat);
      (mesh.material as THREE.MeshBasicMaterial).opacity = isNext ? 0.95 : isSmall ? 0.8 : 0.45;
      if (!extra) continue;
      const isThere = use.kind === 'item' ? !isGone : this.plan.building.errand === 'fetch' ? !this.told.hasThing : this.told.isGoalMet;
      extra.visible = isHere && isThere;
      if (use.kind === 'goal' && this.plan.building.thing === 'painting') extra.position.set(use.spot.x, use.spot.floor * WALL.storey + 0.62, use.spot.z - 0.34);
    }
  }

  private show(isFree: boolean, isHidden: boolean) {
    const tick = this.link!.last;
    const use = tick && isFree && tick.reach >= 0 ? this.plan.building.uses[tick.reach] : null;
    const hud: Hud = { use, isHidden, work: Math.round((tick?.work ?? 0) * 12) / 12, light: Math.round((tick?.light ?? 0) * 4) / 4, isFree };
    const key = JSON.stringify([tick?.reach, isHidden, hud.work, hud.light, isFree]);
    if (key === this.hudKey) return;
    this.hudKey = key;
    this.onHud(hud);
  }

  /** Puts a label over a place, and keeps it on the screen. */
  private place(label: HTMLElement, x: number, y: number, z: number) {
    if (label.hidden) return;
    const p = new THREE.Vector3(x, y, z).project(this.camera);
    const half = label.offsetWidth / 2 + 8;
    const left = Math.min(Math.max((p.x / 2 + 0.5) * this.size.x, half), this.size.x - half);
    const top = Math.max((0.5 - p.y / 2) * this.size.y, label.offsetHeight + 8);
    label.style.transform = `translate(${left.toFixed(1)}px, ${top.toFixed(1)}px) translate(-50%, -100%)`;
  }

  // ---------- news ----------

  private hear(news: JobNews) {
    const { at, sounds, air } = this;
    const isHere = news.Floor === at.floor;
    const y = news.Floor * WALL.storey;
    const pan = (news.X - at.x) / 9;
    switch (news.Kind as News) {
      case News.Bubble:
        this.say(news, pan, isHere);
        break;
      case News.Noise:
        if (isHere) air.ring(news.X, y, news.Z, news.Target / 10, '#ffd9a0');
        if (news.Target >= 100 && news.Target < 110 && isHere) sounds.whistle();
        break;
      case News.Seen:
        sounds.seen();
        break;
      case News.Item:
        sounds.take();
        break;
      case News.Lights:
        sounds.click();
        break;
      case News.Unlocked:
        sounds.unlock();
        break;
      case News.Ding:
        sounds.ding();
        break;
      case News.Goal:
        sounds.goal();
        this.cheer = 1;
        air.cheer(news.X, y + 0.8, news.Z);
        break;
      case News.LetGo:
        sounds.phew();
        break;
      case News.Done:
        sounds.done();
        break;
      case News.Escort:
      case News.Over:
        sounds.sorry();
        break;
      case News.Point:
        sounds.ding();
        if (isHere) for (const to of [0.8, 1.6]) air.ring(news.X, y, news.Z, to, EXIT, 2.2);
        break;
    }
    if (news.Kind === News.Done || news.Kind === News.Over) this.onEnd();
  }

  private say(news: JobNews, pan: number, isHere: boolean) {
    if (!isHere) return;
    const far = Math.hypot(news.X - this.at.x, news.Z - this.at.z);
    if (news.Guard < 0) {
      this.yours.textContent = news.Text;
      this.yours.hidden = false;
      setTimeout(() => (this.yours.hidden = true), 1400);
      return;
    }
    const person = this.people[news.Guard];
    if (!person || far > 14) return;
    if (/yaw|\bah+\b/i.test(news.Text)) person.yawn = 1.6;
    person.bubble.textContent = news.Text;
    person.bubble.hidden = false;
    person.until = this.time + 1.6 + news.Text.length / 16;
    this.sounds.mumble(news.Guard, news.Text.length, pan);
  }
}
