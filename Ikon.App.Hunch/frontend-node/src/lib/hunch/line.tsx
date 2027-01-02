import { type PointerEvent, useState } from 'react';
import { type ChartProps } from './hunch-chart';
import { useWidth } from './use-width';
import { pretty, short, ticks } from './words';

const COLOURS = ['#F2B705', '#1E1D1A', '#2F8F83', '#E4572E', '#7A8FB3'];
const HEIGHT = 220;
const LEFT = 48;
const TOP = 10;
const BOTTOM = 26;

export function Line({ drawing, title, unit }: ChartProps) {
  const [boxRef, width] = useWidth();
  const [at, setAt] = useState<number | null>(null);
  const { labels, series } = drawing;
  const all = series.flatMap((s) => s.values.filter((v) => v !== null));
  const high = Math.max(...all);
  // A line shows change, so it starts at zero only when zero is near
  const lowest = Math.min(...all);
  const low = lowest > 0 && lowest > high * 0.5 ? lowest - (high - lowest) * 0.15 : Math.min(0, lowest);
  const x = (i: number) => LEFT + (labels.length < 2 ? 0.5 : i / (labels.length - 1)) * (width - LEFT - 10);
  const y = (v: number) => TOP + (1 - (v - low) / (high - low || 1)) * (HEIGHT - TOP - BOTTOM);
  const path = (values: (number | null)[]) => values.map((v, i) => (v === null ? '' : `${i === 0 || values[i - 1] === null ? 'M' : 'L'}${x(i).toFixed(1)} ${y(v).toFixed(1)}`)).join('');
  const names = Math.max(2, Math.min(labels.length, Math.floor(width / 90)));
  const shown = [...new Set(Array.from({ length: names }, (_, i) => Math.round((i / (names - 1)) * (labels.length - 1))))];
  const move = (event: PointerEvent) => {
    const left = event.clientX - event.currentTarget.getBoundingClientRect().left;
    setAt(Math.max(0, Math.min(labels.length - 1, Math.round(((left - LEFT) / (width - LEFT - 10)) * (labels.length - 1)))));
  };

  return (
    <div ref={boxRef} className="hunch-plot" style={{ height: HEIGHT }} onPointerMove={move} onPointerDown={move} onPointerLeave={() => setAt(null)}>
      {width > 0 && (
        <svg width={width} height={HEIGHT} role="img" aria-label={`${title}. ${series.map((s) => `${s.name}: from ${s.texts[0]} to ${s.texts.at(-1)}`).join('. ')}`}>
          {ticks(low, high).map((tick) => (
            <g key={tick}>
              <line x1={LEFT} x2={width} y1={y(tick)} y2={y(tick)} className="hunch-rule" />
              <text x={0} y={y(tick) + 4}>
                {short(tick, unit)}
              </text>
            </g>
          ))}
          {shown.map((i) => (
            <text key={labels[i]} x={x(i)} y={HEIGHT - 4} textAnchor={i === 0 ? 'start' : i === labels.length - 1 ? 'end' : 'middle'}>
              {pretty(labels[i])}
            </text>
          ))}
          {/* A filled area says how much there is, so it has to stand on zero */}
          {low === 0 && series.length === 1 && !series[0].values.includes(null) && <path d={`${path(series[0].values)}L${x(labels.length - 1)} ${y(low)}L${x(0)} ${y(low)}Z`} fill={COLOURS[0]} opacity={0.18} />}
          {series.map((s, i) => (
            <path key={s.name} d={path(s.values)} fill="none" stroke={COLOURS[i]} strokeWidth={2.5} strokeLinejoin="round" strokeLinecap="round" />
          ))}
          {at !== null && <line x1={x(at)} x2={x(at)} y1={TOP} y2={HEIGHT - BOTTOM} className="hunch-cross" />}
          {at !== null && series.map((s, i) => s.values[at] !== null && <circle key={s.name} cx={x(at)} cy={y(s.values[at] ?? 0)} r={4.5} fill={COLOURS[i]} stroke="#fff" strokeWidth={2} />)}
        </svg>
      )}
      {at !== null && at < labels.length && (
        <div className="hunch-tip" style={{ left: Math.max(70, Math.min(width - 70, x(at))) }}>
          <small>{pretty(labels[at], true)}</small>
          {series.map((s, i) => (
            <span key={s.name}>
              {series.length > 1 && <i style={{ background: COLOURS[i] }} />}
              {series.length > 1 && `${s.name} `}
              <strong>{s.texts[at] || '–'}</strong>
            </span>
          ))}
        </div>
      )}
      {series.length > 1 && (
        <div className="hunch-key">
          {series.map((s, i) => (
            <span key={s.name}>
              <i style={{ background: COLOURS[i] }} />
              {s.name}
            </span>
          ))}
        </div>
      )}
    </div>
  );
}
