// The animals: each is a rubber stamp cut from a few plain shapes, printed in the ink of its team. They face right in a box of 100 by 84,
// with the ground at 78. The order is that of Zoo.Names on the server.

type C = CanvasRenderingContext2D;

export const INK = '#2B1D14';
export const PAPER = '#EAD9B5';
export const CARD = '#FFF7E3';
export const TEAM_INKS = ['#E2452B', '#E0A21B', '#2D4B9A', '#2F8F5B'];
/** The colour of words on each team's ink. */
export const TEAM_WORDS = ['#FFF7E3', '#2B1D14', '#FFF7E3', '#FFF7E3'];

export const BOX_W = 100;
export const BOX_H = 84;

const oval = (c: C, x: number, y: number, rx: number, ry: number, turn = 0) => {
  c.beginPath();
  c.ellipse(x, y, rx, ry, turn, 0, Math.PI * 2);
  c.fill();
};

const shape = (c: C, points: number[]) => {
  c.beginPath();
  c.moveTo(points[0], points[1]);
  for (let i = 2; i < points.length; i += 2) c.lineTo(points[i], points[i + 1]);
  c.closePath();
  c.fill();
};

const line = (c: C, width: number, points: number[]) => {
  c.lineWidth = width;
  c.lineCap = 'round';
  c.lineJoin = 'round';
  c.beginPath();
  c.moveTo(points[0], points[1]);
  for (let i = 2; i + 3 < points.length; i += 4) c.quadraticCurveTo(points[i], points[i + 1], points[i + 2], points[i + 3]);
  c.stroke();
};

/** A leg that swings from the hip. */
const leg = (c: C, x: number, top: number, long: number, wide: number, swing: number) => {
  c.save();
  c.translate(x, top);
  c.rotate(swing);
  c.beginPath();
  c.roundRect(-wide / 2, -2, wide, long + 2, wide / 2);
  c.fill();
  c.restore();
};

/** Four legs: the two of each pair swing against each other. */
const legs = (c: C, xs: number[], top: number, wide: number, stride: number) => {
  const long = 78 - top;
  xs.forEach((x, i) => leg(c, x, top, long, wide, stride * (i % 2 === 0 ? 1 : -1) * (i < 2 ? 1 : -1)));
};

/** Cuts into the ink, so that the paper shows: eyes, stripes and spots. */
const cut = (c: C, draw: () => void) => {
  c.save();
  c.globalCompositeOperation = 'destination-out';
  c.fillStyle = '#000';
  c.strokeStyle = '#000';
  draw();
  c.restore();
};

const eye = (c: C, x: number, y: number) => cut(c, () => oval(c, x, y, 1.7, 1.7));

type Draw = (c: C, stride: number) => void;

const bison: Draw = (c, s) => {
  legs(c, [30, 39, 62, 70], 52, 7, s);
  oval(c, 45, 44, 30, 17);
  oval(c, 60, 32, 19, 17);
  oval(c, 82, 46, 11, 13);
  shape(c, [78, 56, 88, 55, 84, 68]);
  line(c, 3.2, [82, 34, 88, 28, 90, 34]);
  line(c, 3, [16, 40, 10, 44, 10, 56]);
  oval(c, 10, 58, 3, 4);
  eye(c, 86, 43);
};

const zebra: Draw = (c, s) => {
  legs(c, [30, 37, 60, 67], 46, 5, s);
  oval(c, 48, 40, 25, 12);
  shape(c, [60, 34, 71, 12, 81, 16, 73, 44]);
  oval(c, 83, 17, 10, 6, 0.35);
  shape(c, [70, 12, 73, 2, 77, 11]);
  line(c, 4, [60, 30, 62, 18, 70, 8]);
  line(c, 3, [23, 38, 15, 42, 14, 54]);
  cut(c, () => {
    for (let x = 30; x <= 62; x += 8) line(c, 2.6, [x, 27, x + 2, 40, x + 4, 53]);
    line(c, 2.4, [64, 36, 68, 30, 74, 28]);
    line(c, 2.4, [67, 26, 71, 22, 77, 21]);
  });
  eye(c, 84, 15);
};

const giraffe: Draw = (c, s) => {
  legs(c, [32, 38, 54, 60], 50, 4.5, s);
  oval(c, 46, 47, 20, 10);
  shape(c, [55, 44, 69, 9, 77, 12, 66, 52]);
  oval(c, 79, 10, 9, 5, 0.25);
  line(c, 2.4, [72, 7, 71, 4, 71, 1]);
  line(c, 2.4, [76, 6, 76, 3, 77, 1]);
  line(c, 2.6, [27, 45, 21, 50, 21, 60]);
  oval(c, 21, 62, 2.4, 3.4);
  cut(c, () => {
    [34, 45, 43, 50, 52, 44, 58, 50, 40, 43, 62, 38, 65, 28, 69, 19, 61, 45].forEach((_, i, all) => {
      if (i % 2 === 0) oval(c, all[i], all[i + 1], 2.5, 2.2);
    });
  });
  eye(c, 80, 8.5);
};

const rhino: Draw = (c, s) => {
  legs(c, [28, 38, 60, 69], 52, 8, s * 0.8);
  oval(c, 46, 43, 30, 16);
  oval(c, 80, 47, 13, 10);
  shape(c, [86, 42, 96, 24, 93, 48]);
  shape(c, [81, 40, 86, 30, 88, 41]);
  shape(c, [68, 36, 70, 25, 77, 35]);
  line(c, 2.8, [16, 40, 11, 43, 11, 52]);
  cut(c, () => {
    line(c, 1.8, [58, 28, 64, 42, 58, 58]);
    line(c, 1.8, [32, 30, 27, 42, 31, 56]);
  });
  eye(c, 82, 44);
};

const elephant: Draw = (c, s) => {
  legs(c, [26, 37, 54, 64], 50, 9, s * 0.7);
  oval(c, 44, 39, 28, 20);
  oval(c, 72, 34, 14, 15);
  c.strokeStyle = c.fillStyle;
  line(c, 7.5, [82, 38, 92, 44, 88, 60]);
  line(c, 6, [88, 60, 86, 68, 91, 70]);
  line(c, 2.6, [16, 36, 12, 40, 12, 52]);
  cut(c, () => {
    line(c, 2.2, [64, 22, 54, 34, 66, 48]);
    line(c, 2.6, [78, 46, 83, 50, 88, 49]);
  });
  eye(c, 77, 30);
};

const ostrich: Draw = (c, s) => {
  leg(c, 42, 44, 34, 3.2, s);
  leg(c, 47, 44, 34, 3.2, -s);
  oval(c, 42, 36, 17, 11);
  oval(c, 24, 31, 10, 7, -0.4);
  c.strokeStyle = c.fillStyle;
  line(c, 4.2, [55, 32, 64, 26, 62, 9]);
  oval(c, 64, 7, 5.5, 4.5);
  shape(c, [68, 5, 77, 8, 68, 10]);
  cut(c, () => line(c, 1.8, [32, 34, 42, 42, 52, 34]));
  eye(c, 65, 6);
};

const gazelle: Draw = (c, s) => {
  legs(c, [32, 37, 58, 63], 44, 3.6, s * 1.2);
  oval(c, 46, 40, 22, 9);
  shape(c, [61, 36, 70, 20, 77, 23, 70, 44]);
  oval(c, 79, 21, 8, 5, 0.3);
  c.strokeStyle = c.fillStyle;
  line(c, 2.4, [74, 17, 66, 12, 66, 2]);
  line(c, 2.4, [77, 17, 72, 10, 73, 1]);
  shape(c, [69, 18, 66, 12, 72, 16]);
  line(c, 3, [25, 37, 21, 38, 20, 43]);
  cut(c, () => line(c, 2, [30, 43, 46, 46, 62, 42]));
  eye(c, 80, 19.5);
};

const warthog: Draw = (c, s) => {
  legs(c, [30, 38, 58, 66], 54, 6, s);
  oval(c, 46, 46, 26, 14);
  oval(c, 76, 50, 14, 10);
  oval(c, 88, 54, 7, 5);
  for (let x = 32; x <= 60; x += 7) shape(c, [x, 36, x + 3, 25, x + 7, 35]);
  shape(c, [67, 42, 69, 32, 75, 41]);
  c.strokeStyle = c.fillStyle;
  line(c, 2.6, [21, 42, 15, 36, 14, 24]);
  oval(c, 14, 22, 3, 3.6);
  cut(c, () => {
    line(c, 2.4, [83, 58, 86, 54, 87, 47]);
    oval(c, 92, 53, 1.1, 1.4);
  });
  eye(c, 78, 46);
};

const DRAWS: Draw[] = [bison, zebra, giraffe, rhino, elephant, ostrich, gazelle, warthog];

/** How many pictures a running animal has. */
export const FRAMES = 4;

const STRIDES = [0.42, 0.12, -0.42, -0.12];

function mulberry(seed: number) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Prints one animal: the shape in ink, and then the small gaps that a rubber stamp leaves where it did not touch the paper. */
function print(species: number, ink: string, frame: number, scale: number): HTMLCanvasElement {
  const canvas = document.createElement('canvas');
  canvas.width = Math.ceil(BOX_W * scale);
  canvas.height = Math.ceil(BOX_H * scale);
  const c = canvas.getContext('2d')!;
  c.scale(scale, scale);
  c.fillStyle = ink;
  c.strokeStyle = ink;
  DRAWS[species % DRAWS.length](c, frame < 0 ? 0 : STRIDES[frame % FRAMES]);
  const roll = mulberry(species * 31 + 7);
  c.globalCompositeOperation = 'destination-out';
  for (let i = 0; i < 46; i++) {
    c.globalAlpha = 0.35 + 0.65 * roll();
    c.beginPath();
    c.arc(roll() * BOX_W, roll() * BOX_H, 0.35 + roll() * 0.95, 0, Math.PI * 2);
    c.fill();
  }
  return canvas;
}

const SIZES = [0.3, 0.48, 0.8, 1.4, 2.6];
const printed = new Map<string, HTMLCanvasElement>();

/**
 * A printed animal, at the smallest of a few sizes that is at least as large as asked for.
 * @param frame The picture of the run, or -1 for standing.
 * @param scale Screen pixels for each unit of the animal's box.
 */
export function stampOf(species: number, ink: string, frame: number, scale: number): HTMLCanvasElement {
  const size = SIZES.find((s) => s >= scale) ?? SIZES[SIZES.length - 1];
  const key = `${species}/${ink}/${frame}/${size}`;
  let stamp = printed.get(key);
  if (!stamp) printed.set(key, (stamp = print(species, ink, frame, size)));
  return stamp;
}

/** An animal as a picture for a page that is not a canvas. */
export const stampUrl = (species: number, ink: string) => print(species, ink, -1, 3).toDataURL();
