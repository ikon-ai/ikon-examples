import { memo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import './frontpage.css';

// A file on its way to a story: what the desk has found so far, one line after another
const Wait = memo(function Wait({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  if (!node) return null;
  const name = node.props['name'] as string;
  const stage = node.props['stage'] as string;
  const found = [...new Set(((node.props['found'] as string) || '').split('\n').filter((line) => line.length > 0))];

  return (
    <div className="fp fp-wait" role="status">
      <div className="fp-label">{stage === 'Reading' ? 'Reading' : 'On the desk'}</div>
      <h2 className="fp-wait-name">{name}</h2>
      <ul className="fp-wait-found">
        {found.map((title, i) => (
          <li key={title} style={{ animationDelay: `${i * 140}ms` }}>
            {title}
          </li>
        ))}
      </ul>
      <div className="fp-wait-now">
        <span className="fp-wait-dot" />
        {stage === 'Reading' ? 'Counting what is in the file' : 'Writing the story around these figures'}
      </div>
    </div>
  );
});

export function createWaitResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'frontpage-wait' ? Wait : undefined);
}
