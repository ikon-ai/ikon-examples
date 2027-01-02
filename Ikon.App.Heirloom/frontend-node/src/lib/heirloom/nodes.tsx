import './heirloom.css';

import { memo, useEffect, useMemo, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** Opens the browser's print dialog. The page it is on is laid out as sheets by the server. */
const PrintButton = memo(function PrintButton({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const label = text(node?.props?.text) || 'Print';

  return (
    <button type="button" className="heirloom-print-button" onClick={() => window.print()}>
      {label}
    </button>
  );
});

const SHOWN_MS = 6500;

/** Sentences of the sample book, one after another. It only shows what the server gives it. */
const Murmur = memo(function Murmur({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const quotesText = text(node?.props?.quotes);
  const by = text(node?.props?.by);
  const content = text(node?.props?.content);
  const quotes = useMemo(() => quotesText.split('\n').filter((quote) => quote.length > 0), [quotesText]);
  const [turn, setTurn] = useState(0);

  useEffect(() => {
    if (quotes.length < 2) return;
    const timer = window.setInterval(() => setTurn((value) => value + 1), SHOWN_MS);
    return () => window.clearInterval(timer);
  }, [quotes.length]);

  if (quotes.length === 0) return null;
  const quote = quotes[turn % quotes.length];

  return (
    <figure className="heirloom-murmur" role="img" aria-label={content}>
      <blockquote key={turn} className="heirloom-murmur-quote">
        {quote}
      </blockquote>
      <figcaption className="heirloom-murmur-by">{by}</figcaption>
    </figure>
  );
});

export function createPrintResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'heirloom-print' ? PrintButton : undefined);
}

export function createMurmurResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'heirloom-murmur' ? Murmur : undefined);
}
