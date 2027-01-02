/** What the server sends a page, as PaperTrailApp.Desk.cs writes it. */

/** One figure of a receipt: the text in force, what was read when a person changed it, and where it is on the picture. */
export type Figure = { t: string; r: string | null; b: number[] | null };

/** `choices`: for a figure that can be read in two ways, the readings to choose between, each with the correction that says it. */
export type Finding = { key: string; rule: string; computed: string; printed: string; says: string; choices: { label: string; value: string }[] };

export type Breach = { rule: string; says: string; key: string | null };

export type OpenReceipt = {
  id: string;
  phase: 'reading' | 'read' | 'failed' | 'not';
  /** 'hidden' is a picture that was read and not kept, because a card number on it could not be covered. */
  kind: 'picture' | 'pdf' | 'sample' | 'hidden';
  hasBar: boolean;
  seconds: number;
  merchant: string;
  vatNumber: string;
  lines: { text: string; isAlcohol: boolean }[] | null;
  vatRows: number;
  figures: Record<string, Figure>;
  findings: Finding[] | null;
  breaches: Breach[] | null;
  /** Which sums the code could do: 'lines', 'sum', 'vat', 'total'. Empty when the receipt gave nothing to add up. */
  ran: string[];
  inEuros: string;
};

/** `fixes`: the figures the sender corrected, each with what was read. `isBare`: nothing on the receipt could be added up. */
export type Row = {
  id: string;
  date: string;
  merchant: string;
  category: string;
  currency: string;
  net: string;
  vat: string;
  total: string;
  inEuros: string;
  notes: string[];
  fixes: { name: string; read: string; now: string }[];
  isBare: boolean;
};

export type Summary = {
  rows: Row[];
  byCategory: { category: string; count: number; inEuros: string }[];
  /** `base` is empty when no receipt prints one; `withoutBase` counts the VAT rows whose base is not in it. */
  byRate: { rate: string; base: string; withoutBase: number; vat: string }[];
  /** The VAT of rows whose rate could not be read, or empty. */
  vatWithoutRate: string;
  total: string;
  unconverted: number;
  flags: number;
  rateDay: string;
  rates: { currency: string; perEuro: string }[];
};

export type ReportState = 'draft' | 'sent' | 'approved' | 'returned' | 'changed';

export type State = {
  tab: 'receipts' | 'report';
  reports: { id: string; name: string; count: number; flags: number; state: ReportState }[];
  report: { id: string; name: string; isSample: boolean; state: ReportState; decision: string; note: string; hasLink: boolean; whyNotSend: string };
  receipts: { id: string; phase: string; kind: string; thumb: string; merchant: string; total: string; currency: string; flags: number; isBare: boolean }[];
  open: OpenReceipt | null;
  summary: Summary;
  csv: string;
  limits: { receipts: number; reports: number; pdfMb: number; pdfPages: number; daily: number; days: number };
  rules: number;
  categories: string[];
  currencies: string[];
  isUnread: boolean;
  isUnsaved: boolean;
};

/** `seen`: the fingerprint of the report as it was sent, which goes back with a decision. */
export type Sent = { report: string; decision: string; note: string; seen: string; isMine: boolean };

export type SentReport = { name: string; sent: string; summary: Summary };

function parse<T>(json: unknown): T | null {
  if (typeof json !== 'string' || json.length === 0) return null;
  try {
    return JSON.parse(json) as T;
  } catch {
    // A page that cannot read what it was sent shows nothing rather than half of it
    return null;
  }
}

export const readState = (json: unknown) => parse<State>(json);
export const readSent = (json: unknown) => parse<Sent>(json);
export const readSentReport = (json: unknown) => parse<SentReport>(json);

/** A mark on the picture: one figure, and everything the code has to say about it. */
export type Mark = { key: string; label: string; says: string[] };

const RULE_WORDS: Record<string, string> = { limit: 'over limit', old: 'too old', alcohol: 'alcohol', weekend: 'weekend', 'vat-number': 'no VAT no.', duplicate: 'duplicate' };

/** The marks of a receipt, one for each figure, with what the code computed as the label. */
export function marksOf(open: OpenReceipt): Mark[] {
  const marks = new Map<string, Mark>();
  const add = (key: string, label: string, says: string) => {
    const mark = marks.get(key) ?? { key, label: '', says: [] };
    mark.label = mark.label ? mark.label : label;
    mark.says.push(says);
    marks.set(key, mark);
  };
  for (const finding of open.findings ?? []) add(finding.key, finding.computed ? `code ${finding.computed}` : finding.rule === 'unsure' ? 'which?' : 'unread', finding.says);
  for (const breach of open.breaches ?? []) if (breach.key) add(breach.key, RULE_WORDS[breach.rule] ?? breach.rule, breach.says);
  return [...marks.values()];
}
