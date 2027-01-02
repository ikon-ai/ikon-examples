import { memo, type ReactNode } from 'react';
import type { Diagram } from './types';

/**
 * A step as a drawing: the part in ink and steel, and what the hand does to it in orange. Everything is drawn here from the five words of a step's
 * description (act, part, way, count, tool). Nothing in it comes from a model as a picture.
 */

const INK = '#1e1b16';
const STEEL = '#8fa3ad';
const STEEL_DARK = '#5e7480';
const BRASS = '#c9a24a';
const WOOD = '#b9834f';
const RUBBER = '#3a3630';
const GO = '#f2541b';

const line = { stroke: INK, strokeWidth: 5, strokeLinejoin: 'round', strokeLinecap: 'round' } as const;
const thin = { ...line, strokeWidth: 3 } as const;

function hexagon(radius: number): string {
  return Array.from({ length: 6 }, (_, i) => {
    const angle = (Math.PI / 3) * i + Math.PI / 6;
    return `${(Math.cos(angle) * radius).toFixed(1)},${(Math.sin(angle) * radius).toFixed(1)}`;
  }).join(' ');
}

/** Each part is drawn around 0,0 and fits a circle of about 60. */
function PartShape({ part }: { part: string }): ReactNode {
  switch (part) {
    case 'screw':
      return (
        <g>
          <circle r="44" fill={STEEL} {...line} />
          <circle r="33" fill="none" stroke={INK} strokeWidth="2" opacity="0.35" />
          <path d="M-26 0H26M0 -26V26" {...line} strokeWidth="8" />
        </g>
      );
    case 'nut':
      return (
        <g>
          <polygon points={hexagon(50)} fill={BRASS} {...line} />
          <circle r="22" fill="#f6e7c3" {...line} />
          <circle r="30" fill="none" stroke={INK} strokeWidth="2" opacity="0.35" />
        </g>
      );
    case 'bolt':
      return (
        <g>
          <circle r="48" fill={STEEL} {...line} />
          <polygon points={hexagon(24)} fill={RUBBER} {...line} strokeWidth="4" />
        </g>
      );
    case 'handle':
      return (
        <g>
          <path d="M-12 56V8h24v48z" fill={STEEL} {...line} />
          <path d="M-52 -18c0-10 8-18 18-18h68c10 0 18 8 18 18s-8 18-18 18h-68c-10 0-18-8-18-18z" fill={STEEL} {...line} />
          <circle r="9" cy="-18" fill={INK} />
        </g>
      );
    case 'valve':
      return (
        <g>
          <path d="M-70 -16H70V16H-70z" fill={BRASS} {...line} />
          <path d="M-70 -22V22M70 -22V22" {...line} />
          <circle r="30" fill={STEEL} {...line} />
          <path d="M-18 0H18" {...line} strokeWidth="9" />
        </g>
      );
    case 'lever':
      return (
        <g>
          <path d="M-74 26H-8" stroke={RUBBER} strokeWidth="26" strokeLinecap="round" />
          <path d="M-8 26l14 -44" {...line} stroke={STEEL_DARK} strokeWidth="16" />
          <path d="M6 -22C40 -18 62 -8 78 12" fill="none" stroke={INK} strokeWidth="22" strokeLinecap="round" />
          <path d="M6 -22C40 -18 62 -8 78 12" fill="none" stroke={STEEL} strokeWidth="13" strokeLinecap="round" />
          <circle cx="6" cy="-22" r="9" fill={STEEL} {...thin} />
        </g>
      );
    case 'hinge':
      return (
        <g>
          <path d="M-58 -42H-8V42H-58z" fill={STEEL} {...line} />
          <path d="M8 -42H58V42H8z" fill={STEEL} {...line} />
          <path d="M-8 -50H8V50H-8z" fill={STEEL_DARK} {...line} />
          {[-24, 24].map((y) => [-34, 34].map((x) => <circle key={`${x}${y}`} cx={x} cy={y} r="7" fill="#f6e7c3" {...thin} />))}
        </g>
      );
    case 'wheel':
      return (
        <g>
          <circle r="58" fill="none" stroke={RUBBER} strokeWidth="12" />
          <circle r="49" fill="none" stroke={STEEL} strokeWidth="5" />
          <g className="ls-d-spokes">
            {Array.from({ length: 8 }, (_, i) => (
              <path key={i} d="M0 0V-47" stroke={INK} strokeWidth="2" transform={`rotate(${i * 45})`} />
            ))}
          </g>
          <circle r="8" fill={STEEL} {...thin} />
        </g>
      );
    case 'cable':
      return (
        <g>
          <path d="M-64 20c20-50 44 30 64-10s40 20 60-20" fill="none" stroke={RUBBER} strokeWidth="10" strokeLinecap="round" />
          <path d="M52 -18l14-10" {...line} stroke={STEEL_DARK} strokeWidth="12" />
        </g>
      );
    case 'door':
      return (
        <g>
          <path d="M-40 -56H34V56H-40z" fill={WOOD} {...line} />
          <path d="M-28 -44H22V-6H-28zM-28 8H22V44H-28z" fill="none" stroke={INK} strokeWidth="2" opacity="0.45" />
          <circle cx="22" cy="2" r="6" fill={BRASS} {...thin} />
          <path d="M-40 -34h-12M-40 34h-12" {...line} stroke={STEEL_DARK} strokeWidth="9" />
        </g>
      );
    case 'leg':
      return (
        <g>
          <path d="M-66 -50H40V-20H-66z" fill={WOOD} {...line} />
          <path d="M10 -20H44V60H18z" fill={WOOD} {...line} />
          <path d="M-66 -35H-30" stroke={INK} strokeWidth="2" opacity="0.4" />
        </g>
      );
    case 'pipe':
      return (
        <g>
          <path d="M-72 -16H72V16H-72z" fill={STEEL} {...line} />
          <path d="M-16 -24H16V24H-16z" fill={BRASS} {...line} />
          <path d="M-60 -6H-26M26 -6H60" stroke="#fff" strokeWidth="4" opacity="0.5" strokeLinecap="round" />
        </g>
      );
    case 'washer':
      return (
        <g>
          <circle r="46" fill={RUBBER} {...line} />
          <circle r="18" fill="#f6e7c3" {...line} />
        </g>
      );
    case 'pad':
      return (
        <g>
          <path d="M-70 40C-40 -8 40 -8 70 40" fill="none" stroke={STEEL} strokeWidth="12" strokeLinecap="round" />
          <path d="M-34 -34H34V-4H-34z" fill={RUBBER} {...line} />
          <path d="M0 -34V-56" {...line} stroke={STEEL_DARK} strokeWidth="9" />
        </g>
      );
    default:
      return (
        <g>
          <rect x="-50" y="-40" width="100" height="80" rx="10" fill="#e3cb94" {...line} strokeDasharray="2 12" />
        </g>
      );
  }
}

const head = (x: number, y: number, angle: number, size = 20) => (
  <path d={`M${-size} ${-size * 0.72}L0 0L${-size} ${size * 0.72}`} fill="none" stroke={GO} strokeWidth="9" strokeLinecap="round" strokeLinejoin="round" transform={`translate(${x} ${y}) rotate(${angle})`} />
);

function Straight({ angle, from, to }: { angle: number; from: number; to: number }): ReactNode {
  return (
    <g transform={`rotate(${angle})`}>
      <path d={`M${from} 0H${to}`} stroke={GO} strokeWidth="9" strokeLinecap="round" />
      {head(to, 0, to > from ? 0 : 180)}
    </g>
  );
}

/** An arc of three quarters round the part, with its arrowhead at the end it turns towards. */
function Round({ isClockwise, radius = 74 }: { isClockwise: boolean; radius?: number }): ReactNode {
  const start = { x: -radius * Math.SQRT1_2, y: radius * Math.SQRT1_2 };
  const end = { x: radius * Math.SQRT1_2, y: radius * Math.SQRT1_2 };
  return (
    <g transform={isClockwise ? undefined : 'scale(-1 1)'}>
      <path d={`M${start.x} ${start.y}A${radius} ${radius} 0 1 1 ${end.x} ${end.y}`} fill="none" stroke={GO} strokeWidth="9" strokeLinecap="round" />
      {head(end.x, end.y, 135)}
    </g>
  );
}

const WAYS: Record<string, number> = { right: 0, down: 90, left: 180, up: 270, out: 45, in: 225 };

function ActShape({ act, way }: { act: string; way: string }): ReactNode {
  const angle = WAYS[way];
  switch (act) {
    case 'turn':
    case 'tighten':
    case 'loosen':
      return (
        <g className={way === 'anticlockwise' ? 'ls-d-spin-back' : 'ls-d-spin'}>
          <Round isClockwise={way !== 'anticlockwise'} />
        </g>
      );
    case 'lift':
    case 'remove':
      return (
        <g className="ls-d-nudge" style={{ ['--ls-dx' as string]: '0px', ['--ls-dy' as string]: '-12px' }}>
          <Straight angle={angle ?? 270} from={70} to={118} />
        </g>
      );
    case 'lower':
    case 'fit':
    case 'tap':
      return (
        <g className="ls-d-nudge" style={{ ['--ls-dx' as string]: '0px', ['--ls-dy' as string]: '10px' }}>
          <g transform={`rotate(${(angle ?? 90) + 180})`}>
            <path d="M122 0H78" stroke={GO} strokeWidth="9" strokeLinecap="round" />
            {head(72, 0, 180)}
          </g>
          {act === 'tap' && <path d="M-40 -84l-8 -14M0 -92v-16M40 -84l8 -14" stroke={GO} strokeWidth="6" strokeLinecap="round" />}
        </g>
      );
    case 'pull':
    case 'slide':
      return (
        <g className="ls-d-pulse">
          <Straight angle={angle ?? 45} from={70} to={120} />
        </g>
      );
    case 'push':
      return (
        <g className="ls-d-pulse">
          <g transform={`rotate(${angle === undefined ? 225 : angle + 180})`}>
            <path d="M124 0H80" stroke={GO} strokeWidth="9" strokeLinecap="round" />
            {head(74, 0, 180)}
          </g>
        </g>
      );
    case 'squeeze':
      return (
        <g className="ls-d-pulse">
          <path d="M-126 0H-84" stroke={GO} strokeWidth="9" strokeLinecap="round" />
          {head(-78, 0, 0)}
          <path d="M126 0H84" stroke={GO} strokeWidth="9" strokeLinecap="round" />
          {head(78, 0, 180)}
        </g>
      );
    case 'wipe':
      return (
        <g transform="translate(0 60)">
          <g className="ls-d-wipe">
            <path d="M-70 -70q18 -22 36 0t36 0t36 0t36 0" fill="none" stroke={GO} strokeWidth="9" strokeLinecap="round" />
            <rect x="-34" y="-112" width="68" height="30" rx="6" fill="#f6f1e4" stroke={INK} strokeWidth="4" />
          </g>
        </g>
      );
    case 'look':
      return (
        // The animation is on a group of its own: on the group that places the eye it would take the place of the placing
        <g transform="translate(0 -96)">
          <g className="ls-d-pulse">
            <path d="M-44 0Q0 -34 44 0Q0 34 -44 0z" fill="#f6f1e4" stroke={GO} strokeWidth="7" strokeLinejoin="round" />
            <circle r="11" fill={GO} />
          </g>
        </g>
      );
    case 'wait':
      return (
        <g transform="translate(0 -96)">
          <circle r="30" fill="#f6f1e4" stroke={GO} strokeWidth="7" />
          <path d="M0 -17V0" stroke={GO} strokeWidth="6" strokeLinecap="round" />
          <path d="M0 0H13" stroke={GO} strokeWidth="6" strokeLinecap="round" className="ls-d-hand" />
        </g>
      );
    default:
      return (
        <g className="ls-d-pulse">
          <circle r="84" fill="none" stroke={GO} strokeWidth="7" strokeDasharray="4 16" strokeLinecap="round" />
        </g>
      );
  }
}

const TOOLS: Record<string, { name: string; shape: ReactNode }> = {
  screwdriver: {
    name: 'Screwdriver',
    shape: (
      <g>
        <rect x="-26" y="-7" width="26" height="14" rx="6" fill={GO} stroke={INK} strokeWidth="3" />
        <path d="M0 0H26" stroke={INK} strokeWidth="5" strokeLinecap="round" />
      </g>
    ),
  },
  spanner: {
    name: 'Spanner',
    shape: (
      <g>
        <path d="M-24 0H12" stroke={STEEL_DARK} strokeWidth="8" strokeLinecap="round" />
        <path d="M26 -9a11 11 0 1 0 0 18l-9 -9z" fill={STEEL_DARK} stroke={INK} strokeWidth="3" strokeLinejoin="round" />
      </g>
    ),
  },
  allenkey: {
    name: 'Allen key',
    shape: <path d="M-22 -10V8H24" fill="none" stroke={INK} strokeWidth="6" strokeLinecap="round" strokeLinejoin="round" />,
  },
  pliers: {
    name: 'Pliers',
    shape: (
      <g>
        <path d="M-24 -10L24 8M-24 10L24 -8" stroke={INK} strokeWidth="5" strokeLinecap="round" />
        <path d="M-24 -10L-6 -3M-24 10L-6 3" stroke={GO} strokeWidth="7" strokeLinecap="round" />
      </g>
    ),
  },
  cloth: {
    name: 'Cloth',
    shape: <path d="M-20 -12h40l-4 8l4 8l-4 8h-36z" fill="#f6f1e4" stroke={INK} strokeWidth="3" strokeLinejoin="round" />,
  },
  hammer: {
    name: 'Hammer',
    shape: (
      <g>
        <path d="M-22 12L8 -6" stroke={WOOD} strokeWidth="7" strokeLinecap="round" />
        <rect x="2" y="-16" width="22" height="13" rx="2" fill={STEEL_DARK} stroke={INK} strokeWidth="3" transform="rotate(-31 13 -9)" />
      </g>
    ),
  },
};

const ACTS: Record<string, string> = {
  turn: 'Turn',
  tighten: 'Tighten',
  loosen: 'Loosen',
  lift: 'Lift',
  lower: 'Lower',
  pull: 'Pull',
  push: 'Push',
  slide: 'Slide',
  remove: 'Take off',
  fit: 'Fit',
  squeeze: 'Squeeze',
  wipe: 'Wipe',
  look: 'Look',
  wait: 'Wait',
  tap: 'Tap',
};

/** Where each of one to four parts sits, and how big. */
const PLACES: Record<number, { x: number; y: number; scale: number }[]> = {
  1: [{ x: 200, y: 150, scale: 1 }],
  2: [
    { x: 118, y: 150, scale: 0.66 },
    { x: 282, y: 150, scale: 0.66 },
  ],
  3: [
    { x: 84, y: 150, scale: 0.46 },
    { x: 200, y: 150, scale: 0.46 },
    { x: 316, y: 150, scale: 0.46 },
  ],
  4: [
    { x: 122, y: 86, scale: 0.44 },
    { x: 278, y: 86, scale: 0.44 },
    { x: 122, y: 204, scale: 0.44 },
    { x: 278, y: 204, scale: 0.44 },
  ],
};

export const StepDiagram = memo(function StepDiagram({ d, isStill = false }: { d: Diagram; isStill?: boolean }) {
  const count = Math.max(1, Math.min(4, d.count || 1));
  const places = PLACES[count];
  const tool = TOOLS[d.tool.toLowerCase()];
  // Only what is round turns in the drawing. A valve or a handle stays put, and the arrow goes round it
  const turns = (d.act === 'turn' || d.act === 'tighten' || d.act === 'loosen') && ['screw', 'nut', 'bolt', 'wheel', 'washer'].includes(d.part);
  const label = `${ACTS[d.act] ?? ''}${ACTS[d.act] && count > 1 ? ` ×${count}` : ''}`;

  return (
    <svg className={`ls-diagram${isStill ? ' ls-still' : ''}`} viewBox="0 0 400 300" role="img" aria-label={`${ACTS[d.act] ?? 'Do'}: ${d.part}${tool ? `, with a ${tool.name.toLowerCase()}` : ''}`}>
      <rect width="400" height="300" fill="#f6e7c3" />
      <path d="M0 60H400M0 120H400M0 180H400M0 240H400M80 0V300M160 0V300M240 0V300M320 0V300" stroke="#b89c5e" strokeWidth="1" opacity="0.35" />
      {places.map((place) => (
        <g key={`${place.x} ${place.y}`} transform={`translate(${place.x} ${place.y}) scale(${place.scale})`}>
          <g className={turns ? (d.way === 'anticlockwise' ? 'ls-d-part-back' : 'ls-d-part') : undefined}>
            <PartShape part={d.part} />
          </g>
          <ActShape act={d.act} way={d.way} />
        </g>
      ))}
      {!isStill && label && (
        <text x="16" y="34" className="ls-d-label">
          {label.toUpperCase()}
        </text>
      )}
      {!isStill && tool && (
        <g transform="translate(346 268)">
          <rect x="-44" y="-24" width="88" height="48" rx="8" fill="#efd9a7" stroke={INK} strokeWidth="3" />
          {tool.shape}
        </g>
      )}
    </svg>
  );
});

export const toolName = (tool: string): string => TOOLS[tool.toLowerCase()]?.name ?? '';
