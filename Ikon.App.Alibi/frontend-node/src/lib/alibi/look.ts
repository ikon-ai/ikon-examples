/** A suspect's look as Look.cs writes it. */
export interface Look {
  body: 'Tall' | 'Round' | 'Small' | 'Sturdy';
  skin: 'Porcelain' | 'Peach' | 'Honey' | 'Bronze' | 'Umber' | 'Ebony';
  hair: 'None' | 'Short' | 'Curly' | 'Bun' | 'Long' | 'Bob' | 'Spiky' | 'Afro';
  hairColor: 'Black' | 'Brown' | 'Ginger' | 'Blond' | 'Grey' | 'White';
  hat: 'None' | 'Chef' | 'Straw' | 'Beret' | 'Captain' | 'Top' | 'Flowers' | 'Cap' | 'Headscarf';
  glasses: 'None' | 'Round' | 'Square' | 'Monocle';
  facialHair: 'None' | 'Moustache' | 'Beard';
  outfit: 'Apron' | 'Suit' | 'Dress' | 'Overalls' | 'Jumper' | 'Coat' | 'Uniform';
  cloth: Cloth;
  trim: Cloth;
}

export type Cloth = 'Poppy' | 'Teal' | 'Butter' | 'Pink' | 'Plum' | 'Leaf' | 'Sky' | 'Cream';

export const CLOTH: Record<Cloth, string> = {
  Poppy: '#d63f2c',
  Teal: '#1c6a6c',
  Butter: '#f0bd4a',
  Pink: '#eb979d',
  Plum: '#5f2b56',
  Leaf: '#6d9843',
  Sky: '#6ba5c2',
  Cream: '#f8ead3',
};

/** The skin, and the darker paper that noses and ears are cut from. */
export const SKIN: Record<Look['skin'], [string, string]> = {
  Porcelain: ['#f7d9c4', '#e9b59c'],
  Peach: ['#efbd98', '#d99470'],
  Honey: ['#d99e6a', '#bb7a47'],
  Bronze: ['#b57445', '#94572f'],
  Umber: ['#8a5231', '#6b3a20'],
  Ebony: ['#613823', '#472616'],
};

export const HAIR: Record<Look['hairColor'], string> = {
  Black: '#2b2029',
  Brown: '#5d3423',
  Ginger: '#c4581f',
  Blond: '#e2b04d',
  Grey: '#9a959c',
  White: '#f3eee6',
};

export const INK = '#2d1736';

/** Where the parts of a body are, in the 240 x 340 units of a figure. */
export interface Build {
  headX: number;
  headY: number;
  rx: number;
  ry: number;
  /** Half the width of the shoulders, and of the waist where the figure ends. */
  shoulder: number;
  waist: number;
  shoulderY: number;
}

export const BUILDS: Record<Look['body'], Build> = {
  Tall: { headX: 120, headY: 98, rx: 33, ry: 44, shoulder: 52, waist: 44, shoulderY: 176 },
  Round: { headX: 120, headY: 126, rx: 45, ry: 41, shoulder: 70, waist: 92, shoulderY: 192 },
  Small: { headX: 120, headY: 162, rx: 41, ry: 39, shoulder: 48, waist: 52, shoulderY: 222 },
  Sturdy: { headX: 120, headY: 112, rx: 42, ry: 42, shoulder: 80, waist: 72, shoulderY: 180 },
};
