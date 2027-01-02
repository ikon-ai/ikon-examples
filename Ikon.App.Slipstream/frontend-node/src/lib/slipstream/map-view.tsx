import { memo, useMemo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

/** A smooth closed line through points, as an SVG path, and the square it fits in. The map has x to the left, as the driver sees it. */
export function outlineOf(points: number[], margin: number) {
  const xs = points.filter((_, i) => i % 2 === 0).map((x) => -x);
  const zs = points.filter((_, i) => i % 2 === 1).map((z) => -z);
  const n = xs.length;
  const p = (i: number) => [xs[(i + n) % n], zs[(i + n) % n]];
  const path = xs.map((_, i) => {
    const [a, b, c, d] = [p(i - 1), p(i), p(i + 1), p(i + 2)];
    const near = (k: number) => `${(b[k] + (c[k] - a[k]) / 6).toFixed(0)}`;
    const far = (k: number) => `${(c[k] - (d[k] - b[k]) / 6).toFixed(0)}`;
    return `C${near(0)} ${near(1)} ${far(0)} ${far(1)} ${c[0].toFixed(0)} ${c[1].toFixed(0)}`;
  });
  const [left, top] = [Math.min(...xs) - margin, Math.min(...zs) - margin];
  return { path: `M${xs[0].toFixed(0)} ${zs[0].toFixed(0)}${path.join('')}Z`, box: `${left} ${top} ${Math.max(...xs) + margin - left} ${Math.max(...zs) + margin - top}` };
}

const MapView = memo(function MapView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const points = props.points as number[] | undefined;
  const { path, box } = useMemo(() => outlineOf(points ?? [0, 0, 1, 1], 60), [points]);
  return (
    <svg className="slip-map" viewBox={box} aria-hidden="true" style={{ background: `linear-gradient(${String(props.sky)}, ${String(props.ground)} 45%)` }}>
      <path d={path} fill="none" stroke={String(props.line)} strokeWidth="46" strokeLinejoin="round" />
      <path d={path} fill="none" stroke={String(props.road)} strokeWidth="30" strokeLinejoin="round" />
    </svg>
  );
});

export function createMapResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'slipstream-map' ? MapView : undefined);
}
