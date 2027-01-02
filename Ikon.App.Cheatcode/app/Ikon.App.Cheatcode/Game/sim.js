// The rules of the game. The same file runs in the player's browser, in a worker without a network, and on the
// server, which plays every new cheat for a moment before anyone gets it. So it uses nothing but the language.
// Cheats are functions that get the object `apiFor` makes. Cheats.cs describes that object to the AI.

const SEA = 0;
const BED = -9;
const STEP = 0.45;
const MOST_THINGS = 450;
const LOOKS = ['shape', 'color', 'glow', 'opacity', 'parts', 'text', 'w', 'h', 'd'];
const ROUND = new Set(['ball', 'cylinder', 'cone', 'island', 'capsule', 'star']);

const clamp = (v, low, high) => Math.min(high, Math.max(low, v));
const num = (v, otherwise) => (typeof v === 'number' && Number.isFinite(v) ? v : otherwise);

class Thing {
  constructor(id, owner, options) {
    Object.assign(this, { name: '', x: 0, y: 0, z: 0, vx: 0, vy: 0, vz: 0, rx: 0, ry: 0, rz: 0, w: 1, h: 1, d: 1, scale: 1, shape: 'box', color: '#ffffff', glow: 0, opacity: 1, solid: false, gravity: 0, bounce: 0, spin: 0 }, options);
    this.id = id;
    this.owner = owner;
    this.gone = false;
    this.onGround = false;
    this.ground = null;
    this.touching = new Set();
  }

  get top() {
    return this.y + this.h * this.scale;
  }

  get round() {
    return ROUND.has(this.shape) && !this.parts;
  }
}

/** How deep a body is inside a thing sideways, and which way is out. Null when it isn't. */
const sideways = (body, t) => {
  const bw = (body.w * body.scale) / 2;
  const bd = (body.d * body.scale) / 2;
  const tw = (t.w * t.scale) / 2;
  const td = (t.d * t.scale) / 2;
  const dx = body.x - t.x;
  const dz = body.z - t.z;
  if (t.round) {
    const far = Math.hypot(dx, dz);
    // Feet hang a little over the edge of an island, but nobody squeezes between bars
    const deep = tw + bw * (tw < bw ? 1 : 0.6) - far;
    return deep > 0 ? { deep, nx: far > 0.001 ? dx / far : 1, nz: far > 0.001 ? dz / far : 0 } : null;
  }
  const px = tw + bw - Math.abs(dx);
  const pz = td + bd - Math.abs(dz);
  if (px <= 0 || pz <= 0) return null;
  return px < pz ? { deep: px, nx: dx < 0 ? -1 : 1, nz: 0 } : { deep: pz, nx: 0, nz: dz < 0 ? -1 : 1 };
};

const overlap = (a, b, room = 0) => a.y < b.top + room && a.top + room > b.y && sideways(a, b) !== null;

const makeSim = (found = []) => {
  const things = new Map();
  const hooks = { tick: [], timers: [], buttons: [] };
  const broken = new Map();
  const world = { gravity: 24, time: 1, water: 'deadly', sky: '#6cc0ec', horizon: '#f6f1e2', light: 1, sea: '#2f9fb5', grass: '#8ccb5e' };
  const camera = { view: 'behind', distance: 11, fov: 50 };
  const input = { x: 0, z: 0, jump: false };
  const stars = new Set(found);
  let events = [];
  let nextId = 1;
  let clock = 0;
  let sent = { looks: new Map(), world: '', camera: '', buttons: '' };
  let wantsJump = 0;
  let sinceGround = 0;
  let jumpsLeft = 0;
  let rising = false;
  let shoved = 0;
  let windup = 0;

  const add = (owner, options) => {
    if (things.size >= MOST_THINGS) {
      const oldest = [...things.values()].find((t) => t.owner && !t.solid) ?? [...things.values()].find((t) => t.owner);
      if (oldest) remove(oldest);
      else return new Thing(0, owner, options);
    }
    const thing = new Thing(nextId++, owner, options);
    things.set(thing.id, thing);
    return thing;
  };

  const remove = (thing) => {
    if (!thing || thing.gone || thing === player) return;
    thing.gone = true;
    things.delete(thing.id);
  };

  // A cheat that throws is switched off whole: half of one would leave the world in a state nobody asked for
  const guarded = (owner, fn) => (...args) => {
    if (owner && broken.has(owner)) return undefined;
    try {
      return fn(...args);
    } catch (e) {
      if (!owner) throw e;
      broken.set(owner, String(e?.message ?? e));
      events.push({ type: 'broken', cheat: owner, message: String(e?.message ?? e).slice(0, 300) });
      return undefined;
    }
  };

  const burst = (x, y, z, { color = '#ffd34d', count = 14 } = {}) => events.push({ type: 'burst', x, y, z, color, count: clamp(num(count, 14), 1, 60) });
  const sound = (name) => events.push({ type: 'sound', name });
  const say = (text, seconds = 2.5) => events.push({ type: 'say', text: String(text).slice(0, 90), seconds: clamp(num(seconds, 2.5), 0.5, 8) });

  const smash = (thing) => {
    if (!thing || thing.gone || thing === player) return;
    burst(thing.x, thing.y + (thing.h * thing.scale) / 2, thing.z, { color: thing.parts?.[0]?.color ?? thing.color, count: 26 });
    sound('boom');
    remove(thing);
  };

  // The islands stand on the seabed, and people see only what is above the sea
  const island = (name, x, z, size, top) => add(null, { name, shape: 'island', x, y: BED, z, w: size, d: size, h: top - BED, solid: true });
  const tree = (x, y, z, size = 1) =>
    add(null, {
      name: 'tree', x, y, z, w: 0.7, d: 0.7, h: 3.4, scale: size, solid: true,
      parts: [
        { shape: 'cylinder', color: '#9a6b4b', y: 0, w: 0.34, d: 0.34, h: 1.4 },
        { shape: 'ball', color: '#5fae5a', y: 1, w: 2.1, d: 2.1, h: 1.9 },
        { shape: 'ball', color: '#77c265', x: 0.45, y: 1.9, z: 0.2, w: 1.4, d: 1.4, h: 1.3 },
      ],
    });
  const star = (key, x, y, z) => !stars.has(key) && add(null, { name: 'star', key, shape: 'star', color: '#ffc93c', glow: 0.5, x, y, z, w: 1.1, h: 1.1, d: 1.1, gravity: 1, spin: 1.6 });

  island('start', 0, 0, 22, 2);
  island('islet', -12.6, -8.2, 5, 2.4);
  island('cage island', -23, -14, 12, 3);
  island('tower island', 18, -12, 14, 2.6);
  island('giant island', 0, -31, 19, 3);
  island('far island', 40, -62, 13, 5);
  add(null, { name: 'sea bed', shape: 'box', color: '#d9c79a', x: 0, y: BED - 2, z: -20, w: 400, d: 400, h: 2, solid: true });
  add(null, { name: 'bridge', shape: 'box', color: '#c58d5b', x: 0, y: 1.9, z: -16.3, w: 2.6, d: 13, h: 0.35, solid: true });
  tree(-6, 2, 4, 1.2);
  tree(-7.6, 2, 1.2, 0.8);
  tree(7, 2, 3.4, 1);
  tree(15, 2.6, -7.4, 0.9);
  tree(-26.5, 3, -11.4, 1);
  tree(37, 5, -64, 1.1);
  tree(6.4, 3, -36.5, 1.1);
  for (const [x, y, z, s] of [[5, 2, -4, 0.8], [-4.5, 2, -5.6, 0.6], [21, 2.6, -15.6, 0.9], [-20.4, 3, -17.6, 0.7]])
    add(null, { name: 'rock', shape: 'ball', color: '#b9b3a8', x, y: y - 0.25 * s, z, w: 1.6 * s, d: 1.6 * s, h: 1.2 * s, solid: true });

  const tower = add(null, { name: 'tower', shape: 'cylinder', color: '#e8dccb', x: 19, y: 2.6, z: -13, w: 4.6, d: 4.6, h: 26, solid: true });
  add(null, { name: 'cage', shape: 'box', color: '#5d5a66', x: -23, y: 6.2, z: -14, w: 3.6, d: 3.6, h: 0.3, solid: true });
  for (let i = 0; i < 6; i++) {
    const at = -1.65 + i * 0.66;
    const corner = i === 0 || i === 5;
    for (const [x, z] of [[at, -1.65], [at, 1.65], ...(corner ? [] : [[-1.65, at], [1.65, at]])])
      add(null, { name: 'bar', shape: 'cylinder', color: '#77737f', x: -23 + x, y: 3, z: -14 + z, w: 0.22, d: 0.22, h: 3.25, solid: true });
  }

  const sheep = [[3.6, 5.6], [-3, 7.4], [6.8, -1.2]].map(([x, z]) =>
    add(null, {
      name: 'sheep', x, y: 2, z, w: 0.9, d: 0.9, h: 0.95, gravity: 1, ry: x, home: [x, z], wait: 1 + Math.abs(x) / 3,
      parts: [
        { shape: 'ball', color: '#fffaf0', y: 0.25, w: 0.95, d: 1.15, h: 0.75 },
        { shape: 'ball', color: '#4b4450', y: 0.55, z: 0.6, w: 0.42, d: 0.42, h: 0.42 },
        ...[[-0.22, -0.25], [0.22, -0.25], [-0.22, 0.28], [0.22, 0.28]].map(([px, pz]) => ({ shape: 'cylinder', color: '#4b4450', x: px, z: pz, w: 0.13, d: 0.13, h: 0.32 })),
      ],
    }));

  const giant = add(null, {
    name: 'giant', x: 0, y: 3, z: -32, w: 4.4, d: 4.4, h: 6, solid: true, awake: true,
    parts: [
      { shape: 'ball', color: '#8d7bd8', w: 5.2, d: 4.8, h: 5.8 },
      { shape: 'ball', color: '#b6a9ee', y: 0.5, z: 0.75, w: 3.6, d: 3.6, h: 3.6 },
      { shape: 'ball', color: '#ffffff', x: -0.85, y: 3.7, z: 1.75, w: 1.15, d: 0.8, h: 1.2 },
      { shape: 'ball', color: '#ffffff', x: 0.85, y: 3.7, z: 1.75, w: 1.15, d: 0.8, h: 1.2 },
      { shape: 'ball', color: '#2b2440', x: -0.75, y: 3.9, z: 2.02, w: 0.5, d: 0.4, h: 0.62 },
      { shape: 'ball', color: '#2b2440', x: 0.75, y: 3.9, z: 2.02, w: 0.5, d: 0.4, h: 0.62 },
      { shape: 'capsule', color: '#2b2440', y: 2.85, z: 2.25, w: 0.2, d: 0.2, h: 1.1, rz: 1.5708 },
      { shape: 'capsule', color: '#8d7bd8', x: -2.75, y: 1.1, z: 0.5, w: 1.1, d: 1.1, h: 2.8, rz: -0.35 },
      { shape: 'capsule', color: '#8d7bd8', x: 2.75, y: 1.1, z: 0.5, w: 1.1, d: 1.1, h: 2.8, rz: 0.35 },
      { shape: 'cone', color: '#ffb3a1', x: -1.3, y: 5.2, w: 0.7, d: 0.7, h: 1.2, rz: 0.3 },
      { shape: 'cone', color: '#ffb3a1', x: 1.3, y: 5.2, w: 0.7, d: 0.7, h: 1.2, rz: -0.3 },
    ],
  });

  star('hop', -12.6, 2.5, -8.2);
  star('tower', 19, 28.7, -13);
  star('cage', -23, 3.1, -14);
  star('giant', 0, 3.1, -37.6);
  star('far', 40, 5.1, -62);
  star('sea', 9.6, BED + 0.1, -21);

  const player = add(null, { name: 'player', x: 0, y: 2.1, z: 6.5, w: 0.72, d: 0.72, h: 1.35, ry: Math.PI, gravity: 1, speed: 7.2, jump: 9.8, jumps: 1, fly: false, shape: 'player', color: '#fff3df' });
  const TOTAL = 6;

  const home = () => {
    Object.assign(player, { x: 0, y: 2.6, z: 6.5, vx: 0, vy: 0, vz: 0, ry: Math.PI });
    rising = false;
  };

  /** Moves a body, and keeps it out of what is solid. */
  const move = (body, dt) => {
    const feet = body.y;
    const head = body.top;
    if (body.ground && !body.ground.gone) {
      body.x += num(body.ground.x - body.ground.wasX, 0);
      body.z += num(body.ground.z - body.ground.wasZ, 0);
      body.y += Math.max(0, num(body.ground.y - body.ground.wasY, 0));
    }
    body.x += body.vx * dt;
    body.y += body.vy * dt;
    body.z += body.vz * dt;
    body.onGround = false;
    body.ground = null;
    const land = (top, thing) => {
      body.y = top;
      const fast = -body.vy;
      body.vy = body.bounce > 0 && fast > 2 ? fast * body.bounce : Math.max(0, body.vy);
      body.onGround = body.vy < 1;
      body.ground = thing;
      return fast;
    };
    for (const t of things.values()) {
      if (!t.solid || t === body || body.y >= t.top + 0.02 || body.top <= t.y) continue;
      const side = sideways(body, t);
      if (!side) continue;
      if (body.vy <= 0.01 && (feet >= t.top - STEP || body.y >= t.top - STEP)) {
        const fast = land(t.top, t);
        if (body === player && fast > 7) events.push({ type: 'land', hard: Math.min(1, fast / 26) });
        if (body !== t && t.bounce > 0 && fast > 1) {
          body.vy = Math.max(fast, 8) * t.bounce;
          body.onGround = false;
          if (body === player) sound('boing');
        }
      } else if (body.vy > 0 && head <= t.y + 0.15) {
        body.y = t.y - body.h * body.scale;
        body.vy = 0;
      } else {
        body.x += side.nx * side.deep;
        body.z += side.nz * side.deep;
        const into = body.vx * side.nx + body.vz * side.nz;
        if (into < 0) {
          body.vx -= side.nx * into * (1 + num(body.bounce, 0));
          body.vz -= side.nz * into * (1 + num(body.bounce, 0));
        }
      }
    }
    if (world.water === 'solid' && feet >= SEA - 0.3 && body.y <= SEA && body.vy <= 0.01) land(SEA, null);
    if (body.y < BED - 30) body === player ? home() : remove(body);
  };

  const play = (dt) => {
    const wet = player.y < SEA - 0.35 && world.water !== 'none' && world.water !== 'solid';
    if (wet && world.water !== 'swim') {
      burst(player.x, SEA, player.z, { color: '#d9f6ff', count: 30 });
      sound('splash');
      events.push({ type: 'fell' });
      home();
      return;
    }
    const pace = player.speed * (wet ? 0.7 : 1);
    const grip = 1 - Math.exp(-dt * (player.onGround ? 14 : shoved > 0 ? 0.6 : 5));
    shoved = Math.max(0, shoved - dt);
    player.vx += (input.x * pace - player.vx) * grip;
    player.vz += (input.z * pace - player.vz) * grip;
    if (Math.hypot(input.x, input.z) > 0.1) {
      const want = Math.atan2(input.x, input.z);
      player.ry += Math.atan2(Math.sin(want - player.ry), Math.cos(want - player.ry)) * (1 - Math.exp(-dt * 14));
    }

    sinceGround = player.onGround ? 0 : sinceGround + dt;
    if (player.onGround) jumpsLeft = num(player.jumps, 1) - 1;
    wantsJump = Math.max(0, wantsJump - dt);
    if (player.fly || wet) {
      const lift = input.jump ? (wet ? 5 : 9) : wet ? -2.2 : -1.6;
      player.vy += (lift - player.vy) * (1 - Math.exp(-dt * 5));
    } else {
      const grounded = sinceGround < 0.1;
      if (wantsJump > 0 && (grounded || jumpsLeft > 0)) {
        if (!grounded) jumpsLeft--;
        player.vy = player.jump;
        wantsJump = 0;
        sinceGround = 1;
        rising = true;
        sound('jump');
      }
      if (rising && !input.jump && player.vy > 0) {
        player.vy *= 0.55;
        rising = false;
      }
      if (player.vy <= 0) rising = false;
      player.vy = Math.max(-34, player.vy - world.gravity * num(player.gravity, 1) * dt);
    }
    move(player, dt);
  };

  const live = (dt) => {
    for (const t of things.values()) {
      t.wasX = t.x;
      t.wasY = t.y;
      t.wasZ = t.z;
      if (t.spin) t.ry += t.spin * dt;
      if (t.life !== undefined && (t.life -= dt) <= 0) {
        remove(t);
        continue;
      }
      if (t === player || t.solid && !t.gravity && !t.vx && !t.vy && !t.vz) continue;
      if (t.gravity) {
        t.vy = Math.max(-34, t.vy - world.gravity * t.gravity * dt);
        move(t, dt);
        if (t.onGround && !t.slide) {
          const slow = Math.exp(-dt * 5);
          t.vx *= slow;
          t.vz *= slow;
        }
      } else {
        t.x += t.vx * dt;
        t.y += t.vy * dt;
        t.z += t.vz * dt;
      }
    }

    for (const s of sheep) {
      if (s.gone || !s.onGround || (s.wait -= dt) > 0) continue;
      s.wait = 1.5 + ((s.id * 7.3 + clock) % 2.5);
      const back = Math.hypot(s.x - s.home[0], s.z - s.home[1]) > 2.5;
      const way = back ? Math.atan2(s.home[0] - s.x, s.home[1] - s.z) : (clock * 2.3 + s.id * 1.7) % 6.28;
      Object.assign(s, { ry: way, vy: 4, vx: Math.sin(way) * 2.6, vz: Math.cos(way) * 2.6 });
    }

    // The giant shoves away any player it can see up close, unless the player is about its own size
    if (!giant.gone && giant.awake) {
      const dx = player.x - giant.x;
      const dz = player.z - giant.z;
      const far = Math.hypot(dx, dz);
      const sees = player.opacity > 0.5 && player.h * player.scale < giant.h * giant.scale * 0.6 && Math.abs(player.y - giant.y) < 7;
      if (far < 24 && sees) {
        const want = Math.atan2(dx, dz);
        giant.ry += Math.atan2(Math.sin(want - giant.ry), Math.cos(want - giant.ry)) * (1 - Math.exp(-dt * 6));
      }
      const reach = 9.2 * giant.scale;
      windup = far < reach && sees ? windup + dt : 0;
      giant.rx = windup > 0 ? -Math.min(0.25, windup) : giant.rx * Math.exp(-dt * 8);
      if (windup > 0.42) {
        windup = 0;
        giant.rx = 0.4;
        const n = far || 1;
        Object.assign(player, { vx: (dx / n) * 30, vz: (dz / n) * 30, vy: 13 });
        shoved = 1.1;
        sound('boom');
        events.push({ type: 'shake', amount: 0.5 }, { type: 'shoved' });
      }
    } else if (!giant.gone) {
      giant.rx *= Math.exp(-dt * 8);
    }

    for (const t of [...things.values()]) {
      if (t.name === 'star' && t.key && !t.gone && overlap(player, t, 0.25)) {
        stars.add(t.key);
        burst(t.x, t.y + 0.6, t.z, { color: '#ffd34d', count: 40 });
        sound('star');
        events.push({ type: 'star', key: t.key, count: stars.size, total: TOTAL });
        remove(t);
      }
    }
  };

  const contacts = () => {
    for (const t of [...things.values()]) {
      if (t.gone || (!t.touch && !t.hit)) continue;
      const now = new Set();
      if (t.touch && t !== player && overlap(player, t, 0.08)) {
        now.add(player.id);
        if (!t.touching.has(player.id)) guarded(t.owner, t.touch)(player);
      }
      if (t.hit) {
        for (const other of [...things.values()]) {
          if (other === t || other === player || other.gone || t.gone || !overlap(t, other, 0.05)) continue;
          now.add(other.id);
          if (!t.touching.has(other.id)) guarded(t.owner, t.hit)(other);
        }
      }
      t.touching = now;
    }
  };

  /** What a cheat can use. Cheats.cs has the same list in words. */
  const apiFor = (owner) => ({
    player, world, camera, input, giant, tower,
    get things() {
      return [...things.values()].filter((t) => t !== player && t.name !== 'sea bed');
    },
    get time() {
      return clock;
    },
    get stars() {
      return stars.size;
    },
    SEA, BED,
    add: (options = {}) => add(owner, options),
    remove,
    smash,
    all: (name) => [...things.values()].filter((t) => t.name === name),
    find: (name) => [...things.values()].find((t) => t.name === name),
    near: (from, radius, name) =>
      [...things.values()]
        .filter((t) => t !== from && t !== player && t.name !== 'sea bed' && (!name || t.name === name) && Math.hypot(t.x - from.x, t.y - from.y, t.z - from.z) - (t.round ? (t.w * t.scale) / 2 : 0) < radius)
        .sort((a, b) => Math.hypot(a.x - from.x, a.z - from.z) - Math.hypot(b.x - from.x, b.z - from.z)),
    ground: (x, z, below = 999) => {
      let top = world.water === 'solid' ? SEA : BED;
      const point = { x, z, w: 0.02, d: 0.02, scale: 1 };
      for (const t of things.values()) if (t.solid && t.top > top && t.top <= below && sideways(point, t)) top = t.top;
      return top;
    },
    ahead: (distance = 1) => ({ x: player.x + Math.sin(player.ry) * distance, y: player.y, z: player.z + Math.cos(player.ry) * distance }),
    tick: (fn) => hooks.tick.push({ owner, run: guarded(owner, fn) }),
    every: (seconds, fn) => hooks.timers.push({ owner, at: clock + Math.max(0.03, seconds), again: Math.max(0.03, seconds), run: guarded(owner, fn) }),
    after: (seconds, fn) => hooks.timers.push({ owner, at: clock + Math.max(0, seconds), run: guarded(owner, fn) }),
    button: (label, fn) => hooks.buttons.length < 4 && hooks.buttons.push({ owner, label: String(label).slice(0, 14), run: guarded(owner, fn) }),
    say, sound, burst,
    shake: (amount = 0.4) => events.push({ type: 'shake', amount: clamp(num(amount, 0.4), 0, 1) }),
    random: (low = 0, high = 1) => low + Math.random() * (high - low),
    pick: (list) => list[Math.floor(Math.random() * list.length)],
    home,
  });

  const frame = () => {
    const looks = [];
    const gone = [];
    const places = new Float32Array(things.size * 8);
    let at = 0;
    for (const t of things.values()) {
      for (const key of ['x', 'y', 'z', 'vx', 'vy', 'vz']) if (!Number.isFinite(t[key])) t[key] = 0;
      const before = sent.looks.get(t.id);
      if (!before || LOOKS.some((key, i) => before[i] !== t[key])) {
        sent.looks.set(t.id, LOOKS.map((key) => t[key]));
        looks.push({ id: t.id, name: t.name, shape: t.shape, color: t.color, glow: t.glow, opacity: t.opacity, parts: t.parts, text: t.text, w: t.w, h: t.h, d: t.d, made: t.owner !== null });
      }
      places.set([t.id, t.x, t.y, t.z, num(t.rx, 0), num(t.ry, 0), num(t.rz, 0), num(t.scale, 1)], at);
      at += 8;
    }
    for (const id of sent.looks.keys()) {
      if (!things.has(id)) {
        gone.push(id);
        sent.looks.delete(id);
      }
    }
    const out = { places, looks, gone, events, me: { id: player.id, ground: player.onGround, pace: Math.hypot(player.vx, player.vz), vy: player.vy, wet: player.y < SEA - 0.3 && world.water === 'swim' }, asleep: !giant.gone && !giant.awake };
    events = [];
    for (const [key, value] of [['world', world], ['camera', camera], ['buttons', hooks.buttons.filter((b) => !broken.has(b.owner)).map((b) => b.label)]]) {
      const now = JSON.stringify(value);
      if (now !== sent[key]) {
        sent[key] = now;
        out[key] = JSON.parse(now);
      }
    }
    return out;
  };

  return {
    cheat: (id, fn) => guarded(id, fn)(apiFor(id)),
    /** Where the player is, so that a world made anew can go on from there. */
    place: (at) => at && Object.assign(player, { x: at.x, y: at.y + 0.05, z: at.z, ry: at.ry }),
    get at() {
      return { x: player.x, y: player.y, z: player.z, ry: player.ry };
    },
    get found() {
      return [...stars];
    },
    get broken() {
      return [...broken].map(([id, message]) => ({ id, message }));
    },
    step: (dt, now) => {
      if (now.jump && !input.jump) wantsJump = 0.13;
      Object.assign(input, { x: num(now.x, 0), z: num(now.z, 0), jump: now.jump === true });
      for (const index of now.pressed ?? []) hooks.buttons.filter((b) => !broken.has(b.owner))[index]?.run();
      const pass = clamp(dt, 0, 0.05) * clamp(num(world.time, 1), 0, 4);
      const parts = Math.max(1, Math.ceil(pass / 0.0168));
      for (let i = 0; i < parts; i++) {
        const small = pass / parts;
        clock += small;
        for (const hook of hooks.tick) hook.run(small);
        for (const timer of [...hooks.timers]) {
          if (timer.at > clock) continue;
          if (timer.again) timer.at = clock + timer.again;
          else hooks.timers.splice(hooks.timers.indexOf(timer), 1);
          timer.run();
        }
        live(small);
        play(small);
        contacts();
      }
      return frame();
    },
  };
};
