import { palette } from './palette';

export interface TableState {
  stage: string;
  number: number;
  name: string;
  role: string;
  /** "them", "you" or nothing. */
  speaker: string;
  listening: boolean;
  thinking: boolean;
  theirs: string;
  yours: string;
  /** Where each number lies on the line: 0 is the other side's opening, 1 the person's wish, and a number beyond either end is a little outside. -1 for no number. */
  theirPlace: number;
  yourPlace: number;
  opening: string;
  wish: string;
  /** One entry for each hidden fact: its title once it is told, or nothing. */
  cards: string[];
  outcome: string;
  /** What the person wants, for the note on their side. */
  goal: string;
  /** What the person is called on the table. */
  you: string;
  /** A caption lies over the bottom of the picture, so the table moves up to stay clear of it. */
  captioned: boolean;
}

const TAU = Math.PI * 2;
const MONO = '"JetBrains Mono", ui-monospace, monospace';
const SANS = '"Instrument Sans", system-ui, sans-serif';

const ease = (t: number) => 1 - Math.pow(1 - Math.min(1, Math.max(0, t)), 3);
const approach = (from: number, to: number, dt: number, speed: number) => from + (to - from) * (1 - Math.exp(-dt * speed));

/** Draws the table from above on one canvas. It has no pictures: every shape is drawn here, in the colours of the brand. */
export class Scene {
  state: TableState = { stage: 'sample', number: 0, name: '', role: '', speaker: '', listening: false, thinking: false, theirs: '', yours: '', theirPlace: 0, yourPlace: -1, opening: '', wish: '', cards: [], outcome: 'open', goal: '', you: 'You', captioned: false };

  /** How loud the voice is that plays on this page now, 0 to 1, or null when none plays here. */
  heard: () => number | null = () => null;

  private readonly ctx: CanvasRenderingContext2D;
  private pixels = Math.min(window.devicePixelRatio || 1, 2);
  private slow = 0;
  private level = 0;
  private theirs = 0;
  private yours = -1;
  private yourShown = 0;
  private lean = 0;
  private listen = 0;
  private gone = 0;
  private deal = 0;
  private readonly flips: number[] = [];
  private pad = 0;
  private number = -1;

  constructor(private readonly canvas: HTMLCanvasElement) {
    this.ctx = canvas.getContext('2d')!;
  }

  draw(now: number, dt: number) {
    const { canvas, ctx, state } = this;
    const w = canvas.clientWidth;
    const h = canvas.clientHeight;

    if (w === 0 || h === 0) return;

    // A machine that can't keep up gets fewer pixels
    this.slow = dt > 0.03 ? this.slow + 1 : Math.max(0, this.slow - 0.2);
    if (this.slow > 40 && this.pixels > 1) {
      this.pixels = 1;
      this.slow = 0;
    }

    if (canvas.width !== Math.round(w * this.pixels) || canvas.height !== Math.round(h * this.pixels)) {
      canvas.width = Math.round(w * this.pixels);
      canvas.height = Math.round(h * this.pixels);
    }

    // Another rehearsal starts where it stands, without sliding there from the last one
    if (this.number !== state.number) {
      this.number = state.number;
      this.theirs = state.theirPlace;
      this.yours = state.yourPlace;
      this.yourShown = state.yourPlace >= -0.5 ? 1 : 0;
      this.flips.length = 0;
      this.deal = 0;
      this.gone = 0;
    }

    const heard = this.heard();
    const speaking = state.speaker !== '';
    this.level = approach(this.level, speaking ? (heard ?? 0) : 0, dt, 18);
    this.theirs = approach(this.theirs, state.theirPlace, dt, 5);
    if (state.yourPlace >= -0.5) {
      this.yours = this.yourShown < 0.05 ? state.yourPlace : approach(this.yours, state.yourPlace, dt, 5);
    }
    this.yourShown = approach(this.yourShown, state.yourPlace >= -0.5 ? 1 : 0, dt, 6);
    this.lean = approach(this.lean, state.speaker === 'them' ? 1 : 0, dt, 5);
    this.listen = approach(this.listen, state.listening || state.speaker === 'you' ? 1 : 0, dt, 6);
    this.gone = approach(this.gone, state.outcome === 'nodeal' ? 1 : 0, dt, 2.2);
    this.deal = approach(this.deal, state.outcome === 'deal' ? 1 : 0, dt, 4);

    state.cards.forEach((title, i) => {
      this.flips[i] = approach(this.flips[i] ?? (title ? 1 : 0), title ? 1 : 0, dt, 4);
    });

    ctx.setTransform(this.pixels, 0, 0, this.pixels, 0, 0);
    ctx.fillStyle = palette.plaster;
    ctx.fillRect(0, 0, w, h);

    // The table leaves room above for the other side and below for the person
    this.pad = approach(this.pad, state.captioned ? Math.min(118, h * 0.2) : 0, dt, 8);
    const room = h - this.pad;
    const isTall = room > w * 0.9;
    const tw = Math.min(w * (isTall ? 0.92 : 0.8), room * 1.5);
    const th = Math.min(room * 0.64, tw * (isTall ? 0.82 : 0.66));
    const cx = w / 2;
    const cy = room / 2 + room * 0.02;
    const x0 = cx - tw / 2;
    const y0 = cy - th / 2;
    const unit = Math.min(tw / 12, th / 7);

    this.floor(w, h, unit);
    this.person(cx, y0 - unit * 0.1, unit, palette.them, true, now, state.speaker === 'them', this.gone);
    this.person(cx, y0 + th + unit * 0.1, unit, palette.you, false, now, state.speaker === 'you' || state.listening, 0);

    // The table
    ctx.save();
    ctx.shadowColor = 'rgba(28,31,36,0.16)';
    ctx.shadowBlur = unit * 0.9;
    ctx.shadowOffsetY = unit * 0.22;
    ctx.fillStyle = palette.paper;
    this.round(x0, y0, tw, th, unit * 0.55);
    ctx.fill();
    ctx.restore();
    ctx.strokeStyle = palette.edge;
    ctx.lineWidth = 1;
    this.round(x0, y0, tw, th, unit * 0.55);
    ctx.stroke();

    this.hands(cx, y0, unit, palette.them, 1, now, state.speaker === 'them' ? this.level : 0, this.gone);
    this.hands(cx, y0 + th, unit, palette.you, -1, now, 0, 0);

    // The voice crosses the table from whoever speaks
    if (state.speaker === 'them' && this.gone < 0.5) {
      this.rings(cx, y0 + unit * 0.2, unit, palette.them, now, heard === null ? null : this.level, 1, th * 0.5);
    }
    if (this.listen > 0.02) {
      this.rings(cx, y0 + th - unit * 0.2, unit, palette.you, now, state.speaker === 'you' && heard !== null ? this.level : null, -1, th * 0.5, this.listen);
    }

    const noteWidth = tw >= 560 && state.goal ? Math.min(unit * 3.6, 250) : 0;
    this.cards(x0, y0, tw, th, unit, noteWidth);
    if (noteWidth > 0) {
      this.note(x0, y0, tw, th, unit, noteWidth);
    }
    this.tape(x0, cy, tw, unit, now);

    if (state.thinking && state.speaker === '') {
      for (let i = 0; i < 3; i++) {
        const lift = Math.max(0, Math.sin(now * 5 - i * 0.7));
        ctx.fillStyle = palette.them;
        ctx.globalAlpha = 0.35 + 0.65 * lift;
        ctx.beginPath();
        ctx.arc(cx + (i - 1) * unit * 0.34, y0 + unit * 0.95 - lift * unit * 0.1, unit * 0.09, 0, TAU);
        ctx.fill();
      }
      ctx.globalAlpha = 1;
    }

    // Names, at the edge of each side
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
    const small = Math.max(10, Math.min(13, unit * 0.3));
    ctx.font = `600 ${small}px ${MONO}`;
    ctx.fillStyle = palette.them;
    ctx.globalAlpha = 1 - this.gone * 0.6;
    this.spaced(state.name.toUpperCase(), x0 + unit * 0.5, y0 + unit * 0.62, small * 0.12);
    ctx.globalAlpha = 1;

    if (this.deal > 0.01) {
      this.stamp(cx, cy, unit, 'DEAL', palette.you, this.deal);
    } else if (this.gone > 0.4) {
      this.stamp(cx, cy, unit, 'NO DEAL', palette.grey, (this.gone - 0.4) / 0.6);
    }
  }

  private round(x: number, y: number, w: number, h: number, r: number) {
    const ctx = this.ctx;
    ctx.beginPath();
    ctx.roundRect(x, y, w, h, r);
  }

  /** Letters set apart, as the labels on the page are. */
  private spaced(text: string, x: number, y: number, gap: number) {
    const ctx = this.ctx;
    for (const letter of text) {
      ctx.fillText(letter, x, y);
      x += ctx.measureText(letter).width + gap;
    }
  }

  private floor(w: number, h: number, unit: number) {
    const ctx = this.ctx;
    ctx.strokeStyle = palette.floor;
    ctx.lineWidth = 1;
    const step = unit * 2.4;
    ctx.beginPath();
    for (let x = (w / 2) % step; x < w; x += step) {
      ctx.moveTo(Math.round(x) + 0.5, 0);
      ctx.lineTo(Math.round(x) + 0.5, h);
    }
    ctx.stroke();
  }

  /** Somebody at the table, seen from above: shoulders, and a head that leans in when they speak. */
  private person(x: number, y: number, unit: number, cloth: string, isAbove: boolean, now: number, active: boolean, gone: number) {
    const ctx = this.ctx;
    const side = isAbove ? -1 : 1;
    const breathe = Math.sin(now * 1.3 + (isAbove ? 0 : 2)) * unit * 0.015;
    const lean = isAbove ? this.lean : this.listen;
    const away = gone * unit * 2.6 * side;
    const body = y + side * unit * 0.78 + away - side * lean * unit * 0.16;

    ctx.save();
    ctx.globalAlpha = 1 - gone * 0.75;

    // The chair
    ctx.fillStyle = palette.floor;
    this.round(x - unit * 1.15, body + side * unit * 0.25 - unit * 0.55 + (isAbove ? -unit * 0.25 : unit * 0.25), unit * 2.3, unit * 1.1, unit * 0.35);
    ctx.fill();

    // Shoulders
    ctx.fillStyle = cloth;
    ctx.beginPath();
    ctx.ellipse(x, body, unit * 1.28 + breathe, unit * 0.55 + breathe, 0, 0, TAU);
    ctx.fill();

    // Head and hair
    const head = body - side * unit * 0.2 * (1 + lean * 0.5) + (active ? Math.sin(now * 7) * unit * 0.012 : 0);
    ctx.fillStyle = isAbove ? '#2B2F36' : '#5A3B2E';
    ctx.beginPath();
    ctx.arc(x, head, unit * 0.47, 0, TAU);
    ctx.fill();
    ctx.fillStyle = isAbove ? '#D9B38C' : '#EBC9A7';
    ctx.beginPath();
    ctx.ellipse(x, head - side * unit * 0.2, unit * 0.36, unit * 0.26, 0, 0, TAU);
    ctx.fill();
    ctx.restore();
  }

  /** Two forearms on the table. The speaker's hands move with the voice. */
  private hands(x: number, edge: number, unit: number, cloth: string, down: number, now: number, level: number, gone: number) {
    if (gone > 0.3) return;
    const ctx = this.ctx;
    ctx.save();
    ctx.globalAlpha = 1 - gone / 0.3;
    for (const side of [-1, 1]) {
      const sway = level * Math.sin(now * 9 + side) * unit * 0.1;
      const hx = x + side * (unit * 0.62 + level * unit * 0.14) + sway;
      const hy = edge + down * (unit * 0.62 + level * unit * 0.12);
      ctx.strokeStyle = cloth;
      ctx.lineWidth = unit * 0.3;
      ctx.lineCap = 'round';
      ctx.beginPath();
      ctx.moveTo(x + side * unit * 1.02, edge - down * unit * 0.1);
      ctx.lineTo(hx + side * unit * 0.08, hy - down * unit * 0.2);
      ctx.stroke();
      ctx.fillStyle = down > 0 ? '#D9B38C' : '#EBC9A7';
      ctx.beginPath();
      ctx.arc(hx, hy, unit * 0.17, 0, TAU);
      ctx.fill();
    }
    ctx.restore();
  }

  /** Arcs that travel from a speaker over the table. With the voice's level they follow it; without, they are dotted and even, and claim no level. */
  private rings(x: number, y: number, unit: number, colour: string, now: number, level: number | null, down: number, reach: number, strength = 1) {
    const ctx = this.ctx;
    ctx.save();
    ctx.strokeStyle = colour;
    ctx.lineCap = 'round';
    if (level === null) {
      ctx.setLineDash([unit * 0.06, unit * 0.16]);
    }
    for (let i = 0; i < 4; i++) {
      const t = (now * 0.55 + i / 4) % 1;
      const r = unit * 0.9 + t * reach;
      ctx.globalAlpha = (1 - t) * (level === null ? 0.32 : 0.12 + level * 0.6) * strength;
      ctx.lineWidth = unit * (level === null ? 0.045 : 0.04 + level * 0.07);
      ctx.beginPath();
      ctx.arc(x, y - down * unit * 0.6, r, down > 0 ? Math.PI * 0.22 : Math.PI * 1.22, down > 0 ? Math.PI * 0.78 : Math.PI * 1.78);
      ctx.stroke();
    }
    ctx.restore();
  }

  /** The hidden facts: face down by the other side's hand, and turned over and laid on the person's side once they are told. */
  private cards(x0: number, y0: number, tw: number, th: number, unit: number, noteWidth: number) {
    const ctx = this.ctx;
    const { cards } = this.state;
    const n = cards.length;
    const gap = unit * 0.18;
    const room = tw - unit * 1.0 - (noteWidth > 0 ? noteWidth + unit * 0.4 : 0);
    const cw = Math.min(unit * 3.2, 190, (room - (n - 1) * gap) / Math.max(1, n));
    const ch = Math.max(cw * 0.5, unit * 1.5);
    const back = unit * 1.5;

    cards.forEach((title, i) => {
      const flip = ease(this.flips[i] ?? 0);

      // Face down: a small fan by the other side's hand. Face up: its own place in a row on the person's side, below the tape
      const fx = x0 + tw - unit * 1.35 - i * unit * 0.2;
      const fy = y0 + unit * 1.5 + i * unit * 0.06;
      const ux = x0 + unit * 0.5 + cw / 2 + i * (cw + gap);
      const uy = y0 + th - unit * 0.5 - ch / 2;
      const x = fx + (ux - fx) * flip;
      const y = fy + (uy - fy) * flip - Math.sin(flip * Math.PI) * unit * 0.4;
      const turn = Math.abs(Math.cos(flip * Math.PI));
      const isUp = flip > 0.5;
      const w = isUp ? cw : back;
      const h = isUp ? ch : back * 0.64;
      const tilt = (1 - flip) * (-0.18 + i * 0.12) + (isUp ? (i - 1) * 0.015 : 0);

      ctx.save();
      ctx.translate(x, y);
      ctx.rotate(tilt);
      ctx.scale(Math.max(0.04, turn), 1);
      ctx.shadowColor = 'rgba(28,31,36,0.18)';
      ctx.shadowBlur = unit * 0.25;
      ctx.shadowOffsetY = unit * 0.06;
      ctx.fillStyle = isUp ? '#FFFFFF' : palette.them;
      this.round(-w / 2, -h / 2, w, h, unit * 0.12);
      ctx.fill();
      ctx.shadowColor = 'transparent';

      if (!isUp) {
        ctx.strokeStyle = 'rgba(250,248,244,0.5)';
        ctx.lineWidth = Math.max(1, unit * 0.03);
        this.round(-w / 2 + unit * 0.1, -h / 2 + unit * 0.1, w - unit * 0.2, h - unit * 0.2, unit * 0.07);
        ctx.stroke();
        ctx.fillStyle = 'rgba(250,248,244,0.9)';
        ctx.font = `600 ${h * 0.46}px ${MONO}`;
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText('?', 0, h * 0.04);
      } else {
        ctx.fillStyle = palette.them;
        this.round(-w / 2, -h / 2, w, Math.max(4, unit * 0.11), unit * 0.05);
        ctx.fill();
        ctx.fillStyle = palette.ink;
        const size = Math.max(10, Math.min(15, w * 0.105));
        ctx.font = `600 ${size}px ${SANS}`;
        ctx.textAlign = 'left';
        ctx.textBaseline = 'alphabetic';
        this.wrap(title, -w / 2 + unit * 0.2, -h / 2 + unit * 0.3 + size, w - unit * 0.36, size * 1.18, 3);
      }
      ctx.restore();
    });

    // How many are still face down, said plainly beside them
    const hidden = cards.filter((c) => !c).length;
    if (n > 0 && this.gone < 0.5) {
      const small = Math.max(9, Math.min(11, unit * 0.24));
      ctx.font = `500 ${small}px ${MONO}`;
      ctx.fillStyle = palette.grey;
      ctx.textAlign = 'right';
      ctx.textBaseline = 'alphabetic';
      ctx.fillText(hidden === 0 ? 'ALL TOLD' : `${hidden} KEPT BACK`, x0 + tw - unit * 0.5, y0 + unit * 0.62);
      ctx.textAlign = 'left';
    }
  }

  /** The person's own note on their side of the table: what they came for. */
  private note(x0: number, y0: number, tw: number, th: number, unit: number, w: number) {
    const { goal } = this.state;
    const ctx = this.ctx;
    const size = Math.max(10, Math.min(14, unit * 0.24));
    const h = size * 1.25 * 4 + unit * 0.55;
    const x = x0 + tw - unit * 0.5 - w;
    const y = y0 + th - unit * 0.5 - h;
    ctx.save();
    ctx.translate(x + w / 2, y + h / 2);
    ctx.rotate(0.02);
    ctx.shadowColor = 'rgba(28,31,36,0.14)';
    ctx.shadowBlur = unit * 0.22;
    ctx.shadowOffsetY = unit * 0.05;
    ctx.fillStyle = '#FFFFFF';
    this.round(-w / 2, -h / 2, w, h, unit * 0.1);
    ctx.fill();
    ctx.shadowColor = 'transparent';
    ctx.fillStyle = palette.you;
    ctx.fillRect(-w / 2, -h / 2, unit * 0.09, h);
    ctx.fillStyle = palette.grey;
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
    const small = Math.max(8.5, Math.min(10.5, unit * 0.22));
    ctx.font = `500 ${small}px ${MONO}`;
    this.spaced(`${this.state.you.toUpperCase()} WANT${this.state.you === 'You' ? '' : 'S'}`, -w / 2 + unit * 0.28, -h / 2 + unit * 0.12 + small, small * 0.12);
    ctx.fillStyle = palette.ink;
    ctx.font = `500 ${size}px ${SANS}`;
    this.wrap(goal, -w / 2 + unit * 0.28, -h / 2 + unit * 0.2 + small + size * 1.15, w - unit * 0.5, size * 1.25, 4);
    ctx.restore();
  }

  private wrap(text: string, x: number, y: number, width: number, lineHeight: number, most: number) {
    const ctx = this.ctx;
    const words = text.split(' ');
    let line = '';
    let lines = 0;
    for (const word of words) {
      const next = line ? `${line} ${word}` : word;
      if (ctx.measureText(next).width > width && line) {
        ctx.fillText(line, x, y + lines * lineHeight);
        lines++;
        line = word;
        if (lines >= most) return;
      } else {
        line = next;
      }
    }
    if (line) ctx.fillText(line, x, y + lines * lineHeight);
  }

  /** The line down the middle of the table: a measuring tape with the two numbers on it, coming towards each other. */
  private tape(x0: number, cy: number, tw: number, unit: number, now: number) {
    const ctx = this.ctx;
    const { state } = this;
    const left = x0 + unit * 1.5;
    const right = x0 + tw - unit * 1.5;
    const at = (place: number) => left + (right - left) * Math.min(1.04, Math.max(-0.04, place));
    const thick = unit * 0.3;

    ctx.fillStyle = palette.tape;
    this.round(x0 + unit * 0.35, cy - thick / 2, tw - unit * 0.7, thick, thick * 0.2);
    ctx.fill();

    // Marks along the whole tape, with a longer one at every fifth. The two ends of the line are the fifth marks under the labels
    ctx.strokeStyle = 'rgba(28,31,36,0.55)';
    ctx.lineWidth = 1;
    ctx.beginPath();
    const gap = (right - left) / 40;
    for (let i = -Math.floor((left - x0 - unit * 0.5) / gap); left + gap * i < x0 + tw - unit * 0.5; i++) {
      const x = Math.round(left + gap * i) + 0.5;
      ctx.moveTo(x, cy - thick / 2);
      ctx.lineTo(x, cy - thick / 2 + (i % 5 === 0 ? thick * 0.62 : thick * 0.32));
    }
    ctx.stroke();

    // The two ends: where the other side began, and what the person wants
    const small = Math.max(9, Math.min(11, unit * 0.24));
    ctx.font = `500 ${small}px ${MONO}`;
    ctx.fillStyle = palette.grey;
    ctx.textBaseline = 'alphabetic';
    ctx.textAlign = 'center';
    ctx.fillText(state.opening, left, cy + thick / 2 + small * 1.5);
    ctx.fillText(state.wish, right, cy + thick / 2 + small * 1.5);

    const done = state.outcome === 'deal';
    this.chip(at(this.theirs), cy - thick / 2, unit, state.theirs, palette.them, -1, now, 1 - this.gone * 0.7);
    if (this.yourShown > 0.02 && !done) {
      this.chip(at(this.yours), cy + thick / 2, unit, state.yours, palette.you, 1, now, this.yourShown);
    }
  }

  /** A number on the tape, with a pointer to its place. */
  private chip(x: number, y: number, unit: number, label: string, colour: string, down: number, now: number, alpha: number) {
    const ctx = this.ctx;
    const size = Math.max(12, Math.min(22, unit * 0.46));
    ctx.font = `600 ${size}px ${MONO}`;
    const w = Math.max(unit * 1.2, ctx.measureText(label).width + size * 1.1);
    const h = size * 1.75;
    const gap = unit * 0.2;
    const bob = Math.sin(now * 2 + down) * unit * 0.012;
    const cy = y + down * (gap + h / 2) + bob;

    ctx.save();
    ctx.globalAlpha = Math.max(0, Math.min(1, alpha));
    ctx.fillStyle = colour;
    ctx.beginPath();
    ctx.moveTo(x, y + down * unit * 0.02);
    ctx.lineTo(x - gap * 0.8, cy - down * h * 0.45);
    ctx.lineTo(x + gap * 0.8, cy - down * h * 0.45);
    ctx.closePath();
    ctx.fill();
    this.round(x - w / 2, cy - h / 2, w, h, h * 0.28);
    ctx.fill();
    ctx.fillStyle = '#FFFFFF';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, x, cy + size * 0.04);
    ctx.restore();
  }

  private stamp(x: number, y: number, unit: number, word: string, colour: string, shown: number) {
    const ctx = this.ctx;
    const t = ease(shown);
    const size = unit * 0.95;
    ctx.save();
    // On the other side's half, clear of the cards and the note on the person's
    ctx.translate(x - unit * 1.3, y - unit * 1.75);
    ctx.rotate(-0.09);
    ctx.scale(1.5 - 0.5 * t, 1.5 - 0.5 * t);
    ctx.globalAlpha = t;
    ctx.font = `700 ${size}px ${SANS}`;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const w = ctx.measureText(word).width + size * 0.9;
    ctx.strokeStyle = colour;
    ctx.lineWidth = unit * 0.09;
    this.round(-w / 2, -size * 0.72, w, size * 1.44, unit * 0.16);
    ctx.stroke();
    ctx.fillStyle = colour;
    ctx.fillText(word, 0, size * 0.04);
    ctx.restore();
  }
}
