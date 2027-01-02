import { type PointerEvent, useMemo, useState } from 'react';
import { type ChartProps } from './hunch-chart';
import { LAND } from './land';
import { useWidth } from './use-width';
import { short, ticks } from './words';

const SIZES = [2, 3.2, 5, 8];

// Two numbers against each other, or places on a map
export function Dots({ drawing, title }: ChartProps) {
  const [boxRef, width] = useWidth();
  const [near, setNear] = useState<number | null>(null);
  const map = drawing.kind === 'map';
  const { dots, heads } = drawing;
  const bounds = useMemo(() => (map ? around(dots) : apart(dots)), [dots, map]);
  const [left, right, bottom, top] = bounds;
  const height = map ? Math.round(Math.min(520, Math.max(180, (width * (top - bottom)) / (right - left)))) : 280;
  const edge = map ? 0 : 44;
  const foot = map ? 0 : 24;
  const x = (v: number) => edge + ((v - left) / (right - left)) * (width - edge - (map ? 0 : 12));
  const y = (v: number) => 8 + (1 - (v - bottom) / (top - bottom)) * (height - foot - 16);
  const sizes = dots.map((d) => d[2]).filter((s) => s !== undefined);
  const small = Math.min(...sizes);
  const large = Math.max(...sizes);
  const sizeOf = (d: number[]) => (d[2] === undefined || large === small ? 1 : Math.min(SIZES.length - 1, Math.floor(((d[2] - small) / (large - small)) * SIZES.length)));

  // One path for each size draws thousands of dots at once
  const paths = SIZES.map((_, size) =>
    dots
      .filter((d) => sizeOf(d) === size)
      .map((d) => `M${x(d[0]).toFixed(1)} ${y(d[1]).toFixed(1)}h0`)
      .join(''),
  );

  const move = (event: PointerEvent) => {
    const box = event.currentTarget.getBoundingClientRect();
    const [px, py] = [event.clientX - box.left, event.clientY - box.top];
    let best = 24 ** 2;
    let found: number | null = null;
    dots.forEach((d, i) => {
      const far = (x(d[0]) - px) ** 2 + (y(d[1]) - py) ** 2;
      if (far <= best) {
        best = far;
        found = i;
      }
    });
    setNear(found);
  };
  const dot = near === null ? undefined : dots[near];

  return (
    <div ref={boxRef} className="hunch-plot" style={{ height }} onPointerMove={move} onPointerDown={move} onPointerLeave={() => setNear(null)}>
      {width > 0 && (
        <svg width={width} height={height} role="img" aria-label={`${title}. ${dots.length} ${map ? 'places' : 'dots'}`}>
          {map ? (
            <path d={LAND} className="hunch-land" transform={`translate(${x(0)} ${y(0)}) scale(${(x(1) - x(0)).toFixed(5)} ${(y(0) - y(1)).toFixed(5)})`} />
          ) : (
            <>
              {ticks(bottom, top).map((tick) => (
                <g key={`y${tick}`}>
                  <line x1={edge} x2={width} y1={y(tick)} y2={y(tick)} className="hunch-rule" />
                  <text x={0} y={y(tick) + 4}>
                    {short(tick, '')}
                  </text>
                </g>
              ))}
              {ticks(left, right).map((tick) => (
                <text key={`x${tick}`} x={x(tick)} y={height - 4} textAnchor="middle">
                  {short(tick, '')}
                </text>
              ))}
            </>
          )}
          {paths.map((d, size) => d && <path key={SIZES[size]} d={d} className="hunch-dots" strokeWidth={SIZES[size] * 2} />)}
          {dot && <circle cx={x(dot[0])} cy={y(dot[1])} r={SIZES[sizeOf(dot)] + 2} className="hunch-near" />}
        </svg>
      )}
      {dot && (
        <div className="hunch-tip" style={{ left: Math.max(80, Math.min(width - 80, x(dot[0]))), top: Math.max(0, y(dot[1]) - 74), bottom: 'auto' }}>
          {heads.map((head, i) => (
            <span key={head}>
              {head} <strong>{dot[i]}</strong>
            </span>
          ))}
        </div>
      )}
      {!map && (
        <small className="hunch-axes">
          {heads[1]} by {heads[0]}
        </small>
      )}
    </div>
  );
}

function apart(dots: number[][]): number[] {
  const span = (n: number) => {
    const values = dots.map((d) => d[n]);
    const [low, high] = [Math.min(...values), Math.max(...values)];
    const room = (high - low || 1) * 0.04;
    return [low - room, high + room];
  };
  return [...span(0), ...span(1)];
}

// The whole world, or the part of it that has the dots, never closer than a small country
function around(dots: number[][]): number[] {
  const [left, right, bottom, top] = apart(dots);
  if (right - left > 180) return [-180, 180, -60, 80];
  const wide = Math.max(right - left, (top - bottom) * 2, 6) * 1.1;
  const middle = [(left + right) / 2, (bottom + top) / 2];
  return [middle[0] - wide / 2, middle[0] + wide / 2, middle[1] - wide / 4, middle[1] + wide / 4];
}
