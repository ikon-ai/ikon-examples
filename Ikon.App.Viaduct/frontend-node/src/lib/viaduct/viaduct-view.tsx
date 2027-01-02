import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Stage, type StageEvents } from './stage';
import type { LineData } from './line';

// The picture the app is about (ViaductNodes.cs): the real place, the line on it, and the handles that bend it.
const ViaductView = memo(function ViaductView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const [stage, setStage] = useState<Stage | null>(null);
  const [failed, setFailed] = useState(false);

  const lineJson = node?.props['line'] as string | undefined;
  const line = useMemo(() => (lineJson ? (JSON.parse(lineJson) as LineData) : null), [lineJson]);
  const editable = node?.props['editable'] === true;
  const riding = node?.props['riding'] === true;
  const chosen = typeof node?.props['chosen'] === 'number' ? node.props['chosen'] : -1;
  const look = node?.props['look'] as string | undefined;

  const eventsRef = useRef<StageEvents>({ bend: () => {}, choose: () => {} });
  eventsRef.current = {
    bend: (bends, done) => context.dispatchAction?.(node?.props['bendId'] as string, { bends, done }),
    choose: (index) => context.dispatchAction?.(node?.props['chooseId'] as string, { index }),
  };

  useEffect(() => {
    let opened: Stage | null = null;
    let gone = false;
    Stage.open(hostRef.current!, eventsRef)
      .then((s) => {
        if (gone) return s.close();
        opened = s;
        setStage(s);
      })
      .catch((error: unknown) => {
        console.error('The view did not open', error);
        if (!gone) setFailed(true);
      });
    return () => {
      gone = true;
      opened?.close();
    };
  }, []);

  useEffect(() => {
    if (stage && line) stage.show(line);
  }, [stage, line]);

  useEffect(() => {
    stage?.set({ editable, riding, chosen });
  }, [stage, editable, riding, chosen]);

  useEffect(() => {
    if (!stage || !look) return;
    const [x, y] = look.split(',').map(Number);
    stage.lookAt(x, y);
  }, [stage, look]);

  return (
    <div ref={hostRef} className={className} style={{ position: 'absolute', inset: 0, overflow: 'hidden', touchAction: 'none' }}>
      {!stage && <p style={{ position: 'absolute', inset: 0, display: 'grid', placeItems: 'center', margin: 0 }}>{failed ? 'The city did not load. Reload the page.' : 'Building the city'}</p>}
    </div>
  );
});

export function createViaductResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'viaduct-view' ? ViaductView : undefined);
}
