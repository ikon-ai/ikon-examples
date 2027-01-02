/** Station in Rules/World.cs. */
export const STATIONS = ['Helm', 'Engine', 'Sonar', 'Repairs'] as const;
export const STATION_COLORS = ['#F2B63D', '#E2452F', '#3E8FD6', '#1F9D8B'] as const;

/** Space in Rules/World.cs, from the bow back. */
export const SPACES = ['Bow', 'Control', 'Reactor', 'Stern'] as const;

/** Control in Rules/World.cs. */
export const CONTROLS = ['planes', 'ballast', 'rudder', 'telegraph', 'rods', 'motors', 'pumps', 'hydrophones', 'air', 'vent', 'bearing', 'name', 'ping', 'goTo', 'pumpAt', 'patch', 'douse', 'crank'] as const;
export type ControlName = (typeof CONTROLS)[number];

/** Kind in Rules/World.cs. */
export const KINDS = ['Patrol boat', 'Whale', 'Wreck', 'Rocks'] as const;

/** Ending in Rules/World.cs. */
export const ENDINGS = ['none', 'surfaced', 'crushed', 'noAir', 'outOfTime'] as const;
export type EndingName = (typeof ENDINGS)[number];

/** What in Rules/World.cs. A line of the captain is cue 100. */
export const WHAT = [
  'leakSprung', 'leakPatched', 'fireStarted', 'fireOut', 'flooded', 'scram', 'scramOver', 'pinged', 'namedRight', 'namedWrong', 'heard', 'shaken', 'charge', 'hullGroan', 'rockHit', 'bottomHit', 'legDone', 'stormBegan',
  'stormOver', 'ended',
] as const;
export type CueName = (typeof WHAT)[number] | 'captain';
export const cueName = (kind: number): CueName | undefined => (kind === 100 ? 'captain' : WHAT[kind]);

/** LegKind in Rules/World.cs. */
export const LEGS = ['transit', 'hold', 'snorkel', 'surface'] as const;

/** The head of the numbers, in the order in which Picture.cs writes them. */
export const FIELDS = [
  'x', 'y', 'depth', 'sink', 'heading', 'speed', 'pitch', 'roll', 'tanks', 'heat', 'battery', 'air', 'integrity', 'scramLeft', 'supplied', 'output', 'demand', 'motorPower', 'pumpPower', 'sonarPower', 'airPower', 'noise',
  'suspicion', 'hunted', 'pingLeft', 'sonarLock', 'repairsAt', 'safeDepth', 'crushDepth', 'legIndex', 'legKind', 'legX', 'legY', 'waypointKnown', 'depthMin', 'depthMax', 'held', 'legSeconds', 'storm', 'stormFrom', 'layer', 'seabed',
  'scrubberSpent', 'listened', 'repairsThere', 'patched', 'legCount', 'par',
] as const;

export type Head = Record<(typeof FIELDS)[number], number>;

export interface SpaceNow {
  water: number;
  leak: number;
  fire: number;
}

export interface ContactNow {
  /** Its place in the dive's list, which never changes. */
  id: number;
  kind: number;
  x: number;
  y: number;
  bearing: number;
  signal: number;
  named: boolean;
  ranged: number;
}

export interface Moment extends Head {
  time: number;
  ending: EndingName;
  levers: Record<ControlName, number>;
  spaces: SpaceNow[];
  contacts: ContactNow[];
}

/** Reads what Picture.cs wrote. */
export function readMoment(time: number, ending: number, bytes: Uint8Array): Moment | null {
  if (bytes.byteLength % 4 !== 0) return null;
  const v = new Float32Array(bytes.slice().buffer);
  let at = 0;
  const head = {} as Head;
  for (const field of FIELDS) head[field] = v[at++];
  const levers = {} as Record<ControlName, number>;
  for (const control of CONTROLS) levers[control] = v[at++];
  const spaces: SpaceNow[] = [];
  for (let i = 0; i < 4; i++) spaces.push({ water: v[at++], leak: v[at++], fire: v[at++] });
  const count = v[at++];
  if (!(count >= 0) || at + count * 7 > v.length) return null;
  const contacts: ContactNow[] = [];
  for (let i = 0; i < count; i++) contacts.push({ id: i, kind: v[at++], x: v[at++], y: v[at++], bearing: v[at++], signal: v[at++], named: v[at++] > 0.5, ranged: v[at++] });
  return { ...head, time, ending: ENDINGS[ending] ?? 'none', levers, spaces, contacts };
}

/** The shortest turn from one heading to another, -180 to 180. */
export const turn = (from: number, to: number) => ((((to - from + 180) % 360) + 360) % 360) - 180;

export const bearingTo = (fromX: number, fromY: number, toX: number, toY: number) => ((Math.atan2(toX - fromX, toY - fromY) * 180) / Math.PI + 360) % 360;
