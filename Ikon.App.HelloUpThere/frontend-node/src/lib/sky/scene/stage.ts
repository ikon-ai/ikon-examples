import * as THREE from 'three';
import type { SkyBeat } from '../../../generated/protocol/sky-beat';
import type { SkyThings } from '../../../generated/protocol/sky-things';
import { DAY, DUSK, godColor, mixHour, newHour, NIGHT } from '../colors';
import { Ground, type LandData, RADIUS } from '../ground';
import { air, clay } from './clay';
import { Clouds, Flock } from './drift';
import { Beams, Effects, Flames } from './effects';
import { Heaven } from './heaven';
import { Lens } from './lens';
import { People, type PersonData } from './people';
import { Picture } from './picture';
import { Planet } from './planet';
import { Things } from './things';

/** What a machine can draw well: full on a computer, light on a phone. */
export const QUALITY = {
  full: { pixels: 1.5, shadow: 2048, samples: 4, blades: 30000, fine: 7 },
  light: { pixels: 1.35, shadow: 1024, samples: 2, blades: 11000, fine: 6 },
};

/** The same as World.DayLength and Land.VillageAt. */
const DAY_LENGTH = 240;
/** How high over the ground a hand carries things. */
const HELD = 1.5;
/** How many of its pixels a slow machine keeps, each time. */
const FEWER = 0.82;
export const VILLAGE = new THREE.Vector3(0, 0.47, 0.88).normalize();

/** The whole picture: the world, everybody on it and the sky around it. */
export class Stage {
  readonly ground: Ground;
  readonly lens: Lens;
  readonly people: People;
  readonly things: Things;
  readonly clouds = new Clouds();
  readonly flock: Flock;
  readonly effects = new Effects();
  readonly beams = new Beams();
  /** How dark it is where the camera looks, 0 to 1. */
  night = 0;
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly material = clay();
  private readonly planet: Planet;
  private readonly heaven = new Heaven();
  private readonly flames: Flames;
  private readonly picture: Picture;
  private readonly sun = new THREE.DirectionalLight();
  private readonly moon = new THREE.DirectionalLight('#8c9cff', 0.5);
  private readonly soft = new THREE.AmbientLight();
  private readonly hour = newHour();
  private readonly hands = new Map<number, THREE.Sprite>();
  private readonly spot = spotPicture();
  private time = 0;
  private rite = 0;
  private hasStars = false;
  private scale = 1;
  private smoke = 0;
  private flies = 0;

  constructor(canvas: HTMLCanvasElement, land: LandData, people: PersonData[], private readonly quality: (typeof QUALITY)['full'], isCalm: boolean) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
    // The picture makes its own film colours at the very end
    this.renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
    this.renderer.toneMapping = THREE.NoToneMapping;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;

    this.ground = new Ground(land);
    this.lens = new Lens(this.ground);
    this.planet = new Planet(this.ground, VILLAGE, quality.blades, quality.fine);
    this.people = new People(people, this.material, this.ground);
    this.things = new Things(this.ground, this.material);
    this.flock = new Flock(this.material, this.ground);
    this.flames = new Flames(this.ground.at(VILLAGE), VILLAGE);
    this.picture = new Picture(this.renderer, quality.samples);
    air.uWind.value = isCalm ? 0.35 : 1;

    this.sun.castShadow = true;
    this.sun.shadow.mapSize.setScalar(quality.shadow);
    this.sun.shadow.bias = -0.0008;
    this.sun.shadow.normalBias = 0.03;
    this.sun.shadow.radius = 2.2;
    this.scene.add(this.heaven.group, this.planet.group, this.things.group, this.people.group, this.flock.group, this.clouds.group, this.effects.mesh, this.flames.group, this.beams.group, this.sun, this.sun.target, this.moon, this.soft);
  }

  resize(width: number, height: number) {
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, this.quality.pixels) * this.scale);
    this.renderer.setSize(width, height, false);
    const size = this.renderer.getDrawingBufferSize(new THREE.Vector2());
    this.picture.resize(size.x, size.y);
    this.lens.resize(width, height);
    this.effects.resize(size.y, this.lens.camera.fov);
    this.heaven.resize(size.y);
  }

  /** Draws fewer pixels on a machine that can't keep up. Returns false when there is nothing left to save. */
  ease(width: number, height: number): boolean {
    if (this.scale < 0.6) return false;
    this.scale *= FEWER;
    this.resize(width, height);
    return true;
  }

  /** Takes back the last step of ease. */
  sharpen(width: number, height: number) {
    this.scale /= FEWER;
    this.resize(width, height);
  }

  setBeat(beat: SkyBeat, me: number) {
    // The clock runs on by itself between two beats and is only put right when it is far off
    if (Math.abs(beat.Time - this.time) > 0.6) this.time = beat.Time;
    else this.time += (beat.Time - this.time) * 0.1;
    this.rite = beat.Rite;
    this.people.set(beat.Walkers);
    this.clouds.set(beat.Drifters);
    this.flock.set(beat.Grazers);
    this.things.lift(new Map(beat.Lifted.map((l) => [l.Id, this.ground.at(new THREE.Vector3(l.X, l.Y, l.Z).normalize(), undefined, HELD)])));
    this.setHands(beat, me);
  }

  setThings(things: SkyThings) {
    this.things.set(things.Things);
    this.heaven.setStars(things.Lights.map((l) => ({ id: l.Id, at: new THREE.Vector3(l.X, l.Y, l.Z).normalize(), color: l.Color })), !this.hasStars);
    this.hasStars = true;
  }

  draw(dt: number) {
    this.time += dt;
    air.uTime.value += dt;
    this.lens.draw(dt);
    const { camera } = this.lens;

    const turn = (this.time / DAY_LENGTH) * Math.PI * 2;
    const sunAt = air.uSun.value.set(Math.sin(turn) * 0.878, 0.479, Math.cos(turn) * 0.878).normalize();
    const lit = this.lens.focus.dot(sunAt);
    this.night = 1 - THREE.MathUtils.smoothstep(lit, -0.28, 0.02);
    if (lit > 0.18) mixHour(this.hour, DUSK, DAY, THREE.MathUtils.smoothstep(lit, 0.18, 0.5));
    else mixHour(this.hour, NIGHT, DUSK, THREE.MathUtils.smoothstep(lit, -0.26, 0.16));
    air.uNight.value = this.night;
    air.uRim.value.copy(this.hour.middle).lerp(this.hour.low, 0.4);

    // Shadows only where the camera looks, so that they are sharp close by
    const wide = 4 + 6.5 * (1 - THREE.MathUtils.smoothstep(this.lens.closeness, 0.2, 0.75));
    const middle = this.lens.focus.multiplyScalar(RADIUS * THREE.MathUtils.smoothstep(this.lens.closeness, 0.2, 0.75));
    const shadow = this.sun.shadow.camera;
    if (Math.abs(shadow.right - wide) > 0.05) {
      Object.assign(shadow, { left: -wide, right: wide, top: wide, bottom: -wide, near: 1, far: 60 });
      shadow.updateProjectionMatrix();
    }
    this.sun.target.position.copy(middle);
    this.sun.position.copy(middle).addScaledVector(sunAt, 30);
    // Low over the horizon the sun is warm everywhere it still reaches
    this.sun.color.copy(DUSK.sun).lerp(DAY.sun, THREE.MathUtils.smoothstep(lit, 0.1, 0.55));
    this.sun.intensity = 3.3;
    this.moon.position.copy(sunAt).multiplyScalar(-20).add(new THREE.Vector3(7, 12, 0));
    this.moon.intensity = 0.1 + 1.1 * this.night;
    this.soft.color.copy(this.hour.soft);
    this.soft.intensity = this.hour.softness;

    this.heaven.follow(this.hour, camera);
    this.people.draw(air.uTime.value, dt, camera.position, this.rite, this.flames.group.position, this.things.solid);
    this.things.draw(dt);
    this.flock.draw(air.uTime.value, dt, this.things.solid);
    this.clouds.draw(dt, this.sun.color.clone().lerp(this.hour.sun, this.night), this.hour.soft, camera.position, this.ground.at(this.lens.focus));
    this.flames.draw(air.uTime.value, this.night, camera.position);
    this.puff(dt);
    this.effects.draw(dt, this.hour.soft);
    this.beams.draw(dt, (who) => this.people.all.get(who) ?? null);
    const near = this.lens.closeness;
    this.picture.draw(this.scene, camera, 0.53, 0.44 - 0.27 * near, air.uTime.value);
  }

  /** Moves what this window's hand holds. */
  carry(id: number, dir: THREE.Vector3) {
    this.people.all.get(id)?.hold(dir);
    const drifting = this.flock.all.get(id) ?? this.clouds.all.get(id);
    drifting?.want.copy(dir);
    const thing = this.things.all.get(id);
    if (thing) thing.held = this.ground.at(dir, undefined, HELD);
  }

  /** Where a ray from the screen meets the world, as a direction, or null when it goes past. x and y: -1 to 1. above: how high over the sea. */
  reach(x: number, y: number, above: number): THREE.Vector3 | null {
    const ray = new THREE.Raycaster();
    ray.setFromCamera(new THREE.Vector2(x, y), this.lens.camera);
    if (above > 0) return ray.ray.intersectSphere(new THREE.Sphere(new THREE.Vector3(), RADIUS + above), new THREE.Vector3())?.normalize() ?? null;
    // Step along the ray until it is under the ground
    const p = ray.ray.intersectSphere(new THREE.Sphere(new THREE.Vector3(), RADIUS + 1.9), new THREE.Vector3());
    if (!p) return null;
    for (let i = 0; i < 90; i++) {
      p.addScaledVector(ray.ray.direction, 0.1);
      const dir = p.clone().normalize();
      if (p.length() <= RADIUS + Math.max(0, this.ground.height(dir.x, dir.y, dir.z))) return dir;
      if (p.length() > RADIUS + 2.4) return null;
    }
    return null;
  }

  /** The direction of the sky behind a point of the screen. */
  skyAt(x: number, y: number): THREE.Vector3 {
    const ray = new THREE.Raycaster();
    ray.setFromCamera(new THREE.Vector2(x, y), this.lens.camera);
    return ray.ray.direction.clone().normalize();
  }

  /** Where a point of the world is on the screen, in pixels, and whether the world is not in front of it. */
  project(at: THREE.Vector3, width: number, height: number): { x: number; y: number; isSeen: boolean; far: number } {
    const p = at.clone().project(this.lens.camera);
    const eye = this.lens.camera.position;
    const way = at.clone().sub(eye);
    const far = way.length();
    way.normalize();
    const along = -eye.dot(way);
    const closest = eye.clone().addScaledVector(way, along).length();
    const isHidden = along > 0 && along < far && closest < RADIUS * 0.985;
    return { x: (p.x * 0.5 + 0.5) * width, y: (0.5 - p.y * 0.5) * height, isSeen: p.z < 1 && !isHidden, far };
  }

  close() {
    for (const part of [this.planet, this.people, this.things, this.clouds, this.flock, this.effects, this.beams, this.heaven, this.flames, this.picture]) part.close();
    this.hands.forEach((s) => s.material.dispose());
    this.spot.dispose();
    this.material.dispose();
    this.sun.dispose();
    this.renderer.dispose();
  }

  private setHands(beat: SkyBeat, me: number) {
    const there = new Set(beat.Hands.filter((h) => h.Client !== me).map((h) => h.Client));
    for (const [client, sprite] of this.hands) {
      if (there.has(client)) continue;
      this.scene.remove(sprite);
      sprite.material.dispose();
      this.hands.delete(client);
    }
    for (const h of beat.Hands) {
      if (h.Client === me) continue;
      let sprite = this.hands.get(h.Client);
      if (!sprite) {
        sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: this.spot, color: godColor(h.Color), blending: THREE.AdditiveBlending, depthWrite: false, transparent: true }));
        sprite.scale.setScalar(1.5);
        sprite.renderOrder = 8;
        this.hands.set(h.Client, sprite);
        this.scene.add(sprite);
      }
      sprite.position.lerp(this.ground.at(new THREE.Vector3(h.X, h.Y, h.Z).normalize(), undefined, 0.7), 0.6);
    }
  }

  /** Smoke from the chimneys and the fire, fireflies at night. */
  private puff(dt: number) {
    this.smoke += dt;
    if (this.smoke > 0.16) {
      this.smoke = 0;
      const huts = [...this.things.all.values()].filter((t) => t.kind === 'hut' && t.mark.includes('-12-'));
      const hut = huts[Math.floor(Math.random() * huts.length)];
      if (hut) {
        const at = new THREE.Vector3(0.3, 1.2, -0.16).applyQuaternion(hut.group.quaternion).add(hut.group.position);
        this.effects.throw({ at, way: hut.home.clone().multiplyScalar(0.28).add(new THREE.Vector3(0.09, 0, 0)), color: new THREE.Color('#fff3ea'), size: 0.075, life: 3.4, weight: -0.1, light: 0 });
      }
      const fire = this.flames.group.position;
      const up = fire.clone().normalize();
      this.effects.throw({ at: fire.clone().addScaledVector(up, 0.4).add(new THREE.Vector3((Math.random() - 0.5) * 0.2, 0, 0)), way: up.clone().multiplyScalar(0.6).add(new THREE.Vector3(Math.random() - 0.5, 0, Math.random() - 0.5).multiplyScalar(0.25)), color: new THREE.Color('#ff9a4a'), size: 0.022, life: 1.5, weight: -0.3, light: 1 });
    }
    this.flies += dt * this.night * 9;
    for (; this.flies > 1; this.flies--) {
      const dir = this.lens.focus.add(new THREE.Vector3(Math.random() - 0.5, Math.random() - 0.5, Math.random() - 0.5).multiplyScalar(1.1)).normalize();
      if (this.ground.height(dir.x, dir.y, dir.z) < 0.15) continue;
      this.effects.throw({ at: this.ground.at(dir, undefined, 0.15 + Math.random() * 0.5), way: new THREE.Vector3(Math.random() - 0.5, Math.random() - 0.5, Math.random() - 0.5).multiplyScalar(0.35), color: new THREE.Color('#d8ff7a'), size: 0.035, life: 3, weight: -0.02, light: 1 });
    }
    for (const [id, cloud] of this.clouds.all) {
      if (!cloud.rains || Math.random() > dt * 24) continue;
      const dir = cloud.dir.clone().add(new THREE.Vector3(Math.random() - 0.5, Math.random() - 0.5, Math.random() - 0.5).multiplyScalar(0.24)).normalize();
      this.effects.burst(dir, this.ground.at(dir, undefined, 0.02), '#dff6ff', 1 + (id % 2), { fast: 0.35, size: 0.022, life: 0.4, up: 0.7 });
    }
  }
}

/** A soft round spot for the hands of the others. */
function spotPicture(): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 128;
  const c = canvas.getContext('2d')!;
  const g = c.createRadialGradient(64, 64, 0, 64, 64, 64);
  g.addColorStop(0, 'rgba(255,255,255,1)');
  g.addColorStop(0.16, 'rgba(255,255,255,0.75)');
  g.addColorStop(0.4, 'rgba(255,255,255,0.22)');
  g.addColorStop(1, 'rgba(255,255,255,0)');
  c.fillStyle = g;
  c.fillRect(0, 0, 128, 128);
  return new THREE.CanvasTexture(canvas);
}
