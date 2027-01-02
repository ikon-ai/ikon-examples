import { memo, useId, useLayoutEffect, useMemo, useRef } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Figure } from './figure';
import { BUILDS, type Look } from './look';

/** A suspect's head alone, standing still, for the board. */
export const FaceView = memo(function FaceView({ nodeId, context, className }: UiComponentRendererProps) {
  const json = useUiNode(context.store, nodeId)?.props['look'];
  const look = useMemo(() => (typeof json === 'string' ? (JSON.parse(json) as Look) : null), [json]);
  const ref = useRef<SVGSVGElement>(null);
  const id = useId();

  useLayoutEffect(() => {
    if (!ref.current || !look) return;
    const b = BUILDS[look.body];
    const set = (part: string, name: string, value: string) => ref.current?.querySelectorAll(`[data-part="${part}"]`).forEach((e) => e.setAttribute(name, value));
    const gap = b.rx * 0.43;
    set('brow-left', 'transform', `translate(${b.headX - gap} ${b.headY - 19})`);
    set('brow-right', 'transform', `translate(${b.headX + gap} ${b.headY - 19})`);
    set('mouth', 'd', `M${b.headX - 11} ${b.headY + b.ry * 0.58}q11 4 22 0`);
  }, [look]);

  if (!look) return null;
  const b = BUILDS[look.body];
  const half = b.ry + 28;
  return (
    <svg ref={ref} className={`alibi-face ${className ?? ''}`} viewBox={`${b.headX - half} ${b.headY - half - 8} ${2 * half} ${2 * half}`} aria-hidden="true">
      <Figure look={look} build={b} id={id} />
    </svg>
  );
});
