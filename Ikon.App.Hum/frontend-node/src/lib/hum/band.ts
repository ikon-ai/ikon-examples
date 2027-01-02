/** The band as HumNodes.cs describes it. */
export interface BandInfo {
  number: number;
  name: string;
  style: string;
  key: string;
  tempo: number;
  meter: number;
  bars: number;
  isMinor: boolean;
  tonic: number;
  isTapped: boolean;
  /** Place and length in sixteenths, and pitch. */
  notes: [number, number, number][];
  /** Second voices, and who plays them. */
  parts: { player: number; notes: [number, number, number][] }[];
  /** One for each bar. */
  chords: string[];
  players: { sound: string; soundName: string; isOut: boolean; isLead: boolean; takenBy: number }[];
  people: { client: number; color: number; humming: string }[];
  isGuestTune: boolean;
  isWaiting: boolean;
  isThinking: boolean;
  canUndo: boolean;
  isKept: boolean;
  reply: string;
}

const MAJOR = [0, 2, 4, 5, 7, 9, 11];
const MINOR = [0, 2, 3, 5, 7, 8, 10];

/** The note of the scale that is so many steps higher. A pitch beside the scale goes to the scale first. */
export function stepInScale(pitch: number, steps: number, tonic: number, isMinor: boolean): number {
  const scale = isMinor ? MINOR : MAJOR;
  const isIn = (p: number) => scale.includes((((p - tonic) % 12) + 12) % 12);
  let at = pitch;
  for (let left = Math.abs(steps); left > 0; left--) do at += Math.sign(steps); while (!isIn(at));
  return at;
}
