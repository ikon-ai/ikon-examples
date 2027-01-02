import { type ReactNode } from 'react';
import type { Mark, OpenReceipt } from './types';

/** How each sample receipt is printed. Invented shops: no real brand, address or person. */
const PAPERS: { kind: 'till' | 'invoice'; tilt: number; lines: string[]; foot: string; glyph: string }[] = [
  { kind: 'invoice', tilt: -0.6, lines: ['Kestrel Air Oy', 'Booking KX4T9M', 'E-ticket receipt'], foot: 'Fare rules: non-refundable. International carriage, VAT 0 %.', glyph: 'M4 15l16-6l-5 9l-3-4z' },
  { kind: 'invoice', tilt: 0.5, lines: ['Hotell Stenbron AB', 'Kajgatan 4, Gothenburg', 'Invoice 20418 · Room 312'], foot: 'Arrival Monday, departure Wednesday. Thank you for staying.', glyph: 'M4 19V8l8-4l8 4v11M9 19v-5h6v5' },
  { kind: 'till', tilt: -1.4, lines: ['ÖSTRA KÖK', 'Hamngatan 12', 'Table 7 · 2 guests'], foot: 'Tack och välkommen åter', glyph: 'M7 4v7a2 2 0 0 0 4 0V4M9 11v9M16 4c-2 2-2 6 0 8v8' },
  { kind: 'till', tilt: 1.2, lines: ['BRYGGA KAFFE', 'Stora Torget 3', 'Till 2 · Served by 04'], foot: 'Ha en fin dag', glyph: 'M5 9h11v5a5 5 0 0 1-10 0zM16 10h2a2 2 0 0 1 0 4h-2M8 5v1M12 4v2' },
  { kind: 'till', tilt: -0.9, lines: ['TAXI VÄSTKUST', 'Car 218', 'Meter receipt'], foot: 'Tack för resan', glyph: 'M5 16l1.5-5h11L19 16M4 16h16v3H4zM9 8h6' },
  { kind: 'till', tilt: 0.8, lines: ['TAXI VÄSTKUST', 'Car 218', 'Meter receipt · copy'], foot: 'Tack för resan', glyph: 'M5 16l1.5-5h11L19 16M4 16h16v3H4zM9 8h6' },
];

const paperOf = (id: string) => PAPERS[(Number(id.split('-')[1] ?? 1) - 1) % PAPERS.length] ?? PAPERS[0];

type Marked = { marks: Map<string, Mark>; active: string | null; onPick: (key: string) => void };

/** A figure printed on a drawn receipt. When the code marked it, the highlighter goes over it and the computed number stands beside it. */
function Printed({ k, children, marked }: { k: string; children: ReactNode; marked: Marked }) {
  const mark = marked.marks.get(k);
  if (!mark) return <span>{children}</span>;
  return (
    <button type="button" className={`pt-hit${marked.active === k ? ' is-active' : ''}`} onClick={() => marked.onPick(k)} aria-label={mark.says.join(' ')}>
      {children}
      <span className="pt-tag">{mark.label}</span>
    </button>
  );
}

/** A sample receipt, drawn from the same figures the checks read. */
function DrawnReceipt({ open, marked }: { open: OpenReceipt; marked: Marked }) {
  const paper = paperOf(open.id);
  const figure = (key: string) => open.figures[key]?.t ?? '';
  const currency = figure('currency');
  const lines = (open.lines ?? []).map((line, i) => ({ ...line, i, id: `line:${i}` }));
  const rows = Array.from({ length: open.vatRows }, (_, i) => ({ i, id: `vat:${i}` }));

  return (
    <div className={`pt-paper pt-paper-${paper.kind}`} style={{ transform: `rotate(${paper.tilt}deg)` }}>
      <div className="pt-paper-head">
        <svg viewBox="0 0 24 24" className="pt-paper-glyph" aria-hidden="true">
          <path d={paper.glyph} fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" />
        </svg>
        <div>
          <strong>{paper.lines[0]}</strong>
          <span>{paper.lines[1]}</span>
          <span>VAT no. {open.vatNumber}</span>
        </div>
      </div>
      <div className="pt-paper-meta">
        <span>{paper.lines[2]}</span>
        <Printed k="date" marked={marked}>
          {figure('date')}
        </Printed>
      </div>
      <div className="pt-paper-rule" />
      {lines.map(({ i, id, ...line }) => (
        <div className="pt-paper-line" key={id}>
          <span className="pt-paper-what">{line.text}</span>
          <span className="pt-paper-how">
            {figure(`line:${i}:qty`)} × {figure(`line:${i}:unit`)}
          </span>
          <Printed k={`line:${i}:amount`} marked={marked}>
            {figure(`line:${i}:amount`)}
          </Printed>
        </div>
      ))}
      <div className="pt-paper-rule" />
      {figure('subtotal') && (
        <div className="pt-paper-sum">
          <span>Subtotal</span>
          <Printed k="subtotal" marked={marked}>
            {figure('subtotal')}
          </Printed>
        </div>
      )}
      {rows.map(({ i, id }) => (
        <div className="pt-paper-sum pt-paper-vat" key={id}>
          <span>
            VAT {figure(`vat:${i}:rate`)} % of{' '}
            <Printed k={`vat:${i}:base`} marked={marked}>
              {figure(`vat:${i}:base`)}
            </Printed>
          </span>
          <Printed k={`vat:${i}:amount`} marked={marked}>
            {figure(`vat:${i}:amount`)}
          </Printed>
        </div>
      ))}
      <div className="pt-paper-total">
        <span>TOTAL {currency}</span>
        <Printed k="total" marked={marked}>
          {figure('total')}
        </Printed>
      </div>
      <div className="pt-paper-rule" />
      <div className="pt-paper-foot">{paper.foot}</div>
      <div className="pt-paper-bars" aria-hidden="true" />
    </div>
  );
}

/** A photographed receipt with the marks at the places a model gave for its figures. */
function PhotoReceipt({ open, picture, marked }: { open: OpenReceipt; picture: string; marked: Marked }) {
  const placed = [...marked.marks.values()].filter((mark) => open.figures[mark.key]?.b);
  return (
    <div className="pt-photo" data-ikon-private="">
      <img src={picture} alt={`Receipt from ${open.merchant || 'a seller'}`} draggable={false} />
      {placed.map((mark) => {
        const [x, y, w, h] = open.figures[mark.key].b!;
        return (
          <button
            type="button"
            key={mark.key}
            className={`pt-box${marked.active === mark.key ? ' is-active' : ''}${x + w / 2 < 0.5 ? ' is-left' : ''}`}
            style={{ left: `${x * 100}%`, top: `${y * 100}%`, width: `${w * 100}%`, height: `${h * 100}%` }}
            onClick={() => marked.onPick(mark.key)}
            aria-label={mark.says.join(' ')}
          >
            <span className="pt-tag">{mark.label}</span>
          </button>
        );
      })}
    </div>
  );
}

export function ReceiptPicture({ open, picture, marks, active, onPick }: { open: OpenReceipt; picture: string; marks: Mark[]; active: string | null; onPick: (key: string) => void }) {
  const marked: Marked = { marks: new Map(marks.map((mark) => [mark.key, mark])), active, onPick };

  if (open.kind === 'sample') return <DrawnReceipt open={open} marked={marked} />;

  if (open.kind === 'pdf') {
    return (
      <div className="pt-nopicture">
        <strong>PDF</strong>
        <span>A PDF is read but not shown or saved. Its marks are in the list.</span>
      </div>
    );
  }

  if (open.kind === 'hidden') {
    return (
      <div className="pt-nopicture">
        <strong>No picture</strong>
        <span>The AI saw or copied a card number on this receipt, and the app could not tell where to cover it. So the picture was not kept. The figures and their marks are in the list.</span>
      </div>
    );
  }

  if (!picture) {
    return (
      <div className="pt-nopicture">
        {open.phase !== 'not' && <span className="pt-spin" aria-hidden="true" />}
        <span>{open.phase === 'not' ? 'This picture was not kept.' : 'Picture'}</span>
      </div>
    );
  }

  return <PhotoReceipt open={open} picture={picture} marked={marked} />;
}

/** A receipt in the strip: its small picture, or a slip of paper for a sample or a PDF. */
export function MiniPaper({ thumb, kind, index }: { thumb: string; kind: string; index: number }) {
  if (thumb) return <img className="pt-mini" src={thumb} alt="" draggable={false} data-ikon-private="" />;
  const tall = kind === 'sample' && PAPERS[index % PAPERS.length].kind === 'invoice';
  return (
    <svg className="pt-mini" viewBox="0 0 40 52" aria-hidden="true">
      <rect x={tall ? 3 : 8} y="3" width={tall ? 34 : 24} height="46" rx="1.5" fill="#fff" stroke="#d3ccbf" />
      {[11, 16, 21, 26, 31].map((y, i) => (
        <path key={y} d={`M${tall ? 7 : 11} ${y}h${tall ? 26 - (i % 2) * 8 : 18 - (i % 2) * 6}`} stroke={i === 0 ? '#1a1916' : '#b9b2a4'} strokeWidth="1.6" strokeLinecap="round" />
      ))}
      <path d={`M${tall ? 21 : 19} 41h${tall ? 12 : 10}`} stroke="#1a1916" strokeWidth="2.2" strokeLinecap="round" />
      {kind === 'pdf' && (
        <text x="20" y="48" textAnchor="middle" fontSize="6" fontWeight="700" fill="#6b665c">
          PDF
        </text>
      )}
    </svg>
  );
}
