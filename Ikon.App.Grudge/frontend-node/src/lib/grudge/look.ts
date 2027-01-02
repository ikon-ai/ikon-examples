/** What the server says about a form and the people. */
export interface Look {
  hair: 'swirl' | 'beehive' | 'mohawk' | 'curls' | 'fountain';
  color: 'coral' | 'gold' | 'lime' | 'sky' | 'cherry' | 'mint';
  wears: 'crown' | 'sunglasses' | 'moustache' | 'bow';
}

export interface Person {
  seat: number;
  client: number;
  name: string;
}

export const HAIR_COLORS: Record<Look['color'], [string, string]> = {
  coral: ['#FF6B4A', '#FFB08A'],
  gold: ['#F5AE1D', '#FFE08A'],
  lime: ['#7CC22B', '#CFF07A'],
  sky: ['#2F9BEF', '#9AD8FF'],
  cherry: ['#D81E5B', '#FF85A8'],
  mint: ['#15B79A', '#96F2DC'],
};

/** The raincoats, one for each seat. */
export const COATS = ['#FFC21A', '#FF4F58', '#1FA2FF', '#38C172', '#FF8A1F', '#E64BB8', '#16B8B0', '#FFFFFF', '#A6D82B', '#6D5BFF', '#FF9FB5', '#8C5A3C', '#B8E6FF', '#D32F2F', '#0B7A75', '#FFE680'];
