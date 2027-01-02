import './dryrun.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { palette } from './palette';

const text = (v: unknown) => (typeof v === 'string' ? v : '');
const num = (v: unknown, fallback = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : fallback);

interface Bar {
  isYou: boolean;
  start: number;
  end: number;
  isCut: boolean;
  index: number;
}

interface Point {
  ms: number;
  patience: number;
  trust: number;
}

function clock(ms: number): string {
  const s = Math.max(0, Math.round(ms / 1000));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}

/** A rehearsal along its time. It draws what the server counted and decides nothing. */
const TimelineView = memo(function TimelineView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const boxRef = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);

  const props = node?.props ?? {};
  const endMs = Math.max(1, num(props.endMs, 1));
  const linesText = text(props.lines);
  const courseText = text(props.course);
  const pinsText = text(props.pins);
  const most = Math.max(1, num(props.most, 8));
  const name = text(props.name);
  const me = text(props.me) || 'You';
  const content = text(props.content);

  const bars = useMemo<Bar[]>(
    () =>
      linesText
        .split('\n')
        .filter(Boolean)
        .map((line) => {
          const [who, start, end, cut, index] = line.split('|');
          return { isYou: who === 'y', start: Number(start), end: Number(end), isCut: cut === '1', index: Number(index) };
        }),
    [linesText]
  );
  const course = useMemo<Point[]>(
    () =>
      courseText
        .split('\n')
        .filter(Boolean)
        .map((line) => {
          const [ms, patience, trust] = line.split('|');
          return { ms: Number(ms), patience: Number(patience), trust: Number(trust) };
        }),
    [courseText]
  );
  const pins = useMemo(() => pinsText.split(' ').filter(Boolean).map(Number), [pinsText]);

  useEffect(() => {
    const box = boxRef.current;
    if (!box) return;
    const observer = new ResizeObserver(() => setWidth(box.clientWidth));
    observer.observe(box);
    return () => observer.disconnect();
  }, []);

  const left = 64;
  const right = Math.max(left + 40, width - 8);
  const x = (ms: number) => left + ((right - left) * Math.min(endMs, Math.max(0, ms))) / endMs;
  const lane = { them: 26, you: 52, height: 18 };
  const chart = { top: 104, bottom: 196 };
  const y = (value: number) => chart.bottom - ((chart.bottom - chart.top) * value) / most;

  // Patience and trust change with what the person says, and hold until they speak again
  const steps = (pick: (p: Point) => number) => course.map((p, i) => `${i === 0 ? 'M' : 'L'}${x(p.ms).toFixed(1)},${y(pick(p)).toFixed(1)} H${x(i + 1 < course.length ? course[i + 1].ms : endMs).toFixed(1)}`).join(' ');

  return (
    <div className="dryrun-timeline" ref={boxRef} role="img" aria-label={content}>
      {width > 0 && (
        <svg aria-hidden="true">
          <text x={0} y={lane.them + 13}>
            {name}
          </text>
          <text x={0} y={lane.you + 13}>
            {me}
          </text>
          <line x1={left} x2={right} y1={lane.them + lane.height + 4} y2={lane.them + lane.height + 4} stroke={palette.edge} />
          {bars.map((bar) => {
            const top = bar.isYou ? lane.you : lane.them;
            const colour = bar.isYou ? palette.you : palette.them;
            const w = Math.max(3, x(bar.end) - x(bar.start));
            const pin = pins.indexOf(bar.index);
            return (
              <g key={bar.index}>
                <rect x={x(bar.start)} y={top} width={w} height={lane.height} rx={3} fill={colour} opacity={bar.isCut ? 0.55 : 1} />
                {bar.isCut && <path d={`M${x(bar.end) + 2},${top - 3} v${lane.height + 6}`} stroke={palette.ink} strokeWidth={2} strokeDasharray="2 2" />}
                {pin >= 0 && (
                  <g>
                    <circle cx={x(bar.start) + Math.min(w / 2, 9)} cy={bar.isYou ? lane.you + lane.height + 13 : lane.them - 12} r={8} fill={palette.ink} />
                    <text x={x(bar.start) + Math.min(w / 2, 9)} y={(bar.isYou ? lane.you + lane.height + 13 : lane.them - 12) + 3.5} textAnchor="middle" style={{ fill: palette.paper, fontWeight: 600, letterSpacing: 0 }}>
                      {pin + 1}
                    </text>
                  </g>
                )}
              </g>
            );
          })}
          <line x1={left} x2={right} y1={chart.bottom} y2={chart.bottom} stroke={palette.edge} />
          <line x1={left} x2={right} y1={chart.top} y2={chart.top} stroke={palette.edge} strokeDasharray="2 4" />
          <text x={0} y={chart.top + 4}>
            High
          </text>
          <text x={0} y={chart.bottom}>
            Gone
          </text>
          <path d={steps((p) => p.trust)} fill="none" stroke={palette.them} strokeWidth={2} strokeDasharray="5 4" />
          <path d={steps((p) => p.patience)} fill="none" stroke={palette.ink} strokeWidth={2.5} />
          <text x={left} y={chart.bottom + 18}>
            0:00
          </text>
          <text x={right} y={chart.bottom + 18} textAnchor="end">
            {clock(endMs)}
          </text>
        </svg>
      )}
      {/* The legend is text under the picture, so it wraps on a narrow screen and never runs over the times */}
      <div className="dryrun-legend">
        <span>
          <svg width="18" height="6" aria-hidden="true">
            <line x1={0} x2={18} y1={3} y2={3} stroke={palette.ink} strokeWidth={2.5} />
          </svg>
          {name}&apos;s patience
        </span>
        <span>
          <svg width="18" height="6" aria-hidden="true">
            <line x1={0} x2={18} y1={3} y2={3} stroke={palette.them} strokeWidth={2} strokeDasharray="5 4" />
          </svg>
          {name}&apos;s trust
        </span>
      </div>
    </div>
  );
});

export function createTimelineResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'dryrun-timeline' ? TimelineView : undefined);
}
