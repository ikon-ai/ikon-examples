const thing = { name: "Island", width: 256, height: 196, lives: "water" };

// Smooth hills between random points, from 0 to 1
function hills(x, y, size, seed) {
  const i = Math.floor(x / size);
  const j = Math.floor(y / size);
  const u = x / size - i;
  const v = y / size - j;
  const a = u * u * (3 - 2 * u);
  const b = v * v * (3 - 2 * v);
  const top = noise(i, j, seed) * (1 - a) + noise(i + 1, j, seed) * a;
  const low = noise(i, j + 1, seed) * (1 - a) + noise(i + 1, j + 1, seed) * a;
  return top * (1 - b) + low * b;
}

// How far inland a point is: below 0 is the sea, and the middle of the island is about 1
function inland(x, y) {
  const dx = (x - 128) / 122;
  const dy = (y - 92) / 84;
  const cove = Math.max(0, 1 - Math.hypot((x - 206) / 40, (y - 150) / 30)) * 0.75;
  return 1 - Math.sqrt(dx * dx + dy * dy) + (hills(x, y, 34, 4) - 0.5) * 0.42 + (hills(x, y, 13, 9) - 0.5) * 0.14 - cove;
}

function paint(t) {
  const land = [];
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) land.push(y < 4 || y > H - 12 ? -1 : inland(x, y));

  for (let y = 0; y < H; y++) {
    for (let x = 0; x < W; x++) {
      const deep = land[y * W + x];
      const grain = (DITHER[(y & 3) * 4 + (x & 3)] / 15 - 0.5) * 0.05;

      if (deep < 0) {
        // The front of the island is a low cliff of earth, five pixels high
        let above = 0;
        for (let k = 1; k <= 5 && above === 0; k++) if (y >= k && land[(y - k) * W + x] >= 0) above = k;
        if (above > 0) put(x, y, colour(above === 1 ? "sand.3" : above < 5 ? "wood." + (above > 3 ? 4 : 3) : "ink.3"));
        continue;
      }

      const beach = 0.12 + hills(x, y, 22, 17) * 0.1;
      if (deep + grain < beach) {
        put(x, y, colour(deep < 0.025 ? "sand.2" : deep + grain * 2 < beach * 0.6 ? "sand.1" : "sand.0"));
        continue;
      }

      const height = hills(x, y, 30, 23) * 0.7 + hills(x, y, 9, 31) * 0.3 + grain * 3;
      put(x, y, colour(deep + grain < beach + 0.03 ? "leaf.3" : height > 0.66 ? "leaf.1" : height < 0.3 ? "leaf.3" : "leaf.2"));
    }
  }

  // Tufts of grass and a few flowers
  for (let n = 0; n < 260; n++) {
    const x = Math.floor(noise(n, 1, 41) * W);
    const y = Math.floor(noise(n, 2, 41) * (H - 12));
    if (land[y * W + x] < 0.26) continue;
    const kind = noise(n, 3, 41);
    if (kind < 0.72) {
      put(x, y, colour("leaf.3"));
      put(x + 1, y - 1, colour("leaf.3"));
      put(x - 1, y - 1, colour("leaf.1"));
    } else {
      put(x, y, colour(kind < 0.82 ? "white.0" : kind < 0.92 ? "gold.1" : "plum.0"));
      put(x, y + 1, colour("leaf.3"));
    }
  }
}
