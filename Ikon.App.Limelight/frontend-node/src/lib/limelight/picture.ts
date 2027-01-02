export type Mood = 'idle' | 'thinking' | 'asking' | 'cheering';

export interface Cue {
  mood: Mood;
  /** How open the mouth is, from 0 to 1, or null when the host is silent. */
  open: number | null;
  /** Lit in place of the face, with the seconds it has been there. */
  word: { text: string; age: number } | null;
  /** From 1 to 0 while time runs, else null. */
  left: number | null;
  /** Seconds since something was revealed. */
  burst: number;
}

/** Draws what the bulbs show, one pixel for each bulb. The red channel is all that is used. */
export class Picture {
  readonly canvas = document.createElement('canvas');
  private readonly g = this.canvas.getContext('2d', { willReadFrequently: true })!;
  private blink = 2;
  private look = { x: 0, y: 0, toX: 0, toY: 0, next: 0 };

  size(w: number, h: number) {
    this.canvas.width = w;
    this.canvas.height = h;
  }

  /** @param faceHeight How much of the wall's height is free for the face, from 0 to 1. */
  draw(t: number, dt: number, cue: Cue, faceHeight: number): Uint8ClampedArray {
    const { width: w, height: h } = this.canvas;
    const g = this.g;
    g.globalCompositeOperation = 'source-over';
    g.fillStyle = '#000';
    g.fillRect(0, 0, w, h);
    g.globalCompositeOperation = 'lighter';
    this.shimmer(t, cue, w, h);
    const area = h * faceHeight;
    if (cue.word) this.word(cue.word.text, cue.word.age, w, area);
    else this.face(t, dt, cue, w / 2, area * 0.58, Math.min(area * 0.37, w * 0.3));
    this.frame(t, cue, w, h);
    return g.getImageData(0, 0, w, h).data;
  }

  private grey(v: number) {
    const n = Math.round(Math.max(0, Math.min(1, v)) * 255);
    return `rgb(${n},${n},${n})`;
  }

  /** The wall is never quite still: a slow swell, and a ring of light when something is revealed. */
  private shimmer(t: number, cue: Cue, w: number, h: number) {
    const g = this.g;
    for (let y = 0; y < h; y++)
      for (let x = 0; x < w; x++) {
        let v = 0.05 + 0.045 * Math.sin(x * 0.17 + t * 0.7) * Math.sin(y * 0.23 - t * 0.5);
        if (cue.burst < 2.2) {
          const d = Math.hypot(x - w / 2, y - h * 0.2) - cue.burst * w * 0.55;
          v += Math.exp(-d * d * 0.03) * 0.6 * (1 - cue.burst / 2.2);
        }
        if (v < 0.02) continue;
        g.fillStyle = this.grey(v);
        g.fillRect(x, y, 1, 1);
      }
  }

  /** A row of bulbs around the edge. While time runs, they go out one by one. */
  private frame(t: number, cue: Cue, w: number, h: number) {
    const around = 2 * (w + h) - 4;
    for (let i = 0; i < around; i++) {
      // Starts from the middle of the top and goes round clockwise
      let p = (i + Math.floor(w / 2)) % around;
      let x: number, y: number;
      if (p < w) [x, y] = [p, 0];
      else if ((p -= w) < h - 1) [x, y] = [w - 1, p + 1];
      else if ((p -= h - 1) < w - 1) [x, y] = [w - 2 - p, h - 1];
      else [x, y] = [0, h - 2 - (p - (w - 1))];
      const chase = (((i - t * (cue.mood === 'cheering' ? 26 : cue.mood === 'thinking' ? 16 : 7)) % 6) + 6) % 6 < 2;
      let v = chase ? 0.75 : 0.14;
      if (cue.left !== null) {
        const isOn = 1 - i / around <= cue.left;
        const hurry = cue.left < 0.25 ? 0.65 + 0.35 * Math.sin(t * 14) : 1;
        v = isOn ? hurry : 0.03;
      }
      this.g.fillStyle = this.grey(v);
      this.g.fillRect(x, y, 1, 1);
    }
  }

  private word(text: string, age: number, w: number, area: number) {
    const g = this.g;
    const size = Math.max(9, Math.min(area * 0.62, 34));
    g.font = `800 ${size}px "Archivo", sans-serif`;
    g.textBaseline = 'middle';
    g.textAlign = 'left';
    const wide = g.measureText(text).width;
    g.fillStyle = this.grey(Math.min(1, age * 4));
    // What doesn't fit runs across, as on an old news sign
    const x = wide < w - 6 ? (w - wide) / 2 : w - ((age * 30) % (wide + w));
    g.fillText(text, Math.round(x), Math.round(area * 0.55));
  }

  private face(t: number, dt: number, cue: Cue, cx: number, cy: number, r: number) {
    const g = this.g;
    const thinking = cue.mood === 'thinking';
    const cheering = cue.mood === 'cheering';
    this.blink -= dt;
    if (this.blink < -0.13) this.blink = 1.8 + Math.random() * 3;
    const look = this.look;
    if (t > look.next) {
      look.next = t + 0.8 + Math.random() * 2;
      look.toX = thinking ? (Math.random() < 0.5 ? -0.5 : 0.5) : (Math.random() - 0.5) * 0.8;
      look.toY = thinking ? -0.7 : cue.mood === 'asking' ? 0.35 : (Math.random() - 0.5) * 0.4;
    }
    look.x += (look.toX - look.x) * Math.min(1, dt * 9);
    look.y += (look.toY - look.y) * Math.min(1, dt * 9);
    const talking = cue.open !== null;
    const open = cue.open ?? 0;
    const bounce = cheering ? Math.abs(Math.sin(t * 5)) * r * 0.09 : talking ? open * r * 0.05 : Math.sin(t * 1.4) * r * 0.02;
    const y0 = cy - bounce;

    for (const side of [-1, 1]) {
      const x = cx + side * r * 0.52;
      const y = y0 - r * 0.28;
      const lid = this.blink < 0 ? 0.08 : cheering ? 0.62 : thinking ? 0.75 : 1;
      g.fillStyle = this.grey(0.95);
      g.beginPath();
      g.ellipse(x, y, r * 0.3, r * 0.4 * lid, 0, 0, Math.PI * 2);
      g.fill();
      g.globalCompositeOperation = 'source-over';
      if (this.blink >= 0) {
        g.fillStyle = this.grey(0.04);
        g.beginPath();
        g.ellipse(x + look.x * r * 0.18, y + look.y * r * 0.2, r * 0.12, r * 0.15, 0, 0, Math.PI * 2);
        g.fill();
      }
      g.globalCompositeOperation = 'lighter';
      const raised = (talking ? open * 0.12 : 0) + (cheering ? 0.1 : 0) + (thinking && side > 0 ? 0.16 : 0);
      g.strokeStyle = this.grey(0.7);
      g.lineWidth = Math.max(1.1, r * 0.09);
      g.lineCap = 'round';
      g.beginPath();
      g.moveTo(x - r * 0.28, y - r * (0.58 + raised + (side < 0 ? 0 : 0.06)));
      g.lineTo(x + r * 0.28, y - r * (0.58 + raised + (side < 0 ? 0.06 : 0)));
      g.stroke();
    }

    const my = y0 + r * 0.5;
    const wide = r * (thinking ? 0.24 : cheering ? 0.66 : 0.52) * (1 - open * 0.18);
    g.fillStyle = this.grey(0.9);
    g.strokeStyle = this.grey(0.9);
    g.lineWidth = Math.max(1.3, r * 0.1);
    if (open > 0.06 || (cheering && !talking)) {
      const deep = r * (talking ? 0.1 + open * 0.5 : 0.4);
      g.beginPath();
      g.moveTo(cx - wide, my - deep * 0.1);
      g.quadraticCurveTo(cx, my + deep * 0.05, cx + wide, my - deep * 0.1);
      g.quadraticCurveTo(cx + wide * 0.7, my + deep, cx, my + deep);
      g.quadraticCurveTo(cx - wide * 0.7, my + deep, cx - wide, my - deep * 0.1);
      g.fill();
    } else {
      g.beginPath();
      g.moveTo(cx - wide, my);
      g.quadraticCurveTo(cx, my + r * (thinking ? 0 : 0.26), cx + wide, my - (thinking ? r * 0.08 : 0));
      g.stroke();
    }
  }
}
