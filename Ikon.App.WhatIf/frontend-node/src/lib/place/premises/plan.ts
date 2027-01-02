import type * as THREE from 'three';
import type { Day } from '../day';

export interface Spot {
  x: number;
  z: number;
  /** The way somebody there faces. */
  yaw: number;
  y?: number;
}

/** A building, and where people are in it. The picture asks it for places and draws the people itself. */
export interface Premises {
  group: THREE.Group;
  /** Where the n-th person of the line stands, the first one before the counter. */
  line(n: number): Spot;
  /** Where somebody is served, and who serves them stands. */
  served(server: number): Spot;
  staff(member: number): Spot;
  /** A seat, a mat, a pitch or the door to a room. */
  place(n: number): Spot;
  /** 0 stands, 1 sits, 2 lies. */
  rest: number;
  /** The same for who is being served. */
  servedRest?: number;
  /** There is no roof over the places. */
  isOpenAir?: boolean;
  /** Guests go inside and are not seen. */
  isIndoors?: boolean;
  /** Makes the building show the day: which places are taken, and what waits on the shelf. */
  show?(day: Day, minute: number, dark: number, now: number): void;
}

/** A line that goes away from the counter and turns back and forth. */
export function snake(from: Spot, perRow: number, gap: number, rowGap: number, dx: 1 | -1): (n: number) => Spot {
  return (n) => {
    const row = Math.floor(n / perRow);
    const at = n % perRow;
    const x = row % 2 === 0 ? at : perRow - 1 - at;
    const wobble = Math.sin(n * 12.9) * 0.07;
    return { x: from.x + dx * x * gap, z: from.z + row * rowGap + wobble, yaw: row % 2 === 0 ? (-dx * Math.PI) / 2 : (dx * Math.PI) / 2 };
  };
}
