export interface Frame {
  /** 69 is the A of 440 Hz. 0 when no pitch was found. */
  pitch: number;
  /** How surely it is a tone and not a noise, 0 to 1. */
  clear: number;
  /** Decibels below the loudest possible sound. */
  loud: number;
}

export const RATE: number;
export const FRAME: number;
export function makeResampler(from: number): (piece: Float32Array) => Float32Array;
export function makePitchFinder(): (piece: Float32Array) => Frame[];
