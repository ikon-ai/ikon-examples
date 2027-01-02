import * as THREE from 'three';
import { PILLARS, PUFFS } from '../rules/move';
import { at, dispose, ease, join, lock } from './shapes';

const GOLD = '#E8B04A';

/** The mirror stands opposite of where people come in. */
const MIRROR_SIDE = 0.55;

/** The dressing table of somebody enormous. The arena is an open powder compact on it. */
export class Room {
  readonly group = new THREE.Group();
  private readonly lipsticks: { group: THREE.Group; skin: THREE.MeshPhysicalMaterial; fallen: number }[] = [];
  private readonly puffs: { mesh: THREE.Object3D; pressed: number }[] = [];

  private readonly mirror = new THREE.Group();
  private mirrorSeen = 1;

  constructor() {
    this.compact();
    this.lid();
    this.table();
    PILLARS.forEach((p, i) => this.lipstick(p.x, p.z, ['#E5383B', '#F0567E', '#FF7A3D'][i]));
    PUFFS.forEach((p) => this.puff(p.x, p.z));
    this.walls();
  }

  /** pillars: a bit for each one that stands. */
  show(dt: number, pillars: number, time: number, eye: THREE.Vector3, boss: { x: number; z: number }) {
    this.lipsticks.forEach((one, i) => {
      // One that stands between the camera and him turns to glass
      const [bx, bz] = [boss.x - eye.x, boss.z - eye.z];
      const [px, pz] = [PILLARS[i].x - eye.x, PILLARS[i].z - eye.z];
      const long = Math.hypot(bx, bz) || 1;
      const along = (px * bx + pz * bz) / long;
      const isBefore = along > 0 && along < long && Math.abs(px * bz - pz * bx) / long < 3.4;
      one.skin.opacity += ((isBefore ? 0.3 : 1) - one.skin.opacity) * Math.min(1, dt * 9);

      const stands = (pillars & (1 << i)) !== 0;
      one.fallen = stands ? Math.max(0, one.fallen - dt * 1.6) : Math.min(1, one.fallen + dt * 1.5);
      const u = ease(one.fallen);
      one.group.rotation.x = u * u * 1.5;
      one.group.position.y = -u * 3.2;
      one.group.visible = one.fallen < 1;
    });
    this.openMirror(dt, eye);
    for (const one of this.puffs) {
      one.pressed = Math.max(0, one.pressed - dt * 2.4);
      const squash = one.pressed * Math.cos(one.pressed * 14) * 0.35;
      one.mesh.scale.set(1 + squash * 0.5, 1 - squash + Math.sin(time * 1.6 + one.mesh.position.x) * 0.02, 1 + squash * 0.5);
    }
  }

  bounce(i: number) {
    if (this.puffs[i]) this.puffs[i].pressed = 1;
  }

  close() {
    dispose(this.group);
  }

  private add(shape: THREE.BufferGeometry, material: THREE.Material, casts = true) {
    const mesh = new THREE.Mesh(shape, material);
    mesh.castShadow = casts;
    mesh.receiveShadow = true;
    this.group.add(mesh);
    return mesh;
  }

  private compact() {
    const gold = new THREE.MeshStandardMaterial({ color: GOLD, metalness: 1, roughness: 0.24 });
    const { color, bump } = powder();
    const floor = this.add(new THREE.CircleGeometry(22.2, 128), new THREE.MeshStandardMaterial({ map: color, bumpMap: bump, bumpScale: 9, roughness: 0.95 }), false);
    floor.rotation.x = -Math.PI / 2;
    const rim = new THREE.LatheGeometry(
      [[22, -0.1], [22.1, 0.55], [22.5, 0.95], [23.1, 1.05], [23.8, 0.8], [24.2, 0.2], [24.5, -0.8], [24.4, -1.8], [23.6, -2.4], [20, -2.5]].map(([x, y]) => new THREE.Vector2(x, y)),
      128,
    );
    this.add(rim, gold);
    // Scallops around the edge
    const bead = new THREE.InstancedMesh(new THREE.SphereGeometry(0.42, 14, 10), gold, 96);
    const place = new THREE.Matrix4();
    for (let i = 0; i < 96; i++) bead.setMatrixAt(i, place.makeTranslation(Math.sin((i / 96) * Math.PI * 2) * 24.35, -0.35, Math.cos((i / 96) * Math.PI * 2) * 24.35));
    bead.castShadow = true;
    this.group.add(bead);
  }

  /** The mirror stands behind him when somebody comes in. From behind it can't be seen, so it never hides the fight. */
  private lid() {
    const lid = this.mirror;
    const frame = new THREE.Mesh(new THREE.TorusGeometry(22.6, 1.1, 18, 128), new THREE.MeshStandardMaterial({ color: GOLD, metalness: 1, roughness: 0.22, transparent: true }));
    const glass = new THREE.Mesh(new THREE.CircleGeometry(22.2, 96), new THREE.MeshBasicMaterial({ color: '#A9CFCB', map: mirrored(), transparent: true }));
    const glint = new THREE.Mesh(new THREE.PlaneGeometry(60, 5), new THREE.MeshBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0.12, depthWrite: false }));
    glint.material.userData.opacity = 0.12;
    glint.rotation.z = 0.8;
    glint.position.z = 0.1;
    glint.scale.x = 0.62;
    lid.add(frame, glass, glint);
    lid.position.set(0, 23.2, -24.6);
    lid.rotation.x = -0.12;
    const hinge = new THREE.Group();
    hinge.add(lid);
    const joint = new THREE.Mesh(new THREE.CylinderGeometry(0.8, 0.8, 9, 24).rotateZ(Math.PI / 2), frame.material);
    joint.position.set(0, 0.2, -24.6);
    hinge.add(joint);
    hinge.rotation.y = MIRROR_SIDE;
    this.group.add(hinge);
  }

  /** Whoever fights with the mirror at their back sees through it. */
  private openMirror(dt: number, eye: THREE.Vector3) {
    const isBehind = eye.x * Math.sin(MIRROR_SIDE) + eye.z * Math.cos(MIRROR_SIDE) < -21;
    this.mirrorSeen += ((isBehind ? 0 : 1) - this.mirrorSeen) * Math.min(1, dt * 12);
    this.mirror.visible = this.mirrorSeen > 0.02;
    this.mirror.traverse((one) => {
      if (!(one instanceof THREE.Mesh)) return;
      const skin = one.material as THREE.Material;
      skin.opacity = this.mirrorSeen * (skin.userData.opacity ?? 1);
    });
  }

  private lipstick(x: number, z: number, color: string) {
    const group = new THREE.Group();
    const stick = new THREE.CylinderGeometry(1.18, 1.18, 3.4, 40, 12);
    // The slanted tip
    const place = stick.getAttribute('position');
    for (let i = 0; i < place.count; i++) if (place.getY(i) > 1) place.setY(i, place.getY(i) + (place.getY(i) - 1) * (0.55 - place.getZ(i) * 0.95) * 1.3);
    stick.computeVertexNormals();
    const shape = join([
      { shape: new THREE.CylinderGeometry(1.6, 1.66, 3, 48), color: '#3B2470', at: at(0, 1.5, 0) },
      { shape: new THREE.TorusGeometry(1.6, 0.16, 12, 48), color: GOLD, at: at(0, 0.3, 0, Math.PI / 2) },
      { shape: new THREE.TorusGeometry(1.58, 0.16, 12, 48), color: GOLD, at: at(0, 3, 0, Math.PI / 2) },
      { shape: new THREE.CylinderGeometry(1.36, 1.36, 1.5, 48), color: GOLD, at: at(0, 3.6, 0) },
      { shape: stick, color, at: at(0, 5.6, 0) },
    ]);
    const skin = new THREE.MeshPhysicalMaterial({ vertexColors: true, roughness: 0.34, clearcoat: 0.6, clearcoatRoughness: 0.25, metalness: 0.1, transparent: true });
    const mesh = new THREE.Mesh(shape, skin);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    group.add(mesh);
    const stand = new THREE.Group();
    stand.position.set(x, 0, z);
    stand.rotation.y = Math.atan2(x, z);
    stand.add(group);
    this.group.add(stand);
    this.lipsticks.push({ group, skin, fallen: 0 });
  }

  private puff(x: number, z: number) {
    const ball = new THREE.SphereGeometry(1.9, 64, 40);
    const place = ball.getAttribute('position');
    const p = new THREE.Vector3();
    for (let i = 0; i < place.count; i++) {
      p.fromBufferAttribute(place, i);
      const fluff = 1 + 0.035 * Math.sin(p.x * 9 + p.y * 4) * Math.sin(p.z * 9 - p.y * 5) + 0.03 * Math.sin(p.x * 23) * Math.sin(p.y * 21) * Math.sin(p.z * 22);
      place.setXYZ(i, p.x * fluff, Math.max(-0.1, p.y * 0.66 * fluff), p.z * fluff);
    }
    ball.computeVertexNormals();
    const group = new THREE.Group();
    const fluff = new THREE.Mesh(ball, new THREE.MeshPhysicalMaterial({ color: '#FFB9CF', roughness: 1, sheen: 1, sheenColor: new THREE.Color('#ffffff'), sheenRoughness: 0.4 }));
    const bow = new THREE.Mesh(
      join([
        { shape: new THREE.SphereGeometry(0.2, 16, 12), color: '#7A4BD0', at: at(0, 1.36, 0) },
        { shape: new THREE.TorusGeometry(0.34, 0.11, 10, 24), color: '#7A4BD0', at: at(0.42, 1.42, 0, 0, 0, 0.5, 1.2, 0.8, 1) },
        { shape: new THREE.TorusGeometry(0.34, 0.11, 10, 24), color: '#7A4BD0', at: at(-0.42, 1.42, 0, 0, 0, -0.5, 1.2, 0.8, 1) },
      ]),
      new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.5 }),
    );
    for (const mesh of [fluff, bow]) {
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    }
    group.add(fluff, bow);
    group.position.set(x, 0, z);
    this.group.add(group);
    this.puffs.push({ mesh: group, pressed: 0 });
  }

  /** What stands around the compact, out of reach. */
  private table() {
    const top = this.add(new THREE.CircleGeometry(150, 96), new THREE.MeshStandardMaterial({ map: marble(), roughness: 0.2, metalness: 0.05 }), false);
    top.rotation.x = -Math.PI / 2;
    top.position.y = -2.5;
    const glass = (color: string) => new THREE.MeshPhysicalMaterial({ color, roughness: 0.08, metalness: 0, transparent: true, opacity: 0.72, clearcoat: 1, side: THREE.DoubleSide });
    const gold = new THREE.MeshStandardMaterial({ color: GOLD, metalness: 1, roughness: 0.25 });
    const bottle = (angle: number, far: number, size: number, color: string, outline: [number, number][], stopper: THREE.BufferGeometry) => {
      const [x, z] = [Math.sin(angle) * far, Math.cos(angle) * far];
      const body = this.add(new THREE.LatheGeometry(outline.map(([r, y]) => new THREE.Vector2(r * size, y * size)), 48), glass(color));
      body.position.set(x, -2.5, z);
      const top_ = this.add(stopper.scale(size, size, size), gold);
      top_.position.set(x, -2.5 + outline.at(-1)![1] * size, z);
    };
    bottle(2.45, 47, 9, '#F58CA8', [[0, 0], [1.1, 0], [1.3, 0.3], [1.35, 0.9], [1, 1.5], [0.4, 1.9], [0.34, 2.3]], new THREE.IcosahedronGeometry(0.62, 0).translate(0, 0.5, 0));
    bottle(1.7, 58, 10, '#57C8C0', [[0, 0], [0.9, 0], [0.95, 0.2], [0.95, 2.1], [0.5, 2.35], [0.34, 2.5]], new THREE.CylinderGeometry(0.42, 0.42, 0.9, 32).translate(0, 0.45, 0));
    bottle(-1.35, 50, 9, '#FFC24B', [[0, 0], [0.7, 0], [1.4, 0.7], [1.5, 1.2], [1.1, 1.9], [0.35, 2.2], [0.35, 2.5]], new THREE.SphereGeometry(0.6, 32, 20).translate(0, 0.5, 0));
    bottle(-2.1, 62, 11, '#A98BF0', [[0, 0], [1.2, 0], [0.6, 0.9], [1.1, 1.7], [0.4, 2.5], [0.3, 2.8]], new THREE.OctahedronGeometry(0.7, 0).translate(0, 0.55, 0));
    bottle(0.05, 70, 8, '#FF8E6B', [[0, 0], [1.6, 0], [1.7, 0.4], [1.7, 1], [1.5, 1.2]], new THREE.CylinderGeometry(1.6, 1.6, 0.5, 48).translate(0, 0.2, 0));
    bottle(1.05, 66, 9, '#7FB4F5', [[0, 0], [1, 0], [1.2, 0.8], [0.8, 1.5], [0.4, 1.8], [0.32, 2.1]], new THREE.TorusKnotGeometry(0.35, 0.14, 64, 10).translate(0, 0.55, 0));

    // A string of pearls that somebody has left lying there
    const course = new THREE.CatmullRomCurve3([[30, 8], [37, 0], [33, -13], [42, -22], [36, -34], [22, -40], [6, -44], [-12, -37], [-26, -40]].map(([x, z]) => new THREE.Vector3(x, -1.4, z)));
    const pearls = new THREE.InstancedMesh(new THREE.SphereGeometry(1.15, 24, 16), new THREE.MeshPhysicalMaterial({ color: '#FFF4EA', roughness: 0.25, clearcoat: 1, sheen: 1, sheenColor: new THREE.Color('#F5B8D8') }), 58);
    const place = new THREE.Matrix4();
    for (let i = 0; i < 58; i++) {
      const p = course.getPointAt(i / 57);
      pearls.setMatrixAt(i, place.makeTranslation(p.x, p.y, p.z));
    }
    pearls.castShadow = true;
    this.group.add(pearls);

    // A brush that leans in a jar, and a hairbrush
    const handle = this.add(join([
      { shape: lock([new THREE.Vector3(0, 0, 0), new THREE.Vector3(3, 14, -1), new THREE.Vector3(5, 26, -2)], [0.9, 0.7, 1.1]), color: '#3B2470' },
      { shape: new THREE.SphereGeometry(3.6, 32, 24), color: '#F0567E', at: at(6.4, 32, -2.6, 0, 0, -0.2, 1, 1.7, 1) },
      { shape: new THREE.CylinderGeometry(4.4, 4, 11, 40, 1, true), color: '#FFF4EA', at: at(1, 5, 0) },
    ]), new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.4, side: THREE.DoubleSide }));
    handle.position.set(-46, -2.5, 18);
  }

  private walls() {
    const wall = new THREE.Mesh(new THREE.CylinderGeometry(150, 150, 130, 72, 1, true), new THREE.MeshBasicMaterial({ map: wallpaper(), side: THREE.BackSide, fog: false }));
    wall.position.y = 60;
    this.group.add(wall);
  }
}

function canvas(wide: number, high: number, draw: (c: CanvasRenderingContext2D) => void, isColor = true) {
  const sheet = document.createElement('canvas');
  sheet.width = wide;
  sheet.height = high;
  draw(sheet.getContext('2d')!);
  const texture = new THREE.CanvasTexture(sheet);
  texture.colorSpace = isColor ? THREE.SRGBColorSpace : THREE.NoColorSpace;
  texture.anisotropy = 8;
  return texture;
}

/** Pressed powder with his crest in it. */
function powder() {
  const size = 1024;
  const half = size / 2;
  const crest = (c: CanvasRenderingContext2D, light: string, dark: string, base: string) => {
    c.fillStyle = base;
    c.fillRect(0, 0, size, size);
    c.translate(half, half);
    const ring = (r: number, wide: number, style: string) => {
      c.strokeStyle = style;
      c.lineWidth = wide;
      c.beginPath();
      c.arc(0, 0, r, 0, Math.PI * 2);
      c.stroke();
    };
    // Petals from the middle to the edge
    for (let i = 0; i < 48; i++) {
      c.save();
      c.rotate((i / 48) * Math.PI * 2);
      c.fillStyle = i % 2 ? light : dark;
      c.beginPath();
      c.moveTo(-9, -225);
      c.lineTo(-29, -455);
      c.arc(0, -455, 29, Math.PI, 0);
      c.lineTo(9, -225);
      c.fill();
      c.restore();
    }
    ring(212, 12, light);
    ring(500, 10, light);
    ring(190, 4, dark);
    for (let i = 0; i < 36; i++) {
      c.fillStyle = light;
      c.beginPath();
      c.arc(Math.sin((i / 36) * Math.PI * 2) * 200, Math.cos((i / 36) * Math.PI * 2) * 200, 6, 0, 7);
      c.fill();
    }
  };
  const color = canvas(size, size, (c) => {
    crest(c, '#EBA58D', '#D97F6C', '#E29480');
    for (let i = 0; i < 5200; i++) {
      c.fillStyle = i % 2 ? 'rgba(255,255,255,0.16)' : 'rgba(190,96,96,0.07)';
      c.fillRect((Math.random() - 0.5) * size, (Math.random() - 0.5) * size, 2, 2);
    }
  });
  const bump = canvas(size, size, (c) => crest(c, '#c8c8c8', '#606060', '#8c8c8c'), false);
  return { color, bump };
}

function wallpaper() {
  const texture = canvas(1024, 1024, (c) => {
    const down = c.createLinearGradient(0, 0, 0, 1024);
    down.addColorStop(0, '#8FD3C8');
    down.addColorStop(0.75, '#BDE9DC');
    down.addColorStop(1, '#DDF5E9');
    c.fillStyle = down;
    c.fillRect(0, 0, 1024, 1024);
    for (let x = 0; x < 8; x++) {
      c.fillStyle = 'rgba(255,255,255,0.17)';
      c.fillRect(x * 128, 0, 64, 1024);
      for (let y = 0; y < 8; y++) {
        // A small curl
        c.strokeStyle = 'rgba(38,120,116,0.2)';
        c.lineWidth = 7;
        c.lineCap = 'round';
        c.beginPath();
        for (let a = 0; a < 11; a += 0.3) c.lineTo(x * 128 + 96 + Math.cos(a) * a * 2.4, y * 128 + (x % 2) * 64 + Math.sin(a) * a * 2.4);
        c.stroke();
      }
    }
  });
  texture.wrapS = THREE.RepeatWrapping;
  texture.repeat.set(5, 1);
  return texture;
}

function marble() {
  const texture = canvas(1024, 1024, (c) => {
    c.fillStyle = '#5FB7AC';
    c.fillRect(0, 0, 1024, 1024);
    for (let i = 0; i < 46; i++) {
      c.strokeStyle = i % 3 ? 'rgba(255,255,255,0.13)' : 'rgba(20,84,84,0.12)';
      c.lineWidth = 1 + Math.random() * 9;
      c.beginPath();
      let [x, y] = [Math.random() * 1024, Math.random() * 1024];
      c.moveTo(x, y);
      for (let k = 0; k < 9; k++) c.lineTo((x += 40 + Math.random() * 60), (y += (Math.random() - 0.4) * 110));
      c.stroke();
    }
  });
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.repeat.set(3, 3);
  return texture;
}

/** The room as the mirror shows it: a window and the wall, soft. */
function mirrored() {
  return canvas(512, 512, (c) => {
    const down = c.createLinearGradient(0, 0, 0, 512);
    down.addColorStop(0, '#9CDCD2');
    down.addColorStop(0.7, '#E9F8EE');
    down.addColorStop(1, '#F8D6C4');
    c.fillStyle = down;
    c.fillRect(0, 0, 512, 512);
    c.filter = 'blur(6px)';
    c.fillStyle = '#FFFBEA';
    for (const [x, y] of [[150, 110], [222, 110], [150, 200], [222, 200]]) c.fillRect(x, y, 62, 80);
  });
}
