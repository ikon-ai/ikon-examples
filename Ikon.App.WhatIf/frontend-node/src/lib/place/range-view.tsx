import { memo, useMemo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { amount, readMoney } from './money';

const WIDE = 320;
const COLUMNS = 54;
const SIDES = ['now', 'then'];
const DOT = WIDE / COLUMNS;

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** Piles up one dot for each season where its result is. */
function pile(results: number[], least: number, most: number): { x: number; y: number }[] {
  const heights = new Array<number>(COLUMNS).fill(0);
  return results.map((r) => {
    const at = Math.min(COLUMNS - 1, Math.max(0, Math.floor(((r - least) / (most - least)) * COLUMNS)));
    return { x: at, y: heights[at]++ };
  });
}

/** Many seasons, one dot each, with a line where nothing is left. */
const RangeView = memo(function RangeView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const [nowJson, thenJson, moneyJson] = [text(props['now']), text(props['then']), text(props['money'])];
  const now = useMemo(() => JSON.parse(nowJson || '[]') as number[], [nowJson]);
  const then = useMemo(() => JSON.parse(thenJson || '[]') as number[], [thenJson]);
  const money = useMemo(() => readMoney(moneyJson), [moneyJson]);
  if (now.length === 0) return null;
  const all = [...now, ...then];
  const [least, most] = [Math.min(0, ...all), Math.max(1, ...all)];
  const rows = [now, ...(then.length > 0 ? [then] : [])].map((r) => pile(r, least, most));
  const tallest = Math.max(...rows.flat().map((d) => d.y + 1));
  const step = Math.min(DOT, 74 / tallest);
  const high = tallest * step + 6;
  const zero = ((0 - least) / (most - least)) * WIDE;
  return (
    <figure className={`range ${className ?? ''}`} role="img" aria-label={text(props['content'])}>
      {rows.map((dots, side) => (
        <svg key={SIDES[side]} viewBox={`0 0 ${WIDE} ${high}`} data-side={side}>
          <path d={dots.map((d) => `M${(d.x + 0.5) * DOT} ${high - 2 - (d.y + 0.5) * step}h0`).join('')} strokeWidth={Math.min(DOT, step) * 0.82} strokeLinecap="round" />
          <line x1={zero} x2={zero} y1={0} y2={high} />
        </svg>
      ))}
      <figcaption>
        <span>{amount(least, money)}</span>
        <span>{amount(most, money)}</span>
      </figcaption>
    </figure>
  );
});

export function createRangeResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'whatif-range' ? RangeView : undefined);
}
