import { BRASS, BRASS_DARK, CHAIR, CREAM, HAIR, INK, MUTED, NIGHT, SKIN, STONE_DARK, WALNUT, WALNUT_DARK, WALNUT_LIGHT } from './palette';

export interface SeatInfo {
  key: string;
  name: string;
  role: string;
  cloth: string;
}

export interface TableState {
  stage: string;
  card: string;
  speaker: string;
  to: string;
  speaking: boolean;
  listening: boolean;
  stances: number[];
  hasStances: boolean;
  seats: SeatInfo[];
  samples: string[];
}

/** What moves of one adviser from frame to frame. */
interface Body {
  /** Where the head looks, in radians, in the page's own directions. */
  gaze: number;
  lean: number;
  glow: number;
  /** The stance the stones show, the one before it, and how far the change has come, 0 to 1. */
  stance: number;
  before: number;
  change: number;
  /** When an idle adviser next looks somewhere else, and where. */
  nextLook: number;
  look: number;
  hand: number;
}

const TAU = Math.PI * 2;

/** The table is drawn in a square of this many units, which is then fitted to the canvas. */
const WORLD = 1000;
const TABLE = 262;
const RING = 350;
const TRAY = 186;

/** Where the person sits: at the bottom of the picture, between two advisers. */
const YOU = { x: 0, y: TABLE + 150 };

const ease = (t: number) => 1 - (1 - t) ** 3;
const mix = (a: number, b: number, t: number) => a + (b - a) * t;

function turn(from: number, to: number, most: number): number {
  let d = (to - from) % TAU;
  if (d > Math.PI) d -= TAU;
  if (d < -Math.PI) d += TAU;
  return from + Math.max(-most, Math.min(most, d));
}

/** The picture of the table from above. It only draws: who speaks, who is answered and where everybody stands are the server's. */
export class Scene {
  state: TableState = { stage: 'idle', card: '', speaker: '', to: '', speaking: false, listening: false, stances: [0, 0, 0, 0, 0], hasStances: false, seats: [], samples: [] };

  /** How loud the speaker is now, 0 to 1, or null when no voice is playing on this page. */
  heard: () => number | null = () => null;

  private readonly ctx: CanvasRenderingContext2D;
  private readonly bodies: Body[] = [];
  private lamp = { x: 0, y: 0 };
  private level = 0;
  private listen = 0;
  private sampleAt = 0;
  private cardShown = '';
  private cardBefore = '';
  private cardChange = 1;
  private pulse = -1;
  private pulseSeat = -1;
  private pixels = Math.min(window.devicePixelRatio || 1, 2);
  private slow = 0;

  constructor(private readonly canvas: HTMLCanvasElement) {
    this.ctx = canvas.getContext('2d')!;
  }

  /** A change of mind: the tray of that adviser rings once. */
  moved(key: string, now: number) {
    this.pulseSeat = this.state.seats.findIndex((s) => s.key === key);
    this.pulse = now;
  }

  private seatAngle(i: number): number {
    return -Math.PI / 2 + (i * TAU) / 5;
  }

  private seatAt(i: number, radius: number): { x: number; y: number } {
    const a = this.seatAngle(i);
    return { x: Math.cos(a) * radius, y: Math.sin(a) * radius };
  }

  private body(i: number, now: number): Body {
    while (this.bodies.length <= i) {
      const a = this.seatAngle(this.bodies.length) + Math.PI;
      this.bodies.push({ gaze: a, lean: 0, glow: 0, stance: 0, before: 0, change: 1, nextLook: now + 1 + this.bodies.length * 0.7, look: a, hand: 0 });
    }
    return this.bodies[i];
  }

  draw(now: number, dt: number) {
    const { canvas, ctx, state } = this;
    const wide = canvas.clientWidth;
    const high = canvas.clientHeight;
    if (wide < 10 || high < 10) return;

    // A machine that cannot keep up gets fewer pixels
    this.slow = dt > 0.03 ? this.slow + 1 : Math.max(0, this.slow - 0.2);
    if (this.slow > 40 && this.pixels > 1) {
      this.pixels = 1;
      this.slow = 0;
    }
    const pixels = this.pixels;
    if (canvas.width !== Math.round(wide * pixels) || canvas.height !== Math.round(high * pixels)) {
      canvas.width = Math.round(wide * pixels);
      canvas.height = Math.round(high * pixels);
    }

    const isSmall = Math.min(wide, high) < 520;
    // On a small page the names sit closer and the table fills more of it
    const reach = isSmall ? 900 : WORLD - 10;
    const scale = Math.min(wide / reach, high / reach);
    ctx.setTransform(pixels, 0, 0, pixels, 0, 0);
    ctx.fillStyle = NIGHT;
    ctx.fillRect(0, 0, wide, high);
    ctx.save();
    ctx.translate(wide / 2, high / 2 + (isSmall ? 4 : 0));
    ctx.scale(scale, scale);

    const speaker = state.speaking ? state.seats.findIndex((s) => s.key === state.speaker) : -1;
    const answered = state.to === 'you' ? -2 : state.seats.findIndex((s) => s.key === state.to);
    const heard = this.heard();
    // Without a voice on this page, the speaker still moves as people do when they talk
    const voice = speaker < 0 ? 0 : heard ?? 0.35 + 0.3 * Math.sin(now * 9) * Math.sin(now * 2.3);
    this.level = mix(this.level, voice, Math.min(1, dt * 14));
    this.listen = mix(this.listen, state.listening ? 1 : 0, Math.min(1, dt * 6));

    const target = speaker >= 0 ? this.seatAt(speaker, TABLE * 0.45) : state.listening ? { x: 0, y: TABLE * 0.5 } : { x: 0, y: 0 };
    this.lamp.x = mix(this.lamp.x, target.x, Math.min(1, dt * 2.2));
    this.lamp.y = mix(this.lamp.y, target.y, Math.min(1, dt * 2.2));

    this.floor(now);
    this.chairs();
    this.tabletop(now, speaker);
    this.things();
    this.place(now);
    this.card(now, dt, isSmall);

    for (let i = 0; i < state.seats.length; i++) {
      this.tray(i, now, dt);
    }
    if (speaker >= 0 && answered !== -1 && answered !== speaker) {
      this.thread(speaker, answered, now);
    }
    for (let i = 0; i < state.seats.length; i++) {
      this.adviser(i, now, dt, speaker, answered);
    }
    for (let i = 0; i < state.seats.length; i++) {
      this.plate(i, speaker, isSmall, scale);
    }
    ctx.restore();
  }


  private floor(now: number) {
    const { ctx } = this;
    const glow = ctx.createRadialGradient(this.lamp.x * 0.4, this.lamp.y * 0.4, TABLE * 0.6, 0, 0, WORLD * 0.62);
    glow.addColorStop(0, 'rgba(243,233,214,0.10)');
    glow.addColorStop(0.5, 'rgba(243,233,214,0.035)');
    glow.addColorStop(1, 'rgba(243,233,214,0)');
    ctx.fillStyle = glow;
    ctx.fillRect(-WORLD, -WORLD, WORLD * 2, WORLD * 2);
    void now;
  }

  private chairs() {
    const { ctx, state } = this;
    for (let i = 0; i < state.seats.length; i++) {
      const at = this.seatAt(i, RING + 34);
      ctx.save();
      ctx.translate(at.x, at.y);
      ctx.rotate(this.seatAngle(i) + Math.PI / 2);
      ctx.fillStyle = CHAIR;
      this.round(-78, -34, 156, 82, 34);
      ctx.fill();
      ctx.restore();
    }
  }

  private tabletop(now: number, speaker: number) {
    const { ctx } = this;
    // The shadow the table throws on the floor
    ctx.fillStyle = 'rgba(0,0,0,0.45)';
    ctx.beginPath();
    ctx.ellipse(0, 14, TABLE + 16, TABLE + 16, 0, 0, TAU);
    ctx.fill();

    ctx.fillStyle = WALNUT_DARK;
    ctx.beginPath();
    ctx.arc(0, 0, TABLE, 0, TAU);
    ctx.fill();

    const wood = ctx.createRadialGradient(this.lamp.x, this.lamp.y, 20, 0, 0, TABLE);
    wood.addColorStop(0, WALNUT_LIGHT);
    wood.addColorStop(0.55, WALNUT);
    wood.addColorStop(1, WALNUT_DARK);
    ctx.fillStyle = wood;
    ctx.beginPath();
    ctx.arc(0, 0, TABLE - 9, 0, TAU);
    ctx.fill();

    // The grain: rings that are not quite round
    ctx.save();
    ctx.beginPath();
    ctx.arc(0, 0, TABLE - 9, 0, TAU);
    ctx.clip();
    ctx.lineWidth = 1.6;
    for (let r = 26; r < TABLE + 60; r += 21) {
      ctx.strokeStyle = `rgba(40,22,12,${0.1 + 0.05 * Math.sin(r)})`;
      ctx.beginPath();
      ctx.ellipse(-60 + Math.sin(r * 0.7) * 16, 34 + Math.cos(r * 0.4) * 12, r * 1.25, r * 0.82, 0.35, 0, TAU);
      ctx.stroke();
    }
    ctx.restore();

    // The lamp's pool of light, which goes to whoever speaks
    const pool = ctx.createRadialGradient(this.lamp.x, this.lamp.y, 0, this.lamp.x, this.lamp.y, TABLE * 1.05);
    const bright = 0.2 + (speaker >= 0 ? this.level * 0.08 : 0) + 0.02 * Math.sin(now * 0.7);
    pool.addColorStop(0, `rgba(255,236,196,${bright})`);
    pool.addColorStop(0.6, 'rgba(255,236,196,0.05)');
    pool.addColorStop(1, 'rgba(255,236,196,0)');
    ctx.fillStyle = pool;
    ctx.beginPath();
    ctx.arc(0, 0, TABLE - 9, 0, TAU);
    ctx.fill();

    ctx.strokeStyle = 'rgba(217,164,65,0.35)';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.arc(0, 0, TABLE - 20, 0, TAU);
    ctx.stroke();
  }

  /** What a long evening leaves on a table: a cup by each adviser, and a few sheets of paper. */
  private things() {
    const { ctx, state } = this;
    for (let i = 0; i < state.seats.length; i++) {
      const a = this.seatAngle(i);
      // Nothing lies where the person's own notebook is, at the bottom of the table
      const turn = i === 2 ? -0.42 : 0.42;
      const cup = { x: Math.cos(a + turn) * 214, y: Math.sin(a + turn) * 214 };
      ctx.fillStyle = 'rgba(0,0,0,0.3)';
      ctx.beginPath();
      ctx.arc(cup.x + 2, cup.y + 4, 19, 0, TAU);
      ctx.fill();
      ctx.fillStyle = '#E4D8C0';
      ctx.beginPath();
      ctx.arc(cup.x, cup.y, 18, 0, TAU);
      ctx.fill();
      ctx.fillStyle = CREAM;
      ctx.beginPath();
      ctx.arc(cup.x, cup.y, 12.5, 0, TAU);
      ctx.fill();
      // Coffee for three of them, and water for the others
      ctx.fillStyle = i % 2 === 0 ? '#3A2416' : '#B9D3D6';
      ctx.beginPath();
      ctx.arc(cup.x, cup.y, 9.5, 0, TAU);
      ctx.fill();

      if (i === 2 || i === 3) continue;
      const sheet = { x: Math.cos(a - 0.4) * 206, y: Math.sin(a - 0.4) * 206 };
      ctx.save();
      ctx.translate(sheet.x, sheet.y);
      ctx.rotate(a + Math.PI / 2 + (i % 2 === 0 ? 0.18 : -0.12));
      ctx.fillStyle = 'rgba(0,0,0,0.25)';
      this.round(-19, -25, 42, 54, 2);
      ctx.fill();
      ctx.fillStyle = '#E9DEC8';
      this.round(-21, -28, 42, 54, 2);
      ctx.fill();
      ctx.strokeStyle = 'rgba(20,23,28,0.28)';
      ctx.lineWidth = 2;
      for (let k = 0; k < 4; k++) {
        ctx.beginPath();
        ctx.moveTo(-14, -18 + k * 10);
        ctx.lineTo(8 + ((i + k) % 3) * 3, -18 + k * 10);
        ctx.stroke();
      }
      ctx.restore();
    }
  }

  /** The person's own place at the table: a notebook and a pen, and a ring that opens when the table listens to them. */
  private place(now: number) {
    const { ctx } = this;
    const y = TABLE - 62;
    ctx.save();
    ctx.translate(0, y);
    if (this.listen > 0.01) {
      for (let k = 0; k < 3; k++) {
        const t = (now * 0.9 + k / 3) % 1;
        ctx.strokeStyle = `rgba(243,207,122,${(1 - t) * 0.9 * this.listen})`;
        ctx.lineWidth = 4.5;
        ctx.beginPath();
        ctx.ellipse(0, 8, 50 + t * 80, 30 + t * 46, 0, 0, TAU);
        ctx.stroke();
      }
    }
    ctx.rotate(-0.06);
    ctx.fillStyle = 'rgba(0,0,0,0.3)';
    this.round(-37, -23, 78, 54, 5);
    ctx.fill();
    ctx.fillStyle = INK;
    this.round(-40, -27, 78, 54, 5);
    ctx.fill();
    ctx.fillStyle = CREAM;
    this.round(-36, -24, 34, 48, 2);
    ctx.fill();
    this.round(2, -24, 32, 48, 2);
    ctx.fill();
    ctx.strokeStyle = 'rgba(20,23,28,0.35)';
    ctx.lineWidth = 1.5;
    for (let k = 0; k < 4; k++) {
      ctx.beginPath();
      ctx.moveTo(-31, -14 + k * 9);
      ctx.lineTo(-7 - (k % 2) * 6, -14 + k * 9);
      ctx.stroke();
    }
    ctx.rotate(0.5);
    ctx.fillStyle = BRASS;
    this.round(40, -30, 7, 52, 3);
    ctx.fill();
    ctx.restore();
  }

  /** The decision on a sheet of paper in the middle. A table that waits turns over the ready decisions. */
  private card(now: number, dt: number, isSmall: boolean) {
    const { state } = this;
    let words = state.card;
    if (!words && state.samples.length > 0) {
      if (this.sampleAt === 0) this.sampleAt = now;
      words = state.samples[Math.floor((now - this.sampleAt) / 5.5) % state.samples.length];
    }
    if (words !== this.cardShown) {
      this.cardBefore = this.cardShown;
      this.cardShown = words;
      this.cardChange = 0;
    }
    this.cardChange = Math.min(1, this.cardChange + dt * 2.2);
    const t = ease(this.cardChange);
    if (this.cardBefore && t < 1) {
      this.sheet(this.cardBefore, 1 - t, -0.07 - t * 0.5, -t * 60, isSmall);
    }
    if (this.cardShown) {
      this.sheet(this.cardShown, t, -0.07 + (1 - t) * 0.4, (1 - t) * 40, isSmall);
    }
  }

  /** On a small page the letters would be too small to read, and the decision is in the panel below, so the sheet only shows that something is written on it. */
  private sheet(words: string, alpha: number, angle: number, shift: number, isSmall: boolean) {
    const { ctx } = this;
    const wide = isSmall ? 190 : 236;
    ctx.save();
    ctx.globalAlpha = alpha;
    ctx.translate(shift, -6);
    ctx.rotate(angle);
    ctx.font = '500 21px Inter, system-ui, sans-serif';
    const lines = this.wrap(words, wide - 40, 6);
    const high = isSmall ? 132 : Math.max(96, lines.length * 27 + 44);
    ctx.fillStyle = 'rgba(0,0,0,0.3)';
    this.round(-wide / 2 + 5, -high / 2 + 7, wide, high, 4);
    ctx.fill();
    ctx.fillStyle = CREAM;
    this.round(-wide / 2, -high / 2, wide, high, 4);
    ctx.fill();
    if (isSmall) {
      ctx.strokeStyle = 'rgba(20,23,28,0.5)';
      ctx.lineWidth = 7;
      ctx.lineCap = 'round';
      const rows = Math.min(4, Math.max(2, Math.ceil(words.length / 22)));
      for (let k = 0; k < rows; k++) {
        const y = (k - (rows - 1) / 2) * 24;
        const length = k === rows - 1 ? 0.55 : 0.82 - (k % 2) * 0.1;
        ctx.beginPath();
        ctx.moveTo(-wide / 2 + 26, y);
        ctx.lineTo(-wide / 2 + 26 + (wide - 52) * length, y);
        ctx.stroke();
      }
    } else {
      ctx.fillStyle = INK;
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      lines.forEach((line, k) => ctx.fillText(line, 0, (k - (lines.length - 1) / 2) * 27));
    }
    ctx.restore();
  }

  private wrap(words: string, wide: number, most: number): string[] {
    const { ctx } = this;
    const lines: string[] = [];
    let line = '';
    for (const word of words.split(' ')) {
      const next = line ? `${line} ${word}` : word;
      if (ctx.measureText(next).width > wide && line) {
        lines.push(line);
        line = word;
      } else {
        line = next;
      }
    }
    if (line) lines.push(line);
    if (lines.length > most) {
      lines.length = most;
      lines[most - 1] = `${lines[most - 1].replace(/[.,;:!?]?$/, '')}…`;
    }
    return lines;
  }

  /** Where an adviser stands, as stones on a brass tray: light ones for, dark ones against, none while undecided. */
  private tray(i: number, now: number, dt: number) {
    const { ctx, state } = this;
    const body = this.body(i, now);
    const stance = state.hasStances ? Math.max(-2, Math.min(2, state.stances[i] ?? 0)) : 0;
    if (stance !== body.stance) {
      body.before = body.stance;
      body.stance = stance;
      body.change = 0;
    }
    body.change = Math.min(1, body.change + dt * 1.3);
    const at = this.seatAt(i, TRAY);
    const a = this.seatAngle(i);
    ctx.save();
    ctx.translate(at.x, at.y);
    ctx.globalAlpha = state.hasStances ? 1 : 0.45;

    ctx.fillStyle = 'rgba(0,0,0,0.28)';
    ctx.beginPath();
    ctx.ellipse(2, 4, 40, 40, 0, 0, TAU);
    ctx.fill();
    ctx.fillStyle = BRASS_DARK;
    ctx.beginPath();
    ctx.arc(0, 0, 36, 0, TAU);
    ctx.fill();
    ctx.strokeStyle = 'rgba(217,164,65,0.8)';
    ctx.lineWidth = 2.5;
    ctx.beginPath();
    ctx.arc(0, 0, 34.5, 0, TAU);
    ctx.stroke();

    if (i === this.pulseSeat && this.pulse >= 0) {
      const t = (now - this.pulse) / 1.3;
      if (t < 1) {
        ctx.strokeStyle = `rgba(243,207,122,${1 - t})`;
        ctx.lineWidth = 5 * (1 - t) + 1;
        ctx.beginPath();
        ctx.arc(0, 0, 38 + ease(t) * 46, 0, TAU);
        ctx.stroke();
      }
    }

    const t = ease(body.change);
    // Stones that are leaving go back to the middle of the table, and new ones come from there
    const away = { x: -Math.cos(a) * 110, y: -Math.sin(a) * 110 };
    const side = { x: -Math.sin(a), y: Math.cos(a) };
    const spot = (count: number, k: number) => (count === 1 ? { x: 0, y: 0 } : { x: side.x * (k === 0 ? -15 : 15), y: side.y * (k === 0 ? -15 : 15) });
    const isSameSide = Math.sign(body.before) === Math.sign(body.stance);
    const was = Math.abs(body.before);
    const is = Math.abs(body.stance);
    if (t < 1) {
      for (let k = 0; k < was; k++) {
        if (isSameSide && k < is) continue;
        const from = spot(was, k);
        this.stone(mix(from.x, away.x, t), mix(from.y, away.y, t), body.before > 0, 1 - t);
      }
    }
    for (let k = 0; k < is; k++) {
      const to = spot(is, k);
      if (isSameSide && k < was) {
        const from = spot(was, k);
        this.stone(mix(from.x, to.x, t), mix(from.y, to.y, t), body.stance > 0, 1);
      } else {
        this.stone(mix(away.x, to.x, t), mix(away.y, to.y, t), body.stance > 0, t);
      }
    }
    ctx.restore();
  }

  private stone(x: number, y: number, isLight: boolean, alpha: number) {
    const { ctx } = this;
    ctx.save();
    ctx.globalAlpha = Math.max(0, Math.min(1, alpha));
    ctx.fillStyle = 'rgba(0,0,0,0.35)';
    ctx.beginPath();
    ctx.ellipse(x + 1.5, y + 3, 14, 14, 0, 0, TAU);
    ctx.fill();
    const fill = ctx.createRadialGradient(x - 4, y - 5, 1, x, y, 15);
    fill.addColorStop(0, isLight ? '#FFFDF6' : '#4A505C');
    fill.addColorStop(1, isLight ? '#D9CDB4' : STONE_DARK);
    ctx.fillStyle = fill;
    ctx.beginPath();
    ctx.arc(x, y, 13.5, 0, TAU);
    ctx.fill();
    ctx.restore();
  }

  /** A thin line of light across the table from whoever speaks to whoever they answer. */
  private thread(from: number, to: number, now: number) {
    const { ctx } = this;
    const a = this.seatAt(from, TABLE - 40);
    const b = to === -2 ? { x: 0, y: TABLE - 70 } : this.seatAt(to, TABLE - 40);
    ctx.save();
    ctx.strokeStyle = `rgba(243,207,122,${0.28 + this.level * 0.3})`;
    ctx.lineWidth = 3;
    ctx.lineCap = 'round';
    ctx.setLineDash([2, 14]);
    ctx.lineDashOffset = -now * 46;
    ctx.beginPath();
    ctx.moveTo(a.x, a.y);
    ctx.quadraticCurveTo((a.x + b.x) * 0.2, (a.y + b.y) * 0.2, b.x, b.y);
    ctx.stroke();
    ctx.restore();
  }

  private adviser(i: number, now: number, dt: number, speaker: number, answered: number) {
    const { ctx, state } = this;
    const seat = state.seats[i];
    const body = this.body(i, now);
    const at = this.seatAt(i, RING);
    const inward = this.seatAngle(i) + Math.PI;
    const isSpeaker = i === speaker;

    // Where to look: at whoever one answers, at whoever speaks, at the person when the table listens, or around
    let look: number;
    const towards = (p: { x: number; y: number }) => Math.atan2(p.y - at.y, p.x - at.x);
    if (state.listening) {
      look = towards(YOU);
    } else if (isSpeaker) {
      look = answered === -2 ? towards(YOU) : answered >= 0 ? towards(this.seatAt(answered, RING)) : inward + 0.25 * Math.sin(now * 0.8 + i);
    } else if (speaker >= 0) {
      look = towards(this.seatAt(speaker, RING));
    } else {
      if (now > body.nextLook) {
        const pick = Math.sin(now * 12.9898 + i * 78.233) * 43758.5453;
        const r = pick - Math.floor(pick);
        const other = (i + 1 + Math.floor(r * 4)) % 5;
        body.look = r < 0.45 ? inward : r < 0.6 ? towards(YOU) : towards(this.seatAt(other, RING));
        body.nextLook = now + 1.6 + r * 3.4;
      }
      look = body.look;
    }
    // A head turns only so far on its shoulders
    const most = 1.15;
    let off = (look - inward) % TAU;
    if (off > Math.PI) off -= TAU;
    if (off < -Math.PI) off += TAU;
    look = inward + Math.max(-most, Math.min(most, off));
    body.gaze = turn(body.gaze, look, dt * 3.2);
    body.lean = mix(body.lean, isSpeaker ? 1 : i === answered ? 0.45 : 0, Math.min(1, dt * 4));
    body.glow = mix(body.glow, isSpeaker ? 1 : 0, Math.min(1, dt * 5));
    body.hand = mix(body.hand, isSpeaker ? this.level : 0, Math.min(1, dt * 12));

    const breath = Math.sin(now * 1.3 + i * 1.9) * 1.6;
    const lean = body.lean * 26 + (isSpeaker ? this.level * 7 : 0);

    ctx.save();
    ctx.translate(at.x, at.y);
    ctx.rotate(inward - Math.PI / 2);
    // From here on the table is "down" the page: y grows towards its middle
    ctx.translate(0, lean);

    if (body.glow > 0.02) {
      const halo = ctx.createRadialGradient(0, 10, 20, 0, 10, 150);
      halo.addColorStop(0, `rgba(255,236,196,${0.22 * body.glow})`);
      halo.addColorStop(1, 'rgba(255,236,196,0)');
      ctx.fillStyle = halo;
      ctx.beginPath();
      ctx.arc(0, 10, 150, 0, TAU);
      ctx.fill();
    }

    // Arms and hands on the table. A speaker's hands move with the voice
    const wave = isSpeaker ? Math.sin(now * 7.3) * 9 * body.hand : 0;
    const spread = 44 + body.hand * 16;
    for (const s of [-1, 1]) {
      const hx = s * spread + (s < 0 ? wave : -wave * 0.6);
      const hy = RING - TABLE + 26 - lean * 0.6 + (isSpeaker ? Math.cos(now * 5.1 + s) * 6 * body.hand : 0);
      ctx.strokeStyle = this.shade(seat.cloth, -0.18);
      ctx.lineWidth = 30;
      ctx.lineCap = 'round';
      ctx.beginPath();
      ctx.moveTo(s * 60, 6);
      ctx.quadraticCurveTo(s * 74, 58, hx, hy - 12);
      ctx.stroke();
      ctx.fillStyle = SKIN[i % SKIN.length];
      ctx.beginPath();
      ctx.arc(hx, hy, 14, 0, TAU);
      ctx.fill();
    }

    // Shoulders
    ctx.fillStyle = 'rgba(0,0,0,0.3)';
    ctx.beginPath();
    ctx.ellipse(0, 9, 84 + breath, 41, 0, 0, TAU);
    ctx.fill();
    const cloth = ctx.createLinearGradient(0, -34, 0, 38);
    cloth.addColorStop(0, this.shade(seat.cloth, -0.22));
    cloth.addColorStop(1, this.shade(seat.cloth, 0.06));
    ctx.fillStyle = cloth;
    ctx.beginPath();
    ctx.ellipse(0, 0, 82 + breath, 39, 0, 0, TAU);
    ctx.fill();

    // The head, turned to whoever it looks at
    ctx.save();
    ctx.translate(0, 8);
    ctx.rotate(body.gaze - inward);
    ctx.fillStyle = 'rgba(0,0,0,0.28)';
    ctx.beginPath();
    ctx.arc(1, 5, 31, 0, TAU);
    ctx.fill();
    this.hair(i, true);
    ctx.fillStyle = SKIN[i % SKIN.length];
    ctx.beginPath();
    ctx.arc(0, 0, 28, 0, TAU);
    ctx.fill();
    // The nose shows which way the head looks
    ctx.beginPath();
    ctx.ellipse(0, 28, 6.5, 8, 0, 0, TAU);
    ctx.fill();
    this.hair(i, false);
    ctx.restore();

    // The voice, as arcs towards the table
    if (isSpeaker && this.level > 0.04) {
      ctx.save();
      ctx.translate(0, 8);
      ctx.rotate(body.gaze - inward);
      ctx.lineCap = 'round';
      for (let k = 0; k < 3; k++) {
        ctx.strokeStyle = `rgba(243,207,122,${Math.max(0, this.level * 1.4 - k * 0.3) * 0.75})`;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.arc(0, 0, 50 + k * 15 + this.level * 8, Math.PI / 2 - 0.5, Math.PI / 2 + 0.5);
        ctx.stroke();
      }
      ctx.restore();
    }
    ctx.restore();
  }

  /** Five heads of hair, so that nobody is told apart by a colour alone. */
  private hair(i: number, isUnder: boolean) {
    const { ctx } = this;
    ctx.fillStyle = HAIR[i % HAIR.length];
    const kind = i % 5;
    if (isUnder) {
      if (kind === 1) {
        // A bun
        ctx.beginPath();
        ctx.arc(0, -30, 15, 0, TAU);
        ctx.fill();
      } else if (kind === 3) {
        // Long hair over the shoulders
        ctx.beginPath();
        ctx.ellipse(0, -14, 35, 34, 0, 0, TAU);
        ctx.fill();
      }
      return;
    }
    ctx.beginPath();
    if (kind === 0) {
      // Thin on top, grey at the sides
      ctx.arc(0, 0, 29, Math.PI * 1.02, Math.PI * 1.98);
      ctx.arc(0, 2, 22, Math.PI * 1.98, Math.PI * 1.02, true);
    } else if (kind === 2) {
      // Short and dark
      ctx.arc(0, 0, 29.5, Math.PI * 0.94, Math.PI * 2.06);
      ctx.quadraticCurveTo(0, 14, -29, 6);
    } else if (kind === 4) {
      // Swept to one side
      ctx.arc(0, 0, 30, Math.PI * 0.86, Math.PI * 2.02);
      ctx.quadraticCurveTo(6, 2, -27, 15);
    } else {
      ctx.arc(0, 0, 29.5, Math.PI * 0.98, Math.PI * 2.02);
      ctx.quadraticCurveTo(0, 8, -29, 2);
    }
    ctx.fill();
  }

  /** The adviser's name beside the chair, upright wherever the chair is. */
  private plate(i: number, speaker: number, isSmall: boolean, scale: number) {
    const { ctx, state } = this;
    const seat = state.seats[i];
    const a = this.seatAngle(i);
    const at = this.seatAt(i, RING);
    // The letters keep a size that can be read, however small the table is drawn
    const nameSize = Math.max(30, 13 / scale);
    const roleSize = Math.max(19, 10.5 / scale);
    const isTop = Math.abs(Math.cos(a)) < 0.3;
    const side = isTop ? 1 : Math.sign(Math.cos(a));
    const isLow = Math.sin(a) > 0;
    // Beside the head at the top of the table, above the chair at its sides, and below the chair at the bottom
    const x = at.x + side * (isTop ? 116 : isLow ? 34 : 44);
    const y = isTop ? at.y - 24 : isLow ? at.y + 112 + nameSize * 0.2 : at.y - 108 - nameSize * (isSmall ? 0.2 : 1.1);
    ctx.save();
    ctx.textAlign = isTop ? 'left' : 'center';
    ctx.textBaseline = 'middle';
    ctx.font = `600 ${nameSize}px Sora, system-ui, sans-serif`;
    ctx.fillStyle = seat.cloth;
    ctx.globalAlpha = speaker < 0 || speaker === i ? 1 : 0.62;
    ctx.fillText(seat.name, x, y);
    if (!isSmall) {
      ctx.font = `400 ${roleSize}px Inter, system-ui, sans-serif`;
      ctx.fillStyle = MUTED;
      ctx.fillText(seat.role, x, y + nameSize * 0.95);
    }
    ctx.restore();
  }

  private round(x: number, y: number, w: number, h: number, r: number) {
    const { ctx } = this;
    ctx.beginPath();
    ctx.roundRect(x, y, w, h, r);
  }

  /** A colour made lighter (above zero) or darker. */
  private shade(hex: string, by: number): string {
    const n = parseInt(hex.slice(1), 16);
    const part = (v: number) => Math.round(Math.max(0, Math.min(255, by > 0 ? v + (255 - v) * by : v * (1 + by))));
    return `rgb(${part((n >> 16) & 255)},${part((n >> 8) & 255)},${part(n & 255)})`;
  }
}
