import { breakerPlace } from './controls';
import { type ControlName, type Moment, turn } from './state';

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));

/** What the keys do at each station, as the panel says it under its controls. 1 to 4 open the stations. */
export const KEYS: [string[], string][][] = [
  [[['W', 'S'], 'engines'], [['↑', '↓'], 'rise, dive'], [['←', '→'], 'rudder'], [['Q', 'E'], 'blow, flood']],
  [[['↑', '↓'], 'rods'], [['Z', 'X', 'C', 'V'], 'switches'], [['Space'], 'vent']],
  [[['←', '→'], 'turn'], [['F'], 'next dot'], [['Z', 'X', 'C', 'V'], 'name it'], [['Space'], 'ping']],
  [[['←', '→'], 'walk'], [['Z'], 'patch'], [['X'], 'douse'], [['C'], 'pump from here'], [['Space'], 'hand pump']],
].map((station) => [...station, [['1', '2', '3', '4'], 'stations']] as [string[], string][]);

/** A key that works for as long as it is down: the control it holds, and at what. */
const HELD: Record<number, Record<string, [ControlName, number]>> = {
  0: { ArrowLeft: ['rudder', -1], ArrowRight: ['rudder', 1], q: ['ballast', -1], e: ['ballast', 1] },
  1: { ' ': ['vent', 1] },
  3: { z: ['patch', 1], x: ['douse', 1] },
};

const ROW = ['z', 'x', 'c', 'v'];
const SHARES: ControlName[] = ['motors', 'pumps', 'hydrophones', 'air'];

type Move = (control: ControlName, value: number) => void;

/**
 * A key goes down at a station.
 * @returns 'held' when it works until it is let go, 'done' when it did something, and null when the key is not for this station.
 */
export function keyDown(station: number, key: string, isRepeat: boolean, m: Moment, lever: (control: ControlName) => number, move: Move): 'held' | 'done' | null {
  const hold = HELD[station]?.[key];
  if (hold) {
    if (!isRepeat) move(hold[0], hold[1]);
    return 'held';
  }
  const row = ROW.indexOf(key);
  switch (station) {
    case 0:
      if (key === 'w' || key === 's') move('telegraph', clamp(Math.round(lever('telegraph')) + (key === 'w' ? 1 : -1), 0, 4));
      else if (key === 'ArrowUp' || key === 'ArrowDown') move('planes', clamp(Math.round(lever('planes') * 4 + (key === 'ArrowUp' ? 1 : -1)) / 4, -1, 1));
      else return null;
      return 'done';
    case 1:
      if (key === 'ArrowUp' || key === 'ArrowDown') move('rods', clamp(Math.round(lever('rods') * 20 + (key === 'ArrowUp' ? 1 : -1)) / 20, 0, 1));
      else if (row >= 0 && !isRepeat) move(SHARES[row], ((breakerPlace(lever(SHARES[row])) + 1) % 3) / 2);
      else return row >= 0 ? 'done' : null;
      return 'done';
    case 2:
      if (key === 'ArrowLeft' || key === 'ArrowRight') move('bearing', (lever('bearing') + (key === 'ArrowRight' ? 4 : -4) + 360) % 360);
      else if (key === 'f') {
        // The next thing that can be heard, clockwise from where the ear points
        const next = m.contacts.filter((c) => c.signal > 0).sort((a, b) => ((turn(lever('bearing'), a.bearing) + 359) % 360) - ((turn(lever('bearing'), b.bearing) + 359) % 360))[0];
        if (next) move('bearing', Math.round(next.bearing));
      } else if (row >= 0 && !isRepeat) move('name', row);
      else if (key === ' ' && !isRepeat) move('ping', 1);
      else return row >= 0 || key === ' ' ? 'done' : null;
      return 'done';
    case 3:
      // The boat is drawn with its stern to the left
      if ((key === 'ArrowLeft' || key === 'ArrowRight') && !isRepeat) move('goTo', clamp(Math.round(lever('goTo')) + (key === 'ArrowLeft' ? 1 : -1), 0, 3));
      else if (key === 'c' && !isRepeat) move('pumpAt', Math.round(lever('goTo')));
      else if (key === ' ' && !isRepeat) move('crank', 1);
      else return key === 'ArrowLeft' || key === 'ArrowRight' || key === 'c' || key === ' ' ? 'done' : null;
      return 'done';
    default:
      return null;
  }
}

/** A key that was held is let go. */
export function keyUp(station: number, key: string, move: Move) {
  const hold = HELD[station]?.[key];
  if (hold) move(hold[0], 0);
}
