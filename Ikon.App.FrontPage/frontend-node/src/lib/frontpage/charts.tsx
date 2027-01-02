import { type ReactNode } from 'react';
import { type Chart } from './types';
import { useSize } from './use-size';

interface ChartProps {
  chart: Chart;
  // The labels that the sentence being read is about
  marks: string[];
  // False until the chart has come into view once: it then draws itself
  drawn: boolean;
}

interface Drawn {
  chart: Chart;
  marks: Set<string>;
  w: number;
  h: number;
}

const TICK = 6.4;

function plain(value: number): string {
  const size = Math.abs(value);
  if (size >= 1e9) return `${(value / 1e9).toLocaleString('en-US', { maximumFractionDigits: 1 })}bn`;
  if (size >= 1e6) return `${(value / 1e6).toLocaleString('en-US', { maximumFractionDigits: 1 })}m`;
  return value.toLocaleString('en-US', { maximumFractionDigits: size < 10 ? 2 : size < 100 ? 1 : 0 });
}

function state(marks: Set<string>, label: string): string {
  return marks.size === 0 ? '' : marks.has(label) ? ' is-mark' : ' is-dim';
}

// Which labels fit under an axis: the marked ones first, then both ends, then as many of the rest as have room
function fitted(labels: string[], marks: Set<string>, at: (i: number) => number, w: number): { i: number; x: number; anchor: 'start' | 'middle' | 'end' }[] {
  const taken: [number, number][] = [];
  const shown: { i: number; x: number; anchor: 'start' | 'middle' | 'end' }[] = [];
  const every = Math.max(1, Math.ceil(labels.length / Math.max(1, Math.floor(w / 84))));
  const order = [...labels.keys()].filter((i) => marks.has(labels[i])).concat([0, labels.length - 1], [...labels.keys()].filter((i) => i % every === 0));

  for (const i of order) {
    if (i < 0 || shown.some((s) => s.i === i)) continue;
    const width = labels[i].length * TICK + 8;
    const x = at(i);

    // Two marked neighbours stand back to back, so that both can be read
    const isMarked = marks.has(labels[i]);
    const hasNext = isMarked && i + 1 < labels.length && marks.has(labels[i + 1]) && at(i + 1) - x < width;
    const hasBefore = isMarked && i > 0 && marks.has(labels[i - 1]) && x - at(i - 1) < width;
    const anchor = hasNext && x - width > 0 ? 'end' : hasBefore && x + width < w ? 'start' : x - width / 2 < 0 ? 'start' : x + width / 2 > w ? 'end' : 'middle';
    const edge = anchor === 'start' ? Math.max(0, x - 4) : anchor === 'end' ? Math.min(w, x + 4) : x;
    const left = anchor === 'start' ? edge : anchor === 'end' ? edge - width : x - width / 2;
    if (taken.some(([a, b]) => left < b && a < left + width)) continue;
    taken.push([left, left + width]);
    shown.push({ i, x: edge, anchor });
  }

  return shown;
}

// The figure over each marked point. Two marks close together turn away from each other
function callouts(points: { x: number; y: number; text: string }[], w: number): ReactNode[] {
  const sorted = [...points].sort((a, b) => a.x - b.x);
  return sorted.map((point, n) => {
    const before = sorted[n - 1];
    const after = sorted[n + 1];
    const width = point.text.length * 7.2;
    let anchor: 'start' | 'middle' | 'end' = point.x - width / 2 < 2 ? 'start' : point.x + width / 2 > w - 2 ? 'end' : 'middle';
    if (after && after.x - point.x < width + 12 && point.x - width > 0) anchor = 'end';
    else if (before && point.x - before.x < width + 12 && point.x + width < w) anchor = 'start';
    const x = anchor === 'middle' ? point.x : anchor === 'end' ? Math.min(w, point.x + 5) : Math.max(0, point.x - 5);

    // Of two points close together, the lower one has its figure under it, clear of the line between them
    const near = [before, after].find((other) => other && Math.abs(other.x - point.x) < width + 12);
    const isUnder = near !== undefined && near.y < point.y;
    return (
      <text key={`${point.x}-${point.text}`} className="fp-call" x={x} y={isUnder ? point.y + 24 : Math.max(13, point.y - 10)} textAnchor={anchor}>
        {point.text}
      </text>
    );
  });
}

// A line across the chart at a named value, drawn while a sentence speaks of it
function levels(chart: Chart, marks: Set<string>, w: number, y: (v: number) => number): ReactNode[] {
  return (chart.levels ?? [])
    .filter((level) => marks.has(level.label))
    .map((level) => (
      <g key={level.label} className="fp-level">
        <line x1={0} x2={w} y1={y(level.value)} y2={y(level.value)} />
        <text x={w / 2} y={y(level.value) - 7} textAnchor="middle">{`${level.label} · ${level.text}`}</text>
      </g>
    ));
}

function Columns({ chart, marks, w, h }: Drawn) {
  const { values, texts } = chart.series[0];
  const numbers = values.filter((v): v is number => v !== null);
  const max = Math.max(0, ...numbers);
  const min = Math.min(0, ...numbers);
  const top = 30;
  const bottom = 24;
  const plot = Math.max(10, h - top - bottom);
  const y = (v: number) => top + plot * (1 - (v - min) / (max - min || 1));
  const step = w / values.length;
  const bar = Math.max(2, Math.min(step * 0.74, 72));
  const at = (i: number) => step * (i + 0.5);
  const called = values.flatMap((v, i) => (v !== null && marks.has(chart.labels[i]) ? [{ x: at(i), y: Math.min(y(v), y(0)), text: texts[i] }] : []));

  return (
    <svg width={w} height={h} role="img" aria-label={chart.title}>
      {values.map((v, i) =>
        v === null ? (
          <line key={chart.labels[i]} className="fp-gap" x1={at(i)} x2={at(i)} y1={y(0) - 14} y2={y(0)} />
        ) : (
          <rect
            key={chart.labels[i]}
            className={`fp-bar fp-rise${state(marks, chart.labels[i])}`}
            x={at(i) - bar / 2}
            y={Math.min(y(v), y(0))}
            width={bar}
            height={Math.max(1, Math.abs(y(v) - y(0)))}
            style={{ transformOrigin: `0 ${y(0)}px`, transitionDelay: `${Math.round((i / values.length) * 500)}ms, 0ms` }}
          />
        ),
      )}
      <line className="fp-base" x1={0} x2={w} y1={y(0)} y2={y(0)} />
      {levels(chart, marks, w, y)}
      {callouts(called, w)}
      {fitted(chart.labels, marks, at, w).map(({ i, x, anchor }) => (
        <text key={chart.labels[i]} className={`fp-tick${marks.has(chart.labels[i]) ? ' is-mark' : ''}`} x={x} y={h - 6} textAnchor={anchor}>
          {chart.labels[i]}
        </text>
      ))}
    </svg>
  );
}

function LineChart({ chart, marks, w, h }: Drawn) {
  const { values, texts } = chart.series[0];
  const numbers = values.filter((v): v is number => v !== null);
  const max = Math.max(0, ...numbers);
  const min = Math.min(0, ...numbers);
  const top = 30;
  const bottom = 24;
  const side = 6;
  const plot = Math.max(10, h - top - bottom);
  const y = (v: number) => top + plot * (1 - (v - min) / (max - min || 1));
  const at = (i: number) => side + ((w - side * 2) * i) / Math.max(1, values.length - 1);

  // A stretch without rows breaks the line: nothing is drawn across it
  const runs: number[][] = [];
  values.forEach((v, i) => {
    if (v === null) return;
    if (i > 0 && values[i - 1] !== null) runs[runs.length - 1].push(i);
    else runs.push([i]);
  });
  const path = runs.map((run) => run.map((i, n) => `${n === 0 ? 'M' : 'L'}${at(i).toFixed(1)} ${y(values[i]!).toFixed(1)}`).join(' ')).join(' ');
  const area = runs.map((run) => `M${at(run[0]).toFixed(1)} ${y(0)} ${run.map((i) => `L${at(i).toFixed(1)} ${y(values[i]!).toFixed(1)}`).join(' ')} L${at(run[run.length - 1]).toFixed(1)} ${y(0)} Z`).join(' ');
  const called = values.flatMap((v, i) => (v !== null && marks.has(chart.labels[i]) ? [{ x: at(i), y: y(v), text: texts[i] }] : []));

  return (
    <svg width={w} height={h} role="img" aria-label={chart.title}>
      <path className="fp-area" d={area} />
      <line className="fp-base" x1={0} x2={w} y1={y(0)} y2={y(0)} />
      <path className={`fp-line${marks.size > 0 ? ' is-dim' : ''}`} d={path} pathLength={1} />
      {values.map((v, i) =>
        v !== null && (runs.some((run) => run.length === 1 && run[0] === i) || marks.has(chart.labels[i])) ? (
          <circle key={chart.labels[i]} className={`fp-point${marks.has(chart.labels[i]) ? ' is-mark' : ''}`} cx={at(i)} cy={y(v)} r={marks.has(chart.labels[i]) ? 6 : 3} />
        ) : null,
      )}
      {levels(chart, marks, w, y)}
      {called.map((point) => (
        <line key={`drop-${point.x}`} className="fp-drop" x1={point.x} x2={point.x} y1={point.y + 8} y2={y(0)} />
      ))}
      {callouts(called, w)}
      {fitted(chart.labels, marks, at, w).map(({ i, x, anchor }) => (
        <text key={chart.labels[i]} className={`fp-tick${marks.has(chart.labels[i]) ? ' is-mark' : ''}`} x={x} y={h - 6} textAnchor={anchor}>
          {chart.labels[i]}
        </text>
      ))}
    </svg>
  );
}

function Bars({ chart, marks, w, h }: Drawn) {
  const isPair = chart.kind === 'pair';
  const first = chart.series[0];
  const second = isPair ? chart.series[1] : null;
  const isNarrow = w < 440;
  const least = isPair ? 34 : 26;

  // As many rows as the box has room for, so that the chart never runs over the sentences under it. The names that the sentence being read is about are kept
  const fit = chart.labels.length * least <= h ? chart.labels.length : Math.max(1, Math.floor((h - 20) / least));
  const kept = new Set(chart.labels.map((label, i) => (marks.has(label) ? i : -1)).filter((i) => i >= 0).slice(0, fit));
  for (let i = 0; i < chart.labels.length && kept.size < fit; i++) kept.add(i);
  const shown = [...kept].sort((x, y) => x - y);

  // A loss is drawn to the left of a zero line and a gain to the right of it, to one scale
  const all = shown.flatMap((i) => chart.series.map((s) => s.values[i])).filter((v): v is number => v !== null);
  const max = Math.max(0, ...all);
  const min = Math.min(0, ...all);
  const span = max - min || 1;
  const row = Math.max(least, Math.min(isPair ? 62 : 52, (h - (shown.length < chart.labels.length ? 20 : 0)) / shown.length));
  const names = isNarrow ? 0 : Math.min(w * 0.3, Math.max(...shown.map((i) => chart.labels[i].length)) * 7.4 + 14);
  const texts = Math.max(...chart.series.flatMap((s) => shown.map((i) => s.texts[i])).map((t) => t.length)) * 7.4 + 12;
  const from = names + (min < 0 ? texts : 0);
  const room = Math.max(20, w - from - texts);
  const x = (v: number) => from + (room * (v - min)) / span;
  const thick = isPair ? Math.min(13, (row - (isNarrow ? 22 : 12)) / 2) : Math.min(24, row - (isNarrow ? 22 : 12));
  const lift = isNarrow ? 16 : 0;
  const height = row * shown.length;

  const bar = (value: number, y: number, kind: string, soft: string, text: string, delay: string) => (
    <>
      <rect className={`fp-bar fp-grow${kind}`} x={Math.min(x(0), x(value))} y={y} width={Math.max(1, Math.abs(x(value) - x(0)))} height={thick} style={{ transformOrigin: `${x(0)}px 0`, transitionDelay: delay }} />
      <text className={`fp-value${soft}`} x={value < 0 ? x(value) - 7 : x(value) + 7} y={y + thick / 2 + 4} textAnchor={value < 0 ? 'end' : 'start'}>
        {text}
      </text>
    </>
  );

  return (
    <>
      <svg width={w} height={height} role="img" aria-label={chart.title}>
        {shown.map((i, n) => {
          const label = chart.labels[i];
          const y = row * n + lift + (row - lift - thick * (isPair ? 2 : 1) - (isPair ? 3 : 0)) / 2;
          const delay = `${n * 60}ms, 0ms`;
          return (
            <g key={label}>
              <text className={`fp-name${state(marks, label)}`} x={isNarrow ? 0 : names - 12} y={isNarrow ? row * n + 12 : row * n + row / 2 + 4} textAnchor={isNarrow ? 'start' : 'end'}>
                {label}
              </text>
              {bar(first.values[i] ?? 0, y, isPair ? ' is-plan' : state(marks, label), isPair ? ' is-soft' : state(marks, label), first.texts[i], delay)}
              {second && bar(second.values[i] ?? 0, y + thick + 3, ` is-real${state(marks, label)}`, state(marks, label), second.texts[i], delay)}
            </g>
          );
        })}
        <line className="fp-base" x1={x(0)} x2={x(0)} y1={0} y2={height} />
        {(chart.levels ?? [])
          .filter((level) => marks.has(level.label))
          .map((level) => (
            <g key={level.label} className="fp-level">
              <line x1={x(level.value)} x2={x(level.value)} y1={0} y2={height} />
              <text x={x(level.value) + 6} y={height - 4}>{`${level.label} · ${level.text}`}</text>
            </g>
          ))}
      </svg>
      {shown.length < chart.labels.length && <div className="fp-chart-note">{`${shown.length} of ${chart.labels.length} fit on this screen.`}</div>}
    </>
  );
}

// Two columns set against each other: each square is darker the more rows fall in it. The page is never sent a row's two numbers
function Squares({ chart, w, h }: Drawn) {
  const grid = chart.grid;
  if (!grid) return null;
  const left = 10;
  const top = 44;
  const bottom = 40;
  const wide = (w - left * 2) / grid.columns;
  const high = Math.max(2, (h - top - bottom) / grid.rows);
  const most = Math.max(1, ...grid.cells.map((cell) => cell[2]));

  return (
    <svg width={w} height={h} role="img" aria-label={chart.title}>
      <line className="fp-base" x1={0} x2={w} y1={h - bottom + 8} y2={h - bottom + 8} />
      {grid.cells.map(([column, row, count], i) => (
        <rect
          key={`${column}-${row}`}
          className="fp-cell"
          x={left + column * wide + 0.5}
          y={top + (grid.rows - 1 - row) * high + 0.5}
          width={Math.max(1, wide - 1)}
          height={Math.max(1, high - 1)}
          style={{ ['--fp-fill' as string]: (0.16 + 0.84 * (count / most)).toFixed(2), transitionDelay: `${(i % 40) * 14}ms` }}
        />
      ))}
      <text className="fp-tick" x={0} y={14}>
        {`↑ ${chart.yName}, ${plain(grid.yFrom)} to ${plain(grid.yTo)}`}
      </text>
      <text className="fp-tick" x={left} y={h - bottom + 24}>
        {plain(grid.xFrom)}
      </text>
      <text className="fp-tick" x={w - left} y={h - bottom + 24} textAnchor="end">
        {plain(grid.xTo)}
      </text>
      <text className="fp-tick" x={w / 2} y={h - 4} textAnchor="middle">
        {`${chart.xName} →`}
      </text>
    </svg>
  );
}

export function ChartView({ chart, marks, drawn }: ChartProps) {
  const [boxRef, w, h] = useSize();
  const props: Drawn = { chart, marks: new Set(marks), w, h };

  return (
    <figure className="fp-chart" data-drawn={drawn || undefined} data-kind={chart.kind}>
      <figcaption className="fp-label">{chart.title}</figcaption>
      {chart.kind === 'pair' && (
        <div className="fp-legend">
          <span className="fp-key is-plan" />
          {chart.series[0].name}
          <span className="fp-key" />
          {chart.series[1].name}
        </div>
      )}
      <div className="fp-chart-box" ref={boxRef}>
        {w > 0 && h > 0 && (
          <>
            {chart.kind === 'columns' && <Columns {...props} />}
            {chart.kind === 'line' && <LineChart {...props} />}
            {(chart.kind === 'bars' || chart.kind === 'pair') && <Bars {...props} />}
            {chart.kind === 'grid' && <Squares {...props} />}
          </>
        )}
      </div>
      {chart.note && <div className="fp-chart-note">{chart.note}</div>}
    </figure>
  );
}
