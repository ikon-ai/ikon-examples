export interface RoadShape {
  /** How many points the road has, and the metres between two of them. */
  n: number;
  gap: number;
  length: number;
  x: number[];
  z: number[];
  y: number[];
  /** Metres from the middle to the edge. */
  half: number[];
  /** The way the road goes, as a unit vector and as an angle. */
  tx: number[];
  tz: number[];
  heading: number[];
  /** How sharply it turns, above 0 to the right. */
  bend: number[];
  bank: number[];
  line: number[];
  speed: number[];
  turns: { from: number; to: number; way: number; angle: number }[];
}

export interface Car {
  x: number;
  z: number;
  y: number;
  vx: number;
  vz: number;
  vy: number;
  h: number;
  yaw: number;
  hand: number;
  flags: number;
  steer: number;
  i: number;
  part: number;
  d: number;
  lap: number;
  since: number;
  done: number;
  back: number;
  boost: number;
  draft: number;
  slide: number;
  hurt: number;
  spin: number;
  stuck: number;
  air: number;
  auto: number;
  lane: number;
}

export interface RaceEvent {
  type: 'boost' | 'touch' | 'wall' | 'crash' | 'land' | 'lap' | 'finish';
  seat: number;
  other: number;
  power: number;
}

export interface Race {
  track: RoadShape;
  laps: number;
  t: number;
  cars: Car[];
  events: RaceEvent[];
}

export const RATE: number;
export const GO: number;
export const GAS: number;
export const BRAKE: number;
export const DRIFT: number;
export const BOOST: number;
export const FEEL: Record<'top' | 'push' | 'brake' | 'grip' | 'nose' | 'tow' | 'boost' | 'fillTow' | 'fillDrift' | 'burn' | 'gravity' | 'shoulder', number>;
export const FIELDS: (keyof Car)[];

export function makeTrack(design: { points: { x: number; z: number; y: number; w: number }[] }): RoadShape;
export function heightAt(track: RoadShape, i: number, part: number, d: number): number;
export function newRace(track: RoadShape, laps: number, seats: number): Race;
export function progress(track: RoadShape, car: Car): number;
export function step(race: Race): void;
export function load(race: Race, t: number, numbers: ArrayLike<number>): void;
export function sit(race: Race, seat: number, auto: boolean): void;
export function hold(race: Race, seat: number, hand: number, flags: number): void;
