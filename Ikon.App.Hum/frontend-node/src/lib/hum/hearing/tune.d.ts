import type { Frame } from './pitch';

export interface TuneNote {
  /** Sixteenths from the first bar line. Below 0 for a note that leads into it. */
  at: number;
  long: number;
  pitch: number;
  loud: number;
}

export interface Tune {
  tempo: number;
  meter: number;
  tonic: number;
  isMinor: boolean;
  bars: number;
  isSwung: boolean;
  isTapped: boolean;
  notes: TuneNote[];
}

export function hearTune(frames: Frame[]): Tune | null;
export function hearPart(frames: Frame[], beat: number, start: number): TuneNote[] | null;
