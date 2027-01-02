import { memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode, type RefObject } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type CardView, type Line, type MessageView, type Support, type ThreadView } from './types';
import './cleardesk.css';

const LANES = [
  { name: 'Answer today', short: 'Today' },
  { name: 'This week', short: 'Week' },
  { name: 'Waiting on them', short: 'Waiting' },
  { name: 'For information', short: 'Info' },
  { name: 'No reply needed', short: 'None' },
];

const STRUCK: Record<string, string> = {
  Number: 'a number that is not in the mail or your note',
  Date: 'a date or a day that is not in the mail or your note, or that means another day now',
  Name: 'a name that is neither in the mail nor in your note',
  Promise: 'it speaks for you, and neither the mail nor your note is about that',
  Unbacked: 'most of its words are not the mail’s or your note’s',
  Address: 'a link, an address or a phone number',
  Shape: 'not a plain sentence',
  TooMany: 'one sentence too many',
};

const BY: Record<string, string> = { code: 'by a rule', ai: 'the AI’s pick', moved: 'moved by a rule', you: 'your pick' };

const NO_CARDS: CardView[] = [];

/** What a feedback screenshot paints over: a person's own mail */
const PRIVATE = { 'data-ikon-private': '1' };

function parse<T>(json: unknown, empty: T): T {
  if (typeof json !== 'string' || json.length === 0) return empty;
  try {
    return JSON.parse(json) as T;
  } catch {
    // A value that is not JSON is shown as nothing. The server sends the next one whole
    return empty;
  }
}

function days(count: number): string {
  return count === 1 ? '1 day' : `${count} days`;
}

const NARROW = '(max-width: 899px)';

function useNarrow(): boolean {
  return useSyncExternalStore(
    (changed) => {
      const query = window.matchMedia(NARROW);
      query.addEventListener('change', changed);
      return () => query.removeEventListener('change', changed);
    },
    () => window.matchMedia(NARROW).matches,
    () => false,
  );
}

/** Cards glide to where they now are: from the pile when they are new, from their old place when they moved */
function useGlide(root: RefObject<HTMLElement | null>, pile: RefObject<HTMLElement | null>, signature: string) {
  const beforeRef = useRef(new Map<string, DOMRect>());

  useLayoutEffect(() => {
    const board = root.current;
    if (!board) return;
    const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const now = new Map<string, DOMRect>();
    const from = pile.current?.getBoundingClientRect();
    const view = board.getBoundingClientRect();
    let dealt = 0;

    board.querySelectorAll<HTMLElement>('[data-card]').forEach((card) => {
      // A glide that is still under way would be measured half way
      card.getAnimations().forEach((a) => a.cancel());
      const id = card.dataset['card'] ?? '';
      const rect = card.getBoundingClientRect();
      now.set(id, rect);
      if (still || rect.bottom < view.top - 80 || rect.top > view.bottom + 80) return;
      const was = beforeRef.current.get(id);

      if (was) {
        const [dx, dy] = [was.left - rect.left, was.top - rect.top];
        if (Math.abs(dx) > 2 || Math.abs(dy) > 2) {
          card.animate([{ transform: `translate(${dx}px, ${dy}px)` }, { transform: 'none' }], { duration: 420, easing: 'cubic-bezier(0.2, 0.8, 0.2, 1)' });
        }
      } else if (from) {
        const [dx, dy] = [from.left + from.width / 2 - (rect.left + rect.width / 2), from.top - rect.top];
        card.animate(
          [
            { transform: `translate(${dx}px, ${dy}px) scale(0.4)`, opacity: 0 },
            { transform: 'none', opacity: 1 },
          ],
          { duration: 480, delay: Math.min(dealt++ * 16, 560), easing: 'cubic-bezier(0.2, 0.8, 0.2, 1)', fill: 'backwards' },
        );
      }
    });

    beforeRef.current = now;
  }, [root, pile, signature]);
}

interface Mark {
  start: number;
  end: number;
}

/** The words of a message. Those that back the selected sentence are highlighted */
const Words = memo(function Words({ text, marks, pulse }: { text: string; marks: Mark[]; pulse: number }) {
  if (marks.length === 0) return <>{text}</>;
  const parts: ReactNode[] = [];
  let at = 0;

  for (const mark of [...marks].sort((a, b) => a.start - b.start)) {
    const [start, end] = [Math.max(mark.start, at), Math.min(mark.end, text.length)];
    if (end <= start) continue;
    parts.push(text.slice(at, start));
    parts.push(
      <mark key={`${start}-${pulse}`} className="cd-mark" data-lit="1">
        {text.slice(start, end)}
      </mark>,
    );
    at = end;
  }

  parts.push(text.slice(at));
  return <>{parts}</>;
});

function Message({ message, index, marks, pulse, isPrivate }: { message: MessageView; index: number; marks: Mark[]; pulse: number; isPrivate: boolean }) {
  return (
    <article className={message.mine ? 'cd-message is-mine' : 'cd-message'} data-message={index}>
      <header className="cd-from">
        <span className="cd-from-name" {...(isPrivate ? PRIVATE : {})}>
          {message.mine ? 'You' : message.name || message.email || 'Unknown sender'}
        </span>
        {message.email && (
          <span className={message.flagged ? 'cd-from-mail is-flagged' : 'cd-from-mail'} {...(isPrivate ? PRIVATE : {})}>
            {message.email}
          </span>
        )}
        <span className="cd-from-when">{message.when}</span>
      </header>
      {(message.to || message.cc) && (
        <p className="cd-to" {...(isPrivate ? PRIVATE : {})}>
          to {message.to || 'nobody named'}
          {message.cc ? ` · copy to ${message.cc}` : ''}
        </p>
      )}
      {message.replyTo && (
        <p className="cd-warn-line" {...(isPrivate ? PRIVATE : {})}>
          A reply would go to {message.replyTo}
        </p>
      )}
      <p className="cd-text" {...(isPrivate ? PRIVATE : {})}>
        {message.text.length > 0 ? <Words text={message.text} marks={marks} pulse={pulse} /> : <span className="cd-quiet">This message has no words of its own.</span>}
      </p>
      {message.cut && <p className="cd-quiet">The rest of this message was too long to keep.</p>}
      {message.trimmed && <p className="cd-quiet">Earlier mail under this one was left out.</p>}
      {message.files.length > 0 && (
        <ul className="cd-files" aria-label="Attachments, not opened">
          {message.files.map((file) => (
            <li key={file.key} className="cd-file" {...(isPrivate ? PRIVATE : {})}>
              {file.name} · {file.size} · not opened
            </li>
          ))}
        </ul>
      )}
    </article>
  );
}

function Card({ card, isOpen, isPrivate, onOpen }: { card: CardView; isOpen: boolean; isPrivate: boolean; onOpen: (id: string) => void }) {
  const state = card.done ? ' is-done' : '';
  return (
    <button
      type="button"
      data-card={card.id}
      className={`cd-card${isOpen ? ' is-open' : ''}${state}${card.flagged ? ' is-flagged' : ''}`}
      aria-pressed={isOpen}
      aria-label={`${card.who}: ${card.subject}${card.done ? ', done' : ''}`}
      onClick={() => onOpen(card.id)}
    >
      <span className="cd-card-top">
        <span className="cd-card-who" {...(isPrivate ? PRIVATE : {})}>
          {card.who}
        </span>
        <span className="cd-card-tag">{card.done ? '✓' : card.flagged ? '!' : card.open > 0 ? `${card.open} to pick` : card.lane < 3 && card.days > 0 ? `${card.days}d` : ''}</span>
      </span>
      <span className="cd-card-subject" {...(isPrivate ? PRIVATE : {})}>
        {card.subject}
      </span>
    </button>
  );
}

function choiceLabels(line: Line): { yes: string; other: string } {
  const kind = line.choice?.kind ?? '';
  const what = line.choice?.what ?? '';
  return {
    yes: kind === 'promise' ? 'Say this' : what ? `Yes to ${what}` : 'Yes',
    other: kind === 'meeting' ? 'Another time' : kind === 'price' || kind === 'promise' ? 'Not yet' : 'Can’t confirm',
  };
}

const DeskNode = memo(function DeskNode({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { board: boardJson, thread: threadJson } = props;
  const cards = useMemo(() => parse<CardView[]>(boardJson, NO_CARDS), [boardJson]);
  const thread = useMemo(() => parse<ThreadView | null>(threadJson, null), [threadJson]);
  const isMine = props['mine'] === true;
  const hasMine = props['hasMine'] === true;
  const adding = Number(props['adding'] ?? 0);
  const isSorting = props['sorting'] === true;
  const asOf = String(props['asOf'] ?? '');
  const notice = String(props['notice'] ?? '');
  const openId = props['openId'] as string | undefined;
  const doneId = props['doneId'] as string | undefined;
  const moveId = props['moveId'] as string | undefined;
  const pickId = props['pickId'] as string | undefined;
  const liftId = props['liftId'] as string | undefined;
  const deskId = props['deskId'] as string | undefined;
  const children = node?.children ?? [];
  const slot = (i: number) => (children[i] ? context.renderChildren([children[i]]) : null);
  const isNarrow = useNarrow();

  const boardRef = useRef<HTMLDivElement>(null);
  const pileRef = useRef<HTMLDivElement>(null);
  const threadRef = useRef<HTMLDivElement>(null);
  const draftRef = useRef<HTMLElement>(null);
  const [side, setSide] = useState<'lanes' | 'thread'>('lanes');
  const [tab, setTab] = useState(0);
  const [lit, setLit] = useState<{ thread: string; line: number; fact: Support | null }>({ thread: '', line: -1, fact: null });
  const [pulse, setPulse] = useState(0);
  const [copied, setCopied] = useState('');

  // The cards that a model has read or that code placed. What still waits for the model is the pile
  const { lanes, toRead, left, order } = useMemo(() => {
    const sorted: CardView[][] = LANES.map(() => []);
    let unread = 0;

    cards.forEach((card) => {
      if (card.state === 'waiting' || card.state === 'reading') unread++;
      else sorted[Math.min(Math.max(card.lane, 0), 4)]?.push(card);
    });

    sorted.forEach((lane, i) => lane.sort((a, b) => Number(a.done) - Number(b.done) || (i < 2 ? b.days - a.days : 0)));
    return {
      lanes: sorted,
      toRead: unread,
      left: (sorted[0]?.filter((c) => !c.done).length ?? 0) + (sorted[1]?.filter((c) => !c.done).length ?? 0),
      order: sorted.flat(),
    };
  }, [cards]);

  const signature = useMemo(() => lanes.map((lane) => lane.map((c) => c.id).join(',')).join('|') + (isNarrow ? `n${tab}` : ''), [lanes, isNarrow, tab]);
  useGlide(boardRef, pileRef, signature);

  const open = useCallback(
    (id: string) => {
      if (openId) context.dispatchAction(openId, id);
      setSide('thread');
    },
    [context, openId],
  );

  const threadId = thread?.id ?? '';
  const lines = thread?.draft?.lines;

  // In a conversation that was just opened, the first sentence with backing is selected by itself, so the words that back it are highlighted from the start
  const firstBacked = useMemo(() => (lines ?? []).findIndex((l) => l.struck === null && l.support.some((s) => s.message >= 0)), [lines]);
  const litLine = lit.thread === threadId ? lit.line : firstBacked;
  const litFact = lit.thread === threadId ? lit.fact : null;

  const light = useCallback(
    (line: number, fact: Support | null = null) => {
      setLit({ thread: threadId, line, fact });
      setPulse((p) => p + 1);
    },
    [threadId],
  );

  const marks = useMemo(() => {
    const found = new Map<number, Mark[]>();
    const lighted = litFact ? [litFact] : (lines?.[litLine]?.support ?? []);
    for (const support of lighted) {
      if (support.message < 0) continue;
      found.set(support.message, [...(found.get(support.message) ?? []), { start: support.start, end: support.end }]);
    }
    return found;
  }, [lines, litLine, litFact]);

  // The words come into view when they are lit
  useEffect(() => {
    const pane = threadRef.current;
    const target = pane?.querySelector<HTMLElement>('mark[data-lit]');
    if (!pane || !target) return;
    const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const frame = requestAnimationFrame(() => {
      const [words, room] = [target.getBoundingClientRect(), pane.getBoundingClientRect()];
      if (words.top < room.top + 40 || words.bottom > room.bottom - 40) target.scrollIntoView({ behavior: still ? 'auto' : 'smooth', block: 'center' });
    });
    return () => cancelAnimationFrame(frame);
  }, [marks, pulse, threadId]);

  const setDone = useCallback(
    (id: string, done: boolean) => {
      if (doneId) context.dispatchAction(doneId, `${id}|${done ? 1 : 0}`);
    },
    [context, doneId],
  );

  const move = useCallback(
    (id: string, lane: number | null) => {
      if (moveId) context.dispatchAction(moveId, `${id}|${lane === null ? '' : ['Today', 'Week', 'Waiting', 'Info', 'None'][lane]}`);
    },
    [context, moveId],
  );

  const pick = useCallback(
    (index: number, value: string, mark: string) => {
      if (pickId && threadId) context.dispatchAction(pickId, `${threadId}|${index}|${value}|${mark}`);
    },
    [context, pickId, threadId],
  );

  const lift = useCallback(
    (isLifted: boolean) => {
      if (liftId && threadId) context.dispatchAction(liftId, `${threadId}|${isLifted ? 1 : 0}`);
    },
    [context, liftId, threadId],
  );

  const letter = thread?.draft?.letter ?? '';
  const copy = useCallback(() => {
    if (letter.length === 0) return;
    navigator.clipboard.writeText(letter).then(
      () => setCopied(letter),
      // The browser refused the clipboard. The draft is on the page to select by hand
      () => setCopied('!'),
    );
  }, [letter]);

  const step = useCallback(
    (by: number) => {
      if (order.length === 0) return;
      const at = order.findIndex((c) => c.id === threadId);
      const next = order[(at + by + order.length) % order.length];
      if (next) open(next.id);
    },
    [order, threadId, open],
  );

  // Keyboard shortcuts. They do nothing while somebody types
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement | null;
      if (e.metaKey || e.ctrlKey || e.altKey || target?.closest('input, textarea, select, [contenteditable="true"], [role="dialog"]')) return;
      const key = e.key.toLowerCase();
      if (key === 'j' || key === 'arrowdown') step(1);
      else if (key === 'k' || key === 'arrowup') step(-1);
      else if (key === 'e' && thread) setDone(thread.id, !thread.done);
      else if (key === 'c') copy();
      else if (key >= '1' && key <= '5' && thread) move(thread.id, Number(key) - 1);
      else return;
      e.preventDefault();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [step, setDone, copy, move, thread]);

  const top = (
    <header className="cd-top">
      <div className="cd-brand" aria-label="Clear Desk">
        <span className="cd-brand-mark" aria-hidden="true">
          {LANES.map((lane, i) => (
            <i key={lane.short} data-lane={i} />
          ))}
        </span>
        <span className="cd-brand-name">Clear Desk</span>
      </div>
      {hasMine && (
        <div className="cd-switch" role="tablist" aria-label="Which mail">
          {[false, true].map((mine) => (
            <button key={String(mine)} type="button" role="tab" aria-selected={isMine === mine} className={isMine === mine ? 'is-on' : ''} onClick={() => deskId && context.dispatchAction(deskId, mine)}>
              {mine ? 'Yours' : 'Sample'}
            </button>
          ))}
        </div>
      )}
      <div ref={pileRef} className="cd-count" role="status" aria-label={`${left} left to answer`}>
        <span key={left} className="cd-count-number">
          {left}
        </span>
        <span className="cd-count-label">left to answer</span>
        {(toRead > 0 || adding > 0) && (
          <span className="cd-count-reading">
            <span className="cd-dot" />
            {adding > 0 ? 'Reading your mail' : `${toRead} to read`}
          </span>
        )}
      </div>
      <div className="cd-top-actions">{slot(0)}</div>
    </header>
  );

  const board = (
    <section className="cd-board" aria-label="Lanes" ref={boardRef}>
      {isNarrow && (
        <div className="cd-tabs" role="tablist" aria-label="Lanes">
          {LANES.map((lane, i) => (
            <button key={lane.short} type="button" role="tab" aria-selected={tab === i} aria-label={`${lane.name}, ${lanes[i]?.length ?? 0}`} className={tab === i ? 'cd-tab is-on' : 'cd-tab'} data-lane={i} onClick={() => setTab(i)}>
              <span className="cd-tab-count">{lanes[i]?.length ?? 0}</span>
              <span className="cd-tab-name">{lane.short}</span>
            </button>
          ))}
        </div>
      )}
      <div className="cd-lanes">
        {LANES.map((lane, i) =>
          isNarrow && tab !== i ? null : (
            <div key={lane.short} className="cd-lane" data-lane={i} role="group" aria-label={`${lane.name}, ${lanes[i]?.length ?? 0} conversations`}>
              <h2 className="cd-lane-head">
                <span className="cd-lane-dot" />
                <span className="cd-lane-name">{lane.name}</span>
                <span className="cd-lane-count">{lanes[i]?.length ?? 0}</span>
              </h2>
              <div className="cd-lane-cards">
                {(lanes[i] ?? []).map((card) => (
                  <Card key={card.id} card={card} isOpen={card.id === threadId} isPrivate={isMine} onOpen={open} />
                ))}
                {(lanes[i]?.length ?? 0) === 0 && <p className="cd-lane-empty">{toRead > 0 || isSorting ? 'Filling' : 'Clear'}</p>}
              </div>
            </div>
          ),
        )}
      </div>
      <div className="cd-under">
        <div className="cd-under-tools">{slot(3)}</div>
        <p className="cd-keys">
          {isMine ? `Waits counted to today, ${asOf}` : `An invented mailbox, on ${asOf}`}
          {isNarrow ? '' : ' · J K move · E done · C copy · 1 to 5 lane'}
        </p>
      </div>
      {notice && <p className="cd-notice">{notice}</p>}
    </section>
  );

  const facts = thread?.facts;
  const struck = lines?.filter((l) => l.struck !== null).length ?? 0;
  const openChoices = lines?.filter((l) => l.struck === null && l.choice !== null && l.pick !== 'yes' && l.pick !== 'other' && l.pick !== 'out').length ?? 0;

  const threadPane = thread && facts && (
    <section className="cd-thread" aria-label="Conversation">
      <div className="cd-thread-head">
        <div className="cd-thread-title">
          <h1 {...(isMine ? PRIVATE : {})}>{thread.subject}</h1>
          <div className="cd-thread-acts">
            <div className="cd-move" role="group" aria-label="Lane">
              {LANES.map((lane, i) => (
                <button key={lane.short} type="button" data-lane={i} className={thread.lane === i ? 'is-on' : ''} aria-pressed={thread.lane === i} aria-label={`Put in ${lane.name}`} title={lane.name} onClick={() => move(thread.id, i)} />
              ))}
            </div>
            <button type="button" className={thread.done ? 'cd-done is-on' : 'cd-done'} aria-pressed={thread.done} onClick={() => setDone(thread.id, !thread.done)}>
              {thread.done ? 'Done ✓' : 'Done'}
            </button>
          </div>
        </div>
        <p className="cd-why" data-lane={thread.lane}>
          <span className="cd-lane-dot" />
          <strong>{LANES[thread.lane]?.name}</strong>
          <span className="cd-why-by">{BY[thread.by] ?? ''}</span>
          {!facts.suspicion && (
            <span className="cd-why-text" {...(isMine ? PRIVATE : {})}>
              {thread.why}
            </span>
          )}
          {thread.by === 'you' && (
            <button type="button" className="cd-link" onClick={() => move(thread.id, null)}>
              Put back
            </button>
          )}
        </p>
        {thread.unsaved && (
          <p className="cd-warn-line" role="status">
            The last change to this conversation couldn’t be saved. It is saved with your next change; if your mail is gone when you come back, add it again.
          </p>
        )}
        {facts.suspicion && (
          <p className="cd-suspect" role="alert" {...(isMine ? PRIVATE : {})}>
            {facts.suspicion}. Clear Desk writes no reply to it until you have looked.{' '}
            <button type="button" className="cd-link" onClick={() => lift(true)}>
              This is fine
            </button>
          </p>
        )}
        {thread.lifted && (
          <p className="cd-warn-line" {...(isMine ? PRIVATE : {})}>
            You said this is fine. It was flagged: {thread.lifted}.{' '}
            <button type="button" className="cd-link" onClick={() => lift(false)}>
              Flag it again
            </button>
          </p>
        )}
        {thread.cautions.map((caution) => (
          <p key={caution} className="cd-warn-line" {...(isMine ? PRIVATE : {})}>
            {caution}
          </p>
        ))}
        <ul className="cd-facts" aria-label="Facts worked out by code">
          <li>{facts.waiting === 'OnYou' ? (facts.days === 0 ? 'Waiting on you less than a day' : `Waiting on you ${days(facts.days)}`) : facts.waiting === 'OnThem' ? (facts.days === 0 ? 'You wrote last, less than a day ago' : `You wrote last, ${days(facts.days)} ago`) : 'Sent by a program'}</li>
          {facts.question && (
            <li>
              <button type="button" className={litFact === facts.question ? 'is-on' : ''} onClick={() => light(-1, facts.question)}>
                {facts.asked ? 'Asks you something' : 'Asks something'}
              </button>
            </li>
          )}
          {facts.deadline && <li className="is-warm">Deadline {facts.deadline}</li>}
          {facts.onlyCopy && <li>Only in copy</li>}
          {facts.unaddressed && <li>Not addressed to you by name</li>}
          {facts.stranger && <li>No other mail from this sender’s domain</li>}
          {facts.bulk && <li>Newsletter or list</li>}
          {facts.robot && !facts.bulk && <li>Automatic</li>}
          {[...facts.dates, ...facts.amounts].map((mention) => (
            <li key={`${mention.message}-${mention.start}`}>
              <button type="button" className={litFact === mention ? 'is-on' : ''} onClick={() => light(-1, mention)} {...(isMine ? PRIVATE : {})}>
                {mention.words}
              </button>
            </li>
          ))}
          {facts.attachments > 0 && <li>{facts.attachments === 1 ? '1 file, not opened' : `${facts.attachments} files, not opened`}</li>}
          <li>{facts.messages === 1 ? '1 message' : `${facts.messages} messages`}</li>
        </ul>
      </div>
      <div className="cd-messages" ref={threadRef}>
        {thread.messages.map((message, i) => (
          <Message key={message.key} message={message} index={i} marks={marks.get(i) ?? []} pulse={pulse} isPrivate={isMine} />
        ))}
      </div>
    </section>
  );

  const draft = thread?.draft;
  const draftPane = thread && facts && (
    <section className="cd-draft" aria-label="Draft reply" ref={draftRef}>
      <div className="cd-draft-scroll">
        {thread.state === 'reading' || thread.state === 'waiting' ? (
          <p className="cd-status" role="status">
            <span className="cd-dot" />
            The AI is reading this conversation
          </p>
        ) : thread.drafting ? (
          <p className="cd-status" role="status">
            <span className="cd-dot" />
            Writing a draft and checking each sentence
          </p>
        ) : draft && draft.lines.length > 0 ? (
          <>
            <p className="cd-draft-to" {...(isMine ? PRIVATE : {})}>
              Draft to {draft.to} · not sent
            </p>
            <div className="cd-letter" {...(isMine ? PRIVATE : {})}>
              <p className="cd-letter-edge">{draft.greeting}</p>
              {draft.lines.map((line, i) => {
                if (line.struck !== null) {
                  return (
                    <p key={line.mark} className="cd-line is-struck">
                      <s>{line.text}</s>
                      <span className="cd-line-why">Struck out: {STRUCK[line.struck] ?? 'it failed a check'}</span>
                    </p>
                  );
                }

                const isLit = litLine === i && litFact === null;
                const backed = line.support.filter((s) => s.words.length > 0);

                if (line.choice) {
                  const labels = choiceLabels(line);
                  const shown = line.pick === 'other' ? line.choice.other : line.text;
                  return (
                    <div key={line.mark} className={`cd-line cd-choice${isLit ? ' is-lit' : ''}${line.pick === 'out' ? ' is-out' : ''}`} onClick={() => light(i)}>
                      <p className="cd-choice-label">
                        Your choice
                        {line.pick === 'yes' && line.choice.isYes ? ' · your note says yes, so it is in' : line.pick === 'yes' || line.pick === 'other' ? '' : line.pick === 'out' ? ' · left out' : ' · left out until you pick'}
                      </p>
                      <p className="cd-choice-text">{shown}</p>
                      <div className="cd-choice-picks" role="group" aria-label="Your choice">
                        {[
                          ['yes', labels.yes],
                          ['other', labels.other],
                          ['out', 'Leave out'],
                        ].map(([value, label]) => (
                          <button key={value} type="button" className={line.pick === value ? 'is-on' : ''} aria-pressed={line.pick === value} onClick={() => pick(i, value ?? 'out', line.mark)}>
                            {label}
                          </button>
                        ))}
                      </div>
                    </div>
                  );
                }

                return (
                  <p key={line.mark} className={isLit ? 'cd-line is-lit' : 'cd-line'} onClick={() => light(i)}>
                    {line.text}
                    {backed.length > 0 && (
                      <button type="button" className="cd-chip" aria-pressed={isLit} aria-label={`Show the words that back sentence ${i + 1}`} onClick={() => light(i)}>
                        {backed.length}
                      </button>
                    )}
                  </p>
                );
              })}
              <p className="cd-letter-edge cd-letter-sign">{draft.signOff}</p>
            </div>
            {litFact === null && (lines?.[litLine]?.support.length ?? 0) > 0 && (
              <ul className="cd-support" aria-label="The words that back the lit sentence">
                {(lines?.[litLine]?.support ?? []).map((support) => (
                  <li key={`${support.message}-${support.start}`} {...(isMine ? PRIVATE : {})}>
                    <span className="cd-support-from">{support.message === -2 ? 'The subject' : support.message < 0 ? 'Your note' : thread.messages[support.message]?.mine ? 'You wrote' : `${thread.messages[support.message]?.name || thread.messages[support.message]?.email || 'They'} wrote`}</span>
                    <span className="cd-support-words">“{support.words}”</span>
                  </li>
                ))}
              </ul>
            )}
            <div className="cd-draft-foot">
              <p className="cd-quiet">
                {struck === 0 ? 'No sentence was struck out.' : struck === 1 ? '1 sentence was struck out.' : `${struck} sentences were struck out.`}
                {openChoices > 0 ? (openChoices === 1 ? ' 1 choice is open.' : ` ${openChoices} choices are open.`) : ''}
              </p>
              <button type="button" className="cd-copy" disabled={letter.length === 0} onClick={copy}>
                {letter.length > 0 && copied === letter ? 'Copied' : copied === '!' ? 'Select the text' : 'Copy'}
              </button>
            </div>
          </>
        ) : (
          <div className="cd-calm">
            <p className="cd-calm-line">{facts.suspicion ? 'No reply to this one' : thread.lane === 2 ? 'Nothing to write yet' : thread.lane > 2 ? 'No reply needed' : thread.state === 'unread' ? 'No draft yet' : 'No draft'}</p>
            <p className="cd-quiet">
              {facts.suspicion
                ? 'Code flagged this mail, so no AI read it and nothing is drafted. Look at the sender, and press “This is fine” above when it is.'
                : thread.state === 'unread'
                  ? 'The rules sorted this one alone. The AI has not read it.'
                  : thread.lane === 2
                    ? 'This conversation waits on the other side.'
                    : thread.canDraft
                      ? 'You can still ask for a draft below.'
                      : 'Nobody waits for an answer.'}
            </p>
          </div>
        )}
      </div>
      <div className="cd-composer">{slot(1)}</div>
    </section>
  );

  return (
    <div className={`cd ${isNarrow ? `is-narrow is-${side}` : ''} ${className ?? ''}`}>
      {top}
      <div className="cd-alert">{slot(2)}</div>
      {board}
      <main className="cd-main">
        {isNarrow && (
          <div className="cd-bar">
            <button type="button" onClick={() => setSide('lanes')} aria-label="Back to the lanes">
              ‹ Lanes
            </button>
            <button type="button" onClick={() => draftRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' })} aria-label="Go to the draft">
              Draft
            </button>
            <button type="button" onClick={() => step(-1)} aria-label="Previous conversation">
              ↑
            </button>
            <button type="button" onClick={() => step(1)} aria-label="Next conversation">
              ↓
            </button>
          </div>
        )}
        {thread ? (
          <>
            {threadPane}
            {draftPane}
          </>
        ) : (
          <p className="cd-status cd-none">{cards.length === 0 ? 'Opening the desk' : 'Pick a conversation'}</p>
        )}
      </main>
    </div>
  );
});

export function createDeskResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'cleardesk-desk' ? DeskNode : undefined);
}
