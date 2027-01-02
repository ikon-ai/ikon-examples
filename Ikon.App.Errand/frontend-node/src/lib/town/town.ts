import * as THREE from 'three';
import type { Cast, Step } from './errand';
import { DEEP, makeGround, WIDE } from './ground';
import { Hare, type Mood } from './hare';
import { House } from './house';
import { makeHome, makeTrees } from './houses';
import { RISE, TURN } from './look';
import { COLUMNS, groundAt, HOME, HOME_DOOR, isPark, middleOf, type Place, ROWS, wayBetween } from './plan';
import { Sounds } from './sounds';

export type Tone = 'search' | 'good' | 'bad' | 'home';

/** Words that somebody in the town says. */
export interface Saying {
  text: string;
  tone: Tone;
  until: number;
}

interface Act {
  step: Step;
  /** The way there, once it has set off. */
  way?: Place[];
  gone: number;
  since: number;
}

interface Runner {
  hare: Hare;
  acts: Act[];
  at: Place;
  heading: number;
  speed: number;
  saying: Saying | null;
  /** The page that it stands at, or 0. */
  page: number;
}

interface Ball {
  mesh: THREE.Mesh;
  from: THREE.Vector3;
  to: THREE.Vector3;
  since: number;
}

const PACE = 7.5; // metres a second
const LANES = [-0.42, 0.14, -0.14, 0.42];

/** How long somebody stands and shows something, in seconds. */
const STAY: Partial<Record<Step['kind'], number>> = { search: 1.3, found: 0.35, note: 1.6, toss: 1.7, closed: 1.2 };

/** The town with its runners. It is told what happens step by step and plays it. */
export class Town {
  readonly runners: Runner[] = [];
  readonly houses = new Map<number, House>();
  readonly sounds = new Sounds();
  readonly camera = new THREE.OrthographicCamera();
  homeSaying: Saying | null = null;
  isStill = false;
  /** Everybody is home and the choices are on the table. */
  isOver = false;
  /** 1 live, more when a finished errand is shown again. */
  rush = 1;
  focus = 0;
  time = 0;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly balls: Ball[] = [];
  private readonly ballShape: THREE.BufferGeometry;
  private readonly ballPaint = new THREE.MeshStandardMaterial({ color: '#fffdf6', roughness: 0.9, flatShading: true });
  private readonly view = { x: 0, y: 0, half: 13 };
  private readonly right = new THREE.Vector3();
  private readonly up = new THREE.Vector3();
  private isPaused = false;
  private isFirst = true;
  private width = 1;
  private height = 1;
  private cast: Cast | null = null;

  constructor(canvas: HTMLCanvasElement) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true });
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.renderer.toneMapping = THREE.NoToneMapping;

    const sun = new THREE.DirectionalLight('#fff3da', 2.5);
    sun.position.set(-16, 30, 15);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    sun.shadow.radius = 4;
    sun.shadow.bias = -0.0006;
    sun.shadow.normalBias = 0.03;
    Object.assign(sun.shadow.camera, { left: -WIDE / 2 - 3, right: WIDE / 2 + 3, top: DEEP / 2 + 7, bottom: -DEEP / 2 - 7, near: 1, far: 80 });
    this.scene.add(sun, new THREE.HemisphereLight('#fdf8ee', '#9fcfc4', 1.75), makeGround());

    const home = new THREE.Mesh(makeHome(), new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.85 }));
    const at = middleOf(HOME.column, HOME.row);
    home.position.set(at.x, groundAt(at.x), at.z - 0.35);
    home.castShadow = home.receiveShadow = true;

    const places: { x: number; z: number; tall: number }[] = [];
    for (let row = 0; row < ROWS; row++) for (let column = 0; column < COLUMNS; column++) {
      if (!isPark(column, row)) continue;
      const m = middleOf(column, row);
      for (let i = 0; i < 7; i++) places.push({ x: m.x + Math.sin(i * 2.4 + row) * (0.5 + (i % 3) * 0.55), z: m.z + Math.cos(i * 2.4 + row) * (0.5 + (i % 3) * 0.5), tall: 0.85 + ((i * 5) % 4) * 0.17 });
    }
    for (const x of [-WIDE / 2 + 1, WIDE / 2 - 1]) for (let i = 0; i < 4; i++) places.push({ x, z: -2 + i * 3.7, tall: 0.8 + (i % 3) * 0.16 });
    const trees = new THREE.Mesh(makeTrees(places, groundAt), new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.9, flatShading: true }));
    trees.castShadow = trees.receiveShadow = true;
    this.scene.add(home, trees);

    this.ballShape = new THREE.IcosahedronGeometry(0.2, 1);
    const p = this.ballShape.getAttribute('position');
    for (let i = 0; i < p.count; i++) {
      // The same corner has to go the same way in every face
      const k = 0.82 + (Math.abs(Math.sin(p.getX(i) * 91 + p.getY(i) * 47 + p.getZ(i) * 13)) % 1) * 0.36;
      p.setXYZ(i, p.getX(i) * k, p.getY(i) * k, p.getZ(i) * k);
    }

    const towards = new THREE.Vector3(Math.sin(TURN) * Math.cos(RISE), Math.sin(RISE), Math.cos(TURN) * Math.cos(RISE));
    this.camera.position.copy(towards).multiplyScalar(60);
    this.camera.lookAt(0, 0, 0);
    this.camera.updateMatrixWorld();
    this.right.setFromMatrixColumn(this.camera.matrixWorld, 0);
    this.up.setFromMatrixColumn(this.camera.matrixWorld, 1);
  }

  close() {
    this.sounds.close();
    this.clear();
    this.renderer.dispose();
  }

  resize(width: number, height: number) {
    this.width = Math.max(1, width);
    this.height = Math.max(1, height);
    this.renderer.setPixelRatio(Math.min(2, devicePixelRatio));
    this.renderer.setSize(this.width, this.height, false);
  }

  /** Another errand, or the same one from its beginning. */
  begin(cast: Cast) {
    this.clear();
    this.cast = cast;
    this.isOver = false;
    this.isPaused = false;
    this.isFirst = true;
    this.homeSaying = null;
    const count = Math.max(1, cast.runners.length);
    for (let i = 0; i < count; i++) this.addRunner(i, count);
  }

  tell(cast: Cast) {
    this.cast = cast;
    for (let i = this.runners.length; i < cast.runners.length; i++) this.addRunner(i, cast.runners.length);
  }

  private addRunner(i: number, count: number) {
    const hare = new Hare(i, () => this.sounds.step(i));
    const at = this.homeOf(i, count);
    this.scene.add(hare.group);
    this.runners.push({ hare, acts: [], at, heading: TURN * 0.8, speed: 0, saying: null, page: 0 });
  }

  private homeOf(i: number, count: number): Place {
    return { x: HOME_DOOR.x + (i - (count - 1) / 2) * 1.5, z: HOME_DOOR.z + 0.35 };
  }

  private clear() {
    for (const { hare } of this.runners) this.scene.remove(hare.group);
    for (const house of this.houses.values()) this.scene.remove(house.group);
    for (const { mesh } of this.balls) this.scene.remove(mesh);
    this.runners.length = this.balls.length = 0;
    this.houses.clear();
  }

  // ---------- what happens ----------

  /** Something happened. When it is long past, only what is left of it is shown. */
  play(step: Step, isPast = false) {
    const { kind, runner } = step;
    if (kind === 'pause' || kind === 'resume') this.isPaused = kind === 'pause';
    else if (kind === 'steer') {
      if (isPast) return;
      this.homeSaying = { text: step.text, tone: 'home', until: this.time + 4.5 };
      this.sounds.whistle();
    } else if (kind === 'home' || kind === 'done') {
      for (const r of this.runners) this.push(r, { ...step, runner: this.runners.indexOf(r) }, isPast);
    } else if (this.runners[runner]) this.push(this.runners[runner], step, isPast);
    if (kind === 'go' || kind === 'search') this.isOver = false;
  }

  private push(runner: Runner, step: Step, isPast: boolean) {
    // The plot is taken as soon as somebody sets off for it
    if (step.kind === 'go') this.houseOf(step);
    if (isPast) return this.finish(runner, step, true);
    runner.acts.push({ step, gone: 0, since: 0 });
  }

  private houseOf(step: Step): House | undefined {
    const known = this.houses.get(step.page);
    const page = this.cast?.pages.find((p) => p.id === step.page);
    if (known || !page) return known;
    const house = new House(page.id, page.shape, this.houses.size, step.runner);
    this.houses.set(page.id, house);
    this.scene.add(house.group);
    return house;
  }

  private targetOf(runner: Runner, step: Step): Place | null {
    if (step.kind === 'home' || step.kind === 'done') return this.homeOf(this.runners.indexOf(runner), this.runners.length);
    const house = this.houses.get(step.page);
    if (!house || step.kind === 'search' || step.kind === 'found') return null;
    const lane = LANES[this.runners.indexOf(runner) % LANES.length];
    return { x: house.door.x + lane * 1.8, z: house.door.z + lane * 0.3 };
  }

  /** What stays when a step is over. */
  private finish(runner: Runner, step: Step, isPast: boolean) {
    const house = this.houses.get(step.page);
    const target = this.targetOf(runner, step);
    if (target) runner.at = target;
    runner.page = step.page > 0 ? step.page : step.kind === 'home' ? 0 : runner.page;
    if (step.kind === 'go' || step.kind === 'again') house?.show(house.isStanding ? house.state : 'up', isPast);
    else if (step.kind === 'note') house?.show('good', isPast);
    else if (step.kind === 'closed') house?.show('closed', isPast);
    else if (step.kind === 'toss') {
      house?.show('thrown', isPast);
      if (isPast && house) this.drop(house, null);
    } else if (step.kind === 'done') this.isOver = true;
  }

  private drop(house: House, from: THREE.Vector3 | null) {
    if (this.balls.length > 40) return;
    const mesh = new THREE.Mesh(this.ballShape, this.ballPaint);
    mesh.castShadow = true;
    const k = this.balls.length;
    const to = new THREE.Vector3(house.door.x + 1.3 + (k % 3) * 0.3, 0, house.door.z - 0.5 + ((k * 7) % 5) * 0.16);
    to.y = groundAt(to.x) + 0.16;
    mesh.rotation.set(k, k * 2, 0);
    mesh.position.copy(from ?? to);
    this.scene.add(mesh);
    this.balls.push({ mesh, from: from ?? to.clone(), to, since: from ? this.time : -9 });
  }

  private begins(runner: Runner, step: Step, long: number) {
    const say = (tone: Tone) => (runner.saying = { text: step.text, tone, until: this.time + long + 0.5 });
    const house = this.houses.get(step.page);
    if (step.kind === 'search') say('search');
    else if (step.kind === 'note') {
      say('good');
      house?.show('good', false);
      house?.bounce();
      this.sounds.note();
    } else if (step.kind === 'toss') {
      say('bad');
      house?.show('thrown', false);
      if (house) this.drop(house, runner.hare.at.clone().setY(runner.hare.at.y + 1.5));
      this.sounds.toss();
    } else if (step.kind === 'closed') {
      say('bad');
      house?.show('closed', false);
      this.sounds.shut();
    } else if (step.kind === 'done' && !this.isOver && runner === this.runners[0]) this.sounds.done();
  }

  // ---------- every picture ----------

  move(dt: number) {
    this.time += dt;
    for (const runner of this.runners) this.moveRunner(runner, dt);
    for (const house of this.houses.values()) house.move(this.isStill ? 1 : dt, this.isStill ? 0 : this.time);
    for (const ball of this.balls) {
      const t = Math.min(1, (this.time - ball.since) / 0.55);
      if (t >= 1 && ball.mesh.position.equals(ball.to)) continue;
      ball.mesh.position.lerpVectors(ball.from, ball.to, t);
      if (t < 1) {
        ball.mesh.position.y += Math.sin(t * Math.PI) * 1.4;
        ball.mesh.rotation.x += dt * 9;
      }
    }
    for (const { mesh } of this.balls) mesh.scale.setScalar(Math.min(2.2, Math.max(1, this.view.half / 8)));
    if (this.homeSaying && this.homeSaying.until < this.time) this.homeSaying = null;
    this.look(dt);
    this.renderer.render(this.scene, this.camera);
  }

  private moveRunner(runner: Runner, dt: number) {
    const { hare, acts } = runner;
    const act = this.isPaused ? undefined : acts[0];
    let mood: Mood = this.isPaused ? 'sit' : this.isOver ? 'cheer' : runner.page ? 'read' : 'wait';
    let speed = 0;

    if (act) {
      // Whoever is behind hurries
      const rush = this.rush * (1 + Math.max(0, acts.length - 1) * 0.55);
      const target = this.targetOf(runner, act.step);
      if (target && !act.way && Math.hypot(target.x - runner.at.x, target.z - runner.at.z) > 0.3) act.way = this.isStill ? [target, target] : this.laneOf(runner, wayBetween(runner.at, target), target);
      if (act.way && act.gone < lengthOf(act.way)) {
        runner.page = 0;
        runner.saying = null;
        speed = PACE * rush;
        act.gone += speed * dt;
        const next = along(act.way, act.gone);
        if (Math.hypot(next.x - runner.at.x, next.z - runner.at.z) > 0.001) runner.heading = Math.atan2(next.x - runner.at.x, next.z - runner.at.z);
        runner.at = next;
        if (act.step.kind === 'go' && lengthOf(act.way) - act.gone < 2.4 && !this.houses.get(act.step.page)?.isStanding) this.arrive(act.step);
      } else {
        const long = (STAY[act.step.kind] ?? 0) / rush;
        if (act.since === 0) {
          act.since = this.time;
          if (act.step.kind === 'go') this.arrive(act.step);
          this.begins(runner, act.step, long);
        }
        if (act.step.kind === 'search' || act.step.kind === 'found') mood = 'look';
        else if (act.step.kind === 'closed' || act.step.kind === 'toss') mood = 'no';
        else if (act.step.kind === 'done') mood = 'cheer';
        else if (act.step.page > 0) mood = 'read';
        if (this.time - act.since >= long) {
          this.finish(runner, act.step, false);
          acts.shift();
        }
      }
    }
    if (speed === 0) {
      // Towards the house while reading, else towards whoever looks at the map
      const wanted = mood === 'read' ? Math.PI * 0.86 + TURN * 0.2 : TURN * 0.8;
      runner.heading += Math.atan2(Math.sin(wanted - runner.heading), Math.cos(wanted - runner.heading)) * Math.min(1, dt * 7);
    }
    if (runner.saying && runner.saying.until < this.time) runner.saying = null;
    runner.speed += (speed - runner.speed) * Math.min(1, dt * 12);
    // The hares are drawn larger when the town is seen from far away, so that they can still be seen
    hare.group.scale.setScalar(Math.min(1.9, Math.max(1, this.view.half / 8.5)));
    hare.mood = mood;
    hare.at.set(runner.at.x, groundAt(runner.at.x), runner.at.z);
    hare.move(runner.heading, this.isStill ? 0 : runner.speed / Math.sqrt(this.rush), dt, this.time, this.isStill);
  }

  private arrive(step: Step) {
    const house = this.houses.get(step.page);
    if (!house || house.isStanding) return;
    house.show('up', this.isStill);
    this.sounds.pop();
  }

  /** Everybody keeps to a lane, so that nobody runs through anybody. */
  private laneOf(runner: Runner, way: Place[], target: Place): Place[] {
    const lane = LANES[this.runners.indexOf(runner) % LANES.length];
    return way.map((p, i) => (i === way.length - 1 ? target : i === 0 ? runner.at : { x: p.x + lane, z: p.z + lane }));
  }

  /** Keeps in the picture whoever is out, and in the end the whole town. */
  private look(dt: number) {
    const points: THREE.Vector3[] = [];
    const add = (x: number, y: number, z: number) => points.push(new THREE.Vector3(x, y, z));
    const home = middleOf(HOME.column, HOME.row);
    const focus = this.houses.get(this.focus);
    if (focus) {
      for (const side of [-1, 1]) add(focus.group.position.x + side * 4.5, 0, focus.group.position.z + 3);
      add(focus.group.position.x, focus.tall + 2.5, focus.group.position.z);
    } else {
      add(home.x - 3, 0, home.z + 2.6);
      add(home.x + 3, 0, home.z + 2.6);
      add(home.x, 4.6, home.z);
      for (const { at, acts } of this.runners) {
        for (const side of [-2, 2]) add(at.x + side, side > 0 ? 4.4 : 0, at.z);
        const target = acts[0] && this.houses.get(acts[0].step.page);
        if (target) add(target.door.x, 0, target.door.z);
      }
      for (const house of this.houses.values()) {
        if (house.isStanding) for (const side of [-1.6, 1.6]) add(house.group.position.x + side, side > 0 ? house.tall + 1.2 : 0, house.group.position.z);
      }
    }

    let [left, right, low, high] = [Infinity, -Infinity, Infinity, -Infinity];
    for (const p of points) {
      const [x, y] = [p.dot(this.right), p.dot(this.up)];
      left = Math.min(left, x);
      right = Math.max(right, x);
      low = Math.min(low, y);
      high = Math.max(high, y);
    }
    const wide = this.width / this.height;
    const half = Math.max(((high - low) / 2 + 1.1) * 1.14, ((right - left) / 2 + 1.4) / wide, focus ? 4 : 9);
    const rate = this.isFirst || this.isStill ? 1 : Math.min(1, dt * 1.9 * this.rush);
    this.isFirst = false;
    const { view, camera } = this;
    view.x += ((left + right) / 2 - view.x) * rate;
    // The heading is above and the bar below, so the picture sits between them
    view.y += ((low + high) / 2 + half * (this.width > 700 ? 0.02 : 0.1) - view.y) * rate;
    view.half += (half - view.half) * rate;
    camera.left = -view.half * wide;
    camera.right = view.half * wide;
    camera.top = view.half;
    camera.bottom = -view.half;
    camera.near = 1;
    camera.far = 140;
    camera.position.set(Math.sin(TURN) * Math.cos(RISE), Math.sin(RISE), Math.cos(TURN) * Math.cos(RISE)).multiplyScalar(60).addScaledVector(this.right, view.x).addScaledVector(this.up, view.y);
    camera.updateProjectionMatrix();
    camera.updateMatrixWorld();
  }

  /** Where something in the town is on the screen. */
  onScreen(x: number, y: number, z: number): { x: number; y: number } {
    const p = new THREE.Vector3(x, y, z).project(this.camera);
    return { x: ((p.x + 1) / 2) * this.width, y: ((1 - p.y) / 2) * this.height };
  }

  /** The house under a finger, or 0. */
  pageAt(x: number, y: number): number {
    let best = 0;
    let near = 46;
    for (const house of this.houses.values()) {
      if (!house.isStanding) continue;
      const { x: hx, y: hy } = this.onScreen(house.group.position.x, house.tall * 0.45, house.group.position.z);
      const far = Math.hypot(hx - x, hy - y);
      if (far < near) [best, near] = [house.page, far];
    }
    return best;
  }

  get isBusy() {
    return this.runners.some((r) => r.acts.length > 0);
  }
}

function lengthOf(way: Place[]): number {
  let sum = 0;
  for (let i = 1; i < way.length; i++) sum += Math.hypot(way[i].x - way[i - 1].x, way[i].z - way[i - 1].z);
  return sum;
}

function along(way: Place[], gone: number): Place {
  for (let i = 1; i < way.length; i++) {
    const long = Math.hypot(way[i].x - way[i - 1].x, way[i].z - way[i - 1].z);
    if (gone <= long && long > 0) return { x: way[i - 1].x + ((way[i].x - way[i - 1].x) * gone) / long, z: way[i - 1].z + ((way[i].z - way[i - 1].z) * gone) / long };
    gone -= long;
  }
  return way[way.length - 1];
}

