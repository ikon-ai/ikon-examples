/** The players in the order of Player in Tune.cs, with their looks. */
export const PLAYERS = [
  { name: 'Drums', color: '#E8432D', dark: '#8E1F18' },
  { name: 'Bass', color: '#5B4BC9', dark: '#2C2370' },
  { name: 'Chords', color: '#FFB321', dark: '#A85F06' },
  { name: 'Horn', color: '#F05C9A', dark: '#93264F' },
  { name: 'Reed', color: '#39A9E0', dark: '#145A85' },
] as const;

export const DRUMS = 0;
export const BASS = 1;
export const CHORDS = 2;
export const HORN = 3;
export const REED = 4;

/** Instruments a player can change to, with the ids of Sounds.cs. */
export const CHOICES: Record<number, [string, string][]> = {
  [BASS]: [['bass', 'Double bass'], ['deep', 'Bass guitar']],
  [CHORDS]: [['guitar', 'Guitar'], ['piano', 'Piano'], ['epiano', 'Electric piano'], ['vibes', 'Vibraphone'], ['marimba', 'Marimba'], ['kalimba', 'Kalimba'], ['banjo', 'Strumstick'], ['bells', 'Music box']],
  [HORN]: [['trumpet', 'Trumpet'], ['sax', 'Saxophone']],
  [REED]: [['clarinet', 'Clarinet'], ['flute', 'Flute']],
};

/** What the pads of the drummer hit, in the order of Pads.cs. */
export const DRUM_PADS = ['Kick', 'Snare', 'Hat', 'Open hat', 'High tom', 'Low tom', 'Clap', 'Crash'];

/** People by their colour, which is also how the others call them. As many as Band.Colors. */
export const PEOPLE = [
  { name: 'Coral', color: '#FF8D75' },
  { name: 'Mint', color: '#8FE3B8' },
  { name: 'Lemon', color: '#FFE16B' },
  { name: 'Lilac', color: '#CDB2FF' },
  { name: 'Sky', color: '#9AD7FF' },
  { name: 'Peach', color: '#FFC08F' },
  { name: 'Rose', color: '#FFA6C9' },
  { name: 'Lime', color: '#CBEA6D' },
] as const;
