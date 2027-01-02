import { memo, useEffect, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Floor, type FloorData } from './floor';
import './sawdust.css';

// The workshop floor (FloorNode.cs), as the server says it is.
const FloorView = memo(function FloorView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const floorRef = useRef<Floor | null>(null);
  const json = node?.props['floor'] as string | undefined;

  useEffect(() => {
    const host = hostRef.current!;
    try {
      floorRef.current = new Floor(host);
    } catch (error) {
      console.error('The floor did not open', error);
      host.dataset.failed = 'true';
    }
    return () => {
      floorRef.current?.close();
      floorRef.current = null;
    };
  }, []);

  useEffect(() => {
    if (json) floorRef.current?.show(JSON.parse(json) as FloorData);
  }, [json]);

  return (
    <div ref={hostRef} className="sawdust-floor" role="img" aria-label={node?.props['content'] as string | undefined}>
      <p>This browser can't draw the floor in 3D</p>
    </div>
  );
});

export function createFloorResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'sawdust-floor' ? FloorView : undefined);
}
