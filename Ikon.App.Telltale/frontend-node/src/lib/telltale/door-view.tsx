import './telltale.css';

import { memo, useEffect, useMemo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

const text = (v: unknown) => (typeof v === 'string' ? v : '');

// A plant's id as the server makes it. Anything else is not put into an address
const isRoom = (room: string) => /^[a-z0-9]{8,40}$/i.test(room);

/**
 * A link to a plant, built from the address this page is at, so a visitor stays on the site they came by.
 * With `auto` the page goes there at once and in place of this address: "Back" then leads past it and not into it again.
 * The link stays on the page for a browser that does not go.
 */
const DoorView = memo(function DoorView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const room = text(props.room);
  const label = text(props.label);
  const auto = props.auto === true;

  const href = useMemo(() => {
    const address = new URL(window.location.href);
    address.hash = '';
    if (room && isRoom(room)) {
      address.searchParams.set('room', room);
    } else {
      address.searchParams.delete('room');
    }
    return address.toString();
  }, [room]);

  useEffect(() => {
    if (auto && isRoom(room)) {
      window.location.replace(href);
    }
  }, [auto, room, href]);

  return (
    <a className="tt-button is-primary" href={href}>
      {label}
    </a>
  );
});

export function createDoorResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'telltale-door' ? DoorView : undefined);
}
