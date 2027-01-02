import * as THREE from 'three';
import { colorOf } from '../look';
import { AIR, type Light } from './light';

const LANES = 64;
const NUMBERS = 18;
const STAYS = 300;
// What somebody who has left drew stays this long for strangers
const STAYS_SHORT = 20;
const GONE = -99999;
const NEAR_FINGER = 18;

const enum Kind {
  Trail,
  Drawing,
  Short,
}

interface Pen {
  /** The segment that is still being drawn, at the tail of the aeroplane. */
  lane: number;
  last: THREE.Vector3;
  lastAt: number;
  way: THREE.Vector3;
  before: number;
  color: number;
}

export interface TrailPoint {
  x: number;
  y: number;
  z: number;
  /** Seconds on the clock of the page. */
  at: number;
}

/** Everything that was written into the sky: soft ribbons that turn to the eye, widen and fade. */
export class Trails {
  readonly scene = new THREE.Scene();
  private readonly data: Float32Array;
  private readonly buffer: THREE.InstancedInterleavedBuffer;
  private readonly shape = new THREE.InstancedBufferGeometry();
  private readonly material: THREE.ShaderMaterial;
  private readonly pens = new Map<number, Pen>();
  private readonly lanes = Array.from({ length: LANES }, (_, i) => i);
  private next = LANES;
  /** Whose each segment is. 0 is nobody. */
  private readonly owners: Int32Array;
  private readonly kinds = new Map<number, Kind>();

  constructor(light: Light, private readonly room: number) {
    this.data = new Float32Array(room * NUMBERS).fill(0);
    this.owners = new Int32Array(room);
    // Time far in the past: not there
    for (let i = 0; i < room; i++) this.data[i * NUMBERS + 3] = this.data[i * NUMBERS + 7] = GONE;
    this.buffer = new THREE.InstancedInterleavedBuffer(this.data, NUMBERS, 1);
    this.buffer.setUsage(THREE.DynamicDrawUsage);
    const along = 4;
    const quad = new THREE.PlaneGeometry(1, 2, along, 1).translate(0.5, 0, 0);
    this.shape.setAttribute('position', quad.getAttribute('position'));
    this.shape.setIndex(quad.index);
    const names: [string, number, number][] = [['aFrom', 4, 0], ['aTo', 4, 4], ['aWayFrom', 3, 8], ['aWayTo', 3, 11], ['aPaint', 4, 14]];
    names.forEach(([name, size, at]) => this.shape.setAttribute(name, new THREE.InterleavedBufferAttribute(this.buffer, size, at)));
    this.shape.instanceCount = room;
    this.material = new THREE.ShaderMaterial({
      uniforms: {
        ...light.uniforms,
        uNow: { value: 0 },
        uSize: { value: new THREE.Vector2() },
        uDepth: { value: null },
        uCloud: { value: null },
        uCloudFar: { value: null },
        uReach: { value: new THREE.Vector2() },
      },
      vertexShader: RIBBON,
      fragmentShader: SMOKE,
      transparent: true,
      premultipliedAlpha: true,
      blending: THREE.CustomBlending,
      blendSrc: THREE.OneFactor,
      blendDst: THREE.OneMinusSrcAlphaFactor,
      depthTest: false,
      depthWrite: false,
      side: THREE.DoubleSide,
    });
    const mesh = new THREE.Mesh(this.shape, this.material);
    mesh.frustumCulled = false;
    this.scene.add(mesh);
  }

  /** Draws on at the tail of an aeroplane. isOn false lifts the pen. */
  draw(pilot: number, x: number, y: number, z: number, now: number, isOn: boolean, color: number) {
    let pen = this.pens.get(pilot);
    const here = new THREE.Vector3(x, y, z);
    if (!isOn || (pen && pen.last.distanceTo(here) > 160)) {
      if (pen) this.lift(pilot);
      return;
    }
    if (!pen) {
      const lane = this.lanes.pop();
      if (lane === undefined) return;
      pen = { lane, last: here, lastAt: now, way: new THREE.Vector3(), before: -1, color };
      this.pens.set(pilot, pen);
      return;
    }
    const step = here.clone().sub(pen.last);
    const far = step.length();
    if (far < 0.5) return;
    const way = step.divideScalar(far);
    const bend = pen.way.lengthSq() > 0 ? pen.way.clone().add(way).normalize() : way;
    if (far > 20) {
      if (pen.before >= 0) this.bend(pen.before, bend);
      const slot = this.take();
      this.write(slot, pilot, pen.last, pen.lastAt, here, now, bend, way, pen.color);
      Object.assign(pen, { last: here, lastAt: now, way, before: slot });
      this.hide(pen.lane);
    } else this.write(pen.lane, pilot, pen.last, pen.lastAt, here, now, pen.way.lengthSq() > 0 ? pen.way : way, way, pen.color);
  }

  lift(pilot: number) {
    const pen = this.pens.get(pilot);
    if (!pen) return;
    this.hide(pen.lane);
    this.lanes.push(pen.lane);
    this.pens.delete(pilot);
  }

  /** Takes everything that one pilot drew out of the sky. */
  wipe(pilot: number) {
    this.lift(pilot);
    this.kinds.delete(pilot);
    this.owners.forEach((owner, slot) => owner === pilot && this.hide(slot));
  }

  /** The trail of somebody who has left fades after seconds instead of minutes. */
  private shorten(pilot: number) {
    if (this.kinds.get(pilot) === Kind.Short) return;
    this.kinds.set(pilot, Kind.Short);
    this.owners.forEach((owner, slot) => {
      if (owner !== pilot) return;
      this.data[slot * NUMBERS + 17] = Kind.Short;
      this.sent(slot);
    });
  }

  /** Lifts the pens of those who left. Strangers see what they drew only a little longer. */
  leave(here: (pilot: number) => boolean, isShared: boolean) {
    for (const pilot of [...this.pens.keys()]) if (!here(pilot)) this.lift(pilot);
    if (!isShared) return;
    for (const [pilot, kind] of [...this.kinds]) {
      if (!here(pilot)) this.shorten(pilot);
      // Somebody whose page slept is back, and what they draw from now on stays
      else if (kind === Kind.Short) this.kinds.set(pilot, Kind.Trail);
    }
  }

  /** Whose trail is under a finger. x and y are in pixels from the top left corner. */
  at(camera: THREE.PerspectiveCamera, x: number, y: number, width: number, height: number, now: number): number | null {
    const place = new THREE.Vector3();
    let best = NEAR_FINGER;
    let found: number | null = null;
    this.owners.forEach((owner, slot) => {
      const from = slot * NUMBERS;
      if (owner === 0 || now - this.data[from + 3] > (this.data[from + 17] === Kind.Short ? STAYS_SHORT : STAYS)) return;
      place.fromArray(this.data, from).project(camera);
      if (place.z > 1) return;
      const far = Math.hypot((place.x * 0.5 + 0.5) * width - x, (0.5 - place.y * 0.5) * height - y);
      if (far < best) [best, found] = [far, owner];
    });
    return found;
  }

  /** Puts a whole stroke into the sky. pilot: the one whose trail it is, who draws on from its end, or null for a kept drawing, which shines. */
  add(points: TrailPoint[], color: number, pilot: number | null, now: number) {
    const places = points.map((p) => new THREE.Vector3(p.x, p.y, p.z));
    const wayAt = (i: number) => places[Math.min(i + 1, places.length - 1)].clone().sub(places[Math.max(i - 1, 0)]).normalize();
    for (let i = 1; i < places.length; i++) {
      this.write(this.take(), pilot, places[i - 1], points[i - 1].at, places[i], points[i].at, wayAt(i - 1), wayAt(i), color);
    }
    const end = points.length - 1;
    if (pilot === null || now - points[end].at > 2) return;
    this.lift(pilot);
    const lane = this.lanes.pop();
    if (lane !== undefined) this.pens.set(pilot, { lane, last: places[end], lastAt: points[end].at, way: wayAt(end), before: -1, color });
  }

  /** Takes away what the sky had before, except the drawings that come right after. */
  clear() {
    for (const pilot of [...this.pens.keys()]) this.lift(pilot);
    this.kinds.clear();
    for (let i = 0; i < this.room; i++) this.data[i * NUMBERS + 3] = this.data[i * NUMBERS + 7] = GONE;
    this.buffer.clearUpdateRanges();
    this.buffer.needsUpdate = true;
  }

  show(renderer: THREE.WebGLRenderer, camera: THREE.PerspectiveCamera, now: number, depth: THREE.Texture, clouds: THREE.WebGLRenderTarget, width: number, height: number) {
    const u = this.material.uniforms;
    u.uNow.value = now;
    u.uSize.value.set(width, height);
    u.uDepth.value = depth;
    u.uCloud.value = clouds.textures[0];
    u.uCloudFar.value = clouds.textures[1];
    u.uReach.value.set(camera.near, camera.far);
    renderer.render(this.scene, camera);
    this.buffer.clearUpdateRanges();
  }

  close() {
    this.shape.dispose();
    this.material.dispose();
  }

  private take() {
    const slot = this.next;
    this.next = this.next + 1 >= this.room ? LANES : this.next + 1;
    return slot;
  }

  private hide(slot: number) {
    this.data[slot * NUMBERS + 3] = this.data[slot * NUMBERS + 7] = GONE;
    this.sent(slot);
  }

  private bend(slot: number, way: THREE.Vector3) {
    way.toArray(this.data, slot * NUMBERS + 11);
    this.sent(slot);
  }

  private write(slot: number, pilot: number | null, a: THREE.Vector3, aAt: number, b: THREE.Vector3, bAt: number, wayA: THREE.Vector3, wayB: THREE.Vector3, color: number) {
    const c = new THREE.Color(colorOf(color));
    if (pilot !== null && !this.kinds.has(pilot)) this.kinds.set(pilot, Kind.Trail);
    const kind = pilot === null ? Kind.Drawing : this.kinds.get(pilot)!;
    this.owners[slot] = pilot ?? 0;
    this.data.set([a.x, a.y, a.z, aAt, b.x, b.y, b.z, bAt, wayA.x, wayA.y, wayA.z, wayB.x, wayB.y, wayB.z, c.r, c.g, c.b, kind], slot * NUMBERS);
    this.sent(slot);
  }

  private sent(slot: number) {
    this.buffer.addUpdateRange(slot * NUMBERS, NUMBERS);
    this.buffer.needsUpdate = true;
  }
}

const RIBBON = /* glsl */ `
attribute vec4 aFrom;
attribute vec4 aTo;
attribute vec3 aWayFrom;
attribute vec3 aWayTo;
attribute vec4 aPaint;
uniform float uNow;
uniform vec2 uSize;
varying vec3 vPlace;
varying float vAcross;
varying float vAge;
varying float vThick;
varying float vRound;
varying vec4 vPaint;
void main() {
  float t = position.x;
  float age = uNow - mix(aFrom.w, aTo.w, t);
  if (age > (aPaint.a == 2.0 ? ${STAYS_SHORT.toFixed(1)} : ${STAYS.toFixed(1)})) { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); return; }
  float far = distance(aFrom.xyz, aTo.xyz);
  // A curve through the points instead of straight lines
  float t2 = t * t, t3 = t2 * t;
  vec3 p = (2.0 * t3 - 3.0 * t2 + 1.0) * aFrom.xyz + (t3 - 2.0 * t2 + t) * aWayFrom * far + (-2.0 * t3 + 3.0 * t2) * aTo.xyz + (t3 - t2) * aWayTo * far;
  vec3 way = normalize(mix(aWayFrom, aWayTo, t));
  vec3 eye = cameraPosition - p;
  float away = length(eye);
  vec3 side = cross(way, eye / away);
  float flatness = length(side);
  side = flatness > 0.001 ? side / flatness : vec3(0.0, 1.0, 0.0);
  float wide = aPaint.a == 1.0 ? 5.0 : 0.5 + 5.6 * (1.0 - exp(-age / 28.0)) + age * 0.012;
  // From far away a trail stays a fine line and does not break into dots
  float pixel = away * 2.0 / (projectionMatrix[1][1] * uSize.y);
  float shown = max(wide, pixel * 1.5);
  vThick = min(1.0, wide / shown + 0.35);
  p += side * shown * position.y;
  vPlace = p;
  vAcross = position.y;
  vAge = age;
  vRound = flatness;
  vPaint = aPaint;
  gl_Position = projectionMatrix * viewMatrix * vec4(p, 1.0);
}`;

const SMOKE = /* glsl */ `
${AIR}
uniform sampler2D uDepth;
uniform sampler2D uCloud;
uniform sampler2D uCloudFar;
uniform vec2 uSize;
uniform vec2 uReach;
varying vec3 vPlace;
varying float vAcross;
varying float vAge;
varying float vThick;
varying float vRound;
varying vec4 vPaint;
void main() {
  vec2 at = gl_FragCoord.xy / uSize;
  float z = texture2D(uDepth, at).r;
  float world = uReach.x * uReach.y / (uReach.y - z * (uReach.y - uReach.x));
  float here = uReach.x * uReach.y / (uReach.y - gl_FragCoord.z * (uReach.y - uReach.x));
  float open = smoothstep(0.0, 1.5, world - here);
  if (open <= 0.0) discard;
  float far = length(vPlace - cameraPosition);
  float soft = pow(max(0.0, 1.0 - vAcross * vAcross), 1.4);
  float close = 1.0 - smoothstep(150.0, 900.0, far);
  float puffs = texture2D(uNoise, vec2(vPlace.x + vPlace.y, vPlace.z - vPlace.y) / 46.0).g;
  soft *= mix(1.0, smoothstep(0.1, 0.75, puffs + soft * 0.55), close * smoothstep(2.0, 20.0, vAge));
  bool isDrawing = vPaint.a > 0.5 && vPaint.a < 1.5;
  vec2 fades = vPaint.a > 1.5 ? vec2(${(STAYS_SHORT - 8).toFixed(1)}, ${STAYS_SHORT.toFixed(1)}) : vec2(${(STAYS - 60).toFixed(1)}, ${STAYS.toFixed(1)});
  float alpha = soft * vThick * open * (isDrawing ? 0.95 : 0.9) * smoothstep(0.0, 0.35, vAge + (isDrawing ? 1.0 : 0.0)) * (1.0 - smoothstep(fades.x, fades.y, vAge));
  // Near the eye it would cover everything
  alpha *= smoothstep(12.0, 70.0, far);
  // Clouds in front hide it
  float cloud = texture2D(uCloudFar, at).r;
  alpha *= mix(1.0, texture2D(uCloud, at).a, smoothstep(-120.0, 120.0, far - cloud));
  float toSun = max(dot(normalize(vPlace - cameraPosition), uSun), 0.0);
  vec3 paint = mix(vec3(1.0), vPaint.rgb, isDrawing ? 0.0 : 0.3);
  vec3 c = paint * (uSunLight * (0.34 + 0.4 * pow(toSun, 5.0)) * openAt(vPlace) + uShade * 0.85 + uHorizon * 0.12);
  if (isDrawing) c = c * 0.5 + vec3(1.3, 1.0, 0.72) * (0.55 + 0.35 * uNight);
  c = throughAir(c, vPlace);
  gl_FragColor = vec4(c * alpha, alpha);
}`;
