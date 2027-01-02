import { type CSSProperties, type PointerEvent as ReactPointerEvent, type ReactNode, useEffect, useRef, useState } from 'react';

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));

interface LeverProps {
  label: string;
  value: number;
  min?: number;
  max?: number;
  /** Goes back to the middle when it is let go. */
  isSprung?: boolean;
  /** How many places it clicks into, or 0 for none. */
  stops?: number;
  /** Words beside the stops, from the top down. */
  marks?: string[];
  color?: string;
  isOff?: boolean;
  onMove: (value: number) => void;
  onClick?: () => void;
  /** What the lever gets of what it asks for, 0 to 1, shown as a lamp. */
  lamp?: number;
}

/** A brass lever in a slot: up is more. */
export function Lever({ label, value, min = 0, max = 1, isSprung, stops = 0, marks, color = '#E2452F', isOff, onMove, onClick, lamp }: LeverProps) {
  const slotRef = useRef<HTMLDivElement>(null);
  const [held, setHeld] = useState<number | null>(null);
  const lastRef = useRef(value);
  const movedRef = useRef(onMove);
  useEffect(() => {
    movedRef.current = onMove;
  });

  // A lever that disappears while it is held is let go
  const isHeld = held !== null;
  useEffect(
    () => () => {
      if (isHeld && isSprung) movedRef.current((min + max) / 2);
    },
    [isHeld, isSprung, min, max],
  );

  const read = (e: ReactPointerEvent) => {
    const box = slotRef.current!.getBoundingClientRect();
    let share = clamp(1 - (e.clientY - box.top - 18) / (box.height - 36), 0, 1);
    if (stops > 1) share = Math.round(share * (stops - 1)) / (stops - 1);
    return Math.round((min + share * (max - min)) * 100) / 100;
  };
  const move = (e: ReactPointerEvent) => {
    const next = read(e);
    setHeld(next);
    if (next !== lastRef.current) {
      if (stops > 1) onClick?.();
      lastRef.current = next;
      onMove(next);
    }
  };
  const release = () => {
    if (held === null) return;
    setHeld(null);
    if (isSprung) {
      lastRef.current = (min + max) / 2;
      onMove(lastRef.current);
    }
  };
  const shown = held ?? value;
  const share = clamp((shown - min) / (max - min), 0, 1);
  return (
    <div className="six-lever" data-off={isOff} data-held={held !== null}>
      <div
        ref={slotRef}
        className="six-slot"
        role="slider"
        tabIndex={0}
        aria-label={label}
        aria-valuemin={min}
        aria-valuemax={max}
        aria-valuenow={shown}
        onPointerDown={(e) => {
          if (isOff) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          // Somebody else may have moved the lever since this hand last did, so a tap is compared with where the lever is now
          lastRef.current = value;
          move(e);
        }}
        onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && move(e)}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
        onKeyDown={(e) => {
          const step = stops > 1 ? (max - min) / (stops - 1) : (max - min) / 20;
          if (e.key === 'ArrowUp') onMove(clamp(value + step, min, max));
          if (e.key === 'ArrowDown') onMove(clamp(value - step, min, max));
        }}
      >
        <i className="six-groove" />
        {marks?.map((mark, i) => (
          <span key={mark} className="six-mark" style={{ ['--at' as string]: i / (marks.length - 1) } as CSSProperties}>
            {mark}
          </span>
        ))}
        <b className="six-knob" style={{ ['--share' as string]: share, background: `radial-gradient(circle at 35% 30%, #fff8, transparent 45%), ${color}` } as CSSProperties} />
      </div>
      <p>
        {lamp !== undefined && <i className="six-lamp" style={{ opacity: 0.25 + lamp * 0.75 }} />}
        {label}
      </p>
    </div>
  );
}

interface WheelProps {
  label: string;
  /** -1 to 1, over a third of a turn each way. */
  value: number;
  /** A wheel that is let go turns back to the middle. */
  isSprung?: boolean;
  isOff?: boolean;
  onMove: (value: number) => void;
  /** Called at every eighth of the way, for a click. */
  onClick?: () => void;
  /** What turning it to the left and to the right does. */
  marks?: [string, string];
  children?: ReactNode;
  size?: number;
}

const THIRD = 120;

/** A handwheel that a thumb turns a third of a turn each way. It stays where it is put, unless it is sprung. */
export function Wheel({ label, value, isSprung, isOff, onMove, onClick, marks, children, size = 150 }: WheelProps) {
  const faceRef = useRef<HTMLDivElement>(null);
  const [held, setHeld] = useState<number | null>(null);
  const gripRef = useRef({ angle: 0, from: 0, last: 0 });
  const movedRef = useRef(onMove);
  useEffect(() => {
    movedRef.current = onMove;
  });

  // A wheel that disappears while it is held is let go
  const isHeld = held !== null;
  useEffect(
    () => () => {
      if (isHeld && isSprung) movedRef.current(0);
    },
    [isHeld, isSprung],
  );

  const angle = (e: ReactPointerEvent) => {
    const box = faceRef.current!.getBoundingClientRect();
    return (Math.atan2(e.clientX - (box.left + box.width / 2), -(e.clientY - (box.top + box.height / 2))) * 180) / Math.PI;
  };
  const move = (e: ReactPointerEvent) => {
    const grip = gripRef.current;
    // The small turns between two pointer events are added up. Measured from where the thumb first took hold, half a turn would jump to the other end
    const at = angle(e);
    const turned = clamp(grip.from + ((at - grip.angle + 540) % 360) - 180, -THIRD, THIRD);
    grip.angle = at;
    grip.from = turned;
    const next = Math.round((turned / THIRD) * 40) / 40;
    setHeld(turned);
    if (Math.round(next * 4) !== Math.round(grip.last * 4)) onClick?.();
    if (next !== grip.last) {
      grip.last = next;
      onMove(next);
    }
  };
  const release = () => {
    if (held === null) return;
    setHeld(null);
    if (isSprung) onMove(0);
  };
  const shown = held ?? value * THIRD;
  return (
    <div className="six-wheel" data-off={isOff} data-held={isHeld} style={{ width: size }}>
      {marks && (
        <p className="six-sides">
          <span>↶ {marks[0]}</span>
          <span>{marks[1]} ↷</span>
        </p>
      )}
      <div
        ref={faceRef}
        className="six-round"
        style={{ width: size, height: size }}
        role="slider"
        tabIndex={0}
        aria-label={label}
        aria-valuemin={-1}
        aria-valuemax={1}
        aria-valuenow={Math.round((shown / THIRD) * 100) / 100}
        onPointerDown={(e) => {
          if (isOff) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          gripRef.current = { angle: angle(e), from: isSprung ? 0 : value * THIRD, last: isSprung ? 0 : value };
          setHeld(gripRef.current.from);
        }}
        onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && move(e)}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
        onKeyDown={(e) => {
          const step = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
          if (step && !isOff) onMove(clamp(value + step * 0.25, -1, 1));
        }}
      >
        <div className="six-turn" style={{ transform: `rotate(${shown}deg)` }}>
          {children}
        </div>
      </div>
      <p>{label}</p>
    </div>
  );
}

interface TelegraphProps {
  label: string;
  /** 0 (stop) to 4 (flank). */
  value: number;
  /** The orders, from stop up. */
  marks: string[];
  isOff?: boolean;
  onMove: (value: number) => void;
  onClick?: () => void;
}

/** The engine-room telegraph: a brass handle that swings over five enamel fields and falls into each. */
export function Telegraph({ label, value, marks, isOff, onMove, onClick }: TelegraphProps) {
  const dialRef = useRef<SVGSVGElement>(null);
  const [held, setHeld] = useState<number | null>(null);
  const lastRef = useRef(value);
  const [pivotX, pivotY, step] = [104, 100, 28];
  const at = (deg: number, r: number) => `${(pivotX - r * Math.cos((deg * Math.PI) / 180)).toFixed(1)} ${(pivotY - r * Math.sin((deg * Math.PI) / 180)).toFixed(1)}`;
  const read = (e: ReactPointerEvent) => {
    const box = dialRef.current!.getBoundingClientRect();
    const [x, y] = [((e.clientX - box.left) / box.width) * 120, ((e.clientY - box.top) / box.height) * 200];
    const deg = (Math.atan2(pivotY - y, Math.max(1, pivotX - x)) * 180) / Math.PI;
    return clamp(Math.round(deg / step + 2), 0, 4);
  };
  const move = (e: ReactPointerEvent) => {
    const next = read(e);
    setHeld(next);
    if (next !== lastRef.current) {
      lastRef.current = next;
      onClick?.();
      onMove(next);
    }
  };
  const release = () => setHeld(null);
  const shown = Math.round(held ?? value);
  const swing = { transform: `rotate(${(shown - 2) * step}deg)`, transformOrigin: `${pivotX}px ${pivotY}px` };
  return (
    <div className="six-telegraph" data-off={isOff} data-held={held !== null}>
      <svg
        ref={dialRef}
        viewBox="0 0 120 200"
        role="slider"
        tabIndex={0}
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={4}
        aria-valuenow={shown}
        aria-valuetext={marks[shown]}
        onPointerDown={(e) => {
          if (isOff) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          lastRef.current = value;
          move(e);
        }}
        onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && move(e)}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
        onKeyDown={(e) => {
          const to = e.key === 'ArrowUp' ? 1 : e.key === 'ArrowDown' ? -1 : 0;
          if (to && !isOff) onMove(clamp(value + to, 0, 4));
        }}
      >
        <path d={`M${at(-76, 95)} A95 95 0 0 1 ${at(76, 95)} L${pivotX + 9} ${pivotY - 26} L${pivotX + 9} ${pivotY + 26} Z`} className="six-rim" />
        <g className="six-handle" style={swing}>
          <path d={`M${pivotX} ${pivotY - 5} L${pivotX - 84} ${pivotY - 3.5} L${pivotX - 84} ${pivotY + 3.5} L${pivotX} ${pivotY + 5} Z`} />
        </g>
        {marks.map((mark, i) => {
          const [from, to] = [(i - 2.5) * step, (i - 1.5) * step];
          const [x, y] = at((i - 2) * step, 50).split(' ').map(Number);
          return (
            <g key={mark} data-lit={shown === i} data-stop={i === 0} className="six-order">
              <path d={`M${at(from, 72)} A72 72 0 0 1 ${at(to, 72)} L${at(to, 26)} A26 26 0 0 0 ${at(from, 26)} Z`} />
              <text x={x} y={y + 3}>
                {mark}
              </text>
            </g>
          );
        })}
        <g className="six-handle" style={swing}>
          <circle cx={pivotX - 83} cy={pivotY} r="11.5" className="six-ball" />
          <circle cx={pivotX - 86.5} cy={pivotY - 3.5} r="3.5" className="six-shine" />
        </g>
        <circle cx={pivotX} cy={pivotY} r="13" className="six-boss" />
        <circle cx={pivotX} cy={pivotY} r="5" className="six-hub" />
      </svg>
      <p>{label}</p>
    </div>
  );
}

interface TillerProps {
  label: string;
  /** -1 (left) to 1 (right). It goes back to the middle when it is let go. */
  value: number;
  marks: [string, string];
  isOff?: boolean;
  onMove: (value: number) => void;
}

/** The tiller: a brass bar that a thumb pushes to one side and that springs back. */
export function Tiller({ label, value, marks, isOff, onMove }: TillerProps) {
  const slotRef = useRef<HTMLDivElement>(null);
  const [held, setHeld] = useState<number | null>(null);
  const lastRef = useRef(0);
  const movedRef = useRef(onMove);
  useEffect(() => {
    movedRef.current = onMove;
  });

  // A tiller that disappears while it is held is let go
  const isHeld = held !== null;
  useEffect(
    () => () => {
      if (isHeld) movedRef.current(0);
    },
    [isHeld],
  );
  const move = (e: ReactPointerEvent) => {
    const box = slotRef.current!.getBoundingClientRect();
    const next = Math.round(clamp(((e.clientX - box.left - 26) / (box.width - 52)) * 2 - 1, -1, 1) * 25) / 25;
    setHeld(next);
    if (next !== lastRef.current) {
      lastRef.current = next;
      onMove(next);
    }
  };
  const release = () => {
    if (held === null) return;
    setHeld(null);
    lastRef.current = 0;
    onMove(0);
  };
  const shown = held ?? value;
  return (
    <div className="six-tiller" data-off={isOff} data-held={isHeld}>
      <span>{marks[0]}</span>
      <div
        ref={slotRef}
        className="six-bar"
        role="slider"
        tabIndex={0}
        aria-label={label}
        aria-valuemin={-1}
        aria-valuemax={1}
        aria-valuenow={shown}
        onPointerDown={(e) => {
          if (isOff) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          move(e);
        }}
        onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && move(e)}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
        onKeyDown={(e) => {
          const to = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
          if (to && !isOff && !e.repeat) onMove(to);
        }}
        onKeyUp={(e) => (e.key === 'ArrowRight' || e.key === 'ArrowLeft') && onMove(0)}
      >
        <i className="six-rail" />
        <b className="six-grip" style={{ ['--share' as string]: (shown + 1) / 2 } as CSSProperties} />
      </div>
      <span>{marks[1]}</span>
    </div>
  );
}

interface BreakerProps {
  label: string;
  /** 0 to 1. The switch has three places: off, half and full. */
  value: number;
  /** What it gets of what it asks for, 0 to 1, shown by its lamp. */
  lamp: number;
  isOff?: boolean;
  onMove: (value: number) => void;
  onClick?: () => void;
}

/** Where a switch with three places stands for a share of 0 to 1. A computer hand sets shares in between. */
export const breakerPlace = (value: number) => (value < 0.15 ? 0 : value < 0.8 ? 1 : 2);

/** A breaker: a thick switch that snaps between off, half and full, under a lamp that glows with the power it gets. */
export function Breaker({ label, value, lamp, isOff, onMove, onClick }: BreakerProps) {
  const plateRef = useRef<HTMLDivElement>(null);
  const [held, setHeld] = useState<number | null>(null);
  const lastRef = useRef(breakerPlace(value));
  const move = (e: ReactPointerEvent) => {
    const box = plateRef.current!.getBoundingClientRect();
    const next = clamp(2 - Math.floor(((e.clientY - box.top) / box.height) * 3), 0, 2);
    setHeld(next);
    if (next !== lastRef.current) {
      lastRef.current = next;
      onClick?.();
      onMove(next / 2);
    }
  };
  const release = () => setHeld(null);
  const place = held ?? breakerPlace(value);
  return (
    <div className="six-breaker" data-off={isOff}>
      <i className="six-jewel" style={{ ['--glow' as string]: clamp(lamp, 0, 1) } as CSSProperties} />
      <div
        ref={plateRef}
        className="six-switch"
        data-place={place}
        role="slider"
        tabIndex={0}
        aria-label={label}
        aria-valuemin={0}
        aria-valuemax={2}
        aria-valuenow={place}
        aria-valuetext={['Off', 'Half', 'Full'][place]}
        onPointerDown={(e) => {
          if (isOff) return;
          e.currentTarget.setPointerCapture(e.pointerId);
          lastRef.current = breakerPlace(value);
          move(e);
        }}
        onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && move(e)}
        onPointerUp={release}
        onPointerCancel={release}
        onLostPointerCapture={release}
        onKeyDown={(e) => {
          const to = e.key === 'ArrowUp' ? 1 : e.key === 'ArrowDown' ? -1 : 0;
          if (to && !isOff) onMove(clamp(breakerPlace(value) + to, 0, 2) / 2);
        }}
      >
        <b className="six-bat" />
      </div>
      <p>{label}</p>
    </div>
  );
}

interface GaugeProps {
  label: string;
  value: number;
  min?: number;
  max: number;
  /** Where the red begins, or below which it is red when isLowBad. */
  red?: number;
  isLowBad?: boolean;
  /** A green band, for where the needle should be. */
  band?: [number, number];
  unit?: string;
  size?: number;
}

/** A white-faced dial with a red needle. */
export function Gauge({ label, value, min = 0, max, red, isLowBad, band, unit = '', size = 132 }: GaugeProps) {
  const sweep = (v: number) => -120 + clamp((v - min) / (max - min), 0, 1) * 240;
  const arc = (from: number, to: number, r: number) => {
    const point = (deg: number) => [50 + r * Math.sin((deg * Math.PI) / 180), 50 - r * Math.cos((deg * Math.PI) / 180)];
    const [a, b] = [point(sweep(from)), point(sweep(to))];
    return `M${a[0]} ${a[1]} A${r} ${r} 0 ${sweep(to) - sweep(from) > 180 ? 1 : 0} 1 ${b[0]} ${b[1]}`;
  };
  const isBad = red !== undefined && (isLowBad ? value < red : value > red);
  return (
    <div className="six-gauge" data-bad={isBad} style={{ width: size }} role="meter" aria-label={label} aria-valuenow={Math.round(value)} aria-valuemin={min} aria-valuemax={max}>
      <svg viewBox="0 0 100 100" width={size} height={size}>
        <circle cx="50" cy="50" r="48" className="six-rim" />
        <circle cx="50" cy="50" r="42" className="six-face" />
        <path d={arc(min, max, 35)} className="six-scale" />
        {band && <path d={arc(band[0], band[1], 35)} className="six-band" />}
        {red !== undefined && <path d={isLowBad ? arc(min, red, 35) : arc(red, max, 35)} className="six-red" />}
        {Array.from({ length: 9 }, (_, i) => (
          <line key={i} x1="50" y1="11" x2="50" y2="16" className="six-tick" transform={`rotate(${-120 + i * 30} 50 50)`} />
        ))}
        <g className="six-needle" style={{ transform: `rotate(${sweep(value)}deg)` }}>
          <path d="M50 14 L52.4 52 L47.6 52 Z" />
        </g>
        <circle cx="50" cy="50" r="5" className="six-hub" />
        <text x="50" y="76" className="six-number">
          {Math.round(value)}
          {unit}
        </text>
      </svg>
      <p>{label}</p>
    </div>
  );
}

interface HoldProps {
  label: string;
  color: string;
  isOff?: boolean;
  /** 0 to 1, drawn as a ring around it. */
  progress?: number;
  onHold: (isHeld: boolean) => void;
  /** A handwheel that turns for as long as it is held, or a round button on a brass collar. */
  shape: 'wheel' | 'dome';
}

/** Something that works for as long as a thumb is on it. */
export function Hold({ label, color, isOff, progress, onHold, shape }: HoldProps) {
  const [isHeld, setIsHeld] = useState(false);
  const toldRef = useRef(onHold);
  useEffect(() => {
    toldRef.current = onHold;
  });

  // One that is taken away or switched off while it is held is let go
  useEffect(() => {
    if (!isHeld) return;
    if (isOff) {
      toldRef.current(false);
      return;
    }
    return () => toldRef.current(false);
  }, [isHeld, isOff]);
  const set = (next: boolean) => {
    if (next === isHeld) return;
    setIsHeld(next);
    if (next) onHold(true);
  };
  return (
    <button
      type="button"
      className="six-hold"
      data-shape={shape}
      data-held={isHeld && !isOff}
      data-off={isOff}
      style={{ ['--paint' as string]: color, ['--done' as string]: clamp(progress ?? 0, 0, 1) } as CSSProperties}
      onPointerDown={(e) => {
        if (isOff) return;
        e.currentTarget.setPointerCapture(e.pointerId);
        set(true);
      }}
      onPointerUp={() => set(false)}
      onPointerCancel={() => set(false)}
      onLostPointerCapture={() => set(false)}
      onContextMenu={(e) => e.preventDefault()}
      onKeyDown={(e) => (e.key === ' ' || e.key === 'Enter') && !e.repeat && !isOff && set(true)}
      onKeyUp={(e) => (e.key === ' ' || e.key === 'Enter') && set(false)}
      onBlur={() => set(false)}
    >
      {shape === 'wheel' ? (
        <svg viewBox="0 0 100 100" aria-hidden>
          <circle cx="50" cy="50" r="46" className="six-seat" />
          <circle cx="50" cy="50" r="46" className="six-done" pathLength={1} transform="rotate(-90 50 50)" />
          <g className="six-spin">
            <circle cx="50" cy="50" r="33" className="six-tyre" />
            {Array.from({ length: 5 }, (_, i) => (
              <line key={i} x1="50" y1="50" x2="50" y2="19" className="six-spoke" transform={`rotate(${i * 72} 50 50)`} />
            ))}
            <circle cx="50" cy="50" r="10" className="six-nut" />
          </g>
        </svg>
      ) : (
        <i className="six-dome" />
      )}
      <span>{label}</span>
    </button>
  );
}

interface PumpProps {
  label: string;
  isOff?: boolean;
  onStroke: () => void;
}

/** The hand pump: every push of the handle is one stroke. */
export function Pump({ label, isOff, onStroke }: PumpProps) {
  const [isDown, setIsDown] = useState(false);
  const push = () => {
    if (isOff || isDown) return;
    setIsDown(true);
    onStroke();
  };
  const lift = () => setIsDown(false);
  return (
    <button
      type="button"
      className="six-pump"
      data-down={isDown}
      data-off={isOff}
      onPointerDown={(e) => {
        e.preventDefault();
        e.currentTarget.setPointerCapture(e.pointerId);
        push();
      }}
      onPointerUp={lift}
      onPointerCancel={lift}
      onLostPointerCapture={lift}
      onContextMenu={(e) => e.preventDefault()}
      onKeyDown={(e) => (e.key === ' ' || e.key === 'Enter') && !e.repeat && push()}
      onKeyUp={(e) => (e.key === ' ' || e.key === 'Enter') && lift()}
      onBlur={lift}
    >
      <svg viewBox="0 0 110 110" aria-hidden>
        <path d="M30 104 H82 V96 H30 Z" className="six-foot" />
        <rect x="42" y="44" width="28" height="54" rx="5" className="six-barrel" />
        <rect x="42" y="56" width="28" height="6" className="six-band2" />
        <path d="M70 62 H88 V74" className="six-spout" />
        <path d="M88 80 q-5 8 0 12 q5 -4 0 -12" className="six-gush" />
        <rect x="76" y="20" width="8" height="34" rx="2" className="six-post" />
        <g className="six-arm">
          <rect x="54" y="28" width="5" height="22" rx="2" className="six-rod" />
          <path d="M10 24 L84 30 L84 36 L10 31 Z" className="six-beam" />
          <circle cx="13" cy="27" r="11" className="six-ball" />
          <circle cx="9.5" cy="23.5" r="3.5" className="six-shine" />
        </g>
        <circle cx="80" cy="33" r="5" className="six-hub" />
      </svg>
      <span>{label}</span>
    </button>
  );
}

/** A button for one press. */
export function Tap({ label, color, isOff, isLit, onTap, children }: { label: string; color: string; isOff?: boolean; isLit?: boolean; onTap: () => void; children?: ReactNode }) {
  return (
    <button
      type="button"
      className="six-tap"
      data-off={isOff}
      data-lit={isLit}
      style={{ ['--paint' as string]: color } as CSSProperties}
      onPointerDown={(e) => {
        e.preventDefault();
        if (!isOff) onTap();
      }}
      onKeyDown={(e) => (e.key === ' ' || e.key === 'Enter') && !e.repeat && !isOff && onTap()}
    >
      {children}
      <span>{label}</span>
    </button>
  );
}
