import * as THREE from 'three';

const canvasOf = (width: number, height: number) => {
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  return canvas.getContext('2d')!;
};

/** The light that falls through a window with a plant in front of it. */
function windowLight() {
  const g = canvasOf(1024, 1024);
  g.fillStyle = '#5c5570';
  g.fillRect(0, 0, 1024, 1024);
  g.filter = 'blur(5px)';
  g.fillStyle = '#fff';
  for (let row = 0; row < 4; row++) for (let col = 0; col < 4; col++) g.fillRect(150 + col * 186 + (col > 1 ? 26 : 0), 110 + row * 206, 172, 192);
  g.filter = 'blur(7px)';
  g.fillStyle = 'rgba(78, 72, 104, 0.9)';
  let seed = 7;
  const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
  for (const [x, y, turn, count] of [[250, 960, -1.1, 13], [900, 330, 2.6, 12], [330, 60, 1.2, 8]] as const) {
    g.save();
    g.translate(x, y);
    g.rotate(turn);
    for (let i = 0; i < count; i++) {
      const side = i % 2 ? 1 : -1;
      g.save();
      g.translate(34 + i * 26, 0);
      g.rotate(side * (0.75 + random() * 0.3));
      g.beginPath();
      g.ellipse(40 + random() * 8, 0, 40 - i, 13, 0, 0, Math.PI * 2);
      g.fill();
      g.restore();
    }
    g.fillRect(0, -3, count * 27, 6);
    g.restore();
  }
  const texture = new THREE.CanvasTexture(g.canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}

function tableTexture() {
  const g = canvasOf(512, 512);
  g.fillStyle = '#fff';
  g.fillRect(0, 0, 512, 512);
  for (let i = 0; i < 9000; i++) {
    g.fillStyle = Math.random() < 0.5 ? 'rgba(60, 30, 120, 0.05)' : 'rgba(255, 255, 255, 0.35)';
    g.fillRect(Math.random() * 512, Math.random() * 512, 1.3, 1.3);
  }
  const texture = new THREE.CanvasTexture(g.canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.repeat.set(16, 16);
  return texture;
}

/** What foil and pens reflect: a pale room with a bright window and a lamp. */
export function room(renderer: THREE.WebGLRenderer) {
  const scene = new THREE.Scene();
  scene.background = new THREE.Color('#7a6fae');
  const panel = (color: string, power: number, x: number, y: number, z: number, w: number, h: number) => {
    const mesh = new THREE.Mesh(new THREE.PlaneGeometry(w, h), new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(power), side: THREE.DoubleSide }));
    mesh.position.set(x, y, z);
    mesh.lookAt(0, 0, 0);
    scene.add(mesh);
  };
  panel('#fff4dd', 9, -4, 5, -5, 3, 4);
  panel('#fff4dd', 7, -0.5, 6, -5, 2.4, 3.6);
  panel('#ffd9b0', 4, 6, 4, 1, 2, 5);
  panel('#f3ecff', 2.4, 0, 7, 4, 8, 3);
  panel('#2b1b66', 1, 0, -4, 0, 14, 14);
  const maker = new THREE.PMREMGenerator(renderer);
  const map = maker.fromScene(scene, 0.03).texture;
  maker.dispose();
  return map;
}

/** Something that lies about: two pens and a ribbon. */
function things() {
  const group = new THREE.Group();
  const pen = (body: string, metal: string, roughness: number) => {
    const part = (from: number, to: number, r0: number, r1: number, color: string, isMetal: boolean) => {
      const mesh = new THREE.Mesh(new THREE.CylinderGeometry(r1, r0, to - from, 28), new THREE.MeshStandardMaterial({ color, metalness: isMetal ? 1 : 0, roughness: isMetal ? 0.22 : roughness }));
      mesh.position.y = (from + to) / 2;
      mesh.castShadow = true;
      return mesh;
    };
    const g = new THREE.Group();
    g.add(part(0, 0.05, 0.004, 0.013, metal, true), part(0.05, 0.16, 0.02, 0.031, body, false), part(0.16, 0.175, 0.033, 0.033, metal, true), part(0.175, 0.72, 0.032, 0.034, body, false), part(0.72, 0.74, 0.035, 0.035, metal, true), part(0.74, 0.92, 0.033, 0.026, body, false));
    const clip = new THREE.Mesh(new THREE.BoxGeometry(0.012, 0.21, 0.01), new THREE.MeshStandardMaterial({ color: metal, metalness: 1, roughness: 0.22 }));
    clip.position.set(0, 0.83, 0.038);
    g.add(clip);
    return g;
  };
  const place = (p: THREE.Group, x: number, z: number, turn: number) => {
    const holder = new THREE.Group();
    p.rotation.x = Math.PI / 2;
    holder.add(p);
    holder.position.set(x, 0.034, z);
    holder.rotation.y = turn;
    group.add(holder);
  };
  place(pen('#2B1B66', '#F2C35A', 0.25), 1.28, -0.5, 0.35);
  place(pen('#E8552D', '#F3EFE6', 0.45), 1.52, -0.32, 0.2);
  return group;
}

/** The table by the window. */
export class Table {
  readonly group = new THREE.Group();
  readonly sun: THREE.SpotLight;
  private readonly sky: THREE.HemisphereLight;
  private readonly things = things();

  constructor(isLight: boolean) {
    const top = new THREE.Mesh(new THREE.PlaneGeometry(26, 26), new THREE.MeshStandardMaterial({ color: '#B5A6DC', map: tableTexture(), roughness: 0.78 }));
    top.rotation.x = -Math.PI / 2;
    top.receiveShadow = true;

    this.sun = new THREE.SpotLight('#FFE7C4', 150, 0, 0.5, 0.35, 2);
    this.sun.position.set(-3.1, 6.2, -3.4);
    this.sun.target.position.set(0.1, 0, 0);
    this.sun.map = windowLight();
    this.sun.castShadow = true;
    this.sun.shadow.mapSize.setScalar(isLight ? 1024 : 2048);
    this.sun.shadow.camera.near = 2;
    this.sun.shadow.camera.far = 14;
    this.sun.shadow.bias = -0.0004;
    this.sun.shadow.normalBias = 0.012;
    this.sun.shadow.radius = 5;

    this.sky = new THREE.HemisphereLight('#F6F0FF', '#A58BE0', 1.5);
    const front = new THREE.DirectionalLight('#FFF3E4', 0.5);
    front.position.set(1.5, 5, 4);
    this.group.add(top, this.sun, this.sun.target, this.sky, front, this.things);
  }

  /** The leaves outside move a little. */
  update(time: number) {
    this.sun.target.position.x = 0.1 + Math.sin(time * 0.31) * 0.035;
    this.sun.target.position.z = Math.sin(time * 0.23 + 1) * 0.03;
  }

  /** The room gets a little darker while the card sings. */
  dim(amount: number) {
    this.sun.intensity = 150 * (1 - amount * 0.45);
    this.sky.intensity = 1.5 * (1 - amount * 0.12);
  }

  /** The pens make room when the card is open. */
  tidy(openness: number, isNarrow: boolean, isPanelRight: boolean) {
    // They lie on the side where no panel covers them
    this.things.position.x = isPanelRight ? -2.42 - openness * 0.5 : openness * 0.35;
    this.things.visible = !isNarrow || openness < 0.5;
  }
}
