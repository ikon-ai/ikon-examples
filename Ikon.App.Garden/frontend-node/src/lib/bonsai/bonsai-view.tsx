import { memo, useEffect, useRef } from 'react';
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { BonsaiSound } from './bonsai-sound';

// The tree the server simulates, drawn in 3D as a lit stage. The server sends where every piece of
// wood stands once a tick; this view moves the wood there smoothly, lets new growth come out of its
// bud and its leaves unfurl, and plays what happened (a cut, a snapped branch, a fallen trunk) with
// the pieces falling under gravity. Sky, light, rain, mist and sound follow the tree's own weather
// and time of day.

interface Limb {
  id: number;
  parent: number;
  base: THREE.Vector3;
  tip: THREE.Vector3;
  radius: number;
  leaves: number;
  stray: boolean;
  wired: boolean;
  pinched: boolean;
  strained: boolean;
  growing: boolean;
  light: number;
  age: number;
}

interface MarkProp {
  stamp: number;
  who: string;
  what: string;
  label: string;
  colour: string;
  at: number[];
  fallen: string;
}

interface Shown {
  wood: THREE.Mesh;
  wire?: THREE.Mesh;
  flare?: THREE.Mesh;
  base: THREE.Vector3;
  tip: THREE.Vector3;
  radius: number;
  leaves: number;
  fromBase: THREE.Vector3;
  fromTip: THREE.Vector3;
  fromRadius: number;
  target: Limb;
  roots?: THREE.Mesh[];
  // The thickest branch growing from this one: the wood runs on into it as one line
  main: number;
  dir: THREE.Vector3;
  endTangent: THREE.Vector3;
  length: number;
  endRadius: number;
}

interface Debris {
  mesh: THREE.Object3D;
  velocity: THREE.Vector3;
  spin: THREE.Vector3;
  born: number;
  resting: boolean;
}

const TUFTS_PER_PAD = 9;
const MAX_TUFTS = 2600;
const MAX_JOINTS = 420;
const GRAVITY = 70;
const UP = new THREE.Vector3(0, 1, 0);

// The sky at four times of day, top and bottom, and the same under rain
const SKY = {
  night: ['#a79fa8', '#dcc0ae'],
  dawn: ['#d9c3bb', '#f3cdb0'],
  day: ['#e6ddd0', '#f7f0e6'],
  rainDay: ['#bab6b0', '#d9d4cc'],
  rainNight: ['#8f8b90', '#b8aca2'],
};

function parseLimbs(text: string): Limb[] {
  if (!text) return [];
  return text.split(';').map((row) => {
    const n = row.split(',').map(Number);
    return {
      id: n[0],
      parent: n[1],
      base: new THREE.Vector3(n[2], n[3], n[4]),
      tip: new THREE.Vector3(n[5], n[6], n[7]),
      radius: n[8],
      leaves: n[9],
      stray: (n[10] & 1) !== 0,
      wired: (n[10] & 2) !== 0,
      pinched: (n[10] & 4) !== 0,
      strained: (n[10] & 8) !== 0,
      growing: (n[10] & 16) !== 0,
      light: n[11],
      age: n[12] ?? 999,
    };
  });
}

// The same number for the same inputs, so a pad keeps its form from frame to frame
function hash(a: number, b: number): number {
  const x = Math.sin(a * 127.1 + b * 311.7) * 43758.5453;
  return x - Math.floor(x);
}

function smooth(edge0: number, edge1: number, x: number): number {
  const t = Math.min(1, Math.max(0, (x - edge0) / (edge1 - edge0)));
  return t * t * (3 - 2 * t);
}

function barkTexture(): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = 128;
  canvas.height = 256;
  const ctx = canvas.getContext('2d')!;
  ctx.fillStyle = '#6d4c38';
  ctx.fillRect(0, 0, 128, 256);

  for (let i = 0; i < 520; i++) {
    const x = Math.random() * 128;
    const y = Math.random() * 256;
    const dark = Math.random() < 0.7;
    ctx.strokeStyle = dark ? `rgba(38,24,16,${0.25 + Math.random() * 0.4})` : `rgba(160,120,90,${0.15 + Math.random() * 0.2})`;
    ctx.lineWidth = 0.6 + Math.random() * 2.2;
    ctx.beginPath();
    ctx.moveTo(x, y);
    ctx.bezierCurveTo(x + (Math.random() - 0.5) * 6, y + 12, x + (Math.random() - 0.5) * 6, y + 26, x + (Math.random() - 0.5) * 4, y + 30 + Math.random() * 30);
    ctx.stroke();
  }

  const texture = new THREE.CanvasTexture(canvas);
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.repeat.set(2, 1.5);
  texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}

function glowTexture(): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 64;
  const ctx = canvas.getContext('2d')!;
  const gradient = ctx.createRadialGradient(32, 32, 0, 32, 32, 32);
  gradient.addColorStop(0, 'rgba(255,255,255,1)');
  gradient.addColorStop(0.4, 'rgba(255,255,255,0.35)');
  gradient.addColorStop(1, 'rgba(255,255,255,0)');
  ctx.fillStyle = gradient;
  ctx.fillRect(0, 0, 64, 64);
  return new THREE.CanvasTexture(canvas);
}

// A lumpy ball, flatter than it is wide, lighter on top: one clump of a foliage pad
function tuftGeometry(): THREE.BufferGeometry {
  const geometry = new THREE.IcosahedronGeometry(1, 2);
  const position = geometry.attributes.position;
  const colours = new Float32Array(position.count * 3);
  const v = new THREE.Vector3();

  for (let i = 0; i < position.count; i++) {
    v.fromBufferAttribute(position, i);
    const bump = 1 + 0.2 * Math.sin(v.x * 5.1 + v.y * 3.3) * Math.cos(v.z * 4.7 + v.x * 2.1) + 0.12 * Math.sin(v.y * 9.3 + v.z * 7.7);
    v.multiplyScalar(bump);
    position.setXYZ(i, v.x, v.y * 0.55, v.z);
    const shade = 0.6 + 0.4 * Math.max(0, v.y);
    colours[i * 3] = shade;
    colours[i * 3 + 1] = shade;
    colours[i * 3 + 2] = shade;
  }

  geometry.setAttribute('color', new THREE.BufferAttribute(colours, 3));
  geometry.computeVertexNormals();
  return geometry;
}

const WOOD_RINGS = 7;
const WOOD_SIDES = 9;
const WIRE_STEPS = 48;
const WIRE_SIDES = 4;
const ROOT_RINGS = 6;
const ROOT_SIDES = 6;
const ROOTS = 5;

// A tube whose rings are placed every frame, so wood can curve, taper and move
function tubeGeometry(rings: number, sides: number): THREE.BufferGeometry {
  const count = (rings + 1) * (sides + 1);
  const geometry = new THREE.BufferGeometry();
  const index: number[] = [];

  for (const [name, width] of [['position', 3], ['normal', 3], ['uv', 2]] as const) {
    const attribute = new THREE.BufferAttribute(new Float32Array(count * width), width);
    attribute.setUsage(THREE.DynamicDrawUsage);
    geometry.setAttribute(name, attribute);
  }

  for (let r = 0; r < rings; r++) {
    for (let s = 0; s < sides; s++) {
      const a = r * (sides + 1) + s;
      const b = a + sides + 1;
      index.push(a, b, a + 1, a + 1, b, b + 1);
    }
  }

  geometry.setIndex(index);
  geometry.boundingSphere = new THREE.Sphere();
  return geometry;
}

const tubeAt = new THREE.Vector3();
const tubeAhead = new THREE.Vector3();
const tubeBehind = new THREE.Vector3();
const tubeTangent = new THREE.Vector3();
const tubeNormal = new THREE.Vector3();
const tubeSide = new THREE.Vector3();
const AXIS_X = new THREE.Vector3(1, 0, 0);

function fillTube(geometry: THREE.BufferGeometry, rings: number, sides: number, length: number, path: (t: number, out: THREE.Vector3) => void, radius: (t: number) => number) {
  const position = geometry.getAttribute('position') as THREE.BufferAttribute;
  const normal = geometry.getAttribute('normal') as THREE.BufferAttribute;
  const uv = geometry.getAttribute('uv') as THREE.BufferAttribute;
  let i = 0;

  for (let r = 0; r <= rings; r++) {
    const t = r / rings;
    path(t, tubeAt);
    path(Math.min(1, t + 0.03), tubeAhead);
    path(Math.max(0, t - 0.03), tubeBehind);
    tubeTangent.subVectors(tubeAhead, tubeBehind).normalize();

    // The ring's frame is carried along the tube, so the bark does not twist where the wood turns
    if (r === 0) {
      tubeNormal.crossVectors(tubeTangent, Math.abs(tubeTangent.y) < 0.9 ? UP : AXIS_X).normalize();
    } else {
      tubeNormal.addScaledVector(tubeTangent, -tubeNormal.dot(tubeTangent)).normalize();
    }

    tubeSide.crossVectors(tubeTangent, tubeNormal);
    const size = radius(t);

    for (let s = 0; s <= sides; s++) {
      const a = (s / sides) * Math.PI * 2;
      const c = Math.cos(a);
      const d = Math.sin(a);
      const nx = tubeNormal.x * c + tubeSide.x * d;
      const ny = tubeNormal.y * c + tubeSide.y * d;
      const nz = tubeNormal.z * c + tubeSide.z * d;
      position.setXYZ(i, tubeAt.x + nx * size, tubeAt.y + ny * size, tubeAt.z + nz * size);
      normal.setXYZ(i, nx, ny, nz);
      uv.setXY(i, (s / sides) * 2, (t * length) / 5);
      i++;
    }
  }

  position.needsUpdate = normal.needsUpdate = uv.needsUpdate = true;
}

function potProfile(): THREE.Vector2[] {
  return [
    [0, -6.4], [10.5, -6.4], [10.9, -5.9], [11.6, -5.6], [12.4, -1.2], [13.6, -0.6], [13.9, 0.1], [13.2, 0.5], [12.2, 0.3], [11.8, -0.9], [0, -0.9],
  ].map(([x, y]) => new THREE.Vector2(x, y));
}

const BonsaiViewRenderer = memo(function BonsaiViewRenderer({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const rootRef = useRef<HTMLDivElement>(null);
  const hostRef = useRef<HTMLDivElement>(null);
  const labelsRef = useRef<HTMLDivElement>(null);
  const stateRef = useRef<{ setProps: (props: Record<string, unknown>) => void } | null>(null);
  const propsRef = useRef<Record<string, unknown>>({});
  const dispatchRef = useRef(context.dispatchAction);
  dispatchRef.current = context.dispatchAction;

  const props = (node?.props ?? {}) as Record<string, unknown>;
  propsRef.current = props;

  useEffect(() => {
    const root = rootRef.current;
    const host = hostRef.current;
    const labelHost = labelsRef.current;
    if (!root || !host || !labelHost) return undefined;

    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFShadowMap;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.domElement.style.display = 'block';
    renderer.domElement.style.touchAction = 'none';
    host.appendChild(renderer.domElement);

    const scene = new THREE.Scene();
    const fog = new THREE.FogExp2(0x0b1110, 0.002);
    scene.fog = fog;
    const camera = new THREE.PerspectiveCamera(30, 1, 1, 900);
    camera.position.set(44, 34, 86);

    const controls = new OrbitControls(camera, renderer.domElement);
    controls.target.set(0, 20, 0);
    controls.enableDamping = true;
    controls.enablePan = false;
    controls.minDistance = 45;
    controls.maxDistance = 240;
    controls.maxPolarAngle = Math.PI / 2.04;
    controls.autoRotate = true;
    controls.autoRotateSpeed = 0.5;

    const sky = new THREE.HemisphereLight(0xfff6ea, 0xb99c82, 0.8);
    scene.add(sky);
    const sun = new THREE.DirectionalLight(0xfff0d8, 2.4);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    sun.shadow.camera.left = sun.shadow.camera.bottom = -70;
    sun.shadow.camera.right = sun.shadow.camera.top = 70;
    sun.shadow.camera.far = 320;
    sun.shadow.bias = -0.0006;
    sun.shadow.normalBias = 0.6;
    scene.add(sun);
    const moon = new THREE.DirectionalLight(0x8fb0ff, 0);
    moon.position.set(-50, 80, -30);
    scene.add(moon);
    const rim = new THREE.DirectionalLight(0x9fc4ff, 0.7);
    rim.position.set(-40, 46, -80);
    scene.add(rim);
    // A lantern's worth of warm light on the tree at night, so it is never lost in the dark
    const lamp = new THREE.PointLight(0xffd9b0, 0, 160, 1.6);
    lamp.position.set(24, 30, 34);
    scene.add(lamp);

    const disposables: { dispose: () => void }[] = [];
    const keep = <T extends { dispose: () => void }>(item: T): T => {
      disposables.push(item);
      return item;
    };

    // The table, the pot, the soil and what lies on it
    const table = new THREE.Mesh(keep(new THREE.CylinderGeometry(600, 600, 3, 96)), keep(new THREE.MeshStandardMaterial({ color: 0xe3d3c0, roughness: 0.95 })));
    table.position.y = -8.7;
    table.receiveShadow = true;
    scene.add(table);

    const potMaterial = keep(new THREE.MeshPhysicalMaterial({ color: 0x27505c, roughness: 0.28, clearcoat: 0.8, clearcoatRoughness: 0.2, side: THREE.DoubleSide }));
    const pot = new THREE.Mesh(keep(new THREE.LatheGeometry(potProfile(), 64)), potMaterial);
    pot.scale.set(1.35, 1, 1);
    pot.castShadow = pot.receiveShadow = true;
    scene.add(pot);
    const footGeometry = keep(new THREE.BoxGeometry(3.2, 1, 2.4));

    for (const [x, z] of [[-12, -6], [12, -6], [-12, 6], [12, 6]]) {
      const foot = new THREE.Mesh(footGeometry, potMaterial);
      foot.position.set(x, -6.8, z);
      scene.add(foot);
    }

    const soilMaterial = keep(new THREE.MeshStandardMaterial({ color: 0x4a3828, roughness: 1 }));
    const soil = new THREE.Mesh(keep(new THREE.CylinderGeometry(12, 12, 0.6, 48)), soilMaterial);
    soil.scale.set(1.35, 1, 1);
    soil.position.y = -0.6;
    soil.receiveShadow = true;
    scene.add(soil);

    const tuft = keep(tuftGeometry());
    const mossMaterial = keep(new THREE.MeshStandardMaterial({ color: 0x6f8f3e, roughness: 1, vertexColors: true, flatShading: true }));
    const moss = new THREE.InstancedMesh(tuft, mossMaterial, 26);
    const matrix = new THREE.Matrix4();
    const quat = new THREE.Quaternion();
    const scale = new THREE.Vector3();
    const at = new THREE.Vector3();

    for (let i = 0; i < 26; i++) {
      const a = hash(i, 1) * Math.PI * 2;
      const d = 3 + hash(i, 2) * 8;
      const s = 0.8 + hash(i, 3) * 1.5;
      matrix.compose(at.set(Math.cos(a) * d * 1.3, -0.35, Math.sin(a) * d), quat.setFromAxisAngle(UP, a), scale.set(s, s * 0.55, s));
      moss.setMatrixAt(i, matrix);
    }

    moss.receiveShadow = true;
    scene.add(moss);

    const stoneMaterial = keep(new THREE.MeshStandardMaterial({ color: 0x8b8880, roughness: 0.9, flatShading: true }));
    const stoneGeometry = keep(new THREE.DodecahedronGeometry(1, 0));

    for (let i = 0; i < 5; i++) {
      const stone = new THREE.Mesh(stoneGeometry, stoneMaterial);
      const a = hash(i, 9) * Math.PI * 2;
      stone.position.set(Math.cos(a) * 11, -0.1, Math.sin(a) * 8);
      stone.scale.set(1.1 + hash(i, 4), 0.7 + hash(i, 5) * 0.5, 0.9 + hash(i, 6));
      stone.rotation.set(hash(i, 7) * 3, hash(i, 8) * 3, 0);
      stone.castShadow = stone.receiveShadow = true;
      scene.add(stone);
    }

    // The shape the foliage is kept in: a dome, and under its middle a wall down to where the trunks are bare
    const dome = new THREE.Group();
    const domeLineMaterial = keep(new THREE.LineBasicMaterial({ color: 0x6e6258, transparent: true, opacity: 0.16 }));
    const capGeometry = keep(new THREE.SphereGeometry(1, 16, 5, 0, Math.PI * 2, 0, Math.PI / 2));
    const wallGeometry = keep(new THREE.CylinderGeometry(1, 1, 1, 16, 1, true).translate(0, -0.5, 0));
    const cap = new THREE.LineSegments(keep(new THREE.EdgesGeometry(capGeometry, 1)), domeLineMaterial);
    const wall = new THREE.LineSegments(keep(new THREE.EdgesGeometry(wallGeometry, 1)), domeLineMaterial);
    dome.add(cap, wall);
    scene.add(dome);

    // Wood: bark for old wood, and two younger looks for a shoot that has just come out
    const tree = new THREE.Group();
    scene.add(tree);
    const bark = keep(barkTexture());
    const woodGeometry = keep(new THREE.CylinderGeometry(0.8, 1, 1, 10, 1, false).translate(0, 0.5, 0));
    const woodMaterial = keep(new THREE.MeshStandardMaterial({ map: bark, bumpMap: bark, bumpScale: 1.4, roughness: 0.95 }));
    const fallenPadMaterial = keep(new THREE.MeshStandardMaterial({ color: new THREE.Color(0.32, 0.55, 0.3), roughness: 0.86, vertexColors: true, flatShading: true }));
    const youngMaterial = keep(new THREE.MeshStandardMaterial({ map: bark, color: 0xb9c58a, roughness: 0.9 }));
    const shootMaterial = keep(new THREE.MeshStandardMaterial({ color: 0x8fbf55, roughness: 0.75 }));
    const strainedMaterial = keep(new THREE.MeshStandardMaterial({ map: bark, bumpMap: bark, bumpScale: 1.4, color: 0xffb38a, roughness: 0.95, emissive: 0xc8401c, emissiveIntensity: 0.5 }));
    const hoverMaterial = keep(new THREE.MeshStandardMaterial({ map: bark, color: 0xff9a8a, emissive: 0xd0352a, emissiveIntensity: 0.7, roughness: 0.9 }));
    const copper = keep(new THREE.MeshStandardMaterial({ color: 0xe9944a, metalness: 0.8, roughness: 0.3, emissive: 0x7a3408, emissiveIntensity: 0.55 }));
    const flareGeometry = keep(new THREE.CylinderGeometry(0.95, 2.6, 1, 12, 3, true).translate(0, 0.5, 0));
    const jointGeometry = keep(new THREE.SphereGeometry(1, 10, 8));
    const joints = new THREE.InstancedMesh(jointGeometry, woodMaterial, MAX_JOINTS);
    joints.castShadow = true;
    joints.frustumCulled = false;
    tree.add(joints);

    // The bud at the end of every tip that is still growing: where the next growth will come from
    const budMaterial = keep(new THREE.MeshStandardMaterial({ color: 0xd4f08a, emissive: 0x8fd24a, emissiveIntensity: 0.55, roughness: 0.5 }));
    const buds = new THREE.InstancedMesh(jointGeometry, budMaterial, MAX_JOINTS);
    buds.frustumCulled = false;
    tree.add(buds);

    // Foliage: every pad is a handful of clumps, all drawn in one call
    const leafMaterial = keep(new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.84, vertexColors: true, flatShading: true }));
    const leaves = new THREE.InstancedMesh(tuft, leafMaterial, MAX_TUFTS);
    leaves.castShadow = leaves.receiveShadow = true;
    leaves.frustumCulled = false;
    leaves.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    leaves.setColorAt(0, new THREE.Color(1, 1, 1));
    tree.add(leaves);

    // Rain
    const RAIN = 700;
    const rainPositions = new Float32Array(RAIN * 6);
    const rainSeeds = Array.from({ length: RAIN }, (_, i) => [hash(i, 11) * 170 - 85, hash(i, 12) * 110, hash(i, 13) * 170 - 85]);
    const rainGeometry = keep(new THREE.BufferGeometry());
    rainGeometry.setAttribute('position', new THREE.BufferAttribute(rainPositions, 3));
    const rainMaterial = keep(new THREE.LineBasicMaterial({ color: 0xc4d8ec, transparent: true, opacity: 0 }));
    const rain = new THREE.LineSegments(rainGeometry, rainMaterial);
    rain.frustumCulled = false;
    scene.add(rain);

    // Mist, and the small lights in the air at dusk
    const glow = keep(glowTexture());
    const MOTES = 90;
    const motePositions = new Float32Array(MOTES * 3);
    const moteGeometry = keep(new THREE.BufferGeometry());
    moteGeometry.setAttribute('position', new THREE.BufferAttribute(motePositions, 3));
    const moteMaterial = keep(new THREE.PointsMaterial({ map: glow, color: 0xfff0c0, size: 1.3, transparent: true, opacity: 0.5, depthWrite: false, blending: THREE.AdditiveBlending }));
    const motes = new THREE.Points(moteGeometry, moteMaterial);
    motes.frustumCulled = false;
    scene.add(motes);

    const mistMaterial = keep(new THREE.SpriteMaterial({ map: glow, color: 0xdfe8ee, transparent: true, opacity: 0, depthWrite: false }));
    const mist: THREE.Sprite[] = [];

    for (let i = 0; i < 16; i++) {
      const sprite = new THREE.Sprite(mistMaterial);
      sprite.scale.set(70 + hash(i, 41) * 60, 22 + hash(i, 42) * 16, 1);
      scene.add(sprite);
      mist.push(sprite);
    }

    const shown = new Map<number, Shown>();
    const debris: Debris[] = [];
    const rings: { mesh: THREE.Mesh; born: number }[] = [];
    const labels: { element: HTMLDivElement; at: THREE.Vector3; born: number }[] = [];
    const ringGeometry = keep(new THREE.TorusGeometry(1, 0.09, 8, 40));
    const seenMarks = new Set<number>();
    let firstMarks = true;
    let limbTextShown: string | undefined;
    let movedAt = 0;
    let glide = 0.001;
    let raining = false;
    let wind = 0;
    let soilWet = 0.6;
    let fogLevel = 0;
    let dayNow = 0;
    let dayShown = -1;
    let cutId: string | undefined;
    let quiet = false;
    let cinema = false;
    let soundOn = false;
    let showDome = true;
    let hovered: number | undefined;
    let focusAt: THREE.Vector3 | undefined;
    let focusUntil = 0;
    let shakeUntil = 0;
    let sound: BonsaiSound | undefined;

    const addLabel = (text: string, colour: string, where: THREE.Vector3) => {
      const element = document.createElement('div');
      element.textContent = text;
      element.style.cssText = `position:absolute;left:0;top:0;padding:4px 12px;border-radius:999px;font:600 12px/1.4 Poppins,system-ui,sans-serif;letter-spacing:.02em;color:#fff;white-space:nowrap;pointer-events:none;box-shadow:0 4px 14px rgba(60,40,20,.25);background:${colour};will-change:transform,opacity`;
      labelHost.appendChild(element);
      labels.push({ element, at: where.clone(), born: performance.now() });
    };

    const play = (mark: MarkProp) => {
      const where = new THREE.Vector3(mark.at[0], mark.at[1], mark.at[2]);

      if (!quiet && mark.label) {
        addLabel(mark.label, mark.colour, where);

        // The camera leans in on whoever just acted, and the frame shakes when a trunk comes down
        focusAt = where;
        focusUntil = performance.now() + 2800;
      }

      if (mark.what === 'fell') {
        shakeUntil = performance.now() + 700;
      }

      sound?.play(mark.what);
      const ring = new THREE.Mesh(ringGeometry, new THREE.MeshBasicMaterial({ color: new THREE.Color(mark.colour), transparent: true }));
      ring.position.copy(where);
      ring.lookAt(camera.position);
      scene.add(ring);
      rings.push({ mesh: ring, born: performance.now() });

      // What was cut or broke off falls, turning, and comes to rest on the soil or the table
      for (const limb of parseLimbs(mark.fallen).slice(0, 60)) {
        const piece = new THREE.Group();
        const wood = new THREE.Mesh(woodGeometry, woodMaterial);
        const length = limb.base.distanceTo(limb.tip);
        wood.scale.set(limb.radius, length, limb.radius);
        wood.position.y = -length / 2;
        wood.castShadow = true;
        piece.add(wood);

        if (limb.leaves > 0) {
          const pad = new THREE.Mesh(tuft, fallenPadMaterial);
          const size = 3.1 * limb.leaves;
          pad.scale.set(size, size * 0.6, size);
          pad.position.y = length / 2;
          pad.castShadow = true;
          piece.add(pad);
        }

        piece.position.copy(limb.base).add(limb.tip).multiplyScalar(0.5);
        piece.quaternion.setFromUnitVectors(UP, at.subVectors(limb.tip, limb.base).normalize());
        scene.add(piece);
        const out = new THREE.Vector3(piece.position.x, 0, piece.position.z).normalize();
        debris.push({
          mesh: piece,
          velocity: out.multiplyScalar(6 + hash(limb.id, 21) * 10).add(new THREE.Vector3(wind * 14, 4 + hash(limb.id, 22) * 6, 0)),
          spin: new THREE.Vector3(hash(limb.id, 23) - 0.5, hash(limb.id, 24) - 0.5, hash(limb.id, 25) - 0.5).multiplyScalar(5),
          born: performance.now(),
          resting: false,
        });
      }
    };

    const forget = (item: Shown) => {
      for (const mesh of [item.wood, item.wire, ...(item.roots ?? [])]) {
        if (mesh) {
          tree.remove(mesh);
          mesh.geometry.dispose();
        }
      }

      if (item.flare) tree.remove(item.flare);
    };

    // The wood of one branch: a curve that leaves the wood it grows from in that wood's direction,
    // runs on into its thickest branch, and bends a little on the way, more as it ages
    const curve = {
      from: new THREE.Vector3(),
      to: new THREE.Vector3(),
      out: new THREE.Vector3(),
      into: new THREE.Vector3(),
      bend: new THREE.Vector3(),
      startRadius: 1,
      endRadius: 1,
      knot: 0,
      normal: new THREE.Vector3(),
      side: new THREE.Vector3(),
      turns: 5,
      wireGap: 0.1,
    };
    const woodPath = (t: number, out: THREE.Vector3) => {
      const t2 = t * t;
      const t3 = t2 * t;
      const swing = Math.sin(Math.PI * t) ** 2;
      out
        .copy(curve.from)
        .multiplyScalar(2 * t3 - 3 * t2 + 1)
        .addScaledVector(curve.out, t3 - 2 * t2 + t)
        .addScaledVector(curve.to, -2 * t3 + 3 * t2)
        .addScaledVector(curve.into, t3 - t2)
        .addScaledVector(curve.bend, swing);
    };
    const woodRadius = (t: number) => (curve.startRadius + (curve.endRadius - curve.startRadius) * t) * (1 + 0.07 * Math.sin(t * 9 + curve.knot));
    const wirePath = (t: number, out: THREE.Vector3) => {
      woodPath(t, out);
      const a = t * Math.PI * 2 * curve.turns;
      const reach = woodRadius(t) + curve.wireGap;
      out.addScaledVector(curve.normal, Math.cos(a) * reach).addScaledVector(curve.side, Math.sin(a) * reach);
    };
    const wireRadius = () => curve.wireGap;
    const rootAt = { x: 0, y: 0, z: 0, radius: 1, angle: 0, wobble: 0 };
    const rootPath = (t: number, out: THREE.Vector3) => {
      const reach = rootAt.radius * (0.6 + t * 3.4);
      const turn = rootAt.angle + Math.sin(t * 2.6 + rootAt.wobble) * 0.22 * t;
      out.set(rootAt.x + Math.cos(turn) * reach, rootAt.y + rootAt.radius * 0.9 * (1 - t) ** 2 - 0.3 - 0.6 * t, rootAt.z + Math.sin(turn) * reach);
    };
    const rootRadius = (t: number) => rootAt.radius * 0.4 * (1 - t) + 0.07;

    const setProps = (next: Record<string, unknown>) => {
      const limbText = (next['limbs'] as string | undefined) ?? '';
      const limbs = parseLimbs(limbText);
      const present = new Set<number>();
      const moved = limbText !== limbTextShown;

      // The tree arrives a day at a time. Each new day is drawn as steady movement over the time a
      // day takes, so the tree is seen to grow and bend, not to step from one day to the next
      if (moved) {
        const nowMs = performance.now();
        const since = (nowMs - movedAt) / 1000;
        glide = firstMarks ? 0.001 : Math.min(2.5, Math.max(0.6, since)) * 1.15;
        movedAt = nowMs;
        limbTextShown = limbText;

        for (const item of shown.values()) {
          item.fromBase.copy(item.base);
          item.fromTip.copy(item.tip);
          item.fromRadius = item.radius;
        }
      }
      raining = next['raining'] === true;
      wind = (next['wind'] as number | undefined) ?? 0;
      soilWet = (next['soil'] as number | undefined) ?? 0.6;
      fogLevel = (next['fog'] as number | undefined) ?? 0;
      dayNow = (next['day'] as number | undefined) ?? 0;
      cutId = next['cutId'] as string | undefined;
      quiet = next['quiet'] === true;
      cinema = next['cinema'] === true;
      showDome = next['showDome'] !== false;
      soundOn = next['sound'] === true && !quiet;
      sound?.setMuted(!soundOn);
      const size = (next['dome'] as number[] | undefined) ?? [0, 28, 0, 23, 16, 23, 11];
      dome.position.set(size[0], size[1], size[2]);
      cap.scale.set(size[3], size[4], size[5]);
      wall.scale.set(size[3], size[1] - (size[6] ?? 11), size[5]);
      for (const limb of limbs) {
        present.add(limb.id);
        let item = shown.get(limb.id);

        if (!item) {
          const wood = new THREE.Mesh(tubeGeometry(WOOD_RINGS, WOOD_SIDES), woodMaterial);
          wood.castShadow = wood.receiveShadow = true;
          wood.userData['limb'] = limb.id;
          tree.add(wood);
          // A new shoot comes out of the bud at the end of the wood it grows from; a tree that is
          // shown for the first time stands at once
          const start = firstMarks ? undefined : shown.get(limb.parent)?.tip;
          item = {
            wood,
            base: (start ?? limb.base).clone(),
            tip: (start ?? limb.tip).clone(),
            radius: start ? limb.radius * 0.3 : limb.radius,
            leaves: start ? 0 : limb.leaves,
            fromBase: (start ?? limb.base).clone(),
            fromTip: (start ?? limb.tip).clone(),
            fromRadius: start ? limb.radius * 0.3 : limb.radius,
            target: limb,
            main: -1,
            dir: new THREE.Vector3(0, 1, 0),
            endTangent: new THREE.Vector3(0, 1, 0),
            length: 1,
            endRadius: limb.radius,
          };

          // A trunk widens into its roots where it meets the soil
          if (limb.parent < 0) {
            item.flare = new THREE.Mesh(flareGeometry, woodMaterial);
            item.flare.castShadow = true;
            tree.add(item.flare);
            item.roots = [];

            for (let k = 0; k < ROOTS; k++) {
              const root = new THREE.Mesh(tubeGeometry(ROOT_RINGS, ROOT_SIDES), woodMaterial);
              root.castShadow = root.receiveShadow = true;
              root.frustumCulled = false;
              tree.add(root);
              item.roots.push(root);
            }
          }

          shown.set(limb.id, item);
        }

        item.target = limb;

        if (limb.wired && !item.wire) {
          item.wire = new THREE.Mesh(tubeGeometry(WIRE_STEPS, WIRE_SIDES), copper);
          item.wire.castShadow = true;
          item.wire.frustumCulled = false;
          tree.add(item.wire);
        } else if (!limb.wired && item.wire) {
          tree.remove(item.wire);
          item.wire.geometry.dispose();
          item.wire = undefined;
        }
      }

      for (const item of shown.values()) {
        item.main = -1;
      }

      for (const limb of limbs) {
        const parent = shown.get(limb.parent);

        if (parent && (parent.main < 0 || limb.radius > (shown.get(parent.main)?.target.radius ?? 0))) {
          parent.main = limb.id;
        }
      }

      for (const [id, item] of shown) {
        if (!present.has(id)) {
          forget(item);
          shown.delete(id);
        }
      }

      const marks = (next['marks'] as MarkProp[] | undefined) ?? [];

      for (const mark of marks) {
        if (seenMarks.has(mark.stamp)) continue;
        seenMarks.add(mark.stamp);

        // What happened before this view opened is not played again
        if (!firstMarks) {
          play(mark);
        }
      }

      firstMarks = false;
    };

    stateRef.current = { setProps };
    setProps(propsRef.current);

    // Picking a branch to cut
    const raycaster = new THREE.Raycaster();
    const pointer = new THREE.Vector2();
    let down: { x: number; y: number } | undefined;
    let zoomed = false;

    const pick = (event: PointerEvent): number | undefined => {
      const rect = renderer.domElement.getBoundingClientRect();
      pointer.set(((event.clientX - rect.left) / rect.width) * 2 - 1, -((event.clientY - rect.top) / rect.height) * 2 + 1);
      raycaster.setFromCamera(pointer, camera);
      const hit = raycaster.intersectObjects([...shown.values()].map((item) => item.wood), false)[0];
      const id = hit?.object.userData['limb'] as number | undefined;
      return id !== undefined && (shown.get(id)?.target.parent ?? -1) >= 0 ? id : undefined;
    };

    const onMove = (event: PointerEvent) => {
      if (!cutId) return;
      hovered = pick(event);
      renderer.domElement.style.cursor = hovered !== undefined ? 'pointer' : 'grab';
    };
    const onDown = (event: PointerEvent) => {
      down = { x: event.clientX, y: event.clientY };
      controls.autoRotate = false;

      // A browser plays no sound before the first press
      if (soundOn && !sound) {
        sound = new BonsaiSound();
      }

      sound?.resume();
    };
    const onUp = (event: PointerEvent) => {
      const moved = down ? Math.hypot(event.clientX - down.x, event.clientY - down.y) : 99;
      down = undefined;
      if (!cutId || moved > 5) return;
      const id = pick(event);

      if (id !== undefined) {
        dispatchRef.current(cutId, id);
      }
    };
    const onLeave = () => {
      hovered = undefined;
      controls.autoRotate = true;
    };
    const onWheel = () => {
      zoomed = true;
    };

    renderer.domElement.addEventListener('pointermove', onMove);
    renderer.domElement.addEventListener('pointerdown', onDown);
    renderer.domElement.addEventListener('pointerup', onUp);
    renderer.domElement.addEventListener('pointerleave', onLeave);
    renderer.domElement.addEventListener('wheel', onWheel, { passive: true });

    // The controls lie over the bottom of the view, so the whole picture is drawn a little higher
    const placeView = () => {
      const { clientWidth: width, clientHeight: height } = host;
      camera.setViewOffset(width, height, 0, cinema ? 0 : Math.round(height * 0.09), width, height);
    };

    const resize = () => {
      const width = host.clientWidth;
      const height = host.clientHeight;
      if (width === 0 || height === 0) return;
      renderer.setSize(width, height, false);
      renderer.domElement.style.width = '100%';
      renderer.domElement.style.height = '100%';
      camera.aspect = width / height;
      placeView();
    };
    const observer = new ResizeObserver(resize);
    observer.observe(host);
    resize();

    const leafColour = new THREE.Color();
    const projected = new THREE.Vector3();
    const wantedTarget = new THREE.Vector3();
    let framedCinema = cinema;
    const skyTop = new THREE.Color();
    const skyBottom = new THREE.Color();
    const mix = new THREE.Color();
    const warm = new THREE.Color(0xffb070);
    const white = new THREE.Color(0xfff4e2);
    let frame = 0;
    let last = performance.now();
    let rainLevel = 0;
    let fogShown = 0;

    const animate = (now: number) => {
      frame = requestAnimationFrame(animate);
      const dt = Math.min(0.05, (now - last) / 1000);
      last = now;
      const time = now / 1000;
      const along = Math.min(1, (now - movedAt) / 1000 / glide);
      const slow = 1 - Math.exp(-dt * 1.4);
      let tufts = 0;
      let joint = 0;
      let bud = 0;
      let top = 20;

      // Time of day: the sim's days turn the sky, forty of them to one round of sun and moon
      dayShown = dayShown < 0 ? dayNow : dayShown + (dayNow - dayShown) * (1 - Math.exp(-dt * 1.2));
      const phase = ((dayShown / 40) % 1) * Math.PI * 2;
      const height = Math.sin(phase - Math.PI / 2 + 1.1);
      const daylight = smooth(-0.18, 0.28, height);
      const low = 1 - smooth(0.05, 0.6, Math.abs(height));
      rainLevel += ((raining ? 1 : 0) - rainLevel) * (1 - Math.exp(-dt * 1.5));
      fogShown += (fogLevel - fogShown) * (1 - Math.exp(-dt * 0.8));

      for (const item of shown.values()) {
        item.base.lerpVectors(item.fromBase, item.target.base, along);
        item.tip.lerpVectors(item.fromTip, item.target.tip, along);
        item.radius = item.fromRadius + (item.target.radius - item.fromRadius) * along;
        item.dir.subVectors(item.tip, item.base);
        item.length = Math.max(0.01, item.dir.length());
        item.dir.divideScalar(item.length);
      }

      for (const item of shown.values()) {
        const next = shown.get(item.main);
        item.endTangent.copy(item.dir);
        item.endRadius = next ? (item.radius + next.radius) / 2 : item.radius * 0.5;

        if (next) {
          item.endTangent.add(next.dir).normalize();
        }
      }

      for (const item of shown.values()) {
        const target = item.target;
        const parent = shown.get(target.parent);
        const runsOn = parent?.main === target.id;
        const aged = 0.3 + 0.7 * Math.min(1, target.age / 60);
        curve.from.copy(item.base);
        curve.to.copy(item.tip);

        if (parent) {
          curve.out.copy(parent.endTangent);
          if (!runsOn) curve.out.multiplyScalar(0.55).add(item.dir).normalize();
        } else {
          curve.out.copy(item.dir).add(UP).normalize();
        }

        curve.out.multiplyScalar(item.length * 0.9);
        curve.into.copy(item.endTangent).multiplyScalar(item.length * 0.9);
        curve.bend.set(hash(target.id, 91) - 0.5, (hash(target.id, 92) - 0.5) * 0.4, hash(target.id, 93) - 0.5).multiplyScalar(item.length * (parent ? 0.3 : 0.42) * aged);
        curve.startRadius = parent ? (runsOn ? (parent.radius + item.radius) / 2 : Math.min(item.radius * 1.25, parent.endRadius)) : item.radius * 1.1;
        curve.endRadius = item.endRadius;
        curve.knot = target.id * 1.7;
        // Foliage opens slowly, so a pad is seen to fill out
        item.leaves += (target.leaves - item.leaves) * slow;
        top = Math.max(top, item.tip.y);
        fillTube(item.wood.geometry, WOOD_RINGS, WOOD_SIDES, item.length, woodPath, woodRadius);
        item.wood.geometry.boundingSphere?.set(at.addVectors(item.base, item.tip).multiplyScalar(0.5), item.length * 0.85 + curve.startRadius);
        item.wood.material =
          hovered === target.id ? hoverMaterial : target.strained ? strainedMaterial : target.age < 14 ? shootMaterial : target.age < 45 ? youngMaterial : woodMaterial;

        if (item.wire) {
          curve.normal.crossVectors(item.dir, Math.abs(item.dir.y) < 0.9 ? UP : AXIS_X).normalize();
          curve.side.crossVectors(item.dir, curve.normal);
          curve.turns = Math.max(3, Math.round(item.length / 0.9));
          curve.wireGap = 0.07 + item.radius * 0.05;
          fillTube(item.wire.geometry, WIRE_STEPS, WIRE_SIDES, item.length, wirePath, wireRadius);
        }

        if (item.flare) {
          item.flare.position.set(item.base.x, -0.4, item.base.z);
          item.flare.scale.set(item.radius * 0.75, item.radius * 2.2, item.radius * 0.75);
        }

        if (item.roots) {
          rootAt.x = item.base.x;
          rootAt.y = item.base.y;
          rootAt.z = item.base.z;
          rootAt.radius = item.radius;

          for (let k = 0; k < item.roots.length; k++) {
            rootAt.angle = ((k + hash(target.id, 70 + k) * 0.7) / item.roots.length) * Math.PI * 2;
            rootAt.wobble = hash(target.id, 80 + k) * 6;
            fillTube(item.roots[k].geometry, ROOT_RINGS, ROOT_SIDES, item.radius * 4, rootPath, rootRadius);
          }
        }

        if (joint < MAX_JOINTS) {
          matrix.compose(item.tip, quat.identity(), scale.setScalar(item.endRadius * 0.9));
          joints.setMatrixAt(joint++, matrix);
        }

        if (target.growing && bud < MAX_JOINTS) {
          const swell = 0.34 + 0.07 * Math.sin(time * 2.4 + target.id);
          at.subVectors(item.tip, item.base).normalize().multiplyScalar(0.25).add(item.tip);
          matrix.compose(at, quat.identity(), scale.setScalar(swell));
          buds.setMatrixAt(bud++, matrix);
        }

        if (item.leaves < 0.02) continue;
        const size = 3.1 * Math.max(0.35, item.leaves);
        const sway = (0.22 + wind * 1.7) * Math.sin(time * (1.1 + wind * 2.2) + target.id);
        const fresh = Math.max(0, 1 - target.age / 60);

        for (let i = 0; i < TUFTS_PER_PAD && tufts < MAX_TUFTS; i++) {
          // The clumps of a pad open one after another as it fills out
          const open = smooth(0, 1, item.leaves * TUFTS_PER_PAD - i * 0.85);
          if (open <= 0.01) continue;
          const a = hash(target.id, i) * Math.PI * 2;
          const d = i === 0 ? 0 : (0.5 + hash(target.id, i + 20) * 0.75) * size;
          const s = size * (i === 0 ? 1 : 0.5 + hash(target.id, i + 40) * 0.45) * open;
          at.set(item.tip.x + Math.cos(a) * d * open + sway, item.tip.y + (hash(target.id, i + 60) - 0.35) * size * 0.5, item.tip.z + Math.sin(a) * d * open + sway * 0.4);
          matrix.compose(at, quat.setFromAxisAngle(UP, a * 3), scale.set(s, s * (1 - 0.18 * rainLevel), s));
          leaves.setMatrixAt(tufts, matrix);
          const tone = 0.78 + hash(target.id, i + 80) * 0.3;
          const lit = 0.55 + 0.45 * target.light;

          if (target.stray) {
            const pulse = 0.82 + 0.18 * Math.sin(time * 3);
            leafColour.setRGB(1.0 * pulse, 0.62 * pulse, 0.1);
          } else if (target.pinched) {
            leafColour.setRGB(0.2 * tone, 0.4 * tone, 0.28 * tone);
          } else {
            // New foliage is a lighter, yellower green that deepens as it ages
            leafColour.setRGB((0.28 + 0.2 * fresh) * tone * lit, (0.6 + 0.16 * fresh) * tone * lit, (0.27 - 0.07 * fresh) * tone * lit);
          }

          leaves.setColorAt(tufts, leafColour);
          tufts++;
        }
      }

      leaves.count = tufts;
      leaves.instanceMatrix.needsUpdate = true;
      if (leaves.instanceColor) leaves.instanceColor.needsUpdate = true;
      joints.count = joint;
      joints.instanceMatrix.needsUpdate = true;
      buds.count = bud;
      buds.instanceMatrix.needsUpdate = true;
      strainedMaterial.emissiveIntensity = 0.35 + 0.3 * Math.sin(time * 6);
      budMaterial.emissiveIntensity = 0.4 + 0.5 * (1 - daylight);
      tree.rotation.z = Math.sin(time * 1.3) * wind * 0.012;
      dome.visible = showDome && !cinema;

      // Sky and light
      const clear = SKY.night.map((night, i) => mix.set(night).lerp(skyTop.set(SKY.day[i]), daylight).lerp(skyBottom.set(SKY.dawn[i]), low * 0.8).clone());
      const wet = SKY.rainNight.map((night, i) => mix.set(night).lerp(skyTop.set(SKY.rainDay[i]), daylight).clone());
      skyTop.copy(clear[0]).lerp(wet[0], Math.max(rainLevel, fogShown * 0.6));
      skyBottom.copy(clear[1]).lerp(wet[1], Math.max(rainLevel, fogShown * 0.6));
      root.style.background = `linear-gradient(${skyTop.getStyle()}, ${skyBottom.getStyle()})`;
      sun.position.set(Math.cos(phase - Math.PI / 2 + 1.1) * 90, Math.max(8, height * 95), 46);
      sun.color.copy(white).lerp(warm, low);
      sun.intensity = 2.6 * daylight * (1 - 0.6 * rainLevel) * (1 - 0.4 * fogShown);
      moon.intensity = 0.55 * (1 - daylight);
      sky.intensity = 0.95 + 0.6 * daylight * (1 - 0.35 * rainLevel);
      rim.intensity = 0.35 + 0.5 * (1 - daylight);
      lamp.intensity = 520 * (1 - daylight);
      renderer.toneMappingExposure = 0.95 + 0.15 * daylight;
      fog.color.copy(skyBottom);
      fog.density = 0.0042 + 0.005 * fogShown + 0.003 * rainLevel;
      mistMaterial.opacity = 0.3 * fogShown + 0.07 * rainLevel + 0.1 * low * (1 - rainLevel);
      mistMaterial.color.copy(skyBottom).lerp(white, 0.5);

      mist.forEach((sprite, i) => {
        const a = hash(i, 43) * Math.PI * 2 + time * 0.02 * (i % 2 === 0 ? 1 : -1);
        const d = 30 + hash(i, 44) * 70;
        sprite.position.set(Math.cos(a) * d, -2 + hash(i, 45) * 22 * (0.4 + fogShown), Math.sin(a) * d);
      });

      for (let i = 0; i < MOTES; i++) {
        const a = hash(i, 51) * Math.PI * 2 + time * 0.05 * (hash(i, 52) - 0.5);
        const d = 8 + hash(i, 53) * 42;
        motePositions.set([Math.cos(a) * d + Math.sin(time * 0.6 + i) * 1.5, 4 + hash(i, 54) * 48 + Math.sin(time * 0.4 + i * 1.7) * 2.2, Math.sin(a) * d + Math.cos(time * 0.5 + i) * 1.5], i * 3);
      }

      moteGeometry.attributes.position.needsUpdate = true;
      moteMaterial.color.setRGB(1, 0.94 - 0.1 * (1 - daylight), 0.75 - 0.45 * (1 - daylight));
      moteMaterial.opacity = (0.22 + 0.6 * (1 - daylight) * (0.6 + 0.4 * Math.sin(time * 2))) * (1 - rainLevel);
      moteMaterial.size = 1 + 1.2 * (1 - daylight);

      // Rain falls slanted by the wind, and wet soil is darker
      rainMaterial.opacity = 0.45 * rainLevel * (0.5 + 0.5 * daylight) + 0.12 * rainLevel;
      rain.visible = rainLevel > 0.02;

      if (rain.visible) {
        for (let i = 0; i < RAIN; i++) {
          const seed = rainSeeds[i];
          const y = 110 - ((time * 95 + seed[1] * 3) % 118);
          const x = seed[0] + wind * (110 - y) * 0.35;
          rainPositions.set([x, y, seed[2], x + wind * 1.4, y + 3.6, seed[2]], i * 6);
        }

        rainGeometry.attributes.position.needsUpdate = true;
      }

      soilMaterial.color.setRGB(0.32 - 0.14 * soilWet, 0.25 - 0.11 * soilWet, 0.18 - 0.08 * soilWet);
      sound?.ambience({ rain: rainLevel, wind, night: 1 - daylight });

      for (let i = debris.length - 1; i >= 0; i--) {
        const piece = debris[i];
        const age = (now - piece.born) / 1000;

        if (!piece.resting) {
          piece.velocity.y -= GRAVITY * dt;
          piece.mesh.position.addScaledVector(piece.velocity, dt);
          piece.mesh.rotation.x += piece.spin.x * dt;
          piece.mesh.rotation.y += piece.spin.y * dt;
          piece.mesh.rotation.z += piece.spin.z * dt;
          const onPot = Math.hypot(piece.mesh.position.x / 1.35, piece.mesh.position.z) < 12;
          const floor = onPot ? 0.3 : -6.9;

          if (piece.mesh.position.y < floor) {
            piece.mesh.position.y = floor;

            if (Math.abs(piece.velocity.y) < 9) {
              piece.resting = true;
            } else {
              piece.velocity.y *= -0.28;
              piece.velocity.x *= 0.55;
              piece.velocity.z *= 0.55;
              piece.spin.multiplyScalar(0.5);
            }
          }
        }

        if (age > 6) {
          piece.mesh.scale.multiplyScalar(1 - Math.min(1, dt * 3));
        }

        if (age > 7.5) {
          scene.remove(piece.mesh);
          debris.splice(i, 1);
        }
      }

      for (let i = rings.length - 1; i >= 0; i--) {
        const ring = rings[i];
        const age = (now - ring.born) / 900;
        ring.mesh.scale.setScalar(1 + age * 5);
        ring.mesh.lookAt(camera.position);
        (ring.mesh.material as THREE.MeshBasicMaterial).opacity = Math.max(0, 1 - age);

        if (age >= 1) {
          scene.remove(ring.mesh);
          (ring.mesh.material as THREE.Material).dispose();
          rings.splice(i, 1);
        }
      }

      // The camera keeps the whole tree in view as it grows and leans in on whoever acts. In the
      // cinema it moves by itself through a slow round of wide, low and close shots
      const focusing = focusAt !== undefined && now < focusUntil;
      wantedTarget.set(0, Math.max(17, top * 0.5), 0);

      if (focusing && focusAt) {
        wantedTarget.lerp(focusAt, 0.22);
      }

      controls.target.lerp(wantedTarget, 1 - Math.exp(-dt * 0.7));
      controls.enabled = !cinema;

      if (framedCinema !== cinema) {
        framedCinema = cinema;
        placeView();
      }

      if (cinema) {
        const shot = time * 0.045;
        const around = time * 0.085;
        const distance = (62 + top * 1.5) * (0.78 + 0.26 * Math.sin(shot * 2.1));
        const lift = 0.16 + 0.3 * (0.5 + 0.5 * Math.sin(shot * 1.3 + 1));
        at.set(Math.cos(around) * distance * Math.cos(lift), controls.target.y + distance * Math.sin(lift) * 0.7, Math.sin(around) * distance * Math.cos(lift));
        camera.position.lerp(at, 1 - Math.exp(-dt * 0.9));
        camera.lookAt(controls.target);
      } else {
        if (!zoomed) {
          const wanted = (56 + top * 1.5) * (focusing ? 0.93 : 1);
          const offset = at.subVectors(camera.position, controls.target);
          offset.multiplyScalar(1 + (wanted / offset.length() - 1) * (1 - Math.exp(-dt * 0.6)));
          camera.position.copy(controls.target).add(offset);
        }

        controls.update();
      }

      renderer.domElement.style.transform = now < shakeUntil ? `translate(${(Math.random() - 0.5) * 9}px, ${(Math.random() - 0.5) * 9}px)` : '';
      renderer.render(scene, camera);

      for (let i = labels.length - 1; i >= 0; i--) {
        const label = labels[i];
        const age = (now - label.born) / 1000;
        projected.copy(label.at).project(camera);
        const x = (projected.x * 0.5 + 0.5) * host.clientWidth;
        const y = (-projected.y * 0.5 + 0.5) * host.clientHeight - 18 - age * 9;
        label.element.style.transform = `translate(-50%,-100%) translate(${x.toFixed(1)}px,${y.toFixed(1)}px)`;
        label.element.style.opacity = String(Math.max(0, Math.min(1, 3.4 - age)));

        if (age > 3.4) {
          label.element.remove();
          labels.splice(i, 1);
        }
      }
    };

    frame = requestAnimationFrame(animate);

    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
      renderer.domElement.removeEventListener('pointermove', onMove);
      renderer.domElement.removeEventListener('pointerdown', onDown);
      renderer.domElement.removeEventListener('pointerup', onUp);
      renderer.domElement.removeEventListener('pointerleave', onLeave);
      renderer.domElement.removeEventListener('wheel', onWheel);
      controls.dispose();
      sound?.dispose();
      disposables.forEach((item) => item.dispose());
      shown.forEach(forget);
      rings.forEach((ring) => (ring.mesh.material as THREE.Material).dispose());
      labels.forEach((label) => label.element.remove());
      renderer.dispose();
      renderer.domElement.remove();
      stateRef.current = null;
    };
  }, []);

  useEffect(() => {
    stateRef.current?.setProps(props);
  });

  if (!node) return null;

  return (
    <div ref={rootRef} className={className} style={{ overflow: 'hidden', background: '#f3ebe0' }}>
      <div ref={hostRef} style={{ position: 'absolute', inset: 0 }} />
      <div ref={labelsRef} style={{ position: 'absolute', inset: 0, pointerEvents: 'none', overflow: 'hidden' }} />
    </div>
  );
});

export function createBonsaiViewResolver(): IkonUiComponentResolver {
  return (node) => {
    if (node.type !== 'bonsai-view') return undefined;
    return BonsaiViewRenderer;
  };
}
