import './rota.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState, type FormEvent, type PointerEvent as ReactPointerEvent, type ReactNode } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Recording } from './mic';
import { TeamForm } from './team-form';
import { readState, readTargets, shiftAt, SHIFT_NAMES, SHIFTS, type Act, type Board, type Open, type Targets, type Wish } from './types';

/** Names and a person's own words are left out of a feedback screenshot. */
const PRIVATE = { 'data-ikon-private': '' };

/** How long a finger rests on a shift before it is picked up. A swipe that starts on a shift scrolls the plan instead. */
const HOLD_MS = 350;

const text = (value: unknown) => (typeof value === 'string' ? value : '');

const ICONS: Record<string, ReactNode> = {
  menu: <path d="M4 7h16M4 12h16M4 17h16" />,
  mic: <path d="M12 4a3 3 0 0 0-3 3v5a3 3 0 0 0 6 0V7a3 3 0 0 0-3-3zM6 11v1a6 6 0 0 0 12 0v-1M12 18v3" />,
  stop: <path d="M7 7h10v10H7z" />,
  close: <path d="M6 6l12 12M18 6L6 18" />,
  tick: <path d="M5 12.5l4.5 4.5L19 7.5" />,
  undo: <path d="M5 12a7 7 0 1 0 2.2-5.1M5 5v4h4" />,
  link: <path d="M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1" />,
  print: <path d="M7 9V4h10v5M7 17H4v-7h16v7h-3M7 14h10v6H7z" />,
  sheet: <path d="M5 4h14v16H5zM5 9h14M5 14h14M10 4v16" />,
  people: <path d="M9 11a3 3 0 1 0 0-6a3 3 0 0 0 0 6zM3 19a6 6 0 0 1 12 0M16 5.5a3 3 0 0 1 0 5.5M17 14a5 5 0 0 1 4 5" />,
  play: <path d="M7 5l11 7l-11 7z" />,
  eye: <path d="M2.5 12s3.5-6.5 9.5-6.5s9.5 6.5 9.5 6.5s-3.5 6.5-9.5 6.5S2.5 12 2.5 12zM12 15a3 3 0 1 0 0-6a3 3 0 0 0 0 6z" />,
  warn: <path d="M12 4l9 16H3zM12 10v4M12 17v.5" />,
  save: <path d="M5 4h11l3 3v13H5zM8 4v5h7V4M8 20v-6h8v6" />,
};

function Icon({ name }: { name: string }) {
  return (
    <svg className="ro-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      {ICONS[name]}
    </svg>
  );
}

/** The mark: three cells of a row, light, mid and dark, as a day goes from early to night. */
function Logo() {
  return (
    <svg className="ro-logo" viewBox="0 0 32 32" aria-hidden="true">
      <rect x="2" y="9" width="8.5" height="14" rx="2" fill="#dcebe7" stroke="#0e6b5c" strokeWidth="1.5" />
      <rect x="11.75" y="9" width="8.5" height="14" rx="2" fill="#7fb8ab" />
      <rect x="21.5" y="9" width="8.5" height="14" rx="2" fill="#0f3a33" />
    </svg>
  );
}

function download(name: string, csv: string) {
  // The mark at the start tells a spreadsheet that the file is UTF-8
  const url = URL.createObjectURL(new Blob(['\ufeff', csv], { type: 'text/csv;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

const points = (value: number) => `${value > 0 ? '+' : '−'}${Math.abs(value).toLocaleString('en-US', { maximumFractionDigits: 1 })}`;
const firstName = (name: string) => name.split(' ')[0];
/** "Amara O." for a narrow column. */
const shortName = (name: string) => {
  const parts = name.split(' ').filter((part) => part.length > 0);
  return parts.length < 2 ? name : `${parts[0]} ${parts[parts.length - 1][0]}.`;
};

type GridProps = {
  board: Board;
  targets: Targets | null;
  act: Act;
};

/** The plan: a row for each person, a column for each day. The manager drags a shift to another cell; anybody presses one of theirs to ask why. */
const Grid = memo(function Grid({ board, targets, act }: GridProps) {
  const { people, rows, team, need } = board;
  const canDrag = board.role === 'manager' && !board.isSolving;
  const [dragging, setDragging] = useState<string | null>(null);
  const ghostRef = useRef<HTMLDivElement | null>(null);
  const tipRef = useRef<HTMLSpanElement | null>(null);
  const rootRef = useRef<HTMLDivElement | null>(null);
  const targetsRef = useRef<Targets | null>(null);
  const dragRef = useRef<{ p: number; d: number; x: number; y: number; isActive: boolean; over: string | null; id: number } | null>(null);
  const wasDraggedRef = useRef(false);
  const stopRef = useRef<(() => void) | null>(null);

  const retipRef = useRef<(() => void) | null>(null);

  // The answers arrive a moment after the drag began: the words beside the finger are written again for the cell it is over
  useEffect(() => {
    targetsRef.current = targets;
    retipRef.current?.();
  }, [targets]);

  // A page that goes away in the middle of a drag lets go of the window's listeners
  useEffect(() => () => stopRef.current?.(), []);

  const changed = useMemo(() => new Set(board.changed), [board.changed]);
  const marks = useMemo(() => new Set(board.marks), [board.marks]);
  const shorts = useMemo(() => new Set(board.shorts), [board.shorts]);
  const unled = useMemo(() => new Set(board.unled), [board.unled]);
  const counts = useMemo(() => team.days.map((_, d) => SHIFTS.map((_, k) => rows.reduce((sum, row) => sum + (shiftAt(row, d) === k ? 1 : 0), 0))), [rows, team.days]);

  const begin = (event: ReactPointerEvent<HTMLButtonElement>, p: number, d: number) => {
    if (!canDrag || event.button !== 0) return;
    const drag = { p, d, x: event.clientX, y: event.clientY, isActive: false, over: null as string | null, id: event.pointerId };
    dragRef.current = drag;
    wasDraggedRef.current = false;
    const k = shiftAt(rows[p], d);
    // The plan this drag was begun on. The server refuses a drop on a plan that has changed since: the cells would not hold what was under the finger
    const v = board.epoch;
    const isTouch = event.pointerType === 'touch';
    let hold: number | null = null;

    const pickUp = () => {
      drag.isActive = true;
      wasDraggedRef.current = true;
      act('grab', { p, d, v });
      setDragging(`${p}:${d}`);
    };

    const setOver = (key: string | null, isAgain = false) => {
      if (key === drag.over && !isAgain) return;
      const root = rootRef.current;
      if (drag.over) root?.querySelector(`[data-cell="${drag.over}"]`)?.classList.remove('is-over');
      if (key) root?.querySelector(`[data-cell="${key}"]`)?.classList.add('is-over');
      drag.over = key;
      const tip = tipRef.current;
      if (!tip) return;
      const target = key ? targetsRef.current?.cells[key] : undefined;
      tip.className = `ro-tip${target ? (target.n > 0 ? ' is-broken' : ' is-fine') : ''}`;
      tip.textContent = !key || key === `${p}:${d}` ? '' : !target ? (targetsRef.current ? 'Nothing changes' : 'Checking') : target.n > 0 ? `${target.t}${target.n > 1 ? `, and ${target.n - 1} more` : ''}` : `${target.left === 0 ? 'Every rule holds' : 'Breaks nothing new'}, ${points(target.p)} points`;
    };

    const move = (e: PointerEvent) => {
      if (e.pointerId !== drag.id) return;
      if (!drag.isActive) {
        const far = Math.hypot(e.clientX - drag.x, e.clientY - drag.y);
        if (isTouch) {
          // A finger that moves before the hold is over is scrolling
          if (far > 10) stop();
          return;
        }
        if (far < 6) return;
        pickUp();
      }
      const ghost = ghostRef.current;
      if (ghost) {
        ghost.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
        ghost.dataset.k = String(k);
        ghost.dataset.on = '1';
        const chip = ghost.firstElementChild;
        if (chip) chip.textContent = SHIFTS[k];
      }
      const cell = document.elementFromPoint(e.clientX, e.clientY)?.closest<HTMLElement>('[data-cell]');
      setOver(cell?.dataset.cell ?? null);
    };

    retipRef.current = () => setOver(drag.over, true);

    // While a shift is held by a finger, the page under it stays still
    const still = (e: TouchEvent) => {
      if (drag.isActive && e.cancelable) e.preventDefault();
    };

    const stop = () => {
      retipRef.current = null;
      if (hold !== null) window.clearTimeout(hold);
      window.removeEventListener('touchmove', still);
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerup', up);
      window.removeEventListener('pointercancel', cancel);
      stopRef.current = null;
      const over = drag.over;
      setOver(null);
      if (ghostRef.current) ghostRef.current.dataset.on = '';
      dragRef.current = null;
      setDragging(null);
      return over;
    };

    const up = (e: PointerEvent) => {
      if (e.pointerId !== drag.id) return;
      const isActive = drag.isActive;
      const over = stop();
      if (!isActive) return;
      const [q, day] = (over ?? '').split(':').map(Number);
      if (over && over !== `${p}:${d}` && targetsRef.current?.cells[over] !== undefined) act('drop', { p, d, q, e: day, v });
      else if (over && over !== `${p}:${d}` && !targetsRef.current) act('drop', { p, d, q, e: day, v });
      else act('release');
    };

    const cancel = (e: PointerEvent) => {
      if (e.pointerId !== drag.id) return;
      const isActive = drag.isActive;
      stop();
      if (isActive) act('release');
    };

    stopRef.current = () => {
      stop();
    };
    if (isTouch) {
      window.addEventListener('touchmove', still, { passive: false });
      hold = window.setTimeout(() => {
        hold = null;
        if (dragRef.current === drag) pickUp();
      }, HOLD_MS);
    }
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', up);
    window.addEventListener('pointercancel', cancel);
  };

  const isAiming = dragging !== null && targets?.from === dragging;
  const style = { '--days': team.days.length } as React.CSSProperties;

  return (
    <div className={`ro-grid${dragging ? ' is-dragging' : ''}${team.days.length > 14 ? ' is-long' : ''}`} style={style} ref={rootRef} role="table" aria-label="Shift plan">
      <div className="ro-row ro-head" role="row">
        <div className="ro-name ro-corner" role="columnheader">
          {people.length} people
        </div>
        {team.days.map((day, d) => (
          <div key={`${day.m}${day.n}`} className={`ro-day${day.isWeekend ? ' is-weekend' : ''}${d % 7 === 0 ? ' is-week' : ''}`} role="columnheader">
            <span>{day.w}</span>
            <b>{day.n}</b>
          </div>
        ))}
        <div className="ro-tally ro-tally-head" role="columnheader">
          <span title="Paid hours a week">h/wk</span>
          <span title={board.role === 'manager' ? 'Nights, and the fair share' : 'Nights, and beside your own your fair share'}>nights</span>
          <span title={board.role === 'manager' ? 'Weekend shifts, and the fair share' : 'Weekend shifts, and beside your own your fair share'}>w/ends</span>
        </div>
      </div>

      {people.map((person, p) => (
        <div key={person.id} className={`ro-row${p === board.me ? ' is-me' : ''}`} role="row">
          <div className="ro-name" role="rowheader" {...PRIVATE}>
            <span className="ro-who ro-who-full">{person.name}</span>
            <span className="ro-who ro-who-short" aria-hidden="true">
              {shortName(person.name)}
            </span>
            {person.hasSkill && board.team.needsSkill && (
              <i className="ro-skill" title={team.skill}>
                C
              </i>
            )}
            {person.isClaimed && <i className="ro-dot" title="Somebody with the link picked this name. Nothing checks who. You can free the name in the team form." />}
          </div>
          {team.days.map((day, d) => {
            const key = `${p}:${d}`;
            const k = shiftAt(rows[p], d);
            const target = isAiming ? targets?.cells[key] : undefined;
            const mayOpen = k >= 0 && (board.role === 'manager' || p === board.me);
            return (
              <div
                key={`${day.m}${day.n}`}
                data-cell={key}
                role="cell"
                className={`ro-cell${day.isWeekend ? ' is-weekend' : ''}${d % 7 === 0 ? ' is-week' : ''}${marks.has(key) ? ' is-mark' : ''}${target ? (target.n > 0 ? ' is-breaks' : ' is-can') : ''}${dragging === key ? ' is-from' : ''}${board.open?.p === p && board.open.d === d ? ' is-open' : ''}`}
              >
                {k >= 0 &&
                  (mayOpen ? (
                    <button
                      type="button"
                      className={`ro-chip is-${k}${changed.has(key) ? ' is-changed' : ''}${canDrag ? ' is-draggable' : ''}`}
                      aria-label={`${person.name}, ${SHIFT_NAMES[k]} on ${day.w} ${day.n} ${day.m}`}
                      onPointerDown={(event) => begin(event, p, d)}
                      onContextMenu={(event) => canDrag && event.preventDefault()}
                      onClick={() => {
                        if (!wasDraggedRef.current) act('open', { p, d, v: board.epoch });
                        wasDraggedRef.current = false;
                      }}
                    >
                      {SHIFTS[k]}
                    </button>
                  ) : (
                    <span className={`ro-chip is-${k}${changed.has(key) ? ' is-changed' : ''}`}>{SHIFTS[k]}</span>
                  ))}
              </div>
            );
          })}
          <div className="ro-tally" role="cell">
            <span>{person.perWeek}</span>
            <span className={person.fairNights !== null && Math.abs(person.nights - person.fairNights) > 1 ? 'is-off' : ''}>
              {person.nights}
              {person.fairNights !== null && <small>{person.fairNights}</small>}
            </span>
            <span className={person.fairWeekends !== null && Math.abs(person.weekends - person.fairWeekends) > 1 ? 'is-off' : ''}>
              {person.weekends}
              {person.fairWeekends !== null && <small>{person.fairWeekends}</small>}
            </span>
          </div>
        </div>
      ))}

      {SHIFTS.map((letter, k) => (
        <div key={letter} className="ro-row ro-cover" role="row">
          <div className="ro-name" role="rowheader">
            <span className={`ro-chip is-${k} is-small`}>{letter}</span>
            <span className="ro-who">{SHIFT_NAMES[k]}</span>
            <span className="ro-hours">{board.labour.shifts[k]?.hours}</span>
          </div>
          {team.days.map((day, d) => {
            const isShort = shorts.has(`${d}:${k}`);
            const isUnled = unled.has(`${d}:${k}`);
            return (
              <div
                key={`${day.m}${day.n}`}
                className={`ro-count${day.isWeekend ? ' is-weekend' : ''}${d % 7 === 0 ? ' is-week' : ''}${isShort || isUnled ? ' is-short' : ''}`}
                role="cell"
                title={isUnled ? `Nobody on it can ${team.skill.toLowerCase()}` : undefined}
              >
                {isShort ? `${counts[d][k]}/${need[d][k]}` : isUnled ? 'no C' : counts[d][k]}
              </div>
            );
          })}
          <div className="ro-tally" role="cell" />
        </div>
      ))}

      <div className="ro-ghost" ref={ghostRef} aria-hidden="true">
        <span className="ro-chip" />
        <span className="ro-tip" ref={tipRef} />
      </div>
    </div>
  );
});

/** The answer to "why me?" for the cell that is open. */
function WhyPanel({ open, board, act }: { open: Open; board: Board; act: Act }) {
  const isManager = board.role === 'manager';
  const allowed = open.others.filter((other) => other.ok);
  const blocked = open.others.filter((other) => !other.ok);
  return (
    <section className="ro-card ro-why" aria-label="Why this person">
      <header>
        <span className={`ro-chip is-${open.k} is-small`}>{SHIFTS[open.k]}</span>
        <h2 {...PRIVATE}>{open.title}</h2>
        <button type="button" className="ro-x" aria-label="Close" onClick={() => act('open', { p: -1, d: -1 })}>
          <Icon name="close" />
        </button>
      </header>
      <ul className="ro-reasons">
        {open.reasons.map((reason) => (
          <li key={reason.text} {...PRIVATE}>
            <span>{reason.text}</span>
            {reason.points !== 0 && <b className={reason.points > 0 ? 'is-cost' : 'is-saving'}>{points(reason.points)}</b>}
          </li>
        ))}
      </ul>
      <h3>
        Next best <small>{open.free === 0 ? 'nobody else is free that day' : `${open.free - open.blocked} of ${open.free} free that day may take it`}</small>
      </h3>
      <ul className="ro-others">
        {allowed.map((other) => (
          <li key={other.p} {...PRIVATE}>
            <div>
              <strong>{other.name}</strong>
              {other.points !== null && <b className={other.points > 0 ? 'is-cost' : 'is-saving'}>{other.points === 0 ? '±0' : points(other.points)}</b>}
              {isManager && (
                <button type="button" aria-label={`Give it to ${other.name}`} className="ro-mini" onClick={() => act('drop', { p: open.p, d: open.d, q: other.p, e: open.d, v: board.epoch })}>
                  Give
                </button>
              )}
            </div>
            {other.why.map((why) => (
              <p key={why}>{why}</p>
            ))}
          </li>
        ))}
        {blocked.map((other) => (
          <li key={other.p} className="is-blocked" {...PRIVATE}>
            <div>
              <strong>{other.name}</strong>
              <i>no</i>
            </div>
            {other.why.map((why) => (
              <p key={why}>{why}</p>
            ))}
          </li>
        ))}
      </ul>
      {open.trades && (
        <>
          <h3>
            Trade it{' '}
            <small>
              {open.trades.length === 0
                ? 'no trade is possible now'
                : board.broken === 0
                  ? 'each keeps every rule'
                  : 'each breaks no rule that holds now'}
            </small>
          </h3>
          <ul className="ro-others">
            {open.trades.map((trade) => (
              <li key={`${trade.p}:${trade.d}`} {...PRIVATE}>
                <div>
                  <span>{trade.text}</span>
                  <button type="button" aria-label={`Ask for ${trade.text}`} className="ro-mini" onClick={() => act('trade', { what: 'ask', d: open.d, q: trade.p, e: trade.d, v: board.epoch })}>
                    Ask
                  </button>
                </div>
              </li>
            ))}
          </ul>
          {open.moreTrades > 0 && <p className="ro-fine">And {open.moreTrades} more. The ones that leave the plan best are listed.</p>}
          <p className="ro-fine">You can ask people who have picked their name, for a shift that breaks no rule when you trade. The other person agrees, then your manager approves.</p>
        </>
      )}
      <p className="ro-fine">Points are what the plan pays for wishes it can't keep and for unfair shares. The solver looks for the fewest.</p>
    </section>
  );
}

/** Where a wish is said or typed, and where the sentence that code made of it is confirmed. */
function Composer({ board, act, refusal }: { board: Board; act: Act; refusal: string }) {
  const [words, setWords] = useState('');
  const [musts, setMusts] = useState<boolean[]>([]);
  const [isRecording, setIsRecording] = useState(false);
  const [micProblem, setMicProblem] = useState('');
  const recordingRef = useRef<Recording | null>(null);
  const levelRef = useRef<HTMLSpanElement | null>(null);
  const isListeningRef = useRef(board.isListening);
  // A recording that was stopped before the server said that it counted the press. It is sent when the yes comes, and thrown away when a no does
  const heldRef = useRef<string | null>(null);
  const [isWaiting, setIsWaiting] = useState(false);
  const draft = board.draft;
  const draftKey = draft ? `${draft.state}|${draft.words}|${draft.rules.map((rule) => rule.sayMust).join('|')}` : '';
  const [seenDraft, setSeenDraft] = useState('');

  // A new draft starts from what was understood: must where the person said must
  if (draftKey !== seenDraft) {
    setSeenDraft(draftKey);
    setMusts(draft?.rules.map((rule) => rule.isMust) ?? []);
    if (draft?.state === 'ready') setWords('');
  }

  useEffect(() => {
    isListeningRef.current = board.isListening;
    if (board.isListening && heldRef.current) {
      act('hear', { sound: heldRef.current });
      heldRef.current = null;
      setIsWaiting(false);
    }
  }, [board.isListening, act]);

  const finish = useCallback(
    (isSent: boolean) => {
      const sound = recordingRef.current?.close() ?? '';
      recordingRef.current = null;
      setIsRecording(false);
      // Only a press that the server counted is sent. One that it has not answered yet waits for the answer; anything else is thrown away here
      if (isSent && sound && isListeningRef.current) act('hear', { sound });
      else if (isSent && sound) {
        heldRef.current = sound;
        setIsWaiting(true);
      } else act('mic-off');
    },
    [act],
  );

  // No answer to the press in a while: the recording is not kept waiting for ever
  useEffect(() => {
    if (!isWaiting) return undefined;
    const timer = window.setTimeout(() => {
      heldRef.current = null;
      setIsWaiting(false);
      setMicProblem('The microphone press got no answer, so the recording was thrown away. Say it again, or type it.');
      act('mic-off');
    }, 6000);
    return () => window.clearTimeout(timer);
  }, [isWaiting, act]);

  useEffect(
    () => () => {
      recordingRef.current?.close();
      recordingRef.current = null;
    },
    [],
  );

  // The server said no to something while the microphone was open, such as the press itself: nothing is recorded for a press that was not counted
  useEffect(() => {
    if (refusal && recordingRef.current && !isListeningRef.current) finish(false);
    if (refusal && heldRef.current && !isListeningRef.current) {
      heldRef.current = null;
      setIsWaiting(false);
    }
  }, [refusal, finish]);

  const press = async () => {
    if (recordingRef.current) {
      finish(true);
      return;
    }
    setMicProblem('');
    const recording = new Recording(
      board.limits.seconds,
      () => finish(true),
      (level) => {
        if (levelRef.current) levelRef.current.style.transform = `scaleX(${Math.max(0.04, level)})`;
      },
    );
    recordingRef.current = recording;
    setIsRecording(true);
    act('mic');
    if (!(await recording.open())) {
      if (recordingRef.current === recording) {
        recordingRef.current = null;
        setIsRecording(false);
        act('mic-off');
        setMicProblem("The microphone can't be used here. Type the wish.");
      }
    }
  };

  const send = (event: FormEvent) => {
    event.preventDefault();
    if (words.trim().length > 2) act('ask', { words: words.trim() });
  };

  const isBusy = draft?.state === 'reading' || draft?.state === 'hearing' || isWaiting;
  const hint = board.role === 'manager' ? 'Ben can’t do Tuesdays' : 'I can’t do Tuesdays';

  return (
    <section className="ro-card ro-composer" aria-label="Add a wish">
      <h2>
        {board.role === 'manager' ? 'Say who can work when' : 'Tell your manager a wish'} <small>say it or type it</small>
      </h2>
      {board.mode === 'example' && <p className="ro-fine">An AI turns your words into a rule. Code builds the plan, checks every rule, and can tell you for every shift why that person has it.</p>}
      <form onSubmit={send}>
        <input
          aria-label="A wish"
          value={words}
          maxLength={board.limits.words}
          placeholder={isRecording ? 'Listening' : hint}
          disabled={isBusy || isRecording}
          onChange={(event) => setWords(event.target.value)}
        />
        <button type="button" className={`ro-round${isRecording ? ' is-live' : ''}`} aria-label={isRecording ? 'Stop' : 'Say a wish'} disabled={isBusy} onClick={() => void press()}>
          <Icon name={isRecording ? 'stop' : 'mic'} />
        </button>
        <button type="submit" className="ro-button is-accent" disabled={isBusy || isRecording || words.trim().length < 3}>
          Add
        </button>
      </form>
      {isRecording && (
        <div className="ro-level" aria-hidden="true">
          <span ref={levelRef} />
        </div>
      )}
      {micProblem && <p className="ro-fine is-warn">{micProblem}</p>}
      {isWaiting && !draft && <p className="ro-reading">Sending the recording</p>}
      {board.notice && !draft && <p className="ro-fine">{board.notice}</p>}
      {draft && (
        <div className={`ro-draft is-${draft.state === 'hearing' ? 'reading' : draft.state}`}>
          {draft.words && (
            <p className="ro-said" {...PRIVATE}>
              “{draft.words}”
            </p>
          )}
          {draft.state === 'hearing' && <p className="ro-reading">Listening to the recording</p>}
          {draft.state === 'reading' && <p className="ro-reading">Reading your wish</p>}
          {draft.state === 'refused' && <p className="ro-refused">{draft.whyNot}</p>}
          {draft.state === 'ready' && (
            <>
              {draft.rules.map((rule, i) => (
                <div className="ro-rule" key={rule.sayMust} {...PRIVATE}>
                  <span>{musts[i] ? rule.sayMust : rule.sayWish}</span>
                  {rule.canBeMust && (
                    <span className="ro-switch" role="group" aria-label="How strong">
                      <button type="button" className={musts[i] ? 'is-on' : ''} onClick={() => setMusts((old) => old.map((must, at) => (at === i ? true : must)))}>
                        Must
                      </button>
                      <button type="button" className={!musts[i] ? 'is-on' : ''} onClick={() => setMusts((old) => old.map((must, at) => (at === i ? false : must)))}>
                        Wish
                      </button>
                    </span>
                  )}
                </div>
              ))}
              {draft.isPartly && <p className="ro-fine is-warn">{draft.whyNot ?? 'Part of what you said was left out. The app has no rule for it, or you asked for more than 3 rules at once.'}</p>}
            </>
          )}
          {draft.state !== 'hearing' && (
            <div className="ro-actions">
              {draft.state === 'ready' && (
                <button type="button" className="ro-button is-accent" onClick={() => act('confirm', { musts })}>
                  <Icon name="tick" />
                  {board.role === 'manager' ? 'Yes, add it to the plan' : 'Yes, send it'}
                </button>
              )}
              <button type="button" className="ro-button" onClick={() => act('discard')}>
                {draft.state === 'ready' ? 'No' : draft.state === 'reading' ? 'Cancel' : 'Close'}
              </button>
            </div>
          )}
        </div>
      )}
    </section>
  );
}

function WishLine({ wish, board, act }: { wish: Wish; board: Board; act: Act }) {
  const isManager = board.role === 'manager';
  const canRemove = isManager || (!board.isPreview && wish.by === 'person');
  return (
    <li className={`ro-wish${wish.state === 'waiting' ? ' is-waiting' : ''}`}>
      <div className="ro-wish-top">
        <span className={`ro-strength${wish.isMust ? ' is-must' : ''}`}>{wish.isMust ? 'must' : 'wish'}</span>
        <span className="ro-say" {...PRIVATE}>
          {wish.say}
        </span>
        {wish.paid !== 0 && wish.state === 'taken' && (
          <b className={wish.paid > 0 ? 'is-cost' : 'is-saving'} title="Points this wish adds to the plan or takes off it">
            {points(wish.paid)}
          </b>
        )}
      </div>
      {wish.words && (
        <p className="ro-words" {...PRIVATE}>
          “{wish.words}”
        </p>
      )}
      {(isManager || canRemove) && (
        <div className="ro-wish-actions">
          {isManager && wish.state === 'waiting' && (
            <button type="button" aria-label={`Take: ${wish.say}`} className="ro-mini is-accent" onClick={() => act('decide', { id: wish.id, what: 'take' })}>
              Take
            </button>
          )}
          {isManager && wish.canBeMust && (
            <button type="button" aria-label={`${wish.isMust ? 'Make it a wish' : 'Make it a must'}: ${wish.say}`} className="ro-mini" onClick={() => act('decide', { id: wish.id, what: wish.isMust ? 'wish' : 'must' })}>
              {wish.isMust ? 'Make it a wish' : 'Make it a must'}
            </button>
          )}
          {canRemove && (
            <button type="button" aria-label={`${wish.state === 'waiting' && isManager ? 'Decline' : 'Remove'}: ${wish.say}`} className="ro-mini" onClick={() => act('decide', { id: wish.id, what: 'remove' })}>
              {wish.state === 'waiting' && isManager ? 'Decline' : 'Remove'}
            </button>
          )}
        </div>
      )}
    </li>
  );
}

/** The teams this person can open again, so that nobody has to keep a link. A guest is told that a saved team belongs to this browser. */
function Teams({ board, act }: { board: Board; act: Act }) {
  const [asked, setAsked] = useState('');
  const isOwnGuestTeam = board.isGuest && board.mode === 'team' && board.role === 'manager';
  if (board.teams.length === 0 && !isOwnGuestTeam) return null;
  return (
    <section className="ro-card" aria-label="Your teams">
      <h2>Your teams</h2>
      <ul className="ro-wishes">
        {board.teams.map((team) => (
          <li key={team.id} className="ro-wish">
            <div className="ro-wish-top">
              <span className="ro-strength">{team.isMine ? 'yours' : 'member'}</span>
              <button type="button" className="ro-linkish ro-say" onClick={() => act('go', { id: team.id })} {...PRIVATE}>
                {team.name}
              </button>
            </div>
            {team.isMine && (
              <div className="ro-wish-actions">
                {asked === team.id ? (
                  <>
                    <button type="button" className="ro-mini" aria-label={`Yes, delete ${team.name}`} onClick={() => act('delete-team', { id: team.id })}>
                      Yes, delete it with everybody’s wishes
                    </button>
                    <button type="button" className="ro-mini" onClick={() => setAsked('')}>
                      Keep
                    </button>
                  </>
                ) : (
                  <button type="button" className="ro-mini" aria-label={`Delete ${team.name}`} onClick={() => setAsked(team.id)}>
                    Delete
                  </button>
                )}
              </div>
            )}
          </li>
        ))}
      </ul>
      {board.isGuest && (
        <>
          <p className="ro-fine">A team you save without signing in belongs to this browser. Sign in to save new teams with your account and open them on any device.</p>
          <button type="button" className="ro-mini" onClick={() => act('sign-in')}>
            Sign in
          </button>
        </>
      )}
    </section>
  );
}

/** Everything beside the plan: the open cell's answer, wishes, what waits for the manager, a conflict and its fixes, fairness and the rules. */
function Side({ board, act, refusal }: { board: Board; act: Act; refusal: string }) {
  const isManager = board.role === 'manager';
  const waiting = board.wishes.filter((wish) => wish.state === 'waiting');
  const taken = board.wishes.filter((wish) => wish.state === 'taken');
  const mine = board.me >= 0 ? board.people[board.me] : null;
  const myShifts = useMemo(
    () => (board.me >= 0 ? board.team.days.map((day, d) => ({ day, d, k: shiftAt(board.rows[board.me], d) })).filter((shift) => shift.k >= 0) : []),
    [board.me, board.rows, board.team.days],
  );

  const sideRef = useRef<HTMLElement | null>(null);
  const topic = `${board.open ? `${board.open.p}:${board.open.d}` : ''}|${board.conflict?.text ?? ''}`;

  // What was just asked for is at the top: a new answer or a new conflict brings the top back into view
  useEffect(() => {
    sideRef.current?.scrollTo({ top: 0 });
  }, [topic]);

  return (
    <aside className="ro-side" ref={sideRef}>
      {board.open && <WhyPanel open={board.open} board={board} act={act} />}

      <Teams board={board} act={act} />

      {board.role === 'guest' && (
        <section className="ro-card" aria-label="Who are you">
          <h2>Who are you?</h2>
          <p className="ro-fine">Pick your name to see your shifts and send wishes. A name that is missing here was picked already: if that was not you, ask your manager to free it.</p>
          <div className="ro-names">
            {board.people
              .filter((person) => !person.isTaken)
              .map((person) => (
                <button type="button" key={person.id} className="ro-mini" aria-label={`I am ${person.name}`} onClick={() => act('claim', { person: person.id })}>
                  {person.name}
                </button>
              ))}
          </div>
        </section>
      )}

      {isManager && board.conflict && (
        <section className="ro-card ro-conflict" aria-label="Rules that cannot hold together">
          <h2>
            <Icon name="warn" />
            {board.conflict.isProven ? 'These can’t all hold' : 'No complete plan found'}
          </h2>
          <p>{board.conflict.text}</p>
          {board.conflict.wishes.length > 0 && (
            <ul className="ro-plain">
              {board.conflict.wishes.map((say) => (
                <li key={say} {...PRIVATE}>
                  {say}
                </li>
              ))}
            </ul>
          )}
          {board.conflict.fixes.length > 0 && (
            <h3>
              {board.conflict.fixes.length === 1 ? 'A change that works' : 'Changes that work, the best first'}{' '}
              <small>
                solved with {board.conflict.tried} of {board.conflict.candidates} {board.conflict.candidates === 1 ? 'must' : 'musts'} as a wish, one at a time
              </small>
            </h3>
          )}
          {board.conflict.fixes.map((fix, i) => (
            <button type="button" key={fix.id} className={`ro-button${i === 0 ? ' is-accent' : ''}`} onClick={() => act('fix', { id: fix.id })} {...PRIVATE}>
              {fix.text}
            </button>
          ))}
          <p className="ro-fine">{board.conflict.advice}</p>
        </section>
      )}

      {mine && (
        <section className="ro-card" aria-label="My shifts">
          <h2>
            {board.isPreview ? `${firstName(mine.name)}’s shifts` : 'My shifts'}
            <small>
              {mine.perWeek} h a week · {mine.nights} nights · {mine.weekends} weekend
            </small>
          </h2>
          <ul className="ro-mine">
            {myShifts.map(({ day, d, k }) => (
              <li key={d}>
                <button type="button" onClick={() => act('open', { p: board.me, d, v: board.epoch })} className={board.open?.d === d && board.open.p === board.me ? 'is-open' : ''}>
                  <span className={`ro-chip is-${k} is-small`}>{SHIFTS[k]}</span>
                  <span>
                    {day.w} {day.n} {day.m}
                  </span>
                  <span className="ro-hours">{board.labour.shifts[k]?.hours}</span>
                  <i>why me?</i>
                </button>
              </li>
            ))}
          </ul>
        </section>
      )}

      {board.trades.length > 0 && (
        <section className="ro-card" aria-label="Trades">
          <h2>Trades</h2>
          <ul className="ro-wishes">
            {board.trades.map((trade) => (
              <li key={trade.id} className="ro-wish is-waiting">
                <div className="ro-wish-top">
                  <span className="ro-strength">{trade.state === 'agreed' ? 'agreed' : 'asked'}</span>
                  <span className="ro-say" {...PRIVATE}>
                    {trade.text}
                  </span>
                </div>
                <div className="ro-wish-actions">
                  {trade.isForMe && trade.state === 'asked' && !board.isPreview && (
                    <button type="button" className="ro-mini is-accent" onClick={() => act('trade', { what: 'agree', id: trade.id })}>
                      Agree
                    </button>
                  )}
                  {isManager && trade.state === 'agreed' && (
                    <button type="button" className="ro-mini is-accent" onClick={() => act('trade', { what: 'approve', id: trade.id })}>
                      Approve
                    </button>
                  )}
                  {!board.isPreview && (
                    <button type="button" className="ro-mini" onClick={() => act('trade', { what: 'drop', id: trade.id })}>
                      {trade.isMine ? 'Take back' : 'Decline'}
                    </button>
                  )}
                </div>
              </li>
            ))}
          </ul>
          <p className="ro-fine">A trade is for the two shifts it names. It is listed only while both people still have them and trading breaks no rule that holds now.</p>
        </section>
      )}

      {board.role !== 'guest' && !board.isPreview && <Composer board={board} act={act} refusal={refusal} />}

      {waiting.length > 0 && (
        <section className="ro-card" aria-label="Waiting">
          <h2>
            Waiting <small>{isManager ? 'from the team' : 'for your manager'}</small>
          </h2>
          <ul className="ro-wishes">
            {waiting.map((wish) => (
              <WishLine key={wish.id} wish={wish} board={board} act={act} />
            ))}
          </ul>
        </section>
      )}

      {isManager && (board.notes?.length ?? 0) > 0 && (
        <section className="ro-card ro-note" aria-label="Settled conflict">
          <h2>
            <Icon name="tick" />
            Conflict settled
          </h2>
          {board.notes?.map((note) => (
            <div key={note.text + note.fix}>
              <p>{note.text}</p>
              <p className="ro-fix" {...PRIVATE}>
                Changed: {note.fix}
              </p>
            </div>
          ))}
        </section>
      )}

      {(taken.length > 0 || board.role !== 'guest') && (
        <section className="ro-card" aria-label="Wishes">
          <h2>
            {isManager ? 'Wishes in the plan' : 'My wishes'} <small>{taken.length}</small>
          </h2>
          {taken.length === 0 && <p className="ro-fine">No wishes yet.</p>}
          <ul className="ro-wishes">
            {taken.map((wish) => (
              <WishLine key={wish.id} wish={wish} board={board} act={act} />
            ))}
          </ul>
          {!isManager && <p className="ro-fine">Only you and your manager read your wishes and their words.</p>}
        </section>
      )}

      {isManager && (board.breaks?.length ?? 0) > 0 && (
        <section className="ro-card ro-conflict" aria-label="Broken rules">
          <h2>
            <Icon name="warn" />
            Broken rules
          </h2>
          <ul className="ro-plain">
            {board.breaks?.slice(0, 12).map((broken) => (
              <li key={broken.text} {...PRIVATE}>
                {broken.text}
              </li>
            ))}
          </ul>
          {(board.breaks?.length ?? 0) > 12 && <p className="ro-fine">And {(board.breaks?.length ?? 0) - 12} more.</p>}
        </section>
      )}

      <section className="ro-card ro-fair" aria-label="Fairness">
        <h2>Fairness</h2>
        <dl>
          <div>
            <dt>Nights each</dt>
            <dd>
              {board.fair.nights[0]}–{board.fair.nights[1]}
            </dd>
          </div>
          <div>
            <dt>Weekend shifts each</dt>
            <dd>
              {board.fair.weekends[0]}–{board.fair.weekends[1]}
            </dd>
          </div>
          <div>
            <dt>Paid hours a week</dt>
            <dd>
              {board.fair.hours[0]}–{board.fair.hours[1]}
            </dd>
          </div>
        </dl>
        <p className="ro-fine">{isManager ? 'A fair share follows the contract. A person who must not work nights has no share of them.' : 'Counted from the plan. A fair share follows each person’s contract.'}</p>
      </section>

      <section className="ro-card ro-rules" aria-label="Rules">
        <h2>
          Rules <small>this app’s own examples, not any country’s law</small>
        </h2>
        <ul className="ro-plain">
          <li>{board.labour.rest} hours of rest between shifts</li>
          <li>{board.labour.week} paid hours a week at most, or the contract. A week is seven days from the plan’s first day</li>
          <li>
            A {board.labour.breakHours * 60}-minute unpaid break in a shift over {board.labour.breakAfter} hours
          </li>
          <li>
            {board.labour.daysInARow} days and {board.labour.nightsInARow} nights in a row at most
          </li>
          <li>One shift a day{board.team.needsSkill ? `, and one who can ${board.team.skill.toLowerCase()} on each` : ''}</li>
        </ul>
        <p className="ro-fine">The app knows nothing of the days before the plan: everybody starts it rested. Check the first days against the plan before.</p>
        <p className="ro-fine">
          Edit them in <code>Rules/Labour.cs</code>.
        </p>
      </section>
    </aside>
  );
}

const BoardView = memo(function BoardView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = (node?.props ?? {}) as Record<string, unknown>;
  const stateJson = props['state'];
  const targetsJson = props['targets'];
  const state = useMemo(() => readState(stateJson), [stateJson]);
  const targets = useMemo(() => readTargets(targetsJson), [targetsJson]);
  const problem = text(props['problem']);
  const actId = text(props['actId']);
  const [tab, setTab] = useState<'plan' | 'side'>('plan');
  const [isEditing, setIsEditing] = useState(false);
  const [shownProblem, setShownProblem] = useState('');

  const act = useCallback<Act>(
    (what, more = {}) => {
      if (actId) context.dispatchAction(actId, JSON.stringify({ t: what, ...more }));
    },
    [actId, context],
  );

  if (problem !== shownProblem) setShownProblem(problem);

  if (!state) return null;

  if (!('role' in state)) {
    return (
      <div className="ro-board is-empty">
        <div className="ro-card ro-lone">
          <Logo />
          {state.mode === 'loading' && <h2>Opening the plan</h2>}
          {state.mode === 'gone' && (
            <>
              <h2>No plan here</h2>
              <p>This team’s link doesn’t open a plan. The team may have been deleted, or nobody opened it for 90 days.</p>
              <button type="button" className="ro-button is-accent" onClick={() => act('example')}>
                See the example
              </button>
            </>
          )}
          {state.mode === 'unread' && (
            <>
              <h2>The plan can’t be read right now</h2>
              <p>Nothing is lost. Try again in a moment.</p>
              <button type="button" className="ro-button is-accent" onClick={() => act('reload')}>
                Try again
              </button>
            </>
          )}
        </div>
      </div>
    );
  }

  const board = state;
  const isManager = board.role === 'manager';
  const last = board.team.days[board.team.days.length - 1];
  const first = board.team.days[0];
  const waiting = board.wishes.filter((wish) => wish.state === 'waiting').length + board.trades.filter((trade) => (isManager ? trade.state === 'agreed' : trade.isForMe && trade.state === 'asked')).length;

  return (
    <div className={`ro-board is-tab-${board.open ? 'side' : tab}`}>
      <header className="ro-bar">
        <Logo />
        <div className="ro-title">
          <h1 {...PRIVATE}>{board.team.name}</h1>
          <span>
            {first.n} {first.m} – {last.n} {last.m}
            {board.mode === 'example' ? ' · an invented example' : ''}
          </span>
        </div>
        <div className={`ro-proof${board.isSolving ? ' is-solving' : board.broken > 0 ? ' is-broken' : ''}`} role="status">
          <b>{board.isSolving ? 'Solving' : board.broken === 0 ? 'Every rule holds' : `${board.broken} ${board.broken === 1 ? 'rule' : 'rules'} broken`}</b>
          {board.made && !board.isSolving && (
            <span>
              {board.isMoved ? 'moved by hand since it was solved' : `solved in ${board.made.ms} ms · ${board.made.tries.toLocaleString('en-US')} tries${board.made.hitLimit ? ' · stopped at the time limit' : ''}`}
            </span>
          )}
          {isManager && board.isStale && !board.isSolving && <span className="ro-stale">Plan is out of date</span>}
        </div>
        <div className="ro-tools">
          {isManager && (
            <button type="button" className="ro-button" onClick={() => act('solve')} disabled={board.isSolving}>
              <Icon name="play" />
              <span>Solve again</span>
            </button>
          )}
          {isManager && (
            <button type="button" className="ro-button" onClick={() => act('undo')} disabled={!board.canUndo}>
              <Icon name="undo" />
              <span>Undo</span>
            </button>
          )}
          {isManager && (
            <button type="button" className="ro-button" onClick={() => setIsEditing(true)}>
              <Icon name="people" />
              <span>Team</span>
            </button>
          )}
          <button type="button" className="ro-button is-wide-only" onClick={() => download(`${board.team.name}.csv`, board.csv)}>
            <Icon name="sheet" />
            <span>CSV</span>
          </button>
          <button type="button" className="ro-button is-wide-only" onClick={() => window.print()}>
            <Icon name="print" />
            <span>Print</span>
          </button>
          {isManager && board.mode === 'example' && (
            <button type="button" className="ro-button is-accent" onClick={() => act('start')} disabled={board.isSaving || board.isSolving}>
              <Icon name="save" />
              <span>{board.isSaving ? 'Saving' : 'Save as my team'}</span>
            </button>
          )}
          {isManager && board.mode === 'team' && (
            <button type="button" className="ro-button is-accent" onClick={() => act('invite')}>
              <Icon name="link" />
              <span>Link</span>
            </button>
          )}
          <button type="button" className="ro-button is-icon" aria-label="About and your data" onClick={() => act('menu')}>
            <Icon name="menu" />
          </button>
        </div>
      </header>

      {board.isPreview && (
        <div className="ro-preview">
          <Icon name="eye" />
          <span>This is what {board.people[board.me]?.name} sees: everybody’s shifts, and only their own wishes.</span>
          <button type="button" className="ro-mini" onClick={() => act('as', { person: null })}>
            Back to my view
          </button>
        </div>
      )}

      {board.isUnsaved && (
        <div className="ro-problem" role="status">
          <span>The latest changes are not saved yet. The app keeps trying, so leave this page open.</span>
        </div>
      )}

      {board.isLost && (
        <div className="ro-problem" role="status">
          <span>Something could not be saved and was left out. Look at the latest wishes and trades, and add again what is missing after opening the page again.</span>
        </div>
      )}

      {shownProblem && !isEditing && (
        <div className="ro-problem" role="alert">
          <span>{shownProblem}</span>
          <button type="button" className="ro-x" aria-label="Dismiss" onClick={() => act('ok')}>
            <Icon name="close" />
          </button>
        </div>
      )}

      <nav className="ro-tabs" aria-label="Views">
        <button type="button" className={tab === 'plan' && !board.open ? 'is-on' : ''} onClick={() => (board.open ? act('open', { p: -1, d: -1 }) : setTab('plan'))}>
          Plan
        </button>
        <button type="button" className={tab === 'side' || board.open ? 'is-on' : ''} onClick={() => setTab('side')}>
          {isManager ? 'Wishes' : 'Mine'}
          {waiting > 0 && <b>{waiting}</b>}
        </button>
      </nav>

      <div className="ro-main">
        <div className="ro-plan">
          <Grid board={board} targets={targets} act={act} />
          <div className="ro-legend">
            <span>{isManager ? 'Drag a shift to another cell, and the app checks the rules as you go. Press a shift to ask why that person has it.' : board.me >= 0 ? 'Press one of your shifts to ask why.' : 'The plan shows everybody’s shifts. Pick your name to see yours.'}</span>
            {isManager && (
              <label>
                See it as
                <select value="" onChange={(event) => event.target.value && act('as', { person: event.target.value })}>
                  <option value="">a team member</option>
                  {board.people.map((person) => (
                    <option key={person.id} value={person.id}>
                      {person.name}
                    </option>
                  ))}
                </select>
              </label>
            )}
            {!isManager && !board.isPreview && board.me >= 0 && (
              <button type="button" className="ro-mini" onClick={() => act('unclaim')}>
                I’m not {firstName(board.people[board.me].name)}
              </button>
            )}
            <span className="ro-points" title="What the plan pays for wishes it can’t keep and for unfair shares. The solver looks for the fewest.">
              The plan pays {board.points.toLocaleString('en-US', { maximumFractionDigits: 1 })} points
            </span>
          </div>
        </div>
        <Side board={board} act={act} refusal={shownProblem} />
      </div>

      {isEditing && isManager && <TeamForm board={board} act={act} refusal={shownProblem} onClose={() => setIsEditing(false)} />}
    </div>
  );
});

export function createBoardResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'rota-board' ? BoardView : undefined);
}
