import * as THREE from 'three';
import { randomFrom } from '../look';

/** Soft noise that repeats every size cells. Returns 0 to 1. */
export function softNoise(seed: number, size = 64) {
  const random = randomFrom(seed);
  const grid = Float32Array.from({ length: size * size }, () => random());
  const at = (i: number, j: number) => grid[(((j % size) + size) % size) * size + (((i % size) + size) % size)];
  return (x: number, y: number) => {
    const i = Math.floor(x);
    const j = Math.floor(y);
    const a = (x - i) * (x - i) * (3 - 2 * (x - i));
    const b = (y - j) * (y - j) * (3 - 2 * (y - j));
    return (at(i, j) * (1 - a) + at(i + 1, j) * a) * (1 - b) + (at(i, j + 1) * (1 - a) + at(i + 1, j + 1) * a) * b;
  };
}

function repeat<T extends THREE.DataTexture | THREE.Data3DTexture>(tile: T): T {
  tile.wrapS = tile.wrapT = THREE.RepeatWrapping;
  tile.magFilter = THREE.LinearFilter;
  tile.minFilter = THREE.LinearMipmapLinearFilter;
  tile.generateMipmaps = true;
  tile.needsUpdate = true;
  return tile;
}

/** A tile for the shaders: broad noise in red, fine noise in green, grain in blue, and broad noise of another place in alpha. */
export function noiseTile(size = 256): THREE.DataTexture {
  const layers = [softNoise(11, 8), softNoise(12, 16), softNoise(13, 32), softNoise(14, 64), softNoise(16, 8), softNoise(17, 16)];
  const random = randomFrom(15);
  const data = new Uint8Array(size * size * 4);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const at = (layer: number, cells: number) => layers[layer]((x / size) * cells, (y / size) * cells);
      const i = (y * size + x) * 4;
      data[i] = 255 * (at(0, 8) * 0.52 + at(1, 16) * 0.3 + at(2, 32) * 0.18);
      data[i + 1] = 255 * (at(2, 32) * 0.55 + at(3, 64) * 0.45);
      data[i + 2] = 255 * random();
      data[i + 3] = 255 * (at(4, 8) * 0.6 + at(5, 16) * 0.4);
    }
  }
  const tile = repeat(new THREE.DataTexture(data, size, size));
  tile.anisotropy = 4;
  return tile;
}

/** The slopes of small waves, in red and green. */
export function waveTile(size = 256): THREE.DataTexture {
  const random = randomFrom(5);
  const waves = Array.from({ length: 46 }, () => {
    const far = 2 + random() ** 1.6 * 26;
    const a = (random() - 0.5) * 2.4 + 0.6;
    const x = Math.round(Math.cos(a) * far);
    const y = Math.round(Math.sin(a) * far);
    return { x, y, high: 1 / (1 + Math.hypot(x, y)) ** 1.05, start: random() * 6.3 };
  });
  const slope = new Float32Array(size * size * 2);
  let most = 0;
  for (let j = 0; j < size; j++) {
    for (let i = 0; i < size; i++) {
      let sx = 0;
      let sy = 0;
      for (const w of waves) {
        const c = Math.cos(((w.x * i + w.y * j) / size) * 2 * Math.PI + w.start) * w.high;
        sx += c * w.x;
        sy += c * w.y;
      }
      const k = (j * size + i) * 2;
      slope[k] = sx;
      slope[k + 1] = sy;
      most = Math.max(most, Math.abs(sx), Math.abs(sy));
    }
  }
  const data = new Uint8Array(size * size * 4);
  for (let k = 0; k < size * size; k++) {
    data[k * 4] = 127.5 + (127 * slope[k * 2]) / most;
    data[k * 4 + 1] = 127.5 + (127 * slope[k * 2 + 1]) / most;
    data[k * 4 + 3] = 255;
  }
  const tile = repeat(new THREE.DataTexture(data, size, size));
  tile.anisotropy = 8;
  return tile;
}

/** Billows for the clouds: round lumps in red and small ones in green. */
export function billows(size = 48): THREE.Data3DTexture {
  const random = randomFrom(31);
  const cells = (n: number) => {
    const dots = Float32Array.from({ length: n * n * n * 3 }, () => random());
    return (x: number, y: number, z: number) => {
      const [px, py, pz] = [x * n, y * n, z * n];
      const [i, j, k] = [Math.floor(px), Math.floor(py), Math.floor(pz)];
      let near = 9;
      for (let c = -1; c <= 1; c++) {
        for (let b = -1; b <= 1; b++) {
          for (let a = -1; a <= 1; a++) {
            const at = ((((k + c + n) % n) * n + ((j + b + n) % n)) * n + ((i + a + n) % n)) * 3;
            const dx = i + a + dots[at] - px;
            const dy = j + b + dots[at + 1] - py;
            const dz = k + c + dots[at + 2] - pz;
            near = Math.min(near, dx * dx + dy * dy + dz * dz);
          }
        }
      }
      return 1 - Math.min(1, Math.sqrt(near));
    };
  };
  const [big, middle, small] = [cells(4), cells(8), cells(14)];
  const data = new Uint8Array(size ** 3 * 4);
  for (let z = 0; z < size; z++) {
    for (let y = 0; y < size; y++) {
      for (let x = 0; x < size; x++) {
        const i = ((z * size + y) * size + x) * 4;
        const [u, v, w] = [x / size, y / size, z / size];
        const m = middle(u, v, w);
        data[i] = 255 * (big(u, v, w) * 0.68 + m * 0.32);
        data[i + 1] = 255 * (m * 0.55 + small(u, v, w) * 0.45);
        data[i + 3] = 255;
      }
    }
  }
  const tile = repeat(new THREE.Data3DTexture(data, size, size, size));
  tile.wrapR = THREE.RepeatWrapping;
  return tile;
}
