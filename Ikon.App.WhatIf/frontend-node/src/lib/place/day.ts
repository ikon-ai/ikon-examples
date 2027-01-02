import type { PlaceDay } from '../../generated/protocol/place-day';

/** How a visit ended, in the order of Fate in Visit.cs. */
export const FATE = { served: 0, walkedOn: 1, gaveUp: 2, soldOut: 3, noPlace: 4, unfinished: 5 };

/** One person of the day. Times are minutes from midnight. */
export interface Visit {
  arrives: number;
  starts: number;
  ends: number;
  leaves: number;
  server: number;
  place: number;
  fate: number;
  paid: number;
  who: number;
}

/** Everybody who comes to one version of the business on one day. */
export interface Day {
  day: number;
  opens: number;
  closes: number;
  begins: number;
  ends: number;
  isRainy: boolean;
  /** What falls is snow, and it lies on the ground. */
  isFreezing: boolean;
  warmth: number;
  staff: number;
  mostServers: number;
  places: number;
  classes: number[];
  classMinutes: number;
  visits: Visit[];
}

const BYTES = 29;
// The same as Climate.Freezing in C#, so that the words and the picture agree
const FREEZING = 1;

export function readDay(m: PlaceDay): Day {
  const view = new DataView(m.Visits.buffer, m.Visits.byteOffset, m.Visits.byteLength);
  const visits: Visit[] = [];
  for (let at = 0; at + BYTES <= m.Visits.byteLength; at += BYTES) {
    visits.push({
      arrives: view.getFloat32(at, true),
      starts: view.getFloat32(at + 4, true),
      ends: view.getFloat32(at + 8, true),
      leaves: view.getFloat32(at + 12, true),
      server: view.getInt16(at + 16, true),
      place: view.getInt16(at + 18, true),
      fate: view.getUint8(at + 20),
      paid: view.getUint32(at + 21, true),
      who: view.getUint32(at + 25, true),
    });
  }
  visits.sort((a, b) => a.arrives - b.arrives);
  return {
    day: m.Day,
    opens: m.Opens,
    closes: m.Closes,
    begins: m.Begins,
    ends: m.Ends,
    isRainy: m.IsRainy,
    isFreezing: m.Warmth <= FREEZING,
    warmth: m.Warmth,
    staff: m.Staff,
    mostServers: m.MostServers,
    places: m.Places,
    classes: [...m.Classes],
    classMinutes: m.ClassMinutes,
    visits,
  };
}

/** What has happened by a time of the day. */
export interface Tally {
  till: number;
  served: number;
  lost: number;
  waiting: number;
}

/** Counts the day so far, from the visits alone. */
export function tally(day: Day, minute: number): Tally {
  const sum: Tally = { till: 0, served: 0, lost: 0, waiting: 0 };
  for (const v of day.visits) {
    if (v.fate === FATE.served) {
      if (v.starts <= minute && v.starts >= 0) {
        sum.till += v.paid;
        sum.served++;
      } else if (v.arrives <= minute && v.starts > minute) sum.waiting++;
    } else if (v.fate === FATE.unfinished || v.leaves > minute) {
      if (v.arrives <= minute) sum.waiting++;
    } else if (v.arrives <= minute) sum.lost++;
  }
  return sum;
}
