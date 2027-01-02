/** The colours of the little world. The numbers in Look.cs choose among AWNINGS and WALLS. */
export const AWNINGS = ['#E4512A', '#2C6FB3', '#F2B233', '#2F8F6B', '#D9577E', '#6A58B8', '#1F8F98', '#8A4B32'];
export const WALLS = ['#FBF3E2', '#FFFFFF', '#F6D9C2', '#CFE3EA', '#F3E2A6', '#E7C9CE', '#D8DEC6', '#C9B49A'];

export const COATS = ['#E4512A', '#2C6FB3', '#F2B233', '#2F8F6B', '#D9577E', '#6A58B8', '#1F8F98', '#F4EDE0', '#3C4A63', '#A9C96B', '#E98B5A', '#7FB6D9', '#B2455B', '#EADCB8'];
export const TROUSERS = ['#3C4A63', '#5B4A42', '#7A8794', '#2F3A3F', '#B79B77', '#4F6B8A'];
export const SKINS = ['#F6D2B4', '#EBB98F', '#D69A6C', '#B0764A', '#83532F', '#5E3A22'];
export const HAIRS = ['#2B1D16', '#4B2F1F', '#7B4B27', '#B98343', '#E3C27A', '#9B9088', '#8C3B20', '#1C1A22'];

/** Each person's hand on the page. */
export const HANDS = ['#2C6FB3', '#D9577E', '#2F8F6B', '#6A58B8', '#8A4B32', '#1F8F98'];

/** The colours of the two versions: the business as it is, and the one with the change. */
export const SIDES = ['#2A1E1B', '#C23C0B'];

export const PAGE = '#DDE8C4';

/** The plate that a business stands on. */
export const PLATE = { radius: 10, thick: 0.55 };

export const TAU = Math.PI * 2;
export const clamp = (v: number, low = 0, high = 1) => Math.min(high, Math.max(low, v));
export const mix = (a: number, b: number, t: number) => a + (b - a) * t;
export const smooth = (a: number, b: number, v: number) => {
  const t = clamp((v - a) / (b - a));
  return t * t * (3 - 2 * t);
};

/** Numbers that are the same every time, for things that stand somewhere. */
export function randomFrom(seed: number) {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export type Premises = 'Kiosk' | 'Stall' | 'Truck' | 'Shop' | 'Salon' | 'Studio' | 'Hall' | 'Boat' | 'Outdoors' | 'Workshop' | 'Camp' | 'Cabins' | 'House' | 'Lighthouse';
export type Ground = 'Street' | 'Beach' | 'Park' | 'Forest' | 'Harbour' | 'Square' | 'Island' | 'Mountain' | 'Water';
export type Goods = 'IceCream' | 'Coffee' | 'Food' | 'Bread' | 'Flowers' | 'Bag' | 'Parcel' | 'Bicycle' | 'Haircut' | 'Mat' | 'Suitcase' | 'Drink' | 'Papers';

/** Whoever makes something to eat wears a cap, and has it on the counter. */
export const isEdible = (goods: Goods) => ['IceCream', 'Coffee', 'Food', 'Bread', 'Drink'].includes(goods);

/** What a business looks like, as Look.cs has it. */
export interface Look {
  name: string;
  mode: 'Counter' | 'Classes' | 'Stays' | 'Orders';
  premises: Premises;
  ground: Ground;
  goods: Goods;
  awning: number;
  wall: number;
}
