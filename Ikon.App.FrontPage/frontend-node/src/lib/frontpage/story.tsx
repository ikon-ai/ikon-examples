import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { ChartView } from './charts';
import { type Fact, type Line, type Rows, type Story, type Term } from './types';
import './frontpage.css';

interface Ask {
  story: string;
  version: number;
  fact: string;
  term: number;
}

interface ArticleProps {
  story: Story;
  id: string;
  version: number;
  hasRows: boolean;
  rows: Rows | null;
  onRows: (ask: Ask) => void;
}

const OPS: Record<string, string> = { sum: 'Sum', mean: 'Average', median: 'Middle value', count: 'Count', max: 'Highest', min: 'Lowest' };

function exact(fact: Fact): string {
  const shown = fact.shape === 'percent' ? fact.value * 100 : fact.value;
  const text = Math.abs(shown).toLocaleString('en-US', { maximumFractionDigits: fact.shape === 'link' ? 4 : 2 });
  return `${shown < 0 ? '−' : ''}${text}${fact.shape === 'percent' ? '%' : ''}`;
}

// A number of a working with up to four decimals, so that the working can be done again by hand
function full(value: number): string {
  return `${value < 0 ? '−' : ''}${Math.abs(value).toLocaleString('en-US', { maximumFractionDigits: 4 })}`;
}

function formula(fact: Fact): string {
  const [a, b] = fact.working.terms.map((term) => full(term.value));
  switch (fact.working.op) {
    case 'minus':
      return `${a} − ${b} = ${exact(fact)}`;
    case 'change':
      // A change is a share of the size of where it began: from −100 to 50 is up 150%, not down
      return `(${a} − ${b}) ÷ ${fact.working.terms[1].value < 0 ? `|${b}|` : b} = ${exact(fact)}`;
    case 'share':
    case 'times':
      return `${a} ÷ ${b} = ${exact(fact)}`;
    case 'link':
      return `Pearson's r of the two columns, row by row = ${exact(fact)}`;
    default:
      return '';
  }
}

function taken(term: Term, count: number): string {
  const op = OPS[term.from.op] ?? term.from.op;
  const rows = `${count.toLocaleString('en-US')} ${count === 1 ? 'row' : 'rows'}`;
  if (term.from.across === 'median') return `The middle one of the groups in these ${rows}, each group's ${op.toLowerCase()} taken first`;
  return term.from.op === 'count' ? `Count of these rows` : `${op} of these ${rows}`;
}

// Why sentences were left out, each reason once with how often it applied
function leftOut(reasons: string[]): string[] {
  const counts = new Map<string, number>();
  for (const reason of reasons) counts.set(reason, (counts.get(reason) ?? 0) + 1);
  return [...counts.entries()].map(([reason, count]) => (count > 1 ? `${reason} (${count} sentences)` : reason));
}

function Words({ line, numbers, onOpen }: { line: Line; numbers: Map<string, number>; onOpen: (fact: string) => void }) {
  // A piece is known by where it begins in the sentence
  let at = 0;
  const placed = line.pieces.map((piece) => {
    const place = at;
    at += piece.text.length + 1;
    return { piece, place };
  });

  return (
    <>
      {placed.map(({ piece, place }) =>
        piece.fact ? (
          <button key={place} type="button" className="fp-chip" data-n={numbers.get(piece.fact)} aria-label={`${piece.text}: show how this figure was worked out`} onClick={() => onOpen(piece.fact!)}>
            {piece.text}
          </button>
        ) : (
          <span key={place}>{piece.text}</span>
        ),
      )}
    </>
  );
}

function Slip({ fact, id, version, hasRows, rows, onRows, onClose }: { fact: Fact; id: string; version: number; hasRows: boolean; rows: Rows | null; onRows: (ask: Ask) => void; onClose: () => void }) {
  const [asked, setAsked] = useState<number | null>(null);
  const mine = rows && asked !== null && rows.story === id && rows.version === version && rows.fact === fact.key && rows.term === asked ? rows : null;
  const terms = fact.working.terms;
  const isLink = fact.working.op === 'link';

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => event.key === 'Escape' && onClose();
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  // Over the whole page, the masthead too
  return createPortal(
    <div className="fp fp-slip-back" onClick={onClose}>
      <div className="fp-slip" role="dialog" aria-label={`How ${fact.text} was worked out`} onClick={(event) => event.stopPropagation()}>
        <div className="fp-slip-top">
          <span className="fp-label">Check this figure</span>
          <button type="button" className="fp-quiet" onClick={onClose}>
            Close
          </button>
        </div>
        <div className="fp-slip-figure">{fact.text}</div>
        <div className="fp-slip-name">{fact.name}</div>
        {formula(fact) && <div className="fp-slip-formula">{formula(fact)}</div>}
        <ul className="fp-slip-terms">
          {terms.map((term, i) => (
            <li key={term.name}>
              <div className="fp-slip-term">
                <span>{term.name}</span>
                {!isLink && <b>{full(term.value)}</b>}
              </div>
              {hasRows && asked !== i && (
                <button type="button" className="fp-quiet" onClick={() => (setAsked(i), onRows({ story: id, version, fact: fact.key, term: i }))}>
                  {isLink ? 'Show the rows' : 'Show the rows it came from'}
                </button>
              )}
              {asked === i && !mine && <div className="fp-slip-note">Fetching the rows</div>}
              {asked === i && mine?.problem && <div className="fp-slip-note">{mine.problem}</div>}
              {asked === i && mine?.rows && (
                <div className="fp-slip-rows">
                  <table>
                    <thead>
                      <tr>
                        <th>Row</th>
                        {mine.heads!.map((head, n) => (
                          <th key={head} data-number={mine.numbers![n] || undefined}>
                            {head}
                          </th>
                        ))}
                      </tr>
                    </thead>
                    <tbody>
                      {mine.rows.map((row) => (
                        <tr key={row[0]}>
                          {row.map((cell, n) => (
                            <td key={n === 0 ? 'Row' : mine.heads![n - 1]} data-number={n === 0 || mine.numbers![n - 1] || undefined}>
                              {cell}
                            </td>
                          ))}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                  {mine.more! > 0 && <div className="fp-slip-note">{`The first ${mine.rows.length} of ${mine.count!.toLocaleString('en-US')} rows are shown. The figure below is taken from all of them.`}</div>}
                  <div className="fp-slip-again" data-ok={mine.matches || undefined}>
                    <span>{isLink ? 'Rows with both numbers' : taken(term, mine.count!)}</span>
                    <b>{mine.again}</b>
                    {!isLink && <i>{mine.matches ? 'Matches the story' : 'Does not match the story'}</i>}
                  </div>
                </div>
              )}
            </li>
          ))}
        </ul>
        {!hasRows && <div className="fp-slip-note">The rows behind this figure stay with whoever made the story. Where a group or a date has one row, the figure is that row’s number.</div>}
      </div>
    </div>,
    document.body,
  );
}

function Article({ story, id, version, hasRows, rows, onRows }: ArticleProps) {
  const rootRef = useRef<HTMLElement>(null);
  const [active, setActive] = useState('');
  const [drawn, setDrawn] = useState<ReadonlySet<number>>(() => new Set());
  const [open, setOpen] = useState<string | null>(null);
  const facts = useMemo(() => new Map(story.facts.map((fact) => [fact.key, fact])), [story]);

  // Figures are numbered in the order they are first printed, for the list of workings under the story
  const numbers = useMemo(() => {
    const found = new Map<string, number>();
    for (const line of [story.headline, story.standfirst, ...story.parts.flatMap((part) => part.lines)]) {
      for (const piece of line.pieces) {
        if (piece.fact && !found.has(piece.fact)) found.set(piece.fact, found.size + 1);
      }
    }
    return found;
  }, [story]);

  useEffect(() => {
    const root = rootRef.current;
    if (!root) return;

    // The sentence nearest the reading line is the one being read. On a narrow page the chart is pinned above, so the line sits lower
    const measure = () => {
      const line = window.innerHeight * (window.innerWidth < 900 ? 0.74 : 0.5);
      let nearest = '';
      let distance = Infinity;
      root.querySelectorAll<HTMLElement>('[data-step]').forEach((step) => {
        const box = step.getBoundingClientRect();
        const away = Math.abs((box.top + box.bottom) / 2 - line);
        if (away < distance) {
          distance = away;
          nearest = step.dataset.step!;
        }
      });
      setActive((before) => (before === nearest ? before : nearest));

      root.querySelectorAll<HTMLElement>('[data-figure]').forEach((figure) => {
        const box = figure.getBoundingClientRect();
        const part = Number(figure.dataset.figure);
        if (box.top < window.innerHeight * 0.9 && box.bottom > 0) setDrawn((before) => (before.has(part) ? before : new Set(before).add(part)));
      });
    };

    // On paper no sentence is the one being read, so no chart is lit for one, and every chart is drawn
    const toPaper = () => {
      setActive('');
      setDrawn(new Set(story.parts.keys()));
    };

    document.addEventListener('scroll', measure, { capture: true, passive: true });
    window.addEventListener('resize', measure);
    window.addEventListener('beforeprint', toPaper);
    window.addEventListener('afterprint', measure);
    const first = window.setTimeout(measure, 60);
    return () => {
      document.removeEventListener('scroll', measure, { capture: true });
      window.removeEventListener('resize', measure);
      window.removeEventListener('beforeprint', toPaper);
      window.removeEventListener('afterprint', measure);
      window.clearTimeout(first);
    };
  }, [story]);

  const fact = open ? facts.get(open) : undefined;
  const notPrinted = leftOut(story.leftOut);

  return (
    <article className="fp fp-story" ref={rootRef}>
      <header className="fp-top">
        <div className="fp-label">{`Data story · ${story.rows.toLocaleString('en-US')} rows · ${story.columns} columns`}</div>
        <h1 className="fp-headline">
          <Words line={story.headline} numbers={numbers} onOpen={setOpen} />
        </h1>
        <p className="fp-standfirst">
          <Words line={story.standfirst} numbers={numbers} onOpen={setOpen} />
        </p>
        <div className="fp-byline">
          <span>{story.isDeskOnly ? 'Figures by arithmetic. Words from fixed sentence patterns, not from an AI' : 'Figures by arithmetic. Words by AI, printed only where the figures bear them out'}</span>
          <span className="fp-byline-tools">
            <span className="fp-hint">Press any underlined figure to check it</span>
            <button type="button" className="fp-quiet" onClick={() => window.print()}>
              Print
            </button>
          </span>
        </div>
      </header>

      {story.parts.map((part, p) => {
        const reading = active.startsWith(`${p}-`) ? Number(active.split('-')[1]) : -1;
        const marks = reading > 0 ? part.lines[reading - 1].marks : [];
        return (
          <section className="fp-part" key={part.finding}>
            <div className="fp-figure" data-figure={p}>
              <ChartView chart={part.chart} marks={marks} drawn={drawn.has(p)} />
            </div>
            <div className="fp-steps">
              <h2 className="fp-step fp-heading" data-step={`${p}-0`} data-on={reading === 0 || undefined}>
                <span className="fp-number">{String(p + 1).padStart(2, '0')}</span>
                {part.heading}
              </h2>
              {part.lines.map((line, s) => (
                <p className="fp-step" key={line.pieces.map((piece) => piece.text).join('')} data-step={`${p}-${s + 1}`} data-on={reading === s + 1 || undefined}>
                  <Words line={line} numbers={numbers} onOpen={setOpen} />
                </p>
              ))}
            </div>
          </section>
        );
      })}

      <section className="fp-limits">
        <h2 className="fp-limits-head">What the data cannot tell you</h2>
        <ol>
          {story.limits.map((limit) => (
            <li key={limit}>{limit}</li>
          ))}
        </ol>
      </section>

      <section className="fp-working">
        <h2 className="fp-label">How each figure was worked out</h2>
        <ol>
          {[...numbers.keys()].map((key) => {
            const one = facts.get(key);
            return one ? (
              <li key={key}>
                <b>{one.text}</b> {one.name}
                {formula(one) ? `: ${formula(one)}` : ''}
              </li>
            ) : null;
          })}
        </ol>
        {notPrinted.length > 0 && (
          <div className="fp-left">
            <span className="fp-label">{`${story.leftOut.length} of the AI’s sentences ${story.leftOut.length === 1 ? 'was' : 'were'} not printed`}</span>
            <ul>
              {notPrinted.map((reason) => (
                <li key={reason}>{reason}</li>
              ))}
            </ul>
          </div>
        )}
      </section>

      {fact && <Slip key={fact.key} fact={fact} id={id} version={version} hasRows={hasRows} rows={rows} onRows={onRows} onClose={() => setOpen(null)} />}
    </article>
  );
}

const StoryNode = memo(function StoryNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const json = node?.props['story'] as string | undefined;
  const rowsJson = node?.props['rows'] as string | undefined;
  const story = useMemo(() => (json ? (JSON.parse(json) as Story) : null), [json]);
  const rows = useMemo(() => (rowsJson ? (JSON.parse(rowsJson) as Rows) : null), [rowsJson]);
  if (!node || !story) return null;

  const rowsId = node.props['rowsId'] as string | null | undefined;
  return (
    <Article
      story={story}
      id={node.props['id'] as string}
      version={node.props['version'] as number}
      hasRows={node.props['hasRows'] === true}
      rows={rows}
      onRows={(ask) => rowsId && void context.dispatchAction?.(rowsId, ask)}
    />
  );
});

export function createStoryResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'frontpage-story' ? StoryNode : undefined);
}
