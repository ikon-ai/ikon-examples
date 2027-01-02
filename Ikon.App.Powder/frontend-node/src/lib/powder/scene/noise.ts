import * as THREE from 'three';
import { randomFrom } from '../rules/slope';

/** A tile of soft noise: height in blue, its slopes in red and green, a second noise in alpha. */
export function noiseTile(size = 256): THREE.DataTexture {
  const layer = (seed: number, first: number, octaves: number) => {
    const out = new Float32Array(size * size);
    let loud = 1;
    let total = 0;
    for (let o = 0; o < octaves; o++) {
      const cells = first << o;
      const random = randomFrom(seed + o * 101);
      const grid = Float32Array.from({ length: cells * cells }, () => random());
      const at = (x: number, y: number) => grid[(y % cells) * cells + (x % cells)];
      for (let y = 0; y < size; y++) {
        for (let x = 0; x < size; x++) {
          const u = (x / size) * cells;
          const v = (y / size) * cells;
          const i = Math.floor(u);
          const j = Math.floor(v);
          const a = (u - i) * (u - i) * (3 - 2 * (u - i));
          const b = (v - j) * (v - j) * (3 - 2 * (v - j));
          out[y * size + x] += loud * ((at(i, j) * (1 - a) + at(i + 1, j) * a) * (1 - b) + (at(i, j + 1) * (1 - a) + at(i + 1, j + 1) * a) * b);
        }
      }
      total += loud;
      loud *= 0.5;
    }
    return out.map((v) => v / total);
  };
  const a = layer(3, 4, 5);
  const b = layer(77, 8, 4);
  const data = new Uint8Array(size * size * 4);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const i = y * size + x;
      const right = a[y * size + ((x + 1) % size)];
      const down = a[((y + 1) % size) * size + x];
      data[i * 4] = Math.max(0, Math.min(255, 128 + (right - a[i]) * 2600));
      data[i * 4 + 1] = Math.max(0, Math.min(255, 128 + (down - a[i]) * 2600));
      data[i * 4 + 2] = a[i] * 255;
      data[i * 4 + 3] = b[i] * 255;
    }
  }
  const tile = new THREE.DataTexture(data, size, size);
  tile.wrapS = tile.wrapT = THREE.RepeatWrapping;
  tile.magFilter = THREE.LinearFilter;
  tile.minFilter = THREE.LinearMipmapLinearFilter;
  tile.generateMipmaps = true;
  tile.anisotropy = 4;
  tile.needsUpdate = true;
  return tile;
}
