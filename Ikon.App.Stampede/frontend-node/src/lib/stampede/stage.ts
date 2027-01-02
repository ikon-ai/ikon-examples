import { BOX_H, BOX_W, CARD, FRAMES, INK, PAPER, TEAM_INKS, TEAM_WORDS, stampOf } from './animals';
import type { Clock } from './clock';
import type { Sounds } from './sounds';
import {
  BEAT,
  BEAT_DARK_FROM,
  BEAT_DARK_UNTIL,
  BEAT_FROM,
  BEAT_PERIOD,
  BEAT_UNTIL,
  FINAL,
  GATES,
  GATE_APART,
  GATE_FIRST,
  HOW_TO,
  INTRO,
  LOBBY,
  MUSTER,
  MUSTER_SHARE,
  PLAY,
  RATE,
  RESULT,
  ROPE,
  ROUND_NAMES,
  RUN,
  SIDE_NAMES,
  SPECIES_NAMES,
  TEAM_NAMES,
  ordinal,
  placeOf,
  readPoints,
  shownName,
  sideOf,
  type Member,
  type State,
} from './wire';

/** The sheet is drawn as if it were this large, and scaled to the canvas. */
const W = 1920;
const H = 1080;

/** The ground line of an animal in its box. */
const FEET = 78;

const HEAD = '"Bowlby One", "Arial Black", sans-serif';
const BODY = 'Archivo, "Helvetica Neue", Arial, sans-serif';

/** Where the middle of the field of the run is, and how far the herd goes up and down from it. */
const RUN_MID = 515;
const RUN_REACH = 290;
const RUN_HERD_X = 600;
/** Pixels that a fence comes closer in one server step. */
const RUN_PACE = 14;

const ROPE_Y = 520;
const ROPE_REACH = 430;

/** The four columns of the teams, as wide as the boxes at the bottom of the sheet. */
const COLUMN_X = (team: number) => 70 + team * 450;
const COLUMN_W = 430;
const STRIP_Y = 968;

export interface Scene {
  /** "front" for the page without a room, "host" and "watch" for a hall's big screens. */
  mode: string;
  code: string;
  state: State | null;
  herd: Member[];
  /** Goes up when the herd has changed. */
  herdVersion: number;
  points: Uint8Array;
  /** The three animals with the most points, as they were when the points came. A place can change hands afterwards. */
  best: Member[];
  /** The commentator's line, and when it came. */
  call: { text: string; at: number } | null;
  /** The place of the animal that this screen's keys steer, or -1. */
  me: number;
}

interface Critter {
  member: Member;
  /** 0 to 1, always the same for the same place. */
  seed: number;
  seed2: number;
  /** Its number among all, and among its team. */
  index: number;
  rank: number;
  x: number;
  y: number;
  tx: number;
  ty: number;
  size: number;
  face: number;
  /** Leaning back on the rope, in radians. */
  lean: number;
  isRunning: boolean;
  /** Lifted off the ground, in pixels. */
  lift: number;
  bornAt: number;
  /** When its name came. */
  namedAt: number;
  isPlaced: boolean;
}

const chance = (a: number, b: number) => {
  let x = (Math.imul(a + 1, 2654435761) + Math.imul(b + 7, 40503)) >>> 0;
  x ^= x >>> 15;
  x = Math.imul(x, 2246822519) >>> 0;
  x ^= x >>> 13;
  return (x >>> 8) / 16777216;
};

const ease = (t: number) => 1 - (1 - Math.min(1, Math.max(0, t))) ** 3;

/** Draws the big screen: one sheet of kraft paper on which everything is stamped in ink. */
export class Stage {
  private readonly c: CanvasRenderingContext2D;
  private paper: HTMLCanvasElement | null = null;
  private scale = 1;
  private readonly critters = new Map<number, Critter>();
  private teams: Critter[][] = [[], [], [], []];
  private all: Critter[] = [];
  private seenVersion = -1;
  private last = 0;
  private lastThump = 0;

  // What has been seen of the game, to notice what is new
  private seenPhase = -1;
  private seenRound = -1;
  private seenNext = 0;
  private seenLead = -1;
  private seenPlaces = 0;
  private seenBeat = -1;
  private seenCount = 4;
  /** For each fence that the herd has reached: whether it got through. */
  private gates: boolean[] = [];
  private stampText = '';
  private stampAt = -10;
  private stampInk = INK;
  private stampFor = 1.5;
  /** When the phase that is on began, on this page's clock. */
  private phaseAt = 0;
  private shownScores = [0, 0, 0, 0];
  private confetti: { x: number; y: number; v: number; turn: number; team: number; species: number }[] = [];

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly clock: Clock,
    private readonly sounds: Sounds,
  ) {
    this.c = canvas.getContext('2d')!;
  }

  /** Fits the canvas to its box. */
  resize() {
    const box = this.canvas.getBoundingClientRect();
    const dense = Math.min(window.devicePixelRatio || 1, 2);
    const wide = Math.max(2, Math.min(2880, Math.round(box.width * dense)));
    const high = Math.max(2, Math.round((wide * H) / W));
    if (this.canvas.width === wide && this.canvas.height === high) return;
    this.canvas.width = wide;
    this.canvas.height = high;
    this.scale = wide / W;
    this.paper = this.makePaper(wide, high);
  }

  private makePaper(wide: number, high: number) {
    const sheet = document.createElement('canvas');
    sheet.width = wide;
    sheet.height = high;
    const c = sheet.getContext('2d')!;
    c.fillStyle = PAPER;
    c.fillRect(0, 0, wide, high);
    const k = wide / W;
    // The grain of kraft paper: light and dark specks, and a few fibres
    for (let i = 0; i < 5200; i++) {
      const dark = chance(i, 1) < 0.55;
      c.fillStyle = dark ? `rgba(92,60,32,${0.04 + 0.07 * chance(i, 2)})` : `rgba(255,248,226,${0.05 + 0.1 * chance(i, 3)})`;
      c.fillRect(chance(i, 4) * wide, chance(i, 5) * high, (1 + 2.4 * chance(i, 6)) * k, (1 + 1.6 * chance(i, 7)) * k);
    }
    c.strokeStyle = 'rgba(92,60,32,0.07)';
    c.lineWidth = k;
    for (let i = 0; i < 160; i++) {
      const [x, y, turn] = [chance(i, 8) * wide, chance(i, 9) * high, chance(i, 10) * Math.PI];
      c.beginPath();
      c.moveTo(x, y);
      c.lineTo(x + Math.cos(turn) * 34 * k, y + Math.sin(turn) * 34 * k);
      c.stroke();
    }
    const shade = c.createRadialGradient(wide / 2, high / 2, high * 0.45, wide / 2, high / 2, wide * 0.72);
    shade.addColorStop(0, 'rgba(60,36,16,0)');
    shade.addColorStop(1, 'rgba(60,36,16,0.2)');
    c.fillStyle = shade;
    c.fillRect(0, 0, wide, high);
    // The frame of a printed sheet
    c.strokeStyle = INK;
    c.lineWidth = 5 * k;
    c.strokeRect(26 * k, 26 * k, wide - 52 * k, high - 52 * k);
    c.lineWidth = 1.5 * k;
    c.strokeRect(38 * k, 38 * k, wide - 76 * k, high - 76 * k);
    return sheet;
  }

  // ── The herd ───────────────────────────────────────────────────────────────

  private meet(scene: Scene, now: number) {
    if (scene.herdVersion === this.seenVersion) return;
    const isFirst = this.seenVersion < 0;
    this.seenVersion = scene.herdVersion;
    const here = new Set<number>();
    for (const member of scene.herd) {
      if (!member.isHere) continue;
      here.add(member.place);
      const known = this.critters.get(member.place);
      if (known && known.member.team === member.team && known.member.species === member.species) {
        if (known.member.name !== member.name) known.namedAt = now;
        known.member = member;
        continue;
      }
      const critter: Critter = {
        member,
        seed: chance(member.place, 11),
        seed2: chance(member.place, 12),
        index: 0,
        rank: 0,
        x: 0,
        y: 0,
        tx: 0,
        ty: 0,
        size: 0.5,
        face: 1,
        lean: 0,
        isRunning: false,
        lift: 0,
        // The animals that were there before this screen opened are not stamped again
        bornAt: isFirst ? -10 : now,
        namedAt: isFirst ? -10 : now,
        isPlaced: false,
      };
      this.critters.set(member.place, critter);
    }
    for (const place of [...this.critters.keys()]) {
      if (!here.has(place)) this.critters.delete(place);
    }
    this.all = [...this.critters.values()].sort((a, b) => a.member.place - b.member.place);
    this.teams = [0, 1, 2, 3].map((team) => this.all.filter((c) => c.member.team === team));
    this.all.forEach((c, i) => (c.index = i));
    this.teams.forEach((team) => team.forEach((c, i) => (c.rank = i)));
  }

  /** Puts animals in rows in a box, as large as fits. */
  private rows(list: Critter[], x: number, y: number, wide: number, high: number, most: number, jitter = 0) {
    const count = Math.max(1, list.length);
    const cols = Math.max(1, Math.ceil(Math.sqrt((count * wide * BOX_H) / (high * BOX_W))));
    const rows = Math.ceil(count / cols);
    const size = Math.min(most, (wide / cols / BOX_W) * 0.96, (high / rows / BOX_H) * 0.92);
    list.forEach((c, i) => {
      const [col, row] = [i % cols, Math.floor(i / cols)];
      c.tx = x + ((col + 0.5) * wide) / cols + (c.seed - 0.5) * jitter * size;
      c.ty = y + ((row + 1) * high) / rows - (high / rows - BOX_H * size) * 0.3 + (c.seed2 - 0.5) * jitter * 0.6 * size;
      c.size = size;
    });
    return { size, cols, rows };
  }

  /** Where each animal stands in the round of this kind. */
  private arrange(kind: number, state: State | null, isLive: boolean, at: number, t: number) {
    const count = this.all.length;
    const small = count > 220 ? 0.4 : count > 90 ? 0.52 : count > 30 ? 0.66 : 0.9;
    for (const c of this.all) {
      c.face = 1;
      c.lean = 0;
      c.isRunning = false;
      c.lift = 0;
    }
    if (kind === RUN) {
      const run = isLive ? state?.run : undefined;
      const lead = run ? Math.max(0, Math.min(1.5, this.clock.now() - state!.tick)) / RATE : 0;
      const y = RUN_MID + Math.max(-1, Math.min(1, (run?.x ?? 0) + (run?.v ?? 0) * lead)) * RUN_REACH;
      const [rx, ry] = [170 + Math.min(230, count * 0.9), 26 + Math.min(44, count * 0.13)];
      for (const c of this.all) {
        // A rough oval of animals, spread evenly
        const [far, turn] = [Math.sqrt(c.seed), c.seed2 * Math.PI * 2];
        c.tx = RUN_HERD_X + Math.cos(turn) * far * rx + Math.sin(t * 1.3 + c.seed * 40) * 6;
        c.ty = y + Math.sin(turn) * far * ry + FEET * small * 0.5;
        c.size = small;
        c.isRunning = true;
      }
    } else if (kind === ROPE) {
      const rope = isLive ? state?.rope : undefined;
      const knot = W / 2 + (rope?.knot ?? 0) * ROPE_REACH;
      const big = count > 220 ? 0.5 : count > 90 ? 0.62 : count > 30 ? 0.78 : 1;
      this.teams.forEach((team, t4) => {
        const side = sideOf(t4);
        const away = side === 0 ? -1 : 1;
        const isAbove = t4 % 2 === 0;
        const rows = Math.max(1, Math.min(8, Math.ceil(team.length / 9)));
        const cols = Math.ceil(team.length / rows);
        // Never so long a line that it leaves the sheet when the knot is at the far line
        const apart = Math.min(BOX_W * big * 0.8, 400 / Math.max(1, cols));
        const pull = rope?.pull[side] ?? 0;
        team.forEach((c, i) => {
          const [col, row] = [Math.floor(i / rows), i % rows];
          const tug = Math.sin(t * (6 + pull * 2.2) + c.seed * 9) * Math.min(7, pull * 1.6);
          c.tx = knot + away * (110 + col * apart + (row % 2) * apart * 0.4) + tug * away;
          c.ty = ROPE_Y + (isAbove ? -1 : 1) * (22 + row * BOX_H * big * 0.5) + (isAbove ? 0 : FEET * big);
          c.size = big;
          c.face = away;
          c.lean = 0.12 + Math.min(0.16, pull * 0.025);
        });
      });
    } else if (kind === BEAT) {
      const sorted = [...this.all].sort((a, b) => a.member.team - b.member.team || a.rank - b.rank);
      this.rows(sorted, 130, 440, 1660, 420, 1.2);
      if (isLive && state?.beat) {
        const mean = state.beat.settled > BEAT_FROM ? state.beat.mean / 100 : 0.6;
        const beat = Math.floor(at / BEAT_PERIOD);
        for (const c of sorted) {
          // As many hop on the beat as the herd's share that was on it. Of the rest, half hop a little off the beat and half stand still
          const isOn = chance(c.member.place, beat) < mean;
          const late = isOn ? 0 : (chance(c.member.place, beat + 99) - 0.3) * 0.5;
          const since = (at - beat * BEAT_PERIOD) / RATE - late;
          const isIn = isOn || chance(c.member.place, beat + 5) < 0.5;
          c.lift = isIn && since > 0 && since < 0.32 ? Math.sin((since / 0.32) * Math.PI) * 30 * c.size : 0;
        }
      }
    } else if (kind === MUSTER) {
      const muster = isLive ? state?.muster : undefined;
      this.teams.forEach((team, t4) => {
        const inside = Math.round(((muster?.held[t4] ?? 0) / 100) * team.length);
        const isDone = (muster?.place[t4] ?? 0) > 0;
        const [x, y, wide, high] = [COLUMN_X(t4) + 16, 430, COLUMN_W - 32, 290];
        const fit = this.rows(team, x, y, wide, high, 0.95);
        team.forEach((c, i) => {
          if (i < inside || isDone) return;
          // Those who have not found their team yet wander outside the pens
          const drift = t * (0.12 + c.seed * 0.14) + c.seed2 * 20;
          c.tx = 150 + ((c.seed * 1620 + Math.sin(drift) * 260 + 1620) % 1620);
          // Half of them above the pens and half below
          c.ty = (c.rank % 2 === 0 ? 190 + c.seed2 * 90 : 815 + c.seed2 * 60) + Math.sin(drift * 1.7) * 10;
          c.size = Math.min(fit.size, small);
          c.face = Math.cos(drift) > 0 ? 1 : -1;
          c.isRunning = true;
        });
      });
    }
  }

  /** The teams above their columns, on top of the bars of the result. */
  private gather(tops: number[]) {
    const count = this.all.length;
    const size = count > 220 ? 0.32 : count > 90 ? 0.4 : count > 30 ? 0.55 : 0.8;
    this.teams.forEach((team, t4) => {
      const cols = Math.max(1, Math.floor((COLUMN_W - 20) / (BOX_W * size * 0.8)));
      team.forEach((c, i) => {
        const [col, row] = [i % cols, Math.floor(i / cols)];
        const inRow = Math.min(cols, team.length - row * cols);
        c.tx = COLUMN_X(t4) + COLUMN_W / 2 + (col - (inRow - 1) / 2) * BOX_W * size * 0.8;
        c.ty = tops[t4] - 6 - row * BOX_H * size * 0.55;
        c.size = size;
        c.face = 1;
        c.lean = 0;
        c.isRunning = false;
        c.lift = 0;
      });
    });
  }

  private move(dt: number, isSnappy: boolean) {
    for (const c of this.all) {
      if (!c.isPlaced) {
        [c.x, c.y, c.isPlaced] = [c.tx, c.ty, true];
        continue;
      }
      const pace = 1 - Math.exp(-dt * (isSnappy ? 7 + c.seed * 9 : 3.5 + c.seed * 3));
      const [dx, dy] = [c.tx - c.x, c.ty - c.y];
      c.x += dx * pace;
      c.y += dy * pace;
      if (!c.isRunning && Math.hypot(dx, dy) > 14) {
        c.isRunning = true;
        c.face = dx >= 0 ? 1 : -1;
      }
    }
  }

  private drawHerd(t: number, now: number, withNames: boolean, me: number) {
    const c = this.c;
    const sorted = [...this.all].sort((a, b) => a.y - b.y);
    for (const critter of sorted) {
      const age = now - critter.bornAt;
      const thump = age < 0.28 ? 1 + 1.1 * (1 - ease(age / 0.28)) : 1;
      const size = critter.size * thump;
      const frame = critter.isRunning ? Math.floor(t * 11 + critter.seed * FRAMES) % FRAMES : -1;
      const stamp = stampOf(critter.member.species, TEAM_INKS[critter.member.team], frame, size * this.scale);
      const bob = critter.isRunning ? Math.abs(Math.sin(t * 11 * 0.8 + critter.seed * 6)) * 3 * size : 0;
      c.save();
      c.translate(critter.x, critter.y - critter.lift - bob);
      if (age < 0.28) c.globalAlpha = 0.4 + 0.6 * ease(age / 0.28);
      c.scale(critter.face, 1);
      if (critter.lean) c.rotate(-critter.lean);
      c.drawImage(stamp, (-BOX_W / 2) * size, -FEET * size, BOX_W * size, BOX_H * size);
      c.restore();
    }
    // The animal that this screen's keys steer wears a marker that no crowd hides
    const mine = me >= 0 ? this.critters.get(me) : undefined;
    if (mine) {
      const top = mine.y - mine.lift - FEET * mine.size - 10;
      c.fillStyle = INK;
      c.beginPath();
      c.moveTo(mine.x, top);
      c.lineTo(mine.x - 16, top - 26);
      c.lineTo(mine.x + 16, top - 26);
      c.fill();
      this.label(mine.x - 44, top - 66, 88, 40, CARD, 4);
      this.text('YOU', mine.x, top - 36, { size: 26, align: 'center' });
    }
    for (const critter of sorted) {
      // In a small herd every animal has its name under it. In a crowd a name that somebody typed shows for a while when it arrives
      const isNew = critter.member.name !== '' && now - critter.namedAt < 5;
      if (!(withNames && this.all.length <= 28) && !isNew) continue;
      const px = Math.max(20, Math.min(26, critter.size * 26));
      this.text(shownName(critter.member), critter.x, critter.y + px * 0.95, { size: px, font: BODY, weight: 800, align: 'center', color: INK, halo: true });
    }
  }

  // ── Words and marks ────────────────────────────────────────────────────────

  private text(words: string, x: number, y: number, how: { size: number; font?: string; weight?: number; align?: CanvasTextAlign; color?: string; turn?: number; halo?: boolean; most?: number }) {
    const c = this.c;
    c.save();
    c.translate(x, y);
    if (how.turn) c.rotate(how.turn);
    c.font = `${how.font === BODY ? (how.weight ?? 700) : 400} ${how.size}px ${how.font ?? HEAD}`;
    c.textAlign = how.align ?? 'left';
    c.textBaseline = 'alphabetic';
    if (how.most) {
      const wide = c.measureText(words).width;
      if (wide > how.most) c.scale(how.most / wide, how.most / wide);
    }
    if (how.halo) {
      c.strokeStyle = PAPER;
      c.lineWidth = how.size * 0.3;
      c.lineJoin = 'round';
      c.strokeText(words, 0, 0);
    }
    c.fillStyle = how.color ?? INK;
    c.fillText(words, 0, 0);
    c.restore();
  }

  /** A paper label with an ink edge and a hard shadow. */
  private label(x: number, y: number, wide: number, high: number, fill = CARD, edge = 4) {
    const c = this.c;
    c.fillStyle = INK;
    c.fillRect(x + 7, y + 7, wide, high);
    c.fillStyle = fill;
    c.fillRect(x, y, wide, high);
    c.strokeStyle = INK;
    c.lineWidth = edge;
    c.strokeRect(x, y, wide, high);
  }

  /** Words pressed on with a rubber stamp: a little askew, in a frame, and gone after a moment. */
  private press(words: string, ink: string, seconds = 1.5) {
    this.stampText = words;
    this.stampInk = ink;
    this.stampFor = seconds;
    this.stampAt = performance.now() / 1000;
  }

  private drawPress(now: number, x: number, y: number) {
    const age = now - this.stampAt;
    if (age > this.stampFor || !this.stampText) return;
    const c = this.c;
    const size = 96;
    c.save();
    c.translate(x, y);
    c.rotate(-0.08);
    const grow = 1 + 0.5 * (1 - ease(age / 0.14));
    c.scale(grow, grow);
    c.globalAlpha = age > this.stampFor - 0.4 ? (this.stampFor - age) / 0.4 : 1;
    c.font = `400 ${size}px ${HEAD}`;
    const wide = c.measureText(this.stampText).width + 70;
    c.fillStyle = CARD;
    c.fillRect(-wide / 2, -size * 0.95, wide, size * 1.35);
    c.strokeStyle = this.stampInk;
    c.lineWidth = 9;
    c.strokeRect(-wide / 2, -size * 0.95, wide, size * 1.35);
    c.fillStyle = this.stampInk;
    c.textAlign = 'center';
    c.fillText(this.stampText, 0, size * 0.08);
    c.restore();
  }

  // ── The parts of the sheet ─────────────────────────────────────────────────

  private drawTop(scene: Scene, state: State | null, at: number) {
    const c = this.c;
    this.text('STAMPEDE', 66, 100, { size: 46, color: TEAM_INKS[0] });
    const isFront = scene.mode === 'front';
    const here = state?.here ?? 0;
    this.text(isFront ? 'A HERD OF COMPUTER ANIMALS' : `JOIN WITH THE CODE  ${scene.code}`, W - 66, 78, { size: 26, font: BODY, weight: 800, align: 'right' });
    this.text(`${here} IN THE HERD`, W - 66, 110, { size: 22, font: BODY, weight: 700, align: 'right', color: '#6B5443' });
    if (!state || state.phase === LOBBY) return;
    // One mark for each round: done, on now with its clock, or still to come
    for (let i = 0; i < state.rounds; i++) {
      const x = W / 2 + (i - (state.rounds - 1) / 2) * 76;
      const isNow = i === state.index && state.phase !== FINAL;
      const isDone = i < state.index || state.phase === FINAL || (isNow && state.phase === RESULT);
      c.lineWidth = 5;
      c.strokeStyle = INK;
      c.fillStyle = isDone ? INK : isNow ? TEAM_INKS[0] : 'transparent';
      c.beginPath();
      c.arc(x, 80, 24, 0, Math.PI * 2);
      c.fill();
      c.stroke();
      this.text(String(i + 1), x, 91, { size: 28, align: 'center', color: isDone || isNow ? CARD : INK });
      if (isNow && state.phase === PLAY && state.length > 0) {
        c.strokeStyle = INK;
        c.lineWidth = 7;
        c.beginPath();
        c.arc(x, 80, 34, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * Math.max(0, 1 - at / state.length));
        c.stroke();
      }
    }
  }

  private drawStrip(scores: number[]) {
    for (let team = 0; team < 4; team++) {
      const x = COLUMN_X(team);
      this.label(x, STRIP_Y, COLUMN_W, 72, TEAM_INKS[team]);
      this.text(TEAM_NAMES[team].toUpperCase(), x + 20, STRIP_Y + 52, { size: 40, color: TEAM_WORDS[team] });
      this.text(String(Math.round(scores[team])), x + COLUMN_W - 20, STRIP_Y + 54, { size: 48, color: TEAM_WORDS[team], align: 'right' });
    }
  }

  private drawCall(scene: Scene, now: number, y: number) {
    if (!scene.call || now - scene.call.at > 5.5) return;
    const c = this.c;
    const age = now - scene.call.at;
    c.save();
    c.globalAlpha = age > 5 ? 1 - (age - 5) / 0.5 : 1;
    c.font = `800 36px ${BODY}`;
    const wide = Math.min(1500, c.measureText(scene.call.text).width + 110);
    const lift = (1 - ease(age / 0.18)) * 16;
    this.label(W / 2 - wide / 2, y + lift, wide, 64);
    // The commentator's mark: a megaphone
    c.fillStyle = TEAM_INKS[0];
    c.beginPath();
    c.moveTo(W / 2 - wide / 2 + 20, y + lift + 26);
    c.lineTo(W / 2 - wide / 2 + 48, y + lift + 12);
    c.lineTo(W / 2 - wide / 2 + 48, y + lift + 52);
    c.lineTo(W / 2 - wide / 2 + 20, y + lift + 38);
    c.fill();
    this.text(scene.call.text, W / 2 + 22, y + lift + 45, { size: 36, font: BODY, weight: 800, align: 'center', most: wide - 100 });
    c.restore();
  }

  private drawLobby(scene: Scene, state: State | null) {
    const isFront = scene.mode === 'front';
    const here = state?.here ?? 0;
    if (!isFront) {
      this.text('SCAN TO JOIN', 309, 292, { size: 50, align: 'center' });
      this.text('or type the code', 309, 792, { size: 26, font: BODY, weight: 700, align: 'center', color: '#6B5443' });
      this.text(scene.code, 309, 876, { size: 92, align: 'center', color: TEAM_INKS[0] });
    }
    const x = isFront ? W / 2 : 1240;
    this.text(String(here), x - 16, 226, { size: 120, align: 'right' });
    this.text(here === 1 ? 'ANIMAL IN THE HERD' : 'ANIMALS IN THE HERD', x + 8, 190, { size: 38, color: '#6B5443' });
    this.text(here === 0 ? 'Every phone that scans the code becomes one.' : 'Four teams. One herd. Everybody plays.', x + 8, 226, { size: 26, font: BODY, weight: 700 });
    if (here > 0 || isFront) return;
    // An empty sheet shows who can be stamped on it
    const c = this.c;
    c.globalAlpha = 0.3;
    for (let species = 0; species < SPECIES_NAMES.length; species++) {
      const [col, row] = [species % 4, Math.floor(species / 4)];
      const stamp = stampOf(species, TEAM_INKS[species % 4], -1, 2 * this.scale);
      c.drawImage(stamp, 700 + col * 290, 300 + row * 280, BOX_W * 2, BOX_H * 2);
    }
    c.globalAlpha = 1;
    for (let species = 0; species < SPECIES_NAMES.length; species++) {
      this.text(SPECIES_NAMES[species].toUpperCase(), 800 + (species % 4) * 290, 510 + Math.floor(species / 4) * 280, { size: 26, font: BODY, weight: 800, align: 'center', color: '#6B5443' });
    }
  }

  private drawIntro(state: State, at: number) {
    const c = this.c;
    const kind = Math.max(0, state.kind);
    const into = ease((performance.now() / 1000 - this.phaseAt) / 0.3);
    c.save();
    c.translate(W / 2, 470);
    c.rotate(-0.035);
    c.scale(1 + 0.4 * (1 - into), 1 + 0.4 * (1 - into));
    this.label(-640, -200, 1280, 400, CARD, 8);
    c.strokeStyle = TEAM_INKS[0];
    c.lineWidth = 4;
    c.strokeRect(-620, -180, 1240, 360);
    this.text(state.index + 1 === state.rounds ? 'LAST ROUND' : `ROUND ${state.index + 1} OF ${state.rounds}`, 0, -104, { size: 44, font: BODY, weight: 800, align: 'center', color: '#6B5443' });
    this.text(ROUND_NAMES[kind].toUpperCase(), 0, 54, { size: 170, align: 'center', color: TEAM_INKS[0], most: 1160 });
    this.text(HOW_TO[kind], 0, 132, { size: 40, font: BODY, weight: 800, align: 'center', most: 1160 });
    c.restore();
    const left = Math.ceil((state.length - at) / RATE);
    if (left <= 3 && left >= 1) {
      const beat = 1 - ((state.length - at) / RATE - (left - 1));
      // The last seconds, on a seal at the corner of the card
      c.save();
      c.translate(W / 2 + 610, 300);
      c.scale(1 + 0.35 * (1 - ease(beat * 3)), 1 + 0.35 * (1 - ease(beat * 3)));
      c.fillStyle = INK;
      c.beginPath();
      c.arc(0, 0, 92, 0, Math.PI * 2);
      c.fill();
      c.strokeStyle = CARD;
      c.lineWidth = 5;
      c.beginPath();
      c.arc(0, 0, 78, 0, Math.PI * 2);
      c.stroke();
      this.text(String(left), 0, 42, { size: 120, align: 'center', color: CARD });
      c.restore();
    }
  }

  private drawRun(state: State, at: number, t: number, isLive: boolean) {
    const c = this.c;
    const run = state.run;
    // The ground rushes by in dashes
    c.strokeStyle = 'rgba(43,29,20,0.22)';
    c.lineWidth = 4;
    c.setLineDash([46, 74]);
    for (let row = 0; row < 9; row++) {
      c.lineDashOffset = (isLive ? at * RUN_PACE : t * 60) + row * 37;
      c.beginPath();
      c.moveTo(60, 180 + row * 84);
      c.lineTo(W - 60, 180 + row * 84);
      c.stroke();
    }
    c.setLineDash([]);
    if (!run) return;
    for (let gate = 0; gate < GATES; gate++) {
      const x = RUN_HERD_X + (GATE_FIRST + GATE_APART * gate - (isLive ? at : -40)) * RUN_PACE;
      if (x < -40 || x > W + 40) continue;
      const { center, half } = run.course[gate];
      const [top, bottom] = [RUN_MID + (center - half) * RUN_REACH - 34, RUN_MID + (center + half) * RUN_REACH + 34];
      const isPast = gate < run.next;
      c.globalAlpha = isPast ? 0.35 : 1;
      c.strokeStyle = INK;
      c.lineWidth = 7;
      for (const [from, to] of [
        [150, top],
        [bottom, 880],
      ]) {
        c.beginPath();
        c.moveTo(x, from);
        c.lineTo(x, to);
        c.stroke();
        c.fillStyle = INK;
        for (let y = from + 10; y < to - 8; y += 44) c.fillRect(x - 13, y, 26, 12);
      }
      // The posts of the gap carry flags
      c.fillStyle = TEAM_INKS[0];
      for (const [y, way] of [
        [top, -1],
        [bottom, 1],
      ]) {
        c.fillRect(x - 9, y - 9, 18, 18);
        c.beginPath();
        c.moveTo(x + 9, y + way * 2);
        c.lineTo(x + 54, y + way * 16);
        c.lineTo(x + 9, y + way * 30);
        c.fill();
      }
      c.globalAlpha = 1;
    }
    // Which way the hall steers, as a bar at the edge of the field
    const lean = Math.max(-1, Math.min(1, run.mean * 1.6));
    c.strokeStyle = INK;
    c.lineWidth = 5;
    c.strokeRect(W - 118, RUN_MID - 210, 38, 420);
    c.fillStyle = TEAM_INKS[0];
    c.fillRect(W - 118, RUN_MID + Math.min(0, lean * 210), 38, Math.abs(lean) * 210);
    c.fillStyle = INK;
    c.fillRect(W - 128, RUN_MID - 3, 58, 6);
    this.text('THE HALL STEERS', W - 132, RUN_MID + 4, { size: 20, font: BODY, weight: 800, align: 'center', turn: -Math.PI / 2, color: '#6B5443' });
    // A mark for each fence, and whether the herd got through
    for (let gate = 0; gate < GATES; gate++) {
      const x = W / 2 + (gate - (GATES - 1) / 2) * 46;
      c.lineWidth = 4;
      c.strokeStyle = INK;
      if (gate < run.next && this.gates[gate] !== undefined) {
        c.fillStyle = this.gates[gate] ? TEAM_INKS[3] : TEAM_INKS[0];
        c.fillRect(x - 16, 126, 32, 32);
      }
      c.strokeRect(x - 16, 126, 32, 32);
    }
  }

  private drawRope(state: State, t: number, isLive: boolean) {
    const c = this.c;
    const rope = isLive ? state.rope : undefined;
    const knot = W / 2 + (rope?.knot ?? 0) * ROPE_REACH;
    // The lines to pull the knot over, and the middle
    for (const [x, ink] of [
      [W / 2 - ROPE_REACH, TEAM_INKS[0]],
      [W / 2 + ROPE_REACH, TEAM_INKS[2]],
    ] as const) {
      c.strokeStyle = ink;
      c.lineWidth = 8;
      c.setLineDash([22, 16]);
      c.beginPath();
      c.moveTo(x, 190);
      c.lineTo(x, 850);
      c.stroke();
      c.setLineDash([]);
    }
    c.strokeStyle = 'rgba(43,29,20,0.35)';
    c.lineWidth = 4;
    c.beginPath();
    c.moveTo(W / 2, 230);
    c.lineTo(W / 2, 810);
    c.stroke();
    // The rope shivers when both sides pull
    const shiver = Math.min(5, ((rope?.pull[0] ?? 0) + (rope?.pull[1] ?? 0)) * 0.5);
    c.strokeStyle = INK;
    c.lineWidth = 12;
    c.lineCap = 'round';
    c.beginPath();
    for (let x = 90; x <= W - 90; x += 30) {
      const y = ROPE_Y + Math.sin(x * 0.045 + t * 24) * shiver * 0.5;
      if (x === 90) c.moveTo(x, y);
      else c.lineTo(x, y);
    }
    c.stroke();
    c.strokeStyle = PAPER;
    c.lineWidth = 2.5;
    c.setLineDash([10, 14]);
    c.beginPath();
    c.moveTo(90, ROPE_Y);
    c.lineTo(W - 90, ROPE_Y);
    c.stroke();
    c.setLineDash([]);
    // The knot with its flag
    c.fillStyle = INK;
    c.beginPath();
    c.arc(knot, ROPE_Y, 22, 0, Math.PI * 2);
    c.fill();
    c.fillRect(knot - 4, ROPE_Y - 150, 8, 150);
    c.fillStyle = CARD;
    c.strokeStyle = INK;
    c.lineWidth = 5;
    c.beginPath();
    c.moveTo(knot + 4, ROPE_Y - 150);
    c.lineTo(knot + 74, ROPE_Y - 126);
    c.lineTo(knot + 4, ROPE_Y - 102);
    c.closePath();
    c.fill();
    c.stroke();
    for (const side of [0, 1]) {
      const x = side === 0 ? 100 : W - 100;
      const align = side === 0 ? 'left' : 'right';
      this.text(SIDE_NAMES[side].toUpperCase(), x, 190, { size: 42, align, color: TEAM_INKS[side * 2] });
      this.text((rope?.pull[side] ?? 0).toFixed(1), x, 268, { size: 76, align });
      this.text('taps a second each', x, 300, { size: 22, font: BODY, weight: 800, align, color: '#6B5443' });
    }
  }

  private drawBeat(state: State, at: number, isLive: boolean) {
    const c = this.c;
    const beat = state.beat;
    const number = Math.floor(at / BEAT_PERIOD);
    const since = (at - number * BEAT_PERIOD) / RATE;
    const isDark = isLive && number >= BEAT_DARK_FROM && number < BEAT_DARK_UNTIL;
    const [x, y] = [W / 2, 290];
    if (isDark) {
      c.fillStyle = 'rgba(43,29,20,0.72)';
      c.fillRect(44, 150, W - 88, 800);
      this.text('THE DRUM HAS STOPPED', x, 250, { size: 64, align: 'center', color: CARD });
      this.text('Keep the beat going', x, 312, { size: 40, font: BODY, weight: 800, align: 'center', color: PAPER });
      const left = BEAT_DARK_UNTIL - number;
      this.text(`${left}`, x, 400, { size: 64, align: 'center', color: TEAM_INKS[1] });
      return;
    }
    // The drum: a skin that jumps on every beat, and a ring that runs away from it
    const hit = isLive ? Math.max(0, 1 - since / 0.2) : 0;
    c.fillStyle = CARD;
    c.strokeStyle = INK;
    c.lineWidth = 12;
    c.beginPath();
    c.arc(x, y, 96 + hit * 16, 0, Math.PI * 2);
    c.fill();
    c.stroke();
    c.fillStyle = TEAM_INKS[0];
    c.beginPath();
    c.arc(x, y, 30 + hit * 44, 0, Math.PI * 2);
    c.fill();
    if (isLive && since < 0.45) {
      c.globalAlpha = 1 - since / 0.45;
      c.lineWidth = 7;
      c.beginPath();
      c.arc(x, y, 110 + since * 420, 0, Math.PI * 2);
      c.stroke();
      c.globalAlpha = 1;
    }
    if (!beat) return;
    const isCounted = beat.settled > BEAT_FROM;
    this.text(isCounted ? `${beat.mean}%` : number < BEAT_FROM ? 'READY' : '', x + 190, y + 26, { size: 110, color: INK });
    this.text(isCounted ? 'OF THE HERD ON THE BEAT' : 'FIND THE BEAT', x + 194, y + 66, { size: 24, font: BODY, weight: 800, color: '#6B5443' });
    for (let team = 0; team < 4; team++) {
      const row = y - 66 + team * 44;
      c.strokeStyle = INK;
      c.lineWidth = 4;
      c.strokeRect(x - 560, row, 300, 30);
      c.fillStyle = TEAM_INKS[team];
      c.fillRect(x - 560, row, 3 * beat.teams[team], 30);
      this.text(`${beat.teams[team]}%`, x - 250, row + 25, { size: 26, font: BODY, weight: 800 });
    }
    if (number >= BEAT_UNTIL) this.text('AND REST', x, y + 190, { size: 40, align: 'center' });
  }

  private drawMuster(state: State, isLive: boolean) {
    const c = this.c;
    const muster = isLive ? state.muster : undefined;
    for (let team = 0; team < 4; team++) {
      const [x, y, wide, high] = [COLUMN_X(team), 410, COLUMN_W, 330];
      const place = muster?.place[team] ?? 0;
      const held = muster?.held[team] ?? 0;
      c.fillStyle = place > 0 ? CARD : 'rgba(255,247,227,0.45)';
      c.fillRect(x, y, wide, high);
      c.strokeStyle = TEAM_INKS[team];
      c.lineWidth = 10;
      c.setLineDash(place > 0 ? [] : [30, 16]);
      c.strokeRect(x, y, wide, high);
      c.setLineDash([]);
      this.text(TEAM_NAMES[team].toUpperCase(), x + 6, y - 58, { size: 52, color: TEAM_INKS[team] });
      // How much of the team holds, with a mark at the share that makes it complete
      c.strokeStyle = INK;
      c.lineWidth = 4;
      c.strokeRect(x, y - 44, wide, 26);
      c.fillStyle = TEAM_INKS[team];
      c.fillRect(x, y - 44, (wide * Math.min(100, held)) / 100, 26);
      c.fillStyle = INK;
      c.fillRect(x + (wide * MUSTER_SHARE) / 100 - 3, y - 52, 6, 42);
      this.text(`${held}%`, x + wide - 6, y - 58, { size: 40, align: 'right' });
      if (place > 0) {
        c.save();
        c.translate(x + wide / 2, y + high + 8);
        c.rotate(-0.06);
        this.label(-110, -52, 220, 70, CARD, 6);
        this.text(ordinal(place).toUpperCase(), 0, 4, { size: 56, align: 'center', color: TEAM_INKS[team] });
        c.restore();
      } else if (muster && muster.kept[team] > 0) {
        c.fillStyle = INK;
        c.fillRect(x, y + high + 14, (wide * muster.kept[team]) / 100, 12);
      }
    }
  }

  /** The bars of the teams. Returns where the top of each is. */
  private drawBars(state: State, at: number, isFinal: boolean): number[] {
    const c = this.c;
    const most = Math.max(120, ...state.scores) * 1.08;
    const full = isFinal ? 300 : 440;
    return [0, 1, 2, 3].map((team) => {
      // The points of the round are stacked on what the team had, after a moment
      const before = state.scores[team] - (isFinal ? 0 : state.gained[team]);
      const grown = isFinal ? state.scores[team] : before + state.gained[team] * ease((at / RATE - 1.2) / 1.4);
      // Never so low that the team's place has no room on it
      const high = Math.max(74, (grown / most) * full);
      const [x, top, wide] = [COLUMN_X(team) + 60, STRIP_Y - high, COLUMN_W - 120];
      c.fillStyle = INK;
      c.fillRect(x + 7, top + 7, wide, high);
      c.fillStyle = TEAM_INKS[team];
      c.fillRect(x, top, wide, high);
      c.strokeStyle = INK;
      c.lineWidth = 4;
      c.strokeRect(x, top, wide, high);
      const isCounted = isFinal || at / RATE > 2.6;
      if (isCounted) this.text(ordinal(placeOf(state.scores, team)).toUpperCase(), x + wide / 2, top + 58, { size: 54, align: 'center', color: TEAM_WORDS[team] });
      if (!isFinal && at / RATE > 1.2 && high > 118) this.text(`+${state.gained[team]}`, x + wide / 2, top + 104, { size: 34, font: BODY, weight: 800, align: 'center', color: TEAM_WORDS[team] });
      return top;
    });
  }

  private drawFinal(scene: Scene, state: State, t: number, dt: number) {
    const c = this.c;
    const winners = [0, 1, 2, 3].filter((team) => placeOf(state.scores, team) === 1);
    const words = winners.length === 1 ? `${TEAM_NAMES[winners[0]].toUpperCase()} WINS` : 'A SHARED WIN';
    const ink = TEAM_INKS[winners[0]];
    // Small stamps rain down, behind the words
    if (this.confetti.length < 70 && chance(Math.floor(t * 30), 3) < 0.6) {
      this.confetti.push({ x: 80 + chance(Math.floor(t * 30), 4) * (W - 160), y: 60, v: 160 + chance(Math.floor(t * 30), 5) * 220, turn: chance(Math.floor(t * 30), 6) * 6, team: winners[Math.floor(t * 30) % winners.length], species: Math.floor(t * 30) % 8 });
    }
    for (const bit of this.confetti) {
      bit.y += bit.v * dt;
      bit.turn += dt * 1.5;
      c.save();
      c.translate(bit.x, bit.y);
      c.rotate(Math.sin(bit.turn) * 0.6);
      c.globalAlpha = 0.85;
      c.drawImage(stampOf(bit.species, TEAM_INKS[bit.team], -1, 0.3 * this.scale), -15, -12, 30, 25);
      c.restore();
    }
    this.confetti = this.confetti.filter((bit) => bit.y < H - 130);
    c.save();
    c.translate(W / 2 - 290, 400);
    c.rotate(-0.05);
    const into = 1 + 0.7 * (1 - ease((t - this.phaseAt) / 0.35));
    c.scale(into, into);
    c.font = `400 150px ${HEAD}`;
    const wide = Math.min(1040, c.measureText(words).width + 90);
    this.label(-wide / 2, -150, wide, 200, CARD, 10);
    this.text(words, 0, 0, { size: 150, align: 'center', color: ink, most: wide - 70 });
    c.restore();
    // The three animals with the most points
    const herd = new Map(scene.herd.map((m) => [m.place, m]));
    // Somebody who left, or deleted their data, is not shown, and whoever has their place now is not credited with their points
    const best = scene.best.map((was) => herd.get(was.place)).filter((m, i): m is Member => !!m && m.team === scene.best[i].team && m.species === scene.best[i].species);
    if (best.length > 0) {
      this.label(1290, 236, 560, 96 + best.length * 86);
      this.text('BEST OF THE HERD', 1318, 292, { size: 36 });
      best.forEach((member, i) => {
        const y = 336 + i * 86;
        const stamp = stampOf(member.species, TEAM_INKS[member.team], -1, 0.8 * this.scale);
        c.drawImage(stamp, 1316, y - 4, BOX_W * 0.8, BOX_H * 0.8);
        this.text(shownName(member), 1410, y + 46, { size: 36, font: BODY, weight: 800, most: 310 });
        this.text(String(readPoints(scene.points, member.place).total), 1826, y + 48, { size: 40, align: 'right', color: TEAM_INKS[member.team] });
      });
    }
  }

  // ── What is new, for the sounds and the stamps ─────────────────────────────

  private notice(scene: Scene, state: State, at: number) {
    const isLoud = scene.mode === 'host';
    const play = (name: string) => isLoud && this.sounds.play(name);
    if (state.round !== this.seenRound || state.phase !== this.seenPhase) {
      const isSameRound = state.round === this.seenRound;
      if (state.phase === PLAY) play('go');
      if (state.phase === RESULT && isSameRound) play('result');
      if (state.phase === FINAL && this.seenPhase === RESULT) play('win');
      if (state.phase !== FINAL) this.confetti = [];
      [this.seenRound, this.seenPhase, this.seenNext, this.seenLead, this.seenPlaces, this.seenBeat, this.seenCount] = [state.round, state.phase, state.run?.next ?? 0, -1, 0, -1, 4];
      this.stampText = '';
      this.phaseAt = performance.now() / 1000;
      if (!isSameRound) this.gates = [];
      if (state.phase === RESULT && isSameRound) {
        if (state.run) this.press(`${state.run.passed} OF ${GATES} GAPS`, INK, 4);
        else if (state.rope) this.press(state.rope.winner === 2 ? 'A DRAW' : `${SIDE_NAMES[Math.max(0, state.rope.winner)].toUpperCase()} WIN`, state.rope.winner === 2 ? INK : TEAM_INKS[Math.max(0, state.rope.winner) * 2], 4);
        else if (state.beat) this.press(`${state.beat.mean}% ON THE BEAT`, INK, 4);
        else if (state.muster) this.press(`${state.muster.place.filter((p) => p > 0).length} OF 4 TOGETHER`, INK, 4);
      }
      return;
    }
    if (state.phase === INTRO) {
      const left = Math.ceil((state.length - at) / RATE);
      if (left <= 3 && left >= 1 && left < this.seenCount) {
        this.seenCount = left;
        play('tick');
      }
    }
    if (state.phase !== PLAY) return;
    if (state.run && state.run.next > this.seenNext) {
      this.seenNext = state.run.next;
      const isThrough = state.run.last === 1;
      this.gates[state.run.next - 1] = isThrough;
      this.press(isThrough ? 'THROUGH!' : 'CRASH!', isThrough ? TEAM_INKS[3] : TEAM_INKS[0]);
      play(isThrough ? 'through' : 'crash');
    }
    if (state.rope) {
      const lead = Math.abs(state.rope.knot) < 0.15 ? this.seenLead : state.rope.knot > 0 ? 1 : 0;
      if (lead !== this.seenLead) {
        this.seenLead = lead;
        play('lead');
      }
    }
    if (state.beat) {
      const number = Math.floor(at / BEAT_PERIOD);
      if (number !== this.seenBeat) {
        this.seenBeat = number;
        if (number < BEAT_DARK_FROM || number >= BEAT_DARK_UNTIL) play('drum');
      }
    }
    if (state.muster) {
      const places = state.muster.place.filter((p) => p > 0).length;
      if (places > this.seenPlaces) {
        this.seenPlaces = places;
        play('together');
      }
    }
  }

  // ── One picture ────────────────────────────────────────────────────────────

  draw(scene: Scene) {
    this.resize();
    const c = this.c;
    const now = performance.now() / 1000;
    const dt = Math.min(0.1, this.last ? now - this.last : 0.016);
    this.last = now;
    const state = scene.state;
    const at = state ? this.clock.at(state) : 0;
    c.setTransform(1, 0, 0, 1, 0, 0);
    if (this.paper) c.drawImage(this.paper, 0, 0);
    c.setTransform(this.scale, 0, 0, this.scale, 0, 0);
    this.meet(scene, now);
    if (state) this.notice(scene, state, at);

    const phase = state?.phase ?? LOBBY;
    const kind = state?.kind ?? -1;
    const isFront = scene.mode === 'front';
    let isSnappy = false;
    let withNames = false;

    if (phase === LOBBY) {
      this.drawLobby(scene, state);
      if (isFront) this.rows(this.all, 110, 270, 1700, 590, 1.5, 16);
      else this.rows(this.all, 640, 270, 1200, 590, 1.5, 16);
      for (const critter of this.all) [critter.face, critter.lean, critter.isRunning, critter.lift] = [1, 0, false, 0];
      withNames = true;
      // A stamp lands with a thump, and many at once are one thump
      if (scene.mode === 'host' && now - this.lastThump > 0.07 && this.all.some((critter) => now - critter.bornAt < 0.05)) {
        this.lastThump = now;
        this.sounds.play('join');
      }
    } else if (phase === INTRO && state) {
      if (kind === RUN) this.drawRun(state, at, now, false);
      else if (kind === ROPE) this.drawRope(state, now, false);
      else if (kind === MUSTER) this.drawMuster(state, false);
      this.arrange(kind, state, false, 0, now);
    } else if (phase === PLAY && state) {
      if (kind === RUN) this.drawRun(state, at, now, true);
      else if (kind === ROPE) this.drawRope(state, now, true);
      else if (kind === MUSTER) this.drawMuster(state, true);
      this.arrange(kind, state, true, at, now);
      isSnappy = kind === RUN || kind === ROPE;
    } else if (state) {
      const tops = this.drawBars(state, at, phase === FINAL);
      this.gather(tops);
      if (phase === RESULT) this.text(ROUND_NAMES[Math.max(0, kind)].toUpperCase(), W / 2, 196, { size: 56, align: 'center', color: '#6B5443' });
    }

    this.move(dt, isSnappy);
    const isBeat = state && kind === BEAT && phase === PLAY;
    if (!isBeat) this.drawHerd(now, now, withNames, scene.me);
    if (state && kind === BEAT && phase === PLAY) {
      // The drum is drawn over the herd, and so is the dark sheet that covers the field while the drum is silent
      if (isBeat) this.drawHerd(now, now, false, scene.me);
      this.drawBeat(state, at, true);
    }
    if (phase === INTRO && state) this.drawIntro(state, at);
    if (phase === FINAL && state) this.drawFinal(scene, state, now, dt);
    this.drawTop(scene, state, at);
    if (state && phase === PLAY && scene.me >= 0) this.text(['↑ ↓  STEER', 'SPACE  PULL', 'SPACE  TAP', 'HOLD SPACE'][Math.max(0, kind)], 66, 138, { size: 24, font: BODY, weight: 800, color: '#6B5443' });
    if (state && phase !== LOBBY) {
      for (let team = 0; team < 4; team++) {
        // The numbers roll up to the score
        const to = phase === RESULT ? state.scores[team] - state.gained[team] * (1 - ease((at / RATE - 1.2) / 1.4)) : state.scores[team];
        this.shownScores[team] = to;
      }
      this.drawStrip(this.shownScores);
    }
    this.drawPress(now, phase === PLAY && kind === RUN ? RUN_HERD_X + 520 : W / 2, phase === RESULT ? 345 : 520);
    // The card of a new round says what the commentator says, so the line is left out then
    if (phase !== INTRO) this.drawCall(scene, now, phase === LOBBY ? (isFront ? 880 : 890) : 884);
  }
}
