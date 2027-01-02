import * as THREE from 'three';
import { ball, felt, mesh, painted, shiny } from './felt';

const BULBS = 26;

/** The stage: a round wooden floor under a paper moon, velvet at the sides and lamps all around. */
export class Hall {
  readonly group = new THREE.Group();
  private readonly bulbs: THREE.InstancedMesh;
  private readonly glow: THREE.Points;
  private readonly glowLight: THREE.BufferAttribute;
  private readonly beam: THREE.Mesh<THREE.BufferGeometry, THREE.ShaderMaterial>;
  private readonly back: THREE.ShaderMaterial;
  private readonly dust: THREE.Points;

  constructor(isWide: boolean) {
    const r = isWide ? 4.9 : 3.05;
    this.back = new THREE.ShaderMaterial({
      depthWrite: false,
      uniforms: { uWarm: { value: 0 }, uMoon: { value: isWide ? 3.3 : 2.5 }, uHigh: { value: isWide ? 0.35 : 0.2 } },
      vertexShader: 'varying vec3 vAt; void main() { vAt = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
      fragmentShader: `
        varying vec3 vAt; uniform float uWarm, uMoon, uHigh;
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        void main() {
          float high = smoothstep(-3.0, 9.0, vAt.y);
          vec3 color = mix(vec3(0.008, 0.135, 0.125), vec3(0.002, 0.04, 0.05), high);
          float d = length(vAt.xy - vec2(0.0, uHigh));
          vec3 moon = mix(vec3(1.0, 0.56, 0.13), vec3(1.0, 0.27, 0.10), smoothstep(-uMoon, uMoon, uHigh - vAt.y));
          moon *= 0.86 + 0.14 * uWarm;
          color += vec3(0.62, 0.17, 0.08) * exp(-max(0.0, d - uMoon) * 1.3) * (0.2 + 0.12 * uWarm);
          color = mix(color, moon, smoothstep(0.03, -0.03, d - uMoon));
          color += (hash(gl_FragCoord.xy) - 0.5) * 0.012;
          gl_FragColor = vec4(color, 1.0);
          #include <colorspace_fragment>
        }`,
    });
    const back = new THREE.Mesh(new THREE.PlaneGeometry(80, 40), this.back);
    back.position.z = -5.4;
    back.renderOrder = -1;

    const top = mesh(new THREE.CylinderGeometry(r, r, 0.3, 96), new THREE.MeshPhysicalMaterial({ map: planks(), roughness: 0.42, clearcoat: 0.35, clearcoatRoughness: 0.4 }), 0, -0.15, 0);
    const rim = mesh(new THREE.TorusGeometry(r, 0.09, 12, 120), shiny('#E8432D'), 0, -0.05, 0);
    rim.rotation.x = Math.PI / 2;
    const base = mesh(new THREE.CylinderGeometry(r * 0.97, r * 0.9, 9, 80, 1, true), felt('#0B3B3A'), 0, -4.7, 0);
    const riser = mesh(new THREE.CylinderGeometry(1.35, 1.4, 0.34, 64), shiny('#F4E3BF', 0.5), 0, 0.17, isWide ? -1.75 : -1.7);
    const riserRim = mesh(new THREE.TorusGeometry(1.36, 0.045, 10, 80), shiny('#0F6E68'), 0, 0.33, riser.position.z);
    riserRim.rotation.x = Math.PI / 2;
    this.group.add(back, top, rim, base, riser, riserRim);
    for (const side of [-1, 1]) this.group.add(curtain(side, isWide ? 7.6 : 5));

    // Lamps along the front of the stage
    const places: THREE.Vector3[] = [];
    for (let i = 0; i < BULBS; i++) {
      const a = (i / (BULBS - 1)) * Math.PI;
      places.push(new THREE.Vector3(Math.cos(a) * (r + 0.09), -0.03, Math.sin(a) * (r + 0.09)));
    }
    this.bulbs = new THREE.InstancedMesh(ball(0.07), new THREE.MeshBasicMaterial({ color: '#FFFFFF' }), BULBS);
    const m = new THREE.Matrix4();
    places.forEach((p, i) => {
      this.bulbs.setMatrixAt(i, m.makeTranslation(p));
      this.bulbs.setColorAt(i, new THREE.Color('#FFD98A'));
    });
    const halo = new THREE.BufferGeometry().setFromPoints(places);
    this.glowLight = new THREE.BufferAttribute(new Float32Array(BULBS * 3), 3);
    halo.setAttribute('color', this.glowLight);
    this.glow = new THREE.Points(halo, new THREE.PointsMaterial({ map: softDot(), size: 0.95, vertexColors: true, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
    this.group.add(this.bulbs, this.glow);

    this.beam = new THREE.Mesh(
      new THREE.CylinderGeometry(0.16, 1.15, 7, 48, 1, true).translate(0, -3.5, 0),
      new THREE.ShaderMaterial({
        transparent: true,
        depthWrite: false,
        side: THREE.DoubleSide,
        blending: THREE.AdditiveBlending,
        uniforms: { uOn: { value: 0 } },
        vertexShader: 'varying float vDown; varying vec3 vN; varying vec3 vE; void main() { vDown = uv.y; vec4 p = modelViewMatrix * vec4(position, 1.0); vN = normalize(normalMatrix * normal); vE = normalize(-p.xyz); gl_Position = projectionMatrix * p; }',
        fragmentShader: 'uniform float uOn; varying float vDown; varying vec3 vN; varying vec3 vE; void main() { float edge = pow(abs(dot(vN, vE)), 2.2); gl_FragColor = vec4(vec3(1.0, 0.86, 0.58) * edge * edge * (0.03 + 0.13 * vDown) * uOn, 1.0); }',
      }),
    );
    this.beam.position.y = 6.6;
    this.group.add(this.beam);

    const motes = new Float32Array(90 * 3).map((_, i) => [(Math.random() - 0.5) * 9, Math.random() * 4.6, (Math.random() - 0.7) * 5][i % 3]);
    const cloud = new THREE.BufferGeometry();
    cloud.setAttribute('position', new THREE.BufferAttribute(motes, 3));
    this.dust = new THREE.Points(cloud, new THREE.PointsMaterial({ map: softDot(), size: 0.055, color: '#FFE3AE', transparent: true, opacity: 0.55, depthWrite: false, blending: THREE.AdditiveBlending }));
    this.group.add(this.dust);
  }

  /** beat runs through the lamps. leadAt: where the one with the tune stands. */
  update(dt: number, time: number, beat: number, isPlaying: boolean, leadAt: THREE.Vector3 | null, isCalm: boolean) {
    const color = new THREE.Color();
    const pulse = isPlaying ? Math.exp(-(beat - Math.floor(beat)) * 3.2) : 0;
    for (let i = 0; i < BULBS; i++) {
      const chase = isPlaying && !isCalm ? ((Math.floor(beat) + i) % 2 ? pulse : 0) : 0.25;
      const light = 0.55 + 0.45 * chase;
      this.bulbs.setColorAt(i, color.setRGB(1.0 * light + 0.3, 0.8 * light + 0.12, 0.42 * light));
      this.glowLight.setXYZ(i, 0.42 * light, 0.24 * light, 0.075 * light);
    }
    this.bulbs.instanceColor!.needsUpdate = true;
    this.glowLight.needsUpdate = true;
    this.back.uniforms.uWarm.value += ((isPlaying ? 0.5 + pulse * (isCalm ? 0 : 0.5) : 0) - this.back.uniforms.uWarm.value) * (1 - Math.exp(-dt * 9));
    const on = this.beam.material.uniforms.uOn;
    on.value += ((leadAt ? 1 : 0) - on.value) * (1 - Math.exp(-dt * 4));
    if (leadAt) {
      this.beam.position.x += (leadAt.x - this.beam.position.x) * (1 - Math.exp(-dt * 5));
      this.beam.position.z += (leadAt.z - this.beam.position.z) * (1 - Math.exp(-dt * 5));
    }
    if (!isCalm) this.dust.position.set(Math.sin(time * 0.11) * 0.5, Math.sin(time * 0.17) * 0.25, 0);
  }
}

let dot: THREE.CanvasTexture | null = null;
export const softDot = () =>
  (dot ??= painted(64, 64, (c) => {
    const g = c.createRadialGradient(32, 32, 0, 32, 32, 32);
    g.addColorStop(0, '#FFFFFF');
    g.addColorStop(0.25, 'rgba(255,255,255,0.45)');
    g.addColorStop(1, 'rgba(255,255,255,0)');
    c.fillStyle = g;
    c.fillRect(0, 0, 64, 64);
  }));

const planks = () =>
  painted(1024, 1024, (c) => {
    const tones = ['#A8683C', '#9C5E33', '#B07146', '#965830', '#AA6B40'];
    for (let i = 0; i < 16; i++) {
      const x = i * 64;
      c.fillStyle = tones[(i * 7) % 5];
      c.fillRect(x, 0, 64, 1024);
      for (let k = 0; k < 26; k++) {
        c.strokeStyle = `rgba(90,40,14,${0.05 + Math.random() * 0.09})`;
        c.lineWidth = 1 + Math.random() * 2;
        c.beginPath();
        const gx = x + 4 + Math.random() * 56;
        c.moveTo(gx, 0);
        c.bezierCurveTo(gx + 8 * Math.random(), 340, gx - 8 * Math.random(), 680, gx, 1024);
        c.stroke();
      }
      c.fillStyle = 'rgba(60,24,8,0.6)';
      c.fillRect(x, 0, 2.5, 1024);
      c.fillRect(x, (i * 377) % 1024, 64, 3);
    }
  });

function curtain(side: number, x: number) {
  const shape = new THREE.PlaneGeometry(4.4, 18, 90, 1);
  const at = shape.attributes.position;
  for (let i = 0; i < at.count; i++) at.setZ(i, Math.sin(at.getX(i) * 8.2) * 0.2 + Math.sin(at.getX(i) * 3.1) * 0.12);
  shape.computeVertexNormals();
  const cloth = mesh(shape, new THREE.MeshPhysicalMaterial({ color: '#0E6660', roughness: 1, sheen: 1, sheenColor: new THREE.Color('#4FC9B8'), sheenRoughness: 0.4, side: THREE.DoubleSide }), side * x, 1.6, -1.6);
  cloth.castShadow = false;
  return cloth;
}
