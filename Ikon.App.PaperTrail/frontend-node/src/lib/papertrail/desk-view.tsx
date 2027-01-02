import './papertrail.css';

import { memo, useCallback, useMemo, useRef, useState, type ChangeEvent, type DragEvent, type FormEvent, type ReactNode } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { MiniPaper, ReceiptPicture } from './receipt';
import { marksOf, readSent, readSentReport, readState, type OpenReceipt, type ReportState, type State, type Summary } from './types';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** The longest side of a picture that leaves this device. The server makes it smaller still. */
const PICTURE_SIZE = 1600;
const LONGEST_NOTE = 140;

const ICONS: Record<string, ReactNode> = {
  menu: <path d="M4 7h16M4 12h16M4 17h16" />,
  camera: <path d="M4 8h3l2-2.5h6L17 8h3v11H4zM12 16.5a3.5 3.5 0 1 0 0-7a3.5 3.5 0 0 0 0 7z" />,
  plus: <path d="M12 5v14M5 12h14" />,
  close: <path d="M6 6l12 12M18 6L6 18" />,
  down: <path d="M6 9l6 6l6-6" />,
  tick: <path d="M5 12.5l4.5 4.5L19 7.5" />,
  undo: <path d="M5 12a7 7 0 1 0 2.2-5.1M5 5v4h4" />,
  flag: <path d="M6 20V5M6 5h11l-2.5 4L17 13H6" />,
  link: <path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1" />,
  print: <path d="M7 9V4h10v5M7 17H4v-7h16v7h-3M7 14h10v6H7z" />,
  sheet: <path d="M5 4h14v16H5zM5 9h14M5 14h14M10 4v16" />,
  bin: <path d="M5 7h14M10 7V4h4v3M7 7l1 13h8l1-13" />,
};

function Icon({ name }: { name: string }) {
  return (
    <svg className="pt-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      {ICONS[name]}
    </svg>
  );
}

/** The mark: a slip of paper with one line under the highlighter. */
function Logo() {
  return (
    <svg className="pt-logo" viewBox="0 0 32 32" aria-hidden="true">
      <path d="M7 3h18v26l-3-2l-3 2l-3-2l-3 2l-3-2l-3 2z" fill="#faf8f4" stroke="#1a1916" strokeWidth="2" strokeLinejoin="round" />
      <path d="M11 9h10M11 13h7" stroke="#1a1916" strokeWidth="2" strokeLinecap="round" />
      <rect x="10" y="16.5" width="12" height="5" rx="1" fill="#d9f23c" />
      <path d="M12 19h8" stroke="#1a1916" strokeWidth="2" strokeLinecap="round" />
    </svg>
  );
}

const STATE_WORDS: Record<ReportState, string> = { draft: '', sent: 'Sent', approved: 'Approved', returned: 'Sent back', changed: 'Changed' };

/** Turns a file into what the server takes: a picture made smaller on this device, or a PDF as it is. */
async function fileToDataUrl(file: File, pdfMb: number): Promise<string> {
  if (file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf')) {
    if (file.size > pdfMb * 1024 * 1024) throw new Error(`${file.name} is over ${pdfMb} MB.`);
    return await new Promise<string>((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(text(reader.result));
      reader.onerror = () => reject(new Error(`${file.name} can't be read.`));
      reader.readAsDataURL(file);
    });
  }

  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
  } catch {
    throw new Error(`${file.name} is not a picture or a PDF.`);
  }

  const scale = Math.min(1, PICTURE_SIZE / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.max(1, Math.round(bitmap.width * scale));
  canvas.height = Math.max(1, Math.round(bitmap.height * scale));
  const pen = canvas.getContext('2d')!;
  // A JPEG has no transparency: without a white ground, a see-through PNG of black text would turn all black
  pen.fillStyle = '#fff';
  pen.fillRect(0, 0, canvas.width, canvas.height);
  pen.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();
  return canvas.toDataURL('image/jpeg', 0.86);
}

function download(name: string, csv: string) {
  // The mark at the start tells a spreadsheet that the file is UTF-8
  const url = URL.createObjectURL(new Blob(['\ufeff', csv], { type: 'text/csv;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = `${name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'report'}.csv`;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

type Act = (what: string, more?: Record<string, unknown>) => void;

const PART_WORDS: Record<string, string> = { qty: 'quantity', unit: 'price', amount: 'amount', rate: 'VAT rate', base: 'base' };

/** A figure's name in words: "Line 2 amount", "VAT row 1 base", "Total". */
function nameOf(key: string): string {
  const [what, index, part] = key.split(':');
  if (part === undefined) return what.charAt(0).toUpperCase() + what.slice(1);
  return `${what === 'line' ? 'Line' : 'VAT row'} ${Number(index) + 1} ${PART_WORDS[part] ?? part}`;
}

const RAN_WORDS: [string, string][] = [
  ['lines', 'quantity times price on each line'],
  ['sum', 'the sum of the lines'],
  ['vat', 'the VAT'],
  ['total', 'the total'],
];

/** What the code compared on this receipt, and what it could not, because the receipt does not print enough for it. */
function ranWords(ran: string[]): { did: string; didNot: string } {
  const say = (isRun: boolean) =>
    RAN_WORDS.filter(([key]) => ran.includes(key) === isRun)
      .map(([, words]) => words)
      .join(', ');
  return { did: say(true), didNot: say(false) };
}

/** One figure in the list. A tap turns it into a field; what a person typed stands beside what was read. */
function FigureCell({ k, open, act, editing, setEditing, wide }: { k: string; open: OpenReceipt; act: Act; editing: string | null; setEditing: (key: string | null) => void; wide?: boolean }) {
  const figure = open.figures[k];
  const [draft, setDraft] = useState('');

  if (!figure) return <span className="pt-fig is-none" />;

  if (editing === k) {
    const save = (event: FormEvent) => {
      event.preventDefault();
      if (draft.trim() && draft.trim() !== figure.t) act('fix', { id: open.id, key: k, v: draft.trim() });
      setEditing(null);
    };
    return (
      <form className={`pt-fig is-editing${wide ? ' is-wide' : ''}`} onSubmit={save}>
        <input
          autoFocus
          value={draft}
          inputMode={k === 'date' ? 'text' : 'decimal'}
          maxLength={24}
          aria-label={nameOf(k)}
          onChange={(event) => setDraft(event.target.value)}
          onBlur={save}
          onKeyDown={(event) => event.key === 'Escape' && setEditing(null)}
        />
      </form>
    );
  }

  return (
    <span className={`pt-fig${figure.r !== null ? ' is-fixed' : ''}${wide ? ' is-wide' : ''}`}>
      {figure.r !== null && <s>{figure.r || 'none'}</s>}
      <button
        type="button"
        className="pt-fig-value"
        onClick={() => {
          setDraft(figure.t);
          setEditing(k);
        }}
        title="Tap to correct"
        aria-label={`${nameOf(k)}: ${figure.t || 'none'}`}
      >
        {figure.t || '—'}
      </button>
      {figure.r !== null && (
        <button type="button" className="pt-fig-undo" onClick={() => act('unfix', { id: open.id, key: k })} aria-label="Back to what was read">
          <Icon name="undo" />
        </button>
      )}
    </span>
  );
}

function Choice({ k, open, act, options }: { k: string; open: OpenReceipt; act: Act; options: { value: string; label: string }[] }) {
  const figure = open.figures[k];
  if (!figure) return null;
  const known = options.some((option) => option.value === figure.t);
  const read = figure.r === null ? null : (options.find((option) => option.value === figure.r)?.label ?? (figure.r || 'none'));
  return (
    <span className="pt-choice-wrap">
      <select className={`pt-choice${figure.r !== null ? ' is-fixed' : ''}`} value={known ? figure.t : ''} aria-label={k === 'gross' ? 'Prices' : nameOf(k)} onChange={(event: ChangeEvent<HTMLSelectElement>) => event.target.value && act('fix', { id: open.id, key: k, v: event.target.value })}>
        {!known && <option value="">{figure.t || 'Choose'}</option>}
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      {read !== null && (
        <span className="pt-choice-read">
          <s>{read}</s>
          <button type="button" className="pt-fig-undo" onClick={() => act('unfix', { id: open.id, key: k })} aria-label={`${k === 'gross' ? 'Prices' : nameOf(k)}: back to what was read`}>
            <Icon name="undo" />
          </button>
        </span>
      )}
    </span>
  );
}

/** Everything the code found on the open receipt, and its figures to correct. */
function Checks({ state, open, act, active, onPick }: { state: State; open: OpenReceipt; act: Act; active: string | null; onPick: (key: string | null) => void }) {
  const [editing, setEditing] = useState<string | null>(null);
  const [isDropping, setIsDropping] = useState(false);
  const cell = (k: string, wide?: boolean) => <FigureCell k={k} open={open} act={act} editing={editing} setEditing={setEditing} wide={wide} />;

  if (open.phase === 'reading') {
    return (
      <section className="pt-checks pt-wait">
        <span className="pt-spin" aria-hidden="true" />
        <h2>Reading</h2>
        <p>An AI copies the figures. Then the code adds them up.</p>
      </section>
    );
  }

  if (open.phase === 'failed' || open.phase === 'not') {
    return (
      <section className="pt-checks pt-wait">
        <h2>{open.phase === 'failed' ? 'Not read' : 'Not a receipt'}</h2>
        <p>{open.phase === 'failed' ? 'The AI couldn\u2019t read this receipt just now. The receipt is not saved yet.' : 'A file must show one receipt or invoice, sharp enough to read, with at most 40 lines. This file was not kept.'}</p>
        <div className="pt-row">
          {open.phase === 'failed' && (
            <button type="button" className="pt-button is-ink" onClick={() => act('again', { id: open.id })}>
              Read again
            </button>
          )}
          <button type="button" className="pt-button" onClick={() => act('drop', { id: open.id })}>
            Remove
          </button>
        </div>
      </section>
    );
  }

  const findings = open.findings ?? [];
  const breaches = open.breaches ?? [];
  const lines = (open.lines ?? []).map((line, i) => ({ ...line, i, id: `line:${i}:` }));
  const vatRows = Array.from({ length: open.vatRows }, (_, i) => ({ i, id: `vat:${i}:` }));
  const currency = open.figures['currency']?.t ?? '';
  const isClean = findings.length + breaches.length === 0;
  const isBare = open.ran.length === 0;
  const { did, didNot } = ranWords(open.ran);

  return (
    <section className="pt-checks">
      <header className="pt-checks-head">
        <div>
          <h2>{open.merchant || 'Receipt'}</h2>
          <span className="pt-quiet">{open.vatNumber ? `VAT no. ${open.vatNumber}` : 'No VAT number'}</span>
        </div>
        {open.inEuros && (
          <div className="pt-euros">
            <strong>{open.inEuros}</strong>
            <span>EUR</span>
          </div>
        )}
      </header>

      <div className={`pt-verdict${isClean ? ' is-clean' : ''}`}>
        <h3>
          {!isClean ? <span className="pt-count">{findings.length + breaches.length}</span> : isBare ? null : <Icon name="tick" />}
          {!isClean ? 'Marked by the code' : isBare ? 'Nothing to add up' : 'Adds up'}
        </h3>
        {findings.map((finding) => (
          <div key={`${finding.rule} ${finding.key} ${finding.says}`} className={`pt-finding${active === finding.key ? ' is-active' : ''}`} role="button" tabIndex={0} onClick={() => onPick(finding.key)} onKeyDown={(event) => event.key === 'Enter' && onPick(finding.key)}>
            <span className="pt-finding-says">{finding.says}</span>
            {finding.choices.length > 0 && (
              <span className="pt-row">
                {finding.choices.map((choice) => (
                  <button
                    type="button"
                    key={choice.value}
                    className="pt-button"
                    onClick={(event) => {
                      event.stopPropagation();
                      act('fix', { id: open.id, key: finding.key, v: choice.value });
                    }}
                  >
                    {choice.label}
                  </button>
                ))}
              </span>
            )}
            {finding.computed && (
              <span className="pt-pair">
                <span>
                  <em>Code</em>
                  {finding.computed}
                </span>
                <span>
                  <em>Receipt</em>
                  {finding.printed || 'none'}
                </span>
              </span>
            )}
          </div>
        ))}
        {breaches.map((breach) => (
          <button type="button" key={breach.rule} className={`pt-finding is-rule${breach.key && active === breach.key ? ' is-active' : ''}`} onClick={() => onPick(breach.key)}>
            <Icon name="flag" />
            <span className="pt-finding-says">{breach.says}</span>
          </button>
        ))}
        <p className="pt-quiet">
          {isBare ? 'This receipt has no lines or VAT that the total could be compared with, so no sum was checked. ' : `Checked: ${did}. `}
          {!isBare && didNot ? `Not checked, because the receipt does not print enough for it: ${didNot}. ` : ''}
          Also checked: the date and {state.rules} company rules{isClean ? ', and none is broken.' : '.'}
        </p>
      </div>

      <div className="pt-facts">
        <label>
          <span>Date</span>
          {cell('date', true)}
        </label>
        <label>
          <span>Category</span>
          <Choice k="category" open={open} act={act} options={state.categories.map((value) => ({ value, label: value }))} />
        </label>
        <label>
          <span>Currency</span>
          <Choice k="currency" open={open} act={act} options={state.currencies.map((value) => ({ value, label: value }))} />
        </label>
        <label>
          <span>Prices</span>
          <Choice
            k="gross"
            open={open}
            act={act}
            options={[
              { value: 'yes', label: 'with VAT' },
              { value: 'no', label: 'before VAT' },
            ]}
          />
        </label>
      </div>

      <div className="pt-lines" role="table" aria-label="Lines">
        <div className="pt-lines-head" role="row">
          <span>Line</span>
          <span>Qty</span>
          <span>Price</span>
          <span>VAT %</span>
          <span>Amount</span>
        </div>
        {lines.map(({ i, id, ...line }) => (
          <div className={`pt-line${active?.startsWith(id) ? ' is-active' : ''}`} role="row" key={id}>
            <span className="pt-line-what">
              {line.text || 'Line'}
              {line.isAlcohol && <i>alcohol</i>}
            </span>
            {cell(`line:${i}:qty`)}
            {cell(`line:${i}:unit`)}
            {cell(`line:${i}:rate`)}
            {cell(`line:${i}:amount`)}
          </div>
        ))}
        {open.figures['subtotal'] && (open.figures['subtotal'].t || open.figures['subtotal'].r !== null || open.figures['gross']?.t === 'no') ? (
          <div className={`pt-sum${active === 'subtotal' ? ' is-active' : ''}`}>
            <span>Subtotal</span>
            {cell('subtotal')}
          </div>
        ) : null}
        {vatRows.map(({ i, id }) => (
          <div className={`pt-sum is-vat${active?.startsWith(id) ? ' is-active' : ''}`} key={id}>
            <span>
              VAT {cell(`vat:${i}:rate`)} % of {cell(`vat:${i}:base`)}
            </span>
            {cell(`vat:${i}:amount`)}
          </div>
        ))}
        <div className={`pt-sum is-total${active === 'total' ? ' is-active' : ''}`}>
          <span>Total {currency}</span>
          {cell('total')}
        </div>
      </div>

      <footer className="pt-checks-foot">
        <span className="pt-quiet">
          {open.kind === 'sample' ? 'A sample, written in code. Tap any figure to correct it.' : `Copied by AI in ${open.seconds.toFixed(1)} s. Tap any figure to correct it.`}
          {open.hasBar ? ' A card number on the picture was painted over.' : ''}
        </span>
        {open.kind !== 'sample' &&
          (isDropping ? (
            <span className="pt-row">
              <button type="button" className="pt-button" onClick={() => setIsDropping(false)}>
                Keep
              </button>
              <button
                type="button"
                className="pt-button is-ink"
                onClick={() => {
                  setIsDropping(false);
                  act('drop', { id: open.id });
                }}
              >
                Delete it
              </button>
            </span>
          ) : (
            <button type="button" className="pt-plain" onClick={() => setIsDropping(true)}>
              <Icon name="bin" />
              Delete receipt
            </button>
          ))}
      </footer>
    </section>
  );
}

/** The report's table, by category, with the totals for each VAT rate. The approver's page draws the same. */
function ReportTable({ summary, onOpen }: { summary: Summary; onOpen?: (id: string) => void }) {
  const groups = summary.byCategory.map((group) => ({ ...group, rows: summary.rows.filter((row) => row.category === group.category && row.inEuros) }));
  const left = summary.rows.filter((row) => !row.inEuros);

  const line = (row: Summary['rows'][number]) => (
    <div className={`pt-rrow${row.notes.length ? ' is-marked' : ''}${onOpen ? ' is-link' : ''}`} key={row.id} role="row" onClick={onOpen ? () => onOpen(row.id) : undefined}>
      <span className="pt-rdate">{row.date || 'No date'}</span>
      <span className="pt-rwho">{row.merchant || 'Unnamed'}</span>
      <span className="pt-rnum" data-label="Net">
        {row.net}
      </span>
      <span className="pt-rnum" data-label="VAT">
        {row.vat}
      </span>
      <span className="pt-rnum" data-label="Total">
        {row.total} <em>{row.currency}</em>
      </span>
      <span className="pt-rnum is-eur" data-label="EUR">
        {row.inEuros || 'none'}
      </span>
      {row.notes.length > 0 && (
        <ul className="pt-rnotes">
          {row.notes.map((note) => (
            <li key={note}>{note}</li>
          ))}
        </ul>
      )}
      {(row.fixes.length > 0 || row.isBare) && (
        <ul className="pt-rnotes is-plain">
          {row.fixes.map((fix) => (
            <li key={fix.name}>
              Corrected by the sender: {fix.name}, read {fix.read}, now {fix.now}
            </li>
          ))}
          {row.isBare && <li>Nothing on this receipt could be added up: it has no lines or VAT to compare the total with.</li>}
        </ul>
      )}
    </div>
  );

  return (
    <div className="pt-rtable" role="table">
      <div className="pt-rhead" role="row">
        <span>Date</span>
        <span>Merchant</span>
        <span>Net</span>
        <span>VAT</span>
        <span>Total</span>
        <span>EUR</span>
      </div>
      {groups.map((group) => (
        <div className="pt-rgroup" key={group.category} role="rowgroup">
          <div className="pt-rgroup-head">
            <strong>{group.category}</strong>
            <span>{group.count === 1 ? '1 receipt' : `${group.count} receipts`}</span>
            <strong>{group.inEuros}</strong>
          </div>
          {group.rows.map(line)}
        </div>
      ))}
      {left.length > 0 && (
        <div className="pt-rgroup" role="rowgroup">
          <div className="pt-rgroup-head">
            <strong>Not in the total</strong>
            <span>no total or no rate</span>
            <strong />
          </div>
          {left.map(line)}
        </div>
      )}
      <div className="pt-rtotal">
        <span>Total</span>
        <strong>{summary.total}</strong>
        <em>EUR</em>
      </div>
      <div className="pt-rside">
        <div>
          <h3>VAT by rate, in EUR</h3>
          {summary.byRate.length === 0 && <p className="pt-quiet">No VAT on these receipts.</p>}
          {summary.byRate.map((rate) => (
            <div className="pt-kv" key={rate.rate}>
              <span>{rate.rate} %</span>
              <span>
                {rate.base ? `of ${rate.base}` : 'base not printed'}
                {rate.base && rate.withoutBase > 0 ? (rate.withoutBase === 1 ? ', and of one base that is not printed' : `, and of ${rate.withoutBase} bases that are not printed`) : ''}
              </span>
              <strong>{rate.vat}</strong>
            </div>
          ))}
          {summary.vatWithoutRate && (
            <div className="pt-kv">
              <span>?</span>
              <span>rate not read</span>
              <strong>{summary.vatWithoutRate}</strong>
            </div>
          )}
        </div>
        <div>
          <h3>Rates of {summary.rateDay}</h3>
          {summary.rates.length === 0 && <p className="pt-quiet">Everything is in euros.</p>}
          {summary.rates.map((rate) => (
            <div className="pt-kv" key={rate.currency}>
              <span>1 EUR</span>
              <span />
              <strong>
                {rate.perEuro} {rate.currency}
              </strong>
            </div>
          ))}
          <p className="pt-quiet">These rates are a table in the app, not live rates. Each receipt is converted once and rounded half up.</p>
        </div>
      </div>
    </div>
  );
}

function StateLine({ state, decision, note }: { state: ReportState; decision: string; note: string }) {
  if (state === 'draft') return null;
  const words: Record<Exclude<ReportState, 'draft'>, string> = {
    sent: 'Sent. Waiting for the approver.',
    approved: 'Approved.',
    returned: 'Sent back.',
    changed: decision === 'approved' ? 'Changed since it was approved. Send it again.' : decision === 'returned' ? 'Changed since it was sent back. Send it again.' : 'Changed since it was sent. Send it again.',
  };
  return (
    <div className={`pt-stateline is-${state}`} role="status">
      <strong>{words[state]}</strong>
      {note && <span>“{note}”</span>}
    </div>
  );
}

/** The page behind an approver's link: the report as it was sent, and one decision. */
function ReviewPage({ reviewState, review, act, problem }: { reviewState: string; review: string; act: Act; problem: string }) {
  const sent = useMemo(() => readSent(review), [review]);
  const report = useMemo(() => readSentReport(sent?.report), [sent]);
  const [note, setNote] = useState('');

  if (reviewState !== 'shown' || !sent || !report) {
    return (
      <div className="pt-desk pt-review">
        <header className="pt-top">
          <div className="pt-brand">
            <Logo />
            <span>Paper Trail</span>
          </div>
          <span className="pt-grow" />
          <button type="button" className="pt-round" onClick={() => act('menu')} aria-label="Menu">
            <Icon name="menu" />
          </button>
        </header>
        <div className="pt-empty">
          <Logo />
          <h1>{reviewState === 'loading' ? 'Opening the report' : reviewState === 'failed' ? 'The report can\u2019t be opened right now' : 'No report here'}</h1>
          <p>{reviewState === 'loading' ? '' : reviewState === 'failed' ? 'Try the link again in a moment.' : 'The link was stopped, or the report was deleted.'}</p>
        </div>
      </div>
    );
  }

  // The fingerprint says which report this page showed when the button was pressed
  const decide = (isApproved: boolean) => act('decide', { on: isApproved, v: note, d: sent.seen });

  return (
    <div className="pt-desk pt-review">
      <header className="pt-top">
        <div className="pt-brand">
          <Logo />
          <span>Paper Trail</span>
        </div>
        <span className="pt-grow" />
        <button type="button" className="pt-round" onClick={() => act('menu')} aria-label="Menu">
          <Icon name="menu" />
        </button>
      </header>
      <main className="pt-report">
        <div className="pt-report-head">
          <div>
            <span className="pt-quiet">Expense report, sent {report.sent}</span>
            <h1>{report.name}</h1>
          </div>
          <div className="pt-flagcount">
            <strong>{report.summary.flags}</strong>
            <span>marked by the code</span>
          </div>
        </div>
        {problem && (
          <div className="pt-problem" role="alert">
            <span>{problem}</span>
            <button type="button" className="pt-round" onClick={() => act('ok')} aria-label="Close this message">
              <Icon name="close" />
            </button>
          </div>
        )}
        {sent.decision ? (
          <StateLine state={sent.decision === 'approved' ? 'approved' : 'returned'} decision={sent.decision} note={sent.note} />
        ) : sent.isMine ? (
          <div className="pt-stateline is-sent">
            <strong>This is what your approver sees.</strong>
            <span>The link shows no pictures.</span>
          </div>
        ) : (
          <form className="pt-decide" onSubmit={(event) => event.preventDefault()}>
            <input value={note} maxLength={LONGEST_NOTE} placeholder="One line for the sender" aria-label="One line for the sender" onChange={(event) => setNote(event.target.value)} />
            <button type="button" className="pt-button is-mark" onClick={() => decide(true)}>
              Approve
            </button>
            <button type="button" className="pt-button" onClick={() => decide(false)} disabled={!note.trim()} title={note.trim() ? undefined : 'Write one line first'}>
              Send back
            </button>
          </form>
        )}
        <ReportTable summary={report.summary} />
        <p className="pt-quiet pt-fineprint">Every sum, VAT amount, limit and conversion here was worked out by code. The figures were copied from the receipts by an AI. Where the sender corrected one, its receipt says so, with what was read. Your line is checked before the sender sees it.</p>
      </main>
    </div>
  );
}

const DeskView = memo(function DeskView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = (node?.props ?? {}) as Record<string, unknown>;
  const stateJson = props['state'];
  const state = useMemo(() => readState(stateJson), [stateJson]);
  const picture = text(props['picture']);
  const review = text(props['review']);
  const reviewState = text(props['reviewState']);
  const problem = text(props['problem']);
  const actId = text(props['actId']);

  const act = useCallback<Act>(
    (what, more = {}) => {
      if (actId) context.dispatchAction(actId, JSON.stringify({ t: what, ...more }));
    },
    [actId, context],
  );

  const [picked, setPicked] = useState<{ id: string; key: string } | null>(null);
  const [isDroppingReport, setIsDroppingReport] = useState(false);
  const [isMenuOpen, setIsMenuOpen] = useState(false);
  const [isDragging, setIsDragging] = useState(false);
  const [local, setLocal] = useState('');
  const [sending, setSending] = useState(0);
  const cameraRef = useRef<HTMLInputElement>(null);
  const filesRef = useRef<HTMLInputElement>(null);
  const openId = state?.open?.id ?? '';
  const pdfMb = state?.limits.pdfMb ?? 2;

  // A mark that was picked on one receipt is not picked on the next
  const active = picked?.id === openId ? picked.key : null;
  const setActive = useCallback((key: string | null) => setPicked(key ? { id: openId, key } : null), [openId]);

  const reportId = state?.report.id ?? '';

  const addFiles = useCallback(
    async (files: File[]) => {
      // The files go into the report that is open now, also when another one is open by the time they have been made smaller
      const into = reportId;
      const batch = Math.random().toString(36).slice(2, 12);
      setLocal('');
      setSending((count) => count + files.length);
      for (const file of files) {
        try {
          act('add', { id: into, b: batch, v: await fileToDataUrl(file, pdfMb) });
        } catch (error) {
          setLocal(error instanceof Error ? error.message : 'That file can\u2019t be read.');
        }
        setSending((count) => count - 1);
      }
    },
    [act, pdfMb, reportId],
  );

  const onChosen = (event: ChangeEvent<HTMLInputElement>) => {
    const files = [...(event.target.files ?? [])];
    event.target.value = '';
    if (files.length) void addFiles(files);
  };

  const onDrop = (event: DragEvent) => {
    event.preventDefault();
    setIsDragging(false);
    const files = [...event.dataTransfer.files];
    if (files.length) void addFiles(files);
  };

  if (reviewState) return <ReviewPage reviewState={reviewState} review={review} act={act} problem={problem} />;
  if (!state) return null;

  const { report, open } = state;
  const marks = open && open.phase === 'read' ? marksOf(open) : [];
  const unplaced = open && open.kind === 'picture' ? marks.filter((mark) => !open.figures[mark.key]?.b).length : 0;
  const message = problem || local;
  const isFull = !report.isSample && state.receipts.length >= state.limits.receipts;

  return (
    <div
      className={`pt-desk${isDragging ? ' is-dragging' : ''}`}
      onDragOver={(event) => {
        event.preventDefault();
        setIsDragging(true);
      }}
      onDragLeave={(event) => {
        // The pointer nearly always leaves from a child: it has left the page when it goes to nothing or to something outside
        if (!(event.relatedTarget instanceof Node) || !event.currentTarget.contains(event.relatedTarget)) setIsDragging(false);
      }}
      onDrop={onDrop}
    >
      <input ref={cameraRef} type="file" accept="image/*" capture="environment" hidden aria-label="Photograph a receipt" onChange={onChosen} />
      <input ref={filesRef} type="file" accept="image/*,application/pdf" multiple hidden aria-label="Add pictures or PDFs" onChange={onChosen} />

      <header className="pt-top">
        <div className="pt-brand">
          <Logo />
          <span>Paper Trail</span>
        </div>
        <div className="pt-switch">
          <button type="button" className="pt-switch-button" onClick={() => setIsMenuOpen(!isMenuOpen)} aria-expanded={isMenuOpen} aria-label="Reports">
            <span>{report.name}</span>
            {STATE_WORDS[report.state] && <i className={`pt-chip is-${report.state}`}>{STATE_WORDS[report.state]}</i>}
            <Icon name="down" />
          </button>
          {isMenuOpen && (
            <div className="pt-switch-list" role="menu">
              {state.reports.map((item) => (
                <button
                  type="button"
                  role="menuitem"
                  key={item.id}
                  className={item.id === report.id ? 'is-here' : ''}
                  onClick={() => {
                    setIsMenuOpen(false);
                    act('report', { id: item.id });
                  }}
                >
                  <span>{item.name}</span>
                  <em>{item.count}</em>
                  {item.flags > 0 && <b>{item.flags}</b>}
                </button>
              ))}
              <button
                type="button"
                role="menuitem"
                className="is-new"
                onClick={() => {
                  setIsMenuOpen(false);
                  act('new');
                }}
              >
                <Icon name="plus" />
                <span>New report</span>
              </button>
            </div>
          )}
        </div>
        <nav className="pt-tabs" aria-label="Views">
          <button type="button" className={state.tab === 'receipts' ? 'is-on' : ''} onClick={() => act('tab', { v: 'receipts' })}>
            Receipts
            {state.summary.flags > 0 && <b>{state.summary.flags}</b>}
          </button>
          <button type="button" className={state.tab === 'report' ? 'is-on' : ''} onClick={() => act('tab', { v: 'report' })}>
            Report
          </button>
        </nav>
        <span className="pt-grow" />
        <button type="button" className="pt-button is-mark pt-add-wide" aria-label="Add receipts" onClick={() => filesRef.current?.click()} disabled={isFull} title={isFull ? `A report holds ${state.limits.receipts} receipts` : undefined}>
          <Icon name="plus" />
          Add receipts
        </button>
        <button type="button" className="pt-round" onClick={() => act('menu')} aria-label="Menu">
          <Icon name="menu" />
        </button>
      </header>

      {message && (
        <div className="pt-problem" role="alert">
          <span>{message}</span>
          <button
            type="button"
            className="pt-round"
            onClick={() => {
              setLocal('');
              act('ok');
            }}
            aria-label="Close this message"
          >
            <Icon name="close" />
          </button>
        </div>
      )}
      {(state.isUnread || state.isUnsaved) && (
        <div className="pt-notice" role="status">
          {state.isUnsaved ? 'Your latest changes are not saved yet. The app keeps trying.' : 'Your saved reports can\u2019t be read right now. The sample trip and new receipts still work.'}
        </div>
      )}

      {state.tab === 'receipts' ? (
        <main className="pt-work">
          <aside className="pt-strip" aria-label="Receipts" data-ikon-private="">
            {state.receipts.map((receipt, index) => (
              <button type="button" key={receipt.id} className={`pt-tile${receipt.id === openId ? ' is-open' : ''}`} onClick={() => act('open', { id: receipt.id })}>
                <MiniPaper thumb={receipt.thumb} kind={receipt.kind} index={index} />
                <span className="pt-tile-text">
                  <strong>{receipt.phase === 'reading' ? 'Reading' : receipt.phase === 'failed' ? 'Not read' : receipt.phase === 'not' ? 'Not a receipt' : receipt.merchant || 'Receipt'}</strong>
                  <span>
                    {receipt.total} {receipt.total && receipt.currency}
                  </span>
                </span>
                {receipt.phase === 'reading' ? <span className="pt-spin" aria-label="Reading" /> : receipt.flags > 0 ? <b aria-label={`${receipt.flags} marked`}>{receipt.flags}</b> : receipt.phase === 'read' && !receipt.isBare ? <Icon name="tick" /> : null}
              </button>
            ))}
            {sending > 0 && (
              <div className="pt-tile is-ghost">
                <span className="pt-spin" aria-hidden="true" />
                <span className="pt-tile-text">
                  <strong>Sending</strong>
                </span>
              </div>
            )}
            <button type="button" className="pt-tile is-add" onClick={() => filesRef.current?.click()} disabled={isFull}>
              <Icon name="plus" />
              <span className="pt-tile-text">
                <strong>{isFull ? 'Report is full' : 'Add or drop'}</strong>
                <span>
                  {state.receipts.length} of {state.limits.receipts} · pictures, PDFs
                </span>
              </span>
            </button>
          </aside>

          <section className="pt-stage" aria-label="The receipt">
            {open ? (
              <>
                <ReceiptPicture open={open} picture={picture} marks={marks} active={active} onPick={setActive} />
                {unplaced > 0 && <p className="pt-quiet pt-unplaced">{unplaced === 1 ? 'One mark has no place on the picture. It is in the list.' : `${unplaced} marks have no place on the picture. They are in the list.`}</p>}
              </>
            ) : (
              <div className="pt-empty">
                <Logo />
                <h1>Photograph your receipts</h1>
                <p>
                  Up to {state.limits.receipts} in a report. A PDF can be up to {state.limits.pdfMb} MB and {state.limits.pdfPages} pages. Your files go to an AI that keeps nothing. Pictures are saved here for you until you delete them or don’t open the app for {state.limits.days} days. A PDF is read and not saved.
                </p>
              </div>
            )}
          </section>

          {open && <Checks key={open.id} state={state} open={open} act={act} active={active} onPick={setActive} />}
        </main>
      ) : (
        <main className="pt-report">
          <div className="pt-report-head">
            <div>
              <span className="pt-quiet">{report.isSample ? 'A sample, written in code' : 'Expense report'}</span>
              <h1>{report.name}</h1>
            </div>
            <div className="pt-flagcount">
              <strong>{state.summary.flags}</strong>
              <span>marked by the code</span>
            </div>
            <div className="pt-actions">
              <button type="button" className="pt-button" onClick={() => download(report.name, state.csv)} disabled={state.summary.rows.length === 0}>
                <Icon name="sheet" />
                CSV
              </button>
              <button type="button" className="pt-button" onClick={() => window.print()} disabled={state.summary.rows.length === 0}>
                <Icon name="print" />
                Print
              </button>
              {(report.state === 'draft' || report.state === 'changed' || report.state === 'returned') && (
                <button type="button" className="pt-button is-ink" onClick={() => act('send')} disabled={report.whyNotSend !== ''} title={report.whyNotSend || undefined}>
                  <Icon name="link" />
                  {report.state === 'draft' ? 'Send for approval' : 'Send again'}
                </button>
              )}
              {report.hasLink && (
                <button type="button" className={`pt-button${report.state === 'sent' || report.state === 'approved' ? ' is-ink' : ''}`} onClick={() => act('link')}>
                  <Icon name="link" />
                  Link
                </button>
              )}
            </div>
          </div>
          <StateLine state={report.state} decision={report.decision} note={report.note} />
          {report.isSample && (
            <p className="pt-quiet pt-sample-note">
              The sample trip can’t be sent. Add your own receipts and a report of your own begins.{' '}
              <button type="button" className="pt-plain" onClick={() => act('reset')}>
                <Icon name="undo" />
                Start the sample again
              </button>
            </p>
          )}
          {!report.isSample && report.whyNotSend && report.state !== 'sent' && report.state !== 'approved' && state.receipts.length > 0 && <p className="pt-quiet pt-sample-note">{report.whyNotSend}</p>}
          {state.summary.rows.length === 0 ? (
            <div className="pt-empty">
              <h1>No receipts yet</h1>
              <p>Add receipts, and the app makes the report from them.</p>
            </div>
          ) : (
            <ReportTable summary={state.summary} onOpen={(id) => act('open', { id })} />
          )}
          {!report.isSample && (
            <div className="pt-drop-report">
              {isDroppingReport ? (
                <span className="pt-row">
                  <span className="pt-quiet">This also deletes the report’s receipts, pictures and link.</span>
                  <button type="button" className="pt-button" onClick={() => setIsDroppingReport(false)}>
                    Keep
                  </button>
                  <button
                    type="button"
                    className="pt-button is-ink"
                    onClick={() => {
                      setIsDroppingReport(false);
                      act('drop-report', { id: report.id });
                    }}
                  >
                    Delete it
                  </button>
                </span>
              ) : (
                <button type="button" className="pt-plain" onClick={() => setIsDroppingReport(true)}>
                  <Icon name="bin" />
                  Delete report
                </button>
              )}
            </div>
          )}
        </main>
      )}

      <div className="pt-dock">
        <button type="button" className="pt-button is-mark" onClick={() => cameraRef.current?.click()} disabled={isFull}>
          <Icon name="camera" />
          Photograph
        </button>
        <button type="button" className="pt-button" onClick={() => filesRef.current?.click()} disabled={isFull}>
          <Icon name="plus" />
          Files
        </button>
      </div>

      {isDragging && (
        <div className="pt-dropzone" aria-hidden="true">
          <strong>Drop receipts here</strong>
          <span>Pictures and PDFs</span>
        </div>
      )}
    </div>
  );
});

export function createDeskResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'papertrail-desk' ? DeskView : undefined);
}
