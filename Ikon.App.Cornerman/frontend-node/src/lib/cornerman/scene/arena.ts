import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { CORNERS } from '../state';
import { seeded } from './extras';

/** Where the ropes hang, and how far the mat goes outside them. */
export const ROPES = 4.15;
const MAT = 4.95;
const DEEP = 1.25;
const HEIGHTS = [0.5, 0.98, 1.46];

/** The posts of the two corners. The coach of each stands behind it. */
export const POSTS = [new THREE.Vector3(-ROPES, 0, ROPES), new THREE.Vector3(ROPES, 0, -ROPES)] as const;

interface Side {
  uniforms: { uAt: { value: number }; uPush: { value: number } };
  materials: THREE.Material[];
  speed: number;
}

/** The ring and the hall around it, with everybody who came to watch. */
export class Arena {
  readonly group = new THREE.Group();
  readonly stools: THREE.Object3D[] = [];
  private readonly crowdTime = { value: 0 };
  private readonly crowdCheer = { value: new THREE.Vector2(0.15, 0.15) };
  private readonly lampGlow = { value: 1 };
  private readonly sides: Side[] = [];
  private readonly posts: THREE.Mesh<THREE.BufferGeometry, THREE.Material>[] = [];
  private readonly dust: THREE.Points;
  private time = 0;

  constructor(isLight: boolean, private readonly isCalm: boolean) {
    this.makeRing();
    this.makeRopes();
    this.makeHall();
    this.makeCrowd(isLight ? 330 : 620);
    this.makeLamps();
    this.dust = makeDust(isLight ? 120 : 260);
    this.group.add(this.dust);
  }

  /** Somebody leans on, or flies into, the ropes at a place of the ring. */
  bump(x: number, z: number, power: number) {
    const side = this.sideAt(x, z);
    side.uniforms.uAt.value = Math.abs(x) > Math.abs(z) ? z : x;
    side.speed += 5 * power;
  }

  update(dt: number, cheers: [number, number], bodies: { x: number; z: number }[], eye: THREE.Vector3) {
    // What stands between the eye and the fighters is only hinted at
    for (const { material, position } of this.posts) {
      const isNear = Math.hypot(position.x - eye.x, position.z - eye.z) < 6.4;
      material.opacity = isNear ? 0.2 : 1;
      material.depthWrite = !isNear;
    }
    this.time += dt;
    this.crowdTime.value += dt * (this.isCalm ? 0.35 : 1);
    const { value } = this.crowdCheer;
    value.x += (cheers[0] - value.x) * (1 - Math.exp(-dt * 5));
    value.y += (cheers[1] - value.y) * (1 - Math.exp(-dt * 5));
    this.lampGlow.value = 1 + Math.sin(this.time * 1.3) * 0.04;
    this.sides.forEach((side, i) => {
      let lean = 0;
      for (const { x, z } of bodies) {
        const out = [z, x, -z, -x][i] + 0.88 - ROPES;
        if (out > lean) {
          lean = out;
          side.uniforms.uAt.value = i % 2 ? z : x;
        }
      }
      const near = [eye.z, eye.x, -eye.z, -eye.x][i] > ROPES;
      for (const material of side.materials) {
        material.opacity = near ? 0.28 : 1;
        material.depthWrite = !near;
      }
      const push = side.uniforms.uPush;
      const step = Math.min(dt, 0.04);
      side.speed += ((lean - push.value) * 330 - side.speed * 7) * step;
      push.value = THREE.MathUtils.clamp(push.value + side.speed * step, -0.35, 1);
    });
    this.dust.rotation.y = this.time * 0.012;
    this.dust.position.y = Math.sin(this.time * 0.2) * 0.15;
  }

  private sideAt(x: number, z: number) {
    return this.sides[Math.abs(x) > Math.abs(z) ? (x > 0 ? 1 : 3) : z > 0 ? 0 : 2];
  }

  private makeRing() {
    const mat = new THREE.Mesh(new THREE.BoxGeometry(MAT * 2, 0.16, MAT * 2, 1, 1, 1), [
      ...Array.from({ length: 2 }, () => plain('#FFE7D2')),
      new THREE.MeshPhysicalMaterial({ map: matPicture(), color: '#E3C3B4', roughness: 0.62, clearcoat: 0.18, clearcoatRoughness: 0.5 }),
      ...Array.from({ length: 3 }, () => plain('#FFE7D2')),
    ]);
    mat.position.y = -0.08;
    mat.receiveShadow = true;
    this.group.add(mat);

    // A pleated satin skirt around the platform
    const skirt = new THREE.BufferGeometry();
    const [places, colors, index]: number[][] = [[], [], []];
    const [blue, red, pale, at] = [new THREE.Color(CORNERS[0].color), new THREE.Color(CORNERS[1].color), new THREE.Color('#FFD9E4'), new THREE.Color()];
    const folds = 720;
    for (let i = 0; i <= folds; i++) {
      const t = (i / folds) * 4;
      const [side, u] = [Math.min(3, Math.floor(t)), t - Math.min(3, Math.floor(t))];
      const along = (u * 2 - 1) * MAT;
      const [x, z] = [[along, MAT], [MAT, -along], [-along, -MAT], [-MAT, along]][side];
      const out = 1 + Math.sin(i * 1.05) * 0.008;
      const towards = (x - z) / (2 * MAT);
      at.copy(pale).lerp(towards > 0 ? red : blue, THREE.MathUtils.smoothstep(Math.abs(towards), 0.12, 0.3));
      places.push(x * out, -0.12, z * out, x * out * 1.015, -DEEP, z * out * 1.015);
      colors.push(at.r, at.g, at.b, at.r * 0.6, at.g * 0.6, at.b * 0.6);
      if (i < folds) index.push(i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 2, i * 2 + 1, i * 2 + 3);
    }
    skirt.setAttribute('position', new THREE.Float32BufferAttribute(places, 3));
    skirt.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
    skirt.setIndex(index);
    skirt.computeVertexNormals();
    this.group.add(new THREE.Mesh(skirt, new THREE.MeshPhysicalMaterial({ vertexColors: true, side: THREE.DoubleSide, roughness: 0.45, sheen: 1, sheenColor: new THREE.Color('#ffffff'), sheenRoughness: 0.4 })));

    const corners: [number, number, string][] = [[-1, 1, CORNERS[0].color], [1, -1, CORNERS[1].color], [1, 1, '#FFF3E0'], [-1, -1, '#FFF3E0']];
    for (const [x, z, color] of corners) {
      const post = new THREE.Mesh(new THREE.CapsuleGeometry(0.17, 1.75, 8, 24), satin(color));
      post.position.set(x * (ROPES + 0.12), 0.8, z * (ROPES + 0.12));
      const ball = new THREE.Mesh(new THREE.SphereGeometry(0.25, 24, 18), new THREE.MeshPhysicalMaterial({ color: '#FFC83A', metalness: 0.85, roughness: 0.25 }));
      ball.position.set(post.position.x, 1.95, post.position.z);
      const pad = new THREE.Mesh(new THREE.CapsuleGeometry(0.2, 0.85, 8, 20), satin(color));
      pad.position.set(x * (ROPES - 0.08), 0.98, z * (ROPES - 0.08));
      for (const mesh of [post, ball, pad]) {
        mesh.castShadow = mesh.receiveShadow = true;
        mesh.material.transparent = true;
        this.posts.push(mesh);
        this.group.add(mesh);
      }
    }

    for (const who of [0, 1]) {
      const stool = new THREE.Group();
      const seat = new THREE.Mesh(new THREE.CylinderGeometry(0.62, 0.62, 0.16, 32), satin(CORNERS[who].color));
      seat.position.y = 0.5;
      stool.add(seat);
      for (let i = 0; i < 4; i++) {
        const leg = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.06, 0.5, 10), new THREE.MeshPhysicalMaterial({ color: '#C9D2E0', metalness: 0.9, roughness: 0.3 }));
        leg.position.set(Math.cos(i * 1.571 + 0.78) * 0.42, 0.25, Math.sin(i * 1.571 + 0.78) * 0.42);
        stool.add(leg);
      }
      stool.traverse((o) => (o.castShadow = true));
      stool.visible = false;
      this.stools.push(stool);
      this.group.add(stool);
    }
  }

  private makeRopes() {
    const colors = ['#FF6FA3', '#EFD3CC', '#FFC83A'];
    for (let i = 0; i < 4; i++) {
      const uniforms = { uAt: { value: 0 }, uPush: { value: 0 } };
      const materials: THREE.Material[] = [];
      this.sides.push({ uniforms, materials, speed: 0 });
      const holder = new THREE.Group();
      holder.rotation.y = i * (Math.PI / 2);
      HEIGHTS.forEach((y, k) => {
        const g = new THREE.CylinderGeometry(0.075, 0.075, ROPES * 2, 14, 60, true).rotateZ(Math.PI / 2);
        const material = satin(colors[k]);
        material.transparent = true;
        materials.push(material);
        // Sides 0 and 1 run along their axis forwards, and 2 and 3 backwards
        const flip = i === 0 || i === 3 ? 1 : -1;
        material.onBeforeCompile = (shader) => {
          Object.assign(shader.uniforms, uniforms);
          shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nuniform float uAt;\nuniform float uPush;').replace(
            '#include <begin_vertex>',
            `vec3 transformed = position;
            float at = clamp(uAt * ${flip}.0, -3.4, 3.4);
            float reach = position.x < at ? (position.x + ${ROPES}) / (at + ${ROPES}) : (${ROPES} - position.x) / (${ROPES} - at);
            transformed.z += uPush * reach * reach * (3.0 - 2.0 * reach);
            transformed.y -= 0.05 * (1.0 - position.x * position.x / ${(ROPES * ROPES).toFixed(3)}) + abs(uPush) * 0.12 * reach;`,
          );
        };
        material.customProgramCacheKey = () => `rope${flip}`;
        const rope = new THREE.Mesh(g, material);
        rope.position.set(0, y, ROPES);
        rope.castShadow = true;
        rope.frustumCulled = false;
        holder.add(rope);
      });
      this.group.add(holder);
    }
  }

  private makeHall() {
    const dome = new THREE.Mesh(
      new THREE.SphereGeometry(46, 40, 24),
      new THREE.ShaderMaterial({
        side: THREE.BackSide,
        depthWrite: false,
        vertexShader: 'varying vec3 vAt; void main() { vAt = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
        fragmentShader: /* glsl */ `
          varying vec3 vAt;
          void main() {
            float up = vAt.y;
            vec3 c = mix(vec3(0.62, 0.13, 0.27), vec3(0.3, 0.045, 0.2), smoothstep(-0.05, 0.3, up));
            c = mix(c, vec3(0.07, 0.012, 0.09), smoothstep(0.22, 0.8, up));
            float turn = atan(vAt.x, vAt.z);
            c *= 0.86 + 0.14 * smoothstep(-0.2, 0.9, cos(turn * 28.0));
            gl_FragColor = vec4(c * 0.62, 1.0);
          }`,
      }),
    );
    this.group.add(dome);
    const floor = new THREE.Mesh(new THREE.CircleGeometry(46, 48).rotateX(-Math.PI / 2), plain('#5A1638', 0.7));
    floor.position.y = -DEEP;
    floor.receiveShadow = true;
    this.group.add(floor);

    // The steps that the crowd stands on
    for (let i = 0; i < 6; i++) {
      const top = new THREE.RingGeometry(9.6 + i * 1.7, 42, 64).rotateX(-Math.PI / 2);
      const front = new THREE.CylinderGeometry(9.6 + i * 1.7, 9.6 + i * 1.7, 0.75, 64, 1, true).translate(0, -0.375, 0).scale(-1, 1, 1);
      const step = new THREE.Mesh(mergeGeometries([top, front]), plain(i % 2 ? '#7E2148' : '#6E1B40', 0.9));
      step.material.side = THREE.DoubleSide;
      step.position.y = -DEEP + 0.35 + i * 0.75;
      this.group.add(step);
    }

    // Strings of pennants under the roof
    const flags: THREE.BufferGeometry[] = [];
    const paints = ['#FFC83A', '#FF6FA3', '#FFF6E8', CORNERS[0].light, CORNERS[1].light].map((c) => new THREE.Color(c));
    for (let line = 0; line < 8; line++) {
      const turn = (line / 8) * Math.PI * 2;
      for (let i = 1; i < 22; i++) {
        const t = i / 22;
        const r = 4.5 + t * 15;
        const y = 9.4 - Math.sin(t * Math.PI) * 1.7 - t * 0.4;
        const flag = new THREE.BufferGeometry();
        flag.setAttribute('position', new THREE.Float32BufferAttribute([-0.24, 0, 0, 0.24, 0, 0, 0, -0.55, 0.04], 3));
        flag.setAttribute('normal', new THREE.Float32BufferAttribute([0, 0, 1, 0, 0, 1, 0, 0, 1], 3));
        const c = paints[(i + line) % paints.length];
        flag.setAttribute('color', new THREE.Float32BufferAttribute([c.r, c.g, c.b, c.r, c.g, c.b, c.r, c.g, c.b], 3));
        flags.push(flag.rotateY(turn + Math.PI / 2).translate(Math.sin(turn) * r, y, Math.cos(turn) * r));
      }
    }
    this.group.add(new THREE.Mesh(mergeGeometries(flags), new THREE.MeshStandardMaterial({ vertexColors: true, side: THREE.DoubleSide, roughness: 0.8, emissive: '#50203A', emissiveIntensity: 0.6 })));
  }

  private makeCrowd(count: number) {
    const paints = ['#FF8FB0', '#FFC46B', '#8FD3FF', '#B9A2FF', '#9BE08A', '#FFE08A', '#FF9A84', '#6FD6C4'].map((c) => new THREE.Color(c));
    const random = seeded(11);
    for (const kind of [0, 1, 2]) {
      const parts = [part(new THREE.CapsuleGeometry(0.36, 0.42, 5, 14).translate(0, 0.5, 0), 0)];
      for (const s of [-1, 1]) {
        parts.push(part(new THREE.SphereGeometry(0.095, 10, 8).translate(s * 0.14, 0.86, 0.3), 1), part(new THREE.SphereGeometry(0.052, 8, 6).translate(s * 0.13, 0.865, 0.375), 2));
        if (kind === 0) parts.push(part(new THREE.SphereGeometry(0.13, 10, 8).translate(s * 0.27, 1.05, 0), 0));
        if (kind === 1) parts.push(part(new THREE.CapsuleGeometry(0.075, 0.3, 4, 8).rotateZ(-s * 0.2).translate(s * 0.15, 1.25, 0), 0));
        if (kind === 2) parts.push(part(new THREE.ConeGeometry(0.12, 0.26, 10).rotateZ(-s * 0.35).translate(s * 0.2, 1.14, 0), 0));
        // Arms up in the air
        parts.push(part(new THREE.CapsuleGeometry(0.075, 0.34, 4, 8).rotateZ(-s * 0.5).translate(s * 0.46, 0.86, 0.05), 3));
      }
      const many = Math.floor(count / 3);
      const g = mergeGeometries(parts);
      const phase = new Float32Array(many);
      const side = new Float32Array(many);
      const material = new THREE.MeshStandardMaterial({ roughness: 0.75 });
      material.onBeforeCompile = (shader) => {
        Object.assign(shader.uniforms, { uTime: this.crowdTime, uCheer: this.crowdCheer });
        shader.vertexShader = shader.vertexShader
          .replace('#include <common>', '#include <common>\nattribute float aPart;\nattribute float aPhase;\nattribute float aSide;\nuniform float uTime;\nuniform vec2 uCheer;\nvarying float vPart;')
          .replace(
            '#include <begin_vertex>',
            `vPart = aPart;
            vec3 transformed = position;
            float joy = clamp(aSide < 0.5 ? uCheer.x : uCheer.y, 0.0, 1.0);
            float beat = uTime * (5.0 + aPhase) + aPhase * 6.28;
            float hop = abs(sin(beat)) * (0.05 + joy * 0.5);
            if (aPart > 2.5) transformed.y += (joy - 0.6) * 0.45 + sin(beat * 2.0) * 0.08 * joy;
            transformed.y = transformed.y * (1.0 + sin(beat) * 0.05) + hop;
            transformed.x += sin(uTime * 1.6 + aPhase * 6.28) * 0.07 * transformed.y;`,
          );
        shader.fragmentShader = shader.fragmentShader
          .replace('#include <common>', '#include <common>\nvarying float vPart;')
          .replace('#include <color_fragment>', '#include <color_fragment>\nif (vPart > 0.5 && vPart < 1.5) diffuseColor.rgb = vec3(0.62);\nif (vPart > 1.5 && vPart < 2.5) diffuseColor.rgb = vec3(0.05, 0.01, 0.05);');
      };
      material.customProgramCacheKey = () => 'crowd';
      const crowd = new THREE.InstancedMesh(g, material, many);
      const [at, turn, size, matrix] = [new THREE.Vector3(), new THREE.Quaternion(), new THREE.Vector3(), new THREE.Matrix4()];
      const up = new THREE.Vector3(0, 1, 0);
      const color = new THREE.Color();
      for (let i = 0; i < many; i++) {
        // More seats further back, because the rows are longer
        const row = Math.min(5, Math.floor(Math.sqrt(random()) * 6));
        const angle = random() * Math.PI * 2;
        const r = 10.1 + row * 1.7 + random() * 0.5;
        at.set(Math.sin(angle) * r, -DEEP + 0.35 + row * 0.75, Math.cos(angle) * r);
        turn.setFromAxisAngle(up, angle + Math.PI + (random() - 0.5) * 0.3);
        size.setScalar(0.85 + random() * 0.45);
        crowd.setMatrixAt(i, matrix.compose(at, turn, size));
        crowd.setColorAt(i, color.copy(paints[Math.floor(random() * paints.length)]).multiplyScalar(0.42 + random() * 0.2));
        phase[i] = random();
        side[i] = at.x - at.z > 0 ? 1 : 0;
      }
      g.setAttribute('aPhase', new THREE.InstancedBufferAttribute(phase, 1));
      g.setAttribute('aSide', new THREE.InstancedBufferAttribute(side, 1));
      crowd.frustumCulled = false;
      this.group.add(crowd);
    }
  }

  private makeLamps() {
    const rig = new THREE.Group();
    const truss = new THREE.Mesh(new THREE.TorusGeometry(4.6, 0.1, 10, 64).rotateX(Math.PI / 2), new THREE.MeshStandardMaterial({ color: '#4A1636', metalness: 0.6, roughness: 0.4 }));
    rig.add(truss);
    const cone = new THREE.ConeGeometry(2.5, 9.5, 40, 1, true).translate(0, -4.75, 0);
    for (let i = 0; i < 10; i++) {
      const turn = (i / 10) * Math.PI * 2;
      const holder = new THREE.Group();
      holder.position.set(Math.sin(turn) * 4.6, 0, Math.cos(turn) * 4.6);
      const can = new THREE.Mesh(new THREE.CylinderGeometry(0.22, 0.34, 0.55, 20, 1, true), new THREE.MeshStandardMaterial({ color: '#FFF3E0', roughness: 0.4, side: THREE.DoubleSide }));
      const glow = new THREE.Mesh(new THREE.CircleGeometry(0.31, 20).rotateX(Math.PI / 2), new THREE.MeshBasicMaterial({ color: new THREE.Color(9, 7, 4.6) }));
      glow.position.y = -0.24;
      const tint = i % 5 === 1 ? '#FF9BC0' : i % 5 === 3 ? '#9FC0FF' : '#FFE2B0';
      const beam = new THREE.Mesh(cone, beamMaterial(new THREE.Color(tint), this.lampGlow));
      holder.add(can, glow, beam);
      holder.lookAt(0, 0, 0);
      holder.rotation.set(Math.cos(turn) * 0.42, 0, -Math.sin(turn) * 0.42);
      rig.add(holder);
    }
    rig.position.y = 9.2;
    this.group.add(rig);
  }
}

function part(g: THREE.BufferGeometry, kind: number) {
  g.setAttribute('aPart', new THREE.Float32BufferAttribute(new Float32Array(g.getAttribute('position').count).fill(kind), 1));
  return g;
}

const plain = (color: string, roughness = 0.6) => new THREE.MeshStandardMaterial({ color, roughness });

const satin = (color: string) => new THREE.MeshPhysicalMaterial({ color, roughness: 0.34, clearcoat: 0.7, clearcoatRoughness: 0.22, sheen: 0.6, sheenColor: new THREE.Color('#ffffff'), sheenRoughness: 0.5 });

function beamMaterial(color: THREE.Color, glow: { value: number }) {
  return new THREE.ShaderMaterial({
    uniforms: { uColor: { value: color }, uGlow: glow },
    transparent: true,
    depthWrite: false,
    side: THREE.DoubleSide,
    blending: THREE.AdditiveBlending,
    vertexShader: 'varying vec3 vN; varying vec3 vV; varying float vY; void main() { vY = -position.y / 9.5; vec4 p = modelViewMatrix * vec4(position, 1.0); vN = normalize(normalMatrix * normal); vV = normalize(-p.xyz); gl_Position = projectionMatrix * p; }',
    fragmentShader: 'varying vec3 vN; varying vec3 vV; varying float vY; uniform vec3 uColor; uniform float uGlow; void main() { float face = pow(abs(dot(normalize(vN), normalize(vV))), 2.2); gl_FragColor = vec4(uColor * face * pow(max(0.0, 1.0 - vY), 1.7) * 0.022 * uGlow, 1.0); }',
  });
}

function makeDust(count: number) {
  const random = seeded(5);
  const places = new Float32Array(count * 3);
  for (let i = 0; i < count; i++) places.set([(random() - 0.5) * 11, 0.4 + random() * 7, (random() - 0.5) * 11], i * 3);
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.BufferAttribute(places, 3));
  return new THREE.Points(g, new THREE.PointsMaterial({ color: '#FFE7C2', size: 0.028, transparent: true, opacity: 0.55, blending: THREE.AdditiveBlending, depthWrite: false }));
}

/** The mat: vanilla and peach rings with the name of the game around the middle. */
function matPicture() {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 2048;
  const c = canvas.getContext('2d')!;
  c.fillStyle = '#FFE9D0';
  c.fillRect(0, 0, 2048, 2048);
  c.translate(1024, 1024);
  const ring = (r: number, color: string) => {
    c.fillStyle = color;
    c.beginPath();
    c.arc(0, 0, r, 0, Math.PI * 2);
    c.fill();
  };
  ring(800, '#FFC9A8');
  ring(770, '#FFE9D0');
  ring(560, '#FF8FA8');
  ring(535, '#FFF6E8');
  ring(330, '#FF8FA8');
  ring(305, '#FFD8B4');
  c.fillStyle = '#E2476F';
  c.font = '150px "Bagel Fat One", system-ui';
  c.textAlign = 'center';
  c.textBaseline = 'middle';
  // Both coaches can read it
  for (const half of [0, 1]) {
    [...'CORNERMAN'].forEach((letter, i) => {
      c.save();
      c.rotate(half * Math.PI + (i - 4) * 0.27 - Math.PI / 4);
      c.fillText(letter, 0, -432);
      c.restore();
    });
  }
  // A star in the middle
  c.beginPath();
  for (let i = 0; i < 10; i++) {
    const [turn, r] = [(i / 10) * Math.PI * 2 - Math.PI / 4, i % 2 ? 95 : 210];
    c.lineTo(Math.sin(turn) * r, -Math.cos(turn) * r);
  }
  c.closePath();
  c.lineJoin = 'round';
  c.lineWidth = 50;
  c.strokeStyle = c.fillStyle = '#FFF6E8';
  c.stroke();
  c.fill();
  c.setTransform(1, 0, 0, 1, 0, 0);
  // Coloured cloth in the two corners
  for (const [x, z, color] of [[0, 2048, CORNERS[0].light], [2048, 0, CORNERS[1].light]] as const) {
    c.fillStyle = color;
    c.beginPath();
    c.moveTo(x, z);
    c.arc(x, z, 520, 0, Math.PI * 2);
    c.fill();
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  return texture;
}
