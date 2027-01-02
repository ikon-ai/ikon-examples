import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { Network } from './city';
import type { Answer } from './field';
import { Stage } from './stage';

// The map (ReachNodes.cs): how far a person gets, and every vehicle that takes them there.
const ReachMap = memo(function ReachMap({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const [stage, setStage] = useState<Stage | null>(null);
  const [failed, setFailed] = useState(false);

  const answerJson = node?.props['answer'] as string | undefined;
  const networkJson = node?.props['network'] as string | undefined;
  const answer = useMemo(() => (answerJson ? (JSON.parse(answerJson) as Answer) : null), [answerJson]);
  const network = useMemo(() => (networkJson ? (JSON.parse(networkJson) as Network) : null), [networkJson]);

  const placeRef = useRef<(lat: number, lon: number, done: boolean) => void>(() => {});
  placeRef.current = (lat, lon, done) => context.dispatchAction?.(node?.props['placeId'] as string, { lat, lon, done });

  useEffect(() => {
    let opened: Stage | null = null;
    let gone = false;
    Stage.open(hostRef.current!, (lat, lon, done) => placeRef.current(lat, lon, done))
      .then((s) => {
        if (gone) return s.close();
        opened = s;
        setStage(s);
      })
      .catch((error: unknown) => {
        console.error('The map did not open', error);
        if (!gone) setFailed(true);
      });
    return () => {
      gone = true;
      opened?.close();
    };
  }, []);

  useEffect(() => {
    if (stage && network) stage.change(network);
  }, [stage, network]);

  useEffect(() => {
    if (stage && answer) stage.show(answer);
  }, [stage, answer]);

  return (
    <div className={className} style={{ position: 'absolute', inset: 0 }}>
      <div ref={hostRef} style={{ position: 'absolute', inset: 0 }} />
      {!stage && <p style={{ position: 'absolute', inset: 0, display: 'grid', placeItems: 'center', margin: 0 }}>{failed ? 'The map did not load. Reload the page.' : 'Reading the timetable'}</p>}
    </div>
  );
});

export function createReachResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'reach-map' ? ReachMap : undefined);
}
