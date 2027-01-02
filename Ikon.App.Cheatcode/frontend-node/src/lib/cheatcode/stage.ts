import * as THREE from 'three';
import { Hero } from './hero';
import type { CameraPlan, Frame, Look, World } from './sandbox';
import { build, drop, material } from './shapes';

const BITS = 420;
const BEAMS = 0.34;
const reused = { o: new THREE.Object3D(), v: new THREE.Vector3(), eye: new THREE.Vector3(), c: new THREE.Color() };

interface Shown {
  group: THREE.Group;
  model: THREE.Object3D;
  look: Look;
  beam?: THREE.Mesh;
}

const SEA = {
  vertex: `
    varying vec3 at;
    #include <fog_pars_vertex>
    void main() {
      vec4 worldPosition = modelMatrix * vec4(position, 1.0);
      at = worldPosition.xyz;
      vec4 mvPosition = viewMatrix * worldPosition;
      gl_Position = projectionMatrix * mvPosition;
      #include <fog_vertex>
    }`,
  // Foam rings where the islands come up, and light that wanders over the water
  fragment: `
    uniform float time; uniform vec3 color; uniform float solid; uniform vec3 shores[12];
    varying vec3 at;
    #include <fog_pars_fragment>
    float wave(vec2 p) { return sin(p.x * 0.7 + time * 0.9) * sin(p.y * 0.8 - time * 0.7) + sin((p.x + p.y) * 0.45 + time * 0.6) * 0.6; }
    void main() {
      vec2 p = at.xz;
      float w = wave(p + vec2(wave(p * 0.4) * 1.5));
      float far = smoothstep(20.0, 120.0, distance(p, cameraPosition.xz));
      float shine = smoothstep(1.02, 1.16, w) * (1.0 - far) * (1.0 - solid);
      float foam = 0.0; float shallow = 0.0;
      for (int i = 0; i < 12; i++) {
        if (shores[i].z <= 0.0) continue;
        float d = distance(p, shores[i].xy) - shores[i].z;
        float ring = d - 0.35 - 0.22 * sin(time * 1.1 + float(i)) - w * 0.12;
        foam = max(foam, 1.0 - smoothstep(0.0, 0.16, abs(ring)));
        foam = max(foam, 1.0 - smoothstep(-0.1, 0.1, d - 0.12));
        shallow = max(shallow, 1.0 - smoothstep(0.0, 5.0, d));
      }
      vec3 c = mix(color, color * 1.25 + vec3(0.06, 0.1, 0.08), shallow * 0.55);
      c = mix(c, vec3(0.88, 0.96, 1.0), solid * (0.8 + 0.1 * sin(p.x * 3.0 + sin(p.y * 2.0) * 2.0)));
      c = mix(c, vec3(1.0), clamp(foam * 0.85 * (1.0 - solid) + shine * 0.4, 0.0, 1.0));
      gl_FragColor = vec4(c, mix(0.74 + far * 0.26 + foam * 0.2, 0.97, solid));
      #include <tonemapping_fragment>
      #include <colorspace_fragment>
      #include <fog_fragment>
    }`,
};

const SKY = {
  vertex: 'varying vec3 dir; void main() { dir = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
  fragment: `
    uniform vec3 sky; uniform vec3 horizon; varying vec3 dir;
    void main() {
      float h = normalize(dir).y;
      gl_FragColor = vec4(mix(horizon, sky, smoothstep(-0.02, 0.42, h)), 1.0);
      #include <colorspace_fragment>
    }`,
};

// The rules never have more than 450 things. A cheat can replace the rules in its worker, so the picture has a limit of its own
const MOST_THINGS = 500;

/** The picture: everything the rules say is there, the light, the sea and the camera. */
export class Stage {
  /** Where the camera looks, turned by the player. */
  yaw = Math.PI;
  pitch = 0.36;
  private readonly renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
  private readonly scene = new THREE.Scene();
  private readonly camera = new THREE.PerspectiveCamera(50, 1, 0.1, 600);
  private readonly sun = new THREE.DirectionalLight('#fff0d8', 2.9);
  private readonly fill = new THREE.HemisphereLight('#dff2ff', '#d9a98a', 1.7);
  private readonly fog = new THREE.Fog('#ffe9d2', 55, 190);
  private readonly sea: THREE.Mesh<THREE.PlaneGeometry, THREE.ShaderMaterial>;
  private readonly sky: THREE.Mesh<THREE.SphereGeometry, THREE.ShaderMaterial>;
  private readonly clouds = new THREE.Group();
  private readonly hero = new Hero();
  private readonly things = new Map<number, Shown>();
  private readonly beam = new THREE.CylinderGeometry(0.55, 0.55, 46, 20, 1, true).translate(0, 23, 0);
  private readonly beamLook: THREE.MeshBasicMaterial;
  private readonly bits: THREE.InstancedMesh;
  private readonly bitData = Array.from({ length: BITS }, () => ({ x: 0, y: -99, z: 0, vx: 0, vy: 0, vz: 0, life: 0, size: 0 }));
  private nextBit = 0;
  private plan: CameraPlan = { view: 'behind', distance: 11, fov: 50 };
  private grass = '#8ccb5e';
  private me: Frame['me'] | null = null;
  private readonly focus = new THREE.Vector3(0, 3, 6);
  private shaking = 0;
  private settled = false;
  private time = 0;

  constructor(private readonly host: HTMLElement) {
    const { renderer, scene, sun } = this;
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.toneMapping = THREE.NeutralToneMapping;
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    renderer.domElement.style.cssText = 'display:block;width:100%;height:100%;touch-action:none';
    host.prepend(renderer.domElement);
    scene.fog = this.fog;

    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -34, right: 34, top: 34, bottom: -34, near: 1, far: 160 });
    sun.shadow.normalBias = 0.06;
    sun.shadow.bias = -0.0004;
    sun.shadow.radius = 4;

    this.sea = new THREE.Mesh(
      new THREE.PlaneGeometry(900, 900),
      new THREE.ShaderMaterial({
        uniforms: THREE.UniformsUtils.merge([THREE.UniformsLib.fog, { time: { value: 0 }, color: { value: new THREE.Color('#2f9fb5') }, solid: { value: 0 }, shores: { value: Array.from({ length: 12 }, () => new THREE.Vector3()) } }]),
        vertexShader: SEA.vertex,
        fragmentShader: SEA.fragment,
        transparent: true,
        fog: true,
      }),
    );
    this.sea.rotation.x = -Math.PI / 2;
    this.sky = new THREE.Mesh(new THREE.SphereGeometry(500, 32, 20), new THREE.ShaderMaterial({ uniforms: { sky: { value: new THREE.Color('#7cc4e8') }, horizon: { value: new THREE.Color('#ffe9d2') } }, vertexShader: SKY.vertex, fragmentShader: SKY.fragment, side: THREE.BackSide, depthWrite: false }));

    const puff = new THREE.SphereGeometry(1, 20, 14);
    const white = new THREE.MeshBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0.82, fog: false });
    for (let i = 0; i < 11; i++) {
      const cloud = new THREE.Group();
      const turn = i * 2.4;
      for (let k = 0; k < 4; k++) {
        const m = new THREE.Mesh(puff, white);
        m.position.set((k - 1.5) * 5.2, Math.sin(k * 2 + i) * 1.1, 0);
        m.scale.set(5.4 - Math.abs(k - 1.5) * 1.3, 3.4 - Math.abs(k - 1.5) * 0.8, 3);
        cloud.add(m);
      }
      cloud.position.set(Math.cos(turn) * (120 + (i % 3) * 45), 34 + (i % 4) * 12, Math.sin(turn) * (120 + (i % 3) * 45) - 20);
      cloud.rotation.y = -turn + Math.PI / 2;
      this.clouds.add(cloud);
    }

    const fade = document.createElement('canvas');
    fade.width = 1;
    fade.height = 128;
    const c = fade.getContext('2d')!;
    const g = c.createLinearGradient(0, 0, 0, 128);
    g.addColorStop(0, '#000');
    g.addColorStop(1, '#fff');
    c.fillStyle = g;
    c.fillRect(0, 0, 1, 128);
    this.beamLook = new THREE.MeshBasicMaterial({ color: '#ffd76a', alphaMap: new THREE.CanvasTexture(fade), transparent: true, opacity: BEAMS, side: THREE.DoubleSide, depthWrite: false, fog: false });

    this.bits = new THREE.InstancedMesh(new THREE.BoxGeometry(1, 1, 1), new THREE.MeshStandardMaterial({ roughness: 0.6, emissive: '#ffffff', emissiveIntensity: 0.08 }), BITS);
    this.bits.frustumCulled = false;
    for (let i = 0; i < BITS; i++) this.bits.setColorAt(i, reused.c.set('#ffffff'));
    scene.add(sun, sun.target, this.fill, this.sea, this.sky, this.clouds, this.hero.group, this.bits);
  }

  close() {
    this.clear();
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  clear() {
    for (const t of this.things.values()) {
      this.scene.remove(t.group);
      drop(t.model);
    }
    this.things.clear();
  }

  /** Which way the camera faces on the ground, for turning a stick into a direction. */
  get heading() {
    return this.plan.view === 'top' ? Math.PI : this.plan.view === 'side' ? Math.PI : this.yaw;
  }

  get isFirst() {
    return this.plan.view === 'first';
  }

  show(frame: Frame, dt: number) {
    if (frame.world) this.setWorld(frame.world);
    if (frame.camera) this.plan = frame.camera;
    for (const id of frame.gone) this.forget(id);
    for (const look of frame.looks) this.dress(look);
    if (frame.looks.length || frame.gone.length) this.findShores();
    this.me = frame.me;

    const p = frame.places;
    for (let i = 0; i < p.length; i += 8) {
      const mine = p[i] === frame.me.id;
      const t = this.things.get(p[i]);
      const group = mine ? this.hero.group : t?.group;
      if (!group) continue;
      group.position.set(p[i + 1], p[i + 2], p[i + 3]);
      group.rotation.set(p[i + 4], p[i + 5], p[i + 6], 'YXZ');
      group.scale.setScalar(Math.max(0.01, p[i + 7]));
      if (t?.beam) {
        t.model.position.y = 0.18 + Math.sin(this.time * 2.2 + p[i]) * 0.14;
        t.beam.rotation.y = -p[i + 5];
      }
    }

    for (const e of frame.events) {
      if (e.type === 'burst') this.burst(e.x, e.y, e.z, e.color, e.count);
      else if (e.type === 'shake') this.shaking = Math.max(this.shaking, e.amount);
      else if (e.type === 'land') this.hero.land(e.hard);
    }
    this.hero.move(frame.me, dt);
  }

  draw(dt: number) {
    this.time += dt;
    this.sea.material.uniforms.time.value = this.time;
    this.clouds.rotation.y += dt * 0.004;
    this.moveBits(dt);
    this.moveCamera(dt);
    const at = this.hero.group.position;
    this.sun.position.set(Math.round(at.x) + 26, at.y + 58, Math.round(at.z) + 24);
    this.sun.target.position.set(Math.round(at.x), at.y, Math.round(at.z));
    this.sky.position.copy(this.camera.position);
    const { clientWidth: w, clientHeight: h } = this.host;
    if (w && h) {
      const ratio = this.renderer.getPixelRatio();
      const canvas = this.renderer.domElement;
      if (canvas.width !== Math.floor(w * ratio) || canvas.height !== Math.floor(h * ratio)) this.renderer.setSize(w, h, false);
      this.camera.aspect = w / h;
      // On a phone held upright, a wider angle makes up for the narrow screen
      this.camera.fov = Math.min(110, Math.max(20, this.plan.fov || 50) * (w < h ? 1.32 : 1));
      this.camera.updateProjectionMatrix();
    }
    this.renderer.render(this.scene, this.camera);
  }

  private setWorld(world: World) {
    const set = (c: THREE.Color, value: string) => typeof value === 'string' && c.set(value);
    set(this.sky.material.uniforms.sky.value as THREE.Color, world.sky);
    set(this.sky.material.uniforms.horizon.value as THREE.Color, world.horizon);
    set(this.fog.color, world.horizon);
    set(this.sea.material.uniforms.color.value as THREE.Color, world.sea);
    this.sea.material.uniforms.solid.value = world.water === 'solid' ? 1 : 0;
    this.sea.visible = world.water !== 'none';
    const light = Math.min(2, Math.max(0.05, Number(world.light) || 0));
    this.sun.intensity = 2.9 * light;
    this.fill.intensity = 1.7 * Math.max(0.25, light);
    if (world.grass !== this.grass) {
      this.grass = world.grass;
      for (const t of [...this.things.values()]) if (t.look.shape === 'island') this.dress(t.look);
    }
  }

  private dress(look: Look) {
    if (look.name === 'player') {
      this.hero.look(look.color ?? '#fff3df', look.opacity ?? 1);
      return;
    }
    const before = this.things.get(look.id);
    if (!before && this.things.size >= MOST_THINGS) return;
    const model = build(look, this.grass);
    if (before) {
      before.group.remove(before.model);
      drop(before.model);
      before.group.add(model);
      Object.assign(before, { model, look });
      return;
    }
    const group = new THREE.Group();
    group.add(model);
    const shown: Shown = { group, model, look };
    if (look.name === 'star' && !look.made) {
      shown.beam = new THREE.Mesh(this.beam, this.beamLook);
      // Over the sea, which would otherwise be drawn on top of it
      shown.beam.renderOrder = 2;
      group.add(shown.beam);
    }
    this.things.set(look.id, shown);
    this.scene.add(group);
  }

  private forget(id: number) {
    const t = this.things.get(id);
    if (!t) return;
    this.scene.remove(t.group);
    drop(t.model);
    this.things.delete(id);
  }

  private findShores() {
    const shores = this.sea.material.uniforms.shores.value as THREE.Vector3[];
    const islands = [...this.things.values()].filter((t) => t.look.shape === 'island').slice(0, shores.length);
    shores.forEach((s, i) => (islands[i] ? s.set(islands[i].group.position.x, islands[i].group.position.z, islands[i].look.w * 0.5) : s.set(0, 0, 0)));
    // A thing gets its place right after it is made
    requestAnimationFrame(() => islands.forEach((t, i) => shores[i].set(t.group.position.x, t.group.position.z, t.look.w * 0.5)));
  }

  private burst(x: number, y: number, z: number, color: string, count: number) {
    reused.c.copy(material(color).color);
    for (let i = 0; i < count; i++) {
      const at = this.nextBit;
      this.nextBit = (at + 1) % BITS;
      const turn = Math.random() * Math.PI * 2;
      const fast = 2 + Math.random() * 6;
      Object.assign(this.bitData[at], { x, y, z, vx: Math.cos(turn) * fast, vz: Math.sin(turn) * fast, vy: 3 + Math.random() * 8, life: 0.7 + Math.random() * 0.5, size: 0.12 + Math.random() * 0.2 });
      this.bits.setColorAt(at, reused.c);
    }
    if (this.bits.instanceColor) this.bits.instanceColor.needsUpdate = true;
  }

  private moveBits(dt: number) {
    const { o } = reused;
    this.bitData.forEach((b, i) => {
      if (b.life > 0) {
        b.life -= dt;
        b.vy -= 20 * dt;
        b.x += b.vx * dt;
        b.y += b.vy * dt;
        b.z += b.vz * dt;
      }
      o.position.set(b.x, b.y, b.z);
      o.rotation.set(b.life * 7, b.life * 5 + i, 0);
      o.scale.setScalar(b.life > 0 ? b.size * Math.min(1, b.life * 3) : 0);
      o.updateMatrix();
      this.bits.setMatrixAt(i, o.matrix);
    });
    this.bits.instanceMatrix.needsUpdate = true;
  }

  private moveCamera(dt: number) {
    const { v, eye } = reused;
    const hero = this.hero.group;
    const { view } = this.plan;
    const tall = hero.scale.y;
    const distance = Math.min(160, Math.max(2, this.plan.distance || 11)) * (this.camera.aspect < 1 ? 1.12 : 1);
    v.copy(hero.position);
    v.y += 1.25 * tall;
    // The ground stays still in the picture while the player hops
    const quick = this.settled ? 1 - Math.exp(-dt * 13) : 1;
    this.focus.x += (v.x - this.focus.x) * quick;
    this.focus.z += (v.z - this.focus.z) * quick;
    this.focus.y += (v.y - this.focus.y) * (this.settled ? 1 - Math.exp(-dt * (this.me?.ground || Math.abs(v.y - this.focus.y) > 3 ? 9 : 3)) : 1);
    this.settled = true;
    hero.visible = view !== 'first';

    if (view === 'first') {
      this.camera.position.copy(v);
      eye.set(Math.sin(this.yaw) * Math.cos(this.pitch - 0.3), -Math.sin(this.pitch - 0.3), Math.cos(this.yaw) * Math.cos(this.pitch - 0.3)).add(v);
      this.camera.lookAt(eye);
    } else {
      if (view === 'top') eye.set(0, distance * 1.7, 0.02);
      else if (view === 'side') eye.set(0, distance * 0.14, distance * 1.25);
      else eye.set(-Math.sin(this.yaw) * Math.cos(this.pitch), Math.sin(this.pitch), -Math.cos(this.yaw) * Math.cos(this.pitch)).multiplyScalar(distance);
      this.camera.position.copy(this.focus).add(eye);
      if (this.camera.position.y < 0.5 && hero.position.y > 0) this.camera.position.y = 0.5;
      this.camera.lookAt(this.focus);
    }
    if (this.shaking > 0.01) {
      this.camera.position.x += (Math.random() - 0.5) * this.shaking;
      this.camera.position.y += (Math.random() - 0.5) * this.shaking;
      this.shaking *= Math.exp(-dt * 6);
    }
  }
}
