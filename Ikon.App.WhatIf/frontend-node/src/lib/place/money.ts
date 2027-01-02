/** A currency, as Money.cs has it. */
export interface Currency {
  symbol: string;
  digits: number;
  isBefore: boolean;
}

export const readMoney = (json: string) => JSON.parse(json || '{"symbol":"","digits":2,"isBefore":true}') as Currency;

/** An amount without cents. */
export function amount(small: number, c: Currency): string {
  const number = Math.round(Math.abs(small) / 10 ** c.digits).toLocaleString('en-US');
  const space = c.symbol.length > 2 || !c.isBefore ? '\u00a0' : '';
  return `${small < 0 && number !== '0' ? '−' : ''}${c.isBefore ? `${c.symbol}${space}${number}` : `${number}${space}${c.symbol}`}`;
}
