import { AMBER, CYAN, FIGURE_FONT, HAIRLINE, LABEL_FONT, PANEL, RAISED, RED, SLATE, WALL, WHITE, fade } from './palette';
import { EACH, LINES, PER_LINE, type Readings, TICKS_PER_SECOND } from './store';

export interface Sensor {
  key: string;
  name: string;
  short: string;
  unit: string;
  low: number;
  high: number;
  alarmLow: number | null;
  alarmHigh: number | null;
  decimals: number;
  part: string;
}

export interface Finding {
  id: number;
  line: number;
  gauge: number;
  also: number[];
  stage: 'early' | 'rising' | 'alarm';
  method: string;
  fromTick: number;
  atTick: number;
  expected: number | null;
  band: number;
  isTaken: boolean;
}

export interface LineState {
  isSlowed: boolean;
  isStopped: boolean;
  isTripped: boolean;
  stopLeft: number;
  lookLeft: number;
  isLearning: boolean;
}

/** What the server says the wall shows. The readings themselves come beside it, four times a second. */
export interface Scene {
  sensors: Sensor[];
  lines: LineState[];
  findings: Finding[];
  /** The line a narrow page shows. */
  line: number;
  /** The finding that is being said aloud, or 0. */
  speaking: number;
  /** The chart that an answer points at, or -1. */
  litLine: number;
  litGauge: number;
}

// How much time a small chart and the large one show
const SMALL = 2 * 60 * TICKS_PER_SECOND;
const LARGE = 6 * 60 * TICKS_PER_SECOND;
const WIDE = 1024;

interface Box {
  x: number;
  y: number;
  w: number;
  h: number;
}

/** One sensor's tile: where it is and how it looks now, each of which glides to where it should be. */
interface Tile extends Box {
  alpha: number;
  low: number;
  high: number;
  /** How large it is drawn: 0 small, 1 large. */
  grown: number;
  shown: string;
  isPlaced: boolean;
}

const ease = (from: number, to: number, k: number) => from + (to - from) * k;

/** Draws the wall on a canvas. It decides nothing: which sensor has a finding, and how far that has got, is in the scene. */
export class Wall {
  private readonly ctx: CanvasRenderingContext2D;
  private readonly tiles: Tile[] = Array.from({ length: EACH }, () => ({ x: 0, y: 0, w: 0, h: 0, alpha: 1, low: 0, high: 1, grown: 0, shown: '', isPlaced: false }));
  private readonly rowsAt: Box[] = Array.from({ length: LINES }, () => ({ x: 0, y: 0, w: 0, h: 0 }));
  private readonly scratch = new Float32Array(LARGE + 8);
  private width = 0;
  private height = 0;
  private figuresAt = 0;
  private shownLine = -1;
  scene: Scene | null = null;

  constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly readings: Readings,
    private readonly isCalm: boolean,
  ) {
    this.ctx = canvas.getContext('2d', { alpha: false })!;
  }

  resize(width: number, height: number) {
    const ratio = Math.min(2, window.devicePixelRatio || 1);
    this.width = width;
    this.height = height;
    this.canvas.width = Math.max(1, Math.round(width * ratio));
    this.canvas.height = Math.max(1, Math.round(height * ratio));
    this.ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    for (const tile of this.tiles) tile.isPlaced = false;
  }

  private get isWide() {
    return window.innerWidth >= WIDE;
  }

  /** The finding whose sensor is drawn large on a line: the worst one, which the server puts first. */
  private focusOf(line: number): Finding | null {
    return this.scene?.findings.find((f) => f.line === line) ?? null;
  }

  draw(now: number, dt: number) {
    const { ctx, width, height, scene } = this;
    ctx.fillStyle = WALL;
    ctx.fillRect(0, 0, width, height);
    const edge = this.readings.edge(now);
    if (!scene || scene.sensors.length < PER_LINE || edge < 0 || width < 40 || height < 40) {
      this.label('WAITING FOR READINGS', width / 2, height / 2, SLATE, 12, 'center');
      return;
    }

    const isWide = this.isWide;
    const only = isWide ? -1 : Math.min(LINES - 1, Math.max(0, scene.line));
    if (only !== this.shownLine) {
      // Another line on a narrow page is another picture, and nothing glides into it
      this.shownLine = only;
      for (const tile of this.tiles) tile.isPlaced = false;
    }

    this.place(isWide, only, dt);
    const isFresh = now - this.figuresAt > 500;
    if (isFresh) this.figuresAt = now;
    const isAnyOpen = scene.findings.length > 0;
    const k = this.isCalm ? 1 : 1 - Math.exp(-dt * 6);

    for (let line = 0; line < LINES; line++) {
      if (only >= 0 && line !== only) continue;
      const state = scene.lines[line];
      const focus = this.focusOf(line);
      if (isWide) this.rail(line, state, focus, now);

      // The large tile last, so that it is on top while it grows
      const order = Array.from({ length: PER_LINE }, (_, g) => g).sort((a, b) => this.tiles[line * PER_LINE + a].grown - this.tiles[line * PER_LINE + b].grown);
      for (const gauge of order) {
        const index = line * PER_LINE + gauge;
        const tile = this.tiles[index];
        const mine = scene.findings.find((f) => f.line === line && f.gauge === gauge) ?? null;
        const isAlso = scene.findings.some((f) => f.line === line && f.also.includes(gauge));
        const isLit = scene.litLine === line && scene.litGauge === gauge;
        const wanted = state?.isStopped && !mine ? 0.34 : mine || isAlso || isLit || !isAnyOpen ? 1 : 0.4;
        tile.alpha = ease(tile.alpha, wanted, k);
        if (isFresh || !tile.shown) tile.shown = this.figure(index, scene.sensors[gauge]);
        this.tile(tile, index, scene.sensors[gauge], mine, mine === focus && mine !== null, isAlso, isLit, edge, now, k, line);
      }
    }
  }

  /** Where every tile should be, and a step towards it. */
  private place(isWide: boolean, only: number, dt: number) {
    const { width, height } = this;
    const pad = isWide ? 10 : 8;
    const gap = isWide ? 6 : 5;
    const rail = isWide ? 62 : 0;
    const k = this.isCalm ? 1 : 1 - Math.exp(-dt * 7);
    const shown = only >= 0 ? [only] : [0, 1, 2];

    // A line with a finding gets more of the wall
    const weights = shown.map((line) => (this.focusOf(line) && isWide ? 1.5 : 1));
    const total = weights.reduce((a, b) => a + b, 0);
    const usable = height - pad * 2 - gap * 2 * (shown.length - 1);
    let top = pad;

    shown.forEach((line, i) => {
      const rowHeight = (usable * weights[i]) / total;
      const row: Box = { x: pad, y: top, w: width - pad * 2, h: rowHeight };
      const at = this.rowsAt[line];
      Object.assign(at, at.w === 0 ? row : { x: row.x, y: ease(at.y, row.y, k), w: row.w, h: ease(at.h, row.h, k) });
      top += rowHeight + gap * 2;

      const area: Box = { x: row.x + rail, y: row.y, w: row.w - rail, h: row.h };
      const focus = this.focusOf(line);
      const rest = Array.from({ length: PER_LINE }, (_, g) => g).filter((g) => g !== focus?.gauge);
      let large: Box | null = null;
      let grid: Box = area;
      let columns = isWide ? 6 : 3;
      let rows = isWide ? 2 : 4;

      if (focus) {
        if (isWide) {
          const w = Math.round(area.w * 0.42);
          large = { x: area.x, y: area.y, w, h: area.h };
          grid = { x: area.x + w + gap, y: area.y, w: area.w - w - gap, h: area.h };
          columns = 4;
          rows = 3;
        } else {
          const h = Math.round(area.h * 0.44);
          large = { x: area.x, y: area.y, w: area.w, h };
          grid = { x: area.x, y: area.y + h + gap, w: area.w, h: area.h - h - gap };
          columns = 4;
          rows = 3;
        }
      }

      const cellW = (grid.w - gap * (columns - 1)) / columns;
      const cellH = (grid.h - gap * (rows - 1)) / rows;
      rest.forEach((gauge, n) => this.move(line * PER_LINE + gauge, { x: grid.x + (n % columns) * (cellW + gap), y: grid.y + Math.floor(n / columns) * (cellH + gap), w: cellW, h: cellH }, 0, k));
      if (focus && large) this.move(line * PER_LINE + focus.gauge, large, 1, k);
    });
  }

  private move(index: number, to: Box, grown: number, k: number) {
    const tile = this.tiles[index];
    if (!tile.isPlaced) {
      Object.assign(tile, to, { grown, isPlaced: true });
      return;
    }
    tile.x = ease(tile.x, to.x, k);
    tile.y = ease(tile.y, to.y, k);
    tile.w = ease(tile.w, to.w, k);
    tile.h = ease(tile.h, to.h, k);
    tile.grown = ease(tile.grown, grown, k);
  }

  /** The newest reading of a sensor as its tile shows it: the mean of a second, so the last digit does not flicker. */
  private figure(index: number, sensor: Sensor): string {
    let sum = 0;
    let count = 0;
    for (let tick = this.readings.latest; tick > this.readings.latest - TICKS_PER_SECOND; tick--) {
      const value = this.readings.at(tick, index);
      if (!Number.isNaN(value)) {
        sum += value;
        count++;
      }
    }
    return count === 0 ? '' : (sum / count).toFixed(sensor.decimals);
  }

  private label(text: string, x: number, y: number, colour: string, size: number, align: CanvasTextAlign = 'left', weight = 600) {
    const { ctx } = this;
    ctx.font = `${weight} ${size}px ${LABEL_FONT}`;
    ctx.textAlign = align;
    ctx.textBaseline = 'alphabetic';
    ctx.fillStyle = colour;
    // Wide spacing, as on an instrument panel
    ctx.letterSpacing = `${(size * 0.12).toFixed(1)}px`;
    ctx.fillText(text, x, y);
    ctx.letterSpacing = '0px';
  }

  private number(text: string, x: number, y: number, colour: string, size: number, align: CanvasTextAlign = 'left', weight = 500) {
    const { ctx } = this;
    ctx.font = `${weight} ${size}px ${FIGURE_FONT}`;
    ctx.textAlign = align;
    ctx.textBaseline = 'alphabetic';
    ctx.fillStyle = colour;
    ctx.fillText(text, x, y);
  }

  /** The left of a line on a wide wall: its number, and what it is doing. */
  private rail(line: number, state: LineState | undefined, focus: Finding | null, now: number) {
    const { ctx, scene } = this;
    const row = this.rowsAt[line];
    const colour = focus ? (focus.stage === 'alarm' ? RED : AMBER) : state?.isStopped ? RED : WHITE;
    this.label('LINE', row.x + 2, row.y + 15, SLATE, 11);
    ctx.font = `600 52px ${LABEL_FONT}`;
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
    ctx.fillStyle = colour;
    ctx.fillText(String(line + 1), row.x, row.y + 62);

    const word = !state ? '' : state.isTripped ? 'TRIPPED' : state.isStopped ? 'STOPPED' : state.isSlowed ? 'SLOWED' : state.isLearning ? 'LEARNING' : 'RUNNING';
    this.label(word, row.x + 2, row.y + 82, state?.isStopped ? RED : state?.isSlowed ? AMBER : SLATE, 10);
    if (state && state.stopLeft > 0) this.number(`${state.stopLeft} s`, row.x + 2, row.y + 98, RED, 11);
    else if (state && state.lookLeft > 0) {
      this.label('LOOKING', row.x + 2, row.y + 98, CYAN, 10);
      this.number(`${state.lookLeft} s`, row.x + 2, row.y + 113, CYAN, 11);
    }

    if (scene && scene.litLine === line && scene.litGauge < 0) {
      // An answer is about this line as a whole
      ctx.fillStyle = fade(CYAN, 0.55 + 0.25 * Math.sin(now / 400));
      ctx.fillRect(row.x - 6, row.y, 2, row.h);
    }
  }

  private tile(tile: Tile, index: number, sensor: Sensor, mine: Finding | null, isFocus: boolean, isAlso: boolean, isLit: boolean, edge: number, now: number, k: number, line: number) {
    const { ctx, scene } = this;
    const { x, y, w, h } = tile;
    if (w < 8 || h < 8) return;
    const isLarge = tile.grown > 0.5;
    const tone = mine ? (mine.stage === 'alarm' ? RED : AMBER) : CYAN;
    const breath = mine?.stage === 'alarm' && !this.isCalm ? 0.6 + 0.4 * Math.sin((now / 1000) * Math.PI * 2) : 1;

    ctx.save();
    ctx.globalAlpha = tile.alpha;
    ctx.beginPath();
    ctx.roundRect(x, y, w, h, 5);
    ctx.fillStyle = mine ? RAISED : PANEL;
    ctx.fill();
    ctx.lineWidth = mine || isLit ? 1.5 : 1;
    ctx.strokeStyle = mine ? fade(tone, breath) : isLit ? CYAN : isAlso ? fade(AMBER, 0.55) : HAIRLINE;
    ctx.stroke();
    if (isLit && mine) {
      // An answer points at a tile that a finding has already framed: a second frame inside the first
      ctx.beginPath();
      ctx.roundRect(x + 3, y + 3, w - 6, h - 6, 3);
      ctx.strokeStyle = CYAN;
      ctx.lineWidth = 1;
      ctx.stroke();
      ctx.beginPath();
      ctx.roundRect(x, y, w, h, 5);
    }
    ctx.clip();

    const pad = isLarge ? 14 : 8;
    const head = isLarge ? Math.min(74, h * 0.34) : Math.min(30, h * 0.42);
    const hasReading = tile.shown.length > 0;

    // The name and the figure
    if (isLarge) {
      this.label(`LINE ${line + 1}  ·  ${sensor.name.toUpperCase()}`, x + pad, y + 22, SLATE, 12);
      this.number(tile.shown || '–', x + pad, y + 60, tone === CYAN ? WHITE : tone, Math.min(40, h * 0.2), 'left', 500);
      const figureWidth = ctx.measureText(tile.shown || '–').width;
      this.number(sensor.unit, x + pad + figureWidth + 8, y + 60, SLATE, 14);

      if (mine) {
        this.chip(mine.stage.toUpperCase(), x + w - pad, y + 12, tone);
        if (scene?.speaking === mine.id) this.voice(x + w - pad - 74, y + 22, tone, now);
        if (mine.expected !== null && hasReading) {
          const change = Number(tile.shown) - mine.expected;
          const text = `${change >= 0 ? '+' : '−'}${Math.abs(change).toFixed(sensor.decimals)} against ${mine.expected.toFixed(sensor.decimals)} normal`;
          this.number(text, x + w - pad, y + 60, tone, 12, 'right');
        } else if (mine.method === 'flatline') {
          this.number('no movement', x + w - pad, y + 60, tone, 12, 'right');
        }
      }
    } else {
      this.label(sensor.short.toUpperCase(), x + pad, y + 16, mine ? tone : SLATE, w < 110 ? 10 : 11);
      if (w >= 96) {
        this.number(hasReading ? tile.shown : '–', x + w - pad, y + 17, mine ? tone : WHITE, w < 130 ? 12 : 14, 'right');
      } else {
        this.number(hasReading ? tile.shown : '–', x + pad, y + 31, mine ? tone : WHITE, 12);
      }
    }

    // The trace
    const chart: Box = { x: x + (isLarge ? pad : 0), y: y + head + (w < 96 && !isLarge ? 6 : 0), w: w - (isLarge ? pad * 2 : 0), h: h - head - (isLarge ? 26 : 5) - (w < 96 && !isLarge ? 6 : 0) };
    if (chart.h > 10 && hasReading) {
      const span = Math.round(ease(SMALL, LARGE, tile.grown));
      const twin = isFocus && mine?.method === 'twin' ? mine.also.find((g) => this.sensorIsTwin(sensor, g)) : undefined;
      this.chart(tile, chart, index, sensor, mine, isLarge, edge, span, k, twin === undefined ? -1 : line * PER_LINE + twin, tone);
    } else if (!hasReading && chart.h > 10) {
      this.label('NO SENSOR', x + w / 2, y + h / 2 + 8, fade(SLATE, 0.6), 10, 'center');
    }

    ctx.restore();
  }

  /** Whether another sensor of the line measures the same thing: the dryer's two probes, which carry the same unit and limits and each other's name but for a letter. */
  private sensorIsTwin(sensor: Sensor, gauge: number): boolean {
    const other = this.scene?.sensors[gauge];
    return !!other && other !== sensor && other.part === sensor.part && other.key.slice(0, -1) === sensor.key.slice(0, -1);
  }

  private chip(text: string, right: number, top: number, tone: string) {
    const { ctx } = this;
    ctx.font = `700 11px ${LABEL_FONT}`;
    ctx.letterSpacing = '1.6px';
    const width = ctx.measureText(text).width + 12;
    ctx.letterSpacing = '0px';
    ctx.beginPath();
    ctx.roundRect(right - width, top, width, 18, 3);
    ctx.strokeStyle = tone;
    ctx.lineWidth = 1;
    ctx.stroke();
    this.label(text, right - width + 6, top + 13, tone, 11, 'left', 700);
  }

  /** Three bars that move while the shift lead says this finding aloud. */
  private voice(x: number, y: number, tone: string, now: number) {
    const { ctx } = this;
    ctx.fillStyle = tone;
    for (let i = 0; i < 3; i++) {
      const height = this.isCalm ? 8 : 4 + 7 * Math.abs(Math.sin(now / 160 + i * 1.3));
      ctx.fillRect(x + i * 5, y - height / 2, 3, height);
    }
  }

  private chart(tile: Tile, box: Box, index: number, sensor: Sensor, mine: Finding | null, isLarge: boolean, edge: number, span: number, k: number, twin: number, tone: string) {
    const { ctx, readings, scratch } = this;
    const start = edge - span;

    // There is about one point for every pixel, and each is the mean of the readings that fall on it. A point starts at a whole tick, so the shape does not shimmer
    // as it moves, and it covers at least a second, which keeps a healthy trace calm
    const step = Math.max(isLarge ? TICKS_PER_SECOND * 2 : TICKS_PER_SECOND, Math.floor(span / Math.max(40, box.w)));
    const first = Math.floor(start / step) * step;
    const count = Math.min(scratch.length, Math.floor((Math.floor(edge) - first) / step) + 1);
    let low = Infinity;
    let high = -Infinity;

    // The scale of the large tile is set by the readings since a minute and a half before the finding began. What is older than that, a stop of the line for one,
    // may run off the chart
    const scaleFrom = mine && isLarge ? mine.fromTick - 90 * TICKS_PER_SECOND : -Infinity;

    const collect = (sensorIndex: number, into: Float32Array | null) => {
      for (let n = 0; n < count; n++) {
        let sum = 0;
        let have = 0;
        for (let s = 0; s < step; s++) {
          const value = readings.at(first + n * step + s, sensorIndex);
          if (!Number.isNaN(value)) {
            sum += value;
            have++;
          }
        }
        const mean = have === 0 ? NaN : sum / have;
        if (into) into[n] = mean;
        if (have > 0 && first + n * step >= scaleFrom) {
          low = Math.min(low, mean);
          high = Math.max(high, mean);
        }
      }
    };

    if (twin >= 0) collect(twin, null);
    collect(index, scratch);
    if (low > high) return;

    // The scale follows the readings, and never zooms in further than a seventh of the sensor's range, so ordinary noise stays small
    const full = sensor.high - sensor.low;
    if (mine?.expected !== null && mine?.expected !== undefined) {
      low = Math.min(low, mine.expected - mine.band);
      high = Math.max(high, mine.expected + mine.band);
    }
    const limitUp = sensor.alarmHigh;
    const limitDown = sensor.alarmLow;
    if (mine && isLarge) {
      // The alarm limit comes into the picture once the reading is near enough for it to matter
      const middle = mine.expected ?? (low + high) / 2;
      if (limitUp !== null && (high - middle) / (limitUp - middle) > 0.4) high = Math.max(high, limitUp);
      if (limitDown !== null && (middle - low) / (middle - limitDown) > 0.4) low = Math.min(low, limitDown);
    }
    // The large tile zooms in further: what has left its level is the thing to see
    const least = mine && isLarge ? full / 22 : full / 7;
    if (high - low < least) {
      const middle = (low + high) / 2;
      low = middle - least / 2;
      high = middle + least / 2;
    }
    const margin = (high - low) * 0.14;
    low -= margin;
    high += margin;
    const isNew = tile.high - tile.low <= 0 || tile.low === 0 && tile.high === 1;
    tile.low = isNew ? low : ease(tile.low, low, k * 0.6);
    tile.high = isNew ? high : ease(tile.high, high, k * 0.6);

    const px = (tick: number) => box.x + ((tick - start) / span) * box.w;
    const py = (value: number) => box.y + box.h - ((value - tile.low) / (tile.high - tile.low)) * box.h;

    // Nothing of the chart is drawn over the tile's name and figure
    ctx.save();
    ctx.beginPath();
    ctx.rect(box.x - 4, box.y, box.w + 8, box.h + 2);
    ctx.clip();

    if (mine && isLarge) {
      // The stretch of readings that triggered the finding
      const from = Math.max(box.x, px(mine.fromTick));
      const to = Math.min(box.x + box.w, px(mine.atTick));
      if (to > box.x && from < box.x + box.w && to > from) {
        ctx.fillStyle = fade(tone, 0.1);
        ctx.fillRect(from, box.y, to - from, box.h);
        if (to - from > 30) this.label('TRIGGER', from + 4, box.y + 12, fade(tone, 0.8), 9);
      }

      if (mine.expected !== null) {
        // What is normal, and how far a reading normally scatters around it
        ctx.fillStyle = fade(CYAN, 0.07);
        ctx.fillRect(box.x, py(mine.expected + mine.band), box.w, Math.max(1, py(mine.expected - mine.band) - py(mine.expected + mine.band)));
        this.rule(box, py(mine.expected), fade(CYAN, 0.6), 'NORMAL');
      }

      for (const limit of [limitUp, limitDown]) {
        if (limit !== null && limit > tile.low && limit < tile.high) this.rule(box, py(limit), RED, `ALARM ${limit.toFixed(sensor.decimals)}`);
      }
    }

    if (twin >= 0) {
      // The other probe, which should read the same
      const other = new Float32Array(count);
      const keep = [low, high];
      collect(twin, other);
      [low, high] = keep;
      this.trace(other, count, first, step, edge, twin, px, py, fade(WHITE, 0.55), 1, -Infinity, '');
    }

    const from = mine ? px(mine.fromTick) : Infinity;
    this.trace(scratch, count, first, step, edge, index, px, py, CYAN, isLarge ? 1.8 : 1.2, from, mine ? tone : '', mine && isLarge ? box : undefined);

    ctx.restore();

    if (isLarge) {
      const y = box.y + box.h + 16;
      const minutes = Math.round(span / TICKS_PER_SECOND / 60);
      this.label(`${minutes} MIN AGO`, box.x, y, fade(SLATE, 0.8), 9);
      this.label('NOW', box.x + box.w, y, fade(SLATE, 0.8), 9, 'right');
    }

    // The newest reading, as a dot at the right edge
    const last = this.value(index, edge);
    if (!Number.isNaN(last)) {
      ctx.beginPath();
      ctx.arc(box.x + box.w - (isLarge ? 0 : 3), py(last), isLarge ? 3 : 2, 0, Math.PI * 2);
      ctx.fillStyle = mine ? tone : CYAN;
      ctx.fill();
    }
  }

  /** A reading between two ticks. */
  private value(index: number, tick: number): number {
    const before = Math.floor(tick);
    const a = this.readings.at(before, index);
    const b = this.readings.at(before + 1, index);
    return Number.isNaN(b) ? a : Number.isNaN(a) ? b : a + (b - a) * (tick - before);
  }

  private rule(box: Box, y: number, colour: string, text: string) {
    const { ctx } = this;
    ctx.save();
    ctx.setLineDash([4, 4]);
    ctx.strokeStyle = colour;
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(box.x, Math.round(y) + 0.5);
    ctx.lineTo(box.x + box.w, Math.round(y) + 0.5);
    ctx.stroke();
    ctx.restore();
    this.label(text, box.x + box.w - 2, y - 4, colour, 9, 'right');
  }

  /**
   * One trace. Left of `from` it is drawn in its calm colour, and right of it in the colour of its finding, with a fade under it on the large tile.
   */
  private trace(points: Float32Array, count: number, first: number, step: number, edge: number, index: number, px: (tick: number) => number, py: (value: number) => number, calm: string, width: number,
    from: number, lit: string, under?: Box) {
    const { ctx } = this;
    const path = new Path2D();
    let isDown = false;
    let lastX = 0;
    let firstX = 0;

    for (let n = 0; n < count; n++) {
      const value = points[n];
      if (Number.isNaN(value)) {
        isDown = false;
        continue;
      }
      const x = px(first + n * step + (step - 1) / 2);
      if (isDown) path.lineTo(x, py(value));
      else {
        path.moveTo(x, py(value));
        if (firstX === 0) firstX = x;
      }
      isDown = true;
      lastX = x;
    }

    // The last stretch, up to the moving edge
    const tip = this.value(index, edge);
    if (isDown && !Number.isNaN(tip) && px(edge) > lastX) {
      path.lineTo(px(edge), py(tip));
      lastX = px(edge);
    }

    ctx.lineJoin = 'round';
    ctx.lineCap = 'round';
    ctx.lineWidth = width;

    if (!lit || from === Infinity) {
      ctx.strokeStyle = calm;
      ctx.stroke(path);
      return;
    }

    const cut = Math.max(-1e6, Math.min(1e6, from));
    ctx.save();
    ctx.beginPath();
    ctx.rect(-1e6, -1e6, cut + 1e6, 2e6);
    ctx.clip();
    ctx.strokeStyle = calm;
    ctx.stroke(path);
    ctx.restore();

    ctx.save();
    ctx.beginPath();
    ctx.rect(cut, -1e6, 2e6, 2e6);
    ctx.clip();

    if (under) {
      const shade = new Path2D(path);
      shade.lineTo(lastX, under.y + under.h);
      shade.lineTo(firstX, under.y + under.h);
      shade.closePath();
      const gradient = ctx.createLinearGradient(0, under.y, 0, under.y + under.h);
      gradient.addColorStop(0, fade(lit, 0.22));
      gradient.addColorStop(1, fade(lit, 0));
      ctx.fillStyle = gradient;
      ctx.fill(shade);
    }

    ctx.strokeStyle = lit;
    ctx.stroke(path);
    ctx.restore();
  }
}
