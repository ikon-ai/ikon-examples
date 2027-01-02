import * as THREE from 'three';
import { SIGHT, TORCH } from './look';
import { type Lamp, type Plan, WINDOW } from './plan';

// Pictures of light on the floor, drawn from above: eight points to a metre, and lamps in six
const DOTS = 8;
const LAMP_DOTS = 6;
const RAYS = 96;

export interface Torch {
  x: number;
  z: number;
  heading: number;
  /** 0 to 1: how much the guard has noticed. */
  notice: number;
  /** 0 to 1: how much of the cone is shown. */
  strength: number;
}

/**
 * The light of one floor as a picture seen from above. Every lamp's pool is worked out once with the walls and tall things in its
 * way, and torches are added for each frame. All materials read it, so lamplight falls on floors, walls, props and people alike,
 * and no lamp costs anything while drawing.
 */
export class LightField {
  readonly target: THREE.WebGLRenderTarget;
  private readonly scene = new THREE.Scene();
  private readonly eye: THREE.OrthographicCamera;
  private readonly pools: { lamp: Lamp; material: THREE.MeshBasicMaterial; on: number }[] = [];
  private readonly torches: { mesh: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>; way: THREE.BufferAttribute }[] = [];

  constructor(private readonly plan: Plan, readonly floor: number, torches: number) {
    const { width, depth, lights } = plan.building;
    this.target = new THREE.WebGLRenderTarget(width * DOTS, depth * DOTS, { type: THREE.HalfFloatType, depthBuffer: false, samples: 4 });
    this.eye = new THREE.OrthographicCamera(0, width, depth, 0, -1, 1);
    for (const lamp of [...lights.filter((l) => l.floor === floor), ...this.windows()]) this.pools.push(this.pool(lamp));
    for (let i = 0; i < torches; i++) this.torches.push(this.torch());
  }

  /** Lets the lamps glow up or fade, and draws the picture. */
  draw(renderer: THREE.WebGLRenderer, dt: number, isLit: (room: number) => boolean, torches: Torch[], isOpen: (door: number) => boolean) {
    for (const pool of this.pools) {
      const to = isLit(pool.lamp.room) ? 1 : 0;
      pool.on += Math.sign(to - pool.on) * Math.min(Math.abs(to - pool.on), dt * (to ? 7 : 4));
      pool.material.opacity = pool.on;
    }
    this.torches.forEach(({ mesh, way }, i) => {
      const torch = torches[i];
      mesh.visible = !!torch && torch.strength > 0.01;
      if (mesh.visible) this.shine(torch, mesh.material, way, isOpen);
    });
    renderer.setRenderTarget(this.target);
    renderer.setClearColor(0x000000, 0);
    renderer.clear();
    renderer.render(this.scene, this.eye);
    renderer.setRenderTarget(null);
  }

  isOn(lamp: Lamp): number {
    return this.pools.find((p) => p.lamp === lamp)?.on ?? 0;
  }

  close() {
    this.target.dispose();
    this.scene.traverse((o) => {
      if (!(o instanceof THREE.Mesh)) return;
      o.geometry.dispose();
      o.material.map?.dispose();
      o.material.dispose();
    });
  }

  /** Light from a lit room falls out into the garden. It is too faint to be seen by, so the rules leave it out. */
  private windows(): Lamp[] {
    const { width, depth, lights } = this.plan.building;
    const spill: Lamp[] = [];
    const add = (inside: number, x: number, z: number) => {
      const color = lights.find((l) => l.room === inside)?.color;
      if (color) spill.push({ floor: this.floor, x, z, reach: 3.2, room: inside, color: `#${new THREE.Color(color).multiplyScalar(0.42).getHexString()}` });
    };
    for (let z = 1; z < depth; z++) for (let x = 1; x < width; x++) {
      const here = this.plan.roomAt(this.floor, x, z);
      if (this.plan.north(this.floor, x, z) === WINDOW) add(Math.max(here, this.plan.roomAt(this.floor, x, z - 1)), x + 0.5, z + (here < 0 ? 0.3 : -0.3));
      if (this.plan.west(this.floor, x, z) === WINDOW) add(Math.max(here, this.plan.roomAt(this.floor, x - 1, z)), x + (here < 0 ? 0.3 : -0.3), z + 0.5);
    }
    return spill;
  }

  private pool(lamp: Lamp) {
    const n = Math.ceil(lamp.reach * 2 * LAMP_DOTS);
    const data = new Uint8Array(n * n * 4);
    const color = new THREE.Color(lamp.color).convertLinearToSRGB();
    // A lamp is as wide as its shade, which softens the edge of every shadow
    const wide = [[0, 0], [0.16, 0.07], [-0.13, 0.12], [0.05, -0.17]];
    for (let k = 0; k < n; k++) {
      for (let i = 0; i < n; i++) {
        const x = lamp.x - lamp.reach + (i + 0.5) / LAMP_DOTS;
        const z = lamp.z - lamp.reach + (k + 0.5) / LAMP_DOTS;
        const far = Math.hypot(x - lamp.x, z - lamp.z) / lamp.reach;
        if (far >= 1) continue;
        const seen = wide.filter(([a, b]) => this.plan.sees(this.floor, lamp.x + a, lamp.z + b, x, z, () => false)).length / wide.length;
        const light = seen * (1 - far) ** 1.5;
        const at = (k * n + i) * 4;
        // The square root keeps the dim edge smooth in eight bits
        data[at] = Math.sqrt(light * color.r) * 255;
        data[at + 1] = Math.sqrt(light * color.g) * 255;
        data[at + 2] = Math.sqrt(light * color.b) * 255;
        data[at + 3] = 255;
      }
    }
    const map = new THREE.DataTexture(data, n, n);
    map.magFilter = map.minFilter = THREE.LinearFilter;
    map.needsUpdate = true;
    const material = new THREE.MeshBasicMaterial({ map, transparent: true, depthTest: false, blending: THREE.CustomBlending, blendSrc: THREE.SrcAlphaFactor, blendDst: THREE.OneFactor, blendSrcAlpha: THREE.ZeroFactor, blendDstAlpha: THREE.OneFactor });
    material.onBeforeCompile = (shader) => {
      shader.fragmentShader = shader.fragmentShader.replace('#include <opaque_fragment>', 'outgoingLight *= outgoingLight * 1.9;\n#include <opaque_fragment>');
    };
    material.toneMapped = false;
    const mesh = new THREE.Mesh(sheet(lamp.x, lamp.z, lamp.reach), material);
    mesh.frustumCulled = false;
    this.scene.add(mesh);
    return { lamp, material, on: lamp.room < 0 || this.plan.building.rooms[lamp.room].isLit ? 1 : 0 };
  }

  private torch() {
    const geometry = new THREE.BufferGeometry();
    const way = new THREE.BufferAttribute(new Float32Array((RAYS + 2) * 3), 3).setUsage(THREE.DynamicDrawUsage);
    geometry.setAttribute('position', way);
    geometry.setIndex(Array.from({ length: RAYS }, (_, i) => [0, i + 1, i + 2]).flat());
    const material = new THREE.ShaderMaterial({
      uniforms: { uAt: { value: new THREE.Vector2() }, uTo: { value: new THREE.Vector2() }, uColor: { value: new THREE.Color() }, uStrength: { value: 1 } },
      vertexShader: 'varying vec2 vAt; void main() { vAt = position.xy; gl_Position = projectionMatrix * vec4(position, 1.0); }',
      fragmentShader: `
        varying vec2 vAt;
        uniform vec2 uAt;
        uniform vec2 uTo;
        uniform vec3 uColor;
        uniform float uStrength;
        void main() {
          vec2 way = vAt - uAt;
          float far = length(way) / ${SIGHT.light.toFixed(1)};
          float aside = acos(clamp(dot(way / max(length(way), 0.001), uTo), -1.0, 1.0)) / ${SIGHT.half.toFixed(2)};
          float edge = smoothstep(1.0, 0.82, aside);
          float ring = 0.82 + 0.18 * smoothstep(0.35, 0.75, aside);
          float light = edge * ring * smoothstep(1.0, 0.1, far) * smoothstep(0.0, 0.05, far) * uStrength;
          // The alpha says that this is a guard's torch, so that floors can mark its edge
          gl_FragColor = vec4(uColor * light * ${TORCH.strength.toFixed(2)}, edge * smoothstep(1.0, 0.8, far) * uStrength);
        }`,
      transparent: true,
      depthTest: false,
      side: THREE.DoubleSide,
      blending: THREE.CustomBlending,
      blendSrc: THREE.OneFactor,
      blendDst: THREE.OneFactor,
      blendEquationAlpha: THREE.MaxEquation,
    });
    const mesh = new THREE.Mesh(geometry, material);
    mesh.frustumCulled = false;
    this.scene.add(mesh);
    return { mesh, way };
  }

  private shine(torch: Torch, material: THREE.ShaderMaterial, way: THREE.BufferAttribute, isOpen: (door: number) => boolean) {
    way.setXYZ(0, torch.x, torch.z, 0);
    for (let i = 0; i <= RAYS; i++) {
      const a = torch.heading - SIGHT.half + (i / RAYS) * SIGHT.half * 2;
      const [dx, dz] = [Math.sin(a), Math.cos(a)];
      const far = this.plan.reach(this.floor, torch.x, torch.z, dx, dz, SIGHT.light, isOpen) + 0.06;
      way.setXYZ(i + 1, torch.x + dx * far, torch.z + dz * far, 0);
    }
    way.needsUpdate = true;
    const u = material.uniforms;
    u.uAt.value.set(torch.x, torch.z);
    u.uTo.value.set(Math.sin(torch.heading), Math.cos(torch.heading));
    u.uColor.value.set(TORCH.color).lerp(new THREE.Color('#ff6a3c'), torch.notice * 0.75);
    u.uStrength.value = torch.strength;
  }
}

function sheet(x: number, z: number, r: number) {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute([x - r, z - r, 0, x + r, z - r, 0, x + r, z + r, 0, x - r, z + r, 0], 3));
  g.setAttribute('uv', new THREE.Float32BufferAttribute([0, 0, 1, 0, 1, 1, 0, 1], 2));
  g.setIndex([0, 1, 2, 0, 2, 3]);
  return g;
}

/** What every lit material shares. */
export interface Glow {
  uField: { value: THREE.Texture | null };
  uSize: { value: THREE.Vector2 };
  /** Height of the floor that the field is for. */
  uFloor: { value: number };
  /** The sneaker, before whom walls go down. */
  uYou: { value: THREE.Vector3 };
  /** The way from the sneaker to the camera, on the ground. */
  uBack: { value: THREE.Vector2 };
  uTime: { value: number };
}

export const newGlow = (): Glow => ({ uField: { value: null }, uSize: { value: new THREE.Vector2(1, 1) }, uFloor: { value: 0 }, uYou: { value: new THREE.Vector3(-99, 0, -99) }, uBack: { value: new THREE.Vector2(0, 1) }, uTime: { value: 0 } });

interface Finish {
  /** Walls sink where they would hide the sneaker, down to this height. */
  sinksTo?: number;
  /** Shows the edge of a torch's light. */
  isGround?: boolean;
  /** A thin line of moonlight round a body. */
  rim?: string;
  gloss?: number;
}

/** Lets a standard material take its light from the field. */
export function lit<T extends THREE.MeshStandardMaterial>(material: T, glow: Glow, finish: Finish = {}): T {
  const { sinksTo, isGround, rim, gloss = 0 } = finish;
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, glow, { uRim: { value: new THREE.Color(rim ?? '#000000') } });
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', '#include <common>\nvarying vec3 vAt;\nvarying vec3 vOut;\nuniform vec3 uYou;\nuniform vec2 uBack;\nuniform float uFloor;')
      .replace('#include <beginnormal_vertex>', '#include <beginnormal_vertex>\nvec3 outward = objectNormal;')
      .replace('#include <begin_vertex>', `#include <begin_vertex>
        ${sinksTo === undefined ? '' : `
        vec3 here = (modelMatrix * vec4(transformed, 1.0)).xyz;
        vec2 off = here.xz - uYou.xz;
        float before = dot(off, uBack);
        float hides = smoothstep(3.6, 1.7, abs(off.x * uBack.y - off.y * uBack.x)) * smoothstep(-0.05, 0.25, before) * smoothstep(3.4, 2.2, before);
        float over = max(0.0, here.y - uFloor - ${sinksTo.toFixed(2)});
        transformed.y -= over * hides * 0.97;`}`)
      .replace('#include <project_vertex>', `#include <project_vertex>
        #ifdef USE_INSTANCING
          vAt = (modelMatrix * instanceMatrix * vec4(transformed, 1.0)).xyz;
          vOut = normalize(mat3(modelMatrix) * mat3(instanceMatrix) * outward);
        #else
          vAt = (modelMatrix * vec4(transformed, 1.0)).xyz;
          vOut = normalize(mat3(modelMatrix) * outward);
        #endif`);
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', `#include <common>
        varying vec3 vAt;
        varying vec3 vOut;
        uniform sampler2D uField;
        uniform vec2 uSize;
        uniform float uFloor;
        uniform float uTime;
        uniform vec3 uRim;
        float bright(vec2 at) { return dot(texture2D(uField, at).rgb, vec3(0.333)); }`)
      .replace('#include <lights_fragment_end>', `#include <lights_fragment_end>
        {
          float high = vAt.y - uFloor;
          // A wall takes the light of the room before it, not of the one behind
          vec2 at = (vAt.xz + vOut.xz * 0.2) / uSize;
          vec4 field = texture2D(uField, at);
          vec2 e = 0.45 / uSize;
          vec3 from = vec3(bright(at + vec2(e.x, 0.0)) - bright(at - vec2(e.x, 0.0)), 0.0, bright(at + vec2(0.0, e.y)) - bright(at - vec2(0.0, e.y)));
          float steep = length(from.xz);
          from = normalize(vec3(from.xz / max(steep, 0.0001) * min(1.0, steep * 3.0), 0.75).xzy);
          float facing = 0.42 + 0.72 * max(0.0, dot(vOut, from));
          float inside = step(0.0, at.x) * step(at.x, 1.0) * step(0.0, at.y) * step(at.y, 1.0) * step(-0.4, high) * smoothstep(3.4, 2.0, high);
          vec3 pool = ${rim || sinksTo !== undefined ? 'min(field.rgb, vec3(1.25))' : 'field.rgb'} * facing * inside;
          reflectedLight.directDiffuse += pool * diffuseColor.rgb;
          ${gloss > 0 ? `
          vec3 toEye = normalize(cameraPosition - vAt);
          float shine = pow(max(0.0, dot(reflect(-toEye, vOut), from)), 9.0);
          reflectedLight.directSpecular += field.rgb * shine * ${gloss.toFixed(2)} * inside;` : ''}
          ${isGround ? `
          float cone = field.a;
          float edge = smoothstep(0.02, 0.3, cone) * smoothstep(0.95, 0.4, cone);
          reflectedLight.directDiffuse += vec3(1.0, 0.72, 0.36) * edge * 0.16 * inside;` : ''}
        }`)
      .replace('#include <opaque_fragment>', `
        ${rim ? 'outgoingLight += uRim * pow(1.0 - max(0.0, dot(normal, normalize(vViewPosition))), 2.6);' : ''}
        // At the edge of thin things the shading can overshoot, and the glow would make a white blot of it
        outgoingLight = all(lessThan(outgoingLight, vec3(1e4))) ? min(outgoingLight, vec3(2.4)) : vec3(0.0);
        #include <opaque_fragment>`);
  };
  material.customProgramCacheKey = () => JSON.stringify(finish);
  return material;
}
