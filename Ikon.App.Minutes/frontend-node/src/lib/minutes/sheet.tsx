import { Fragment, memo, useEffect, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

/** A gap, or one that is still being written. The server finds them in the same way (Calls/Gaps.cs). */
const GAP = /\[([^[\]\n]{1,80})(?:\]|$)/g;

/** How soon the letters on the screen catch up with the ones that have come. */
const CATCH_UP_MS = 260;

const isStill = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/** The part of the text that is new, when a finished text is changed. */
function changed(before: string, after: string): [number, number] {
  let from = 0;
  while (from < before.length && from < after.length && before[from] === after[from]) from++;
  let end = 0;
  while (end < before.length - from && end < after.length - from && before[before.length - 1 - end] === after[after.length - 1 - end]) end++;
  // Whole words only
  while (from > 0 && /\S/.test(after[from - 1])) from--;
  let to = after.length - end;
  while (to < after.length && /\S/.test(after[to])) to++;
  return [from, to];
}

/** An amount, a date or a time: its place in the list, its row and column, where it starts and ends, and 1 when it has to be checked. */
type Said = [index: number, row: number, column: number, start: number, end: number, isDoubtful: number];

interface TextProps {
  text: string;
  firstGap: number;
  mark?: [number, number];
  said?: Said[];
  onGap?: (index: number) => void;
  onSaid?: (index: number) => void;
}

/** The words of a text that hasn't been checked, as bars. The server sends no letters of it. */
function Shape({ text }: { text: string }) {
  return (
    <>
      {Array.from(text.matchAll(/\s+|\S+/g), (word) =>
        word[0].trim() === '' ? (
          word[0]
        ) : (
          <span key={word.index} className="minutes-shape">
            {word[0]}
          </span>
        ),
      )}
    </>
  );
}

/** The words with their gaps, which are buttons when somebody can fill them, and with their amounts, which show what was said. */
function Text({ text, firstGap, mark, said = [], onGap, onSaid }: TextProps) {
  const parts = [];
  let from = 0;
  let gap = firstGap;
  const withSaid = (start: number, end: number) => {
    const all = [];
    let at = start;
    for (const [index, , , a, b, isDoubtful] of said) {
      if (a < at || b > end) continue;
      const words = text.slice(a, b);
      all.push(plain(at, a));
      all.push(
        <button key={`said-${index}`} type="button" className="minutes-said" data-doubtful={isDoubtful === 1} aria-label={isDoubtful === 1 ? `${words}, check this` : `${words}, what was said`} onClick={() => onSaid?.(index)}>
          {plain(a, b)}
        </button>,
      );
      at = b;
    }
    all.push(plain(at, end));
    return all;
  };
  const plain = (start: number, end: number) => {
    if (mark === undefined || mark[1] <= start || mark[0] >= end) return text.slice(start, end);
    const [a, b] = [Math.max(start, mark[0]), Math.min(end, mark[1])];
    return (
      <Fragment key={start}>
        {text.slice(start, a)}
        <mark className="minutes-new">{text.slice(a, b)}</mark>
        {text.slice(b, end)}
      </Fragment>
    );
  };
  for (const match of text.matchAll(GAP)) {
    parts.push(...withSaid(from, match.index));
    const index = gap++;
    parts.push(
      onGap ? (
        <button key={`gap-${index}`} type="button" className="minutes-gap" onClick={() => onGap(index)}>
          {match[1]}
        </button>
      ) : (
        <span key={`gap-${index}`} className="minutes-gap">
          {match[1]}
        </span>
      ),
    );
    from = match.index + match[0].length;
  }
  parts.push(...withSaid(from, text.length));
  return <>{parts}</>;
}

const Words = memo(function Words({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const text = String(node?.props.text ?? '');
  const isGrowing = node?.props.isGrowing === true;
  const onGapId = node?.props.onGapId as string | undefined;
  const onMarkId = node?.props.onMarkId as string | undefined;
  const said = (node?.props.marks as Said[] | null | undefined) ?? undefined;
  const isVeiled = node?.props.isVeiled === true;
  const level = Number(node?.props.level ?? 0);
  const [shown, setShown] = useState(isGrowing ? 0 : text.length);
  const [mark, setMark] = useState<[number, number]>();
  const shownRef = useRef(shown);
  const lastRef = useRef(text);
  const wasGrowingRef = useRef(isGrowing);

  useEffect(() => {
    const before = lastRef.current;
    lastRef.current = text;
    const wasGrowing = wasGrowingRef.current;
    wasGrowingRef.current = isGrowing;
    const show = (count: number) => {
      shownRef.current = count;
      setShown(count);
    };

    // A finished text that is changed shows at once, with the new words marked
    if (!isGrowing && !wasGrowing) {
      show(text.length);
      if (before !== text && before !== '') setMark(changed(before, text));
      return;
    }

    if (isStill()) {
      show(text.length);
      return;
    }

    const from = Math.min(shownRef.current, text.length);
    const start = performance.now();
    let frame = requestAnimationFrame(function step(now) {
      const part = Math.min(1, (now - start) / CATCH_UP_MS);
      show(Math.round(from + (text.length - from) * part));
      if (part < 1) frame = requestAnimationFrame(step);
    });
    return () => cancelAnimationFrame(frame);
  }, [text, isGrowing]);

  const onGap = onGapId ? (index: number) => context.dispatchAction(onGapId, index) : undefined;
  const onSaid = onMarkId ? (index: number) => context.dispatchAction(onMarkId, index) : undefined;
  const heading = level > 0 ? { role: 'heading', 'aria-level': level } : {};
  return (
    <div className={`minutes-words ${className ?? ''}`} dir="auto" data-veiled={isVeiled} aria-hidden={isVeiled || undefined} {...heading}>
      {isVeiled ? (
        <Shape text={text.slice(0, shown)} />
      ) : (
        // As long as the mark that it replaces, because the server counts the letters
        <Text text={text.slice(0, shown).replace(/^- /gm, '•\u2002')} firstGap={Number(node?.props.firstGap ?? 0)} mark={mark} said={said} onGap={onGap} onSaid={onSaid} />
      )}
      {isGrowing && <i className="minutes-caret" />}
    </div>
  );
});

interface Cell {
  /** Its place, and in the body its words too, so that a cell with other words is a new cell and lights up. */
  key: string;
  text: string;
  firstGap: number;
  isNew: boolean;
  column: number;
}

/** The rows as cells, all of the same width, with the gaps counted from the left to the right and down. */
function cellsOf(rows: string[][], before: string[][], firstGap: number): { key: string; cells: Cell[] }[] {
  const width = Math.max(0, ...rows.map((row) => row.length));
  let gap = firstGap;
  return rows.map((row, r) => ({
    key: `row-${r}`,
    cells: Array.from({ length: width }, (_, c) => {
      const text = row[c] ?? '';
      const cell = { key: r === 0 ? `${c}` : `${c} ${text}`, text, column: c, firstGap: gap, isNew: !before[r] || (text !== '' && before[r][c] !== text) };
      gap += Array.from(text.matchAll(GAP)).length;
      return cell;
    }),
  }));
}

const NO_ROWS: string[][] = [];

const Rows = memo(function Rows({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const rows = (node?.props.rows as string[][] | undefined) ?? NO_ROWS;
  const onGapId = node?.props.onGapId as string | undefined;
  const onMarkId = node?.props.onMarkId as string | undefined;
  const said = (node?.props.marks as Said[] | null | undefined) ?? [];
  const isVeiled = node?.props.isVeiled === true;
  const beforeRef = useRef(rows);
  const [head, ...body] = cellsOf(rows, beforeRef.current, Number(node?.props.firstGap ?? 0));

  useEffect(() => {
    beforeRef.current = rows;
  }, [rows]);

  const onGap = onGapId ? (index: number) => context.dispatchAction(onGapId, index) : undefined;
  const onSaid = onMarkId ? (index: number) => context.dispatchAction(onMarkId, index) : undefined;
  const saidIn = (row: number, column: number) => said.filter((s) => s[1] === row && s[2] === column);
  return (
    <div className={`minutes-rows ${className ?? ''}`} data-veiled={isVeiled} aria-hidden={isVeiled || undefined}>
      {head && (
        <table dir="auto">
          <thead>
            <tr>
              {head.cells.map((cell) => (
                <th key={cell.key}>
                  {isVeiled ? <Shape text={cell.text} /> : <Text text={cell.text} firstGap={cell.firstGap} said={saidIn(0, cell.column)} onGap={onGap} onSaid={onSaid} />}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {body.map((row, r) => (
              <tr key={row.key}>
                {row.cells.map((cell) => (
                  <td key={cell.key} data-new={cell.isNew}>
                    {isVeiled ? <Shape text={cell.text} /> : <Text text={cell.text} firstGap={cell.firstGap} said={saidIn(r + 1, cell.column)} onGap={onGap} onSaid={onSaid} />}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
});

export function createSheetResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'minutes-words' ? Words : node.type === 'minutes-rows' ? Rows : undefined);
}
