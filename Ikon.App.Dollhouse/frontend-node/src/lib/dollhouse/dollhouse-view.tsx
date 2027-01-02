import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { HouseData } from './house';
import { Stage, type StageEvents } from './stage';

// The house (DollhouseNodes.cs): open at the front, furnished, with one room or all of it in view.
const DollhouseView = memo(function DollhouseView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const [stage, setStage] = useState<Stage | null>(null);
  const [failed, setFailed] = useState(false);

  const houseJson = node?.props['house'] as string | undefined;
  const house = useMemo(() => (houseJson ? (JSON.parse(houseJson) as HouseData) : null), [houseJson]);
  const room = typeof node?.props['room'] === 'number' ? node.props['room'] : null;
  const chosen = typeof node?.props['chosen'] === 'string' ? node.props['chosen'] : null;
  const editable = node?.props['editable'] === true;
  const moves = Number(node?.props['moves'] ?? 0);
  const shoot = Number(node?.props['shoot'] ?? 0);
  const shotRef = useRef(shoot);

  const eventsRef = useRef<StageEvents>({ move: () => {}, choose: () => {} });
  eventsRef.current = {
    move: (id, x, y) => context.dispatchAction?.(node?.props['moveId'] as string, { id, x, y }),
    choose: (id, inRoom) => context.dispatchAction?.(node?.props['chooseId'] as string, { id, room: inRoom }),
  };
  const sendViewRef = useRef<(image: string) => void>(() => {});
  sendViewRef.current = (image) => context.dispatchAction?.(node?.props['viewId'] as string, { image });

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
        console.error('The house did not open', error);
        if (!gone) setFailed(true);
      });
    return () => {
      gone = true;
      opened?.close();
    };
  }, []);

  useEffect(() => {
    if (stage && house) stage.show(house);
  }, [stage, house]);

  // The house stays the same when a piece is put back where it was, so the house alone doesn't tell of it
  useEffect(() => {
    stage?.release();
  }, [stage, moves]);

  useEffect(() => {
    stage?.set({ room, chosen, editable });
  }, [stage, room, chosen, editable]);

  useEffect(() => {
    if (!stage || shoot === shotRef.current) return;
    shotRef.current = shoot;
    sendViewRef.current(stage.shoot());
  }, [stage, shoot]);

  return (
    <div ref={hostRef} className={className} style={{ position: 'absolute', inset: 0, overflow: 'hidden', touchAction: 'none' }}>
      {failed && <p style={{ position: 'absolute', inset: 0, display: 'grid', placeItems: 'center', margin: 0 }}>This browser can't show 3D.</p>}
    </div>
  );
});

export function createDollhouseResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'dollhouse-view' ? DollhouseView : undefined);
}
