/** What the server's Formula.cs sends: a sum in postfix order. */
export type Tokens = string[];
export type Numbers = Record<string, number>;

const ONE: Record<string, (x: number) => number> = {
  neg: (x) => -x,
  sin: Math.sin,
  cos: Math.cos,
  tan: Math.tan,
  asin: Math.asin,
  acos: Math.acos,
  atan: Math.atan,
  sqrt: Math.sqrt,
  abs: Math.abs,
  exp: Math.exp,
  ln: Math.log,
  log10: Math.log10,
  floor: Math.floor,
  ceil: Math.ceil,
  round: (x) => Math.floor(x + 0.5),
  sign: Math.sign,
  deg: (x) => (x * 180) / Math.PI,
  rad: (x) => (x * Math.PI) / 180,
};

const TWO: Record<string, (a: number, b: number) => number> = {
  '+': (a, b) => a + b,
  '-': (a, b) => a - b,
  '*': (a, b) => a * b,
  '/': (a, b) => a / b,
  '%': (a, b) => a % b,
  '^': (a, b) => a ** b,
  '==': (a, b) => Number(a === b),
  '<': (a, b) => Number(a < b),
  '>': (a, b) => Number(a > b),
  '<=': (a, b) => Number(a <= b),
  '>=': (a, b) => Number(a >= b),
  atan2: Math.atan2,
  min: Math.min,
  max: Math.max,
  hypot: Math.hypot,
  mod: (a, b) => a - b * Math.floor(a / b),
};

const stack: number[] = [];

/** Works out a sum. The functions are those of Formula.cs. */
export function value(tokens: Tokens, names: Numbers): number {
  stack.length = 0;
  for (const token of tokens) {
    const first = token.charCodeAt(0);
    if ((first >= 48 && first <= 57) || first === 46) stack.push(Number(token));
    else if (Object.hasOwn(ONE, token)) stack.push(ONE[token](stack.pop()!));
    else if (Object.hasOwn(TWO, token)) {
      const b = stack.pop()!;
      stack.push(TWO[token](stack.pop()!, b));
    } else if (token === '?') {
      const [test, yes, no] = stack.splice(-3);
      stack.push(test ? yes : no);
    } else if (token === 'clamp') {
      const [x, low, high] = stack.splice(-3);
      stack.push(Math.min(high, Math.max(low, x)));
    } else stack.push(names[token] ?? (token === 'pi' ? Math.PI : token === 'e' ? Math.E : NaN));
  }
  return stack[0];
}
