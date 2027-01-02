import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Answer, type Block, type DocTab, type Mark, type Note } from './types';
import './footnote.css';

const NO_NOTES: Note[] = [];

const WHY: Record<string, string> = {
  quote: 'a quote that is not in the documents',
  length: 'a quote too short or too long to prove anything',
  number: 'a number that is not in the quote as the sentence has it',
  date: 'a date that is not in the quote',
  name: 'a name that is not in the passage of the quote or in the question',
  shape: 'not being a plain sentence',
  tooMany: 'coming after the sixth sentence',
};

function parse<T>(json: unknown, empty: T): T {
  if (typeof json !== 'string' || json.length === 0) return empty;
  try {
    return JSON.parse(json) as T;
  } catch {
    // A value that is not JSON is shown as nothing. The server sends the next one whole
    return empty;
  }
}

function place(note: Note): string {
  return note.hasPages ? `p. ${note.page}` : `¶ ${note.paragraph}`;
}

/** Where a footnote's words stand. A reader of a link gets the document's name only when it was checked */
function where(note: Note): string {
  return note.docName ? `${note.docName} · ${place(note)}` : place(note);
}

/** What a feedback screenshot paints over: a person's own document and what was asked of it */
const PRIVATE = { 'data-ikon-private': '1' };

function refusedLine(answer: Answer): string {
  const count = answer.refused.reduce((sum, r) => sum + r.count, 0);
  if (count === 0) return '';
  const whys = answer.refused.map((r) => WHY[r.why] ?? 'failing a check');
  const reasons = whys.length === 1 ? whys[0] : `${whys.slice(0, -1).join(', ')} or ${whys[whys.length - 1]}`;
  return `${count} ${count === 1 ? 'sentence was' : 'sentences were'} refused for ${reasons}.`;
}

interface ParagraphProps {
  block: Block;
  index: number;
  marks: Mark[] | undefined;
  /** The lit footnote, when its words are in this paragraph. Otherwise 0, so that the paragraph is not drawn again */
  lit: number;
  pulse: number;
  onNote: (note: number) => void;
}

const Paragraph = memo(function Paragraph({ block, index, marks, lit, pulse, onNote }: ParagraphProps) {
  const parts: React.ReactNode[] = [];
  const own = marks ?? [];

  // Two footnotes may quote words that overlap. The text is cut at every edge, and a stretch carries each footnote that covers it
  const edges = [...new Set([0, block.t.length, ...own.flatMap((m) => [m.start, m.end])])].filter((e) => e >= 0 && e <= block.t.length).sort((a, b) => a - b);

  for (let i = 0; i + 1 < edges.length; i++) {
    const [start, end] = [edges[i], edges[i + 1]];
    const covering = own.filter((m) => m.start <= start && m.end >= end);
    if (covering.length === 0) {
      parts.push(block.t.slice(start, end));
      continue;
    }
    const isLit = covering.some((m) => m.note === lit);

    // A press goes to the footnote that is not lit yet, so that pressing again walks through all of them
    const next = covering.find((m) => m.note !== lit) ?? covering[0];
    parts.push(
      <mark key={`${start}-${isLit ? pulse : 0}`} className={isLit ? 'fn-mark is-lit' : 'fn-mark'} data-notes={covering.map((m) => m.note).join(' ')} onClick={() => onNote(next.note)}>
        {covering
          .filter((m) => m.first && m.start === start)
          .map((m) => (
            <sup key={m.note} className="fn-sup">
              {m.note}
            </sup>
          ))}
        {block.t.slice(start, end)}
      </mark>,
    );
  }

  return block.h ? (
    <h3 className="fn-heading" data-block={index}>
      {parts}
    </h3>
  ) : (
    <p className="fn-para" data-block={index}>
      {parts}
    </p>
  );
});

interface PaperProps {
  blocks: Block[];
  name: string;
  pages: number;
  notes: Note[];
  isPrivate: boolean;
  lit: number;
  pulse: number;
  onNote: (note: number) => void;
}

const Paper = memo(function Paper({ blocks, name, pages, notes, isPrivate, lit, pulse, onNote }: PaperProps) {
  const marks = useMemo(() => {
    const byBlock = new Map<number, Mark[]>();
    for (const note of notes) {
      note.spans.forEach((span, i) => {
        const list = byBlock.get(span.block) ?? [];
        list.push({ start: span.start, end: span.end, note: note.number, first: i === 0 });
        byBlock.set(span.block, list);
      });
    }
    for (const list of byBlock.values()) list.sort((a, b) => a.start - b.start);
    return byBlock;
  }, [notes]);

  const sheets = useMemo(() => {
    const found: { page: number; from: number; to: number }[] = [];
    blocks.forEach((block, i) => {
      const last = found[found.length - 1];
      if (last && last.page === block.p) last.to = i + 1;
      else found.push({ page: block.p, from: i, to: i + 1 });
    });
    return found;
  }, [blocks]);

  return (
    <article className="fn-paper" aria-label={name} {...(isPrivate ? PRIVATE : {})}>
      {sheets.map((sheet) => (
        <section key={sheet.page} className="fn-sheet">
          {pages > 1 && (
            <div className="fn-pageno" aria-hidden="true">
              {sheet.page} / {pages}
            </div>
          )}
          {blocks.slice(sheet.from, sheet.to).map((block, i) => {
            const index = sheet.from + i;
            const own = marks.get(index);
            return <Paragraph key={index} block={block} index={index} marks={own} lit={own?.some((m) => m.note === lit) ? lit : 0} pulse={pulse} onNote={onNote} />;
          })}
        </section>
      ))}
    </article>
  );
});

function Chip({ note, lit, onNote }: { note: Note | undefined; lit: boolean; onNote: (note: number) => void }) {
  if (!note) return null;
  return (
    <button type="button" className={lit ? 'fn-chip is-lit' : 'fn-chip'} aria-label={`Footnote ${note.number}: ${where(note)}`} aria-pressed={lit} onClick={() => onNote(note.number)}>
      {note.number}
    </button>
  );
}

const RoomNode = memo(function RoomNode({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { docs: docsJson, doc: docJson, answer: answerJson } = props;
  const docs = useMemo(() => parse<DocTab[]>(docsJson, []), [docsJson]);
  const blocks = useMemo(() => parse<Block[]>(docJson, []), [docJson]);
  const answer = useMemo(() => parse<Answer | null>(answerJson, null), [answerJson]);
  const docId = String(props['docId'] ?? '');
  const docName = String(props['docName'] ?? '');
  const docPages = Number(props['docPages'] ?? 0);
  const asking = String(props['asking'] ?? '');
  const adding = String(props['adding'] ?? '');
  const missing = String(props['missing'] ?? '');
  const isReader = props['reader'] === true;
  const isMine = props['mine'] === true;
  const hasMine = props['hasMine'] === true;
  const openId = props['openId'] as string | undefined;
  const shelfId = props['shelfId'] as string | undefined;
  const children = node?.children ?? [];
  const slot = (i: number) => (children[i] ? context.renderChildren([children[i]]) : null);

  // The footnote that the reader pressed, with the question it belongs to. A press for an earlier answer lights nothing in the next one
  const [picked, setPicked] = useState({ question: '', note: 0 });
  const [pulse, setPulse] = useState(0);
  const [side, setSide] = useState<'answer' | 'doc'>('answer');
  const docPaneRef = useRef<HTMLDivElement>(null);
  const passagesRef = useRef<HTMLDivElement>(null);
  const followedRef = useRef('');

  const notes = useMemo(() => answer?.notes ?? NO_NOTES, [answer]);
  const here = useMemo(() => notes.filter((n) => n.doc === docId), [notes, docId]);
  const question = answer?.question ?? '';

  // A new answer has its first footnote lit by itself, so the document is already at the words when the reader looks over.
  // Somebody who came by a link reads the question first
  const lit = notes.length === 0 ? 0 : picked.question === question && notes.some((n) => n.number === picked.note) ? picked.note : isReader ? 0 : 1;

  const open = useCallback(
    (id: string) => {
      // The open document can be pressed again while it has no text: it may not have been read
      if (openId && (id !== docId || blocks.length === 0)) context.dispatchAction(openId, id);
    },
    [context, openId, docId, blocks.length],
  );

  // Lights a footnote and brings its words into view. In somebody else's answer the words are in the list of passages
  const show = useCallback(
    (number: number, turn = true) => {
      const note = notes.find((n) => n.number === number);
      if (!note) return;
      setPicked({ question, note: number });
      setPulse((p) => p + 1);
      if (isReader) return;
      open(note.doc);
      if (turn) setSide('doc');
    },
    [notes, question, isReader, open],
  );

  // The document of a new answer's first footnote is opened once, when that footnote arrives
  const firstDoc = notes[0]?.doc ?? '';
  useEffect(() => {
    if (firstDoc.length === 0) {
      followedRef.current = '';
      return;
    }
    if (isReader || followedRef.current === question) return;
    followedRef.current = question;
    open(firstDoc);
  }, [question, firstDoc, isReader, open]);

  // The words come into view when they are lit, and again when their document has arrived
  useEffect(() => {
    if (lit === 0) return;
    const pane = isReader ? passagesRef.current : docPaneRef.current;
    const target = pane?.querySelector<HTMLElement>(isReader ? `[data-passage="${lit}"]` : `mark[data-notes~="${lit}"]`);
    if (!target || !pane) return;
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const off = () => {
      const [words, room] = [target.getBoundingClientRect(), pane.getBoundingClientRect()];
      return Math.abs(words.top + words.height / 2 - (room.top + room.height / 2));
    };

    // Words that are pages away are jumped to, and only the last stretch is a glide. Pages that were never on screen get
    // their real height as they pass, which moves the words, so a second look puts them in the middle
    const bring = () => {
      const isFar = off() > pane.clientHeight * 1.5;
      target.scrollIntoView({ behavior: reduce || isFar ? 'auto' : 'smooth', block: 'center' });
    };
    const frame = requestAnimationFrame(bring);
    const again = window.setTimeout(() => {
      if (off() > 60) target.scrollIntoView({ behavior: 'auto', block: 'center' });
    }, 700);
    return () => {
      cancelAnimationFrame(frame);
      window.clearTimeout(again);
    };
  }, [lit, pulse, blocks, isReader, side]);

  const top = (
    <header className="fn-top">
      <div className="fn-brand" aria-label="Footnote">
        Footnote<sup>1</sup>
      </div>
      <div className="fn-top-actions">{slot(0)}</div>
    </header>
  );

  if (missing) {
    return (
      <div className={`fn ${className ?? ''}`}>
        {top}
      <div className="fn-alert">{slot(4)}</div>
        <main className="fn-alone">
          {missing === 'opening' ? (
            <p className="fn-quiet">Opening the answer</p>
          ) : (
            <>
              <h1 className="fn-question">{missing === 'failed' ? 'This answer can’t be read right now' : 'This answer is private or gone'}</h1>
              <p className="fn-quiet">{missing === 'failed' ? 'Try again in a moment.' : 'Its owner has not shared it, or it has been deleted.'}</p>
            </>
          )}
        </main>
      </div>
    );
  }

  const isWaiting = asking.length > 0 && (answer === null || answer.isDone);
  const shownQuestion = isWaiting ? asking.trim() : question;
  const isWriting = isWaiting || (answer !== null && !answer.isDone);
  const says = answer !== null && !isWaiting && answer.sentences.length > 0;
  const saysNothing = answer !== null && !isWaiting && answer.isDone && answer.sentences.length === 0;

  // The search found no passage with a word of the question, and no model was asked. That is not the documents being silent
  const isUnread = saysNothing && answer.isUnread === true;
  const isPrivate = isMine || isReader;
  const refused = answer !== null && !isWaiting && answer.isDone ? refusedLine(answer) : '';

  const answerBody = (
    <div className="fn-answer-body" {...(isPrivate ? PRIVATE : {})}>
      {shownQuestion.length > 0 && <h1 className="fn-question">{shownQuestion}</h1>}
      {answer === null && !isWaiting && (
        <div className="fn-empty">
          <h1 className="fn-question">{isMine ? 'Ask your documents' : 'Ask these documents'}</h1>
          <p className="fn-quiet">Every sentence of the answer will point at the exact words it came from.</p>
        </div>
      )}
      {says && (
        <div className="fn-sentences">
          {answer.sentences.map((sentence) => {
            const note = notes.find((n) => n.number === sentence.note);
            return (
              <p key={`${sentence.note} ${sentence.text}`} className={sentence.note === lit ? 'fn-sentence is-lit' : 'fn-sentence'} onClick={() => show(sentence.note)}>
                {sentence.text.slice(0, sentence.text.lastIndexOf(' ') + 1)}
                <span className="fn-last">
                  {sentence.text.slice(sentence.text.lastIndexOf(' ') + 1)}
                  <Chip note={note} lit={sentence.note === lit} onNote={show} />
                </span>
              </p>
            );
          })}
        </div>
      )}
      {saysNothing && (
        <div className="fn-nothing">
          <p className="fn-nothing-line">{isUnread ? 'No passage has these words.' : refused ? 'No answer with proof.' : 'The documents don’t say.'}</p>
          <p className="fn-quiet">
            {isUnread
              ? 'Footnote looks for the words of your question in the documents and found none of them. Ask with the document’s own words.'
              : refused
                ? 'Footnote found no answer that it could prove with a quote.'
                : 'The passages that were read don’t answer this, and Footnote doesn’t guess. Other words may find other passages.'}
          </p>
        </div>
      )}
      {isWriting && (
        <p className="fn-writing" role="status">
          <span className="fn-dot" />
          {asking === ' ' ? 'Hearing your question' : says ? 'Checking the next sentence' : 'Reading the passages'}
        </p>
      )}
      {refused && <p className="fn-refused">{refused}</p>}
      {says && answer.isDone && !isReader && (
        <ol className="fn-notes" aria-label="Footnotes">
          {notes.map((note) => (
            <li key={note.number}>
              <button type="button" className={note.number === lit ? 'fn-note is-lit' : 'fn-note'} onClick={() => show(note.number)}>
                <span className="fn-note-no">{note.number}</span>
                <span className="fn-note-text">
                  <span className="fn-note-where">{where(note)}</span>
                  <span className="fn-note-quote">“{note.quote}”</span>
                </span>
              </button>
            </li>
          ))}
        </ol>
      )}
      <div className="fn-tools">{slot(2)}</div>
    </div>
  );

  if (isReader) {
    return (
      <div className={`fn ${className ?? ''}`}>
        {top}
      <div className="fn-alert">{slot(4)}</div>
        <main className="fn-reader" ref={passagesRef}>
          <div className="fn-reader-column">
            {answerBody}
            <h2 className="fn-label">Quoted words</h2>
            {notes.map((note) => (
              <section key={note.number} className={note.number === lit ? 'fn-passage is-lit' : 'fn-passage'} data-passage={note.number}>
                <div className="fn-passage-head">
                  <span className="fn-note-no">{note.number}</span>
                  <span className="fn-note-where">{where(note)}</span>
                </div>
                <p className="fn-para" {...PRIVATE}>
                  <mark key={note.number === lit ? pulse : 0} className={note.number === lit ? 'fn-mark is-lit' : 'fn-mark'}>
                    {note.quote}
                  </mark>
                </p>
              </section>
            ))}
          </div>
        </main>
      </div>
    );
  }

  return (
    <div className={`fn ${className ?? ''}`} data-side={side}>
      {top}
      <div className="fn-alert">{slot(4)}</div>
      <nav className="fn-sides" aria-label="View">
        <button type="button" className={side === 'answer' ? 'is-on' : ''} onClick={() => setSide('answer')}>
          Answer
        </button>
        <button type="button" className={side === 'doc' ? 'is-on' : ''} onClick={() => setSide('doc')}>
          Document
        </button>
      </nav>
      <main className="fn-room">
        <section className="fn-doc" aria-label="Document">
          <div className="fn-shelf">
            {hasMine && (
              <div className="fn-switch" role="group" aria-label="Which documents">
                <button type="button" className={isMine ? 'is-on' : ''} onClick={() => shelfId && context.dispatchAction(shelfId, true)}>
                  Yours
                </button>
                <button type="button" className={!isMine ? 'is-on' : ''} onClick={() => shelfId && context.dispatchAction(shelfId, false)}>
                  Samples
                </button>
              </div>
            )}
            <div className="fn-tabs" role="tablist" aria-label="Documents">
              {docs.map((doc) => (
                <button key={doc.id} type="button" role="tab" aria-selected={doc.id === docId} className={doc.id === docId ? 'fn-tab is-on' : 'fn-tab'} onClick={() => open(doc.id)}>
                  {doc.name}
                  {notes.some((n) => n.doc === doc.id) && <span className="fn-tab-dot" aria-label="quoted in the answer" />}
                </button>
              ))}
            </div>
            <div className="fn-shelf-tools">{slot(1)}</div>
          </div>
          <div key={docId} className="fn-doc-scroll" ref={docPaneRef}>
            {adding ? (
              <div className="fn-reading" role="status">
                <span className="fn-dot" />
                Reading {adding}
              </div>
            ) : blocks.length > 0 ? (
              <Paper blocks={blocks} name={docName} pages={docPages} notes={here} isPrivate={isMine} lit={lit} pulse={pulse} onNote={(n) => show(n, false)} />
            ) : docId ? (
              <div className="fn-paper is-loading" aria-hidden="true">
                <div className="fn-sheet">
                  {[82, 96, 91, 64, 0, 94, 88, 97, 52].map((w) => (
                    <div key={w} className="fn-skeleton" style={{ width: `${w}%` }} />
                  ))}
                </div>
              </div>
            ) : null}
          </div>
        </section>
        <section className="fn-answer" aria-label="Answer">
          <div className="fn-answer-scroll">{answerBody}</div>
          <div className="fn-composer">{slot(3)}</div>
        </section>
      </main>
    </div>
  );
});

export function createRoomResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'footnote-room' ? RoomNode : undefined);
}
