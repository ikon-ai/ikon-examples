import * as THREE from 'three';
import { Crowd } from './crowd';
import type { Day } from './day';
import { buildGround } from './ground';
import { dispose, Kit, painted } from './kit';
import type { Hand } from './link';
import { HANDS, type Look, mix, PLATE, SIDES, smooth } from './look';
import { People } from './people';
import { buildPremises, type Premises, type Spot } from './premises';
import { Weather } from './weather';

const COINS = 24;
const GROUND = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);

/** One version of the business on its cake stand, with its own light and its own weather. */
export class Plate {
  readonly scene = new THREE.Scene();
  readonly camera = new THREE.PerspectiveCamera(24, 1, 1, 200);
  readonly sun = new THREE.DirectionalLight('#FFF1D8', 3);
  onEvent: (kind: 'paid' | 'left') => void = () => undefined;
  private readonly sky = new THREE.HemisphereLight('#EAF4FF', '#C9B48E', 1.2);
  private readonly world = new THREE.Group();
  private readonly weather = new Weather();
  private readonly coins: THREE.InstancedMesh;
  private readonly flying: { at: Spot; born: number }[] = [];
  private readonly hands = HANDS.map((color) => handShape(color));
  private readonly ray = new THREE.Raycaster();
  private readonly spot = new THREE.Object3D();
  private look: Look | null = null;
  private built = '';
  private land: THREE.Group | null = null;
  private people: People | null = null;
  private premises: Premises | null = null;
  private crowd: Crowd | null = null;
  private height = 0;
  private now = 0;

  constructor(side: number, environment: THREE.Texture) {
    this.scene.environment = environment;
    this.scene.environmentIntensity = 0.35;
    const { sun, sky, world } = this;
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    const c = sun.shadow.camera;
    [c.left, c.right, c.top, c.bottom, c.near, c.far] = [-13, 13, 13, -13, 1, 60];
    sun.shadow.bias = -0.0004;
    sun.shadow.normalBias = 0.03;
    sun.shadow.radius = 5;
    this.scene.add(sun, sun.target, sky, world);
    // The stand: white enamel with a rim in the colour of its version
    const enamel = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.22, metalness: 0.02 });
    const profile = [[0, -1.35], [10.9, -1.35], [11.35, -1.12], [11.35, -0.98], [11.15, -0.92], [10.6, -1.02], [0, -1.02]].map(([x, y]) => new THREE.Vector2(x, y));
    const foot = [[0, -5.4], [4.6, -5.4], [4.7, -5.2], [3.2, -4.7], [1.35, -3.9], [1.05, -2.7], [1.6, -1.9], [3.2, -1.35], [0, -1.35]].map(([x, y]) => new THREE.Vector2(x, y));
    const stand = new Kit()
      .add(new THREE.LatheGeometry(profile, 96), '#FFFDF8')
      .add(new THREE.LatheGeometry(foot, 64), '#FFFDF8')
      .add(new THREE.TorusGeometry(11.32, 0.13, 10, 120), SIDES[side], [0, -1.03, 0], { x: Math.PI / 2 });
    world.add(stand.mesh(enamel));
    const soft = painted(256, 256, (c) => {
      const round = c.createRadialGradient(128, 128, 10, 128, 128, 128);
      round.addColorStop(0, 'rgba(78,98,51,.5)');
      round.addColorStop(0.55, 'rgba(78,98,51,.3)');
      round.addColorStop(1, 'rgba(78,98,51,0)');
      c.fillStyle = round;
      c.fillRect(0, 0, 256, 256);
    });
    const shade = new THREE.Mesh(new THREE.PlaneGeometry(24, 24).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ map: soft, transparent: true, depthWrite: false, toneMapped: false }));
    shade.position.y = -5.4;
    this.scene.add(shade);
    world.add(this.weather.group);
    this.coins = new THREE.InstancedMesh(new THREE.CylinderGeometry(0.2, 0.2, 0.05, 20).rotateX(Math.PI / 2), new THREE.MeshStandardMaterial({ color: '#FFC93C', metalness: 0.35, roughness: 0.3, emissive: '#A86A00', emissiveIntensity: 0.35 }), COINS);
    this.coins.count = 0;
    this.coins.frustumCulled = false;
    world.add(this.coins, ...this.hands);
  }

  show(look: Look, day: Day | null) {
    const servers = Math.max(1, day?.mostServers ?? 1);
    const places = day?.places ?? 0;
    const key = JSON.stringify([look, servers, places]);
    if (key === this.built) return;
    this.built = key;
    if (this.look?.ground !== look.ground) {
      if (this.land) dispose(this.land);
      this.land = buildGround(look.ground);
      this.world.add(this.land);
    }
    if (!this.people || this.look?.goods !== look.goods || this.look.awning !== look.awning || this.look.mode !== look.mode) {
      if (this.people) dispose(this.people.group);
      this.people = new People(look);
      this.world.add(this.people.group);
      this.crowd = null;
    }
    if (this.premises) dispose(this.premises.group);
    this.premises = buildPremises(look, servers, places);
    this.world.add(this.premises.group);
    if (this.crowd && JSON.stringify(this.look) === JSON.stringify(look)) this.crowd.premises = this.premises;
    else this.crowd = new Crowd(this.people, look, this.premises);
    this.crowd.onEvent = (kind, at) => {
      if (kind === 'paid') {
        this.flying.push({ at, born: this.now });
        if (this.flying.length > COINS) this.flying.shift();
      }
      this.onEvent(kind);
    };
    this.look = look;
  }

  /** @param lift How much higher or lower the stand is than usual, because more or less money is left. */
  draw(day: Day | null, minute: number, pace: number, now: number, dt: number, lift: number, hands: Hand[], isStill: boolean) {
    this.now = now;
    const dark = smooth(19.3 * 60, 21.8 * 60, minute) + (1 - smooth(5.5 * 60, 7.5 * 60, minute));
    const wet = this.weather.draw(day?.isRainy ?? false, day?.isFreezing ?? false, now, dt, isStill);
    // The sun goes from left to right, low and warm in the evening
    const along = mix(-0.95, 0.95, smooth(6 * 60, 21 * 60, minute));
    this.sun.position.set(along * 17, 21 - Math.abs(along) * 9, 13);
    this.sun.color.set('#FFF3DC').lerp(new THREE.Color('#FF9E5E'), smooth(0.35, 0.95, Math.abs(along)) * 0.75).lerp(new THREE.Color('#8FA6E8'), Math.min(1, dark));
    this.sun.intensity = mix(3.5, 0.9, wet) * mix(1, 0.3, dark);
    this.sky.intensity = mix(1.35, 1.6, wet) * mix(1, 0.55, dark);
    this.sky.color.set('#EAF4FF').lerp(new THREE.Color('#7E92CF'), dark);
    this.height += (lift - this.height) * (1 - Math.exp(-dt * 3));
    this.world.position.y = this.height;
    this.crowd?.draw(day, minute, pace, dt, now, this.camera);
    if (day) this.premises?.show?.(day, minute, dark, now);
    this.drawCoins(isStill);
    this.hands.forEach((mesh, i) => {
      const hand = hands.find((h) => h.color % HANDS.length === i);
      mesh.visible = !!hand;
      if (!hand) return;
      mesh.position.lerp(this.spot.position.set(hand.x, 1.5 + Math.sin(now * 4) * 0.12, hand.z), 1 - Math.exp(-dt * 12));
    });
    return { dark, wet };
  }

  private drawCoins(isStill: boolean) {
    let n = 0;
    for (const coin of this.flying) {
      const t = (this.now - coin.born) / 0.75;
      if (t > 1 || isStill) continue;
      this.spot.position.set(coin.at.x, (coin.at.y ?? 0) + 1.5 + Math.sin(t * Math.PI * 0.62) * 1.5, coin.at.z - 0.2);
      this.spot.rotation.set(0, t * 9, 0);
      this.spot.scale.setScalar(Math.min(1, t * 6, (1 - t) * 5) * 1.25);
      this.spot.updateMatrix();
      this.coins.setMatrixAt(n++, this.spot.matrix);
    }
    this.coins.count = n;
    this.coins.instanceMatrix.needsUpdate = true;
  }

  /** Where a point of the view, -1 to 1 each way, is on the ground of the plate, or null beside it. */
  under(x: number, y: number): { x: number; z: number } | null {
    this.ray.setFromCamera(new THREE.Vector2(x, y), this.camera);
    GROUND.constant = -this.height;
    const at = this.ray.ray.intersectPlane(GROUND, new THREE.Vector3());
    return at && Math.hypot(at.x, at.z) < PLATE.radius + 1.5 ? { x: at.x, z: at.z } : null;
  }

  close() {
    this.scene.traverse((o) => {
      if (o instanceof THREE.Mesh) o.geometry.dispose();
    });
    this.sun.shadow.map?.dispose();
  }
}

/** A mitten that points down. */
function handShape(color: string): THREE.Mesh {
  const kit = new Kit()
    .add(new THREE.CapsuleGeometry(0.13, 0.55, 6, 12), color, [0, -0.15, 0])
    .ball(0.36, color, 0, 0.45, 0, [1, 0.95, 0.72], 16)
    .add(new THREE.CapsuleGeometry(0.11, 0.24, 6, 10), color, [0.36, 0.32, 0], { z: -0.7 })
    .add(new THREE.TorusGeometry(0.27, 0.11, 10, 24), '#FFFDF6', [0, 0.82, 0], { x: Math.PI / 2 }, [1, 0.8, 1]);
  const mesh = kit.mesh();
  mesh.visible = false;
  mesh.rotation.z = 0.25;
  mesh.scale.setScalar(1.6);
  // A hand over a building points at the ground behind it, so nothing may cover it. It is drawn last, which only something transparent can be
  mesh.material = Object.assign((mesh.material as THREE.Material).clone(), { transparent: true });
  mesh.renderOrder = 10;
  mesh.onBeforeRender = (renderer) => renderer.clearDepth();
  return mesh;
}

