// The paint box every program on the island paints with. It is put in front of the program, in the JavaScript
// that Ikon.Agentic.Compute runs. A pixel is one number: 0 is empty, then five steps, light to dark, of each ramp.
const RAMPS = ["white", "stone", "ink", "brick", "wood", "gold", "sand", "leaf", "pine", "sea", "plum", "peach"];
const GLOWS = { lamp: 61, fire: 62, magic: 63 };
const LETTERS = ".ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-";
const DITHER = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

let W = 1;
let H = 1;
let pixels = new Uint8Array(1);

function colour(name) {
  const parts = String(name).split(".");
  if (GLOWS[parts[0]] !== undefined) return GLOWS[parts[0]];
  const ramp = RAMPS.indexOf(parts[0]);
  if (ramp < 0) throw new Error("There is no colour " + name + ". The ramps are " + RAMPS.join(", ") + "; the glows are lamp, fire, magic");
  const step = parts.length > 1 ? Math.max(0, Math.min(4, Math.round(Number(parts[1])))) : 2;
  return 1 + ramp * 5 + step;
}

function shadeOf(name, step) {
  return colour(String(name).split(".")[0] + "." + step);
}

function put(x, y, c) {
  if (x >= 0 && y >= 0 && x < W && y < H) pixels[y * W + x] = c;
}

function at(x, y) {
  return x >= 0 && y >= 0 && x < W && y < H ? pixels[y * W + x] : 0;
}

function picture() {
  const rows = [];
  for (let y = 0; y < H; y++) {
    let row = "";
    for (let x = 0; x < W; x++) row += LETTERS[pixels[y * W + x]];
    rows.push(row);
  }
  return rows.join("");
}

// The step of a lit surface: light is 1 where the sun hits and 0 in the shade
function lit(x, y, light) {
  const spread = (DITHER[(y & 3) * 4 + (x & 3)] / 15 - 0.5) * 0.7;
  return Math.max(0, Math.min(4, Math.round((1 - light) * 4 + spread)));
}

function pixel(x, y, c) {
  put(Math.round(x), Math.round(y), colour(c));
}

function rect(x, y, w, h, c) {
  const k = colour(c);
  const x1 = Math.round(x + w);
  const y1 = Math.round(y + h);
  for (let j = Math.round(y); j < y1; j++) for (let i = Math.round(x); i < x1; i++) put(i, j, k);
}

function erase(x, y, w, h) {
  const x1 = Math.round(x + w);
  const y1 = Math.round(y + h);
  for (let j = Math.round(y); j < y1; j++) for (let i = Math.round(x); i < x1; i++) put(i, j, 0);
}

function line(x1, y1, x2, y2, c, width) {
  const k = colour(c);
  const wide = Math.max(1, Math.round(width ?? 1));
  const steps = Math.max(1, Math.ceil(Math.max(Math.abs(x2 - x1), Math.abs(y2 - y1))));
  const back = Math.floor((wide - 1) / 2);
  for (let s = 0; s <= steps; s++) {
    const x = Math.round(x1 + ((x2 - x1) * s) / steps) - back;
    const y = Math.round(y1 + ((y2 - y1) * s) / steps) - back;
    for (let j = 0; j < wide; j++) for (let i = 0; i < wide; i++) put(x + i, y + j, k);
  }
}

function ellipse(cx, cy, rx, ry, c) {
  const k = colour(c);
  for (let y = Math.floor(cy - ry); y <= Math.ceil(cy + ry); y++) {
    for (let x = Math.floor(cx - rx); x <= Math.ceil(cx + rx); x++) {
      const dx = (x - cx) / (rx + 0.3);
      const dy = (y - cy) / (ry + 0.3);
      if (dx * dx + dy * dy <= 1) put(x, y, k);
    }
  }
}

function fillShape(points, pick) {
  let top = H;
  let bottom = 0;
  for (const p of points) {
    top = Math.min(top, Math.floor(p[1]));
    bottom = Math.max(bottom, Math.ceil(p[1]));
  }
  for (let y = Math.max(0, top); y <= Math.min(H - 1, bottom); y++) {
    const cuts = [];
    for (let i = 0; i < points.length; i++) {
      const a = points[i];
      const b = points[(i + 1) % points.length];
      const low = Math.min(a[1], b[1]);
      const high = Math.max(a[1], b[1]);
      const row = Math.min(Math.max(y, top + 0.01), bottom - 0.01);
      if (low !== high && row >= low && row < high) cuts.push(a[0] + ((row - a[1]) * (b[0] - a[0])) / (b[1] - a[1]));
    }
    cuts.sort((a, b) => a - b);
    for (let i = 0; i + 1 < cuts.length; i += 2) {
      for (let x = Math.round(cuts[i]); x <= Math.round(cuts[i + 1]); x++) put(x, y, pick(x, y));
    }
  }
}

function poly(points, c) {
  const k = colour(c);
  fillShape(points, (x, y) => k);
}

function ball(cx, cy, rx, ry, ramp) {
  for (let y = Math.floor(cy - ry); y <= Math.ceil(cy + ry); y++) {
    for (let x = Math.floor(cx - rx); x <= Math.ceil(cx + rx); x++) {
      const dx = (x - cx) / (rx + 0.3);
      const dy = (y - cy) / (ry + 0.3);
      const away = dx * dx + dy * dy;
      if (away > 1) continue;
      const light = 0.42 - dx * 0.42 - dy * 0.5 + Math.sqrt(1 - away) * 0.22;
      put(x, y, shadeOf(ramp, lit(x, y, light)));
    }
  }
}

function tube(x, y, w, h, ramp) {
  const x0 = Math.round(x);
  const wide = Math.max(1, Math.round(w));
  for (let i = 0; i < wide; i++) {
    const across = wide > 1 ? i / (wide - 1) : 0.4;
    const light = 0.95 - Math.abs(across - 0.28) * 1.15;
    for (let j = Math.round(y); j < Math.round(y + h); j++) put(x0 + i, j, shadeOf(ramp, lit(x0 + i, j, light)));
  }
}

function block(x, y, w, h, ramp) {
  const x0 = Math.round(x);
  const y0 = Math.round(y);
  const x1 = Math.round(x + w) - 1;
  const y1 = Math.round(y + h) - 1;
  for (let j = y0; j <= y1; j++) {
    for (let i = x0; i <= x1; i++) {
      const step = j === y0 || i === x0 ? 1 : i === x1 || j === y1 ? 3 : 2;
      put(i, j, shadeOf(ramp, step));
    }
  }
}

function slope(points, ramp) {
  let left = W;
  let right = 0;
  let top = H;
  let bottom = 0;
  for (const p of points) {
    left = Math.min(left, p[0]);
    right = Math.max(right, p[0]);
    top = Math.min(top, p[1]);
    bottom = Math.max(bottom, p[1]);
  }
  fillShape(points, (x, y) => {
    const across = (x - left) / Math.max(1, right - left);
    const down = (y - top) / Math.max(1, bottom - top);
    return shadeOf(ramp, lit(x, y, 0.92 - across * 0.5 - down * 0.35));
  });
}

function noise(x, y, seed) {
  let n = (Math.floor(x) * 374761393 + Math.floor(y) * 668265263 + Math.floor(seed ?? 1) * 144269) % 2147483647;
  n = ((n ^ (n >>> 13)) * 1274126) % 2147483647;
  return Math.abs(n ^ (n >>> 16)) % 1000 / 1000;
}

function texture(ramp, amount, seed) {
  const first = colour(String(ramp).split(".")[0] + ".0");
  for (let y = 0; y < H; y++) {
    for (let x = 0; x < W; x++) {
      const step = at(x, y) - first;
      if (step < 0 || step > 4) continue;
      const chance = noise(x, y, seed ?? 7);
      if (chance < amount / 2) put(x, y, first + Math.max(0, step - 1));
      else if (chance > 1 - amount / 2) put(x, y, first + Math.min(4, step + 1));
    }
  }
}

function speckle(x, y, w, h, c, count, seed) {
  const k = colour(c);
  for (let n = 0; n < count; n++) {
    const i = Math.floor(x + noise(n, 3, seed ?? 5) * w);
    const j = Math.floor(y + noise(n, 11, seed ?? 5) * h);
    if (at(i, j) > 0) put(i, j, k);
  }
}

function mirror() {
  for (let y = 0; y < H; y++) for (let x = 0; x < W >> 1; x++) put(W - 1 - x, y, at(x, y));
}

function outline(c) {
  const k = colour(c ?? "ink.4");
  const edge = [];
  for (let y = 0; y < H; y++) {
    for (let x = 0; x < W; x++) {
      if (at(x, y) === 0 && (at(x - 1, y) || at(x + 1, y) || at(x, y - 1) || at(x, y + 1))) edge.push(y * W + x);
    }
  }
  for (const i of edge) pixels[i] = k;
}

function wave(t, amount, shift) {
  return Math.sin((t + (shift ?? 0)) * Math.PI * 2) * amount;
}

function run(input) {
  W = Math.max(4, Math.min(input.most, Math.round(thing.width)));
  H = Math.max(4, Math.min(input.most, Math.round(thing.height)));
  const frames = [];
  for (let f = 0; f < input.frames; f++) {
    pixels = new Uint8Array(W * H);
    paint(f / input.frames);
    frames.push(picture());
  }
  return { name: String(thing.name), lives: String(thing.lives), width: W, height: H, frames };
}
