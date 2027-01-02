import { type Numbers, type Tokens, value } from './formula';

export interface Knob {
  name: string;
  label: string;
  min: number;
  max: number;
  step: number;
  value: number;
  unit: string;
  isFixed: boolean;
}

export interface Item {
  kind: string;
  name: string;
  text: string;
  color: string;
  isFilled: boolean;
  isDashed: boolean;
  numbers: Record<string, Tokens>;
}

/** What is on the board, as the server's Scene.cs describes it. */
export interface Scene {
  block: string;
  title: string;
  parts: string[];
  options: Record<string, string>;
  events: { at: number; text: string }[];
  knobs: Knob[];
  outputs: { name: string; tokens: Tokens }[];
  curves: Record<string, Tokens>;
  items: Item[];
}

/** The knobs' numbers and everything that is worked out from them. */
export function work(scene: Scene, knobs: Numbers, t: number): Numbers {
  const all: Numbers = { ...knobs, t };
  for (const { name, tokens } of scene.outputs) all[name] = value(tokens, all);
  return all;
}

export const start = (scene: Scene): Numbers => Object.fromEntries(scene.knobs.map((k) => [k.name, k.value]));

export const snap = (knob: Knob, x: number) => {
  const inside = Math.min(knob.max, Math.max(knob.min, x));
  return Math.min(knob.max, Math.max(knob.min, Number((knob.min + Math.round((inside - knob.min) / knob.step) * knob.step).toFixed(6))));
};

/** A number with no more figures than somebody would say aloud. */
export function figure(x: number): string {
  const size = Math.abs(x);
  const text = size >= 100 ? x.toFixed(0) : size >= 10 ? x.toFixed(1) : x.toFixed(2);
  return (text.includes('.') ? text.replace(/\.?0+$/, '') : text).replace(/^-0$/, '0').replace('-', '\u2212');
}
