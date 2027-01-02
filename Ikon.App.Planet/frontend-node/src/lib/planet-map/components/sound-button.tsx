import { memo, useCallback, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { combineClassNames, toStringValue } from '@ikonai/sdk-react-ui-standard';

// iOS leaves playback silent once the microphone has been opened, and the SDK can only rebuild the
// audio from inside a real press. A server-side onClick has lost that press by the time it answers, so
// this button is a component of its own.
const SoundButtonRenderer = memo(function SoundButtonRenderer({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  // The utterance it was pressed for, so the button offers itself again when the app next speaks.
  const [restoredFor, setRestoredFor] = useState<string | null>(null);

  const label = toStringValue(node?.props.label) ?? 'Tap for sound';
  const restoredLabel = toStringValue(node?.props.restoredLabel) ?? 'Sound on';

  const utterance = toStringValue(node?.props.utterance) ?? '';
  const restored = restoredFor === utterance;

  const restore = useCallback(() => {
    const client = context.client as { requestAudioRecovery?: () => void } | undefined;

    // Called first and synchronously: everything else in this handler can wait, and iOS will not.
    client?.requestAudioRecovery?.();
    setRestoredFor(utterance);
  }, [context.client, utterance]);

  return (
    <button
      type="button"
      onClick={restore}
      onTouchEnd={restore}
      className={combineClassNames(className)}
    >
      {restored ? restoredLabel : label}
    </button>
  );
});

export function createSoundButtonResolver(): IkonUiComponentResolver {
  return (initialNode) => (initialNode.type === 'planet-sound' ? SoundButtonRenderer : undefined);
}
