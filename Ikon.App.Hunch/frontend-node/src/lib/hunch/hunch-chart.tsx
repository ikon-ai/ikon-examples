import { memo, useMemo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Bars, Columns } from './bars';
import { Dots } from './dots';
import { Line } from './line';
import './hunch.css';

export interface Series {
  name: string;
  values: (number | null)[];
  texts: string[];
}

// One answer ready to draw (Charts.Draw in Data/Chart.cs)
export interface Drawing {
  kind: 'bars' | 'columns' | 'line' | 'dots' | 'map' | 'table';
  labels: string[];
  series: Series[];
  dots: number[][];
  cells: string[][];
  heads: string[];
  picked: string | null;
}

export interface ChartProps {
  drawing: Drawing;
  title: string;
  unit: string;
  onPress?: (label: string) => void;
}

const HunchChart = memo(function HunchChart({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const json = node?.props['drawing'] as string | undefined;
  const drawing = useMemo(() => (json ? (JSON.parse(json) as Drawing) : null), [json]);
  if (!node || !drawing) return null;

  const pressId = node.props['pressId'] as string | null | undefined;
  const props: ChartProps = {
    drawing,
    title: node.props['title'] as string,
    unit: node.props['unit'] as string,
    onPress: pressId ? (label) => void context.dispatchAction?.(pressId, { label }) : undefined,
  };

  return (
    <div className={`hunch ${className ?? ''}`} role="group" aria-label={props.title}>
      {drawing.kind === 'bars' && <Bars {...props} />}
      {drawing.kind === 'columns' && <Columns {...props} />}
      {drawing.kind === 'line' && <Line {...props} />}
      {(drawing.kind === 'dots' || drawing.kind === 'map') && <Dots {...props} />}
      {drawing.kind === 'table' && <Table {...props} />}
    </div>
  );
});

function Table({ drawing }: ChartProps) {
  return (
    <div className="hunch-table">
      <table>
        <thead>
          <tr>
            {drawing.heads.map((head) => (
              <th key={head}>{head}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {drawing.cells.map((row) => (
            <tr key={row.join('|')}>
              {drawing.heads.map((head, i) => (
                <td key={head} data-number={/^-?[\d,.]+$/.test(row[i]) || undefined}>
                  {row[i]}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function createHunchResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'hunch-chart' ? HunchChart : undefined);
}
