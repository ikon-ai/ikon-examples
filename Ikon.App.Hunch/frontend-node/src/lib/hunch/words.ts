const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

// A date is easier to read as 3 Mar than as 2026-03-03. Anything else stays as it is
export function pretty(label: string, full = false): string {
  const match = /^(\d{4})-(\d{2})(?:-(\d{2}))?(?: \d{2}:\d{2})?$/.exec(label);
  const month = match && MONTHS[Number(match[2]) - 1];
  if (!match || !month) return label;
  if (match[3]) return `${Number(match[3])} ${month}${full ? ` ${match[1]}` : ''}`;
  return `${month} ${full ? match[1] : `’${match[1].slice(2)}`}`;
}

const compact = new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 });

export function short(value: number, unit: string): string {
  const text = compact.format(value).replace('K', 'k');
  return /^[£$€¥]$/.test(unit) ? unit + text : unit === '%' ? `${text}%` : text;
}

// Two to four round numbers from the lowest to the highest value
export function ticks(low: number, high: number): number[] {
  const span = high - low || Math.abs(high) || 1;
  const power = 10 ** Math.floor(Math.log10(span / 3));
  const step = [1, 2, 5, 10].map((n) => n * power).find((s) => span / s <= 4) ?? 10 * power;
  const list: number[] = [];
  for (let tick = Math.ceil(low / step) * step; tick <= high + step * 1e-6; tick += step) list.push(Number(tick.toPrecision(12)));
  return list;
}
