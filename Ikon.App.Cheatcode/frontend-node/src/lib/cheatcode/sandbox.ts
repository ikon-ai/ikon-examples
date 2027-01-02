export interface Cheat {
  id: string;
  code: string;
}

export interface Part {
  shape?: string;
  color?: string;
  glow?: number;
  opacity?: number;
  text?: string;
  x?: number;
  y?: number;
  z?: number;
  w?: number;
  h?: number;
  d?: number;
  rx?: number;
  ry?: number;
  rz?: number;
}

export interface Look extends Part {
  id: number;
  name: string;
  w: number;
  h: number;
  d: number;
  parts?: Part[];
  made: boolean;
}

export type GameEvent =
  | { type: 'burst'; x: number; y: number; z: number; color: string; count: number }
  | { type: 'sound'; name: string }
  | { type: 'say'; text: string; seconds: number }
  | { type: 'shake'; amount: number }
  | { type: 'land'; hard: number }
  | { type: 'star'; key: string; count: number; total: number }
  | { type: 'broken'; cheat: string; message: string }
  | { type: 'fell' }
  | { type: 'shoved' };

export interface World {
  water: string;
  sky: string;
  horizon: string;
  light: number;
  sea: string;
  grass: string;
}

export interface CameraPlan {
  view: string;
  distance: number;
  fov: number;
}

export interface Spot {
  x: number;
  y: number;
  z: number;
  ry: number;
}

/** One moment of the game, as the worker tells it. */
export interface Frame {
  /** Eight numbers a thing: id, x, y, z, rx, ry, rz and scale. */
  places: Float32Array;
  looks: Look[];
  gone: number[];
  events: GameEvent[];
  me: { id: number; ground: boolean; pace: number; vy: number; wet: boolean };
  asleep: boolean;
  world?: World;
  camera?: CameraPlan;
  buttons?: string[];
}

export interface Moves {
  x: number;
  z: number;
  jump: boolean;
  pressed: number[];
}

interface Told {
  round: number;
  frame: Frame;
  at: Spot;
  found: string[];
}

const LOST_AFTER = 2500;

// Runs in the worker, after the rules. A cheat is loaded as a script of its own, so that a mistake in one cheat doesn't stop the others.
const WORKER = `
let sim, round;
self.cheat = (id, fn) => sim.cheat(id, fn);
self.onmessage = ({ ports: [port] }) => {
  const load = (cheats) => {
    for (const { id, code } of cheats) {
      const url = URL.createObjectURL(new Blob(['cheat(' + JSON.stringify(id) + ', (g) => {\\n' + code + '\\n});']));
      try { importScripts(url); } catch (e) { sim.cheat(id, () => { throw e; }); }
      URL.revokeObjectURL(url);
    }
  };
  port.onmessage = ({ data }) => {
    if (data.type === 'world') { round = data.round; sim = makeSim(data.found); sim.place(data.at); load(data.cheats); }
    else if (data.type === 'cheats') load(data.cheats);
    else port.postMessage({ round, frame: sim.step(data.dt, data.moves), at: sim.at, found: sim.found });
  };
};`;

// The page has no origin, and its policy lets it load nothing and reach nobody, and the worker in it has the same policy
const PAGE = `<!doctype html><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline' blob:; worker-src blob:">
<script>onmessage = (e) => { const w = new Worker(URL.createObjectURL(new Blob([e.data]))); w.postMessage(0, [e.ports[0]]); };</script>`;

/** Runs the rules and the cheats, which an AI wrote from anybody's words, where they can touch nothing but the game. */
export class Sandbox {
  private frame: HTMLIFrameElement | null = null;
  private port: MessagePort | null = null;
  private cheats: Cheat[] = [];
  private at: Spot | null = null;
  private found: string[] = [];
  private round = 0;
  private waiting = 0;
  private asked = 0;

  constructor(
    private readonly rules: string,
    private readonly onFrame: (frame: Frame, fresh: boolean) => void,
    private readonly onStuck: (cheat: string) => void,
  ) {}

  /** The world as it should be. Adding a cheat keeps the running world. Any other change builds a new world and puts the player where they stood. */
  set(cheats: Cheat[], anew: boolean) {
    const before = this.cheats;
    const grown = !anew && this.port !== null && cheats.length > before.length && before.every((c, i) => c.id === cheats[i].id);
    const same = !anew && this.port !== null && cheats.length === before.length && before.every((c, i) => c.id === cheats[i].id);
    this.cheats = cheats;
    if (same) return;
    if (anew) {
      this.at = null;
      this.found = [];
    }
    if (grown) this.port!.postMessage({ type: 'cheats', cheats: cheats.slice(before.length) });
    else if (this.port) this.makeWorld();
    else this.open();
  }

  /** Asks for the next moment, unless the last one is still being worked out. */
  step(dt: number, moves: Moves): boolean {
    if (!this.port) return false;
    const now = performance.now();
    if (this.waiting) {
      if (now - this.asked > LOST_AFTER) this.lose();
      return false;
    }
    this.waiting = 1;
    this.asked = now;
    this.port.postMessage({ type: 'step', dt, moves });
    return true;
  }

  /** Time the page spent hidden doesn't count against a cheat. */
  rest() {
    this.asked = performance.now();
  }

  close() {
    this.port?.close();
    this.port = null;
    this.frame?.remove();
    this.frame = null;
    this.waiting = 0;
  }

  // A cheat that never finishes blocks its worker, so the worker is replaced. The newest cheat is the likeliest cause
  private lose() {
    const stuck = this.cheats.at(-1);
    this.close();
    this.cheats = this.cheats.slice(0, -1);
    this.open();
    if (stuck) this.onStuck(stuck.id);
  }

  private makeWorld() {
    this.round++;
    this.port!.postMessage({ type: 'world', round: this.round, cheats: this.cheats, found: this.found, at: this.at });
  }

  private open() {
    this.frame?.remove();
    const frame = document.createElement('iframe');
    frame.setAttribute('sandbox', 'allow-scripts');
    frame.title = 'Game rules';
    frame.style.display = 'none';
    frame.srcdoc = PAGE;
    const channel = new MessageChannel();
    let shown = 0;
    channel.port1.onmessage = ({ data }: MessageEvent<Told>) => {
      this.waiting = 0;
      if (data.round !== this.round) return;
      this.at = data.at;
      this.found = data.found;
      this.onFrame(data.frame, data.round !== shown);
      shown = data.round;
    };
    frame.addEventListener('load', () => {
      if (this.frame !== frame) return;
      frame.contentWindow!.postMessage(this.rules + WORKER, '*', [channel.port2]);
      this.port = channel.port1;
      this.makeWorld();
    });
    this.frame = frame;
    document.body.appendChild(frame);
  }
}
