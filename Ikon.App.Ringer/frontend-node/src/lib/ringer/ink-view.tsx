import { memo, useMemo } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { lengthOf, pathOf, readInk } from './ink';

/** A drawing. It can draw itself, and then every drawing takes the same time, whoever drew it. */
export const InkView = memo(function InkView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const json = node?.props['ink'];
  const label = String(node?.props['label'] ?? '');
  const ms = Number(node?.props['ms'] ?? 0);
  const isBold = node?.props['bold'] === true;
  const strokes = useMemo(() => {
    const ink = readInk(json);
    const lengths = ink.map((stroke) => lengthOf(stroke) + 40);
    const all = lengths.reduce((sum, length) => sum + length, 0);
    let before = 0;
    return ink.map((stroke, i) => {
      const from = before / all;
      before += lengths[i];
      return { path: pathOf(stroke), from, part: lengths[i] / all };
    });
  }, [json]);
  return (
    <svg className={`ringer-ink ${isBold ? 'ringer-bold' : ''} ${className ?? ''}`} viewBox="0 0 1000 1000" role={label ? 'img' : undefined} aria-label={label || undefined} aria-hidden={label ? undefined : true}>
      {strokes.map((stroke) => (
        <path key={`${stroke.from}`} d={stroke.path} pathLength={1} className={ms > 0 ? 'ringer-drawn' : undefined} style={ms > 0 ? { animationDelay: `${stroke.from * ms}ms`, animationDuration: `${Math.max(60, stroke.part * ms)}ms` } : undefined} />
      ))}
    </svg>
  );
});
