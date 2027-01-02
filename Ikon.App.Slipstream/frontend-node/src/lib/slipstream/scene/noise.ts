import * as THREE from 'three';
import { randomFrom } from '../track';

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

/** A tile for the shaders: broad noise in red, fine noise in green, and grain in blue. */
export function noiseTile(size = 256): THREE.DataTexture {
  const layers = [softNoise(11, 8), softNoise(12, 16), softNoise(13, 32), softNoise(14, 64)];
  const random = randomFrom(15);
  const data = new Uint8Array(size * size * 4);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const at = (layer: number, cells: number) => layers[layer]((x / size) * cells, (y / size) * cells);
      const i = (y * size + x) * 4;
      data[i] = 255 * (at(0, 8) * 0.5 + at(1, 16) * 0.28 + at(2, 32) * 0.22);
      data[i + 1] = 255 * (at(2, 32) * 0.55 + at(3, 64) * 0.45);
      data[i + 2] = 255 * random();
      data[i + 3] = 255;
    }
  }
  const tile = new THREE.DataTexture(data, size, size);
  tile.wrapS = tile.wrapT = THREE.RepeatWrapping;
  tile.magFilter = THREE.LinearFilter;
  tile.minFilter = THREE.LinearMipmapLinearFilter;
  tile.generateMipmaps = true;
  tile.anisotropy = 8;
  tile.needsUpdate = true;
  return tile;
}
