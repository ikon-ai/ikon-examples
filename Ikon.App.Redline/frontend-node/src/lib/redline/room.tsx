import { memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Answer, type Card, type Line, type Note, type Notes, type Quiet, type Signal, type View } from './types';
import './redline.css';

const TOPICS = ['money', 'dates', 'liability', 'termination', 'definitions', 'other'] as const;

const TOPIC_NAME: Record<string, string> = {
  money: 'Money',
  dates: 'Dates and deadlines',
  liability: 'Liability',
  termination: 'Termination',
  definitions: 'Definitions',
  other: 'Other',
};

const WHY: Record<string, string> = {
  shape: 'it was not one or two plain sentences',
  number: 'it had a number that is not in the clause',
  date: 'it had a date that is not in the clause',
  name: 'it named somebody or something that the clause does not',
  quote: 'it quoted words that are not in the clause',
  direction: 'it put the change the wrong way round',
  advice: 'it gave advice',
};

/** The attribute that keeps words of a contract out of a picture of the page, as a feedback report takes one */
const PRIVATE = { 'data-ikon-private': '1' };

const QUIET_NAME: Record<string, [string, string]> = {
  moved: ['moved, same words', 'moved, same words'],
  renumbered: ['renumbered', 'renumbered'],
  reference: ['points at a renumbered clause', 'point at renumbered clauses'],
  formatting: ['written differently, same words', 'written differently, same words'],
  capitals: ['differs only in capital letters, in no defined term', 'differ only in capital letters, in no defined term'],
  joined: ['joined to the clause beside it or cut from it, same words', 'joined to the clause beside them or cut from it, same words'],
};

const WEIGHT: Record<string, string> = { low: 'matters little', medium: 'matters', high: 'matters a lot' };

const NO_NOTES: Notes = { done: true, left: 0, refused: 0, notes: [] };

function parse<T>(json: unknown, empty: T): T {
  if (typeof json !== 'string' || json.length === 0) return empty;
  try {
    return JSON.parse(json) as T;
  } catch {
    // A value that is not JSON is shown as nothing. The server sends the next one whole
    return empty;
  }
}

/** Each item with a key of its own, also when two of them read the same */
function keyed<T>(items: T[], text: (item: T) => string): [string, T][] {
  const seen = new Map<string, number>();
  return items.map((item) => {
    const words = text(item);
    const count = (seen.get(words) ?? 0) + 1;
    seen.set(words, count);
    return [`${words}#${count}`, item];
  });
}

function label(card: Card): string {
  if (card.kind === 'added') return card.newLabel;
  if (card.kind === 'removed' || card.oldLabel === card.newLabel) return card.oldLabel;
  return card.oldLabel && card.newLabel ? `${card.oldLabel} → ${card.newLabel}` : card.oldLabel || card.newLabel;
}

function signalText(signal: Signal): string {
  switch (signal.kind) {
    case 'notOut':
      return `“${signal.old}” taken out`;
    case 'notIn':
      return `“${signal.new}” put in`;
    case 'duty':
      return `“${signal.old}” became “${signal.new}”`;
    case 'pointer':
      return signal.new ? `still points at clause ${signal.old}, which is now clause ${signal.new}` : `still points at clause ${signal.old}, which is now another clause`;
    case 'under':
      return signal.old && signal.new ? `was under ${signal.old}, now under ${signal.new}` : 'now under another introduction';
    case 'term':
      return `“${signal.old}” became “${signal.new}”, a defined term`;
    case 'more':
      return `${signal.old} more`;
    default:
      return `${signal.old} → ${signal.new}`;
  }
}

/** A party as a sentence names it: "the Supplier", and in quote marks when the contract calls its parties "You" and "We" */
function named(party: string): string {
  return /^(you|we)$/i.test(party) ? `“${party}”` : `the ${party}`;
}

/** Whom a change favours, as the reader sees it: 'me', 'them', 'neither', or '' while nobody has said */
function side(note: Note | undefined, me: string): string {
  if (!note || note.refused || !note.text) return '';
  if (!note.favours) return 'neither';
  return me && note.favours === me ? 'me' : 'them';
}

/** The words of a clause with the ones that went or came marked */
function Marked({ line, tag }: { line: Line; tag: 'del' | 'ins' | 'span' }) {
  if (line.m.length === 0) return <>{line.t}</>;
  const parts: React.ReactNode[] = [];
  let at = 0;
  const Tag = tag;
  for (const [start, end] of line.m) {
    if (start < at) continue;
    if (start > at) parts.push(line.t.slice(at, start));
    parts.push(
      <Tag key={start} className={tag === 'span' ? 'rl-ref' : undefined}>
        {line.t.slice(start, end)}
      </Tag>,
    );
    at = end;
  }
  if (at < line.t.length) parts.push(line.t.slice(at));
  return <>{parts}</>;
}

function Cell({ line, tag }: { line: Line | undefined; tag: 'del' | 'ins' | 'span' }) {
  if (!line) return <div className="rl-cell is-empty" />;
  return (
    <div className={line.h ? 'rl-cell is-heading' : 'rl-cell'} {...PRIVATE}>
      <span className="rl-no">{line.l}</span>
      <p>
        <Marked line={line} tag={tag} />
      </p>
    </div>
  );
}

interface RowProps {
  row: number[];
  /** What the change of this line is, or nothing when it is none */
  kind: string;
  index: number;
  before: Line | undefined;
  after: Line | undefined;
  picked: boolean;
  dimmed: boolean;
  /** Whether this is the first line of its change, which carries the number */
  first: boolean;
  onPick: (id: number) => void;
}

const Row = memo(function Row({ row, kind, index, before, after, picked, dimmed, first, onPick }: RowProps) {
  const [, , change, quiet, moved] = row;
  const isChange = change > 0;

  // A clause that changed and moved has a line on each side: the old one closes the ribbon, the new one opens it
  const shape = !isChange ? (quiet > 0 || moved > 0 ? 'is-quiet' : 'is-same') : `is-change is-${kind === 'changed' && !after ? 'removed' : kind === 'changed' && !before ? 'added' : kind}`;
  const tag = quiet === 3 ? 'span' : undefined;
  return (
    <div
      className={`rl-row ${shape}${picked ? ' is-picked' : ''}${dimmed ? ' is-dimmed' : ''}${moved > 0 ? ' is-moved' : ''}`}
      data-row={index}
      data-change={isChange ? change : undefined}
      data-moved={moved > 0 ? moved : undefined}
      data-side={moved > 0 ? (before ? 'old' : 'new') : undefined}
      data-new={row[1] >= 0 ? row[1] : undefined}
      data-old={row[0] >= 0 ? row[0] : undefined}
      onClick={isChange ? () => onPick(change) : undefined}
    >
      <Cell line={before} tag={tag ?? 'del'} />
      <div className="rl-gut">
        {isChange && (
          <>
            <span className="rl-ribbon" aria-hidden="true" />
            {first && (
              <button type="button" className="rl-dot" aria-label={`Change ${change}`} aria-pressed={picked}>
                {change}
              </button>
            )}
          </>
        )}
        {!isChange && quiet > 0 && quiet < 4 && moved === 0 && <span className="rl-tick" aria-hidden="true" />}
      </div>
      <Cell line={after} tag={tag ?? 'ins'} />
    </div>
  );
});

/** The thread of a moved clause: out of the old column, along its edge past the numbers of the changes, and into the new column */
function thread(from: number, to: number): string {
  const way = to < from ? -1 : 1;
  const bend = Math.min(18, Math.abs(to - from) / 2);
  return `M0,${from} Q9,${from} 9,${from + way * bend} L9,${to - way * bend} Q9,${to} 22,${to} L64,${to}`;
}

interface Link {
  id: number;
  from: number;
  to: number;
}

/** The two versions side by side, a line for each clause, with the ribbon between them */
const Columns = memo(function Columns({ view, picked, shownIds, onPick }: { view: View; picked: number; shownIds: Set<number> | null; onPick: (id: number) => void }) {
  const bodyRef = useRef<HTMLDivElement>(null);
  const [links, setLinks] = useState<Link[]>([]);
  const [height, setHeight] = useState(0);
  const rows = useMemo(() => view.rows ?? [], [view]);
  const before = view.old ?? [];
  const after = view.new ?? [];
  const kinds = useMemo(() => new Map(view.changes.map((c) => [c.id, c.kind])), [view]);

  // A run of clauses that came or went together is one change with one number, on its first line
  const firsts = useMemo(() => {
    const seen = new Set<string>();
    return rows.map((row) => {
      // A clause that changed and moved has a line on each side, and its number on both
      const key = `${row[2]}${row[1] < 0 ? 'old' : row[0] < 0 ? 'new' : ''}`;
      return row[2] > 0 && !seen.has(key) && seen.add(key).size > 0;
    });
  }, [rows]);

  // A clause that moved has a line on each side. A thin thread in the gutter ties the two together
  useLayoutEffect(() => {
    const body = bodyRef.current;
    if (!body) return;
    const measure = () => {
      const top = body.getBoundingClientRect().top;
      const found = new Map<number, Link>();
      body.querySelectorAll<HTMLElement>('[data-moved]').forEach((element) => {
        const id = Number(element.dataset['moved']);
        const box = element.getBoundingClientRect();
        const middle = box.top - top + box.height / 2;
        const link = found.get(id) ?? { id, from: -1, to: -1 };
        if (element.dataset['side'] === 'old') link.from = middle;
        else link.to = middle;
        found.set(id, link);
      });
      setLinks([...found.values()].filter((l) => l.from >= 0 && l.to >= 0));
      setHeight(body.scrollHeight);
    };
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(body);
    return () => observer.disconnect();
  }, [rows]);

  return (
    <div className="rl-body" ref={bodyRef}>
      {rows.map((row, i) => (
        <Row
          key={`${row[0]}:${row[1]}`}
          row={row}
          kind={kinds.get(row[2]) ?? ''}
          index={i}
          before={row[0] >= 0 ? before[row[0]] : undefined}
          after={row[1] >= 0 ? after[row[1]] : undefined}
          picked={row[2] > 0 && row[2] === picked}
          dimmed={row[2] > 0 && shownIds !== null && !shownIds.has(row[2])}
          first={firsts[i]}
          onPick={onPick}
        />
      ))}
      {links.length > 0 && (
        <svg className="rl-threads" height={height} aria-hidden="true">
          {links.map((link) => (
            <g key={link.id}>
              <path d={thread(link.from, link.to)} />
              <circle cx="0" cy={link.from} r="2.5" />
              <circle cx="64" cy={link.to} r="2.5" />
            </g>
          ))}
        </svg>
      )}
    </div>
  );
});

function Hunks({ card }: { card: Card }) {
  return (
    <div className="rl-hunks" {...PRIVATE}>
      {keyed(card.hunks, (h) => `${h.old}→${h.new}`).map(([key, hunk]) => (
        <p key={key}>
          {hunk.old && <del>{hunk.old}</del>}
          {hunk.old && hunk.new && <span className="rl-arrow"> → </span>}
          {hunk.new && <ins>{hunk.new}</ins>}
        </p>
      ))}
    </div>
  );
}

interface ChangeProps {
  card: Card;
  note: Note | undefined;
  me: string;
  picked: boolean;
  pending: boolean;
  open: boolean;
  onPick: (id: number) => void;
  /** The explanations of the ready pair were written in advance by a person */
  sample: boolean;
  /** How the words of a link are said to be left out: to a reader, or to the owner who looks at the preview */
  reader: boolean;
  children?: React.ReactNode;
}

const Change = memo(function Change({ card, note, me, picked, pending, open, sample, reader, onPick, children }: ChangeProps) {
  const topic = note?.topic || card.topic;
  const favours = side(note, me);
  const many = card.parts > 1 ? ` · ${card.parts} paragraphs` : '';
  const what = card.kind === 'added' ? `New${many}` : card.kind === 'removed' ? `Taken out${many}` : card.moved ? 'Changed and moved' : '';
  return (
    <article className={`rl-card${picked ? ' is-picked' : ''}`} data-card={card.id} onClick={picked ? undefined : () => onPick(card.id)}>
      <header className="rl-card-head">
        <button type="button" className="rl-dot" aria-label={`Change ${card.id}`} aria-pressed={picked} onClick={() => onPick(card.id)}>
          {card.id}
        </button>
        <span className="rl-card-topic">{TOPIC_NAME[topic] ?? 'Other'}</span>
        <span className="rl-card-where" {...PRIVATE}>
          <b>{label(card)}</b>
          {card.heading}
        </span>
      </header>
      {(what || card.signals.length > 0) && (
        <div className="rl-signals" {...PRIVATE}>
          {what && <span className={`rl-signal is-${card.kind}`}>{what}</span>}
          {card.signals.map((signal) => (
            <span key={`${signal.kind}${signal.old}${signal.new}`} className="rl-signal">
              {signalText(signal)}
            </span>
          ))}
        </div>
      )}
      {note?.text ? (
        <p className="rl-say" {...PRIVATE}>
          {note.text}
        </p>
      ) : note?.refused === 'unchanged' ? (
        <p className="rl-quiet">The explanation names a number, a date or a name that did not change, so the link leaves it out.</p>
      ) : note?.refused ? (
        <p className="rl-quiet">An explanation was refused because {WHY[note.refused] ?? 'it failed a check'}. The words are shown as they changed.</p>
      ) : pending ? (
        <p className="rl-pending" role="status">
          <span className="rl-pulse" />
          Being explained
        </p>
      ) : (
        <p className="rl-quiet">{reader ? 'No explanation.' : 'No explanation. The words are shown as they changed.'}</p>
      )}
      {card.held && <p className="rl-quiet">The words of this change are not in the link: they went or came in one stretch with words that stayed the same.</p>}
      {open && <Hunks card={card} />}
      {note?.text && (
        <p className="rl-view">
          {sample ? 'Written in advance by a person' : 'AI’s view'}: {favours === 'neither' ? 'favours neither side' : favours === 'me' ? 'favours you' : `favours ${named(note.favours)}`}
          {note.weight ? ` · ${WEIGHT[note.weight] ?? ''}` : ''}
        </p>
      )}
      {children}
    </article>
  );
});

/** How a clause of the quiet list is named: by its labels, and by "moved" when it differs in something else as well */
function quietLabel(item: Quiet): string {
  const where = item.oldLabel && item.newLabel && item.oldLabel !== item.newLabel ? `${item.oldLabel} → ${item.newLabel}` : item.newLabel || item.oldLabel || '¶';
  return item.moved && item.kind !== 'moved' ? `${where} · moved` : where;
}

function QuietList({ quiet, count, onShow }: { quiet: Quiet[]; count: number; onShow?: (row: number, oldRow: number) => void }) {
  const kinds = ['moved', 'renumbered', 'reference', 'capitals', 'joined', 'formatting'].map((kind) => ({ kind, items: quiet.filter((q) => q.kind === kind) })).filter((k) => k.items.length > 0);
  if (count === 0) return null;
  return (
    <section className="rl-aside" id="rl-aside" aria-label="Set aside">
      <h2>Set aside · {count}</h2>
      <p className="rl-quiet">Code found only differences of place, number, layout or capital letters in these clauses. They are not counted as changes.</p>
      {kinds.map(({ kind, items }) => (
        <div key={kind} className="rl-aside-kind">
          <h3>
            {items.length} {QUIET_NAME[kind]?.[items.length === 1 ? 0 : 1]}
          </h3>
          <div className="rl-aside-items">
            {items.map((item) => (
              <button key={`${item.oldRow}:${item.row}`} type="button" className="rl-pill" onClick={() => onShow?.(item.row, item.oldRow)}>
                {quietLabel(item)}
              </button>
            ))}
          </div>
        </div>
      ))}
    </section>
  );
}

const RoomNode = memo(function RoomNode({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { view: viewJson, notes: notesJson, answer: answerJson } = props;
  const view = useMemo(() => parse<View | null>(viewJson, null), [viewJson]);
  const ownNotes = useMemo(() => parse<Notes>(notesJson, NO_NOTES), [notesJson]);
  const answer = useMemo(() => parse<Answer | null>(answerJson, null), [answerJson]);
  const isReader = props['reader'] === true;
  const isSample = props['sample'] === true;
  const isPreview = props['preview'] === true;
  const showing = Number(props['showing'] ?? 0);
  const state = String(props['state'] ?? '');
  const unexplained = Number(props['unexplained'] ?? 0);
  const asking = String(props['asking'] ?? '');
  const missing = String(props['missing'] ?? '');
  const saidMe = String(props['me'] ?? '');
  const serverPicked = Number(props['picked'] ?? 0);
  const pickId = props['pickId'] as string | undefined;
  const meId = props['meId'] as string | undefined;
  const children = node?.children ?? [];
  const slot = (i: number) => (children[i] ? context.renderChildren([children[i]]) : null);

  const notes = view?.notes ?? ownNotes;
  const noteOf = useMemo(() => new Map(notes.notes.map((n) => [n.id, n])), [notes]);
  const changes = useMemo(() => view?.changes ?? [], [view]);

  // The pick shows in the frame of the press. The server hears of it for the question field, and takes it back when the page turns to another comparison
  const [picked, setPicked] = useState(serverPicked);
  const [topic, setTopic] = useState('');
  const [favour, setFavour] = useState('');
  const [tab, setTab] = useState<'changes' | 'versions'>('changes');
  // The picks that this page has sent and the server has not answered yet. The server's pick is taken whenever it is anything else: it then belongs to another showing or was made elsewhere
  const [sent, setSent] = useState<number[]>([]);
  const [seen, setSeen] = useState({ serverPicked, viewJson, showing });
  if (seen.serverPicked !== serverPicked || seen.viewJson !== viewJson || seen.showing !== showing) {
    setSeen({ serverPicked, viewJson, showing });
    if (seen.viewJson !== viewJson || seen.showing !== showing) {
      setPicked(serverPicked);
      setSent([]);
      setTopic('');
      setFavour('');
    } else if (sent.includes(serverPicked)) {
      setSent(sent.slice(sent.indexOf(serverPicked) + 1));
    } else {
      setPicked(serverPicked);
      setSent([]);
    }
  }

  // The party that the reader chose counts only while this contract has it
  const me = view?.parties.includes(saidMe) ? saidMe : '';
  const docsRef = useRef<HTMLDivElement>(null);
  const railRef = useRef<HTMLDivElement>(null);
  const shownAtRef = useRef(-1000);

  const topicOf = useCallback((card: Card) => noteOf.get(card.id)?.topic || card.topic, [noteOf]);
  const counts = useMemo(() => {
    const found: Record<string, number> = {};
    for (const card of changes) found[topicOf(card)] = (found[topicOf(card)] ?? 0) + 1;
    return found;
  }, [changes, topicOf]);
  const sides = useMemo(() => {
    const found: Record<string, number> = { me: 0, them: 0, neither: 0 };
    for (const card of changes) {
      const s = side(noteOf.get(card.id), me);
      if (s) found[s] = (found[s] ?? 0) + 1;
    }
    return found;
  }, [changes, noteOf, me]);

  const shown = useMemo(() => changes.filter((card) => (!topic || topicOf(card) === topic) && (!favour || side(noteOf.get(card.id), me) === favour)), [changes, topic, favour, topicOf, noteOf, me]);
  const shownIds = useMemo(() => (shown.length === changes.length ? null : new Set(shown.map((c) => c.id))), [shown, changes]);

  const pick = useCallback(
    (id: number) => {
      setPicked(id);
      setSent((before) => [...before, id]);
      if (pickId) context.dispatchAction(pickId, id);
    },
    [context, pickId],
  );

  // The picked change comes into view in both places, unless the reader has just asked to see a clause of the quiet list
  useEffect(() => {
    if (picked === 0 || performance.now() - shownAtRef.current < 600) return;
    const smooth = window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth';
    // What is in view already stays where it is: only a change that is out of sight is brought to the middle
    const bring = (pane: HTMLElement | null, target: HTMLElement | null | undefined) => {
      if (!pane || !target) return;
      const [room, box] = [pane.getBoundingClientRect(), target.getBoundingClientRect()];
      if (box.top < room.top + 48 || box.bottom > room.bottom - Math.min(120, room.height / 4)) target.scrollIntoView({ behavior: smooth, block: 'center' });
    };
    const frame = requestAnimationFrame(() => {
      bring(docsRef.current, docsRef.current?.querySelector<HTMLElement>(`[data-change="${picked}"][data-new], [data-change="${picked}"]`));
      bring(railRef.current, railRef.current?.querySelector<HTMLElement>(`[data-card="${picked}"]`));
    });
    return () => cancelAnimationFrame(frame);
  }, [picked, tab]);

  // J and K, or the arrows, step through the changes that the filters leave. Keys that belong to a field, a button or an open dialog are left alone
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || shown.length === 0) return;
      const target = event.target;
      if (target instanceof Element && target.closest('input, textarea, select, button, a, [contenteditable="true"], [role="dialog"], [role="alertdialog"], [role="menu"]')) return;
      if (document.querySelector('[role="dialog"], [role="alertdialog"]')) return;
      const step = event.key === 'j' || event.key === 'ArrowDown' ? 1 : event.key === 'k' || event.key === 'ArrowUp' ? -1 : 0;
      if (step === 0) return;
      event.preventDefault();
      const at = shown.findIndex((c) => c.id === picked);
      const next = at < 0 ? (step > 0 ? 0 : shown.length - 1) : Math.min(shown.length - 1, Math.max(0, at + step));
      pick(shown[next].id);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [shown, picked, pick]);

  const showRow = useCallback((row: number, oldRow: number) => {
    shownAtRef.current = performance.now();
    setTab('versions');
    requestAnimationFrame(() => {
      const target = docsRef.current?.querySelector<HTMLElement>(row >= 0 ? `[data-new="${row}"]` : `[data-old="${oldRow}"]`);
      if (!target) return;
      target.scrollIntoView({ behavior: 'smooth', block: 'center' });
      target.classList.remove('is-flash');
      void target.offsetWidth;
      target.classList.add('is-flash');
    });
  }, []);

  const top = (
    <header className="rl-top">
      <div className="rl-brand" aria-label="Redline">
        Red<span>line</span>
      </div>
      {view && !isReader && !missing && (
        <div className="rl-names" title={`${view.oldName} → ${view.newName}`} {...PRIVATE}>
          <span>{view.oldName}</span>
          <i aria-hidden="true">→</i>
          <span>{view.newName}</span>
          {isSample && <em>sample</em>}
        </div>
      )}
      <div className="rl-top-actions">{slot(0)}</div>
    </header>
  );

  if (missing || !view) {
    return (
      <div className={`rl ${className ?? ''}`}>
        {top}
        <div className="rl-alert">{slot(3)}</div>
        <main className="rl-alone">
          {missing === 'opening' || (!missing && state !== 'comparing') ? (
            <p className="rl-quiet">Opening</p>
          ) : state === 'comparing' ? (
            <p className="rl-pending" role="status">
              <span className="rl-pulse" />
              Comparing the two versions
            </p>
          ) : (
            <>
              <h1>{missing === 'failed' ? 'This comparison can’t be read right now' : 'This comparison is private or gone'}</h1>
              <p className="rl-quiet">{missing === 'failed' ? 'Try again in a moment.' : 'The owner has not shared this comparison or has deleted it, or nobody opened it for 90 days.'}</p>
            </>
          )}
        </main>
      </div>
    );
  }

  const explained = notes.notes.filter((n) => n.text).length;
  const quietCount = view.quiet?.length ?? view.quietCount ?? 0;
  const isExplaining = state === 'explaining';
  const pickedCard = changes.find((c) => c.id === picked);

  const strip = (
    <section className="rl-strip" aria-label="Summary">
      <div className="rl-count">
        <b>{changes.length}</b>
        <span>{changes.length === 1 ? 'change' : 'changes'}</span>
      </div>
      <div className="rl-filters" role="group" aria-label="What the changes are about">
        {TOPICS.filter((t) => counts[t]).map((t) => (
          <button key={t} type="button" className={topic === t ? 'rl-chip is-on' : 'rl-chip'} aria-pressed={topic === t} onClick={() => setTopic(topic === t ? '' : t)}>
            {TOPIC_NAME[t]}
            <b>{counts[t]}</b>
          </button>
        ))}
      </div>
      {view.parties.length === 2 && explained > 0 && (
        <div className="rl-who" role="group" aria-label="Which party are you">
          <span>You are</span>
          {view.parties.map((party) => (
            <button
              key={party}
              type="button"
              className={me === party ? 'rl-chip is-on' : 'rl-chip'}
              aria-pressed={me === party}
              onClick={() => {
                setFavour('');
                if (meId) context.dispatchAction(meId, me === party ? '' : party);
              }}
            >
              {named(party)}
            </button>
          ))}
          {me && (
            <>
              <i aria-hidden="true" />
              {(['me', 'them', 'neither'] as const)
                .filter((s) => sides[s] > 0)
                .map((s) => (
                  <button key={s} type="button" className={favour === s ? 'rl-chip is-on' : 'rl-chip'} aria-pressed={favour === s} onClick={() => setFavour(favour === s ? '' : s)}>
                    {s === 'me' ? 'Favours you' : s === 'them' ? `Favours ${named(view.parties.find((p) => p !== me) ?? '')}` : 'Neither'}
                    <b>{sides[s]}</b>
                  </button>
                ))}
            </>
          )}
        </div>
      )}
      <div className="rl-strip-end">{slot(1)}</div>
    </section>
  );

  const facts: string[] = [];
  if (isExplaining) facts.push(`Explaining, ${explained} of ${changes.length - notes.left} so far`);
  if (notes.refused > 0) facts.push(`${notes.refused} ${notes.refused === 1 ? 'explanation was' : 'explanations were'} refused by the check`);
  if (!isExplaining && unexplained > 0) facts.push(`${unexplained} ${unexplained === 1 ? 'change has' : 'changes have'} no explanation`);
  if (notes.left > 0) facts.push(`Only the first ${changes.length - notes.left} changes are explained`);
  if (isPreview) facts.unshift('This is what somebody with the link will see: the words that went and came, and the explanations. Nothing else of the two versions. Press “Make the link” to share it');
  else if (isReader) facts.unshift('Somebody shared these changes with you. The two versions are not here, only the words that changed and what was written about them');
  if (isSample) facts.push('The explanations of this sample were written in advance by a person and passed the same check. For your own versions an AI writes them');

  const rail = (
    <div className="rl-rail" ref={railRef}>
      {(facts.length > 0 || shownIds !== null) && (
        <div className="rl-facts">
          {facts.map((fact) => (
            <p key={fact}>{fact}.</p>
          ))}
          {shownIds !== null && (
            <p>
              Showing {shown.length} of {changes.length}.{' '}
              <button
                type="button"
                className="rl-link"
                onClick={() => {
                  setTopic('');
                  setFavour('');
                }}
              >
                Show all
              </button>
            </p>
          )}
        </div>
      )}
      {changes.length === 0 && (
        <div className="rl-none">
          <h2>No change in the words</h2>
          <p className="rl-quiet">{quietCount > 0 ? 'Everything that differs is set aside below.' : 'The two versions say the same.'}</p>
        </div>
      )}
      {shown.map((card) => {
        const isPicked = card.id === picked;
        return (
          <Change key={card.id} card={card} note={noteOf.get(card.id)} me={me} picked={isPicked} pending={isExplaining && card.id <= changes.length - notes.left} open={isReader || isPicked} sample={isSample} reader={isReader} onPick={pick}>
            {isPicked && !isReader && (
              <div className="rl-ask" onClick={(event) => event.stopPropagation()}>
                {asking ? (
                  <p className="rl-pending" role="status">
                    <span className="rl-pulse" />
                    {asking === ' ' ? 'Hearing your question' : 'Reading the two versions of this clause'}
                  </p>
                ) : answer && answer.change === card.id ? (
                  <div className="rl-answer" {...PRIVATE}>
                    <h3>{answer.question}</h3>
                    {answer.sentences.length > 0 ? answer.sentences.map((s) => <p key={s}>{s}</p>) : <p className="rl-quiet">{answer.none ? 'The two versions of this clause don’t answer the question.' : 'The check refused every sentence of the answer.'}</p>}
                    {answer.refused > 0 && (
                      <p className="rl-quiet">
                        {answer.refused} {answer.refused === 1 ? 'sentence was' : 'sentences were'} refused by the check.
                      </p>
                    )}
                  </div>
                ) : null}
                {slot(2)}
              </div>
            )}
          </Change>
        );
      })}
      {!isReader && <QuietList quiet={view.quiet ?? []} count={quietCount} onShow={showRow} />}
      {isReader && quietCount > 0 && <p className="rl-quiet rl-foot">Clauses that only moved, were renumbered or were written differently, for example with other capital letters: {quietCount}.</p>}
      <p className="rl-quiet rl-foot">
        {isSample
          ? 'Not legal advice. Code compared the words. A person wrote the sentences of this sample in advance, and code checked their numbers, dates and names against the clause.'
          : 'Not legal advice. Code compared the words. An AI wrote the sentences, and code checked their numbers, dates and names against the clause. It can’t tell whether a sentence is fair. Whom a change favours is the AI’s view.'}
      </p>
    </div>
  );

  if (isReader) {
    return (
      <div className={`rl is-reader ${className ?? ''}`}>
        {top}
        <div className="rl-alert">{slot(3)}</div>
        {strip}
        <main className="rl-main">{rail}</main>
      </div>
    );
  }

  return (
    <div className={`rl ${className ?? ''}`} data-tab={tab}>
      {top}
      <div className="rl-alert">{slot(3)}</div>
      {strip}
      <nav className="rl-tabs" aria-label="View">
        <button type="button" className={tab === 'changes' ? 'is-on' : ''} onClick={() => setTab('changes')}>
          Changes
        </button>
        <button type="button" className={tab === 'versions' ? 'is-on' : ''} onClick={() => setTab('versions')}>
          Both versions
        </button>
      </nav>
      <main className="rl-main">
        <section className="rl-docs" ref={docsRef} aria-label="The two versions">
          <div className="rl-heads">
            <div>
              <span>Earlier</span>
              {view.oldName}
            </div>
            <div className="rl-keys" aria-hidden="true">
              {pickedCard ? `${shown.findIndex((c) => c.id === picked) + 1}/${shown.length}` : 'J K'}
            </div>
            <div>
              <span>Later</span>
              {view.newName}
            </div>
          </div>
          {state === 'comparing' ? (
            <p className="rl-pending rl-comparing" role="status">
              <span className="rl-pulse" />
              Comparing the two versions
            </p>
          ) : (
            <Columns view={view} picked={picked} shownIds={shownIds} onPick={pick} />
          )}
        </section>
        {rail}
      </main>
    </div>
  );
});

export function createRoomResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'redline-room' ? RoomNode : undefined);
}
