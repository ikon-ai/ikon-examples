import * as THREE from 'three';
import { Air } from '../colors';
import type { Mountain } from '../mountain';
import type { Slope } from '../rules/slope';
import { Lens, type Shot } from './lens';
import { noiseTile } from './noise';
import { Picture } from './picture';
import { RiderFigure, type Moment } from './rider';
import { Sky } from './sky';
import { SnowField } from './snow';
import { Spray } from './spray';
import { Things } from './things';
import { Tracks, type Track } from './tracks';
import { Trees } from './trees';
import { Weather } from './weather';

interface Person {
  figure: RiderFigure;
  track: Track | null;
  moment: Moment;
  wasAir: boolean;
  owed: number;
}

/** What a machine can draw well: full on a computer, light on a phone. */
export interface Quality {
  pixels: number;
  shadow: number;
  tracks: number;
  samples: number;
  spray: number;
  flakes: number;
}

export const QUALITY: Record<'full' | 'light', Quality> = {
  full: { pixels: 1.5, shadow: 2048, tracks: 2048, samples: 4, spray: 2600, flakes: 1500 },
  light: { pixels: 1.25, shadow: 1024, tracks: 1024, samples: 2, spray: 1300, flakes: 700 },
};

/** The mountain with everybody on it. */
export class Stage {
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly air = new Air();
  private readonly noise = noiseTile();
  private readonly tracks: Tracks;
  private readonly snow: SnowField;
  private readonly trees: Trees;
  private readonly sky: Sky;
  private readonly spray: Spray;
  private readonly weather: Weather;
  private readonly things: Things;
  private readonly picture: Picture;
  private readonly sun: THREE.DirectionalLight;
  private readonly fill = new THREE.HemisphereLight();
  private readonly lens = new Lens();
  private readonly people = new Map<string, Person>();
  private slope: Slope | null = null;
  private wind = 0;
  private scale = 1;

  constructor(readonly canvas: HTMLCanvasElement, private readonly quality: Quality, private readonly isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    // The picture makes its own film colours at the very end
    this.renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
    this.renderer.toneMapping = THREE.NoToneMapping;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;

    this.tracks = new Tracks(quality.tracks, 76);
    this.snow = new SnowField(this.air, this.noise, this.tracks);
    this.trees = new Trees(this.air, this.noise);
    this.sky = new Sky(this.air, this.noise);
    this.spray = new Spray(this.air, this.noise, quality.spray);
    this.weather = new Weather(this.air, quality.flakes);
    this.things = new Things(this.air);
    this.picture = new Picture(this.renderer, quality.samples);

    this.sun = new THREE.DirectionalLight();
    this.sun.castShadow = true;
    this.sun.shadow.mapSize.setScalar(quality.shadow);
    this.sun.shadow.bias = -0.0006;
    this.sun.shadow.normalBias = 0.06;
    this.sun.shadow.radius = 1.5;
    Object.assign(this.sun.shadow.camera, { left: -46, right: 46, top: 46, bottom: -46, near: 1, far: 320 });
    this.scene.add(this.sky.group, this.snow.group, this.trees.group, this.things.group, this.spray.mesh, this.weather.mesh, this.sun, this.sun.target, this.fill);
  }

  build(slope: Slope, mountain: Mountain) {
    this.slope = slope;
    this.air.set(mountain);
    const { look } = mountain;
    this.wind = mountain.weather.wind;
    this.sun.color.set(look.sun).lerp(new THREE.Color('#ffffff'), 0.3);
    // A low sun touches the snow at an angle, so it has to be brighter for the same picture
    this.sun.intensity = Math.max(3.1, 6.1 - look.sunHeight * 0.075) * look.light;
    this.fill.color.set(look.sky).lerp(new THREE.Color(look.shade), 0.5).lerp(new THREE.Color('#ffffff'), 0.1);
    this.fill.groundColor.set(look.shade).lerp(new THREE.Color(look.horizon), 0.4);
    this.fill.intensity = 0.95 + 0.35 * look.light;
    [...this.people.keys()].forEach((key) => this.leave(key));
    this.tracks.clear();
    this.sky.build(slope, mountain);
    this.snow.build(slope, mountain);
    this.trees.build(slope, mountain);
    this.things.build(slope, mountain);
    this.spray.set(mountain);
    this.weather.set(mountain);
    this.lens.cut();
  }

  resize(width: number, height: number) {
    const pixels = Math.min(window.devicePixelRatio, this.quality.pixels) * this.scale;
    this.renderer.setPixelRatio(pixels);
    this.renderer.setSize(width, height, false);
    const size = this.renderer.getDrawingBufferSize(new THREE.Vector2());
    this.picture.resize(size.x, size.y);
    this.lens.resize(width, height);
    this.spray.resize(size.y, this.lens.camera.fov);
    this.weather.resize(size.y, this.lens.camera.fov);
  }

  /** Draws fewer pixels on a machine that can't keep up. Returns false when there is nothing left to save. */
  ease(width: number, height: number): boolean {
    if (this.scale < 0.6) return false;
    this.scale *= 0.82;
    this.resize(width, height);
    return true;
  }

  has(key: string) {
    return this.people.has(key);
  }

  arrive(key: string, color: number, isGhost: boolean, name: string, moment: Moment) {
    this.leave(key);
    const figure = new RiderFigure(this.air, color, isGhost, name);
    figure.addTo(this.scene);
    this.people.set(key, { figure, track: isGhost ? null : this.tracks.start(), moment, wasAir: false, owed: 0 });
  }

  leave(key: string) {
    const person = this.people.get(key);
    if (!person) return;
    // The track stays on the slope
    person.figure.removeFrom(this.scene);
    person.figure.close();
    this.people.delete(key);
  }

  move(key: string, moment: Moment) {
    const person = this.people.get(key);
    if (person) person.moment = moment;
  }

  /** Shows which gate comes next. */
  lightGate(next: number) {
    this.things.light(next);
  }

  cut() {
    this.lens.cut();
  }

  /** time: seconds on the mountain that go by in this frame, fewer than dt during a big jump. */
  draw(dt: number, time: number, shot: Shot, followed: string) {
    const { slope } = this;
    if (!slope) return;
    this.air.uniforms.uTime.value += time;
    const now = this.air.uniforms.uTime.value;
    const lead = this.people.get(followed)?.moment;
    for (const person of this.people.values()) {
      const { moment: m, figure } = person;
      figure.show(m, slope, time);
      // A ghost right beside the rider would only be in the way
      if (figure.isGhost && lead) figure.fade(THREE.MathUtils.smoothstep(Math.hypot(m.x - lead.x, m.s - lead.s), 1.2, 5));
      person.track?.add(m.x, -m.s, m.edge, m.air);
      if (!figure.isGhost) this.throwSnow(person, time);
      person.wasAir = m.air;
    }

    if (!lead) return;
    this.lens.follow(slope, lead, shot, dt);
    const eye = this.lens.camera.position;
    this.sky.follow(eye);
    this.trees.near(-eye.z);
    this.things.move(now, this.wind);

    const { uSunDir } = this.air.uniforms;
    const middle = new THREE.Vector3(lead.x, lead.y, -lead.s).lerp(new THREE.Vector3(eye.x, lead.y, eye.z), 0.2);
    middle.z -= 14;
    // Whole steps, or the edges of the shadows would crawl
    middle.set(Math.round(middle.x), Math.round(middle.y), Math.round(middle.z));
    this.sun.target.position.copy(middle);
    this.sun.position.copy(middle).addScaledVector(uSunDir.value, 160);

    this.tracks.draw(this.renderer, lead.x + (lead.x - eye.x) * 0.5, -lead.s + (-lead.s - eye.z) * 0.8);
    this.picture.draw(this.scene, this.lens.camera, uSunDir.value, this.isCalm ? 0 : THREE.MathUtils.smoothstep(lead.v, 17, 36) * 0.8, now, null);
  }

  /** Snow bursts out from under a landing or a fall. */
  burst(m: Moment, power: number) {
    const count = Math.round(26 * power);
    for (let i = 0; i < count; i++) {
      const a = Math.random() * Math.PI * 2;
      const out = (1.5 + Math.random() * 3.5) * power;
      const on = m.v * 0.55;
      this.spray.throw(m.x, m.y + 0.15, -m.s, Math.cos(a) * out + Math.sin(m.heading) * on, 1.2 + Math.random() * 2.8 * power, Math.sin(a) * out - Math.cos(m.heading) * on, 0.7 + Math.random() * 1.1, i % 3 ? 0.022 + Math.random() * 0.03 : 0.4 + Math.random() * 0.4);
    }
  }

  close() {
    [...this.people.keys()].forEach((key) => this.leave(key));
    for (const part of [this.tracks, this.snow, this.trees, this.sky, this.spray, this.weather, this.things, this.picture, this.noise, this.sun]) {
      if ('close' in part) part.close();
      else part.dispose();
    }
    this.renderer.dispose();
  }

  private throwSnow(person: Person, time: number) {
    const { moment: m } = person;
    if (m.air || m.v < 2) return;
    const hard = Math.abs(m.edge);
    const share = this.quality.spray / QUALITY.full.spray;
    person.owed += time * m.v * (2.2 + 17 * hard + (m.fallen ? 8 : 0)) * share;
    const side = m.edge > 0 ? -1 : 1;
    const sin = Math.sin(m.heading);
    const cos = Math.cos(m.heading);
    for (; person.owed >= 1; person.owed--) {
      // Out of the turn, up and a little backwards, from somewhere along the edge of the board
      const along = (Math.random() - 0.65) * 1.5;
      const out = side * (0.6 + Math.random() * 0.5) * hard * m.v * 0.36 + (Math.random() - 0.5) * 1.4;
      const on = m.v * (0.35 + Math.random() * 0.35);
      const up = 0.4 + Math.random() * (0.8 + hard * m.v * 0.17);
      const isGrain = Math.random() < 0.6;
      this.spray.throw(
        m.x + sin * along + cos * side * 0.22,
        m.y + 0.04,
        -m.s - cos * along + sin * side * 0.22,
        sin * on + cos * out,
        up * (isGrain ? 1.5 : 1),
        -cos * on + sin * out,
        isGrain ? 0.5 + Math.random() * 0.6 : 0.7 + Math.random() * 1.1,
        isGrain ? 0.014 + Math.random() * 0.03 : 0.12 + Math.random() * 0.3 * (0.35 + hard),
      );
    }
  }
}
