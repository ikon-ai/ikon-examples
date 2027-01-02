import * as THREE from 'three';
import { ball, box, felt, mesh, metal, pipe, rod, shiny, turned } from './felt';

/** How the hands play it. */
type Way = 'drums' | 'pluck' | 'strum' | 'keys' | 'mallets' | 'blow';

export interface Instrument {
  group: THREE.Group;
  way: Way;
  /** Where the left and the right hand are when nothing is played, seen from the player. */
  hands: [THREE.Vector3, THREE.Vector3];
  /** Moves with the player's head, as everything that is held to the mouth. */
  isAtMouth: boolean;
  /** Where each of the drums is hit, by its number in Drum. */
  spots?: Record<number, THREE.Vector3>;
  /** Parts that shake when they are hit, by the same number. */
  shaking?: Record<number, THREE.Object3D>;
}

const v = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);
const BRASS = '#F2B23A';
const CREAM = '#FFF3DA';
const DARK = '#1D1A24';

const makers: Record<string, () => Instrument> = {
  kit: drums,
  bass: () => doubleBass(),
  deep: () => stringed('#2FB6A8', '#F9E3B4', 1.18, 0.4),
  guitar: () => stringed('#C9702B', '#3A1D12', 1, 0.62),
  banjo: () => stringed('#E8D3A0', '#6E3B1C', 0.92, 0.42),
  piano: () => keys('#F7E9CC', false),
  epiano: () => keys('#D8452F', true),
  bells: () => keys('#7FC9C0', true),
  vibes: () => bars('#CFD8E6', true),
  marimba: () => bars('#A9501F', false),
  kalimba: () => bars('#D99A4E', true),
  trumpet,
  sax: saxophone,
  clarinet: () => reed(DARK, true),
  flute: () => reed('#DDE4EE', false),
};

export const makeInstrument = (sound: string): Instrument => (makers[sound] ?? makers.guitar)();

function group(...parts: THREE.Object3D[]) {
  const g = new THREE.Group();
  g.add(...parts);
  return g;
}

function drum(r: number, tall: number, color: string) {
  const shell = mesh(rod(r, tall), shiny(color));
  const skin = mesh(rod(r * 0.97, 0.02), felt(CREAM), 0, tall / 2 + 0.005);
  const hoops = [-1, 1].map((s) => {
    const hoop = mesh(new THREE.TorusGeometry(r, 0.022, 8, 40), metal(BRASS), 0, (s * tall) / 2);
    hoop.rotation.x = Math.PI / 2;
    return hoop;
  });
  return group(shell, skin, ...hoops);
}

function cymbal(r: number) {
  const plate = mesh(turned([[0, 0.05], [r * 0.18, 0.045], [r * 0.3, 0.015], [r, -0.03]]), metal('#F7C95C', 0.3));
  (plate.material as THREE.MeshStandardMaterial).side = THREE.DoubleSide;
  return group(plate);
}

function stand(top: THREE.Vector3) {
  return mesh(rod(0.018, top.y), metal('#B9A98C', 0.4), top.x, top.y / 2, top.z);
}

function drums(): Instrument {
  const kick = drum(0.5, 0.42, '#F7E9CC');
  kick.rotation.x = Math.PI / 2;
  kick.position.set(0, 0.5, 0.98);
  // The big drum looks at the people, so its front carries the band's sign
  const sign = mesh(new THREE.TorusGeometry(0.2, 0.04, 10, 40, Math.PI * 1.35), felt('#E8432D'), 0, 0.5, 1.2);
  sign.rotation.z = -Math.PI * 1.2;
  const dot = mesh(ball(0.055), felt('#E8432D'), 0, 0.5, 1.2);
  const snare = drum(0.25, 0.16, '#F05C9A');
  snare.position.set(-0.5, 0.78, 0.68);
  const tom = drum(0.22, 0.22, '#F7E9CC');
  tom.position.set(0.4, 0.86, 0.94);
  tom.rotation.set(0.35, 0, -0.12);
  const floor = drum(0.29, 0.36, '#F7E9CC');
  floor.position.set(0.72, 0.6, 0.62);
  const [hatAt, rideAt] = [v(-0.86, 1.08, 0.7), v(0.84, 1.36, 0.72)];
  const hat = cymbal(0.26);
  hat.position.copy(hatAt);
  const ride = cymbal(0.36);
  ride.position.copy(rideAt);
  ride.rotation.set(0.28, 0, 0.16);
  const g = group(kick, sign, dot, snare, tom, floor, hat, ride, stand(hatAt), stand(rideAt));
  const [onSnare, onHat, onRide, onTom, onFloor, onKick] = [v(-0.46, 0.9, 0.7), v(-0.8, 1.12, 0.74), v(0.76, 1.38, 0.76), v(0.38, 1.02, 0.92), v(0.68, 0.82, 0.64), v(0, 0.9, 0.9)];
  // Kick, snare, ghost, rim, three hats, pedal, ride, crash, two toms, and what is shaken or clapped
  const places = [onKick, onSnare, onSnare, onSnare, onHat, onHat, onHat, onHat, onRide, onRide, onTom, onFloor, onHat, onHat, onSnare, onTom, onTom, onHat, onHat, onKick, onSnare];
  const things = [kick, snare, snare, snare, hat, hat, hat, hat, ride, ride, tom, floor, hat, hat, snare, tom, tom, hat, hat, kick, snare];
  return { group: g, way: 'drums', hands: [v(-0.46, 1.04, 0.7), v(0.46, 1.06, 0.7)], isAtMouth: false, spots: { ...places }, shaking: { ...things } };
}

function fiddleShape(w: number, h: number, waist: number) {
  const s = new THREE.Shape();
  s.moveTo(0, -h);
  s.bezierCurveTo(w * 1.25, -h, w * 1.25, -h * 0.25, w * waist, 0);
  s.bezierCurveTo(w * 0.95, h * 0.3, w * 0.9, h * 0.8, 0, h * 0.86);
  s.bezierCurveTo(-w * 0.9, h * 0.8, -w * 0.95, h * 0.3, -w * waist, 0);
  s.bezierCurveTo(-w * 1.25, -h * 0.25, -w * 1.25, -h, 0, -h);
  return s;
}

const board = (shape: THREE.Shape, depth: number, round: number) => new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: true, bevelSize: round, bevelThickness: round, bevelSegments: 5, curveSegments: 20 });

function doubleBass(): Instrument {
  const body = mesh(board(fiddleShape(0.42, 0.62, 0.62), 0.2, 0.05), shiny('#A8471C'), 0, 0.82, -0.1);
  const neck = mesh(box(0.09, 1.25, 0.07), shiny('#2B1712'), 0, 1.72, 0.12);
  const bridge = mesh(box(0.24, 0.08, 0.08), shiny('#F0D9A8'), 0, 0.72, 0.2);
  const scroll = mesh(new THREE.TorusGeometry(0.07, 0.04, 10, 20), shiny('#A8471C'), 0, 2.4, 0.1);
  scroll.rotation.y = Math.PI / 2;
  const strings = [-0.03, -0.01, 0.01, 0.03].map((x) => mesh(rod(0.005, 1.75), metal('#F4ECD8', 0.4), x, 1.5, 0.19));
  const spike = mesh(rod(0.016, 0.24), metal('#C9C2B4'), 0, 0.12, 0);
  const holes = [-1, 1].map((s) => {
    const hole = mesh(pipe([[s * 0.2, 0.62, 0.17], [s * 0.15, 0.74, 0.17], [s * 0.19, 0.86, 0.17]], 0.014), felt('#2B1008'));
    return hole;
  });
  const g = group(body, neck, bridge, scroll, spike, ...strings, ...holes);
  g.position.set(0.56, 0, 0.5);
  g.rotation.set(0, -0.3, -0.1);
  return { group: g, way: 'pluck', hands: [v(0.72, 1.62, 0.7), v(0.5, 1.0, 0.86)], isAtMouth: false };
}

function stringed(color: string, neckColor: string, long: number, wide: number): Instrument {
  const body = mesh(board(fiddleShape(wide * 0.62, 0.36, 0.68), 0.1, 0.03), shiny(color), 0, 0, -0.06);
  const hole = mesh(rod(0.095, 0.012), felt('#1E0F0A'), 0, 0.02, 0.075);
  hole.rotation.x = Math.PI / 2;
  const ring = mesh(new THREE.TorusGeometry(0.105, 0.012, 8, 32), shiny(CREAM), 0, 0.02, 0.078);
  const neck = mesh(box(0.075, long * 0.8, 0.05), shiny(neckColor), 0, 0.25 + long * 0.4, 0.06);
  const head = mesh(box(0.12, 0.2, 0.05), shiny(color), 0, 0.3 + long * 0.85, 0.05);
  const pegs = [-1, 1].flatMap((s) => [0, 1].map((k) => mesh(ball(0.025), metal(BRASS), s * 0.08, 0.26 + long * 0.85 + k * 0.08, 0.05)));
  const bridge = mesh(box(0.2, 0.03, 0.03), shiny('#2B1712'), 0, -0.2, 0.08);
  const strings = [-0.024, -0.008, 0.008, 0.024].map((x) => mesh(rod(0.0035, 0.45 + long * 0.8), metal('#FFF6E0', 0.4), x, 0.03 + long * 0.4, 0.095));
  const g = group(body, hole, ring, neck, head, bridge, ...pegs, ...strings);
  g.position.set(-0.08, 0.72, 0.76);
  g.rotation.set(-0.12, 0, -1.12);
  return { group: g, way: 'strum', hands: [v(0.52, 1.02, 0.86), v(-0.12, 0.74, 0.96)], isAtMouth: false };
}

function keys(color: string, isSmall: boolean): Instrument {
  const wide = isSmall ? 1.2 : 1.5;
  const body = mesh(box(wide, isSmall ? 0.12 : 0.2, 0.42), shiny(color), 0, isSmall ? 0.79 : 0.76, 0.86);
  const white = mesh(box(wide * 0.92, 0.04, 0.24), shiny('#FFF8E8', 0.35), 0, 0.88, 0.8);
  const count = isSmall ? 14 : 18;
  const parts: THREE.Object3D[] = [];
  for (let i = 0; i < count; i++) {
    const x = (i / (count - 1) - 0.5) * wide * 0.88;
    if (i % 7 !== 2 && i % 7 !== 6) parts.push(mesh(box(0.034, 0.05, 0.14), shiny('#1D1A24'), x, 0.915, 0.85));
  }
  const back = mesh(box(wide, 0.05, 0.08), shiny(color), 0, 0.88, 1.04);
  const legs = [-1, 1].map((s) => mesh(rod(0.035, 0.7), shiny('#3A2A24'), s * wide * 0.42, 0.35, 0.9));
  // The keys lean towards the people, who would see only its back otherwise
  const top = group(body, white, back, ...parts);
  top.rotation.x = 0.42;
  top.position.set(0, 0.3, -0.3);
  return { group: group(top, ...legs), way: 'keys', hands: [v(-0.26, 1.0, 0.76), v(0.26, 1.0, 0.76)], isAtMouth: false };
}

function bars(color: string, isMetal: boolean): Instrument {
  const parts: THREE.Object3D[] = [];
  const count = 11;
  const metalOrWood = isMetal ? metal(color, 0.32) : shiny(color);
  for (let i = 0; i < count; i++) {
    const x = (i / (count - 1) - 0.5) * 1.42;
    const deep = 0.46 - i * 0.02;
    parts.push(mesh(box(0.1, 0.035, deep), metalOrWood, x, 0.9, 0.86));
    const long = 0.46 - i * 0.028;
    parts.push(mesh(rod(0.042, long), metal(BRASS, 0.34), x, 0.86 - long / 2, 0.86));
  }
  const rails = [-1, 1].map((s) => mesh(box(1.6, 0.04, 0.035), shiny('#5A2D18'), 0, 0.87, 0.86 + s * 0.15));
  const legs = [-1, 1].map((s) => mesh(rod(0.03, 0.86), shiny('#5A2D18'), s * 0.76, 0.43, 0.86));
  return { group: group(...parts, ...rails, ...legs), way: 'mallets', hands: [v(-0.24, 1.14, 0.72), v(0.24, 1.14, 0.72)], isAtMouth: false };
}

const bell = (r: number, long: number, color: string) => {
  const horn = mesh(turned([[0.03, 0], [0.036, long * 0.45], [0.06, long * 0.75], [r * 0.6, long * 0.94], [r, long]]), metal(color));
  (horn.material as THREE.MeshStandardMaterial).side = THREE.DoubleSide;
  return horn;
};

// What is blown points forward from the mouth, which is at 0
function trumpet(): Instrument {
  const pipeOut = mesh(rod(0.022, 0.5), metal(BRASS), 0, 0, 0.27);
  pipeOut.rotation.x = Math.PI / 2;
  const front = bell(0.2, 0.46, BRASS);
  front.rotation.x = Math.PI / 2;
  front.position.z = 0.46;
  const loop = mesh(new THREE.TorusGeometry(0.075, 0.02, 10, 30), metal(BRASS), 0, -0.075, 0.34);
  loop.rotation.y = Math.PI / 2;
  loop.scale.set(1.9, 1, 1);
  const valves = [0, 1, 2].map((i) => group(mesh(rod(0.026, 0.16), metal(BRASS), 0, -0.05, 0.27 + i * 0.065), mesh(ball(0.026), shiny(CREAM), 0, 0.055, 0.27 + i * 0.065)));
  const g = group(pipeOut, front, loop, ...valves, mesh(ball(0.04), metal('#D8DCE4'), 0, 0, 0.02));
  // Held a little to the side, so that the bell does not hide the face
  const turn = new THREE.Euler(0.12, 0.72, 0);
  g.rotation.copy(turn);
  return { group: g, way: 'blow', hands: [v(0.08, -0.12, 0.34).applyEuler(turn), v(-0.09, -0.02, 0.36).applyEuler(turn)], isAtMouth: true };
}

function saxophone(): Instrument {
  const tube = mesh(pipe([[0, 0, 0], [0, 0.02, 0.14], [0, -0.06, 0.24], [0, -0.4, 0.24], [0, -0.68, 0.28], [0, -0.74, 0.4], [0, -0.62, 0.5]], 0.045), metal(BRASS));
  const front = bell(0.19, 0.42, BRASS);
  front.position.set(0, -0.68, 0.49);
  front.rotation.x = 0.28;
  const buttons = [0, 1, 2, 3, 4].map((i) => mesh(ball(0.03), shiny(CREAM), 0.04, -0.16 - i * 0.09, 0.28));
  const g = group(tube, front, ...buttons, mesh(rod(0.024, 0.1), shiny(DARK), 0, 0.01, 0.03));
  return { group: g, way: 'blow', hands: [v(0.07, -0.2, 0.3), v(-0.07, -0.46, 0.32)], isAtMouth: true };
}

function reed(color: string, isDark: boolean): Instrument {
  const long = isDark ? 0.86 : 0.8;
  const tube = mesh(rod(0.034, long), isDark ? shiny(color) : metal(color), 0, -long / 2, 0);
  const parts: THREE.Object3D[] = [tube];
  for (let i = 0; i < 6; i++) parts.push(mesh(ball(0.02), metal(isDark ? '#E6E9F0' : BRASS), 0, -0.2 - i * 0.09, 0.036));
  if (isDark) {
    const end = bell(0.09, 0.16, '#3A3548');
    end.rotation.x = Math.PI;
    end.position.y = -long + 0.02;
    parts.push(end, ...[-0.14, -0.48].map((y) => mesh(rod(0.038, 0.03), metal('#E6E9F0'), 0, y)));
  }
  const g = group(...parts);
  g.rotation.x = isDark ? -0.85 : -0.5;
  const at = (down: number, side: number) => v(side, -down * Math.cos(isDark ? 0.85 : 0.5), down * Math.sin(isDark ? 0.85 : 0.5) + 0.04);
  if (!isDark) g.rotation.set(0, 0, 1.32);
  return { group: g, way: 'blow', hands: isDark ? [at(0.3, 0.05), at(0.56, -0.05)] : [v(0.3, -0.05, 0.05), v(0.58, -0.12, 0.05)], isAtMouth: true };
}
