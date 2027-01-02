import { blob, box, card, type Ctx, cutCard, felt, feltBlob, feltBox, marker, patch, seeded } from './craft';
import { CARDBOARD, CARDBOARD_DARK, CARDBOARD_LIGHT, CREAM, GREEN, INK, MUSTARD, RED, WOOL } from './palette';
import { dot, gavel, judge, mitten, peg, type Pose, puff, sly, sock } from './puppets';

export interface Juror {
  name: string;
  isPuppet: boolean;
  /** "-" for no vote yet, "v" for a vote that is still secret, "c" or "d" once the votes are counted. */
  vote: string;
}

/** What the server says about the court. */
export interface CourtState {
  phase: string;
  sign: string;
  speaker: string;
  speaking: boolean;
  waiting: string;
  claim: string;
  claimPuppet: boolean;
  defence: string;
  defencePuppet: boolean;
  jury: Juror[];
  typed: number;
  winner: number;
  hasExhibit: boolean;
}

interface Scrap {
  x: number;
  y: number;
  vx: number;
  vy: number;
  spin: number;
  turn: number;
  size: number;
  color: string;
  born: number;
}

/** The height of the stage in its own units. Its width follows the shape of the page. */
export const STAGE_HIGH = 900;

const GAVEL_UP = 0.85;
const GAVEL_DOWN = 1.45;
const STAMP_SECONDS = 2.6;
const SCRAP_COLORS = [CREAM, MUSTARD, GREEN, RED, WOOL];
const STRIPES = [MUSTARD, GREEN, RED];

/** Draws the courtroom: card walls, felt puppets and a gavel that is far too big. */
export class Court {
  state: CourtState = { phase: 'empty', sign: '', speaker: '', speaking: false, waiting: '', claim: '', claimPuppet: false, defence: '', defencePuppet: false, jury: [], typed: 0, winner: -1, hasExhibit: false };

  /** How far the speaker's mouth is open, as heard from the voice, or null when no voice is playing here. */
  heard: () => number | null = () => null;

  /** When the open step ends, in seconds of the page's clock, or 0. */
  ends = 0;
  seconds = 0;

  private readonly ctx: Ctx;
  private wide = 1000;
  private scale = 1;
  private ratio = 1;
  private slow = 0;
  private gavelAngle = GAVEL_UP;
  private gavelSpeed = 0;
  private bangAt = -99;
  private hasHit = true;
  private shake = 0;
  private stamp = '';
  private stampAt = -99;
  private typingUntil = 0;
  private winAt = -99;
  private mouthNow = 0;
  private armNow = 0;
  private scraps: Scrap[] = [];
  private readonly random = seeded(20261225);
  private readonly sprites = new Map<string, HTMLCanvasElement>();
  onHit: () => void = () => {};

  constructor(private readonly canvas: HTMLCanvasElement) {
    this.ctx = canvas.getContext('2d')!;
    this.ratio = Math.min(2, window.devicePixelRatio || 1);
  }

  /** Where the exhibit stands, as fractions of the page's width and height, for the photo that is laid over the picture. */
  easel(): { left: number; top: number; width: number; height: number } {
    const w = 216;
    const h = 144;
    return { left: (this.wide / 2 - w / 2) / this.wide, top: 430 / STAGE_HIGH, width: w / this.wide, height: h / STAGE_HIGH };
  }

  bang(stamp: string, now: number) {
    this.bangAt = now;
    this.hasHit = false;
    this.gavelSpeed = 0;
    this.stamp = stamp.toUpperCase();
    this.stampAt = now + 0.16;
  }

  typed(now: number) {
    this.typingUntil = now + 1.3;
  }

  won(now: number) {
    this.winAt = now;
  }

  /** The marker font has loaded, so everything written before is drawn again. */
  refresh() {
    this.sprites.clear();
  }

  private fit() {
    const { clientWidth, clientHeight } = this.canvas;
    if (clientWidth === 0 || clientHeight === 0) return false;
    const w = Math.round(clientWidth * this.ratio);
    const h = Math.round(clientHeight * this.ratio);
    if (this.canvas.width !== w || this.canvas.height !== h) {
      this.canvas.width = w;
      this.canvas.height = h;
    }
    const scale = h / STAGE_HIGH;
    if (Math.abs(scale - this.scale) > 0.0005 || Math.abs(w / scale - this.wide) > 0.5) {
      this.sprites.clear();
    }
    this.scale = scale;
    this.wide = w / scale;
    return true;
  }

  /**
   * A piece of the stage, drawn once and kept as a picture. Card and felt take long to draw, and almost nothing on the stage changes its shape from one frame to the next.
   * @param area What it covers, in the units of whoever draws it: left, top, right, bottom.
   * @param unit How many pixels one of those units is.
   */
  private kept(key: string, area: Area, unit: number, paint: (ctx: Ctx) => void): HTMLCanvasElement {
    const known = this.sprites.get(key);
    if (known) {
      this.sprites.delete(key);
      this.sprites.set(key, known);
      return known;
    }
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.ceil((area[2] - area[0]) * unit));
    canvas.height = Math.max(1, Math.ceil((area[3] - area[1]) * unit));
    const ctx = canvas.getContext('2d')!;
    ctx.setTransform(unit, 0, 0, unit, -area[0] * unit, -area[1] * unit);
    paint(ctx);
    this.sprites.set(key, canvas);
    if (this.sprites.size > MOST_SPRITES) {
      this.sprites.delete(this.sprites.keys().next().value!);
    }
    return canvas;
  }

  /** Something that stands still: drawn where it is, in the units of the stage. */
  private still(ctx: Ctx, key: string, area: Area, paint: (ctx: Ctx) => void) {
    ctx.drawImage(this.kept(key, area, this.scale, paint), area[0], area[1], area[2] - area[0], area[3] - area[1]);
  }

  /** A puppet in one of its poses, put down at a place, a size and a lean. */
  private puppet(ctx: Ctx, key: string, area: Area, x: number, y: number, size: number, lean: number, paint: (ctx: Ctx) => void) {
    const picture = this.kept(key, area, this.scale * size, paint);
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(lean);
    ctx.drawImage(picture, area[0] * size, area[1] * size, (area[2] - area[0]) * size, (area[3] - area[1]) * size);
    ctx.restore();
  }

  draw(t: number, dt: number) {
    // A machine that can't keep up gets fewer pixels
    this.slow = dt > 0.024 ? this.slow + 1 : Math.max(0, this.slow - 0.25);
    if (this.slow > 45 && this.ratio > 1) {
      this.ratio = 1;
      this.slow = 0;
    }
    if (!this.fit()) return;
    const ctx = this.ctx;
    const W = this.wide;
    const cx = W / 2;
    this.move(t, dt);

    ctx.setTransform(this.scale, 0, 0, this.scale, 0, 0);
    ctx.save();
    if (this.shake > 0.01) {
      ctx.translate(Math.sin(t * 90) * this.shake * 9, Math.cos(t * 70) * this.shake * 7);
    }

    this.room(ctx, W, cx);
    this.juryBox(ctx, cx, t);
    this.bench(ctx, cx, t);
    this.reporter(ctx, cx, t);
    this.clock(ctx, t);
    this.floorRow(ctx, cx, t);
    this.pointer(ctx, cx, t);
    this.paper(ctx, t);
    ctx.restore();
    this.stamped(ctx, cx, W, t);
  }

  private move(t: number, dt: number) {
    const s = this.state;
    const heard = s.speaking ? this.heard() : null;
    const wanted = !s.speaking ? 0 : heard ?? 0.25 + 0.75 * Math.abs(Math.sin(t * 9.5) * Math.sin(t * 3.1 + 1));
    this.mouthNow += (Math.max(0, Math.min(1, wanted)) - this.mouthNow) * Math.min(1, dt * 22);
    this.armNow += ((s.speaking ? 1 : 0) - this.armNow) * Math.min(1, dt * 6);

    // The gavel falls fast, hits once and comes back up slowly
    const since = t - this.bangAt;
    if (since >= 0 && since < 0.9 && !this.hasHit) {
      this.gavelSpeed += dt * 60;
      this.gavelAngle += this.gavelSpeed * dt * 4;
      if (this.gavelAngle >= GAVEL_DOWN) {
        this.gavelAngle = GAVEL_DOWN;
        this.hasHit = true;
        this.shake = 1;
        this.onHit();
        this.burst(this.wide / 2 + 318, 364, 26, t);
      }
    } else {
      this.gavelAngle += (GAVEL_UP + Math.sin(t * 1.3) * 0.03 - this.gavelAngle) * Math.min(1, dt * 3.2);
    }
    this.shake *= Math.pow(0.002, dt);

    if (t - this.winAt < 7 && this.random() < dt * 26) {
      this.scraps.push(this.scrap(this.random() * this.wide, -20, (this.random() - 0.5) * 60, 80 + this.random() * 120, t));
    }
    for (const scrap of this.scraps) {
      scrap.vy += 420 * dt;
      scrap.vx *= Math.pow(0.4, dt);
      scrap.x += scrap.vx * dt;
      scrap.y += Math.min(scrap.vy, 260) * dt;
      scrap.turn += scrap.spin * dt;
    }
    this.scraps = this.scraps.filter((scrap) => scrap.y < STAGE_HIGH + 30 && t - scrap.born < 9);
  }

  private scrap(x: number, y: number, vx: number, vy: number, t: number): Scrap {
    return { x, y, vx, vy, spin: (this.random() - 0.5) * 12, turn: this.random() * 6, size: 7 + this.random() * 9, color: SCRAP_COLORS[Math.floor(this.random() * SCRAP_COLORS.length)], born: t };
  }

  private burst(x: number, y: number, count: number, t: number) {
    for (let i = 0; i < count; i++) {
      const a = -Math.PI * this.random();
      const speed = 160 + this.random() * 380;
      this.scraps.push(this.scrap(x, y, Math.cos(a) * speed, Math.sin(a) * speed - 120, t));
    }
  }

  /** How a puppet holds itself now. The mouth and the arm move in a few steps, so that each pose can be kept as a picture. */
  private pose(key: string, index: number, t: number): Stance {
    const s = this.state;
    const isSpeaker = s.speaker === key;
    const every = 3.4 + index * 0.43;
    const talk = isSpeaker ? Math.round(this.mouthNow * 4) : 0;
    const arm = isSpeaker ? Math.round(this.armNow * 3) : 0;
    const blink = (t + index * 1.7) % every < 0.13 ? 1 : 0;
    return {
      pose: { talk: talk / 4, blink, tilt: 0, arm: arm / 3, t: 0 },
      name: `${talk}${arm}${blink}`,
      lean: isSpeaker && s.speaking ? Math.sin(t * 3.3) * 0.035 : Math.sin(t * 0.8 + index) * 0.012,
      lift: isSpeaker && s.speaking ? Math.abs(Math.sin(t * 5.2)) * 5 : 0,
    };
  }

  private room(ctx: Ctx, W: number, cx: number) {
    this.still(ctx, 'room', [0, 0, W, STAGE_HIGH], (c) => {
      c.fillStyle = card(c, CARDBOARD_LIGHT);
      c.fillRect(-20, -20, W + 40, 640);

      // Bunting of felt along the top
      const colors = [RED, MUSTARD, GREEN, CREAM];
      c.beginPath();
      c.moveTo(-10, 18);
      for (let x = 0; x <= W + 60; x += 60) {
        c.quadraticCurveTo(x - 30, 34, x, 22 + Math.sin(x) * 3);
      }
      c.lineWidth = 2;
      c.strokeStyle = INK;
      c.stroke();
      for (let i = 0, x = 14; x < W; i++, x += 60) {
        c.save();
        c.translate(x + 16, 27);
        c.rotate(Math.sin(i * 2.3) * 0.07);
        c.beginPath();
        c.moveTo(-19, 0);
        c.lineTo(19, 0);
        c.lineTo(0, 44);
        c.closePath();
        patch(c, felt(c, colors[i % colors.length]), 4);
        c.restore();
      }

      // The panelling and the floor are card of a darker cut
      c.fillStyle = card(c, CARDBOARD);
      c.fillRect(-20, 600, W + 40, 130);
      c.fillStyle = 'rgba(60,35,10,0.25)';
      c.fillRect(-20, 600, W + 40, 6);
      c.strokeStyle = 'rgba(60,35,10,0.3)';
      c.lineWidth = 3;
      for (let x = 40; x < W; x += 130) {
        c.strokeRect(x, 624, 100, 84);
      }
      c.fillStyle = card(c, CARDBOARD_DARK, false);
      c.fillRect(-20, 730, W + 40, 200);
      c.fillStyle = 'rgba(0,0,0,0.18)';
      c.fillRect(-20, 730, W + 40, 10);
    });

    // A spot of light on the wall behind whoever has the floor
    const spot = this.spotOf(cx);
    if (spot && this.armNow > 0.02) {
      const glow = ctx.createRadialGradient(spot[0], spot[1], 20, spot[0], spot[1], 250);
      glow.addColorStop(0, `rgba(255,248,225,${0.5 * this.armNow})`);
      glow.addColorStop(1, 'rgba(255,248,225,0)');
      ctx.fillStyle = glow;
      ctx.fillRect(spot[0] - 260, spot[1] - 260, 520, 520);
    }

    // The sign hangs a little to the left, out of the way of the gavel
    const title = this.state.sign || 'Small Claims';
    const wide = Math.min(W - 420, 430);
    this.still(ctx, `sign|${title}`, [cx - 70 - wide / 2 - 20, 0, cx - 70 + wide / 2 + 20, 160], (c) => {
      const [first, second] = split(title);
      c.translate(cx - 70, 0);
      c.strokeStyle = INK;
      c.lineWidth = 2;
      for (const way of [-1, 1]) {
        c.beginPath();
        c.moveTo(way * (wide / 2 - 40), 0);
        c.lineTo(way * (wide / 2 - 30), 46);
        c.stroke();
      }
      box(c, -wide / 2, 40, wide, second ? 84 : 76, 10);
      cutCard(c, card(c, CARDBOARD_LIGHT));
      if (second) {
        marker(c, first, 0, 64, 27, INK, wide - 44);
        marker(c, second, 0, 98, 27, INK, wide - 44);
      } else {
        marker(c, first, 0, 79, 40, INK, wide - 44);
      }
    });
  }

  private spotOf(cx: number): [number, number] | null {
    switch (this.state.speaker) {
      case 'judge':
        return [cx, 200];
      case 'puff':
      case 'claim':
      case 'sock':
        return [cx - this.reach(), 500];
      case 'sly':
      case 'defence':
      case 'mitten':
        return [cx + this.reach(), 500];
      default:
        return null;
    }
  }

  /** How far from the middle the two lawyers stand. */
  private reach() {
    return Math.min(360, this.wide * 0.32);
  }

  private juryBox(ctx: Ctx, cx: number, t: number) {
    const jury = this.state.jury;
    const left = 14;
    const right = Math.max(left + 150, cx - 250);
    const wide = right - left;
    const shown = jury.slice(0, 8);
    const perRow = Math.max(2, Math.min(4, Math.floor(wide / 62)));
    for (let i = shown.length - 1; i >= 0; i--) {
      const juror = shown[i];
      const row = Math.floor(i / perRow);
      const inRow = Math.min(perRow, shown.length - row * perRow);
      const x = left + (wide * ((i % perRow) + 0.5)) / inRow;
      const y = 330 - row * 70;
      const stance = this.pose(`juror${i}`, i + 4, t);
      const hop = juror.vote !== '-' ? Math.abs(Math.sin(t * 5 + i)) * 4 : 0;
      if (juror.isPuppet) {
        const stripe = STRIPES[i % STRIPES.length];
        this.puppet(ctx, `sock${stripe}|${stance.name}`, SOCK_AREA, x, y - hop, 0.5, stance.lean, (c) => sock(c, stance.pose, stripe));
      } else {
        const initial = initialOf(juror.name);
        this.puppet(ctx, `juror${initial}|${stance.name}`, PEG_AREA, x, y - hop, 0.5, stance.lean, (c) => peg(c, stance.pose, WOOL, initial, INK));
      }

      // A card held up for the vote: blank while the vote is secret, and in the colour of the side once it is counted
      if (juror.vote !== '-') {
        const color = juror.vote === 'c' ? MUSTARD : juror.vote === 'd' ? GREEN : CREAM;
        this.puppet(ctx, `vote${color}`, [-20, -24, 20, 24], x + 22, y - 62 - hop, 1, 0.15, (c) => {
          box(c, -12, -16, 24, 30, 4);
          patch(c, felt(c, color), 4);
        });
      }
    }
    this.still(ctx, `jurybox|${jury.length > shown.length ? jury.length - shown.length : 0}`, [left - 20, 316, right + 20, 480], (c) => {
      box(c, left, 336, wide, 112, 10);
      cutCard(c, card(c, CARDBOARD));
      marker(c, 'JURY', left + wide / 2, 392, 46, 'rgba(43,33,26,0.75)', wide - 30);
      if (jury.length > shown.length) {
        marker(c, `+${jury.length - shown.length}`, right - 28, 356, 22, INK);
      }
    });
  }

  private reporter(ctx: Ctx, cx: number, t: number) {
    const stance = this.pose('dot', 9, t);
    const typing = t < this.typingUntil ? 1 + (Math.floor(t * 11) % 4) : 0;
    const lines = Math.min(this.state.typed, 3) + (this.state.typed % 3) * 10;
    this.puppet(ctx, `dot|${stance.name}|${typing}|${lines}`, DOT_AREA, cx, 672, 0.8, typing ? Math.sin(t * 20) * 0.02 : 0, (c) =>
      dot(c, { ...stance.pose, t: typing * 0.09 }, typing ? 1 : 0, this.state.typed),
    );
    this.still(ctx, 'dotdesk', [cx - 96, 660, cx + 96, 740], (c) => {
      box(c, cx - 76, 674, 152, 44, 8);
      cutCard(c, card(c, CARDBOARD));
    });
  }

  private bench(ctx: Ctx, cx: number, t: number) {
    const stance = this.pose('judge', 0, t);
    this.puppet(ctx, `judge|${stance.name}`, JUDGE_AREA, cx, 404 - stance.lift * 0.5, 0.94, stance.lean, (c) => judge(c, stance.pose));

    this.still(ctx, 'bench', [cx - 270, 320, cx + 410, 640], (c) => {
      // The bench: one big box, with a strip of red felt along its top
      box(c, cx - 230, 398, 460, 210, 14);
      cutCard(c, card(c, CARDBOARD), 18);
      feltBox(c, felt(c, RED), cx - 244, 386, 488, 34, 12, 'rgba(255,255,255,0.4)', 8);
      box(c, cx - 150, 440, 300, 124, 8);
      c.lineWidth = 4;
      c.strokeStyle = 'rgba(60,35,10,0.35)';
      c.stroke();

      // The scales of justice, drawn on with a marker
      c.save();
      c.translate(cx, 502);
      c.strokeStyle = 'rgba(43,33,26,0.8)';
      c.lineWidth = 4;
      c.lineCap = 'round';
      c.beginPath();
      c.moveTo(0, -38);
      c.lineTo(0, 40);
      c.moveTo(-26, 40);
      c.lineTo(26, 40);
      c.moveTo(-62, -30);
      c.lineTo(62, -30);
      for (const way of [-1, 1]) {
        c.moveTo(way * 62, -30);
        c.lineTo(way * 82, 10);
        c.moveTo(way * 62, -30);
        c.lineTo(way * 42, 10);
        c.moveTo(way * 88, 10);
        c.quadraticCurveTo(way * 62, 34, way * 36, 10);
        c.closePath();
      }
      c.stroke();
      c.restore();

      // The judge's lunch waits on the bench
      c.save();
      c.translate(cx - 170, 384);
      c.rotate(-0.08);
      for (const [y, material] of [[0, card(c, CARDBOARD_LIGHT, false)], [-9, felt(c, GREEN)], [-15, felt(c, MUSTARD)], [-23, card(c, CARDBOARD_LIGHT, false)]] as [number, CanvasPattern][]) {
        c.beginPath();
        c.moveTo(-34, y);
        c.lineTo(34, y);
        c.lineTo(28, y - 9);
        c.lineTo(-28, y - 9);
        c.closePath();
        patch(c, material, 3);
      }
      c.restore();

      // The block that the gavel comes down on has a stand of its own
      box(c, cx + 250, 388, 136, 220, 10);
      cutCard(c, card(c, CARDBOARD));
      feltBox(c, felt(c, INK), cx + 244, 364, 148, 28, 8, '', 6);
    });

    // The gavel is in the judge's hand
    this.puppet(ctx, 'sleeve', [-30, -50, 90, 50], cx + 78, 298, 1, -0.75, (c) => feltBox(c, felt(c, INK), -6, -22, 70, 44, 20, '', 5));
    this.puppet(ctx, 'gavel', GAVEL_AREA, cx + 120, 268, 1, this.gavelAngle, (c) => {
      gavel(c, 0);
      feltBlob(c, felt(c, INK), 0, 4, 26, 24, 'rgba(255,255,255,0.28)', 6);
    });
  }

  private clock(ctx: Ctx, t: number) {
    if (this.ends <= 0 || this.seconds <= 0) return;
    const left = Math.max(0, this.ends - t);
    const part = Math.min(1, left / this.seconds);
    const hurry = left < 6 ? 1 + Math.abs(Math.sin(t * 8)) * 0.07 : 1;
    this.puppet(ctx, 'clock', [-70, -70, 70, 76], 72, 128, hurry, 0, (c) => {
      blob(c, 0, 0, 54, 54);
      cutCard(c, card(c, CARDBOARD_LIGHT, false));
    });
    ctx.save();
    ctx.translate(72, 128);
    ctx.scale(hurry, hurry);
    ctx.beginPath();
    ctx.moveTo(0, 0);
    ctx.arc(0, 0, 42, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * part);
    ctx.closePath();
    ctx.fillStyle = RED;
    ctx.fill();
    marker(ctx, `${Math.ceil(left)}`, 0, 2, 36, part > 0.45 ? CREAM : INK);
    ctx.restore();
  }

  private floorRow(ctx: Ctx, cx: number, t: number) {
    const s = this.state;
    const reach = this.reach();
    const near = Math.max(118, reach * 0.42);
    const hop = (side: number) => (s.winner === side ? Math.abs(Math.sin(t * 7)) * 22 : 0);
    const sulk = (side: number) => (s.winner >= 0 && s.winner !== side ? 0.16 : 0);

    for (const side of [0, 1]) {
      const way = side === 0 ? -1 : 1;
      const name = side === 0 ? s.claim : s.defence;
      const isPuppet = side === 0 ? s.claimPuppet : s.defencePuppet;
      const color = side === 0 ? MUSTARD : GREEN;
      const ink = side === 0 ? INK : CREAM;

      // The lawyer, behind a lectern
      const lx = cx + way * reach;
      const lawyer = this.pose(side === 0 ? 'puff' : 'sly', 1 + side, t);
      if (side === 0) {
        this.puppet(ctx, `puff|${lawyer.name}`, PUFF_AREA, lx, 772 - lawyer.lift, 0.92, lawyer.lean, (c) => puff(c, lawyer.pose));
      } else {
        this.puppet(ctx, `sly|${lawyer.name}`, SLY_AREA, lx, 772 - lawyer.lift, 0.92, lawyer.lean, (c) => sly(c, lawyer.pose));
      }
      this.still(ctx, `lectern${side}`, [lx - 124, 650, lx + 124, STAGE_HIGH], (c) => {
        c.beginPath();
        c.moveTo(lx - 94, 684);
        c.lineTo(lx + 94, 684);
        c.lineTo(lx + 80, 910);
        c.lineTo(lx - 80, 910);
        c.closePath();
        cutCard(c, card(c, CARDBOARD));
        feltBox(c, felt(c, color), lx - 102, 672, 204, 26, 10, '', 6);
        plate(c, lx, 734, side === 0 ? 'Sir P. Puff' : 'Ms. F. Sly', 150);
      });

      // The side itself, if somebody has taken it
      if (name) {
        const px = cx + way * near;
        const key = side === 0 ? (isPuppet ? 'sock' : 'claim') : isPuppet ? 'mitten' : 'defence';
        const stance = this.pose(key, 5 + side, t);
        const lean = stance.lean + sulk(side) * way;
        const y = 806 - hop(side) - stance.lift;
        if (!isPuppet) {
          const initial = initialOf(name);
          this.puppet(ctx, `peg${side}${initial}|${stance.name}`, PEG_AREA, px, y, 0.78, lean, (c) => peg(c, stance.pose, color, initial, ink));
        } else if (side === 0) {
          this.puppet(ctx, `sock${MUSTARD}|${stance.name}`, SOCK_AREA, px, y, 0.78, lean, (c) => sock(c, stance.pose, MUSTARD));
        } else {
          this.puppet(ctx, `mitten|${stance.name}`, MITTEN_AREA, px, y, 0.78, lean, (c) => mitten(c, stance.pose));
        }
        this.still(ctx, `desk${side}`, [px - 86, 794, px + 86, STAGE_HIGH], (c) => {
          box(c, px - 66, 814, 132, 110, 8);
          cutCard(c, card(c, CARDBOARD_LIGHT));
        });
        this.puppet(ctx, `tag${side}|${name}`, [-80, -30, 80, 34], px, 640 - hop(side), 1, 0, (c) => plate(c, 0, 0, name, 118, color, ink));
      }
    }
  }

  private pointer(ctx: Ctx, cx: number, t: number) {
    const waiting = this.state.waiting;
    if (!waiting) return;
    const reach = this.reach();
    const near = Math.max(118, reach * 0.42);
    const [x, y] = waiting === 'jury' ? [14 + (Math.max(164, cx - 250) - 14) / 2, 196] : [cx + (waiting === 'claim' ? -near : near), 596];
    this.puppet(ctx, 'pointer', [-40, -46, 40, 30], x, y + Math.sin(t * 6) * 9, 1, 0, (c) => {
      c.beginPath();
      c.moveTo(-24, -30);
      c.lineTo(24, -30);
      c.lineTo(0, 12);
      c.closePath();
      patch(c, felt(c, RED), 6);
    });
  }

  private paper(ctx: Ctx, t: number) {
    for (const scrap of this.scraps) {
      ctx.save();
      ctx.translate(scrap.x, scrap.y);
      ctx.rotate(scrap.turn);
      ctx.scale(1, Math.cos(scrap.turn * 1.7));
      ctx.globalAlpha = Math.max(0, Math.min(1, (9 - (t - scrap.born)) * 2));
      ctx.fillStyle = scrap.color;
      ctx.fillRect(-scrap.size / 2, -scrap.size / 3, scrap.size, scrap.size * 0.66);
      ctx.restore();
    }
  }

  private stamped(ctx: Ctx, cx: number, W: number, t: number) {
    const age = t - this.stampAt;
    const stays = this.state.winner >= 0;
    if (!this.stamp || age < 0 || (!stays && age > STAMP_SECONDS)) return;
    const pop = age < 0.14 ? 1.7 - (age / 0.14) * 0.7 : 1;
    const fade = stays ? 1 : Math.min(1, (STAMP_SECONDS - age) / 0.4);

    // The verdict is stamped across the court, and then it settles on the front of the bench for as long as the court sits
    const settled = stays ? ease((age - 2.4) / 0.6) : 0;
    ctx.save();
    ctx.translate(cx, 330 + settled * 172);
    ctx.rotate(-0.12 + settled * 0.07);
    ctx.scale(pop * (1 - settled * 0.62), pop * (1 - settled * 0.62));
    ctx.globalAlpha = 0.92 * fade;
    const size = Math.min(110, ((W - 120) / Math.max(5, this.stamp.length)) * 1.45);
    ctx.font = `${size}px "Permanent Marker", "Comic Sans MS", cursive`;
    const wide = ctx.measureText(this.stamp).width + size * 0.7;
    box(ctx, -wide / 2, -size * 0.78, wide, size * 1.5, 14);
    ctx.fillStyle = 'rgba(255,248,232,0.86)';
    ctx.fill();
    ctx.lineWidth = size * 0.09;
    ctx.strokeStyle = RED;
    ctx.stroke();
    box(ctx, -wide / 2 + size * 0.13, -size * 0.78 + size * 0.13, wide - size * 0.26, size * 1.5 - size * 0.26, 8);
    ctx.lineWidth = size * 0.035;
    ctx.stroke();
    marker(ctx, this.stamp, 0, size * 0.02, size, RED);
    ctx.restore();
  }
}

/** What a picture covers: left, top, right, bottom. */
type Area = [number, number, number, number];

interface Stance {
  pose: Pose;
  /** Tells one pose from another, for the pictures that are kept. */
  name: string;
  lean: number;
  lift: number;
}

const MOST_SPRITES = 110;
const JUDGE_AREA: Area = [-140, -330, 140, 70];
const PUFF_AREA: Area = [-120, -350, 190, 60];
const SLY_AREA: Area = [-170, -340, 200, 60];
const DOT_AREA: Area = [-80, -190, 80, 30];
const SOCK_AREA: Area = [-56, -176, 56, 50];
const MITTEN_AREA: Area = [-64, -170, 90, 50];
const PEG_AREA: Area = [-56, -186, 56, 50];
const GAVEL_AREA: Area = [-150, -290, 150, 50];

function ease(part: number): number {
  const p = Math.max(0, Math.min(1, part));
  return p * p * (3 - 2 * p);
}

/** A name on a strip of card, as on a desk. */
function plate(ctx: Ctx, x: number, y: number, text: string, wide: number, color = '', ink = INK) {
  if (color) {
    feltBox(ctx, felt(ctx, color), x - wide / 2, y - 19, wide, 38, 8, '', 4);
  } else {
    box(ctx, x - wide / 2, y - 19, wide, 38, 6);
    patch(ctx, CREAM, 4, 'rgba(0,0,0,0.08)');
  }
  marker(ctx, text, x, y + 1, 24, ink, wide - 16);
}

function initialOf(name: string): string {
  return (Array.from(name.trim())[0] ?? '?').toUpperCase();
}

/** A long title goes on two lines, broken near its middle. */
function split(title: string): [string, string] {
  if (title.length <= 16) return [title, ''];
  const middle = title.length / 2;
  let best = -1;
  for (let i = 0; i < title.length; i++) {
    if (title[i] === ' ' && (best < 0 || Math.abs(i - middle) < Math.abs(best - middle))) best = i;
  }
  return best < 0 ? [title, ''] : [title.slice(0, best), title.slice(best + 1)];
}
