// Every piece is a light source: it lights the squares it controls. Sliding pieces cast rays that stop at the
// first piece in their way, so the light on the board is each side's real reach, square by square.

export type Ray = { from: number; to: number; squares: number[] };
export type Reach = { squares: number[]; rays: Ray[] };

const KNIGHT = [
  [1, 2],
  [2, 1],
  [2, -1],
  [1, -2],
  [-1, -2],
  [-2, -1],
  [-2, 1],
  [-1, 2],
];
const KING = [
  [1, 0],
  [1, 1],
  [0, 1],
  [-1, 1],
  [-1, 0],
  [-1, -1],
  [0, -1],
  [1, -1],
];
const DIAGONAL = [
  [1, 1],
  [1, -1],
  [-1, 1],
  [-1, -1],
];
const STRAIGHT = [
  [1, 0],
  [-1, 0],
  [0, 1],
  [0, -1],
];

function at(file: number, rank: number): number | null {
  return file >= 0 && file < 8 && rank >= 0 && rank < 8 ? rank * 8 + file : null;
}

// The squares a piece standing on `sq` controls on this board.
export function reach(board: Map<number, string>, sq: number, piece: string): Reach {
  const file = sq & 7;
  const rank = sq >> 3;
  const kind = piece.toLowerCase();
  const white = piece === piece.toUpperCase();
  const squares: number[] = [];
  const rays: Ray[] = [];

  const steps = (deltas: number[][]) => {
    for (const [df, dr] of deltas) {
      const t = at(file + df!, rank + dr!);
      if (t !== null) squares.push(t);
    }
  };

  const slide = (dirs: number[][]) => {
    for (const [df, dr] of dirs) {
      const ray: number[] = [];
      let f = file + df!;
      let r = rank + dr!;
      let t = at(f, r);
      while (t !== null) {
        ray.push(t);
        if (board.has(t)) break;
        f += df!;
        r += dr!;
        t = at(f, r);
      }
      if (ray.length) {
        squares.push(...ray);
        rays.push({ from: sq, to: ray[ray.length - 1]!, squares: ray });
      }
    }
  };

  switch (kind) {
    case 'p': {
      const dir = white ? 1 : -1;
      steps([
        [-1, dir],
        [1, dir],
      ]);
      break;
    }
    case 'n':
      steps(KNIGHT);
      break;
    case 'k':
      steps(KING);
      break;
    case 'b':
      slide(DIAGONAL);
      break;
    case 'r':
      slide(STRAIGHT);
      break;
    case 'q':
      slide(DIAGONAL);
      slide(STRAIGHT);
      break;
  }
  return { squares, rays };
}

export type LightOptions = {
  board: Map<number, string>;
  whiteIsYou: boolean;
  toXY: (sq: number) => { x: number; y: number };
  // The piece in focus shines and the rest fade, so its own reach stands out.
  focus: number | null;
  // A piece being dragged lights the board from where it hovers, not from where it stands.
  hover: { from: number; to: number } | null;
  yours: string;
  theirs: string;
  danger: string;
  guard: string;
  pin: string;
  // Lines: the rays of each piece and the red, green and magenta relations. Glow: the soft light on the squares.
  lines: boolean;
  glow: boolean;
  // Crisp: light as flat square cells and hard lines, as on an old terminal screen, not soft pools.
  crisp?: boolean;
};

const VALUE: Record<string, number> = { p: 1, n: 3, b: 3, r: 5, q: 9, k: 100 };

export type Pressure = {
  target: number;
  attackers: number[];
  defenders: number[];
  // Nothing covers it, or something cheaper attacks it: it can be taken with profit.
  loose: boolean;
};

export type Pin = { pinner: number; pinned: number; behind: number };

function isWhite(piece: string): boolean {
  return piece === piece.toUpperCase();
}

// Every piece of yours the other side attacks, with who attacks and who defends it.
export function pressure(board: Map<number, string>, whiteIsYou: boolean): Pressure[] {
  const reachOf = new Map<number, Set<number>>();
  for (const [sq, piece] of board) reachOf.set(sq, new Set(reach(board, sq, piece).squares));
  const result: Pressure[] = [];
  for (const [sq, piece] of board) {
    if (isWhite(piece) !== whiteIsYou) continue;
    const attackers: number[] = [];
    const defenders: number[] = [];
    for (const [other, otherPiece] of board) {
      if (other === sq || !reachOf.get(other)!.has(sq)) continue;
      (isWhite(otherPiece) === whiteIsYou ? defenders : attackers).push(other);
    }
    if (attackers.length === 0) continue;
    const kind = piece.toLowerCase();
    const cheapest = Math.min(...attackers.map((a) => VALUE[board.get(a)!.toLowerCase()] ?? 0));
    result.push({ target: sq, attackers, defenders, loose: kind === 'k' || defenders.length === 0 || cheapest < (VALUE[kind] ?? 0) });
  }
  return result;
}

// Your pieces that cannot move without opening a line to your king, or to something worth more behind them.
export function pins(board: Map<number, string>, whiteIsYou: boolean): Pin[] {
  const result: Pin[] = [];
  const lines: Record<string, number[][]> = {
    b: [[1, 1], [1, -1], [-1, 1], [-1, -1]],
    r: [[1, 0], [-1, 0], [0, 1], [0, -1]],
  };
  lines.q = [...lines.b!, ...lines.r!];
  for (const [sq, piece] of board) {
    if (isWhite(piece) === whiteIsYou) continue;
    const dirs = lines[piece.toLowerCase()];
    if (!dirs) continue;
    for (const [df, dr] of dirs) {
      let f = (sq & 7) + df!;
      let r = (sq >> 3) + dr!;
      let first: number | null = null;
      while (f >= 0 && f < 8 && r >= 0 && r < 8) {
        const t = r * 8 + f;
        const p = board.get(t);
        if (p) {
          if (isWhite(p) !== whiteIsYou) break;
          if (first === null) {
            if (p.toLowerCase() === 'k') break;
            first = t;
          } else {
            const front = VALUE[board.get(first)!.toLowerCase()] ?? 0;
            const back = VALUE[p.toLowerCase()] ?? 0;
            if (back > front && back > (VALUE[piece.toLowerCase()] ?? 0) - 1) result.push({ pinner: sq, pinned: first, behind: t });
            break;
          }
        }
        f += df!;
        r += dr!;
      }
    }
  }
  return result;
}

export function drawLight(canvas: HTMLCanvasElement, shadeCanvas: HTMLCanvasElement, o: LightOptions): void {
  const lightCtx = canvas.getContext('2d');
  const shadeCtx = shadeCanvas.getContext('2d');
  if (!lightCtx || !shadeCtx) return;
  const size = canvas.width;
  const cell = size / 8;
  lightCtx.clearRect(0, 0, size, size);
  shadeCtx.clearRect(0, 0, size, size);
  lightCtx.globalCompositeOperation = 'source-over';
  shadeCtx.globalCompositeOperation = 'source-over';

  let board = o.board;
  let focus = o.focus;
  if (o.hover && o.hover.from !== o.hover.to) {
    const piece = board.get(o.hover.from);
    if (piece) {
      board = new Map(board);
      board.delete(o.hover.from);
      board.set(o.hover.to, piece);
      focus = o.hover.to;
    }
  }

  const centre = (sq: number) => {
    const { x, y } = o.toXY(sq);
    return { cx: (x + 0.5) * cell, cy: (y + 0.5) * cell };
  };

  for (const [sq, piece] of board) {
    const mine = (piece === piece.toUpperCase()) === o.whiteIsYou;
    const colour = mine ? o.yours : o.theirs;
    // A side without a colour casts nothing.
    if (!colour) continue;
    const ctx = mine ? lightCtx : shadeCtx;
    const strength = focus === null ? 1 : sq === focus ? 2 : 0.6;
    const { squares, rays } = reach(board, sq, piece);
    const { cx: px, cy: py } = centre(sq);

    // Each controlled square gets a pool of light, fainter the further it is from its source.
    for (const t of o.glow ? squares : []) {
      const { cx, cy } = centre(t);
      const distance = Math.max(Math.abs((t & 7) - (sq & 7)), Math.abs((t >> 3) - (sq >> 3)));
      const alpha = Math.min(0.35, (0.11 * strength) / (1 + 0.4 * (distance - 1)));
      if (o.crisp) {
        ctx.fillStyle = withAlpha(colour, alpha * 0.9);
        ctx.fillRect(cx - cell * 0.36, cy - cell * 0.36, cell * 0.72, cell * 0.72);
        continue;
      }
      const g = ctx.createRadialGradient(cx, cy, 0, cx, cy, cell * 0.72);
      g.addColorStop(0, withAlpha(colour, alpha));
      g.addColorStop(1, withAlpha(colour, 0));
      ctx.fillStyle = g;
      ctx.fillRect(cx - cell, cy - cell, cell * 2, cell * 2);
    }

    // Sliding pieces also draw their beam, so a line through the board reads as one ray.
    for (const ray of o.lines ? rays : []) {
      const { cx, cy } = centre(ray.to);
      const beam = ctx.createLinearGradient(px, py, cx, cy);
      beam.addColorStop(0, withAlpha(colour, 0.6 * strength));
      beam.addColorStop(1, withAlpha(colour, 0.14 * strength));
      ctx.strokeStyle = beam;
      ctx.lineWidth = cell * 0.03;
      ctx.lineCap = o.crisp ? 'butt' : 'round';
      ctx.shadowColor = withAlpha(colour, 0.5);
      ctx.shadowBlur = o.crisp ? 0 : cell * 0.08;
      ctx.beginPath();
      ctx.moveTo(px, py);
      ctx.lineTo(cx, cy);
      ctx.stroke();
      ctx.shadowBlur = 0;
    }

    // The source itself glows from below, which lights the piece standing on it.
    if (o.glow && !o.crisp) {
      const halo = ctx.createRadialGradient(px, py, 0, px, py, cell * 0.6);
      halo.addColorStop(0, withAlpha(colour, 0.08 * Math.min(strength, 1.4)));
      halo.addColorStop(1, withAlpha(colour, 0));
      ctx.fillStyle = halo;
      ctx.fillRect(px - cell, py - cell, cell * 2, cell * 2);
    }
  }

  if (!o.lines) {
    lightCtx.globalCompositeOperation = 'source-over';
    return;
  }

  // Relations that matter, in colour: red from what attacks a piece of yours, green from what defends it,
  // magenta along a pin. A piece nobody attacks gets nothing, so the board stays uncluttered.
  const ctx = lightCtx;
  const ray = (from: number, to: number, colour: string, alpha: number, width: number, dash?: number[]) => {
    const { cx: ax, cy: ay } = centre(from);
    const { cx: tx, cy: ty } = centre(to);
    const beam = ctx.createLinearGradient(ax, ay, tx, ty);
    beam.addColorStop(0, withAlpha(colour, alpha * 0.35));
    beam.addColorStop(1, withAlpha(colour, alpha));
    ctx.strokeStyle = beam;
    ctx.lineWidth = cell * width;
    ctx.lineCap = o.crisp ? 'butt' : 'round';
    ctx.setLineDash(dash ? dash.map((d) => d * cell) : []);
    ctx.beginPath();
    ctx.moveTo(ax, ay);
    ctx.lineTo(tx, ty);
    ctx.stroke();
    ctx.setLineDash([]);
  };
  const halo = (sq: number, colour: string, alpha: number) => {
    const { cx, cy } = centre(sq);
    if (o.crisp) {
      ctx.strokeStyle = withAlpha(colour, Math.min(1, alpha * 1.8));
      ctx.lineWidth = cell * 0.05;
      ctx.strokeRect(cx - cell * 0.44, cy - cell * 0.44, cell * 0.88, cell * 0.88);
      return;
    }
    const pool = ctx.createRadialGradient(cx, cy, 0, cx, cy, cell * 0.72);
    pool.addColorStop(0, withAlpha(colour, alpha));
    pool.addColorStop(1, withAlpha(colour, 0));
    ctx.fillStyle = pool;
    ctx.fillRect(cx - cell, cy - cell, cell * 2, cell * 2);
  };

  for (const p of pressure(board, o.whiteIsYou)) {
    for (const d of p.defenders) ray(d, p.target, o.guard, 0.6, 0.03, [0.08, 0.08]);
    for (const a of p.attackers) ray(a, p.target, o.danger, p.loose ? 0.95 : 0.5, p.loose ? 0.05 : 0.03);
    if (p.loose) halo(p.target, o.danger, 0.5);
  }

  for (const pin of pins(board, o.whiteIsYou)) {
    ray(pin.pinner, pin.behind, o.pin, 0.8, 0.035);
    halo(pin.pinned, o.pin, 0.45);
  }

  lightCtx.globalCompositeOperation = 'source-over';
}

function withAlpha(hex: string, alpha: number): string {
  const n = parseInt(hex.slice(1), 16);
  const a = Math.max(0, Math.min(1, alpha));
  return `rgba(${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}, ${a.toFixed(3)})`;
}
