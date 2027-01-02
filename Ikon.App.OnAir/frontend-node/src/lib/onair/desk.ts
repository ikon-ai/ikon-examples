import { palette } from './palette';

export interface DeskState {
  /** A programme is on the air. */
  onAir: boolean;
  /** 'nora', 'felix' or nothing. */
  speaker: string;
  speaking: boolean;
  /** Somebody who broke in has the floor. */
  listening: boolean;
  /** This page plays the sound, so its levels are real. */
  hears: boolean;
}

interface Lane {
  key: string;
  name: string;
  role: string;
  colour: string;
  /** One value for each twentieth of a second, oldest first: a level from 0 to 1, or -1 for "speaking, and this page has the sound off". */
  tape: Float32Array;
  peak: number;
  /** The level right now, for the microphone's ring and the meter. */
  now: number;
}

const TAPE = 480;
const STEP = 1 / 20;
const mix = (a: number, b: number, t: number) => a + (b - a) * t;

function rounded(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, r: number) {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.arcTo(x + w, y, x + w, y + h, r);
  ctx.arcTo(x + w, y + h, x, y + h, r);
  ctx.arcTo(x, y + h, x, y, r);
  ctx.arcTo(x, y, x + w, y, r);
  ctx.closePath();
}

/**
 * The studio desk: the ON AIR light and one tape for each host, which runs from right to left and shows the level of their voice as this page plays it.
 * It measures nothing by itself and makes nothing up: a page with the sound off gets a dotted line for whoever speaks.
 */
export class Desk {
  state: DeskState = { onAir: false, speaker: '', speaking: false, listening: false, hears: false };
  /** The level of the voice this page is playing right now, or null when it plays none. */
  heard: () => number | null = () => null;

  private readonly ctx: CanvasRenderingContext2D;
  private readonly lanes: Lane[] = [
    { key: 'nora', name: 'Nora', role: 'explains', colour: palette.nora, tape: new Float32Array(TAPE), peak: 0, now: 0 },
    { key: 'felix', name: 'Felix', role: 'doubts', colour: palette.felix, tape: new Float32Array(TAPE), peak: 0, now: 0 },
  ];
  private level = 0;
  private loudest = 0;
  private owed = 0;
  private glow = 0;
  private scale = 1;

  constructor(private readonly canvas: HTMLCanvasElement) {
    this.ctx = canvas.getContext('2d')!;
  }

  private fit(): [number, number] {
    const w = this.canvas.clientWidth;
    const h = this.canvas.clientHeight;
    const scale = Math.min(2, window.devicePixelRatio || 1);
    if (this.canvas.width !== Math.round(w * scale) || this.canvas.height !== Math.round(h * scale) || scale !== this.scale) {
      this.canvas.width = Math.round(w * scale);
      this.canvas.height = Math.round(h * scale);
      this.scale = scale;
    }
    return [w, h];
  }

  draw(now: number, dt: number) {
    const [w, h] = this.fit();
    if (w === 0 || h === 0) return;
    const { ctx, state } = this;
    const heard = state.hears && state.speaking ? this.heard() : null;
    this.level = mix(this.level, heard ?? 0, Math.min(1, dt * 20));
    this.glow = mix(this.glow, state.onAir ? (state.speaking ? 1 : 0.72) : 0, Math.min(1, dt * 6));

    // The tapes move at one speed whatever the frame rate. Each step of tape holds the loudest moment of its twentieth of a second
    this.loudest = Math.max(this.loudest, this.level);
    this.owed = Math.min(0.25, this.owed + dt);
    for (const lane of this.lanes) {
      const isSpeaker = state.speaking && state.speaker === lane.key;
      lane.now = isSpeaker && heard !== null ? this.level : 0;
      lane.peak = Math.max(lane.now, lane.peak - dt * 0.6);
    }
    while (this.owed >= STEP) {
      this.owed -= STEP;
      for (const lane of this.lanes) {
        const isSpeaker = state.speaking && state.speaker === lane.key;
        lane.tape.copyWithin(0, 1);
        lane.tape[TAPE - 1] = !isSpeaker ? 0 : heard === null ? -1 : this.loudest;
      }
      this.loudest = 0;
    }

    ctx.setTransform(this.scale, 0, 0, this.scale, 0, 0);
    ctx.clearRect(0, 0, w, h);

    // The studio wall: slats of sound-absorbing panel, a little lighter under the light when it is on
    for (let x = 7; x < w; x += 14) {
      const near = Math.max(0, 1 - x / 420) * this.glow;
      ctx.fillStyle = `rgba(${Math.round(236 - 0 * near)},${Math.round(238 - 150 * near)},${Math.round(240 - 180 * near)},${0.028 + 0.05 * near})`;
      ctx.fillRect(x, 0, 6, h);
    }
    const narrow = w < 560;
    const pad = narrow ? 14 : 24;
    const signW = narrow ? 86 : 132;
    const signH = narrow ? 28 : 52;
    const signX = pad;
    const signY = narrow ? pad - 2 : Math.round(h / 2 - signH / 2);
    this.sign(signX, signY, signW, signH, narrow, now);

    const left = narrow ? pad : signX + signW + 28;
    const top = narrow ? signY + signH + 8 : pad;
    const laneH = (h - top - (narrow ? 8 : pad)) / 2;
    this.lanes.forEach((lane, i) => this.lane(lane, left, top + i * laneH, w - pad - left, laneH, narrow, now));
  }

  private sign(x: number, y: number, w: number, h: number, narrow: boolean, now: number) {
    const { ctx, state } = this;
    const lit = this.glow;
    ctx.save();
    rounded(ctx, x, y, w, h, narrow ? 6 : 10);
    if (lit > 0.02) {
      ctx.shadowColor = `rgba(255,68,51,${0.75 * lit})`;
      ctx.shadowBlur = (narrow ? 14 : 30) * lit;
      ctx.fillStyle = `rgba(255,68,51,${0.16 + 0.84 * lit})`;
      ctx.fill();
    }
    ctx.shadowBlur = 0;
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = lit > 0.5 ? palette.red : palette.rule;
    ctx.stroke();
    ctx.fillStyle = lit > 0.5 ? palette.studio : palette.quiet;
    ctx.font = `700 ${narrow ? 12 : 19}px "Space Grotesk", Inter, system-ui, sans-serif`;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    // Letters set apart by hand, because a canvas has no letter spacing everywhere
    const letters = state.onAir ? 'ON AIR' : 'OFF AIR';
    const gap = narrow ? 2 : 4;
    const widths = [...letters].map((c) => ctx.measureText(c).width + gap);
    let cx = x + w / 2 - (widths.reduce((a, b) => a + b, 0) - gap) / 2;
    [...letters].forEach((c, i) => {
      ctx.textAlign = 'left';
      ctx.fillText(c, cx, y + h / 2 + 1);
      cx += widths[i]!;
    });
    ctx.restore();

    if (state.listening && !narrow) {
      const pulse = 0.55 + 0.45 * Math.sin(now * 5);
      ctx.fillStyle = `rgba(236,238,240,${pulse})`;
      ctx.font = '500 10px "JetBrains Mono", ui-monospace, monospace';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'top';
      ctx.fillText('LISTENING', x + w / 2, y + h + 10);
    }
  }

  private lane(lane: Lane, x: number, y: number, w: number, h: number, narrow: boolean, now: number) {
    const { ctx, state } = this;
    const isSpeaker = state.speaking && state.speaker === lane.key;
    const level = lane.now;
    const r = narrow ? 13 : 21;
    const labelW = narrow ? 2 * r + 62 : 2 * r + 100;
    const mid = y + h / 2;
    const cx = x + r + 2;

    // The host's microphone: a disc with their initial, and a ring that opens with their voice
    if (isSpeaker && level > 0.02) {
      ctx.beginPath();
      ctx.arc(cx, mid, r + 2 + level * (narrow ? 5 : 8), 0, Math.PI * 2);
      ctx.fillStyle = lane.colour;
      ctx.globalAlpha = 0.16 + level * 0.2;
      ctx.fill();
      ctx.globalAlpha = 1;
    }
    ctx.beginPath();
    ctx.arc(cx, mid, r, 0, Math.PI * 2);
    ctx.fillStyle = isSpeaker ? lane.colour : palette.panel;
    ctx.fill();
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = isSpeaker ? lane.colour : palette.rule;
    ctx.stroke();
    ctx.fillStyle = isSpeaker ? palette.studio : palette.quiet;
    ctx.font = `700 ${narrow ? 12 : 17}px "Space Grotesk", Inter, system-ui, sans-serif`;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(lane.name[0]!, cx, mid + 1);

    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
    ctx.fillStyle = isSpeaker ? lane.colour : palette.ink;
    ctx.font = `600 ${narrow ? 13 : 17}px "Space Grotesk", Inter, system-ui, sans-serif`;
    ctx.fillText(lane.name, cx + r + 16, mid + (narrow ? 4 : 0));
    if (!narrow) {
      ctx.fillStyle = palette.quiet;
      ctx.font = '500 10px "JetBrains Mono", ui-monospace, monospace';
      ctx.fillText(lane.role.toUpperCase(), cx + r + 16, mid + 16);
    }

    // The tape, newest at the right
    const meterW = narrow ? 0 : 54;
    const tapeX = x + labelW;
    const tapeW = w - labelW - meterW - (narrow ? 0 : 16);
    const pitch = 3;
    const count = Math.min(TAPE, Math.floor(tapeW / pitch));
    const reach = Math.max(6, h / 2 - (narrow ? 5 : 9));
    ctx.fillStyle = palette.rule;
    ctx.fillRect(tapeX, mid - 0.5, tapeW, 1);

    for (let i = 0; i < count; i++) {
      const value = lane.tape[TAPE - 1 - i]!;
      if (value === 0) continue;
      const bx = tapeX + tapeW - (i + 1) * pitch;
      const fade = 1 - (i / count) * 0.78;
      if (value < 0) {
        if (i % 2 === 0) {
          ctx.globalAlpha = 0.55 * fade;
          ctx.fillStyle = lane.colour;
          ctx.fillRect(bx, mid - 1.5, 2, 3);
        }
        continue;
      }
      // A pause inside a sentence is a pause on the tape
      if (value < 0.025) continue;
      const bar = Math.max(1.5, Math.pow(value, 0.8) * reach);
      ctx.globalAlpha = fade;
      ctx.fillStyle = lane.colour;
      ctx.fillRect(bx, mid - bar, 2, bar * 2);
    }
    ctx.globalAlpha = 1;

    // The head that writes the tape
    ctx.fillStyle = state.listening ? palette.you : isSpeaker ? lane.colour : palette.rule;
    ctx.fillRect(tapeX + tapeW, mid - reach, 2, reach * 2);

    if (!narrow) {
      // The meter: twelve lamps, with the last peak held for a moment
      const lamps = 12;
      const mx = tapeX + tapeW + 16;
      const lampW = (meterW - 16 - (lamps - 1) * 1.5) / lamps;
      const litLamps = Math.round(Math.pow(lane.now, 0.8) * lamps);
      const peakLamp = Math.round(Math.pow(lane.peak, 0.8) * lamps) - 1;
      for (let i = 0; i < lamps; i++) {
        const on = i < litLamps || (i === peakLamp && lane.peak > 0.03);
        ctx.fillStyle = on ? (i >= lamps - 2 ? palette.red : lane.colour) : palette.rule;
        ctx.globalAlpha = on ? 1 : 0.7;
        ctx.fillRect(mx + i * (lampW + 1.5), mid - 7, lampW, 14);
      }
      ctx.globalAlpha = 1;
    }
    void now;
  }
}
