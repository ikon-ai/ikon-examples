/**
 * How a fighter moves. The browser runs this to answer a key at once. The server's word counts, and Mover.cs is the same
 * rule by rule (MoveTests.cs compares the two). Reads no clock and no random source.
 */
export const RATE = 60;
export const ARENA = 21;
export const BOSS = 5.2;
export const HEAD = 13;
export const PILLARS = [0, 1, 2].map((i) => ({ x: Math.sin((i * Math.PI * 2) / 3) * 12.5, z: Math.cos((i * Math.PI * 2) / 3) * 12.5, r: 1.6 }));
export const PUFFS = [0, 1, 2].map((i) => ({ x: Math.sin(((i + 0.5) * Math.PI * 2) / 3) * 15, z: Math.cos(((i + 0.5) * Math.PI * 2) / 3) * 15, r: 1.9 }));

export const FREE = 0;
export const DODGE = 1;
export const BOUNCE = 2;
export const FLUNG = 3;
export const LEAP = 4;

export const DODGING = 1;
export const THROWING = 2;
export const SPECIAL = 4;

const SPEED = 8.6;
const GRIP = 0.22;
const DODGE_SPEED = 17;
const FALL = 26;
export const DODGE_STEPS = 26;
export const DODGE_REST = 44;
export const FLUNG_STEPS = 120;
export const JUMP_STEPS = 32;
export const LEAP_STEPS = 104;

/** body: { x, y, z, vx, vy, vz, dx, dz, mode, t, cool }. input: { x, z, buttons }. world: { x, z, pillars }, the boss's place and a bit for each standing pillar. */
export function move(body, input, world) {
  const b = body;
  b.t++;
  if (b.cool > 0) b.cool--;
  const long = Math.hypot(input.x, input.z);
  const ix = long > 1 ? input.x / long : input.x;
  const iz = long > 1 ? input.z / long : input.z;

  if (b.mode === FREE && (input.buttons & DODGING) !== 0 && b.cool === 0) {
    b.mode = DODGE;
    b.t = 0;
    b.cool = DODGE_REST;
    if (long > 0.25) {
      b.dx = ix / Math.min(1, long);
      b.dz = iz / Math.min(1, long);
    } else {
      const far = Math.hypot(b.x - world.x, b.z - world.z) || 1;
      b.dx = (b.x - world.x) / far;
      b.dz = (b.z - world.z) / far;
    }
  }

  if (b.mode === FREE) {
    b.vx += (ix * SPEED - b.vx) * GRIP;
    b.vz += (iz * SPEED - b.vz) * GRIP;
    b.y = 0;
  } else if (b.mode === DODGE) {
    const speed = DODGE_SPEED * (1 - (0.55 * b.t) / DODGE_STEPS);
    b.vx = b.dx * speed;
    b.vz = b.dz * speed;
    if (b.t >= DODGE_STEPS) b.mode = FREE;
  } else if (b.mode === BOUNCE) {
    b.vx += (ix * SPEED - b.vx) * 0.05;
    b.vz += (iz * SPEED - b.vz) * 0.05;
    b.vy -= FALL / RATE;
    b.y += b.vy / RATE;
    if (b.y <= 0) {
      b.y = 0;
      b.vy = 0;
      b.mode = FREE;
    }
  } else if (b.mode === FLUNG) {
    b.vy -= FALL / RATE;
    b.y += b.vy / RATE;
    if (b.y <= 0) {
      b.y = 0;
      b.vy = b.vy < -3 ? -b.vy * 0.45 : 0;
      b.vx *= 0.6;
      b.vz *= 0.6;
    }
    if (b.t >= FLUNG_STEPS) {
      b.mode = FREE;
      b.y = 0;
      b.vy = 0;
    }
  } else if (b.t <= JUMP_STEPS) {
    const left = JUMP_STEPS - b.t + 1;
    b.vx = 0;
    b.vz = 0;
    b.x += (world.x - b.x) / left;
    b.z += (world.z - b.z) / left;
    const way = b.t / JUMP_STEPS;
    b.y = HEAD * way + 4 * Math.sin(Math.PI * way);
    return;
  } else if (b.t < LEAP_STEPS) {
    b.x = world.x;
    b.z = world.z;
    b.y = HEAD;
    return;
  } else {
    b.mode = BOUNCE;
    b.vx = b.dx * 11;
    b.vz = b.dz * 11;
    b.vy = 7;
  }

  b.x += b.vx / RATE;
  b.z += b.vz / RATE;
  if (b.y < 7) push(b, world.x, world.z, BOSS + 0.5);
  for (let i = 0; i < PILLARS.length; i++) if ((world.pillars & (1 << i)) !== 0 && b.y < 7) push(b, PILLARS[i].x, PILLARS[i].z, PILLARS[i].r + 0.45);
  const far = Math.hypot(b.x, b.z);
  if (far > ARENA) {
    b.x *= ARENA / far;
    b.z *= ARENA / far;
  }
  if (b.mode === FREE || b.mode === DODGE) {
    for (const puff of PUFFS) {
      if (Math.hypot(b.x - puff.x, b.z - puff.z) < puff.r) {
        b.mode = BOUNCE;
        b.t = 0;
        b.vy = 17;
        b.y = 0.01;
      }
    }
  }
}

function push(b, x, z, r) {
  const far = Math.hypot(b.x - x, b.z - z);
  if (far >= r) return;
  if (far < 0.001) {
    b.x = x + r;
    return;
  }
  b.x = x + ((b.x - x) / far) * r;
  b.z = z + ((b.z - z) / far) * r;
}
