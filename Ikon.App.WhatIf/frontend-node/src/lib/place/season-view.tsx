import { type KeyboardEvent, memo, type PointerEvent, useCallback, useMemo, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { amount, readMoney } from './money';

/** Every day of the season. What came into the till is in the currency's smallest unit. */
interface Days {
  from: string;
  now: number[];
  then?: number[];
  rain: string;
  thenRain?: string;
}

const HIGH = 46;
const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** The days as bars, with a mark for rain. A press goes to that day. */
const SeasonView = memo(function SeasonView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const json = text(props['days']);
  const days = useMemo(() => JSON.parse(json || 'null') as Days | null, [json]);
  const moneyJson = text(props['money']);
  const money = useMemo(() => readMoney(moneyJson), [moneyJson]);
  const day = Number(props['day'] ?? 0);
  const onDayId = text(props['onDayId']);
  const count = days?.now.length ?? 0;
  const askedRef = useRef(-1);

  const dateOf = useCallback((i: number) => new Date(Date.parse(`${days?.from ?? '2027-01-01'}T00:00:00Z`) + i * 86400000), [days]);
  const months = useMemo(() => {
    const starts: { at: number; name: string }[] = [];
    for (let i = 0; i < count; i++) if (i === 0 || dateOf(i).getUTCDate() === 1) starts.push({ at: i, name: dateOf(i).toLocaleDateString('en-GB', { month: 'short', timeZone: 'UTC' }) });
    return starts;
  }, [count, dateOf]);

  const go = useCallback(
    (to: number) => {
      const next = Math.min(count - 1, Math.max(0, to));
      if (next === askedRef.current) return;
      askedRef.current = next;
      context.dispatchAction(onDayId, next);
    },
    [context, count, onDayId],
  );

  if (!days || count === 0) return null;
  const point = (e: PointerEvent<SVGSVGElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    go(Math.floor(((e.clientX - box.left) / box.width) * count));
  };
  const press = (e: KeyboardEvent) => {
    const by = { ArrowRight: 1, ArrowLeft: -1, PageDown: 7, PageUp: -7, Home: -count, End: count }[e.key];
    if (by === undefined) return;
    e.preventDefault();
    askedRef.current = -1;
    go(day + by);
  };
  const most = Math.max(1, ...days.now, ...(days.then ?? []));
  const [wide, half] = days.then ? [0.4, 0.5] : [0.8, 0];
  const bar = (tills: number[], i: number, shift: number) => {
    const high = ((tills[i] ?? 0) / most) * (HIGH - 7);
    return high > 0 ? `M${i + 0.1 + shift} ${HIGH}v${-high}h${wide}v${high}z` : '';
  };
  const bars = (tills: number[], shift: number) => tills.map((_, i) => bar(tills, i, shift)).join('');
  const wet = (rain: string, shift: number, width: number) => [...rain].map((r, i) => (r === '1' ? `M${i + 0.1 + shift} 0h${width}v3.5h${-width}z` : '')).join('');
  const words = `${dateOf(day).toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'UTC' })}, ${amount(days.now[day] ?? 0, money)}${days.rain[day] === '1' ? ', rain or snow' : ''}`;
  return (
    <div className={`season ${className ?? ''}`} role="slider" tabIndex={0} aria-label="Day" aria-valuemin={1} aria-valuemax={count} aria-valuenow={day + 1} aria-valuetext={words} onKeyDown={press}>
      <svg
        viewBox={`0 0 ${count} ${HIGH}`}
        preserveAspectRatio="none"
        onPointerDown={(e) => {
          askedRef.current = -1;
          e.currentTarget.setPointerCapture(e.pointerId);
          point(e);
        }}
        onPointerMove={(e) => e.buttons > 0 && point(e)}
      >
        <rect className="season-here" x={day - 0.1} y={0} width={1.2} height={HIGH} />
        <path className="season-rain" d={days.thenRain ? wet(days.rain, 0, 0.4) + wet(days.thenRain, 0.5, 0.4) : wet(days.rain, 0, 0.8)} />
        <path className="season-now" d={bars(days.now, 0)} />
        <path className="season-now" data-here d={bar(days.now, day, 0)} />
        {days.then && <path className="season-then" d={bars(days.then, half)} />}
        {days.then && <path className="season-then" data-here d={bar(days.then, day, half)} />}
      </svg>
      <div className="season-months" aria-hidden>
        {months.map((m) => (
          <span key={m.at} style={{ left: `${(m.at / count) * 100}%` }}>
            {m.name}
          </span>
        ))}
      </div>
    </div>
  );
});

export function createSeasonResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'whatif-season' ? SeasonView : undefined);
}
