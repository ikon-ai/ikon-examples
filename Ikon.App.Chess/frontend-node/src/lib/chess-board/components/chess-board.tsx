import { memo, useCallback, useEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent } from 'react';

// How long each move of a shown line stays before the next.
const DEMO_STEP_MS = 1400;

// The light comes back once a moved piece has landed (its slide is 460 ms).
const LIGHT_AFTER_MOVE_MS = 420;

// How long a tried move shows what it causes before it is played by itself.
const TRY_PLAY_MS = 1200;
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { PieceGlyph, PieceGradients } from '../pieces';
import { drawLight, reach } from '../light';

// --- Data from the C# coach (Coach.cs) ---

interface Arrow {
  from: string;
  to: string;
  kind: 'attack' | 'danger' | 'guard' | 'xray' | 'idea';
}

interface LineStep {
  uci: string;
  san: string;
  fen: string;
  loose: string[];
}

interface Insight {
  code: string;
  label: string;
  why: string;
  arrows: Arrow[];
  revealAt: number;
}

interface MoveInfo {
  uci: string;
  san: string;
  grade: 'best' | 'good' | 'ok' | 'risky' | 'blunder';
  score: number;
  insight: Insight | null;
  line: LineStep[];
}

interface Threat {
  label: string;
  why: string;
  arrows: Arrow[];
  line: LineStep[];
}

interface Pack {
  fen: string;
  moves: MoveInfo[];
  best: string | null;
  threats: Threat[];
  loose: string[];
}

type Help = 'full' | 'light' | 'off';

// A line on the board, stepped through by the person, never on a timer.
type Preview = {
  uci: string;
  kind: 'try' | 'threat' | 'demo';
  index: number;
  // The step where the idea happens has been reached; its name stays from then on.
  seen: boolean;
};

type BoardProps = {
  fen: string;
  orientation: 'white' | 'black';
  interactive: boolean;
  help: Help;
  theme: string;
  lines: boolean;
  glow: boolean;
  pack?: string;
  lastMove?: string;
  marks?: string;
  demo?: string;
  demoKey?: string;
  tryFirst: boolean;
  centred?: boolean;
  status?: string;
  className?: string;
  onMoveId?: string;
  onHelpId?: string;
  dispatchAction?: (actionId: string, payload: unknown) => void;
};

// --- Board geometry ---

function sqIndex(name: string): number {
  return (name.charCodeAt(1) - 49) * 8 + (name.charCodeAt(0) - 97);
}

function parseFen(fen: string): Map<number, string> {
  const board = new Map<number, string>();
  const placement = fen.split(' ')[0] ?? '';
  let rank = 7;
  let file = 0;
  for (const c of placement) {
    if (c === '/') {
      rank--;
      file = 0;
    } else if (c >= '1' && c <= '8') {
      file += Number(c);
    } else {
      board.set(rank * 8 + file, c);
      file++;
    }
  }
  return board;
}

function sideToMove(fen: string): 'w' | 'b' {
  return fen.split(' ')[1] === 'b' ? 'b' : 'w';
}

function isWhitePiece(piece: string): boolean {
  return piece === piece.toUpperCase();
}

function isOwn(piece: string | undefined, side: 'w' | 'b'): boolean {
  if (!piece) return false;
  return side === 'w' ? isWhitePiece(piece) : !isWhitePiece(piece);
}

// Pieces keep an id across positions, so a move slides the piece instead of redrawing the board.
type Placed = { id: number; sq: number; piece: string };

// Returns where every piece now stands, and the pieces that left the board (taken), so they can fade out.
function placePieces(previous: Placed[], board: Map<number, string>, nextId: { current: number }): { placed: Placed[]; left: Placed[] } {
  const result: Placed[] = [];
  const unmatchedOld = new Map<number, Placed>();
  for (const p of previous) unmatchedOld.set(p.id, p);
  const pending: [number, string][] = [];
  for (const [sq, piece] of board) {
    const same = previous.find((p) => p.sq === sq && p.piece === piece && unmatchedOld.has(p.id));
    if (same) {
      result.push(same);
      unmatchedOld.delete(same.id);
    } else {
      pending.push([sq, piece]);
    }
  }
  for (const [sq, piece] of pending) {
    let best: Placed | undefined;
    let bestDistance = Infinity;
    for (const old of unmatchedOld.values()) {
      if (old.piece !== piece) continue;
      const d = Math.abs((old.sq & 7) - (sq & 7)) + Math.abs((old.sq >> 3) - (sq >> 3));
      if (d < bestDistance) {
        bestDistance = d;
        best = old;
      }
    }
    if (best) {
      unmatchedOld.delete(best.id);
      result.push({ id: best.id, sq, piece });
    } else {
      result.push({ id: nextId.current++, sq, piece });
    }
  }
  return { placed: result, left: [...unmatchedOld.values()] };
}

function parseJson<T>(value: string | undefined): T | undefined {
  if (!value) return undefined;
  try {
    return JSON.parse(value) as T;
  } catch {
    return undefined;
  }
}

const GRADE_WORD: Record<MoveInfo['grade'], string> = {
  best: 'Strong',
  good: 'Good',
  ok: 'Playable',
  risky: 'Risky',
  blunder: 'Loses material',
};

// Muted cool light for your reach and muted warm for theirs, drawn over the squares so both show on white and on charcoal; where they cross they mix.
const LIGHTS: Record<string, { yours: string; theirs: string; danger: string; guard: string; pin: string }> = {
  night: { yours: '#5b8fd1', theirs: '#d1874a', danger: '#e0414f', guard: '#3fbf72', pin: '#c94fe0' },
  paper: { yours: '#4f7fb8', theirs: '#b8743c', danger: '#b8343f', guard: '#2f8a54', pin: '#9b3fb0' },
  terminal: { yours: '#5cf09f', theirs: '#ffc94d', danger: '#ff5f56', guard: '#8dffbf', pin: '#e07af0' },
};

const GOOD_IDEAS = new Set(['fork', 'mate', 'defender', 'pin', 'skewer', 'free', 'mate-threat', 'protects']);

// --- The board ---

const ChessBoardInner = memo(function ChessBoardInner(props: BoardProps) {
  const pack = useMemo(() => parseJson<Pack>(props.pack), [props.pack]);
  const marks = useMemo(() => parseJson<Arrow[]>(props.marks) ?? [], [props.marks]);
  const demo = useMemo(() => parseJson<{ uci: string; line?: LineStep[]; label?: string; why?: string; seen?: boolean; good?: boolean }>(props.demo), [props.demo]);
  const packReady = pack !== undefined && pack.fen === props.fen;
  const help = props.help;
  const side = sideToMove(props.fen);

  const [selected, setSelected] = useState<number | null>(null);
  const [held, setHeld] = useState(false);
  const [dragState, setDragState] = useState<{ from: number; x: number; y: number } | null>(null);
  const drag = dragState;
  // Pointer handlers read the drag from a ref: a quick tap fires down and up before React renders again,
  // and a stale drag in the up handler would play the move a second time.
  const dragRef = useRef<{ from: number; x: number; y: number } | null>(null);
  const setDrag = useCallback((value: { from: number; x: number; y: number } | null) => {
    dragRef.current = value;
    setDragState(value);
  }, []);
  // The last move sent for this position, so one move is never sent twice.
  const sentRef = useRef<string | null>(null);
  const [preview, setPreview] = useState<Preview | null>(null);
  const [askedDanger, setAskedDanger] = useState(false);
  const [shownFenKey, setShownFenKey] = useState(props.fen);
  const [shownDemoKey, setShownDemoKey] = useState<string | undefined>(undefined);
  const boardRef = useRef<HTMLDivElement>(null);
  const nextIdRef = useRef(1);
  const placedRef = useRef<Placed[]>([]);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const shadeRef = useRef<HTMLCanvasElement>(null);
  const [hover, setHover] = useState<number | null>(null);

  // A new position clears what described the old one; a new demo opens its line. Both are derived during render.
  if (shownFenKey !== props.fen) {
    setShownFenKey(props.fen);
    setSelected(null);
    setPreview(null);
    setAskedDanger(false);
  }
  const demoKey = demo ? `${props.demoKey ?? ''}:${demo.uci}` : undefined;
  if (demoKey !== shownDemoKey) {
    setShownDemoKey(demoKey);
    if (demo) setPreview({ uci: demo.uci, kind: 'demo', index: 0, seen: demo.seen === true });
    setHeld(false);
  }

  // With the Preview moves switch on, a move is tried before it is played; otherwise, and always in a
  // puzzle or book line, it goes straight through.
  const tryFirst = props.tryFirst;
  const moveInfo = useCallback((uci: string) => pack?.moves.find((m) => m.uci === uci), [pack]);
  const topThreat = packReady ? pack!.threats[0] : undefined;

  const line: LineStep[] = useMemo(() => {
    if (!preview) return [];
    if (preview.kind === 'threat') return topThreat?.line ?? [];
    if (preview.kind === 'demo' && demo?.line) return demo.line;
    return moveInfo(preview.uci)?.line ?? [];
  }, [preview, moveInfo, demo, topThreat]);

  const info = preview && preview.kind !== 'threat' ? moveInfo(preview.uci) : undefined;
  const insight = useMemo(
    () => (preview?.kind === 'demo' && demo?.label ? { ...(info?.insight ?? { code: 'idea', arrows: [], revealAt: line.length }), label: demo.label, why: demo.why ?? info?.insight?.why ?? '' } : (info?.insight ?? null)),
    [preview?.kind, demo, info, line.length],
  );
  const step = preview && line.length > 0 ? line[Math.min(preview.index, line.length - 1)] : undefined;
  const last = line.length - 1;

  const goTo = useCallback(
    (index: number) => {
      setPreview((p) => {
        if (!p) return p;
        const i = Math.max(0, Math.min(index, last));
        const reveal = insight ? Math.max(0, insight.revealAt - 1) : last;
        return { ...p, index: i, seen: p.seen || i >= Math.min(reveal, last) };
      });
    },
    [last, insight],
  );

  // A shown line plays itself, a move at a time; Back or Next takes over by hand.
  const demoIndex = preview?.kind === 'demo' ? preview.index : -1;
  useEffect(() => {
    if (demoIndex < 0 || held || demoIndex >= last) return;
    const timer = setTimeout(() => goTo(demoIndex + 1), DEMO_STEP_MS);
    return () => clearTimeout(timer);
  }, [demoIndex, held, last, goTo]);

  const actual = useMemo(() => parseFen(props.fen), [props.fen]);
  const shownFen = step ? step.fen : props.fen;
  const shown = useMemo(() => parseFen(shownFen), [shownFen]);

  const { placed, left } = useMemo(() => {
    const next = placePieces(placedRef.current, shown, nextIdRef);
    placedRef.current = next.placed;
    return next;
  }, [shown]);

  const flip = props.orientation === 'black';
  const toXY = useCallback(
    (sq: number) => {
      const file = sq & 7;
      const rank = sq >> 3;
      return { x: flip ? 7 - file : file, y: flip ? rank : 7 - rank };
    },
    [flip],
  );

  const squareAt = useCallback(
    (clientX: number, clientY: number): number | null => {
      const el = boardRef.current;
      if (!el) return null;
      const rect = el.getBoundingClientRect();
      const fx = Math.floor(((clientX - rect.left) / rect.width) * 8);
      const fy = Math.floor(((clientY - rect.top) / rect.height) * 8);
      if (fx < 0 || fx > 7 || fy < 0 || fy > 7) return null;
      const file = flip ? 7 - fx : fx;
      const rank = flip ? fy : 7 - fy;
      return rank * 8 + file;
    },
    [flip],
  );

  const legalFrom = useCallback(
    (from: number) => (packReady ? pack!.moves.filter((m) => sqIndex(m.uci.slice(0, 2)) === from) : []),
    [pack, packReady],
  );

  const targets = selected !== null && !preview ? legalFrom(selected) : [];
  const targetSquares = new Set(targets.map((m) => sqIndex(m.uci.slice(2, 4))));
  const canAct = props.interactive && packReady && !preview;
  const isTry = preview?.kind === 'try';

  const commit = useCallback(
    (uci: string) => {
      setPreview(null);
      setSelected(null);
      setDrag(null);
      const sent = `${props.fen}|${uci}`;
      if (sentRef.current === sent) return;
      sentRef.current = sent;
      if (props.onMoveId && props.dispatchAction) props.dispatchAction(props.onMoveId, { uci });
    },
    [props, setDrag],
  );

  // A tried move plays itself once its effect has been on show; stepping its line with Back or Next holds it for a tap.
  const pendingTry = preview?.kind === 'try' && preview.index === 0 && props.interactive && !held ? preview.uci : null;
  useEffect(() => {
    if (!pendingTry) return;
    const timer = setTimeout(() => commit(pendingTry), TRY_PLAY_MS);
    return () => clearTimeout(timer);
  }, [pendingTry, commit]);

  const tryMove = useCallback(
    (from: number, to: number) => {
      const candidates = legalFrom(from).filter((m) => sqIndex(m.uci.slice(2, 4)) === to);
      if (candidates.length === 0) return false;
      // Promotion goes to a queen; the others are almost never what a learner wants.
      const chosen = candidates.find((m) => m.uci.length === 4 || m.uci.endsWith('q')) ?? candidates[0]!;
      setSelected(null);
      if (tryFirst) {
        const reveal = chosen.insight ? chosen.insight.revealAt - 1 : chosen.line.length - 1;
        setPreview({ uci: chosen.uci, kind: 'try', index: 0, seen: reveal <= 0 });
        setHeld(false);
        if (props.onHelpId && props.dispatchAction) props.dispatchAction(props.onHelpId, { kind: 'try' });
        return true;
      }
      commit(chosen.uci);
      return true;
    },
    [legalFrom, tryFirst, commit, props],
  );

  const select = (sq: number, e: ReactPointerEvent<HTMLDivElement>) => {
    setSelected(sq);
    setDrag({ from: sq, x: e.clientX, y: e.clientY });
    e.currentTarget.setPointerCapture(e.pointerId);
  };

  const onPointerDown = (e: ReactPointerEvent<HTMLDivElement>) => {
    const sq = squareAt(e.clientX, e.clientY);
    if (sq === null) return;
    if (preview) {
      // On a tried move: the moved piece plays it, another of your pieces starts a new try,
      // and anywhere else first goes back to your move, then takes it back.
      const dest = sqIndex(preview.uci.slice(2, 4));
      if (isTry && props.interactive && preview.index === 0 && sq === dest) {
        commit(preview.uci);
        return;
      }
      if (isTry && preview.index !== 0 && !isOwn(actual.get(sq), side)) {
        goTo(0);
        return;
      }
      setPreview(null);
      if (props.interactive && packReady && isOwn(actual.get(sq), side)) select(sq, e);
      return;
    }
    if (!canAct) return;
    if (selected !== null && selected !== sq && tryMove(selected, sq)) return;
    if (isOwn(actual.get(sq), side)) select(sq, e);
    else setSelected(null);
  };

  const onPointerMove = (e: ReactPointerEvent<HTMLDivElement>) => {
    const current = dragRef.current;
    if (!current) return;
    setDrag({ ...current, x: e.clientX, y: e.clientY });
    const sq = squareAt(e.clientX, e.clientY);
    setHover(sq !== null && targetSquares.has(sq) ? sq : null);
  };

  const onPointerUp = (e: ReactPointerEvent<HTMLDivElement>) => {
    const current = dragRef.current;
    if (!current) return;
    const sq = squareAt(e.clientX, e.clientY);
    const from = current.from;
    setDrag(null);
    setHover(null);
    if (sq !== null && sq !== from) tryMove(from, sq);
  };

  // Arrow keys step through a line, Escape leaves it.
  useEffect(() => {
    if (!preview) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'ArrowRight') goTo((preview.index ?? 0) + 1);
      else if (e.key === 'ArrowLeft') goTo((preview.index ?? 0) - 1);
      else if (e.key === 'Escape') setPreview(null);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [preview, goTo]);

  // The light: every piece's reach, drawn again for each shown position, selection and drag.
  // A new position fades the light out while the pieces slide and draws it once they land, so
  // the light never runs ahead of a moving piece. A drag redraws only when its hovered square changes.
  const lightOn = props.lines || props.glow;
  const theme = LIGHTS[props.theme] ?? LIGHTS.night!;
  const dragFrom = drag?.from ?? null;
  const litFenRef = useRef<string | null>(null);
  useEffect(() => {
    const canvas = canvasRef.current;
    const shade = shadeRef.current;
    const box = boardRef.current;
    if (!canvas || !shade || !box) return;
    const size = Math.round(box.clientWidth * Math.min(window.devicePixelRatio || 1, 2));
    for (const c of [canvas, shade]) {
      if (c.width !== size) {
        c.width = size;
        c.height = size;
      }
    }
    if (!lightOn) {
      canvas.getContext('2d')?.clearRect(0, 0, size, size);
      shade.getContext('2d')?.clearRect(0, 0, size, size);
      return;
    }
    const focus = selected !== null && !preview ? selected : null;
    const draw = () =>
      drawLight(canvas, shade, {
        board: shown,
        whiteIsYou: !flip,
        toXY,
        focus,
        hover: dragFrom !== null && hover !== null ? { from: dragFrom, to: hover } : null,
        yours: theme.yours,
        theirs: theme.theirs,
        danger: theme.danger,
        guard: theme.guard,
        pin: theme.pin,
        lines: props.lines,
        glow: props.glow,
        crisp: props.theme === 'terminal',
      });
    const moved = litFenRef.current !== null && litFenRef.current !== shownFen;
    litFenRef.current = shownFen;
    if (!moved) {
      draw();
      canvas.style.opacity = '';
      shade.style.opacity = '';
      return;
    }
    canvas.style.opacity = '0';
    shade.style.opacity = '0';
    const timer = setTimeout(() => {
      draw();
      canvas.style.opacity = '';
      shade.style.opacity = '';
    }, LIGHT_AFTER_MOVE_MS);
    return () => clearTimeout(timer);
  }, [shown, shownFen, selected, preview, dragFrom, hover, flip, toXY, lightOn, theme, props.lines, props.glow, props.theme]);

  // --- What the board shows ---

  const hints = help !== 'off';
  const dangerShown = !preview && selected === null && topThreat !== undefined && props.interactive && (help === 'full' || (help === 'light' && askedDanger));
  const named = preview !== null && preview.seen && insight !== null && (help === 'full' || preview.kind === 'demo');

  // Pieces that can be taken for free in the shown position: red when they are yours, the accent when they are theirs.
  const loose = new Set<number>();
  if (hints && (preview ? step : packReady && help === 'full')) {
    for (const s of preview ? (step?.loose ?? []) : pack!.loose) loose.add(sqIndex(s));
  }
  // The player is the side to move in the real position, whatever the shown step is.
  const myColourWhite = side === 'w';

  const spotlight = selected !== null && !preview;

  // The squares the shown step moved between, or the last move played.
  const moved = step ? step.uci : !preview ? props.lastMove : undefined;
  const movedFrom = moved ? sqIndex(moved.slice(0, 2)) : -1;
  const movedTo = moved ? sqIndex(moved.slice(2, 4)) : -1;

  const arrows: Arrow[] = [];
  // Lines off means no lines at all; a mark the page sets (an opening's next move) is an instruction, so it stays.
  if (props.lines && preview && named && insight && preview.index === 0) arrows.push(...insight.arrows);
  else if (props.lines && dangerShown && topThreat) arrows.push(...topThreat.arrows.map((a) => ({ ...a, kind: 'danger' as const })));
  else if (!preview && selected === null) arrows.push(...marks);

  const ghostOld: [number, string][] = [];
  if (preview) {
    for (const [sq, piece] of actual) {
      if (shown.get(sq) !== piece) ghostOld.push([sq, piece]);
    }
  }

  const theirTurnInLine = preview !== null && (preview.kind === 'threat' ? preview.index % 2 === 0 : preview.index % 2 === 1);
  const stepWord = !preview ? '' : preview.kind === 'threat' ? (preview.index % 2 === 0 ? 'Their move' : 'You') : theirTurnInLine ? 'Their answer' : preview.index === 0 ? 'Your move' : 'You';

  // The king of the side to move, when it is attacked: check, or checkmate when the real position has no legal move.
  const checkedKing = (() => {
    const toMoveWhite = (step ? sideToMove(step.fen) : side) === 'w';
    let king = -1;
    for (const [sq, piece] of shown) if (piece === (toMoveWhite ? 'K' : 'k')) king = sq;
    if (king < 0) return null;
    for (const [sq, piece] of shown) {
      if (isWhitePiece(piece) === toMoveWhite) continue;
      if (reach(shown, sq, piece).squares.includes(king)) {
        return { sq: king, mate: !step && packReady && pack!.moves.length === 0 };
      }
    }
    return null;
  })();

  const draggingId = drag ? placed.find((p) => p.sq === drag.from)?.id : undefined;
  const dragOffset = (() => {
    if (!drag || !boardRef.current) return null;
    const rect = boardRef.current.getBoundingClientRect();
    return { x: ((drag.x - rect.left) / rect.width) * 100, y: ((drag.y - rect.top) / rect.height) * 100 };
  })();

  // Whose turn: the board is lit from the side that moves. Only for a live game, not a recap or a demo.
  const youMove = isOwn(side === 'w' ? 'K' : 'k', flip ? 'b' : 'w');
  const turnClass = props.onMoveId && !preview ? (youMove && props.interactive ? 'cb-turn-you' : !youMove ? 'cb-turn-them' : '') : '';
  // The tried piece, waiting for a second tap on it.
  const tried = isTry && props.interactive && preview!.index === 0 ? sqIndex(preview!.uci.slice(2, 4)) : -1;
  const verdict = isTry && info && help === 'full' && (preview!.seen || preview!.index === last) ? info.grade : undefined;
  const stampGood = insight ? (preview?.kind === 'demo' && demo?.good !== undefined ? demo.good : GOOD_IDEAS.has(insight.code)) : true;

  return (
    <div className={['cb-root', `cb-theme-${props.theme || 'night'}`, turnClass, props.centred ? 'cb-centred' : '', props.className].filter(Boolean).join(' ')}>
      <div
        ref={boardRef}
        className={['cb-board', canAct ? 'cb-active' : '', spotlight ? 'cb-spotlight' : ''].join(' ')}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={() => { setDrag(null); setHover(null); }}
        role="img"
        aria-label={props.status ?? 'Chess board'}
      >
        {Array.from({ length: 64 }, (_, i) => {
          const { x, y } = toXY(i);
          const dark = ((i & 7) + (i >> 3)) % 2 === 0;
          const classes = ['cb-square', dark ? 'cb-dark' : 'cb-light'];
          if (i === movedFrom || i === movedTo) classes.push('cb-moved');
          if (checkedKing && i === checkedKing.sq) classes.push(checkedKing.mate ? 'cb-mate' : 'cb-check');
          if (spotlight) {
            if (i === selected) classes.push('cb-lit');
            else if (targetSquares.has(i)) classes.push(actual.has(i) && hints ? 'cb-prey' : 'cb-reach');
            else classes.push('cb-dim');
          }
          return <div key={i} className={classes.join(' ')} style={{ left: `${x * 12.5}%`, top: `${y * 12.5}%` }} />;
        })}

        <canvas ref={shadeRef} className="cb-shade" aria-hidden="true" />
        <canvas ref={canvasRef} className="cb-light" aria-hidden="true" />
        <PieceGradients />

        {[...loose].map((sq) => {
          const piece = shown.get(sq);
          if (!piece) return null;
          const mine = isWhitePiece(piece) === myColourWhite;
          // Their loose pieces show through the move highlights; yours through the light layer.
          if (mine || lightOn) return null;
          const { x, y } = toXY(sq);
          return <div key={`loose-${sq}`} className={['cb-ring', mine ? 'cb-ring-danger' : 'cb-ring-prey'].join(' ')} style={{ left: `${x * 12.5}%`, top: `${y * 12.5}%` }} />;
        })}

        {ghostOld.map(([sq, piece]) => {
          const { x, y } = toXY(sq);
          return (
            <div key={`ghost-${sq}`} className="cb-piece cb-ghost-old" style={{ transform: `translate(${x * 100}%, ${y * 100}%)` }}>
              <PieceGlyph piece={piece} className="cb-glyph" />
            </div>
          );
        })}

        {!preview && props.lastMove && movedTo >= 0 && shown.get(movedTo) && (() => {
          const { x, y } = toXY(movedFrom);
          return (
            <div key={`trail-${props.lastMove}`} className="cb-piece cb-trail" style={{ transform: `translate(${x * 100}%, ${y * 100}%)` }}>
              <PieceGlyph piece={shown.get(movedTo)!} className="cb-glyph" />
            </div>
          );
        })()}

        {left.map((p) => {
          const { x, y } = toXY(p.sq);
          return (
            <div key={`left-${p.id}`} className="cb-piece cb-leaving" style={{ transform: `translate(${x * 100}%, ${y * 100}%)` }}>
              <PieceGlyph piece={p.piece} className="cb-glyph" />
            </div>
          );
        })}

        {placed.map((p) => {
          const { x, y } = toXY(p.sq);
          const moving = p.sq === movedTo;
          const isDragging = p.id === draggingId && dragOffset;
          const lifted = spotlight && p.sq === selected;
          const dimmed = spotlight && p.sq !== selected && !targetSquares.has(p.sq);
          const prey = spotlight && targetSquares.has(p.sq) && hints;
          const style = isDragging
            ? { transform: `translate(${dragOffset!.x * 8 - 50}%, ${dragOffset!.y * 8 - 50}%)`, transition: 'none', zIndex: 30 }
            : { transform: `translate(${x * 100}%, ${y * 100}%)` };
          return (
            <div
              key={p.id}
              className={['cb-piece', lifted || isDragging ? 'cb-lifted' : '', dimmed ? 'cb-piece-dim' : '', prey ? 'cb-piece-prey' : '', tried === p.sq ? 'cb-tried' : '', moving ? 'cb-moving' : ''].join(' ')}
              style={style}
            >
              {moving && !preview && props.lastMove ? (
                // Keyed by the move, so each new move restarts the arrival pop on the piece that made it.
                <div key={props.lastMove} className="cb-arrive">
                  <PieceGlyph piece={p.piece} className="cb-glyph" />
                </div>
              ) : (
                <PieceGlyph piece={p.piece} className="cb-glyph" />
              )}
            </div>
          );
        })}

        <ArrowLayer arrows={arrows} toXY={toXY} />
      </div>

      {/* A fixed band, so what appears here never moves anything placed under the board. */}
      <div className="cb-below">
      <div className="cb-countdown-track">
        {pendingTry && <div key={pendingTry} className="cb-countdown" style={{ animationDuration: `${TRY_PLAY_MS}ms` }} />}
      </div>
      <div className="cb-bar">
      {preview && line.length > 0 && (
        <div className="cb-stepper">
          <button type="button" className="cb-word" disabled={preview.index === 0} onClick={() => { setHeld(true); goTo(preview.index - 1); }}>
            Back
          </button>
          <span className={['cb-step-word', theirTurnInLine ? 'cb-step-theirs' : ''].join(' ')}>
            {stepWord} <span className="cb-step-count">{preview.index + 1} of {line.length}</span>
          </span>
          <button type="button" className="cb-word" disabled={preview.index >= last} onClick={() => { setHeld(true); goTo(preview.index + 1); }}>
            Next
          </button>
          {verdict && <span className={['cb-verdict', verdict === 'risky' || verdict === 'blunder' ? 'cb-verdict-bad' : ''].join(' ')}>{GRADE_WORD[verdict]}</span>}
        </div>
      )}

      {tried >= 0 && held && <div className="cb-hint">Tap the piece to play</div>}
      <div className="cb-toolbar">
        {isTry ? (
          <button type="button" className="cb-btn" onClick={() => setPreview(null)}>
            Cancel
          </button>
        ) : preview ? (
          props.interactive ? (
            <button type="button" className="cb-btn cb-btn-primary" onClick={() => setPreview(null)}>
              Your turn
            </button>
          ) : null
        ) : !preview ? (
          <>
            {dangerShown && topThreat && topThreat.line.length > 0 && (
              <button type="button" className="cb-btn" onClick={() => setPreview({ uci: topThreat.line[0]!.uci, kind: 'threat', index: 0, seen: false })}>
                Show how
              </button>
            )}
            {help === 'light' && props.interactive && packReady && selected === null && !askedDanger && (
              <button type="button" className="cb-btn" onClick={() => setAskedDanger(true)}>
                Danger
              </button>
            )}
          </>
        ) : null}
      </div>
      </div>
      {named && insight && (
        <div className="cb-named">
          <div key={`${preview!.uci}-${insight.code}`} className={['cb-stamp', stampGood ? '' : 'cb-stamp-bad'].join(' ')}>
            {insight.label}
          </div>
          {insight.why && <div className="cb-why">{insight.why}</div>}
        </div>
      )}
      {dangerShown && topThreat && <div className="cb-why cb-why-danger">{topThreat.why}</div>}
      {preview?.kind === 'threat' && topThreat && <div className="cb-why cb-why-danger">{topThreat.why}</div>}
      </div>
    </div>
  );
});

const ArrowLayer = memo(function ArrowLayer({ arrows, toXY }: { arrows: Arrow[]; toXY: (sq: number) => { x: number; y: number } }) {
  return (
    <svg className="cb-arrows" viewBox="0 0 800 800" aria-hidden="true">
      <defs>
        {(['attack', 'danger', 'guard', 'xray', 'idea'] as const).map((kind) => (
          <marker key={kind} id={`cb-head-${kind}`} viewBox="0 0 10 10" refX="5" refY="5" markerWidth="3.2" markerHeight="3.2" orient="auto-start-reverse">
            <path d="M0 0L10 5L0 10z" className={`cb-head-${kind}`} />
          </marker>
        ))}
      </defs>
      {arrows.map((a) => {
        const from = toXY(sqIndex(a.from));
        const to = toXY(sqIndex(a.to));
        const x1 = from.x * 100 + 50;
        const y1 = from.y * 100 + 50;
        const x2 = to.x * 100 + 50;
        const y2 = to.y * 100 + 50;
        const len = Math.hypot(x2 - x1, y2 - y1) || 1;
        // Stop short of the target's centre so the head sits on the piece's edge.
        const ex = x2 - ((x2 - x1) / len) * 30;
        const ey = y2 - ((y2 - y1) / len) * 30;
        const sx = x1 + ((x2 - x1) / len) * 18;
        const sy = y1 + ((y2 - y1) / len) * 18;
        return (
          <line
            key={`${a.from}-${a.to}-${a.kind}`}
            x1={sx}
            y1={sy}
            x2={ex}
            y2={ey}
            className={`cb-arrow cb-arrow-${a.kind}`}
            markerEnd={`url(#cb-head-${a.kind})`}
            style={{ ['--cb-len' as string]: `${len}` }}
          />
        );
      })}
    </svg>
  );
});

// --- Renderer: IKON node props to the board ---

function str(value: unknown): string | undefined {
  return typeof value === 'string' && value.length > 0 ? value : undefined;
}

const ChessBoardRenderer = memo(function ChessBoardRenderer({ nodeId, context, className }: UiComponentRendererProps & { initialNode?: unknown }) {
  const node = useUiNode(context.store, nodeId);
  if (!node) return null;
  const combined = [...node.styleIds, className].filter(Boolean).join(' ') || undefined;
  const help = str(node.props['help']);
  return (
    <ChessBoardInner
      fen={str(node.props['fen']) ?? 'rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1'}
      orientation={node.props['orientation'] === 'black' ? 'black' : 'white'}
      interactive={node.props['interactive'] === true}
      help={help === 'light' || help === 'off' ? help : 'full'}
      theme={str(node.props['theme']) ?? 'night'}
      lines={node.props['lines'] !== false}
      glow={node.props['glow'] !== false}
      pack={str(node.props['pack'])}
      lastMove={str(node.props['lastMove'])}
      marks={str(node.props['marks'])}
      demo={str(node.props['demo'])}
      demoKey={str(node.props['demoKey'])}
      tryFirst={node.props['tryFirst'] !== false}
      centred={node.props['centred'] === true}
      status={str(node.props['content'])}
      className={combined}
      onMoveId={str(node.props['onMoveId'])}
      onHelpId={str(node.props['onHelpId'])}
      dispatchAction={context.dispatchAction}
    />
  );
});

export function createChessBoardResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'chess-board' ? ChessBoardRenderer : undefined);
}
