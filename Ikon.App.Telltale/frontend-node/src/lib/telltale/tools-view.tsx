import './telltale.css';

import { memo, useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { onPage } from './store';

const text = (v: unknown) => (typeof v === 'string' ? v : '');

function save(name: string, type: string, content: string) {
  const url = URL.createObjectURL(new Blob([content], { type }));
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** The handover note on paper and as a text file. The printer gets the note and its log alone, in ink on white. */
const ExportView = memo(function ExportView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const title = text(props.title);
  const note = text(props.note);
  // Whether the shift's readings were simulated or played from a recording. The paper and the file both say it, because the file is what gets mailed on
  const source = text(props.source);
  const rows = text(props.rows).split('\n').filter(Boolean);

  return (
    <div className="tt-tools">
      <button type="button" className="tt-button" onClick={() => window.print()}>
        Print
      </button>
      <button type="button" className="tt-button" onClick={() => save(`${title.replace(/[^a-z0-9]+/gi, '-').toLowerCase()}.txt`, 'text/plain;charset=utf-8', `${title}\n\n${note}\n\n${source}\n\n${rows.join('\n')}\n`)}>
        Save as text
      </button>
      {createPortal(
        <div className="tt-print">
          <h1>{title}</h1>
          <p className="tt-print-note">{note}</p>
          <p className="tt-print-small">{source}</p>
          <pre>{rows.join('\n')}</pre>
        </div>,
        document.body,
      )}
    </div>
  );
});

/** Saves the readings that the wall on this page has, as a file the upload takes back. */
const CsvView = memo(function CsvView() {
  const [isEmpty, setIsEmpty] = useState(false);
  return (
    <div className="tt-tools">
      <button
        type="button"
        className="tt-button"
        onClick={() => {
          const csv = onPage.readings?.csv() ?? '';
          setIsEmpty(csv.length === 0);
          if (csv.length > 0) save('telltale-readings.csv', 'text/csv;charset=utf-8', csv);
        }}
      >
        Save readings as CSV
      </button>
      {isEmpty && <span className="tt-hint">No readings have arrived yet.</span>}
    </div>
  );
});

/** The link to this plant, as the address this page is at. */
const InviteView = memo(function InviteView() {
  const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle');
  const address = new URL(window.location.href);
  address.hash = '';
  const room = address.searchParams.get('room') ?? '';
  // Only the room is part of the link: whatever else the address carries is this visitor's own
  address.search = room ? `?room=${encodeURIComponent(room)}` : '';
  const href = address.toString();

  useEffect(() => {
    if (state === 'idle') return;
    const timer = setTimeout(() => setState('idle'), 2500);
    return () => clearTimeout(timer);
  }, [state]);

  return (
    <div className="tt-tools">
      <code className="tt-link" data-ikon-private="true">
        {href}
      </code>
      <button type="button" className="tt-button" onClick={() => navigator.clipboard.writeText(href).then(() => setState('copied'), () => setState('failed'))}>
        {state === 'copied' ? 'Copied' : 'Copy link'}
      </button>
      {state === 'failed' && <span className="tt-hint">Copying is blocked here. Select the link and copy it.</span>}
    </div>
  );
});

export function createToolResolvers(): IkonUiComponentResolver[] {
  return [
    (node) => (node.type === 'telltale-export' ? ExportView : undefined),
    (node) => (node.type === 'telltale-csv' ? CsvView : undefined),
    (node) => (node.type === 'telltale-invite' ? InviteView : undefined),
  ];
}
