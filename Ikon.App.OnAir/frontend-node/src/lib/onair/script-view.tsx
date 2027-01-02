import './onair.css';

import { memo, useEffect, useMemo, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

const text = (v: unknown) => (typeof v === 'string' ? v : '');

/** The document as a sheet of paper. The passage that is being discussed is lit and kept in view. It decides nothing: everything comes from the server as properties. */
const ScriptView = memo(function ScriptView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const boxRef = useRef<HTMLDivElement>(null);
  const props = node?.props ?? {};
  const title = text(props.title);
  const site = text(props.site);
  const passagesText = text(props.passages);
  const lit = Number(props.lit ?? 0);
  const inSegmentText = text(props.inSegment);
  const cut = props.cut === true;
  const passages = useMemo(() => passagesText.split('\n').filter((line) => line.length > 0).map((line, i) => ({ number: i + 1, words: line })), [passagesText]);
  const inSegment = useMemo(() => new Set(inSegmentText.split(' ').filter(Boolean).map(Number)), [inSegmentText]);

  useEffect(() => {
    const box = boxRef.current;
    const target = box?.querySelector<HTMLElement>(`[data-n="${lit}"]`);
    if (!box || !target) return;
    // Only the sheet scrolls, never the page around it
    const top = target.offsetTop - Math.max(12, (box.clientHeight - target.offsetHeight) / 2);
    box.scrollTo({ top: Math.max(0, top), behavior: 'smooth' });
  }, [lit, passagesText]);

  return (
    <div className="onair-script" ref={boxRef} role="region" aria-label="The document" tabIndex={0}>
      <h2 className="onair-script-title">
        {title}
        {site ? <span className="onair-script-site">{site}</span> : null}
      </h2>
      <ol className="onair-script-sheet">
        {passages.map((passage) => (
          <li key={passage.number} className="onair-script-passage" data-n={passage.number} data-lit={lit === passage.number} data-in={inSegment.has(passage.number)} aria-current={lit === passage.number ? 'true' : undefined}>
            <span aria-hidden="true">{passage.number}</span>
            <span>{passage.words}</span>
          </li>
        ))}
      </ol>
      {cut ? <p className="onair-script-cut">The document was longer. The hosts read this far.</p> : null}
    </div>
  );
});

export function createScriptResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'onair-script' ? ScriptView : undefined);
}
