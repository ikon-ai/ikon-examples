import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Block, type Cell, type Evidence, type Mark, type Ranking, type Requirement, type Standing, type Table } from './types';
import './shortlist.css';

const MOST_WEIGHT = 10;

function parse<T>(json: unknown, empty: T): T {
  if (typeof json !== 'string' || json.length === 0) return empty;
  try {
    return JSON.parse(json) as T;
  } catch {
    // A value that is not JSON is shown as nothing. The server sends the next one whole
    return empty;
  }
}

/** Tenths of a point as they are written: 918 is "91.8" */
function tenths(value: number): string {
  return `${Math.floor(value / 10)}.${Math.abs(value % 10)}`;
}

/**
 * The weighted total in tenths, in whole numbers: the same arithmetic as Scoring.Total in Rules/Scoring.cs. ScoringTests.cs compares Scoring.Total with a C# copy of this formula, so change both together.
 * The browser adds up while a weight is dragged, and the server's ranking replaces the result a moment later.
 */
function total(weights: number[], points: number[]): number {
  let sum = 0;
  let by = 0;
  for (let i = 0; i < weights.length; i++) {
    sum += weights[i] * (points[i] ?? 0);
    by += weights[i];
  }
  return by === 0 ? 0 : Math.floor((2 * sum + by) / (2 * by));
}

interface Standings {
  standings: Standing[];
  winner: string;
  runnerUp: string;
  margin: number;
  decider: string;
}

/** Where the offers stand under some weights: totals, ranks, who leads and by how much. The points of each offer do not depend on the weights */
function stand(ranking: Ranking, requirements: Requirement[], weights: number[]): Standings {
  const totals = ranking.standings.map((s) => (s.out === 'none' ? total(weights, s.points) : 0));
  const standings = ranking.standings.map((s, i) => ({
    ...s,
    total: totals[i],
    rank: s.out !== 'none' ? 0 : 1 + ranking.standings.filter((other, j) => other.out === 'none' && totals[j] > totals[i]).length,
  }));
  const best = standings.filter((s) => s.out === 'none').sort((a, b) => b.total - a.total);
  const sum = weights.reduce((a, b) => a + b, 0);
  if (best.length === 0 || sum === 0 || (best.length > 1 && best[0].total === best[1].total)) return { standings, winner: '', runnerUp: '', margin: 0, decider: '' };
  if (best.length === 1) return { standings, winner: best[0].offer, runnerUp: '', margin: 0, decider: '' };
  let decider = '';
  let most = 0;
  requirements.forEach((requirement, r) => {
    const lead = weights[r] * (best[0].points[r] - best[1].points[r]);
    if (lead > most) {
      decider = requirement.id;
      most = lead;
    }
  });
  return { standings, winner: best[0].offer, runnerUp: best[1].offer, margin: best[0].total - best[1].total, decider };
}

/** An offer that is neither ranked nor out: it has not been read to its end, or a scored cell of it waits for a reading to be chosen */
function isHeld(standing: Standing): boolean {
  return standing.out === 'unread' || standing.out === 'twoReadings';
}

const HINT: Record<string, string> = {
  price: 'lowest is best',
  lower: 'less is better',
  higher: 'more is better',
  yesNo: 'yes or no',
  date: 'earliest is best',
};

function hint(requirement: Requirement): string {
  const unit = requirement.unit ? ` · ${requirement.unit}` : '';
  return `${HINT[requirement.kind] ?? ''}${unit}`;
}

/** A limit on the price is an amount in the comparison's currency, and is shown with it */
function limit(requirement: Requirement, currency: string): string {
  if (requirement.limit === null) return '';
  const unit = requirement.kind === 'price' ? currency : requirement.unit;
  return `${requirement.kind === 'higher' ? 'at least' : 'at most'} ${requirement.limit}${unit ? ` ${unit}` : ''}`;
}

function place(evidence: Evidence): string {
  if (evidence.page === 0 && evidence.paragraph === 0) return '';
  return evidence.hasPages ? `p. ${evidence.page}` : `¶ ${evidence.paragraph}`;
}

/** Why an offer is out, in a few words */
function outLine(standing: Standing, table: Table, column: number): string {
  const r = table.requirements.findIndex((x) => x.id === standing.outReq);
  if (r < 0) return 'Out';
  const [requirement, cell] = [table.requirements[r], table.cells[column]?.[r]];
  switch (standing.out) {
    case 'notStated':
      return `Does not state: ${requirement.text}`;
    case 'notProven':
      return `Not proven: ${requirement.text}`;
    case 'twoReadings':
      return `Choose a reading to rank this offer: ${requirement.text}`;
    case 'saysNo':
      return `No: ${requirement.text}`;
    case 'underLimit':
    case 'overLimit':
      return `${requirement.text}: ${cell?.shown ?? ''}, needs ${limit(requirement, table.terms.currency)}`;
    default:
      return 'Out';
  }
}

/** What a feedback screenshot paints over: a person's own offers and what was found in them */
const PRIVATE = { 'data-ikon-private': '1' };

interface ParagraphProps {
  block: Block;
  index: number;
  marks: Mark[] | undefined;
  pulse: number;
  onCell: (cell: string) => void;
}

const Paragraph = memo(function Paragraph({ block, index, marks, pulse, onCell }: ParagraphProps) {
  const parts: React.ReactNode[] = [];
  const own = marks ?? [];

  // Two cells may rest on words that overlap. The text is cut at every edge, and a stretch is lit when any cell that covers it is
  const edges = [...new Set([0, block.t.length, ...own.flatMap((m) => [m.start, m.end])])].filter((e) => e >= 0 && e <= block.t.length).sort((a, b) => a - b);

  for (let i = 0; i + 1 < edges.length; i++) {
    const [start, end] = [edges[i], edges[i + 1]];
    const covering = own.filter((m) => m.start <= start && m.end >= end);
    if (covering.length === 0) {
      parts.push(block.t.slice(start, end));
      continue;
    }
    const isLit = covering.some((m) => m.lit);
    const isOn = covering.some((m) => m.on);
    const next = covering.find((m) => !m.on) ?? covering[0];
    parts.push(
      <mark key={`${start}-${isOn ? pulse : 0}`} className={`sl-mark${isLit ? ' is-lit' : ''}${isOn ? ' is-on' : ''}`} onClick={() => onCell(next.cell)}>
        {block.t.slice(start, end)}
      </mark>,
    );
  }

  return block.h ? (
    <h3 className="sl-heading" data-block={index}>
      {parts}
    </h3>
  ) : (
    <p className="sl-para" data-block={index}>
      {parts}
    </p>
  );
});

interface PaperProps {
  blocks: Block[];
  name: string;
  pages: number;
  marks: Map<number, Mark[]>;
  isPrivate: boolean;
  pulse: number;
  onCell: (cell: string) => void;
}

const Paper = memo(function Paper({ blocks, name, pages, marks, isPrivate, pulse, onCell }: PaperProps) {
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
    <article className="sl-paper" aria-label={name} {...(isPrivate ? PRIVATE : {})}>
      {sheets.map((sheet) => (
        <section key={sheet.page} className="sl-sheet">
          {pages > 1 && (
            <div className="sl-pageno" aria-hidden="true">
              {sheet.page} / {pages}
            </div>
          )}
          {blocks.slice(sheet.from, sheet.to).map((block, i) => {
            const index = sheet.from + i;
            return <Paragraph key={index} block={block} index={index} marks={marks.get(index)} pulse={pulse} onCell={onCell} />;
          })}
        </section>
      ))}
    </article>
  );
});

interface SliderProps {
  requirement: Requirement;
  weight: number;
  onWeight: (id: string, weight: number) => void;
}

const Slider = memo(function Slider({ requirement, weight, onWeight }: SliderProps) {
  return (
    <label className="sl-weight">
      <input
        type="range"
        min={0}
        max={MOST_WEIGHT}
        step={1}
        value={weight}
        aria-label={`Weight of ${requirement.text}`}
        style={{ '--fill': `${(weight / MOST_WEIGHT) * 100}%` } as React.CSSProperties}
        onChange={(e) => onWeight(requirement.id, Number(e.target.value))}
      />
      <span className="sl-weight-no" aria-hidden="true">
        {weight}
      </span>
    </label>
  );
});

function cellText(cell: Cell): string {
  switch (cell.state) {
    case 'stated':
      return cell.shown;
    case 'notStated':
      return 'Not stated';
    case 'notProven':
      return 'Not proven';
    case 'twoReadings':
      return 'Two readings';
    case 'partRead':
      return 'Read in part';
    default:
      return '';
  }
}

interface Picked {
  offer: string;
  /** The requirement's id, or "" for the offer's total */
  req: string;
  line: number;
}

const BoardNode = memo(function BoardNode({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { table: tableJson, ranking: rankingJson, weights: weightsJson, doc: docJson, reading: readingJson } = props;
  const table = useMemo(() => parse<Table | null>(tableJson, null), [tableJson]);
  const ranking = useMemo(() => parse<Ranking | null>(rankingJson, null), [rankingJson]);
  const served = useMemo(() => parse<number[]>(weightsJson, []), [weightsJson]);
  const blocks = useMemo(() => parse<Block[]>(docJson, []), [docJson]);
  const reading = useMemo(() => parse<string[]>(readingJson, []), [readingJson]);
  const view = String(props['view'] ?? 'sample');
  const docId = String(props['docId'] ?? '');
  const docName = String(props['docName'] ?? '');
  const docPages = Number(props['docPages'] ?? 0);
  const adding = String(props['adding'] ?? '');
  const state = String(props['state'] ?? '');
  const hasMine = props['hasMine'] === true;
  const weightId = props['weightId'] as string | undefined;
  const offerId = props['offerId'] as string | undefined;
  const viewId = props['viewId'] as string | undefined;
  const pickId = props['pickId'] as string | undefined;
  const children = node?.children ?? [];
  const slot = (i: number) => (children[i] ? context.renderChildren([children[i]]) : null);
  const isLink = view === 'link';
  const isMine = view === 'mine';

  // The weights as the person has them under the pointer. The server's follow a moment later, and then these are let go
  const [dragged, setDragged] = useState<number[] | null>(null);
  const sendRef = useRef<{ frame: number; latest: Map<string, number> }>({ frame: 0, latest: new Map() });
  const settleRef = useRef(0);
  const [picked, setPicked] = useState<Picked | null>(null);
  const [pulse, setPulse] = useState(0);
  const [side, setSide] = useState<'table' | 'proof'>('table');
  const [news, setNews] = useState('');
  const paneRef = useRef<HTMLDivElement>(null);
  const leaderRef = useRef({ key: '', winner: '' });

  const requirements = table?.requirements;
  const weights = useMemo(() => (dragged && requirements && dragged.length === requirements.length ? dragged : served), [dragged, served, requirements]);

  // Once the server has the same weights, its ranking is the one on the page
  const isLive = weights === served || weights.every((w, i) => w === served[i]);

  useEffect(() => {
    const send = sendRef.current;
    return () => {
      cancelAnimationFrame(send.frame);
      window.clearTimeout(settleRef.current);
    };
  }, []);

  const onWeight = useCallback(
    (id: string, weight: number) => {
      if (!requirements) return;
      setDragged((now) => (now && now.length === requirements.length ? now : served).map((w, i) => (requirements[i].id === id ? weight : w)));

      // One message a frame at most, with the newest weight of each requirement
      const send = sendRef.current;
      send.latest.set(id, weight);
      if (send.frame === 0) {
        send.frame = requestAnimationFrame(() => {
          send.frame = 0;
          for (const [requirement, value] of send.latest) if (weightId) context.dispatchAction(weightId, `${requirement} ${value}`);
          send.latest.clear();
        });
      }

      // If the server's weights never come to match, the page goes back to what the server has
      window.clearTimeout(settleRef.current);
      settleRef.current = window.setTimeout(() => setDragged(null), 2500);
    },
    [context, weightId, requirements, served],
  );

  const stood = useMemo(() => (table && ranking && ranking.standings.length === table.offers.length ? stand(ranking, table.requirements, weights) : null), [table, ranking, weights]);

  // A note when the lead changes hands under the person's own weights. A change to another table shows no note
  const tableKey = table ? `${view} ${table.offers.map((o) => o.id).join(' ')} ${table.requirements.map((r) => r.id).join(' ')}` : '';
  const isScored = weights.some((w) => w > 0);
  useEffect(() => {
    const winner = stood?.winner ?? '';
    const before = leaderRef.current;
    leaderRef.current = { key: tableKey, winner };
    if (before.key !== tableKey || before.winner === winner || !table || reading.length > 0) return;
    const name = (id: string) => table.offers.find((o) => o.id === id)?.name ?? '';
    setNews(!isScored ? 'Nothing is scored' : winner && before.winner ? `${name(winner)} takes the lead from ${name(before.winner)}` : winner ? `${name(winner)} takes the lead` : 'The top offers are level');
    const timer = window.setTimeout(() => setNews(''), 4200);
    return () => window.clearTimeout(timer);
  }, [stood?.winner, tableKey, table, reading.length, isScored]);

  // The cell that is selected. Without a press it is the first price, at its last amount: that is where a fee in the small print shows
  const chosen = useMemo<Picked | null>(() => {
    if (!table || table.offers.length === 0 || table.requirements.length === 0) return null;
    if (picked && table.offers.some((o) => o.id === picked.offer) && (picked.req === '' || table.requirements.some((r) => r.id === picked.req))) return picked;
    const r = Math.max(0, table.requirements.findIndex((x) => x.kind === 'price'));
    const c = Math.max(0, table.offers.findIndex((o) => o.id === docId));
    const cell = table.cells[c]?.[r];
    return { offer: table.offers[c].id, req: table.requirements[r].id, line: Math.max(0, (cell?.evidence.length ?? 1) - 1) };
  }, [table, picked, docId]);

  const column = table && chosen ? table.offers.findIndex((o) => o.id === chosen.offer) : -1;
  const row = table && chosen ? table.requirements.findIndex((r) => r.id === chosen.req) : -1;
  const cell = table && column >= 0 && row >= 0 ? table.cells[column][row] : null;

  const select = useCallback(
    (offer: string, req: string, line = 0, turn = true) => {
      setPicked({ offer, req, line });
      setPulse((p) => p + 1);
      if (!isLink && offerId && offer !== docId) context.dispatchAction(offerId, offer);
      if (turn) setSide('proof');
    },
    [context, offerId, docId, isLink],
  );

  const onMark = useCallback(
    (key: string) => {
      const [offer, req, line] = key.split(' ');
      select(offer, req, Number(line), false);
    },
    [select],
  );

  // The words of every cell of the open offer are underlined, and those of the selected cell are lit
  const marks = useMemo(() => {
    const byBlock = new Map<number, Mark[]>();
    const c = table ? table.offers.findIndex((o) => o.id === docId) : -1;
    if (!table || c < 0) return byBlock;
    table.cells[c].forEach((own, r) => {
      own.evidence.forEach((evidence, line) => {
        const lit = chosen?.offer === docId && chosen.req === table.requirements[r].id;
        const on = lit && line === Math.min(chosen.line, own.evidence.length - 1);
        for (const span of [...evidence.spans, ...evidence.besideSpans]) {
          const list = byBlock.get(span.block) ?? [];
          list.push({ start: span.start, end: span.end, lit, on, cell: `${docId} ${table.requirements[r].id} ${line}` });
          byBlock.set(span.block, list);
        }
      });
    });
    return byBlock;
  }, [table, docId, chosen]);

  // The quoted words of the selected line come into view when they are lit, and again when their offer has arrived
  const target = cell && chosen ? (cell.evidence[Math.min(chosen.line, cell.evidence.length - 1)]?.spans[0] ?? null) : null;
  useEffect(() => {
    if (!target || isLink || chosen?.offer !== docId) return;
    const pane = paneRef.current;
    const block = pane?.querySelector<HTMLElement>(`[data-block="${target.block}"]`);
    const words = block?.querySelector<HTMLElement>('mark.is-on') ?? block;
    if (!words || !pane) return;
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const frame = requestAnimationFrame(() => {
      const [at, room] = [words.getBoundingClientRect(), pane.getBoundingClientRect()];
      const isFar = Math.abs(at.top - room.top) > pane.clientHeight * 1.5;
      words.scrollIntoView({ behavior: reduce || isFar ? 'auto' : 'smooth', block: 'center' });
    });
    return () => cancelAnimationFrame(frame);
  }, [target, pulse, blocks, isLink, docId, chosen?.offer, side]);

  const top = (
    <header className="sl-top">
      <div className="sl-brand" aria-label="Shortlist">
        <span className="sl-brand-mark" aria-hidden="true" />
        Shortlist
      </div>
      {!isLink && (hasMine || isMine) && (
        <div className="sl-switch" role="group" aria-label="Which comparison">
          <button type="button" className={isMine ? 'is-on' : ''} onClick={() => viewId && context.dispatchAction(viewId, 'mine')}>
            Yours
          </button>
          <button type="button" className={!isMine ? 'is-on' : ''} onClick={() => viewId && context.dispatchAction(viewId, 'sample')}>
            Sample
          </button>
        </div>
      )}
      <div className="sl-top-actions">{slot(0)}</div>
    </header>
  );

  if (isLink && state) {
    return (
      <div className={`sl ${className ?? ''}`}>
        {top}
        <div className="sl-alert">{slot(4)}</div>
        <main className="sl-alone">
          {state === 'opening' ? (
            <p className="sl-quiet">Opening the comparison</p>
          ) : (
            <>
              <h1 className="sl-title">{state === 'failed' ? 'This comparison can’t be read right now' : 'This comparison is no longer shared'}</h1>
              <p className="sl-quiet">{state === 'failed' ? 'Try again in a moment.' : 'Its owner has stopped sharing it, or it has been deleted.'}</p>
            </>
          )}
        </main>
      </div>
    );
  }

  const isEmpty = !table || table.requirements.length === 0 || table.offers.length === 0;
  const name = (id: string) => table?.offers.find((o) => o.id === id)?.name ?? '';
  const requirementText = (id: string) => table?.requirements.find((r) => r.id === id)?.text ?? '';
  const sumOfWeights = weights.reduce((a, b) => a + b, 0);
  const isCompared = table !== null && table.cells.some((c) => c.some((x) => x.state !== 'pending'));

  // An offer that has not been read for everything that is scored is not ranked and not out. Its column says which it is
  const unreadLine = (c: number, id: string) => (reading.includes(id) ? 'Reading' : table?.cells[c]?.some((x) => x.isPartRead || x.state === 'partRead') ? 'Read in part' : 'Not compared');

  let verdict = '';
  let sub = '';
  if (table && stood && !isEmpty && isCompared) {
    const inRunning = stood.standings.filter((s) => s.out === 'none');
    if (stood.winner) {
      const waiting = stood.standings.some(isHeld);
      verdict = stood.runnerUp
        ? `${name(stood.winner)} wins by ${tenths(stood.margin)} points`
        : waiting
          ? `${name(stood.winner)} is the only offer that can be ranked yet`
          : `${name(stood.winner)} is the only offer that meets every must-have`;
      const parts: string[] = [];
      if (stood.decider) parts.push(`${requirementText(stood.decider)} gives most of the lead`);
      if (isLive && ranking?.flip) {
        const flip = ranking.flip;
        const then = flip.winner ? `would put ${name(flip.winner)} first` : 'would make the top offers level';
        parts.push(`${requirementText(flip.req)} at weight ${flip.to} instead of ${flip.from} ${then}`);
      } else if (isLive && stood.runnerUp) parts.push('no single weight would take the lead away');
      sub = parts.join(' · ');
    } else if (inRunning.length === 0) verdict = stood.standings.some((s) => s.out === 'twoReadings') ? 'Choose a reading to rank the offers' : stood.standings.some(isHeld) ? 'Not compared yet' : 'Every offer is out';
    else if (sumOfWeights === 0) verdict = 'Every weight is 0, so nothing is scored';
    else verdict = 'The top offers are level';
    const unread = stood.standings.filter((s) => s.out === 'unread').length;
    if (unread > 0 && inRunning.length > 0) sub = [sub, `${unread} ${unread === 1 ? 'offer is' : 'offers are'} not read to the end and not ranked`].filter(Boolean).join(' · ');
    const open = stood.standings.filter((s) => s.out === 'twoReadings').length;
    if (open > 0 && inRunning.length > 0) sub = [sub, `${open} ${open === 1 ? 'offer waits' : 'offers wait'} for a reading to be chosen and ${open === 1 ? 'is' : 'are'} not ranked`].filter(Boolean).join(' · ');
  }

  const standing = stood && column >= 0 ? stood.standings[column] : null;

  const proof =
    table && chosen && column >= 0 ? (
      <section className="sl-proof" aria-label="Proof" {...(isMine || isLink ? PRIVATE : {})}>
        <div className="sl-proof-head">
          <span className="sl-proof-offer">{table.offers[column].name}</span>
          <span className="sl-proof-req">{row >= 0 ? table.requirements[row].text : 'Total'}</span>
        </div>
        {row < 0 && standing && (
          <div className="sl-sum">
            {standing.out === 'twoReadings' ? (
              <p className="sl-proof-why">
                {requirementText(standing.outReq)} has two readings in this offer. {isMine ? 'Choose a reading to rank this offer' : 'Its owner has to choose a reading before this offer is ranked'}. Until then it is not ranked, and nothing puts it out.
              </p>
            ) : standing.out === 'unread' ? (
              <p className="sl-proof-why">This offer has not been read to its end for everything that is scored, so it is not ranked and nothing puts it out.{isMine ? ' Press Compare.' : ''}</p>
            ) : standing.out !== 'none' ? (
              <p className="sl-proof-why">{outLine(standing, table, column)}. An offer that misses a must-have is out, whatever its score.</p>
            ) : (
              <>
                {table.requirements.map((requirement, r) => (
                  <div key={requirement.id} className="sl-sum-line">
                    <span>{requirement.text}</span>
                    <span className="sl-num">
                      {weights[r]} × {tenths(standing.points[r])}
                    </span>
                  </div>
                ))}
                <div className="sl-sum-line is-total">
                  <span>
                    Sum ÷ {sumOfWeights}, the sum of the weights
                  </span>
                  <span className="sl-num">{tenths(standing.total)}</span>
                </div>
              </>
            )}
          </div>
        )}
        {cell && row >= 0 && (
          <>
            <div className="sl-proof-value">
              {cell.state === 'notProven' ? (
                <>
                  <span className="sl-tag">Not proven</span>
                  {cell.claim && <s className="sl-struck">{cell.claim}</s>}
                </>
              ) : cell.state === 'pending' ? (
                <span className="sl-tag is-quiet">{reading.includes(chosen.offer) ? 'Being read' : 'Not looked for yet'}</span>
              ) : (
                <span className={cell.state === 'stated' ? 'sl-value' : 'sl-tag'}>{cellText(cell)}</span>
              )}
              {cell.state === 'stated' && standing && standing.out === 'none' && (
                <span className="sl-points">
                  {tenths(standing.points[row])} points × weight {weights[row]}
                </span>
              )}
            </div>
            {cell.state === 'notStated' && <p className="sl-proof-why">The AI was given the whole offer and found nothing about this. It scores 0 here{isMine ? ', and it becomes a question for the supplier' : ''}.</p>}
            {cell.state === 'partRead' && <p className="sl-proof-why">Not found in the parts of the offer that were read. The rest has not been read yet, so nothing is said of the offer.{isMine ? ' Press Compare to read the rest.' : ''}</p>}
            {cell.state === 'pending' && !reading.includes(chosen.offer) && isMine && <p className="sl-proof-why">Press Compare to look for it.</p>}
            {cell.state === 'notProven' && cell.why && <p className="sl-proof-why">{cell.why} It counts as not stated.</p>}
            {cell.state === 'twoReadings' && cell.why && <p className="sl-proof-why">{cell.why} {isMine ? 'Choose a reading to rank this offer.' : 'The offer is not ranked until its owner has chosen.'}</p>}
            {cell.state === 'twoReadings' && cell.readings.length > 0 && (
              <div className="sl-readings">
                {cell.readings.map((value, i) =>
                  isMine ? (
                    <button
                      key={value}
                      type="button"
                      className="sl-reading"
                      onClick={() => pickId && context.dispatchAction(pickId, `${chosen.offer} ${chosen.req} ${cell.pickLine ?? 0} ${i}`)}
                    >
                      It is {value}
                    </button>
                  ) : (
                    <span key={value} className="sl-reading is-still">
                      {value}
                    </span>
                  ),
                )}
              </div>
            )}
            {cell.caution && <p className="sl-caution">{cell.caution}</p>}
            {cell.evidence.length > 0 && (
              <ol className="sl-lines">
                {cell.evidence.map((evidence, line) => (
                  <li key={`${evidence.quote} ${evidence.claimed} ${evidence.sum}`}>
                    <button
                      type="button"
                      className={`sl-line${line === Math.min(chosen.line, cell.evidence.length - 1) ? ' is-on' : ''}${evidence.claimed ? ' is-refused' : ''}`}
                      onClick={() => select(chosen.offer, chosen.req, line, false)}
                    >
                      <span className="sl-line-quote">
                        “{evidence.quote}”{place(evidence) && <span className="sl-line-place">{place(evidence)}</span>}
                      </span>
                      {evidence.beside && <span className="sl-line-beside">read with “{evidence.beside}”</span>}
                      {evidence.sum && <span className="sl-line-sum sl-num">{evidence.sum}</span>}
                      {evidence.claimed && (
                        <span className="sl-line-why">
                          <s>{evidence.claimed}</s> {evidence.why}
                        </span>
                      )}
                    </button>
                  </li>
                ))}
              </ol>
            )}
            {cell.notes.map((note) => (
              <p key={note} className="sl-note">
                {note}
              </p>
            ))}
            {table.requirements[row].kind === 'price' && cell.state === 'stated' && (
              <p className="sl-note">
                For {table.terms.quantity} {table.terms.quantity === 1 ? 'unit' : 'units'} over {table.terms.months} months, without VAT, in {table.terms.currency}.
              </p>
            )}
          </>
        )}
      </section>
    ) : null;

  const grid = table && stood && !isEmpty && (
    <div className="sl-scroll" {...(isMine || isLink ? PRIVATE : {})}>
      <table className="sl-table" style={{ '--offers': table.offers.length } as React.CSSProperties}>
        <thead>
          <tr>
            <th className="sl-corner" scope="col">
              <span className="sl-label">Requirement</span>
              <span className="sl-label is-right">Weight</span>
            </th>
            {table.offers.map((offer, c) => {
              const s = stood.standings[c];
              const isWinner = stood.winner === offer.id;
              return (
                <th key={offer.id} scope="col" className={`sl-head${isWinner ? ' is-winner' : ''}${s.out !== 'none' && !isHeld(s) ? ' is-out' : ''}${chosen?.offer === offer.id ? ' is-picked' : ''}`}>
                  <button type="button" className="sl-head-button" onClick={() => select(offer.id, '', 0)} aria-label={`${offer.name}: how its total adds up`}>
                    <span className="sl-head-name">{offer.name}</span>
                    {s.out === 'twoReadings' ? (
                      <span className="sl-head-out is-quiet">Choose a reading</span>
                    ) : s.out === 'unread' ? (
                      <span className="sl-head-out is-quiet">{unreadLine(c, offer.id)}</span>
                    ) : s.out !== 'none' ? (
                      <span className="sl-head-out">Out</span>
                    ) : isCompared ? (
                      <span className="sl-head-score">
                        <span className="sl-head-total sl-num">{tenths(s.total)}</span>
                        <span className={`sl-rank${isWinner ? ' is-first' : ''}`}>{s.rank === 1 && !isWinner ? '1=' : s.rank}</span>
                      </span>
                    ) : (
                      <span className="sl-head-out is-quiet">{reading.includes(offer.id) ? 'Reading' : 'Not compared'}</span>
                    )}
                  </button>
                  {s.out !== 'none' && s.out !== 'unread' && <span className="sl-head-why">{outLine(s, table, c)}</span>}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody>
          {table.requirements.map((requirement, r) => (
            <tr key={requirement.id} className={weights[r] === 0 ? 'is-unweighted' : ''}>
              <th scope="row" className="sl-req">
                <span className="sl-req-text">{requirement.text}</span>
                <span className="sl-req-hint">
                  {requirement.isMust && <span className="sl-must">must{limit(requirement, table.terms.currency) ? ` · ${limit(requirement, table.terms.currency)}` : ''}</span>}
                  {hint(requirement)}
                </span>
                <Slider requirement={requirement} weight={weights[r] ?? 0} onWeight={onWeight} />
              </th>
              {table.offers.map((offer, c) => {
                const own = table.cells[c][r];
                const s = stood.standings[c];
                const isPicked = chosen?.offer === offer.id && chosen.req === requirement.id;
                const isReading = own.state === 'pending' && reading.includes(offer.id);
                return (
                  <td key={offer.id} className={`sl-cell is-${own.state}${isPicked ? ' is-picked' : ''}${s.out !== 'none' && !isHeld(s) ? ' is-out' : ''}${stood.winner === offer.id ? ' is-winner' : ''}`}>
                    <button type="button" className="sl-cell-button" onClick={() => select(offer.id, requirement.id, 0)} aria-label={`${offer.name}, ${requirement.text}: ${cellText(own) || 'not looked for yet'}`} aria-pressed={isPicked}>
                      {isReading ? (
                        <span className="sl-shimmer" aria-hidden="true" />
                      ) : own.state === 'pending' ? (
                        <span className="sl-cell-text is-quiet">–</span>
                      ) : (
                        <span className={`sl-cell-text${own.state === 'stated' ? ' sl-num' : ''}`}>
                          {cellText(own)}
                          {own.caution && <span className="sl-dot" aria-label="read the quote" />}
                        </span>
                      )}
                      {own.state === 'notProven' && own.claim && <s className="sl-cell-claim">{own.claim}</s>}
                      {s.out === 'none' && own.state !== 'pending' && (
                        <span className="sl-bar" aria-hidden="true">
                          <span style={{ transform: `scaleX(${s.points[r] / 1000})` }} />
                        </span>
                      )}
                      {s.out === 'none' && own.state !== 'pending' && <span className="sl-cell-points sl-num">{tenths(s.points[r])}</span>}
                    </button>
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
        {isCompared && (
          <tfoot>
            <tr>
              <th scope="row" className="sl-req is-total">
                <span className="sl-req-text">Total</span>
                <span className="sl-req-hint">weight × points ÷ {sumOfWeights}</span>
              </th>
              {table.offers.map((offer, c) => {
                const s = stood.standings[c];
                return (
                  <td key={offer.id} className={`sl-cell is-total${s.out !== 'none' && !isHeld(s) ? ' is-out' : ''}${stood.winner === offer.id ? ' is-winner' : ''}${chosen?.offer === offer.id && chosen.req === '' ? ' is-picked' : ''}`}>
                    <button type="button" className="sl-cell-button" onClick={() => select(offer.id, '', 0)} aria-label={`${offer.name}: total ${s.out === 'twoReadings' ? 'choose a reading' : s.out === 'unread' ? 'not compared' : s.out !== 'none' ? 'out' : tenths(s.total)}`}>
                      <span className="sl-cell-text sl-num">{isHeld(s) ? '–' : s.out !== 'none' ? 'Out' : tenths(s.total)}</span>
                    </button>
                  </td>
                );
              })}
            </tr>
          </tfoot>
        )}
      </table>
    </div>
  );

  const offers = !isLink && table ? table.offers : [];

  return (
    <div className={`sl ${className ?? ''}${isLink ? ' is-link' : ''}`} data-side={side}>
      {top}
      <div className="sl-alert">{slot(4)}</div>
      <nav className="sl-sides" aria-label="View">
        <button type="button" className={side === 'table' ? 'is-on' : ''} onClick={() => setSide('table')}>
          Table
        </button>
        <button type="button" className={side === 'proof' ? 'is-on' : ''} onClick={() => setSide('proof')}>
          {isLink ? 'Quotes' : 'Offer'}
        </button>
      </nav>
      <main className="sl-room">
        <section className="sl-board" aria-label="Comparison">
          {isEmpty ? (
            <div className="sl-empty">
              {isMine && state === 'loading' ? (
                <p className="sl-quiet">Reading your offers</p>
              ) : isMine && state === 'unread' ? (
                <>
                  <h1 className="sl-title">Your offers can’t be read right now</h1>
                  <div className="sl-start">{slot(3)}</div>
                </>
              ) : isMine ? (
                <>
                  <h1 className="sl-title">Compare the offers you received</h1>
                  <ol className="sl-steps">
                    <li className={table && table.requirements.length > 0 ? 'is-done' : ''}>
                      <span>1</span>Say what you need, with weights
                    </li>
                    <li className={table && table.offers.length >= 2 ? 'is-done' : ''}>
                      <span>2</span>Add two to six offers{table && table.offers.length > 0 ? ` · ${table.offers.length} added` : ''}
                    </li>
                    <li>
                      <span>3</span>Compare: every answer has its quote, and every score is a sum
                    </li>
                  </ol>
                  <div className="sl-start">{slot(3)}</div>
                  <div className="sl-under">{slot(2)}</div>
                  <p className="sl-quiet">PDF, Word (.docx) or text, in English · up to 120 pages and 10 MB each · private to you · deleted when nobody has opened them for 90 days</p>
                </>
              ) : (
                <p className="sl-quiet">The sample can’t be shown right now</p>
              )}
            </div>
          ) : (
            <>
              <div className={`sl-verdict${news ? ' has-news' : ''}`} role="status" {...(isMine || isLink ? PRIVATE : {})}>
                <h1 className="sl-verdict-line">{verdict || (reading.length > 0 ? 'Reading the offers' : 'Not compared yet')}</h1>
                <p className="sl-verdict-sub">{news || sub || (isCompared ? '' : isMine ? 'Press Compare. The AI finds the words, and code proves them.' : '')}</p>
              </div>
              {grid}
              <div className="sl-under">{slot(2)}</div>
            </>
          )}
        </section>
        <section className="sl-side" aria-label={isLink ? 'Quoted words' : 'Offer'}>
          {proof}
          {!isLink && (
            <>
              <div className="sl-shelf">
                <div className="sl-tabs" role="tablist" aria-label="Offers" {...(isMine ? PRIVATE : {})}>
                  {offers.map((offer) => (
                    <button key={offer.id} type="button" role="tab" aria-selected={offer.id === docId} className={offer.id === docId ? 'sl-tab is-on' : 'sl-tab'} onClick={() => offerId && offer.id !== docId && context.dispatchAction(offerId, offer.id)}>
                      {offer.name}
                    </button>
                  ))}
                </div>
                <div className="sl-shelf-tools">{slot(1)}</div>
              </div>
              <div key={docId} className="sl-doc-scroll" ref={paneRef}>
                {adding ? (
                  <div className="sl-reading-doc" role="status">
                    <span className="sl-beat" />
                    Reading {adding}
                  </div>
                ) : blocks.length > 0 ? (
                  <Paper blocks={blocks} name={docName} pages={docPages} marks={marks} isPrivate={isMine} pulse={pulse} onCell={onMark} />
                ) : (
                  <p className="sl-quiet sl-doc-empty">{isMine ? 'An offer you add is shown here, with the quoted words highlighted.' : ''}</p>
                )}
              </div>
            </>
          )}
        </section>
      </main>
    </div>
  );
});

export function createBoardResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'shortlist-board' ? BoardNode : undefined);
}
